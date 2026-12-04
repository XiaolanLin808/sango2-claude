using System;
using System.Collections.Generic;
using Sango2.Game.Model;
using Texts = Sango2.Data.ExeStrings;

namespace Sango2.Game.Map
{
    /// <summary>Battle slot (0x48 bytes, SPEC_WARPREP_SAVE_END §2.3).</summary>
    public sealed class Slot
    {
        public General Gen;
        public int State;          // 0 available, 2 out, 3 captured, 5 dead, 6 defects, 7 ruler escapes
        public int Exp;
        public int Array, Row;
        public int SolA, SolB, MaxHP, MaxMP, HP, MP, Spirit;   // snapshot
        public int Defense, Flags, FatigueGrade, ExpBonus, Wise;
        public General Strategist;
    }

    /// <summary>Battle side (0x460 bytes; A 0x4A8160, B 0x4A85C0).</summary>
    public sealed class Side
    {
        public readonly List<Slot> Slots = new List<Slot>();
        public int Cursor, Kind, Defense, Result;
        public Troop Troop;
        public City City;
        public General Strategist;
        public int Wise;
        public int Count => Slots.Count;
    }

    /// <summary>Encounter queue, auto-resolve and battle outcome (SPEC_STRATEGY_MAP §8).</summary>
    public static class Encounters
    {
        struct Rec { public int KindA; public object A; public int IdA; public Troop B; public int IdB; }
        static readonly Rec[] Q = new Rec[16];
        public static int Count;                         // 0x4A6460
        public static readonly Side A = new Side(), B = new Side();
        public static Side PlayerSide, EnemySide;       // 0x4A668C / 0x4A6690
        public static int Battlefield;                   // 0x4A6694
        public static bool PendingReport;                // 0x4A645C != 0
        static int _pendingKind;

        static GameState St => Session.State;
        static King Player => St.Player;

        /// <summary>Starts a player battle (0x40EAB8 / 0x40EC0A); the scene provides the battlefield lookup.</summary>
        public static Func<int, int, City, int> BattlefieldAt = (x, y, c) => 5;

        static bool Queued(object p)
        {
            for (int i = 0; i < Count; i++) if (Q[i].A == p || Q[i].B == p) return true;
            return false;
        }

        /// <summary>0x40E86F.</summary>
        public static void QueueTroops(Troop a, Troop b)
        {
            if (a.King != b.King && Count < 16 && !Queued(a) && !Queued(b))
                Q[Count++] = new Rec { KindA = 2, A = a, IdA = a.Id, B = b, IdB = b.Id };
        }

        /// <summary>0x40E951.</summary>
        public static void QueueCity(Troop t, City c)
        {
            if (t.King != c.Owner && Count < 16 && !Queued(t) && !Queued(c))
                Q[Count++] = new Rec { KindA = 1, A = c, IdA = 0, B = t, IdB = t.Id };
        }

        /// <summary>0x41152C ResolveEncounters.</summary>
        public static void Resolve()
        {
            var pool = St.Sc.TroopPool;
            int player = -1;
            bool auto = (MapWorld.CheatFlags & MapWorld.FlagAuto) != 0;
            for (int i = 0; i < Count; i++)
            {
                var r = Q[i];
                if (r.KindA == 1)
                {
                    var c = (City)r.A; var t = r.B;
                    if (pool.ById(r.IdB) == null) continue;
                    t.Assaulting = c;
                    if ((c.Owner == Player || t.King == Player) && !auto) player = i;
                    else AutoCity(c, t);
                }
                else
                {
                    if (pool.ById(r.IdA) == null || pool.ById(r.IdB) == null) continue;
                    var a = (Troop)r.A; var b = r.B;
                    a.Assaulting = null; b.Assaulting = null;
                    if ((a.King == Player || b.King == Player) && !auto) player = i;
                    else AutoField(a, b);
                }
            }
            if (player >= 0)
            {
                var r = Q[player];
                if (r.KindA == 1) StartCityBattle((City)r.A, r.B); else StartFieldBattle((Troop)r.A, r.B);
            }
            Count = 0;
        }

        // ---- sides 0x446B52 / 0x446D4E ----------------------------------------------------------------------

