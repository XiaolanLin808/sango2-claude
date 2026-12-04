using System;
using System.Collections.Generic;
using Sango2.Game.Model;

namespace Sango2.Game.Map
{
    /// <summary>
    /// The map-time AI (SPEC_AI §1.3–§6): king think 0x40D751, army think 0x401DF5 and the retreat/escape pickers.
    /// RNG consumption order follows the spec exactly.
    /// </summary>
    public static class StrategicAi
    {
        static GameState St => Session.State;
        static King Player => St.Player;

        /// <summary>Personality table 0x481070 (5 rows × 16 ints).</summary>
        static readonly int[][] Table =
        {
            new[] { 0, 70, 20000, 7, 2, 6, 2, 40, 50, 30, 20, 2, 20, 30, 50, 400 },
            new[] { 200, 78, 17000, 6, 2, 6, 2, 45, 60, 35, 30, 3, 30, 30, 40, 500 },
            new[] { 500, 85, 14000, 5, 2, 6, 2, 50, 70, 45, 35, 4, 35, 30, 35, 600 },
            new[] { 2000, 90, 11000, 5, 2, 6, 2, 55, 80, 50, 40, 5, 40, 30, 30, 700 },
            new[] { 4000, 99, 8000, 4, 2, 6, 2, 60, 85, 55, 50, 6, 60, 30, 10, 800 },
        };
        static int[] P = Table[2];

        // ---- list helpers 1.3 --------------------------------------------------------------------------------

        static void Shuffle<T>(List<T> a)
        {
            int n = a.Count;
            for (int i = 0; i < n; i++) { int j = Rng.Rand(n); var t = a[i]; a[i] = a[j]; a[j] = t; }
        }

        static List<City> Neighbors(City c, int mask) { var l = new List<City>(); Scenario.Neighbors(c, l, mask); return l; }

        /// <summary>0x4011AE: every city with FLAGS != 1, mask relative to king k.</summary>
        public static void AllCities(King k, List<City> outList, int mask)
        {
            outList.Clear();
            foreach (var c in St.Sc.Cities)
            {
                if (c.Flags == 1) continue;
                if ((mask & 1) != 0 && c.Owner == k) outList.Add(c);
                else if ((mask & 2) != 0 && c.Owner == null) outList.Add(c);
                else if ((mask & 4) != 0 && c.Owner != null && c.Owner != k) outList.Add(c);
            }
        }

        static List<City> KingCities(King k) => k == null ? new List<City>() : new List<City>(k.Cities);

        static bool Fits(Troop t, City c) => MapWorld.TroopCount(t, 1) + MapWorld.CityCount(c, 1) <= c.Capacity;

        static bool Sees(King k, City c) => (MapWorld.CheatFlags & MapWorld.FlagAuto) != 0 || ((c.Visible >> (k.FlagNum & 31)) & 1) != 0;

        /// <summary>0x40CD5D.</summary>
        public static void PickTroopStrategist(Troop t)
        {
            var l = MapWorld.TroopGenList(t, 1);
            var g = MapWorld.BestInt(l, l.Count);
            if (g != null) t.Strategist = g;
        }

        /// <summary>0x468740 PickArr.</summary>
        static int PickArr(List<int> w)
        {
            int sum = 0; foreach (var v in w) sum += v;
            if (sum == 0) return -1;
            int r = Rng.Rand(sum);
            for (int i = 0; i < w.Count; i++) { if (r < w[i]) return i; r -= w[i]; }
            return -1;
        }

        // ---- think 0x40D751 ----------------------------------------------------------------------------------

        struct Plan { public int Type; public City P1, P2, P3; public int N1, N2, Weight; }
        static readonly List<Plan> Plans = new List<Plan>();
        static void AddPlan(int type, City p1, City p2, City p3, int n1, int n2, int w)
        {
            if (Plans.Count < 64) Plans.Add(new Plan { Type = type, P1 = p1, P2 = p2, P3 = p3, N1 = n1, N2 = n2, Weight = w });
        }

        public static void Think(King k)
        {
            P = k.Type >= 0 && k.Type < 5 ? Table[k.Type] : Table[2];
            k.Power = PowerScore(k);
            k.CityCount = k.Cities.Count;
            foreach (var c in k.Cities)
            {
                MapWorld.Recount(c);
                c.Threat = Threat(c, false);
                c.Exposure = Threat(c, true);
            }
            Conscript(k);
            if (!MayLaunch(k)) return;
            Plans.Clear();
            foreach (var c in k.Cities.ToArray())
            {
                PlanMoneyAid(c); PlanReinforce(c); PlanAttacks(c); PlanEvacuate(c);
            }
            var w = new List<int>(); foreach (var p in Plans) w.Add(p.Weight); w.Add(800);
            int i = PickArr(w);
            if (i != -1 && i != Plans.Count) Execute(k, Plans[i]);
        }

