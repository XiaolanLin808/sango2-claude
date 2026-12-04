using System;
using System.Collections.Generic;
using Sango2.Game.Engine;
using Sango2.Game.Model;

namespace Sango2.Game.Map
{
    /// <summary>
    /// Strategy-map state and simulation that is independent of drawing (SPEC_STRATEGY_MAP §2–§3, §7).
    /// Globals of the original live here as statics.
    /// </summary>
    public static class MapWorld
    {
        public const int MapW = 1280, MapH = 960, ScreenW = 640, ScreenH = 480;
        public static int ViewX, ViewY;                  // 0x4C30D8 / 0x4C30DC
        public static City SelCity;                      // 0x4C30D0
        public static Troop SelTroop;                    // 0x4C30D4
        public static int ExitReq;                       // 0x4A6440: 1 palace, 2 war prep, 3 game end
        public static int GameEnd;                       // 0x4BD384
        public static bool TimerOn = true;               // 0x487310
        public static int CheatFlags;                    // 0x4A79C8 (command line)
        public const int FlagAuto = 2;

        static GameState St => Session.State;
        static Scenario Sc => St.Sc;
        static King Player => St.Player;

        /// <summary>Message window entry point 0x4347B6(0, face, text); set by the scene.</summary>
        public static Action<General, byte[]> Message = (g, t) => { };
        public static Func<bool> MessagesBusy = () => false;

        // ---- viewport 0x40D868.. ----------------------------------------------------------------------------

        public static void SetView(int x, int y)
        {
            ViewX = x; ViewY = y;
            if (ViewX + ScreenW > MapW) ViewX = MapW - ScreenW;
            if (ViewX < 0) ViewX = 0;
            if (ViewY + ScreenH > MapH) ViewY = MapH - ScreenH;
            if (ViewY < 0) ViewY = 0;
        }

        public static void CenterView(int x, int y) => SetView(x - ScreenW / 2, y - ScreenH / 2);

        // ---- ticks -------------------------------------------------------------------------------------------

        /// <summary>0x41AEFE / 0x41AEC6.</summary>
        public static void KingsAi()
        {
            foreach (var k in Sc.Kings.ToArray())
            {
                if (!Rules.IsRuler(k.Ruler) || (k == Player && (CheatFlags & FlagAuto) == 0)) continue;
                k.Flag -= 1;
                if (k.Flag < 1) { StrategicAi.Think(k); k.Flag += 120; }
            }
        }

        /// <summary>0x41B127 → 0x41AFAB.</summary>
        public static void CitiesTick()
        {
            foreach (var c in Sc.Cities)
            {
                if (c.Flags != 2)
                {
                    c.ProdTimer -= 1;
                    if (c.ProdTimer < 1)
                    {
                        if (c.Money > 99 && c.Value86 < c.Limit82) { c.Value86 += 1; c.Money -= 100; }
                        c.ProdTimer = 4980 / c.Limit82;
                        c.ProdTimer += c.ProdTimer * (999 - c.Defense) / 2997;
                    }
                }
                if (c.Governor == null) { c.Value86 = 0; c.Money = 0; }
                if ((CheatFlags & FlagAuto) != 0)
                {
                    if (c.Owner != null) c.Money += 10;
                    Recount(c);
                    int n = c.CountEmployed;
                    foreach (var g in c.Members.ToArray())
                    {
                        if (n >= c.Capacity) break;
                        if (g.Status == GenStatus.Captive) { g.Status = GenStatus.Employed; g.PrevKing = g.King; g.Flags |= 1; n++; }
                    }
                }
                c.Value86 = Math.Min(c.Value86, c.Limit82);
            }
        }

        /// <summary>0x41B184: AI troops think every 256 ticks, phased by pool slot.</summary>
        public static void TroopsAi(int tick)
        {
            foreach (var t in Sc.Troops.ToArray())
                if (t.Serial != 0 && t.King != Player && ((tick - (t.Id & 0xFFFF)) & 0xFF) == 0) StrategicAi.ArmyThink(t);
        }