        static int ArrayBit(General g)
        {
            int a = g.BattleArray;   // 0x429DD8(gen+0xAB): bit index of the current array, -1 if none
            for (int i = 0; i < 16; i++) if ((a & (1 << i)) != 0) return i;
            return -1;
        }

        static void Fill(Side s, IEnumerable<General> members, General first)
        {
            s.Slots.Clear();
            foreach (var g in members)
            {
                if (g.Status != 1) continue;
                s.Slots.Add(new Slot
                {
                    Gen = g, State = 0, Exp = 0, Array = ArrayBit(g), Row = 0,
                    SolA = g.Infantry, SolB = g.Cavalry, MaxHP = g.MaxHP, MaxMP = g.MaxMP, HP = g.HP, MP = g.MP, Spirit = g.Spirit,
                });
            }
            for (int i = 1; i < s.Slots.Count; i++)
                if (s.Slots[i].Gen == first) { var t = s.Slots[0]; s.Slots[0] = s.Slots[i]; s.Slots[i] = t; break; }
            s.Cursor = 0; s.Result = 0;
        }

        public static void FillCity(City c, Side s)
        {
            Fill(s, c.Members, c.Governor);
            s.Kind = 1; s.Defense = c.Defense; s.City = c; s.Troop = null;
            s.Strategist = c.Strategist; s.Wise = WiseOf(c.Strategist);
        }

        public static void FillTroop(Troop t, Side s)
        {
            Fill(s, t.Members, t.Leader);
            s.Kind = 2; s.Defense = 0; s.Troop = t; s.City = null;
            s.Strategist = t.Strategist; s.Wise = WiseOf(t.Strategist);
        }

        static int WiseOf(General g) => g == null ? 0 : g.WiseSkills[g.WiseIndex & 7];   // 0x406AE7

        // ---- player battle start ----------------------------------------------------------------------------

        public static Action<int, int> RunBattleScript = (x, y) => { };

        static byte[] Fmt(byte[] f, params object[] a) => Big5Printf.Format(f, a);

        static void StartCityBattle(City city, Troop troop)
        {
            Battlefield = BattlefieldAt(city.X, city.Y, city);
            FillCity(city, A); FillTroop(troop, B);
            byte[] msg;
            if (city.Owner == Player) { PlayerSide = A; EnemySide = B; msg = Fmt(Texts.CityAttacked, city.Name, troop.King.Name); }
            else
            {
                PlayerSide = B; EnemySide = A;
                msg = Fmt(city.Flags == 2 ? Texts.AttackPass : Texts.AttackCity, troop.Leader.Name, city.Name);
            }
            MapWorld.Message(Player.Ruler, msg);
            MapWorld.ExitReq = 2;
            _pendingKind = 1; PendingReport = true;
            RunBattleScript(troop.X, troop.Y);
        }

        static void StartFieldBattle(Troop t1, Troop t2)
        {
            Battlefield = BattlefieldAt((t1.X + t2.X) / 2, (t1.Y + t2.Y) / 2, null);
            FillTroop(t1, A); FillTroop(t2, B);
            byte[] msg;
            if (t1.King == Player) { PlayerSide = A; EnemySide = B; msg = Fmt(Texts.Met, t1.Leader.Name, t2.King.Name); }
            else { PlayerSide = B; EnemySide = A; msg = Fmt(Texts.Met, t2.Leader.Name, t1.King.Name); }
            MapWorld.Message(Player.Ruler, msg);
            MapWorld.ExitReq = 2;
            _pendingKind = 2; PendingReport = true;
            RunBattleScript(t1.X, t1.Y);
        }

        /// <summary>0x410199, called on map entry after a player battle.</summary>
        public static void ApplyPlayerResult()
        {
            PendingReport = false;
            var city = A.City;
            int res = A.Result == 2 ? 1 : B.Result == 2 ? 2 : 0;
            ApplyOutcome(A, B, res);
            var ta = A.Troop; var tb = B.Troop;
            if (A.Kind == 1)
            {
                if (res == 0) MapWorld.BattleResult(tb, 4);
                else if (res == 1) { CityDamaged(city); MapWorld.BattleResult(tb, MapWorld.TroopCount(tb, 1) < 1 ? 8 : 4); }
                else { CityCaptured(city); MapWorld.EnterCity(tb, city); }
            }
            else
            {
                if (res == 0) { MapWorld.BattleResult(ta, 4); MapWorld.BattleResult(tb, 4); }
                else if (res == 1) { MapWorld.BattleResult(ta, 2); MapWorld.BattleResult(tb, MapWorld.TroopCount(tb, 1) < 1 ? 8 : 4); }
                else { MapWorld.BattleResult(ta, MapWorld.TroopCount(ta, 1) < 1 ? 8 : 4); MapWorld.BattleResult(tb, 2); }
            }
        }