        static int PowerScore(King k)
        {
            int s = 0;
            foreach (var c in k.Cities) s += 200 + c.Defense;
            foreach (var g in k.Generals)
                if (g.Status == 1) { int x = g.Str + g.Int; s += g.Infantry + (x + ((x >> 31) & 3)) / 4 + 20 + g.Level + 2 * g.Cavalry; }
            return s;
        }

        static int Threat(City c, bool unownedCounts)
        {
            int n = 0;
            for (int i = 0; i < 9; i++)
            {
                var nb = Scenario.Neighbor(c, i);
                if (nb == null) break;
                if (nb.Owner != null && nb.Owner != c.Owner) n += nb.Owner == Player ? 3 : 1;
                else if (unownedCounts && nb.Owner == null) n += 1;
            }
            return n;
        }

        /// <summary>0x401910.</summary>
        static void Conscript(King k)
        {
            foreach (var g in Lists.KingGenerals(k, 1, 3))
            {
                var c = g.City;
                if (c == null || !(g.Infantry < g.InfantryMax || g.Cavalry < g.CavalryMax)) continue;
                int need = (g.InfantryMax - g.Infantry) + (g.CavalryMax - g.Cavalry);
                need = Math.Min(need, c.Value86);
                c.Value86 -= need;
                int a = Math.Min(g.InfantryMax - g.Infantry, need);
                g.Infantry += (short)a;
                g.Cavalry += (short)(need - a);
                if (g.Cavalry > g.CavalryMax) g.Cavalry = g.CavalryMax;
            }
        }

        static bool AtPathEnd(Troop t)
        {
            if (t.Path == null && t.Origin == t.Dest) return true;
            return (t.PointFrom < 1 && t.Forward == 0) || (t.PointFrom >= t.PathPoints - 1 && t.Forward == 1);
        }

        /// <summary>0x401B84.</summary>
        static bool MayLaunch(King k)
        {
            int moving = 0, mine = 0;
            foreach (var t in St.Sc.Troops)
            {
                if (t.Path == null) continue;
                if (t.King != Player) moving++;
                if (t.King == k && !AtPathEnd(t)) mine++;
            }
            return moving < 7 && mine < 2;
        }

        static bool Fit(General g) =>
            (g.Infantry + g.Cavalry) * 100 >= (g.InfantryMax + g.CavalryMax) * P[8]
            && g.HP * 100 >= g.MaxHP * P[9] && g.MP * 100 >= g.MaxMP * P[10];

        static int Avail(City c)
        {
            int n = 0; foreach (var g in c.Members) if (g.Status == 1 && Fit(g)) n++;
            return Math.Min(n, c.CountEmployed - 1);
        }

        static void PlanMoneyAid(City c)
        {
            if (c.Threat == 0 || c.Money >= P[0]) return;
            int cur = 0, max = 0;
            foreach (var g in c.Members) if (g.Status == 1) { cur += g.Infantry + g.Cavalry; max += g.InfantryMax + g.CavalryMax; }
            if (max == 0) return;   // the original divides by zero (Open Q)
            if (cur * 100 / max > P[1]) return;
            for (int i = 0; i < 9; i++)
            {
                var nb = Scenario.Neighbor(c, i); if (nb == null) break;
                if (nb.Owner != c.Owner) continue;
                if (nb.Threat < c.Threat) { if (nb.Money > P[2]) AddPlan(1, nb, c, null, 0, 0, 80); }
                else if (nb.CountEmployed >= P[3] && nb.Money > P[2]) AddPlan(1, nb, c, null, 0, 0, 60);
            }
        }

        static bool Donor(City c, City nb)
        {
            if (nb.Owner != c.Owner) return false;
            if (nb.CountEmployed <= P[4]) return false;
            if (nb.Threat == 0 && c.CountEmployed < P[5]) return true;
            return (c.CountEmployed - nb.CountEmployed) < (c.Threat - nb.Threat) * P[6];
        }

