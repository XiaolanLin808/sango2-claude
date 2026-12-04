using System;
using Sango2.Game.Battle.Engine;
using Sango2.Game.Engine;
using Sango2.Game.Model;
using Sango2.Game.Script;

namespace Sango2.Game.Battle
{
    /// <summary>
    /// Battle builtins 0x100..0x139 (SPEC_SCRIPT_VM §6.1 "Battle field", SPEC_BATTLE CMD.3.5), registered as
    /// <see cref="Natives.Battle"/> while state 2 runs. Ids handled inside Natives (cell math, GetX/Y/Z, grid and
    /// field sizes, brightness) never reach here.
    /// </summary>
    public sealed class BattleNatives : Natives.IBattle
    {
        /// <summary>0x41C889(0x48F3F8): the battle command menu (Task 5).</summary>
        public static Action OpenCommandMenu = () => { };
        /// <summary>0x46D0A0 + 0x43A73C / 0x43A750: background tint (r, g, b each 0..720) or -1 to restore.</summary>
        public static Action<int, int, int> Tint = (r, g, b) => { };

        public static int PausedAt;   // 0x4B7B14

        static readonly Val Z = Val.Zero;
        static Val I(int v) => Val.Int(v);
        static Obj O(Val v) => Objects.FromId(v.I);
        static SideRec S(int side) => side == 0 ? Battlefield.Side0 : Battlefield.Side1;
        static Unit U(Obj o) => o?.User as Unit;

        public Val Call(int id, Val[] a)
        {
            switch (id)
            {
                case 0x100: BattleView.CamX = a[0].I; BattleView.CamY = a[1].I; return Z;                    // 0x43A638
                case 0x101: { var o = O(a[0]); return I(o == null ? 0 : (o.X >> 16) / 0x60); }              // 0x43A51D
                case 0x102: { var o = O(a[0]); return I(o == null ? 0 : (o.Y >> 16) / 0x48); }
                case 0x10C: return I(S(a[0].I).Alive);                                                     // 0x43A795
                case 0x10D: return I(Battlefield.RandomSoldier(a[0].I == 0 ? 0 : 1));                      // 0x43A7AC
                case 0x10E: { var o = O(a[0]); if (o != null) o.Target = O(a[1]); return Z; }
                case 0x10F:
                {
                    var o = O(a[0]);
                    if (o != null) { BattleView.CamX = (o.X >> 16) + a[1].I; BattleView.CamY = (o.Y >> 16) + a[2].I; }
                    return Z;
                }
                case 0x110: Battlefield.ScriptBusy = 0; return Z;                                          // 0x44430D
                case 0x111: return I(BattleView.CamX);
                case 0x112: return I(BattleView.CamY);
                case 0x113: return I(Objects.IdOf(Grid.CellObj(a[0].I, a[1].I)));                         // 0x43AFAA
                case 0x114:                                                                                 // 0x44431C
                    Battlefield.ScriptBusy = 0; BattleState.Scripted = 0; Natives.Brightness = 16;
                    if (a[0].I != 0 && (BattleState.Cheat & 0x100) == 0) OpenCommandMenu();
                    return Z;
                case 0x115:                                                                                 // 0x43A764
                {
                    var u = U(O(a[0]));
                    if (u == null) return I(-1);
                    return I(u.Side == Battlefield.Side0 ? 0 : u.Side == Battlefield.Side1 ? 1 : -1);
                }
                case 0x116: return I(S(a[0].I).Gen?.Level ?? 0);                                           // 0x43A871
                case 0x117: return I(S(a[0].I).Gen?.HP ?? 0);                                              // 0x43A891
                case 0x118:                                                                                 // 0x43A8B1
                {
                    var g = S(a[0].I).Gen;
                    if (g != null) g.HP = a[1].I >= g.MaxHP ? g.MaxHP : (short)a[1].I;
                    return Z;
                }
                case 0x119: return I(SpawnSoldier(a[0].I, a[1].I, a[2].I));                                // 0x43A971
                case 0x120:                                                                                 // 0x4206CE
                {
                    var o = O(a[0]);
                    if (o != null && o.Seq != 0x20)
                    {
                        o.Busy = 0;
                        if (Objects.SetSequence(o, a[1].I) != -1) o.Busy = a[1].I;
                    }
                    return Z;
                }
                case 0x121: { var u = U(O(a[0])); if (u != null) u.Hold += a[1].I * 0x28; return Z; }   // 0x43AB60
                case 0x122: PauseTimers(); return Z;                                                       // 0x43AB7F
                case 0x123: ResumeTimers(); return Z;                                                      // 0x43AC79
                case 0x124: Battlefield.ScriptBusy = 0; BattleState.Scripted = 0; BattleState.Leave = 1; return Z;   // 0x444362
                case 0x125: Damage(O(a[0]), O(a[1]), a[2].I); return Z;                                    // 0x43ED96
                case 0x127:                                                                                 // 0x43EE09
                {
                    var u = U(O(a[0]));
                    if (Battlefield.IsGeneral(u)) u.Side.Gauge = Math.Max(0, u.Side.Gauge - a[1].I * 120000 / 100);
                    return Z;
                }
                case 0x128: { var u = U(O(a[0])); if (Battlefield.IsGeneral(u)) u.Side.Invulnerable = a[1].I; return Z; }   // 0x43EE73
                case 0x129: return I(Battlefield.DensestUnit(a[0].I == 0 ? 0 : 1));                        // 0x43B375
                case 0x12A:                                                                                 // 0x402920
                {
                    int cx = a[1].I, cy = a[2].I, rx = a[3].I, ry = a[4].I;
                    return I(Grid.CountInRect(S(a[0].I), cx - rx, cy - ry, cx + rx, cy + ry));
                }
                case 0x12B:                                                                                 // 0x4029CB [I] k-th
                {
                    int cx = a[1].I, cy = a[2].I, rx = a[3].I, ry = a[4].I;
                    var u = Grid.FindInRect(S(a[0].I), cx - rx, cy - ry, cx + rx, cy + ry, a[5].I);
                    return I(Objects.IdOf(u?.Obj));
                }
                case 0x12C: return I(Grid.InGrid(a[0].I / 0x60, a[1].I / 0x48) ? 1 : 0);
                case 0x131: Battlefield.ScriptBusy = 1; return Z;                                          // 0x4442FE
                case 0x134:                                                                                 // 0x4208D4
                {
                    var o = O(a[0]);
                    if (o != null && o.Seq != 0x20) o.Handler(o, 0x10003, 0);
                    return Z;
                }
                case 0x135:                                                                                 // 0x43A73C grey
                {
                    int l = a[0].I;
                    if (l >= 0 && l <= 16) { int c = l * 180 / 16; Tint(c, c, c); }
                    return Z;
                }
                case 0x136: Tint(-1, -1, -1); return Z;                                                    // 0x43A750
                case 0x137:
                {
                    int r = a[0].I, g = a[1].I, b = a[2].I;
                    if ((uint)r <= 720 && (uint)g <= 720 && (uint)b <= 720) Tint(r, g, b);
                    return Z;
                }
                case 0x138:                                                                                 // 0x43A924
                {
                    var s = S(a[0].I);
                    if (!HasRideHorse(s.Gen)) s.Caps |= SideCap.NoRetreat;
                    return Z;
                }
                case 0x139: BattleState.ScriptDecides(a[0].I); return Z;                                   // 0x443CF5
            }
            return Z;
        }