        // ---- auto-resolve 0x40FE5F / 0x40FFE9 ---------------------------------------------------------------

        static void AutoCity(City city, Troop troop)
        {
            FillCity(city, A); FillTroop(troop, B);
            int res;
            if (Rng.Rand(4) != 0 && troop.Skirmishes < 3) { troop.Skirmishes++; res = Skirmish(A, B); }
            else res = AutoBattle(A, B);
            if (res == 1) DecideCaptives(A, B, false);
            ApplyOutcome(A, B, res);
            if (res == 2) { CityCaptured(A.City); MapWorld.EnterCity(troop, city); }
            else { CityDamaged(A.City); MapWorld.BattleResult(troop, MapWorld.TroopCount(troop, 1) < 1 ? 8 : 4); }
        }

        static void AutoField(Troop t1, Troop t2)
        {
            FillTroop(t1, A); FillTroop(t2, B);
            int res;
            if (Rng.Rand(4) != 0 && t1.Skirmishes < 3 && t2.Skirmishes < 3) { t1.Skirmishes++; t2.Skirmishes++; res = Skirmish(A, B); }
            else res = AutoBattle(A, B);
            if (res == 1) DecideCaptives(A, B, false);
            ApplyOutcome(A, B, res);
            if (res == 0) { MapWorld.BattleResult(t1, 4); MapWorld.BattleResult(t2, 4); }
            else if (res == 1) { MapWorld.BattleResult(t1, 2); MapWorld.BattleResult(t2, MapWorld.TroopCount(t2, 1) < 1 ? 8 : 4); }
            else { MapWorld.BattleResult(t1, MapWorld.TroopCount(t1, 1) < 1 ? 8 : 4); MapWorld.BattleResult(t2, 2); }
        }

        static bool HasFighter(Side s) { foreach (var e in s.Slots) if (e.State == 0) return true; return false; }

        /// <summary>0x410368.</summary>
        static void NextFighter(Side s)
        {
            int n = s.Count; if (n == 0) return;
            for (int k = 1; k <= n; k++)
            {
                int i = (s.Cursor + k) % n;
                if (i == s.Cursor) return;
                if (s.Slots[i].State == 0) { s.Cursor = i; return; }
            }
        }

        /// <summary>0x410A5A.</summary>
        static Slot PickFighter(Side s)
        {
            if (!HasFighter(s)) return null;
            int n = Rng.Rand(10) + 5;
            for (int i = 0; i < n; i++) NextFighter(s);
            return s.Slots[s.Cursor];
        }

        /// <summary>0x410A5A for war prep.</summary>
        public static void PickFighterPublic(Side s) => PickFighter(s);

        /// <summary>0x41123A: 0 draw, 1 S1 won, 2 S2 won.</summary>
        static int AutoBattle(Side s1, Side s2)
        {
            bool can1 = !(s1.Kind == 2 && s1.Troop.Losses > 1), can2 = !(s2.Kind == 2 && s2.Troop.Losses > 1);
            var f1 = PickFighter(s1); var f2 = PickFighter(s2);
            while (f1 != null && f2 != null)
            {
                Duel(f1, f2);
                if (f1.State == 2 && !can1) f1.State = 3;
                if (f2.State == 2 && !can2) f2.State = 3;
                f1 = PickFighter(s1); f2 = PickFighter(s2);
            }
            if (f1 == null && f2 == null) return 0;
            if (f1 == null) { WinnerBonus(s2, s1); return 2; }
            WinnerBonus(s1, s2); return 1;
        }