        static void PlanReinforce(City c)
        {
            if (c.Threat == 0 || c.CountEmployed >= c.Capacity) return;
            for (int i = 0; i < 9; i++)
            {
                var nb = Scenario.Neighbor(c, i); if (nb == null) break;
                if (!Donor(c, nb)) continue;
                int x = (c.Threat - nb.Threat) * P[6] - (c.CountEmployed - nb.CountEmployed);
                if ((x & 1) != 0) x += 1;
                int h = x / 2;
                h = Math.Min(h, c.Capacity - c.CountEmployed);
                h = Math.Min(h, nb.CountEmployed - 1);
                h = Math.Min(h, 5);
                if (h > 0) AddPlan(3, nb, c, null, h, 0, 80);
            }
        }

        static void PlanAttacks(City c)
        {
            if (c.Exposure == 0) return;
            for (int i = 0; i < 9; i++)
            {
                var nb = Scenario.Neighbor(c, i); if (nb == null) break;
                if (nb.Owner != c.Owner) PlanAttack(c.Owner, c, nb);
            }
        }

        static int _x, _y;   // [ebp-0x28] / [ebp-0x30]: never initialised, they carry over

        static void PlanAttack(King k, City s, City t)
        {
            if (!Sees(k, t))
            {
                if (!Sees(k, s)) return;
                if (Rng.Rand(128) != 0) return;
            }
            int avail = Avail(s);
            MapWorld.Recount(t);
            int need, n;
            if (t.Governor != null) { need = t.CountEmployed + 1 + Rng.Rand(3); n = Math.Min(need, avail); }
            else { need = 0; n = Math.Min(Rng.Rand(2) + 1, avail); }
            n = Math.Min(n, 5); n = Math.Min(n, s.CountEmployed - 1);
            if (n == 0) return;
            if (n >= need)
            {
                if (t.Owner == Player) AddPlan(4, s, t, null, n, 0, 200);
                else if (t.Owner == null) AddPlan(8, s, t, null, n, 0, 80 / (s.Threat + 1));
                else AddPlan(5, s, t, null, n, 0, 100);
                return;
            }
            if (avail >= need)
            {
                int a = need / 2, b = need - a; a = Math.Min(a, 5); b = Math.Min(b, 5);
                AddPlan(7, s, t, s, a, b, t.Owner == Player ? 200 : 50);
                return;
            }
            for (int i = 0; i < 9; i++)
            {
                var nb = Scenario.Neighbor(t, i); if (nb == null) break;
                if (nb.Owner != k || nb == s) continue;
                int av2 = Avail(nb);
                if (avail + av2 < need) continue;
                if (_x >= _y)
                {
                    _y = Math.Min(Math.Min(av2, need / 2), 5);
                    _x = Math.Min(Math.Min(need - _y, avail), 5);
                }
                else
                {
                    _x = Math.Min(Math.Min(avail, need / 2), 5);
                    _y = Math.Min(Math.Min(need - _x, av2), 5);
                }
                if (_x + _y >= need) AddPlan(7, s, t, nb, _x, _y, t.Owner == Player ? 200 : 50);
            }
        }

        static void PlanEvacuate(City s)
        {
            if (s.Flags != 2) return;
            if (MapWorld.CityCount(s, 0x10) >= MapWorld.CityCount(s, 0x100) * 50 / 100) return;
            for (int i = 0; i < 9; i++)
            {
                var nb = Scenario.Neighbor(s, i); if (nb == null) break;
                if (nb.Owner == s.Owner && nb.CountEmployed < nb.Capacity)
                {
                    int n = Math.Min(nb.Capacity - nb.CountEmployed, s.CountEmployed); n = Math.Min(n, 5);
                    if (n > 0) AddPlan(9, s, nb, null, n, 0, 80);
                }
            }
        }

        static void Execute(King k, Plan p)
        {
            switch (p.Type)
            {
                case 3: if (DispatchMove(p.P2, p.P1, p.N1)) k.Flag = 600; break;
                case 4: case 5: case 8: if (DispatchAttack(p.P1, p.P2, p.N1)) k.Flag = 840; break;
                case 7:
                    if (DispatchAttack(p.P1, p.P2, p.N1)) k.Flag = 480;
                    if (DispatchAttack(p.P3, p.P2, p.N2)) k.Flag = 480;
                    break;
                case 9: if (DispatchEvacuate(p.P1, p.P2, p.N1)) k.Flag = 840; break;
            }
        }

        static List<General> FitList(City s, bool fitOnly)
        {
            var l = new List<General>();
            foreach (var g in s.Members) if (g.Status == 1 && (!fitOnly || Fit(g))) l.Add(g);
            return l;
        }