        /// <summary>0x41B613 → 0x41B1BF: regeneration and morale, every general every tick.</summary>
        public static void GeneralsTick()
        {
            foreach (var g in Sc.Generals)
            {
                var c = g.City;
                if (c != null)
                {
                    int def = c.Defense;
                    short Adj(int t) => (short)(t * (999 - def) / 2997);
                    if (g.HP < g.MaxHP && --g.HpTimer < 1) { g.HP++; g.HpTimer = 30; g.HpTimer += Adj(30); }
                    if (g.MP < g.MaxMP && --g.MpTimer < 1) { g.MP++; g.MpTimer = 40; g.MpTimer += Adj(40); }
                    if (g.Tire > 0 && --g.TireTimer < 1) { g.Tire--; g.TireTimer = 45; g.TireTimer += Adj(45); }
                    if (g.Tire < 60)
                    {
                        if (g.Spirit < 70 && --g.SpiritGain < 1) { g.Spirit++; g.SpiritGain = 360; if (g.Spirit > 100) g.Spirit = 100; }
                    }
                    else if (--g.SpiritDecay < 1) { g.Spirit--; g.SpiritDecay = 100; if (g.Spirit < 1) g.Spirit = 0; }
                    if (g.Spirit < 40)
                    {
                        if (--g.LoyalDecay < 1) { g.Loyalty--; g.LoyalDecay = 150; if (g.Loyalty < 1) g.Loyalty = 0; }
                    }
                    else if (g.Loyalty < 90 && --g.LoyalGain < 1)
                    {
                        g.Loyalty++;
                        g.LoyalGain = (short)(g.Loyalty < 30 ? 300 : g.Loyalty < 50 ? 450 : g.Loyalty < 70 ? 900 : 1800);
                        if (g.Loyalty > 100) g.Loyalty = 100;
                    }
                }
                if (g.HP < 2) g.HP = 1;
                if (g.MP < 2) g.MP = 1;
                if (g.Infantry > g.InfantryMax) g.Infantry = g.InfantryMax;
                if (g.Cavalry > g.CavalryMax) g.Cavalry = g.CavalryMax;
            }
        }

        /// <summary>0x41B699 turn checks.</summary>
        public static void TurnChecks()
        {
            if (ExitReq != 0) return;
            if (TimerOn && --Sc.YearTimer < 1)
            {
                St.YearEndPending = true; St.AutonomyUsed = false;
                Message(Player.Ruler, Data.ExeStrings.TimeUp);
                ExitReq = 1;
            }
            if (!OnlyPlayerLeft() && (CheatFlags & 0x40) == 0)
            {
                if ((CheatFlags & FlagAuto) == 0 && (!Rules.IsRuler(Player.Ruler) || (CheatFlags & 0x800) != 0))
                {
                    Message(Player.Ruler, Data.ExeStrings.Lost);
                    GameEnd = 1; ExitReq = 3; CheatFlags &= ~0x800;
                }
            }
            else
            {
                Message(Player.Ruler, Big5Printf.Format(Data.ExeStrings.Won, Sc.Year));   // no %d in it: only %% → %
                GameEnd = 2; ExitReq = 3; CheatFlags &= ~0x40;
            }
        }

        /// <summary>0x41B643: no king other than the player and the bandits still has a ruler.</summary>
        static bool OnlyPlayerLeft()
        {
            foreach (var k in Sc.Kings)
                if (k != Player && k != St.Bandit && Rules.IsRuler(k.Ruler)) return false;
            return true;
        }

        // ---- city helpers ------------------------------------------------------------------------------------

        /// <summary>0x405989.</summary>
        public static void Recount(City c)
        {
            int e = 0, cap = 0;
            foreach (var g in c.Members) { if (g.Status == GenStatus.Employed) e++; else if (g.Status == GenStatus.Captive) cap++; }
            c.CountEmployed = e; c.CountCaptive = cap;
        }

        /// <summary>0x405540 / 0x4389F4 count masks (first matching bit per general).</summary>
        public static int Count(IEnumerable<General> list, int mask)
        {
            int n = 0;
            foreach (var g in list)
            {
                if ((mask & 1) != 0 && g.Status == 1) n++;
                else if ((mask & 2) != 0 && g.Status == 2) n++;
                else if ((mask & 0x10) != 0 && g.Status == 1) n += g.Cavalry + g.Infantry;
                else if ((mask & 0x100) != 0 && g.Status == 1) n += g.CavalryMax + g.InfantryMax;
                else if ((mask & 0x80) != 0 && g.Status == 1) n += g.HP;
            }
            return n;
        }

        public static int CityCount(City c, int mask) => c == null ? 0 : Count(c.Members, mask);
        public static int TroopCount(Troop t, int mask) => t == null ? 0 : Count(t.Members, mask & ~0x100);