        /// <summary>0x410989.</summary>
        static void WinnerBonus(Side w, Side l)
        {
            int sum = 0; foreach (var e in l.Slots) sum += e.Gen.Level;
            if (w.Count == 0) return;
            foreach (var e in w.Slots) e.Exp += (sum << 5) / w.Count;
        }

        static void Duel(Slot a, Slot b)
        {
            if (SkillPhase(a, b)) { ArmyClash(a, b); if (SoldiersVsGeneral(a, b)) FinalDuel(a, b); }
        }

        /// <summary>0x410AC1.</summary>
        static bool SkillHit(General att, General def)
        {
            if (att.MP > 29)
            {
                att.MP -= 30;
                int dmg = att.Int * 20 / 100;
                int sol = def.Infantry + def.Cavalry;
                if (dmg < sol) { int k = def.Cavalry * dmg / sol; def.Cavalry -= (short)k; def.Infantry -= (short)(dmg - k); }
                else
                {
                    def.Cavalry = 0; def.Infantry = 0;
                    def.HP -= (short)((dmg - sol) * def.MaxHP / 100);
                    if (def.HP < 1) return false;
                }
            }
            return true;
        }

        static bool SkillPhase(Slot a, Slot b)
        {
            if ((Rng.Next() & 1) == 0)
            {
                if (!SkillHit(b.Gen, a.Gen)) { Outcome(b, a, 1, -1); return false; }
                if (!SkillHit(a.Gen, b.Gen)) { Outcome(a, b, 1, -1); return false; }
            }
            else
            {
                if (!SkillHit(a.Gen, b.Gen)) { Outcome(a, b, 1, -1); return false; }
                if (!SkillHit(b.Gen, a.Gen)) { Outcome(b, a, 1, -1); return false; }
            }
            return true;
        }

        static int Power(General g) => g.Infantry + 2 * g.Cavalry;

        /// <summary>0x410CA3.</summary>
        static void ArmyClash(Slot a, Slot b)
        {
            var ga = a.Gen; var gb = b.Gen;
            int pa = Power(ga), pb = Power(gb);
            if (pa == 0 && pb == 0) return;
            if (pa * 100 < pb * 100) Clash(ga, gb, pa, pb); else Clash(gb, ga, pb, pa);
        }

        static void Clash(General loser, General winner, int pl, int pw)
        {
            loser.Infantry = 0; loser.Cavalry = 0;
            int c = pl * winner.Cavalry / pw, i = pl - 2 * c;
            winner.Cavalry = (short)Math.Max(winner.Cavalry - c, 0);
            winner.Infantry = (short)Math.Max(winner.Infantry - i, 0);
        }

        /// <summary>0x410E7C.</summary>
        static bool ArmyVsGeneral(General gs, General gg)
        {
            int p = Power(gs);
            int d = p * 20 * (75 - gg.Str / 2) / 100;
            if (d < gg.HP) { gs.Infantry = 0; gs.Cavalry = 0; gg.HP -= (short)d; return true; }
            int k = d == 0 ? 0 : gg.HP * p / d;
            int c = p == 0 ? 0 : gs.Cavalry * k / p, i = k - 2 * c;
            gs.Cavalry = (short)Math.Max(gs.Cavalry - c, 0);
            gs.Infantry = (short)Math.Max(gs.Infantry - i, 0);
            gg.HP = 0;
            return false;
        }

        /// <summary>0x410F9A.</summary>
        static bool SoldiersVsGeneral(Slot a, Slot b)
        {
            if (Power(a.Gen) < 1)
            {
                if (Power(b.Gen) < 1) return true;
                var t = a; a = b; b = t;
            }
            if (ArmyVsGeneral(a.Gen, b.Gen)) return true;
            int p = Power(a.Gen), r = Rng.Rand(50), thr = Math.Min(Math.Max(p, 10), 40);
            Outcome(a, b, r < thr ? 1 : 2, -1);
            return false;
        }

        /// <summary>0x4110C8.</summary>
        static void FinalDuel(Slot a, Slot b)
        {
            if (a.Gen.HP < b.Gen.HP) { var t = a; a = b; b = t; }
            int d = a.Gen.HP - b.Gen.HP, m = d < 17 ? 16 : d;
            if (a.Gen.HP > m) a.Gen.HP = (short)m;
            uint r = Rng.Next();
            b.Gen.HP = (short)((r & 7) * 2);
            Outcome(a, b, (r & 7) == 0 ? 1 : 2, -1);
        }

