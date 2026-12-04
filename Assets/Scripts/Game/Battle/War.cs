using System;
using Sango2.Data;
using Sango2.Game.Map;
using Sango2.Game.Model;

namespace Sango2.Game.Battle
{
    /// <summary>Battle-side state block (0x4A8A60 side 0 / 0x4B03A0 side 1) that the tactics write and the battle reads.</summary>
    public sealed class BattleSideState
    {
        public int Advance64;     // +0x64 0x43A0C0: 1 unless 前列 or ambushed
        public int Mode68;        // +0x68 1 逼近, 2 surrounded, 3 surrounding, 4 ambushed
        public int Atk70 = 150;   // +0x70 soldier attack (and defence via the enemy's value)
        public int GenAtk74;      // +0x74 general attack bonus (強化武將)
        public int Flags84;       // +0x84 tactic flags
        public int Val88, Val8C;  // +0x88 recover/keep-power amount, +0x8C its timer
        public int Charge90;      // +0x90 charge speed delta

        public void Reset() { Advance64 = 0; Mode68 = 0; Atk70 = 150; GenAtk74 = 0; Flags84 = 0; Val88 = Val8C = 0; Charge90 = 0; }
    }

    /// <summary>
    /// War preparation rules (game state 4, SPEC_WARPREP_SAVE_END §3.A) and the battle hand-off (0x43A1C4).
    /// P = <see cref="Encounters.PlayerSide"/>, E = <see cref="Encounters.EnemySide"/>. State here outlives the
    /// scene: the original re-enters state 4 after every duel.
    /// </summary>
    public static class War
    {
        public static int Phase;              // 0x4A8144
        public static Slot DuelP, DuelE;      // 0x4A8A24 / 0x4A8A20
        public static int DuelCount;          // 0x4A8A1C
        public static int ResultCode;         // 0x4B4C34, written by the battle
        public static int BattleTimer = -1;   // 0x4AC35C as seen by 0x443F2A ((0x2E68 - t) / 0x78), -1 = unknown

        // Battle hand-off globals (0x43A1C4).
        public static readonly int[] Form = new int[2];                      // 0x4A6674 / 0x4A6678
        public static readonly int[] BaseForm = new int[2];                  // 0x4B4C2C / 0x4A8A30 (before the variant offset)
        public static readonly General[] Fighter = new General[2];           // 0x4A664C / 0x4A6650
        public static readonly Slot[] FighterSlot = new Slot[2];             // 0x4A6654 / 0x4A6658
        public static readonly BattleSideState[] S = { new BattleSideState(), new BattleSideState() };
        public static readonly byte[][] TacticText = { Array.Empty<byte>(), Array.Empty<byte>() };   // 0x4A80C0 / 0x4A8100

        public static Side P => Encounters.PlayerSide;
        public static Side E => Encounters.EnemySide;
        static GameDb Db => Session.Db;
        static King Player => Session.State.Player;

        public static Action<General, byte[]> Message = (g, t) => { };   // 0x4347B6 channel 0, face of g
        public static Func<bool> MessagesBusy = () => false;              // 0x43451F
        public static Action<int, int> RunScript = (id, arg) => Script.Vm.Run(0, id, arg);    // 0x41F740

        /// <summary>0x446A90: a new war is starting (map side).</summary>
        /// <summary>0x446A90: the battlefield files, then phase 2.</summary>
        public static void Begin()
        {
            var data = Session.Data;
            Engine.BattleState.ChooseField(Db, Encounters.Battlefield,
                n => data == null || data.Pak.Contains(n.StartsWith("SHAPE\\", StringComparison.OrdinalIgnoreCase) ? n : "SHAPE\\" + n));
            DuelP = DuelE = null;
            Phase = 2;
        }

        // ---- helpers -----------------------------------------------------------------------------------------