        /// <summary>0x40580F SetGovernor: null releases the city.</summary>
        public static void SetGovernor(City c, General g)
        {
            if (c == null) return;
            if (g == null) { if (c.Owner != null) { c.Owner.Cities.Remove(c); c.Owner = null; } c.Governor = null; }
            else { c.Governor = g; if (c.Owner != g.King) Scenario.SetCityKing(c, g.King); }
        }

        /// <summary>0x401B04: highest STReff+INTeff among employed members, strict &gt; from 0.</summary>
        public static General BestGovernor(City c)
        {
            General best = null; int bv = 0;
            foreach (var g in c.Members)
                if ((g.Status & 1) != 0 && g.Int + g.Str > bv) { bv = g.Int + g.Str; best = g; }
            return best;
        }

        /// <summary>0x40CC99: highest INTeff, ties to the later element.</summary>
        public static General BestInt(IList<General> l, int n)
        {
            if (l.Count == 0 || n < 1) return null;
            var b = l[0]; int v = b.Int;
            for (int i = 1; i < n && i < l.Count; i++) if (v <= l[i].Int) { b = l[i]; v = b.Int; }
            return b;
        }

        /// <summary>0x405F38(c, 1, 0): employed members, governor first.</summary>
        public static List<General> CityGenList(City c, int mode, int sort)
        {
            var l = new List<General>();
            foreach (var g in c.Members) if (g.Status == mode) l.Add(g);
            if (sort == 2) Lists.Bubble(l, (a, b) => a.Exp < b.Exp);
            else if (sort == 1) Lists.Bubble(l, (a, b) => Lists.StrCmpI(a.Name, b.Name) > 0);   // 0x407E12
            Lists.RulerFirst(l, c.Governor);
            return l;
        }

        /// <summary>0x438B8C(t, mask, 0): members by status mask (1 employed, 2 captive), leader first.</summary>
        public static List<General> TroopGenList(Troop t, int mask, int sort)
        {
            var l = new List<General>();
            foreach (var g in t.Members)
                if (((mask & 1) != 0 && g.Status == 1) || ((mask & 2) != 0 && g.Status == 2)) l.Add(g);
            if (sort == 1) Lists.Bubble(l, (a, b) => Lists.StrCmpI(a.Name, b.Name) > 0);
            else if (sort == 2) Lists.Bubble(l, (a, b) => a.Exp < b.Exp);
            Lists.RulerFirst(l, t.Leader);
            return l;
        }

        public static List<General> TroopGenList(Troop t, int mask)
        {
            var l = new List<General>();
            foreach (var g in t.Members)
                if (((mask & 1) != 0 && g.Status == 1) || ((mask & 2) != 0 && g.Status == 2)) l.Add(g);
            Lists.RulerFirst(l, t.Leader);
            return l;
        }

        /// <summary>0x40CCFC PickWise.</summary>
        public static void PickWise(City c)
        {
            var l = CityGenList(c, 1, 0);
            c.Strategist = BestInt(l, l.Count);
        }

        // ---- route search 0x405BCE -------------------------------------------------------------------------

        static readonly int[] _dist = new int[64];
        static readonly bool[] _active = new bool[64];
        static readonly int[] _pred = new int[64], _succ = new int[64];
        static int _bestDist, _routeFrom, _routeTo;

        public static int ShortestPath(City from, City to)
        {
            for (int i = 0; i < 64; i++) { _dist[i] = 0x10000; _active[i] = false; _pred[i] = -1; _succ[i] = -1; }
            _bestDist = 0x10000;
            _routeTo = to.Slot; _routeFrom = from.Slot;
            _active[from.Slot] = true; _dist[from.Slot] = 0;
            int expanded;
            do
            {
                expanded = 0;
                for (int i = 0; i < 64; i++)
                {
                    if (!_active[i]) continue;
                    if (_dist[i] < _bestDist) { expanded++; Relax(i); }
                    _active[i] = false;
                }
                _bestDist = _dist[to.Slot];
            } while (expanded != 0);
            if (_bestDist != 0x10000)
            {
                int prev = -1;
                for (int e = to.Slot; e >= 0; e = _pred[e]) { _succ[e] = prev; prev = e; }
            }
            return _bestDist;
        }