        static bool GovernorToFront(List<General> l, int n, City s)
        {
            bool goes = false;
            for (int i = 0; i < n && i < l.Count; i++)
                if (l[i] == s.Governor) { var t = l[i]; l[i] = l[0]; l[0] = t; goes = true; }
            return goes;
        }

        static void Launch(City s, City target, List<General> l, int n, int money, bool govGoes)
        {
            MapWorld.SelCity = s;
            var strat = MapWorld.BestInt(l, n);
            var t = MapWorld.Create(s.X, s.Y, l, n, l[0], strat, money);
            s.Money -= money;
            if (govGoes) MapWorld.SetGovernor(s, MapWorld.BestGovernor(s));
            MapWorld.PickWise(s);
            if (t != null) MapWorld.Order(t, target);
        }

        /// <summary>0x40D299.</summary>
        static bool DispatchAttack(City s, City t, int n)
        {
            var l = FitList(s, true);
            Shuffle(l);
            MapWorld.Recount(t);
            if (n < 1 || n > l.Count) return false;   // n ≤ m holds in practice [I]
            bool gov = GovernorToFront(l, n, s);
            if (!gov) for (int i = 1; i < n; i++) if (l[0].Int < l[i].Int) { var x = l[0]; l[0] = l[i]; l[i] = x; }
            MapWorld.SelCity = s;
            int money = s.Flags != 2 ? (int)((uint)(Rng.Rand(30) + 10) * (uint)s.Money / 100) : s.Money;
            Launch(s, t, l, n, money, gov);
            return true;
        }

        /// <summary>0x40CE14.</summary>
        static bool DispatchMove(City dest, City src, int n)
        {
            var l = FitList(src, true);
            n = Math.Min(n, l.Count);
            if (n < 1) return false;
            Shuffle(l);
            bool gov = GovernorToFront(l, n, src);
            int money = (int)((uint)(Rng.Rand(10) + 5) * (uint)src.Money / 100);
            Launch(src, dest, l, n, money, gov);
            return true;
        }

        /// <summary>0x40D03E.</summary>
        static bool DispatchEvacuate(City src, City dst, int n)
        {
            var l = FitList(src, false);
            int m = l.Count;
            n = Math.Min(n, m);
            if (n < 1) return false;
            Shuffle(l);
            bool gov = GovernorToFront(l, n, src);
            MapWorld.SelCity = src;
            int money = src.Flags != 2 ? (int)((uint)(Rng.Rand(10) + 5) * (uint)src.Money / 100) : src.Money;
            var t = MapWorld.Create(src.X, src.Y, l, n, l[0], MapWorld.BestInt(l, n), money);
            src.Money -= money;
            if (n < m) { if (gov) MapWorld.SetGovernor(src, MapWorld.BestGovernor(src)); MapWorld.PickWise(src); }
            else { MapWorld.SetGovernor(src, null); src.Strategist = null; }
            if (t != null) MapWorld.Order(t, dst);
            return true;
        }

        // ---- army think 0x401DF5 -----------------------------------------------------------------------------

        public static void ArmyThink(Troop t)
        {
            if (t == null) return;
            var d = t.Dest;
            int n = MapWorld.TroopCount(t, 1);
            if (d == null)
            {
                var c = FindRoom(t);
                if (c != null && MapWorld.CityCount(c, 1) + n <= c.Capacity) MapWorld.Order(t, c);
            }
            else if (t.King == d.Owner)
            {
                if (d.Capacity < MapWorld.CityCount(d, 1) + n)
                {
                    var c = FindRoom(t);
                    if (c != null && MapWorld.CityCount(c, 1) + n <= c.Capacity) MapWorld.Order(t, c);
                }
            }
            else if (d.Owner != null && n < 5)
            {
                if (MapWorld.CityCount(d, 0x10) > MapWorld.TroopCount(t, 0x10) * 3 / 2) GoHome(t);
                else if (MapWorld.CityCount(d, 0x80) > MapWorld.TroopCount(t, 0x80) * 3 / 2) GoHome(t);
            }
        }

        static void GoHome(Troop t)
        {
            var o = t.Origin;
            if (o != null && (o.Owner == t.King || o.Owner == null)) MapWorld.Order(t, o);
        }