        public static bool AnyAvailable(Side s) { foreach (var e in s.Slots) if (e.State == 0) return true; return false; }   // 0x410A1B
        public static bool HasCaptured(Side s) { foreach (var e in s.Slots) if (e.State == 3) return true; return false; }    // 0x40F065
        public static int CountAvail(Side s) { int n = 0; foreach (var e in s.Slots) if (e.State == 0) n++; return n; }       // 0x446F73
        public static int SoldiersAvail(Side s)                                                                                // 0x446FBE
        {
            int n = 0; foreach (var e in s.Slots) if (e.State == 0) n += e.Gen.Infantry + e.Gen.Cavalry; return n;
        }
        public static General MainGen(Side s) => s.Count > 0 ? s.Slots[0].Gen : null;                                         // 0x446F5A
        public static Slot CurSlot(Side s) => s.Cursor >= 0 && s.Cursor < s.Count ? s.Slots[s.Cursor] : null;                  // 0x446F45

        public static WiseDef Wise(int id) => id > 0 && id < 128 ? Db?.Wise[id] : null;
        public static int Attrib(int id) => Wise(id)?.Attrib ?? 0;
        public static int Active(int id) => Wise(id)?.Active ?? 0;
        public static int Execute(int id) => Wise(id)?.Execute ?? 0;
        public static int WiseLevel(int id) => Wise(id)?.WiseLevel ?? 0;
        public static byte[] WiseName(int id) => Wise(id)?.Name ?? Array.Empty<byte>();                                        // 0x40A52F
        public static byte[] LevelTag(int id) { int l = WiseLevel(id); return l >= 1 && l <= 3 ? ExeStrings.WiseLevelTag[l] : ExeStrings.WiseLevelTag[0]; }   // 0x40A69F

        /// <summary>0x406AE7: the strategist's current wise skill.</summary>
        public static int CurrentWise(General s) => s == null ? 0 : s.WiseSkills[s.WiseIndex & 7];

        /// <summary>0x468740.</summary>
        public static int WeightedPick(int[] w, int n)
        {
            int sum = 0; for (int i = 0; i < n; i++) sum += w[i];
            if (sum == 0) return -1;
            int r = Rng.Rand(sum);
            for (int i = 0; i < n; i++) { if (r < w[i]) return i; r -= w[i]; }
            return -1;
        }

        /// <summary>Index of the lowest set bit 0..12 (0x4491AC), -1 if none.</summary>
        public static int ForceIndex(uint bits) { for (int i = 0; i <= 12; i++) if ((bits & (1u << i)) != 0) return i; return -1; }

        /// <summary>0x406622: 3 = 弓/弩 (long range), 2 = 鍊/飛, 1 = others (table 0x4862B0 dwords [3]/[4]).</summary>
        public static int ForceClass(uint bits)
        {
            int i = ForceIndex(bits);
            if (i == 3 || i == 11) return 3;
            if (i == 4 || i == 5) return 2;
            return 1;
        }

        static readonly int[,] TerrainBonusTable =
        {
            { 0,0,0,10,0,0,0,-8,0,-5,0,0,0 }, { 0,0,0,10,0,0,0,-8,0,-5,0,0,0 }, { 0,0,0,10,0,0,0,-8,0,-5,0,0,0 },
            { 0,-2,-5,25,-5,15,5,-24,-5,0,0,10,6 }, { 2,15,13,4,9,6,-6,12,13,-5,6,3,5 }, { 3,13,12,5,10,6,-9,7,12,-4,5,3,5 },
            { 7,-8,-3,-15,-5,-11,4,12,-6,13,7,-5,-11 }, { 5,-4,-3,-25,-10,-12,4,10,-9,11,14,-10,-13 },
            { -14,-7,-6,-21,11,-11,-18,14,6,24,-10,-8,12 }, { -8,-6,-7,-5,-10,-5,12,-15,-10,-25,-14,-5,-12 },
            { 3,0,0,10,0,7,4,0,0,0,2,5,7 }, { 0,0,0,12,0,5,2,-9,0,-9,-9,7,0 },
        };

        /// <summary>0x4307AE: terrain bonus of a soldier type on battlefield bf (table 0x48D030).</summary>
        public static int TerrainBonus(uint force, int bf)
        {
            int i = ForceIndex(force);
            if (i < 0 || bf < 0 || bf > 11) return 0;
            return TerrainBonusTable[bf, i];
        }

