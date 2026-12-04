using System;
using Sango2.Game.Engine;
using Sango2.Game.Model;

namespace Sango2.Game.Battle.Engine
{
    /// <summary>
    /// The two Side records and the OBJ1 rules over them (SPEC_BATTLE Part 2, OBJ1.3): orders, identity and flag
    /// predicates, skill and command availability, CastMagic, the action/scan timers, row scans, cell movement and
    /// the script target query.
    /// </summary>
    public static class Battlefield
    {
        public static readonly SideRec Side0 = new SideRec(0);   // 0x4A8A60
        public static readonly SideRec Side1 = new SideRec(1);   // 0x4B03A0

        /// <summary>0x468720 FrameCounter ([0x4A79C4]); the battle scene points this at its tick counter.</summary>
        public static Func<int> FrameCounter = () => 0;

        /// <summary>g_scriptBusy 0x4A6660 (1 = units do not act/cast).</summary>
        public static int ScriptBusy;
        /// <summary>g_firstTick 0x4A6664 (1 = a battle script was just launched / first tick).</summary>
        public static int FirstTick;
        /// <summary>0x4B4C3C: the amount carried by message 0x1000E.</summary>
        public static int DamageAmount;

        /// <summary>0x41F740 for battle scripts; the scene binds it to the VM (owner = obj handle).</summary>
        public static Action<Obj, int, int> RunScript = (o, id, arg) => Script.Vm.Run(Objects.IdOf(o), id, arg);

        static GameDb Db => Session.Db;

        // ---- sides ------------------------------------------------------------------------------------------

        public static SideRec SideByIndex(int i) => i == 0 ? Side0 : Side1;                         // 0x43B9CB
        public static SideRec OtherSide(SideRec s) => s == Side0 ? Side1 : Side0;                    // 0x43B9E2
        public static SideRec EnemySideOf(Unit u) => u == null ? null : OtherSide(u.Side);           // 0x43B9FC
        public static int IndexOf(SideRec s) => s == Side0 ? 0 : 1;

        // ---- orders (0x43ADED..0x43AF3B) ----------------------------------------------------------------------

        /// <summary>0x43ADED: 0x100 = all eight, 0x101 = groups 1..7, out of range = all eight.</summary>
        public static void SetGroupOrder(SideRec s, int g, int order)
        {
            if (s == null) return;
            if (g == 0x101) { for (int i = 1; i < 8; i++) s.Orders[i] = order; }
            else if (g == 0x100 || g < 0 || g > 7) { for (int i = 0; i < 8; i++) s.Orders[i] = order; }
            else s.Orders[g] = order;
        }

        public static void ClearGroupOrders(SideRec s) => Array.Clear(s.Orders, 0, 8);               // 0x43AEB2
        public static void SyncUnitOrder(Unit u) => u.Order = u.Side.Orders[u.Group];                 // 0x43AEE5
        public static void SetUnitOrder(Unit u, int o) => u.Order = o;                                // 0x43AF0C
        public static int GetGroupOrder(Unit u) => u.Side.Orders[u.Group];                            // 0x43AF1A
        public static bool OrderDiffers(Unit u, int o) => o != u.Order;                               // 0x43AF3B

        // ---- flags / identity (0x43B50D..0x43BE32) ----------------------------------------------------------

        public static uint Flags(Unit u) => u == null ? 0 : u.Flags;                                  // 0x43B50D
        public static void SetFlags(Unit u, uint m) { if (u != null) u.Flags |= m; }                  // 0x43B51E
        public static void ClearFlags(Unit u, uint m) { if (u != null) u.Flags &= ~m; }               // 0x43B538
        public static bool IsDead(Unit u) => (u.Flags & UF.Dead) != 0;                                // 0x43B556
        public static bool IsRetreating(Unit u) => u != null && (u.Flags & UF.Retreat) != 0;          // 0x43B67F
        public static bool IsGeneral(Unit u) => u != null && (u.Flags & UF.General) != 0;             // 0x43B6A8
        public static bool IsPoolB(Unit u) => (u.Flags & UF.PoolB) != 0;                              // 0x43B6C9
        public static bool SameSide(Unit a, Unit b) => a.Side == b.Side;                              // 0x43B663
        public static int SideOrderBit(SideRec s) => s == null ? 0 : 1 << (s.Form & 31);              // 0x43B6E4
        public static bool ProcessedThisTick(Unit u) => u != null && u.Stamp == FrameCounter();       // 0x43BDBB
        public static void StampTick(Unit u) => u.Stamp = FrameCounter();                             // 0x43BE32
        public static bool AtPrevCell(Unit u) => u.X == u.PrevX && u.Y == u.PrevY;                    // 0x43BE08
        public static bool HasFlag200(Unit u) => u != null && (u.Flags & UF.F200) != 0;               // 0x43BDE0 (no callers)
        public static bool SideAutoFlag(SideRec s) => s != null && (s.Cmd & SideCmd.AllOut) != 0;     // 0x43B7AC