        static void Relax(int i)
        {
            var c = Sc.Cities[i];
            for (int k = 0; k < 9 && c.Paths[k] != null; k++)
            {
                var p = c.Paths[k];
                int nd = _dist[i] + p.Length;
                City o = p.Start == c ? p.End : p.End == c ? p.Start : null;
                if (o == null) continue;
                if (nd < _dist[o.Slot] && nd < _bestDist) { _dist[o.Slot] = nd; _pred[o.Slot] = i; _active[o.Slot] = true; }
            }
        }

        /// <summary>0x405CE0.</summary>
        public static City FirstHop()
        {
            if (_bestDist == 0x10000 || _succ[_routeFrom] < 0) return null;
            return Sc.Cities[_succ[_routeFrom]];
        }

        /// <summary>0x422F3B.</summary>
        public static Path FindPath(City a, City b, ref int fwd)
        {
            foreach (var p in Sc.Paths)
            {
                if (p.Start == a && p.End == b) { fwd = 1; return p; }
                if (p.End == a && p.Start == b) { fwd = 0; return p; }
            }
            return null;
        }

        static int NPoints(Path p) => p == null ? 0 : p.Points.Length / 2;

        /// <summary>0x422E9C: false (and no write) when out of range.</summary>
        static bool PathPoint(Path p, int i, ref int x, ref int y)
        {
            if (p == null || i < 0 || i >= NPoints(p)) return false;
            x = p.Points[i * 2]; y = p.Points[i * 2 + 1];
            return true;
        }

        // ---- troop movement §7 -------------------------------------------------------------------------------

        static readonly uint[] AtanT = BuildAtan();

        static uint[] BuildAtan()
        {
            var t = new uint[0x42];
            for (int i = 0; i < t.Length; i++) t[i] = (uint)(long)Math.Round(Math.Tan(Math.PI / 256 * (2 * i + 1)) * 65536);
            return t;
        }

        /// <summary>0x44FDE4 Atan256 (0 east, 0x40 south, 0x80 west, 0xC0 north).</summary>
        public static int Atan256(int x0, int y0, int x1, int y1)
        {
            int dx = x1 - x0, dy = y1 - y0, ax = Math.Abs(dx), ay = Math.Abs(dy);
            if (ax == 0) return dy < 0 ? 0xC0 : 0x40;
            uint r = ((uint)ay << 16) / (uint)ax;
            int lo = 0, hi = 0x40, a;
            while (true)
            {
                if (hi - lo == 1) { a = 1; break; }
                int mid = lo + (hi - lo) / 2;
                if (r < AtanT[mid]) { hi = mid; if (r < AtanT[mid - 1]) continue; a = mid; break; }
                lo = mid; if (r > AtanT[mid + 1]) continue; a = mid + 1; break;
            }
            if (dx < 0) a = dy < 0 ? a + 0x80 : 0x80 - a;
            else if (dy < 0) a = 0x100 - a;
            return a;
        }

        /// <summary>0x438D21.</summary>
        static int AimAtTarget(Troop t)
        {
            int px = 0, py = 0;
            PathPoint(t.Path, t.PointTo, ref px, ref py);
            return (Atan256(t.Obj.X >> 16, t.Obj.Y >> 16, px, py) & 0xFF) << 16;
        }

        /// <summary>0x43955A TroopSetDest.</summary>
        public static void SetDest(Troop t, City dest)
        {
            if (t.Path == null)
            {
                t.Dest = dest;
                if (dest != t.Origin && dest != null && t.Origin != null)
                {
                    ShortestPath(t.Origin, dest);
                    var hop = FirstHop();
                    if (hop != t.Origin && hop != null)
                    {
                        int fwd = t.Forward;
                        t.Path = FindPath(t.Origin, hop, ref fwd); t.Forward = fwd;
                        t.Next = hop; t.PathPoints = NPoints(t.Path);
                        if (t.Forward == 1) { t.PointFrom = 0; t.PointTo = 1; }
                        else { t.PointFrom = t.PathPoints - 1; t.PointTo = t.PathPoints - 2; }
                        if (t.Obj != null) t.Obj.Dir = AimAtTarget(t);
                    }
                }
            }
            else
            {
                int oldFwd = t.Forward; t.Dest = dest; var p = t.Path;
                int dS = ShortestPath(p.Start, dest), dE = ShortestPath(p.End, dest);
                City c;
                if (dE < dS) { c = p.End; t.Forward = 1; } else { c = p.Start; t.Forward = 0; }
                t.Next = c; t.PathPoints = NPoints(p);
                if (t.Forward != oldFwd) { int s = t.PointFrom; t.PointFrom = t.PointTo; t.PointTo = s; }
                if (t.Obj != null) t.Obj.Dir = AimAtTarget(t);
            }
        }