        /// <summary>0x40821D: two-character names are spaced out (" 張  飛"), three get a leading space.</summary>
        public static byte[] NameWide(byte[] n)
        {
            if (n == null) return Array.Empty<byte>();
            if (n.Length == 4) return new byte[] { 0x20, n[0], n[1], 0x20, 0x20, n[2], n[3] };
            if (n.Length == 6) { var r = new byte[7]; r[0] = 0x20; Array.Copy(n, 0, r, 1, 6); return r; }
            return n;
        }

        static void Clamp3(General g)   // 0x40856A
        {
            g.Tire = (short)Math.Max(0, Math.Min(100, (int)g.Tire));
            g.Spirit = (short)Math.Max(0, Math.Min(100, (int)g.Spirit));
            g.Loyalty = (short)Math.Max(0, Math.Min(100, (int)g.Loyalty));
        }

        // ---- 0x44759E WarPrepSetup (every state-4 entry) ---------------------------------------------------

        /// <summary>Returns true when the scroll bars need re-syncing (always, except the war-over path).</summary>
        public static void Setup()
        {
            Phase &= ~2;
            if (DuelP == null || DuelE == null) { AiPick(); return; }
            int r = ResultCode;
            ApplyDuel(DuelP, DuelE, r);
            if (AnyAvailable(P) && AnyAvailable(E))
            {
                // script vars 0x4A6894..9C = DuelP.gen, DuelE.gen, DuelP.gen.king.ruler; between-duel script 6
                Script.Vm.G[7] = Script.Val.Ref(DuelP.Gen); Script.Vm.G[8] = Script.Val.Ref(DuelE.Gen);
                Script.Vm.G[9] = Script.Val.Ref(DuelP.Gen?.King?.Ruler);
                RunScript(6, r);
                AiPick();
                return;
            }
            int o = Outcome(0);
            if (o == 1) WinBonus(E, P);
            else if (o == 2) WinBonus(P, E);
            Phase = 4;
        }

        static void AiPick()
        {
            AiSetup(E, true);
            if ((MapWorld.CheatFlags & 0x100) != 0) AiSetup(P, true);
        }

        /// <summary>0x447424 + 0x41048D.</summary>
        static void ApplyDuel(Slot p, Slot e, int r)
        {
            int t = BattleTimer;
            switch (r)
            {
                case 1: Encounters.Outcome(e, p, 2, t); break;
                case 2: Encounters.Outcome(p, e, 2, t); break;
                case 4: Encounters.Outcome(e, p, 1, t); break;
                case 8: Encounters.Outcome(p, e, 1, t); break;
                case 0x100: Encounters.Outcome(e, p, 5, t); break;
                case 0x200: Encounters.Outcome(p, e, 5, t); break;
                case 0x10: Encounters.Outcome(p, e, 3, t); break;
            }
        }

        /// <summary>0x410989.</summary>
        static void WinBonus(Side w, Side l)
        {
            int sum = 0; foreach (var e in l.Slots) sum += e.Gen.Level;
            if (w.Count == 0) return;
            foreach (var e in w.Slots) e.Exp += (sum << 5) / w.Count;
        }

        static byte[] Fmt(byte[] f, params object[] a) => Big5Printf.Format(f, a);