        /// <summary>0x401C6D.</summary>
        static City FindRoom(Troop t)
        {
            int n = MapWorld.TroopCount(t, 1);
            var bse = t.Dest;
            if (bse == null)
            {
                var ks = KingCities(t.King);
                int r = Rng.Rand(ks.Count);
                bse = ks.Count > 0 ? ks[r] : null;
                if (bse == null) return null;   // the original reads a stale buffer (Open Q)
            }
            var buf = Neighbors(bse, 1);
            Shuffle(buf);
            foreach (var c in buf) if (MapWorld.CityCount(c, 1) + n <= c.Capacity) return c;
            buf = Neighbors(bse, 2);
            if (buf.Count == 0)
            {
                buf = KingCities(t.King); Shuffle(buf);
                foreach (var c in buf) if (MapWorld.CityCount(c, 1) + n <= c.Capacity) return c;
                return null;
            }
            return buf[Rng.Rand(buf.Count)];
        }

        // ---- pickers §6 -------------------------------------------------------------------------------------

        /// <summary>0x401454.</summary>
        public static City RetreatCity(Troop t)
        {
            var k = t.King;
            City c = t.Path == null || t.Next == null ? null : t.Path.Other(t.Next);
            if (t.Next != null && c != null && c.Flags != 1 && Fits(t, c) && t.Assaulting != c) return c;
            var o = t.Origin;
            if (o != null && (o.Owner == k || o.Owner == null) && Fits(t, o) && t.Assaulting != o) return o;
            if (c == null) c = o;
            if (c != null)
            {
                var buf = Neighbors(c, 1);
                if (buf.Count > 0) { var r = buf[Rng.Rand(buf.Count)]; if (r != t.Assaulting) return r; }
                buf = Neighbors(c, 2);
                if (buf.Count > 0) { var r = buf[Rng.Rand(buf.Count)]; if (r != t.Assaulting) return r; }
                var rc = k?.Ruler?.City;
                if (rc != null && rc != t.Assaulting) return rc;
                buf = Neighbors(c, 0xFF); Shuffle(buf);
                foreach (var r in buf) if (r != t.Assaulting) return r;
            }
            var ks = KingCities(k);
            if (ks.Count > 0) return ks[Rng.Rand(ks.Count)];
            var all = new List<City>(); AllCities(k, all, 7);
            if (all.Count > 0) return all[Rng.Rand(all.Count)];
            return null;
        }

        /// <summary>0x4012CD.</summary>
        public static City EvacuationCity(City c)
        {
            foreach (int m in new[] { 1, 2, 0xFF })
            {
                var buf = Neighbors(c, m);
                if (buf.Count > 0) return buf[Rng.Rand(buf.Count)];
            }
            var ks = KingCities(c.Owner);
            if (ks.Count > 0) return ks[Rng.Rand(ks.Count)];
            var all = new List<City>(); AllCities(c.Owner, all, 7);
            if (all.Count > 0) return all[Rng.Rand(all.Count)];
            throw new InvalidOperationException("找逃跑城市失敗!!");
        }

        /// <summary>0x40EDA1 RulerFlee.</summary>
        public static void RulerFlee(King k, City lost)
        {
            if (k == null) return;
            int i = Rng.Rand(k.Cities.Count);
            var x = k.Cities.Count > 0 ? k.Cities[i] : null;
            if (x == lost || x == null) return;
            if (MapWorld.CityCount(x, 1) >= x.Capacity)
            {
                var l = MapWorld.CityGenList(x, 1, 2);
                var g = l[l.Count - 1];
                MapWorld.SelCity = x;
                var t = MapWorld.Create(x.X, x.Y, new List<General> { g }, 1, g, g, 0);
                MapWorld.PickWise(x);
                if (t != null) MapWorld.Order(t, x);
            }
            Scenario.JoinCity(k.Ruler, x);
            x.Governor = k.Ruler;
        }

        /// <summary>0x404344 Yields: 1 = goes over to <paramref name="king"/>.</summary>
        public static bool Yields(King king, General g)
        {
            int l = g.Loyalty;
            if (l < 25) return true;
            int c = g.Constancy, k = c >= 5 ? 1 : c >= 3 ? 0 : -1;
            var lk = g.LoyalKing;
            if (lk != null)
            {
                var r = lk.Ruler;
                if (lk == king) return true;
                if (r.King == lk) k += 2;
                else if (r.King == king && r.Status == 1) return true;
            }
            if (k < 0) { if (Rng.Rand(100) >= l) return true; if (Rng.Rand(100) >= l) return true; }
            else if (k == 0) { if (Rng.Rand(100) >= l) return true; }
            else if (Rng.Rand(100) >= l && Rng.Rand(3) != 0) return true;
            return false;
        }
    }
}