        /// <summary>0x438D84.</summary>
        static void NextLeg(Troop t, City from, City dest)
        {
            t.Dest = dest;
            if (dest == from) return;
            ShortestPath(from, dest);
            var hop = FirstHop();
            if (hop == from || hop == null) return;
            int fwd = t.Forward;
            t.Path = FindPath(from, hop, ref fwd); t.Forward = fwd;
            t.Next = hop; t.PathPoints = NPoints(t.Path);
            if (t.Forward == 1) { t.PointFrom = 0; t.PointTo = 1; }
            else { t.PointFrom = t.PathPoints - 1; t.PointTo = t.PathPoints - 2; }
            t.Obj.Dir = AimAtTarget(t);
        }

        /// <summary>0x4399E9 pixels per move step.</summary>
        static int TroopSpeed(Troop t) => (t.State & 2) != 0 ? 0 : (t.State & 4) != 0 ? 3 : (t.State & 0x20) != 0 ? 0 : 1;

        /// <summary>0x439329: 1 keep walking toward the target point.</summary>
        static int Advance(Troop t)
        {
            var dest = t.Dest;
            if (dest == null) return 0;
            if (t.Path == null && t.Origin == dest)
            {
                if (dest.Owner == null || dest.Owner == t.King) EnterCity(t, dest);
                return 0;
            }
            if (t.Path == null) return 0;   // unreachable destination: the original reads stale locals (§7.12 Q2)
            int px = 0, py = 0;
            PathPoint(t.Path, t.PointTo, ref px, ref py);
            double dxx = (t.Obj.X >> 16) - px, dyy = (t.Obj.Y >> 16) - py;
            int d = (int)(Math.Sqrt(dxx * dxx + dyy * dyy) * 65536.0);
            if ((long)t.Obj.Speed * 0x20000 < d) return 1;
            t.PointFrom = t.PointTo;
            if ((t.PointFrom < 1 && t.Forward == 0) || (t.PointFrom >= t.PathPoints - 1 && t.Forward == 1))
            {
                var nx = t.Next;
                if (nx == dest)
                {
                    if (nx.Owner == null || nx.Owner == t.King) EnterCity(t, dest);
                    else Encounters.QueueCity(t, nx);
                    return 0;
                }
                if (nx != null && nx.Owner != t.King && nx.Owner != null && t.Immunity < 1) { Encounters.QueueCity(t, nx); return 0; }
                NextLeg(t, nx, dest);
            }
            else if (t.Forward == 1) { if (t.PointFrom < t.PathPoints) { t.PointTo = t.PointFrom + 1; t.Obj.Dir = AimAtTarget(t); } }
            else { if (t.PointFrom > 0) { t.PointTo = t.PointFrom - 1; t.Obj.Dir = AimAtTarget(t); } }
            return 0;
        }

        /// <summary>0x438E59 TroopEnterCity.</summary>
        public static void EnterCity(Troop t, City city)
        {
            if (city == null) return;
            int n = city.Owner != null ? CityCount(city, 1) : 0;
            if (n + TroopCount(t, 1) > city.Capacity) return;
            if (n == 0 || Rules.IsRuler(t.Leader)) SetGovernor(city, t.Leader);
            if (n == 0) city.Strategist = t.Strategist;
            Scenario.SetCityKing(city, city.Governor?.King);
            foreach (var g in TroopGenList(t, 3)) Scenario.JoinCity(g, city);
            city.Money += t.Money;
            Destroy(t);
        }

        /// <summary>0x41220C.</summary>
        public static void Destroy(Troop t)
        {
            Objects.Free(t.FlagObj); Objects.Free(t.Obj);
            t.FlagObj = null; t.Obj = null;
            Sc.TroopPool.Free(t);
        }

        /// <summary>FlagDef table 0x487318.</summary>
        public static int FlagDef(King k) => k == null || k.FlagNum == 0 ? 27 : k.FlagNum;