        /// <summary>0x43B961: 1 for the general, else the ForceInfo range of the unit's pool.</summary>
        public static int AttackRange(Unit u) => IsGeneral(u) ? 1 : ForceInfo.Range(u.ForceBit, IsPoolB(u) ? 1 : 0);

        // ---- MagicDef getters (0x40A38E..0x40A46F): ids ≥ 0x80 (unsigned) read as 0 ----

        static MagicDef Magic(int id) => (uint)id < 0x80 ? Db?.Magic[id] : null;
        public static int MagicMP(int id) => Magic(id)?.MP ?? 0;                                      // 0x40A38E
        public static int MagicPower(int id) => Magic(id)?.Power ?? 0;                                // 0x40A3B1
        public static int MagicAttackOf(int id) => Magic(id)?.Attack ?? 0;                            // 0x40A3D4
        public static int MagicAttrib(int id) => Magic(id)?.Attrib ?? 0;                              // 0x40A3F7
        public static int MagicScript(int id) => Magic(id)?.Script ?? 0;                              // 0x40A46F

        /// <summary>Learned skill slot i of General+0x54, read as a signed char.</summary>
        static int Skill(General g, int i) => (sbyte)g.Skills[i];

        static bool AnySkill(General g, int n, int mask)
        {
            if (g == null) return false;
            for (int i = 0; i < n; i++) if ((MagicAttrib(Skill(g, i)) & mask) != 0) return true;
            return false;
        }

        public static bool HasHealSoldierSkill(General g) => AnySkill(g, 8, 0x200);                   // 0x43B702 補兵
        public static bool HasHealHPSkill(General g) => AnySkill(g, 4, 0x100);                        // 0x43B757 first 4 only
        public static bool HasGeneralTargetSkill(General g) => AnySkill(g, 8, 0x50);                  // 0x43B7D0 0x10|0x40
        public static bool HasAreaSkill(General g) => AnySkill(g, 8, 0xF);                            // 0x43B834
        public static bool CanAffordMagic(General g, int id) => id != 0 && g.MP >= MagicMP(id);       // 0x43BA23

        // ---- command availability ----

        /// <summary>0x43B887: gauge exactly full and nothing blocking.</summary>
        public static bool CanAutoSkill(SideRec s) =>
            s != null && ScriptBusy != 1 && FirstTick != 1 && (s.Caps & SideCap.NoAutoSkill) == 0
            && (s.Cmd & SideCmd.HoldBack) == 0 && s.Gauge == SideRec.GaugeFull;

        /// <summary>0x43B8DC 保護主將.</summary>
        public static bool CanProtectGeneral(SideRec s) =>
            s != null && (s.Caps & SideCap.CanProtect) != 0 && (s.Cmd & SideCmd.Withdraw) == 0
            && (s.Cmd & 0xD) == 0 && s.Alive > 0;

        /// <summary>0x43B92D 主將待機/後退.</summary>
        public static bool CanGeneralHold(SideRec s) =>
            s != null && (s.Caps & SideCap.CanHold) != 0 && (s.Cmd & SideCmd.Withdraw) == 0;

        // ---- magic ----

        /// <summary>0x43BA59: G[2]/G[3] = own/enemy general handles, G[5] = side index, then the VM.</summary>
        public static void RunBattleScript(SideRec s, int scriptId, int arg)
        {
            Script.Vm.G[2] = Script.Val.Int(Objects.IdOf(s.Obj));
            Script.Vm.G[3] = Script.Val.Int(Objects.IdOf(OtherSide(s).Obj));
            Script.Vm.G[5] = Script.Val.Int(s != Side0 ? 1 : 0);
            FirstTick = 1;
            RunScript(s.Obj, scriptId, arg);
        }