        /// <summary>0x4114C6.</summary>
        static int Skirmish(Side s1, Side s2)
        {
            while (true)
            {
                var f1 = PickFighter(s1); var f2 = PickFighter(s2);
                if (f1 == null || f2 == null) return 0;
                Attrition(f1, f2);
            }
        }

        static void Attrition(Slot a, Slot b)
        {
            foreach (var g in new[] { a.Gen, b.Gen })
            {
                g.Cavalry = (short)((Rng.Rand(5) + 85) * g.Cavalry / 100);
                g.Infantry = (short)((Rng.Rand(5) + 85) * g.Infantry / 100);
                g.MP = (short)((Rng.Rand(20) + 70) * g.MP / 100);
                g.HP = (short)((Rng.Rand(20) + 70) * g.HP / 100);
            }
            Outcome(a, b, 4, -1);
        }

        /// <summary>0x41048D Outcome.</summary>
        public static void Outcome(Slot win, Slot lose, int kind, int fatigueArg)
        {
            var gw = win.Gen; var gl = lose.Gen;
            int xw = Math.Max(0, (lose.SolA - gl.Infantry) * 6 + (lose.SolB - gl.Cavalry) * 12);
            int xl = Math.Max(0, (win.SolA - gw.Infantry) * 6 + (win.SolB - gw.Cavalry) * 12);
            switch (kind)
            {
                case 1: xw += Sar7(gl.Level * 0x1980); xl /= 2; lose.State = 3; Record(gw, 1); Record(gl, -1); break;
                case 2: xw += gl.Level * 34; xl += Sar7(gw.Level * 0x440); lose.State = 2; Record(gw, 1); Record(gl, -1); break;
                case 3: case 4:
                    xw += gl.Level * 34 / 2; xl += gw.Level * 34 / 2; win.State = 2; lose.State = 2; Record(gw, 0); Record(gl, 0); break;
                case 5: xw += gl.Level * 34 / 2; xl += gw.Level * 34 / 2; lose.State = 6; Record(gw, 1); Record(gl, 0); break;
            }
            if (kind == 4) { xw <<= 1; xl <<= 1; }
            Restore(win, gw); Restore(lose, gl);
            int bse = (fatigueArg == -1 ? Rng.Rand(8) : fatigueArg / 10) + 15;
            int fw = (win.Flags & 0x1000) != 0 ? FatigueScale(bse, win.FatigueGrade) : bse;
            int fl = (lose.Flags & 0x1000) != 0 ? FatigueScale(bse, lose.FatigueGrade) : bse;
            gw.Tire = (short)Math.Min(gw.Tire + fw, 100); gl.Tire = (short)Math.Min(gl.Tire + fl, 100);
            if ((win.Flags & 0x2000) != 0) xw = xw * (win.ExpBonus + 100) / 100;
            if ((lose.Flags & 0x2000) != 0) xl = xl * (lose.ExpBonus + 100) / 100;
            win.Exp += xw; lose.Exp += xl;
        }

        /// <summary>Arithmetic shift right by 7 with the round-toward-zero bias.</summary>
        static int Sar7(int v) => (v + ((v >> 31) & 0x7F)) >> 7;

        static void Restore(Slot e, General g)
        {
            g.Spirit = (short)e.Spirit;
            if (e.MaxHP < g.MaxHP && e.HP < g.HP) g.HP = (short)e.HP;
            if (e.MaxMP < g.MaxMP && e.MP < g.MP) g.MP = (short)e.MP;
            g.MaxHP = (short)e.MaxHP; g.MaxMP = (short)e.MaxMP;
            if (g.HP > g.MaxHP) g.HP = g.MaxHP;
            if (g.MP > g.MaxMP) g.MP = g.MaxMP;
        }

        static int FatigueScale(int v, int g)
        {
            switch (g)
            {
                case 1: return v * 150 / 100; case 2: return v * 200 / 100; case 3: return v * 250 / 100;
                case -1: return v * 75 / 100; case -2: return v * 50 / 100; case -3: return v * 30 / 100;
            }
            return v;
        }