        /// <summary>0x411EEF TroopCreate (the caller then orders the march).</summary>
        public static Troop Create(int x, int y, IList<General> gens, int n, General leader, General strategist, int gold)
        {
            var t = Sc.TroopPool.Alloc();
            if (t == null) return null;
            t.Losses = 0; t.Skirmishes = 0; t.Path = null;
            t.Leader = leader; if (strategist != null) t.Strategist = strategist;
            t.Money = gold; t.X = x; t.Y = y;
            TroopOps.SetKing(t, leader.King);
            for (int i = 0; i < n; i++) TroopOps.Join(gens[i], t);
            t.Origin = SelCity; t.Dest = null;
            SelTroop = t;
            CreateObjects(t, false);
            if (TroopCount(t, 1) < 1) throw new InvalidOperationException("ErrorMsg 32");
            return t;
        }

        /// <summary>0x41AB49 (map entry) / object part of 0x411EEF.</summary>
        public static void CreateObjects(Troop t, bool order)
        {
            if (t.King == null) { if (!order) throw new InvalidOperationException("ErrorMsg 31"); return; }
            t.Obj = Objects.Create(t.X, t.Y, 0, 0x80, 51);
            if (t.Obj == null) return;
            t.Obj.User = t;
            if (!order) { t.StateTimer = 0; t.Immunity = 0; t.State = 0; }
            t.FlagObj = Objects.Create(t.X, t.Y - 0x18, 0, 0, FlagDef(t.King));
            if (t.FlagObj != null) { t.FlagObj.Link = Objects.IdOf(t.Obj); FlagFollow(t.FlagObj); }
            if (order) t.Obj.Handler(t.Obj, OM.SetTarget, 0);   // with t.Dest, see Order()
        }

        /// <summary>The march order: obj handler msg 0x20001 with the city.</summary>
        public static void Order(Troop t, City c)
        {
            if (t?.Obj == null) { if (t != null && c != null) SetDest(t, c); return; }
            _orderCity = c;
            t.Obj.Handler(t.Obj, OM.SetTarget, 1);
            _orderCity = null;
        }
        static City _orderCity;

        /// <summary>0x412138: a troop whose king lost his ruler goes to the bandits.</summary>
        static void ToBandits(Troop t)
        {
            var b = St.Bandit;
            TroopOps.SetKing(t, b);
            foreach (var g in t.Members) { TroopOps.SetKing(t, b); g.King = b; }
            Objects.Free(t.FlagObj);
            t.FlagObj = Objects.Create(t.X, t.Y - 0x18, 0, 0, FlagDef(b));
            if (t.FlagObj != null) t.FlagObj.Link = Objects.IdOf(t.Obj);
        }

        // ---- object handlers ---------------------------------------------------------------------------------

        public static void RegisterHandlers()
        {
            Objects.Types[2] = TroopHandler;
            Objects.Types[10] = FlagHandler;
            Objects.Types[17] = FollowerHandler;
        }

        static int _drawTick;
        /// <summary>Set by the scene before msg 4 so handlers draw (DrawMapObject 0x40DC64).</summary>
        public static Action<Obj, Data.Shp, bool> DrawObject;

        /// <summary>0x43984D: a move step every 6 ticks.</summary>
        static bool AnimStep(Obj o)
        {
            o.Ticks -= 1;
            bool fire = o.Ticks < 1;
            if (fire) { o.AnimCounter += 1; o.Ticks = 6; }
            SetTroopShape(o);
            return fire;
        }

        static Data.Shp TroopShape(string n) => Objects.Data?.Shape("TROOP\\" + n);

        /// <summary>0x439787.</summary>
        static void SetTroopShape(Obj o)
        {
            var t = (Troop)o.User;
            if (t == null || TroopCount(t, 1) < 1) return;
            int f = o.AnimCounter;
            if ((t.State & 2) != 0) o.ShapeOverride = TroopShape("SOL1WIN" + (f % 4 + 1));
            else if ((t.State & 4) != 0) o.ShapeOverride = TroopShape("SOL1LOS" + (f % 4 + 1));
            else if ((t.State & 0x20) != 0) o.ShapeOverride = TroopShape("SOL1WIN1");
            else o.ShapeOverride = TroopShape("SOL1000" + (f % 6 + 1));
        }