        /// <summary>0x447037 outcome text. mode 0 after a duel, 1 retreat, 2 retreat with everyone captured.</summary>
        public static int Outcome(int mode)
        {
            int o = 0;
            if (mode == 0) { if (!AnyAvailable(P)) o |= 1; if (!AnyAvailable(E)) o |= 2; }
            else o = 1;
            if (o == 1) { P.Result = 1; E.Result = 2; }
            else if (o == 2) { P.Result = 2; E.Result = 1; }
            else if (o == 3) { P.Result = 0; E.Result = 0; }
            var sp = MainGen(P);
            var W = ExeStrings.WarOutcome;
            if (o == 3) { if (mode == 0) Message(sp, W[0]); }
            else if (o == 1)
            {
                Message(sp, W[mode == 0 ? 1 : mode == 1 ? 2 : 3]);
                if (HasCaptured(E)) Message(sp, W[4]);
                foreach (var s in P.Slots)
                {
                    if (s.State != 3) continue;
                    Message(sp, Fmt(Rules.IsRuler(s.Gen) ? W[6] : W[5], s.Gen.Name));
                }
            }
            else if (o == 2)
            {
                Message(sp, W[7]);
                if (HasCaptured(P)) Message(sp, W[8]);
                foreach (var s in E.Slots)
                {
                    if (s.State != 3) continue;
                    if (RulerEscapes(s.Gen, s.Gen.City)) { Message(sp, Fmt(W[10])); s.State = 7; }
                    else Message(sp, Fmt(W[9], s.Gen.Name));
                }
            }
            return o;
        }

        /// <summary>0x40ED3A.</summary>
        static bool RulerEscapes(General g, City city)
        {
            if (!Rules.IsRuler(g) || g.King == Player) return false;
            foreach (var c in g.King.Cities) if (c != city) return true;
            return false;
        }

        /// <summary>0x44904B 退兵 confirmed.</summary>
        public static void Retreat()
        {
            Phase = 4;
            if (P.Kind == 2 && P.Troop != null && P.Troop.Losses > 2)
            {
                foreach (var s in P.Slots) s.State = 3;
                Outcome(2);
            }
            else Outcome(1);
        }

        /// <summary>0x447520.</summary>
        public static void CapturedPenalty(Side s)
        {
            foreach (var e in s.Slots)
            {
                if (e.State != 3) continue;
                e.Gen.Loyalty += (short)((10 - e.Gen.Constancy) * -2);
                e.Gen.Spirit -= 20;
            }
        }

        // ---- computer setup 0x4042ED --------------------------------------------------------------------------

        public static void AiSetup(Side s, bool chooseWise)
        {
            PickGeneral(s, false);
            if (s.Cursor == -1) return;
            if (chooseWise) PickWise(s);
            var sl = CurSlot(s);
            if (sl != null) sl.Array = PickFormation(sl.Gen);
        }

        /// <summary>0x403D2F.</summary>
        public static void PickGeneral(Side s, bool uniform)
        {
            var w = new int[15];
            int n = Math.Min(s.Count, 15);
            for (int i = 0; i < n; i++)
            {
                var e = s.Slots[i]; if (e.State != 0) continue;
                var g = e.Gen;
                w[i] = g.HP + g.MP + g.Str + g.Int + g.Infantry + g.Cavalry;
            }
            if ((MapWorld.CheatFlags & 0x100) == 0 && w[0] > 10) w[0] = 10;
            if (uniform) for (int i = 0; i < n; i++) if (s.Slots[i].State == 0) w[i] = 10;
            s.Cursor = WeightedPick(w, n);
            if (s.Cursor >= 0 && s.Slots[s.Cursor].State != 0) Encounters.PickFighterPublic(s);
            else if (s.Cursor < 0 && AnyAvailable(s)) Encounters.PickFighterPublic(s);   // the original reads slot[-1] here
        }

        /// <summary>0x4040F3.</summary>
        static void PickWise(Side side)
        {
            var s = side.Strategist; var sl = CurSlot(side);
            if (s == null || sl == null) return;   // NULL strategist: the original would crash (open question 2)
            var g = sl.Gen;
            var w = new int[8]; int max = 0;
            for (int k = 0; k < 8; k++)
            {
                int id = s.WiseSkills[k];
                w[k] = id == 0 ? 0 : (Active(id) == 1 && g.Infantry + g.Cavalry == 0) ? 0 : Rate(id);
                max = Math.Max(max, w[k]);
            }
            for (int k = 0; k < 8; k++) if (w[k] < max / 100 * 100) w[k] = 0;
            int pick = WeightedPick(w, 8);
            if (pick == -1 || s.WiseSkills[pick] == 0)
            {
                for (int k = 0; k < 8; k++) w[k] = s.WiseSkills[k] != 0 ? Rate(s.WiseSkills[k]) : 0;
                pick = WeightedPick(w, 8);
            }
            if (pick >= 0) s.WiseIndex = (byte)pick;
            side.Wise = CurrentWise(s);
        }