        /// <summary>0x43BAE3: pays MP and POWER×1200 of gauge (× Side+0x88 % with cap 0x80), then runs the script.</summary>
        public static void CastMagic(SideRec s, General gen, int id)
        {
            if (gen == null) return;
            int mp = MagicMP(id);
            int cost = MagicPower(id) * 120000 / 100;
            if ((s.Caps & SideCap.CostPct) != 0) cost = cost * s.Val88 / 100;
            int script = MagicScript(id);
            Script.Vm.G[4] = Script.Val.Int(MagicAttackOf(id));    // 0x4A6888
            int m = gen.MP - mp; gen.MP = (short)(m < 1 ? 0 : m);
            int gg = s.Gauge - cost; s.Gauge = gg < 1 ? 0 : gg;
            if (script != 0) RunBattleScript(s, script, 0);
        }

        // ---- timers ----

        /// <summary>0x43B574: true when the unit may act this tick.</summary>
        public static bool ActionTimer(Unit u)
        {
            u.ActionT -= 1;
            if (u.ActionT >= 1) return false;
            u.ActionT = 0;
            if (u.Hold == 0)
            {
                u.ActionT = 0x28;
                if ((Flags(u) & UF.Retreat) != 0)
                {
                    u.ActionT = 0x2E;
                    if (IsGeneral(u)) u.ActionT += (Speed(OtherSide(u.Side)) - Speed(u.Side)) * 2;
                }
                return true;
            }
            return u.Obj == null || u.Obj.Handler(u.Obj, 0x1000D, 0) != 0;
        }

        /// <summary>0x4429FD: the side's general Speed (General+0x40).</summary>
        static int Speed(SideRec s) => s.Gen?.Speed ?? 0;

        /// <summary>0x43BBE6: signed distance to the first enemy along the row within range; an ally blocks.</summary>
        public static int ScanRow(Unit u, int dir)
        {
            int range = AttackRange(u), x = u.X, y = u.Y;
            for (int d = 1; d <= range; d++)
            {
                x += dir;
                if (!Grid.InGrid(x, y)) return 0;
                var v = Grid.CellUnit(x, y);
                if (v != null && (Flags(v) & UF.Dead) == 0)
                {
                    if (!SameSide(u, v)) return d * dir;
                    x = -99;
                }
            }
            return 0;
        }

        /// <summary>0x43BCA7: on expiry scan a random direction (both ways) or, retreating, the facing one.</summary>
        public static int ScanTimer(Unit u)
        {
            u.ScanT -= 1;
            if (u.ScanT >= 1) return 0;
            int tries, dir;
            if ((Flags(u) & UF.Retreat) == 0) { tries = 2; dir = (int)(Rng.Next() & 1) * 2 - 1; }   // 0x450132 raw
            else { tries = 1; dir = u.Obj.Dir == 0 ? 1 : -1; }
            for (int t = 0; t < tries; t++)
            {
                int r = ScanRow(u, dir);
                if (r != 0) return r;
                dir = -dir;
            }
            return 0;
        }

        /// <summary>Obj+0x2C facing: 0 = right (+x), 0x800000 = mirrored (−x).</summary>
        public const int FaceLeft = 0x800000;

        /// <summary>0x43BD64: only for retreating units.</summary>
        public static bool FacingAway(Unit u, int dir)
        {
            if ((Flags(u) & UF.Retreat) == 0) return false;
            if (u.Obj.Dir == 0 && dir == -1) return true;
            if (u.Obj.Dir == FaceLeft && dir == 1) return true;
            return false;
        }

        // ---- movement ----

        /// <summary>0x43BE42: velocity towards the cell centre (± jitter unless exact), clamped, divided by div.</summary>
        public static void AimObjAtCell(Unit u, int cx, int cy, int div, bool exact)
        {
            Grid.CellToPixel(cx, cy, out int px, out int py);
            if (!exact) { px += Rng.Rand(0x30) - 0x18; py += Rng.Rand(0x24) - 0x12; }
            var o = u.Obj;
            int dx = (px << 16) - o.X, dy = (py << 16) - o.Y;
            dx = Math.Max(-0x780000, Math.Min(0x780000, dx));
            dy = Math.Max(-0x5A0000, Math.Min(0x5A0000, dy));
            SetVel(o, dx / div, dy / div, 0);
        }