        /// <summary>0x439A48 TroopObjectProcess.</summary>
        static int TroopHandler(Obj o, int msg, int arg)
        {
            var t = o.User as Troop;
            switch (msg)
            {
                case OM.Allocate: o.AnimCounter = 0; return 1;
                case OM.Tick:
                {
                    if (TroopCount(t, 1) < 1) { Objects.Free(o); throw new InvalidOperationException("ErrorMsg 76"); }
                    if (!Rules.IsRuler(t.King?.Ruler) && t.King != St.Bandit) ToBandits(t);
                    if (t.Path == null && t.Dest != null) SetDest(t, t.Dest);
                    bool stepNow = AnimStep(o);
                    if (o.Seq == 2 && t.Obj != null)
                    {
                        o.Speed = TroopSpeed(t);
                        int moving = Advance(t);
                        if (t.Obj != null && stepNow && moving == 1)
                        {
                            Objects.MovePolar(o, o.Dir, o.Speed);
                            t.X = o.X >> 16; t.Y = o.Y >> 16;
                            o.Dir = AimAtTarget(t);
                        }
                    }
                    t.Immunity -= 1;
                    t.StateTimer -= 1;
                    if (t.StateTimer == 0) t.State &= unchecked((ushort)~6);
                    return 1;
                }
                case OM.Draw:
                    SetTroopShape(o);
                    DrawObject?.Invoke(o, o.ShapeOverride ?? o.Frame?.Shape(Objects.Data), Mirror(o.Dir));
                    return OM.Drawn;
                case OM.Toucher:
                {
                    if (t.Immunity > 0) return 1;
                    var other = Objects.FromId(arg)?.User as Troop;
                    if (other != null && other.Immunity < 1) Encounters.QueueTroops(t, other);
                    return 1;
                }
                case OM.SetTarget:
                    Objects.SetSequence(o, 2);
                    if (arg == 1 && _orderCity != null) SetDest(t, _orderCity);
                    else if (arg == 0 && t.Dest != null) SetDest(t, t.Dest);
                    return 1;
            }
            return Objects.DefaultHandler(o, msg, arg);
        }

        /// <summary>Sector test of 0x40DC64: sprites face west, mirrored when facing E/NE/SE.</summary>
        public static bool Mirror(int dir)
        {
            int s = ((((-dir) >> 16) + 0x15) & 0xFF) / 0x2B;
            return s == 0 || s == 1 || s == 5;
        }

        static readonly int[] XWalk = { 7, 7, 7, 7, 7, 7 }, YWalk = { 0x17, 0x16, 0x16, 0x17, 0x17, 0x16 };
        static readonly int[] XWon = { 7, 5, 2, 5 }, YWon = { 0x17, 0x1D, 0x1D, 0x1D };
        static readonly int[] XLost = { 7, 7, 7, 7 }, YLost = { 0x0E, 0x0D, 0x0E, 0x0D };

        /// <summary>0x439F32 FlagFollow.</summary>
        static void FlagFollow(Obj flag)
        {
            if (flag == null) return;
            var l = Objects.FromId(flag.Link);
            if (l == null) return;
            flag.Dir = l.Dir;
            int sign = Mirror(l.Dir) ? -1 : 1;
            var t = l.User as Troop;
            int f = l.AnimCounter, xo, yo;
            ushort st = t?.State ?? 0;
            if ((st & 2) != 0) { xo = XWon[f % 4]; yo = YWon[f % 4]; }
            else if ((st & 4) != 0) { xo = XLost[f % 4]; yo = YLost[f % 4]; }
            else if ((st & 0x20) != 0) { xo = 7; yo = 0x17; }
            else { xo = XWalk[f % 6]; yo = YWalk[f % 6]; }
            flag.X = l.X - xo * 0x10000 * sign;
            flag.Y = l.Y - yo * 0x10000;
            flag.Z = l.Z;
        }

        /// <summary>0x43A003 TroopFlagsProcess (troop banners and the king banners).</summary>
        static int FlagHandler(Obj o, int msg, int arg)
        {
            switch (msg)
            {
                case OM.Tick:
                {
                    var l = Objects.FromId(o.Link);
                    Objects.AnimTick(o);
                    if (l != null) FlagFollow(o);
                    return 1;
                }
                case OM.Draw:
                    FlagFollow(o);
                    DrawObject?.Invoke(o, o.Frame?.Shape(Objects.Data), Mirror(o.Dir));
                    return OM.Drawn;
            }
            return Objects.DefaultHandler(o, msg, arg);
        }