        /// <summary>
        /// Wise Rate (0x40A5F7). MAGIC.INI has no Rate key, so the original reads a stale stack value that is the same
        /// for every skill: equal weights. 1 stands in for it.
        /// </summary>
        static int Rate(int id) { int r = Wise(id)?.Rate ?? 0; return r != 0 ? r : 1; }

        /// <summary>0x403E6D.</summary>
        public static int PickFormation(General g)
        {
            var w = new int[7];
            for (int i = 0; i < 7; i++) w[i] = 50;
            float mx = g.InfantryMax + g.CavalryMax;
            int cur = g.Infantry + g.Cavalry;
            float r = mx == 0f ? 0f : cur / mx;
            uint u = g.UseForce;
            w[0] += 5;
            if (r < 0.15) w[1] += 40; else if (r < 0.3) w[1] += 30; else if (r < 0.4) w[1] += 20; else if (r < 0.5) w[1] += 10;
            if (u == 4 || u == 2 || u == 0x100) w[2] += 30;
            if (cur > 50) w[2] += cur - 40;
            if (ForceClass(u) == 3) { w[2] -= 100; if (w[2] < 0) w[2] = 0; }
            if (ForceClass(u) == 3) w[3] += 150;
            if (u == 1 || u == 0x80 || u == 0x200) { w[4] += 15; w[5] += 15; w[6] += 15; }
            if (cur > 70) for (int i = 4; i < 7; i++) w[i] -= cur - 70;
            if (cur < 25) { w[4] -= 30; w[5] -= 50; w[6] -= 40; }
            for (int i = 0; i < 7; i++) { if (w[i] < 1) w[i] = 1; if ((g.BattleArrays & (1u << i)) == 0) w[i] = 0; }
            int f = WeightedPick(w, 7);
            return f == -1 ? 0 : f;
        }

        /// <summary>0x449FCD msg 8: 後選出陣 counter-pick, rolled every tick. Returns true when E's cursor was re-picked.</summary>
        public static bool CounterPick()
        {
            if (!AnyAvailable(E) || Execute(E.Wise) != 34) return false;
            if (!Gate(E.Wise, P.Wise, E.Strategist, P.Strategist)) return false;
            PickGeneral(E, true);
            return true;
        }

        // ---- 出戰 → battle start (0x448690 → 0x43A1C4) ------------------------------------------------------

        public static void StartDuel()
        {
            DuelCount++;
            DuelP = CurSlot(P); DuelP.Defense = P.Defense; DuelP.Wise = P.Wise; DuelP.Strategist = P.Strategist;
            DuelE = CurSlot(E); DuelE.Defense = E.Defense; DuelE.Wise = E.Wise; DuelE.Strategist = E.Strategist;
            BattleStart(DuelP, DuelE);
        }

        static void Snapshot(Slot s)
        {
            var g = s.Gen;
            s.SolA = g.Infantry; s.SolB = g.Cavalry; s.MaxHP = g.MaxHP; s.MaxMP = g.MaxMP; s.HP = g.HP; s.MP = g.MP; s.Spirit = g.Spirit;
            s.Flags = 0; s.FatigueGrade = 0; s.ExpBonus = 0;
        }

        static void BattleStart(Slot a, Slot b)
        {
            ResultCode = 0;
            Form[0] = a.Array; Form[1] = b.Array;
            BaseForm[0] = a.Array; BaseForm[1] = b.Array;
            FighterSlot[0] = a; Fighter[0] = a.Gen; Snapshot(a);
            FighterSlot[1] = b; Fighter[1] = b.Gen; Snapshot(b);
            S[0].Reset(); S[1].Reset();
            TacticText[0] = Array.Empty<byte>(); TacticText[1] = Array.Empty<byte>();
            ApplyTactic(0, a, b);
            ApplyTactic(1, b, a);
            if (a.Row == 1) Form[0] += 11; else if ((a.Row & 2) != 0) Form[0] += 22;
            if (b.Row == 1) Form[1] += 11; else if ((b.Row & 2) != 0) Form[1] += 22;
            S[0].Advance64 = a.Row == 1 ? 0 : (S[0].Mode68 == 4 ? 0 : 1);
            S[1].Advance64 = b.Row == 1 ? 0 : (S[1].Mode68 == 4 ? 0 : 1);
            a.Row &= ~2; b.Row &= ~2;
        }