        /// <summary>0x40918A: the horse item's WeaponType is 1.</summary>
        static bool HasRideHorse(General g) => g != null && BattleState.ItemWeaponType(g.Horse) == 1;

        /// <summary>0x43ED96: the attacker's general level scales the amount, then 0x1000E to the target.</summary>
        public static void Damage(Obj target, Obj attacker, int amount)
        {
            if (target == null) return;
            if (attacker != null)
            {
                var u = U(attacker);
                if (u == null) return;
                var g = u.Side?.Gen;
                if (g == null) return;
                amount += g.Level * amount / 100;
            }
            Battlefield.DamageAmount = amount;
            target.Handler(target, 0x1000E, Objects.IdOf(attacker));
        }

        static void ForEachLive(Action<Unit> f)
        {
            foreach (var s in new[] { Battlefield.Side0, Battlefield.Side1 })
            {
                for (int i = 0; i < s.Used; i++) if (!Battlefield.IsDead(s.Units[i])) f(s.Units[i]);
                if (!Battlefield.IsDead(s)) f(s);
            }
        }

        /// <summary>0x43AB7F.</summary>
        public static void PauseTimers()
        {
            PausedAt = Battlefield.FrameCounter();
            ForEachLive(u => u.Hold = 9999);
        }

        /// <summary>0x43AC79: the paused frames are folded into the action timer.</summary>
        public static void ResumeTimers()
        {
            int el = Battlefield.FrameCounter() - PausedAt;
            ForEachLive(u => { u.ActionT += el - 9999 + u.Hold; u.Hold = 0; });
        }

        /// <summary>0x43A971.</summary>
        public static int SpawnSoldier(int side, int cx, int cy)
        {
            var s = S(side);
            int facing = side == 0 ? 0x80 : 0;
            uint force = s.Gen?.UseForce ?? 0;
            bool poolB = cx >= 0x10000;
            if (poolB) cx &= 0xFFFF;
            int def = BattleState.ForceObj(force, side == 0 ? 0 : 1, poolB);
            if (Grid.CellUnit(cx, cy) != null) return 0;
            int slot = s.Used;
            for (int i = 0; i < s.Used; i++) if (Battlefield.IsDead(s.Units[i])) { slot = i; break; }
            if (slot == SideRec.MaxUnits) return 0;
            if (slot == s.Used) s.Used++;
            s.Alive++; s.Advance64 = 0;
            var u = s.Units[slot];
            u.Side = s;
            var o = BattleState.CreateUnitObj(cx, cy, def, facing, u);
            u.Index = slot; u.Group = 1; u.ForceBit = force; u.ActionT = s.ActionT;
            Battlefield.SyncUnitOrder(u);
            u.Flags |= poolB ? UF.PoolB : UF.PoolA;
            return Objects.IdOf(o);
        }
    }
}