        /// <summary>0x42249B.</summary>
        public static void SetVel(Obj o, int vx, int vy, int vz) { o.Vx = vx; o.Vy = vy; o.Vz = vz; }

        /// <summary>0x4224C1 SetVelPolar: angle on the 256-unit circle in 16.16, speed in pixels per tick.</summary>
        public static void SetVelPolar(Obj o, int ang, int speed, int vz)
        {
            if (o == null) return;
            double a = ang * 3.1415926 / 8388608.0;
            o.Vx = (int)(Math.Cos(a) * speed * 65536.0); o.Vy = (int)(Math.Sin(a) * speed * 65536.0); o.Vz = vz << 16;
        }

        static void Face(Unit u, int cx)
        {
            if (u.X < cx) u.Obj.Dir = 0;
            else if (cx < u.X) u.Obj.Dir = FaceLeft;
        }

        /// <summary>0x43BF26: face, aim (40 ticks), move in the grid, walk message.</summary>
        public static void MoveUnitTo(Unit u, int cx, int cy, bool exact)
        {
            Face(u, cx);
            AimObjAtCell(u, cx, cy, 0x28, exact);
            Grid.SetCell(u.X, u.Y, null);
            u.PrevX = u.X; u.PrevY = u.Y; u.X = cx; u.Y = cy;
            Grid.SetCell(cx, cy, u);
            u.Obj.Handler(u.Obj, 0x10001, 0);
        }

        /// <summary>0x43BFE7: free the cell and walk off the field (u.X/u.Y are not updated).</summary>
        public static void LeaveGrid(Unit u, int cx, int cy, bool exact)
        {
            Face(u, cx);
            AimObjAtCell(u, cx, cy, 0x28, exact);
            Grid.SetCell(u.X, u.Y, null);
            u.Obj.Handler(u.Obj, 0x10001, 0);
            u.Obj.Handler(u.Obj, 0x1000B, 0);
        }

        /// <summary>0x43C084: stop when both deltas are under 0x100 (signed: a negative delta stops at once), else drift.</summary>
        public static void SettleInCell(Unit u)
        {
            Grid.CellToPixel(u.X, u.Y, out int px, out int py);
            var o = u.Obj;
            int vx = ((px << 16) - o.X) / 0x28, vy = ((py << 16) - o.Y) / 0x28;
            if (vx < 0x100 && vy < 0x100)
            {
                SetVel(o, 0, 0, 0); o.Handler(o, 0x10002, 0);
                if (!IsRetreating(u) && !IsGeneral(u))
                {
                    int dir = o.Dir == 0 ? 1 : -1;
                    if (ScanRow(u, dir) == 0) o.Dir = OtherSide(u.Side).X < u.X ? FaceLeft : 0;
                }
            }
            else { SetVel(o, vx, vy, 0); o.Handler(o, 0x10002, 0); }
        }

        // ---- script target queries ----

        /// <summary>0x43A795: live soldiers (Side+0x5C).</summary>
        public static int SoldierCount(int sideIdx) => SideByIndex(sideIdx).Alive;

        /// <summary>0x43A7AC: k = Rand(alive); the k-th live soldier's object handle, 0 if none.</summary>
        public static int RandomSoldier(int sideIdx)
        {
            var s = SideByIndex(sideIdx);
            int k = Rng.Rand(s.Alive);
            for (int i = 0; i < s.Used; i++)
            {
                var u = s.Units[i];
                if (IsDead(u)) continue;
                if (k-- == 0) return u.Obj != null ? u.Obj.Id : 0;
            }
            return 0;
        }

        /// <summary>0x43B375 (builtin 0x420809): the side's live soldier on its own densest cell (first max wins).</summary>
        public static int DensestUnit(int sideIdx)
        {
            var s = SideByIndex(sideIdx);
            if (s.Alive == 0) return 0;
            int best = 0; Unit bu = null;
            for (int i = 0; i < s.Used; i++)
            {
                var u = s.Units[i];
                if (IsDead(u)) continue;
                int v = Grid.Influence(sideIdx, u.X, u.Y);
                if (v > best) { best = v; bu = u; }
            }
            return bu?.Obj != null ? bu.Obj.Id : 0;
        }
    }
}