        // ---- strategist tactics 0x44D3E0 / 0x44D450 ---------------------------------------------------------

        static int IntOf(General g) => g?.Int ?? 0;

        /// <summary>0x44D3E0.</summary>
        public static bool Gate(int wOwn, int wEnemy, General sOwn, General sEnemy)
        {
            int a1 = Attrib(wOwn), a2 = Attrib(wEnemy);
            bool contested = (a1 == 1 && wOwn == wEnemy) || (a1 == 3 && a2 == 3) || a1 == 2 || a2 == 2;
            if (contested) return IntOf(sEnemy) < IntOf(sOwn);
            return true;
        }

        static void ApplyTactic(int side, Slot own, Slot enemy)
        {
            // A side without a strategist (city with no WISE) dereferences NULL in the original; here it just fails.
            if (own.Strategist == null || !Gate(own.Wise, enemy.Wise, own.Strategist, enemy.Strategist))
            {
                TacticText[side] = ExeStrings.Tactic[0];
                return;
            }
            var X = ExeStrings.Tactic;
            var S0 = S[side]; var SE = S[side ^ 1];
            var G = Fighter[side]; var GE = Fighter[side ^ 1];
            int ex = Execute(own.Wise);
            byte[] T(byte[] f, params object[] a) => Fmt(f, a);
            int Lv(int first) => ex - first;   // 0, 1, 2 for the three levels
            switch (ex)
            {
                case 1: case 2: case 3:
                { int d = new[] { 15, 25, 40 }[Lv(1)]; GE.Spirit = (short)Math.Max(0, GE.Spirit - d); TacticText[side] = T(X[ex], d); break; }
                case 4: case 5: case 6:
                { int d = new[] { 15, 25, 40 }[Lv(4)]; G.Spirit = (short)Math.Min(100, G.Spirit + d); TacticText[side] = T(X[ex], d); break; }
                case 7: Form[side ^ 1] = 10; TacticText[side] = X[7]; break;
                case 8: Form[side] = 9; own.Row = 0; TacticText[side] = X[8]; break;
                case 9: case 10: case 11: enemy.Flags |= 0x1000; enemy.FatigueGrade += Lv(9) + 1; TacticText[side] = X[ex]; break;
                case 12: case 13: case 14: own.Flags |= 0x1000; own.FatigueGrade -= Lv(12) + 1; TacticText[side] = X[ex]; break;
                case 15: case 16: case 17:
                {
                    int d = G.MaxHP * new[] { 20, 35, 50 }[Lv(15)] / 100;
                    G.MaxHP += (short)d; G.HP += (short)d; if (G.HP > G.MaxHP) G.HP = G.MaxHP;
                    TacticText[side] = T(X[ex], d); break;
                }
                case 18: case 19: case 20:
                {
                    int d = G.MaxMP * new[] { 25, 40, 60 }[Lv(18)] / 100;
                    G.MaxMP += (short)d; G.MP += (short)d; if (G.MP > G.MaxMP) G.MP = G.MaxMP;
                    TacticText[side] = T(X[ex], d); break;
                }
                case 21: case 22: case 23: { int d = (Lv(21) + 1) * 10; S0.Atk70 += d; TacticText[side] = T(X[ex], d); break; }
                case 24: case 25: case 26: { int d = (Lv(24) + 1) * 10; SE.Atk70 -= d; TacticText[side] = T(X[ex], d); break; }
                case 27: case 28: case 29: { int d = (Lv(27) + 1) * 5; S0.Atk70 += d; SE.Atk70 -= d; TacticText[side] = T(X[ex], d); break; }
                case 30: case 31: case 32:
                { int d = new[] { 8, 15, 25 }[Lv(30)]; GE.Loyalty = (short)Math.Max(0, GE.Loyalty - d); TacticText[side] = T(X[ex], d); break; }
                case 33:
                {
                    bool ok;
                    if (Rules.IsRuler(GE)) ok = false;
                    else if (Rng.Rand(3) != 0) ok = false;
                    else if (GE.Loyalty >= 91 || GE.Constancy >= 6) ok = false;
                    else if (GE.Constancy >= 4 && Rng.Rand(2) != 0) ok = false;
                    else ok = StrategicAi.Yields(G.King, GE);
                    if (ok) { SE.Flags84 |= 0x400; TacticText[side] = X[33]; }
                    else TacticText[side] = ExeStrings.TacticFail;
                    break;
                }
                case 34: TacticText[side] = X[34]; break;
                case 35: case 36: case 37: S0.Flags84 |= 1; S0.Val88 = new[] { 40, 60, 80 }[Lv(35)]; S0.Val8C = 0; TacticText[side] = X[ex]; break;
                case 38: case 39: case 40: S0.Flags84 |= 2; S0.Val88 = new[] { 30, 50, 70 }[Lv(38)]; S0.Val8C = 0; TacticText[side] = X[ex]; break;
                case 41: case 42: case 43: { int d = new[] { 10, 15, 20 }[Lv(41)]; S0.Flags84 |= 0x200; S0.GenAtk74 = d; TacticText[side] = T(X[ex], d); break; }
                case 44:
                {
                    var horse = Db?.Item(GE.Horse);
                    if (horse != null && horse.WeaponType == 1) TacticText[side] = T(ExeStrings.AmbushHorse, horse.Name);
                    else { SE.Flags84 |= 4; TacticText[side] = X[44]; }
                    break;
                }
                case 45: S0.Flags84 |= 8; TacticText[side] = X[45]; break;
                case 46: S0.Flags84 |= 0x10; TacticText[side] = X[46]; break;
                case 47: S0.Mode68 = 3; SE.Mode68 = 2; own.Row = 2; TacticText[side] = X[47]; break;
                case 48: SE.Mode68 = 4; TacticText[side] = X[48]; break;
                case 49: S0.Mode68 = 1; TacticText[side] = X[49]; break;
                case 50: case 51: case 52:
                    S0.Flags84 |= 0x20; S0.Charge90 += Lv(50) + 1; TacticText[side] = T(X[ex], new[] { 30, 50, 100 }[Lv(50)]); break;
                case 53: case 54: case 55:
                { int d = new[] { 30, 50, 100 }[Lv(53)]; own.Flags |= 0x2000; own.ExpBonus = d; TacticText[side] = T(X[ex], d); break; }
                case 56: S0.Flags84 |= 0x40; TacticText[side] = X[56]; break;
                case 57: TacticText[side] = X[57]; break;
                case 58: case 59: case 60:
                {
                    int p = new[] { 10, 15, 25 }[Lv(58)];
                    int a = GE.Infantry * p / 100, b = GE.Cavalry * p / 100;
                    GE.Infantry = (short)Math.Max(0, GE.Infantry - a); GE.Cavalry = (short)Math.Max(0, GE.Cavalry - b);
                    TacticText[side] = T(X[ex], a + b); break;
                }
                case 61: case 62: case 63: S0.Flags84 |= 0x80; S0.Val88 = new[] { 66, 50, 25 }[Lv(61)]; TacticText[side] = X[ex]; break;
                case 64:
                    if (Rng.Rand(3) == 0) { SE.Flags84 |= 0x100; TacticText[side] = X[64]; }
                    else TacticText[side] = ExeStrings.SealFail;
                    break;
                case 65: case 66: case 67:
                    SE.Flags84 |= 0x20; SE.Charge90 -= Lv(65) + 1; TacticText[side] = T(X[ex], new[] { 30, 50, 100 }[Lv(65)]); break;
            }
        }
    }
}