        /// <summary>0x4084C9.</summary>
        public static void Record(General g, int r)
        {
            if (r == 1) { g.Wins++; g.Streak++; if (g.BestStreak < g.Streak) g.BestStreak = g.Streak; }
            else if (r == -1) { g.Losses++; g.Streak = 0; }
            else g.Streak = 0;
        }

        // ---- applying the outcome 0x40FA92 -------------------------------------------------------------------

        public static void ApplyOutcome(Side s1, Side s2, int res)
        {
            foreach (var e in s1.Slots) Award(e, !(res == 2 && (e.State == 3 || e.State == 5 || e.State == 6)));
            foreach (var e in s2.Slots) Award(e, !(res == 1 && (e.State == 3 || e.State == 5 || e.State == 6)));
            if (res != 0)
            {
                foreach (var e in s1.Slots)
                {
                    var g = e.Gen;
                    g.Spirit += (short)(res == 1 ? 5 : -10);
                    g.Loyalty += (short)(res == 1 ? 3 : -(10 - g.Constancy));
                    Clamp(g);
                }
                foreach (var e in s2.Slots)
                {
                    var g = e.Gen;
                    g.Spirit += (short)(res == 2 ? 5 : -10);
                    g.Loyalty += (short)(res == 2 ? 3 : -2 * (10 - g.Constancy));
                    Clamp(g);
                }
                var k1 = s1.Count > 0 ? s1.Slots[0].Gen.King : null; var k2 = s2.Count > 0 ? s2.Slots[0].Gen.King : null;
                if (res == 1) { KingWin(k1); KingLose(k2); } else { KingLose(k1); KingWin(k2); }
            }
            if (s1.Kind == 1)
            {
                if (res == 1) CityWonFate(s1, s2); else if (res == 2) TroopWonCityFate(s2, s1);
            }
            else
            {
                if (res == 1) FieldFate(s1, s2); else if (res == 2) FieldFate(s2, s1);
            }
        }

        static void Award(Slot e, bool msg)
        {
            var g = e.Gen;
            g.Exp += e.Exp * 2;
            if (g.King != null) g.King.YearCounter += e.Exp * 2;
            Rules.LevelUp(g, Player, msg && (MapWorld.CheatFlags & MapWorld.FlagAuto) == 0, LevelMessage);
        }

        public static Action<General, int, int> LevelMessage;

        static void Clamp(General g)   // 0x40856A
        {
            g.Tire = (short)Math.Max(0, Math.Min(100, (int)g.Tire));
            g.Spirit = (short)Math.Max(0, Math.Min(100, (int)g.Spirit));
            g.Loyalty = (short)Math.Max(0, Math.Min(100, (int)g.Loyalty));
        }

        static void KingWin(King k)
        {
            if (k == null) return;
            foreach (var g in k.Generals) if (g.Status == 1) { g.Loyalty += 1; g.Spirit += 1; Clamp(g); }
        }

        static void KingLose(King k)
        {
            if (k == null) return;
            foreach (var g in k.Generals) if (g.Status == 1) { g.Loyalty -= (short)((8 - g.Constancy) / 2); g.Spirit -= 2; Clamp(g); }
        }

        // ---- captives and fates ------------------------------------------------------------------------------

        /// <summary>0x40452E.</summary>
        public static void DecideCaptives(Side win, Side lose, bool showMsg)
        {
            bool any = false; foreach (var e in lose.Slots) if (e.State == 3) any = true;
            if (!any) return;
            var wk = win.Count > 0 ? win.Slots[0].Gen.King : null;
            foreach (var e in lose.Slots)
            {
                if (e.State != 3) continue;
                var g = e.Gen;
                if (Rules.IsRuler(g) && g.King == Player) { e.State = 5; continue; }
                if (RulerCanFlee(g, g.City)) { e.State = 7; continue; }
                if (wk != null && wk.Cities.Count > 0 && StrategicAi.Yields(wk, g))
                {
                    e.State = 6;
                    if (showMsg) MapWorld.Message(Player.Ruler, Fmt(Texts.Defected, g.Name));
                }
                else
                {
                    Rng.Rand(100);
                    e.State = 2;
                    if (showMsg) MapWorld.Message(Player.Ruler, Fmt(Texts.Returned, g.Name));
                }
            }
        }