        /// <summary>0x439DA3 TroopShapeObjectProcess.</summary>
        static int FollowerHandler(Obj o, int msg, int arg)
        {
            switch (msg)
            {
                case OM.Allocate: o.AnimCounter = 0; return 1;
                case OM.Tick:
                {
                    var l = Objects.FromId(o.Link);
                    if (l == null || !l.Live) { Objects.Free(o); return 1; }
                    o.X = l.X; o.Y = l.Y; o.Z = l.Z; o.Dir = l.Dir;
                    return 1;
                }
                case OM.Draw: return OM.Drawn;
            }
            return Objects.DefaultHandler(o, msg, arg);
        }

        /// <summary>0x40E515: touch callback on the map.</summary>
        public static void Touch(Obj mover, Obj other)
        {
            mover.Handler(mover, OM.Toucher, Objects.IdOf(other));
            other.Handler(other, OM.Touched, Objects.IdOf(mover));
        }

        // ---- battle results on troops 0x439141 ---------------------------------------------------------------

        public static void BattleResult(Troop t, int code)
        {
            switch (code)
            {
                case 2:
                    t.State |= 2; t.State &= unchecked((ushort)~4); t.Immunity = 20; t.StateTimer = 240;
                    FlagFollow(t.FlagObj);
                    if (TroopCount(t, 1) < 1) throw new InvalidOperationException("ErrorMsg 72");
                    break;
                case 4:
                case 0x10:
                    t.State |= 4; t.State &= unchecked((ushort)~0x22); t.Immunity = 60;
                    t.StateTimer = (short)(Rng.Rand(10) + 120); t.Losses += 1;
                    if (code == 4)
                    {
                        t.Money = (int)((uint)((Rng.Rand(2000) + 4000) * (uint)t.Money) / 10000);
                        var c = StrategicAi.RetreatCity(t);
                        if (c == null) throw new InvalidOperationException("ErrorMsg 71");
                        SetDest(t, c);
                        FixLeader(t);
                        if (t.Strategist == null || t.Strategist.Troop != t || t.Strategist.Status != 1) StrategicAi.PickTroopStrategist(t);
                    }
                    FlagFollow(t.FlagObj);
                    if (TroopCount(t, 1) < 1) throw new InvalidOperationException(code == 4 ? "ErrorMsg 73" : "ErrorMsg 74");
                    break;
                case 8: Destroy(t); break;
            }
        }

        /// <summary>0x438FA2.</summary>
        static void FixLeader(Troop t)
        {
            if (t.Leader != null && t.Leader.Troop == t && t.Leader.Status == 1) return;
            foreach (var g in t.Members) if (g.Status == 1) { t.Leader = g; return; }
            throw new InvalidOperationException("ErrorMsg 70");
        }

        // ---- map entry / exit --------------------------------------------------------------------------------

        /// <summary>Object part of 0x41AC66 plus the officer fix-ups; the scene does the rest.</summary>
        public static void Enter(bool firstEntry)
        {
            foreach (var k in Sc.Kings) k.Banner = Objects.Create(-100, -100, 0, 0, FlagDef(k));
            foreach (var t in Sc.Troops.ToArray())
            {
                if (t.King == null) continue;
                t.Obj = Objects.Create(t.X, t.Y, 0, 0x80, 51);
                if (t.Obj == null) continue;
                t.Obj.User = t;
                t.FlagObj = Objects.Create(t.X, t.Y - 0x18, 0, 0, FlagDef(t.King));
                if (t.FlagObj != null) { t.FlagObj.Link = Objects.IdOf(t.Obj); FlagFollow(t.FlagObj); }
                t.Obj.Handler(t.Obj, OM.SetTarget, 0);
            }
            foreach (var c in Sc.Cities)
            {
                if (c.Governor != null && (c.Governor.Status & 1) == 0) SetGovernor(c, BestGovernor(c));
                if (c.Governor != null)
                {
                    bool playerGov = c.Governor.King == Player;
                    if (!playerGov || firstEntry || c.Strategist == null || (c.Strategist.Status & 1) == 0) PickWise(c);
                }
            }
        }

        /// <summary>0x41AE62.</summary>
        public static void Leave()
        {
            foreach (var k in Sc.Kings) { Objects.Free(k.Banner); k.Banner = null; }
            Objects.FreeAll();
            foreach (var t in Sc.Troops) { t.Obj = null; t.FlagObj = null; }
        }
    }
}