        static bool RulerCanFlee(General g, City city)
        {
            if (!Rules.IsRuler(g) || g.King == Player) return false;
            foreach (var c in g.King.Cities) if (c != city) return true;
            return false;
        }

        static void Kill(General g) { Scenario.ClearKing(g); g.Status = GenStatus.Gone; }

        static void CityWonFate(Side cityS, Side troopS)
        {
            var city = cityS.City;
            foreach (var e in troopS.Slots)
            {
                if (e.State == 5) Kill(e.Gen);
                else if (e.State == 6) JoinKing(e.Gen, city.Owner, null, city);
                else if (e.State == 7) StrategicAi.RulerFlee(e.Gen.King, null);
            }
        }

        static void TroopWonCityFate(Side troopS, Side cityS)
        {
            var troop = troopS.Troop; var city = cityS.City;
            foreach (var e in cityS.Slots)
            {
                if (e.State == 5) Kill(e.Gen);
                else if (e.State == 6) JoinKing(e.Gen, troop.King, null, city);
                else if (e.State == 7) StrategicAi.RulerFlee(e.Gen.King, city);
            }
        }

        static void FieldFate(Side winS, Side loseS)
        {
            var troop = winS.Troop;
            foreach (var e in loseS.Slots)
            {
                if (e.State == 5) Kill(e.Gen);
                else if (e.State == 6) JoinKing(e.Gen, troop.King, troop, null);
                else if (e.State == 7) StrategicAi.RulerFlee(e.Gen.King, null);
            }
        }

        /// <summary>0x40EEAA JoinKing.</summary>
        static void JoinKing(General g, King king, Troop troop, City city)
        {
            if (city == null)
            {
                if (troop != null)
                {
                    var tmp = new List<City>();
                    StrategicAi.AllCities(king, tmp, 1);
                    city = troop.Origin ?? (tmp.Count > 0 ? tmp[0] : null);
                    if (city == null) return;   // the original dereferences NULL here (§8.6 Q4)
                    if (city.Owner == null) Scenario.SetCityKing(city, king);
                }
            }
            else Scenario.SetCityKing(city, king);
            if (g.Loyalty > 49) g.Loyalty = (short)(g.Loyalty * 2 / 3);
            Scenario.SetKing(g, king);
            var t = TroopOps.CreateInCity(St.Sc, g, city);
            if (t == null) return;
            t.Strategist = g;
            MapWorld.CreateObjects(t, true);
            TroopOps.SetKing(t, king);
        }

        /// <summary>0x40F607.</summary>
        static void CityDamaged(City c)
        {
            c.Population -= 2 * (int)((uint)((Rng.Rand(200) + 500) * (uint)c.Population) / 10000);
            c.Defense -= 2 * (int)((uint)((Rng.Rand(200) + 500) * (uint)c.Defense) / 10000);
            Scenario.UpdateCapacity(c);
        }

        /// <summary>0x40F692.</summary>
        static void CityCaptured(City c)
        {
            int n = MapWorld.CityCount(c, 1);
            var l = MapWorld.CityGenList(c, 1, 0);
            var dest = StrategicAi.EvacuationCity(c);
            c.Money = (int)((uint)((Rng.Rand(2000) + 3000) * (uint)c.Money) / 10000);
            c.Population -= 2 * (int)((uint)((Rng.Rand(500) + 1500) * (uint)c.Population) / 10000);
            c.Defense -= 2 * (int)((uint)((Rng.Rand(500) + 1500) * (uint)c.Defense) / 10000);
            c.Value86 = 0; Scenario.UpdateCapacity(c);
            MapWorld.SelCity = c;
            for (int i = 0; i < n; )
            {
                int k = Math.Min(5, n - i);
                var part = l.GetRange(i, k);
                var t = MapWorld.Create(c.X, c.Y, part, k, part[0], MapWorld.BestInt(part, k), 0);
                if (t != null) { MapWorld.Order(t, dest); MapWorld.BattleResult(t, 0x10); }
                i += k;
            }
            MapWorld.SetGovernor(c, null);
        }
    }
}
