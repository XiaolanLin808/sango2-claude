using System;
using Sango2.Game.Engine;
using Sango2.Game.Model;

namespace Sango2.Game.Battle.Engine
{
    /// <summary>
    /// The combat object types (SPEC_BATTLE Part 3 OBJ2): soldier (process 3, 0x43DDC8), general (4, 0x43EF6D),
    /// projectile (12, 0x43E295) and riderless horse (16, 0x43E1C7), with the unit orders, the cell mover, strike
    /// resolution and the general's gauge, regen and damage.
    /// </summary>
    public static class CombatObjects
    {
        /// <summary>0x469900 positional sound ("HIT01").</summary>
        public static Action<Obj, string> Sound3D = (o, n) => { };
        /// <summary>0x4A6668: crit flag of the last soldier attack decision.</summary>
        public static int LastCrit;

        const int MsgScript = unchecked((int)0x80000000);
        const int FaceLeft = Battlefield.FaceLeft;

        public static void Register()
        {
            Objects.Types[3] = Soldier;
            Objects.Types[4] = General;
            Objects.Types[12] = Projectile;
            Objects.Types[16] = Horse;
        }

        static int Frame => Battlefield.FrameCounter();
        static Unit U(Obj o) => o?.User as Unit;
        static void Anim(Obj o, int code) => Objects.SetSequence(o, code);
        static bool Mounted(Unit u) => (u.Flags & UF.PoolB) != 0;
        static int Fwd(Unit u) => u.Side == Battlefield.Side0 ? -1 : 1;

        /// <summary>The SEH thunks 0x453F5F / 0x453F84 / 0x453FA9: frame event '!N' runs script N owned by the object.</summary>
        static void ScriptEvent(Obj o, int msg, int arg)
        {
            if (msg == MsgScript) Battlefield.RunScript(o, arg, MsgScript);   // RunScript(obj, n, 0x80000000)
        }

        // ---- shared primitives -----------------------------------------------------------------------------------

        /// <summary>0x43CD48: velocity, gravity 0x5000, ground clamp; frozen while parrying (anim 8).</summary>
        public static void ObjPhysics(Obj o)
        {
            if (o.Seq == 8) return;
            o.X += o.Vx; o.Y += o.Vy; o.Z += o.Vz;
            if ((o.Flags & 0x10000) == 0 && o.Z > 0) o.Vz -= 0x5000;
            else if (o.Z < 0) { o.Z = 0; o.Vz = 0; }
        }

        /// <summary>0x43CCE3.</summary>
        static void SnapToCell(Unit u)
        {
            Grid.CellToPixel(u.X, u.Y, out int px, out int py);
            u.Obj.X = px << 16; u.Obj.Y = py << 16;
        }

        /// <summary>0x43C1E7.</summary>
        static void Stop(Unit u) => Battlefield.SetVel(u.Obj, 0, 0, 0);

        /// <summary>0x43C47E: stop and face the enemy side.</summary>
        static void FaceFront(Unit u)
        {
            Stop(u);
            u.Obj.Dir = u.Side == Battlefield.Side0 ? FaceLeft : 0;
        }

        /// <summary>0x444C94: all group orders 0, Side+0x80 &amp;= ~0x10, general flag 0x100 cleared.</summary>
        public static void ResetOrders(SideRec s)
        {
            Battlefield.SetGroupOrder(s, 0, 0);
            s.Cmd &= ~SideCmd.HoldBack;
            Battlefield.ClearFlags(s, UF.FallBack);
        }

        /// <summary>0x4447B7 Rout: every group retreats; the general fades out with Side+0x84 bit 0x40.</summary>
        public static void Rout(SideRec s)
        {
            if (s == null) return;
            Battlefield.SetGroupOrder(s, 0x100, 8);
            Battlefield.SetFlags(s, UF.Retreat);
            if ((s.Caps & SideCap.FadeOnRetreat) != 0)
            {
                s.Obj?.Handler(s.Obj, 0x1000B, 0);
                Battlefield.SetFlags(s, UF.LeftField);
            }
            for (int i = 0; i < s.Used; i++) Battlefield.SetFlags(s.Units[i], UF.Retreat);
            if (!Battlefield.IsDead(s) && s.Obj != null) s.Obj.Dir = s == Battlefield.Side0 ? 0 : FaceLeft;
        }

        // ---- the cell mover ------------------------------------------------------------------------------------

        static readonly int[] T580 = { 3, 2, 1, 4, -1, 0, 5, 6, 7 };
        static readonly int[] T5A8 = { 0, -1, 1, -2, 2, -3, 3, -4 };

        /// <summary>A movement row: {noJitter, w1[8], w2[8]} (0x48E5C8..0x48E8E0).</summary>
        public sealed class Row
        {
            public readonly bool NoJitter; public readonly int[] W1, W2;
            public Row(int nj, int[] w1, int[] w2) { NoJitter = nj != 0; W1 = w1; W2 = w2; }
        }

        static readonly int[] Z8 = new int[8];
        static readonly int[] Straight = { 100, 0, 0, 0, 0, 0, 0, 0 };
        static readonly int[] Fan1 = { 80, 10, 10, 0, 0, 0, 0, 0 };
        static readonly int[] Fan2 = { 60, 15, 15, 5, 5, 0, 0, 0 };
        static readonly int[] Side8 = { 35, 5, 5, 5, 5, 5, 5, 35 };
        public static readonly Row R5C8 = new Row(1, Straight, Straight), R658 = R5C8, R730 = R5C8, R7C0 = R5C8;
        public static readonly Row R6A0 = new Row(1, Z8, Z8);
        public static readonly Row R6E8 = new Row(0, Fan1, Fan2), R778 = R6E8, R808 = R6E8, R850 = R6E8, R8E0 = R6E8;
        public static readonly Row R898 = new Row(0, Side8, Side8);

        /// <summary>0x43C2A5: up to 8 weighted-random neighbour offsets relative to the (dx, dy) heading.</summary>
        public static void PickDirs(int dx, int dy, int[] weights, (int x, int y)[] outp)
        {
            int idx = (dy + 1) * 3 + 1 + dx;
            if (idx < 0 || idx > 8 || T580[idx] == -1) { for (int n = 0; n < 8; n++) outp[n] = (0, 0); return; }
            int baseDir = T580[idx];
            var w = (int[])weights.Clone();
            int total = 0; foreach (int v in w) total += v;
            var pick = new int[8];
            for (int n = 0; n < 8; n++)
            {
                if (total < 1) { pick[n] = -1; continue; }
                pick[n] = -1;
                int r = Rng.Rand(total);
                for (int k = 0; k < 8; k++)
                {
                    if (r < w[k]) { pick[n] = k; total -= w[k]; w[k] = 0; break; }
                    r -= w[k];
                }
            }
            for (int n = 0; n < 8; n++)
                outp[n] = pick[n] == -1 ? (0, 0) : Grid.Dir[(baseDir + T5A8[pick[n]]) & 7];
        }

        static readonly (int x, int y)[] _dirs = new (int, int)[8];

        /// <summary>0x43C4C0: free cells first, then pushing same-side occupants; edges; else stay.</summary>
        public static void Move(Unit u, int dx, int dy, Row row)
        {
            int x = u.X, y = u.Y;
            PickDirs(dx, dy, row.W1, _dirs);
            for (int n = 0; n < 8 && (_dirs[n].x != 0 || _dirs[n].y != 0); n++)
            {
                int nx = _dirs[n].x + x, ny = _dirs[n].y + y;
                if (Grid.CellFree(nx, ny)) { Battlefield.MoveUnitTo(u, nx, ny, row.NoJitter); Battlefield.StampTick(u); return; }
            }
            PickDirs(dx, dy, row.W2, _dirs);
            for (int n = 0; n < 8 && (_dirs[n].x != 0 || _dirs[n].y != 0); n++)
            {
                int nx = _dirs[n].x + x, ny = _dirs[n].y + y;
                if (!Grid.InGrid(nx, ny))
                {
                    if ((u.Flags & UF.Retreat) != 0 && !Grid.InGrid(nx, 0))
                    {
                        Battlefield.LeaveGrid(u, nx, u.Y, false);
                        u.Flags |= UF.LeftField;
                        Battlefield.StampTick(u);
                        return;
                    }
                    if (Battlefield.IsGeneral(u) && (u.Flags & UF.FallBack) != 0 && !Grid.InGrid(nx, 0))
                    {
                        ResetOrders(u.Side);
                        Battlefield.StampTick(u);
                        FaceFront(u);
                        return;
                    }
                }
                else
                {
                    u.Flags |= UF.Probing;
                    bool ok = TryVacate(u, nx, ny);
                    u.Flags &= ~UF.Probing;
                    if (ok) { Battlefield.MoveUnitTo(u, nx, ny, row.NoJitter); Battlefield.StampTick(u); return; }
                }
            }
            Battlefield.SettleInCell(u);
            Battlefield.StampTick(u);
        }

        /// <summary>0x43C20D: a same-side occupant gets its whole tick now and may move away.</summary>
        static bool TryVacate(Unit u, int x, int y)
        {
            var o = Grid.CellUnit(x, y);
            if (o == null) return true;
            if (o.Stamp == Frame) return false;
            if (o.Side == u.Side && (o.Flags & 0x1001) == 0)
            {
                o.Obj?.Handler(o.Obj, OM.Tick, 0);
                return Grid.CellUnit(x, y) == null;
            }
            return false;
        }

        /// <summary>0x43C888.</summary>
        static void Toward(Unit u, int cx, int cy) => Move(u, Math.Sign(cx - u.X), Math.Sign(cy - u.Y), R808);

        /// <summary>0x43C831: within 3 columns of the enemy general.</summary>
        static bool Reached(Unit u)
        {
            var e = Battlefield.OtherSide(u.Side);
            return u.Side == Battlefield.Side0 ? u.X <= e.X + 3 : u.X >= e.X - 3;
        }

        /// <summary>0x43CDD3: order 7 cycles through the live enemy units, ending on the enemy general.</summary>
        static Unit NextEnemyTarget(Unit u)
        {
            var own = u.Side; var e = Battlefield.OtherSide(own);
            var c = own.TargetCache;
            if (c != null && (c.Flags & UF.Dead) == 0) return c;
            int start = c != null ? c.Index : -1;   // [I] the enemy general's +0x18 is never written (0)
            for (int i = start + 1; i < e.Used; i++) if (!Battlefield.IsDead(e.Units[i])) return own.TargetCache = e.Units[i];
            for (int i = 0; i < start; i++) if (!Battlefield.IsDead(e.Units[i])) return own.TargetCache = e.Units[i];
            return own.TargetCache = e;
        }

        /// <summary>0x43CFB1.</summary>
        public static void SoldierOrder(Unit u, int ord)
        {
            if (ord != u.Order) u.Order = ord;
            var s = u.Side; var eg = Battlefield.OtherSide(s); int fwd = Fwd(u);
            bool straight = s.Advance64 != 0 && u.Group == 1;
            switch (ord)
            {
                case 0: Move(u, 0, 0, R6A0); break;
                case 1:
                    if (Reached(u)) Toward(u, eg.X, eg.Y);
                    else Move(u, fwd, 0, straight ? R730 : R6E8);
                    break;
                case 2: Move(u, -fwd, 0, straight ? R7C0 : R778); break;
                case 3: Move(u, 0, 1, R7C0); break;
                case 4: Move(u, 0, -1, R7C0); break;
                case 5:
                    if (Reached(u)) Toward(u, eg.X, eg.Y);
                    else if (u.Y < 4 || u.Y > 9) Move(u, fwd, 0, R6E8);
                    else if (u.Y < 7) Move(u, fwd, -1, R6E8);
                    else Move(u, fwd, 1, R6E8);
                    break;
                case 6:
                    if (u.Y == 6) Move(u, fwd, 0, R898);
                    else Move(u, 0, Math.Sign(6 - u.Y), R850);
                    break;
                case 7: { var t = NextEnemyTarget(u); Toward(u, t.X, t.Y); break; }
                case 8: Move(u, -fwd, 0, R8E0); u.Flags |= UF.Retreat; break;
                case 9: Toward(u, s.X, s.Y); break;
            }
        }

        /// <summary>0x43CF07.</summary>
        public static void GeneralOrder(Unit u, int ord)
        {
            int fwd = Fwd(u);
            switch (ord)
            {
                case 0: Move(u, 0, 0, R6A0); FaceFront(u); break;
                case 1:
                    // Port addition: once within 3 columns of the enemy general on another row, close in on it (soldiers
                    // already do via Reached/Toward); the original generals only walked their own row and passed each other.
                    {
                        var eg = Battlefield.OtherSide(u.Side);
                        if (Reached(u) && eg.Y != u.Y && !Battlefield.IsDead(eg) && (eg.Flags & UF.LeftField) == 0) Toward(u, eg.X, eg.Y);
                        else Move(u, fwd, 0, R5C8);
                    }
                    break;
                case 2: u.Flags |= UF.FallBack; Move(u, -fwd, 0, R5C8); break;
                case 8: Move(u, -fwd, 0, R658); u.Flags |= UF.Retreat; break;
            }
        }

        // ---- strikes --------------------------------------------------------------------------------------------

        static bool Moved(Unit t) => !Battlefield.AtPrevCell(t);

        /// <summary>0x43D400 soldier / projectile hit roll.</summary>
        public static bool SoldierHitRoll(Unit a, Unit t)
        {
            int c = a.Side.Power;
            if (Battlefield.IsGeneral(t)) c = 150 - (t.Side.Gen?.Str ?? 0) * 20 / 100;
            if (Moved(t)) c = c * 2 / 3;
            if (Rng.Rand(300) < c) return true;
            return Mounted(a) && Rng.Rand(300) < c * 2 / 3;
        }

        /// <summary>0x43D4CB general hit roll; S = attacker STR.</summary>
        public static bool GeneralHitRoll(Unit a, Unit t)
        {
            int S = a.Side.Gen?.Str ?? 0, c;
            if (!Battlefield.IsGeneral(t)) c = (Mounted(t) ? S / 3 : S / 2) + 150;
            else c = (S - (t.Side.Gen?.Str ?? 0)) / 2 + 150;
            if ((a.Side.Caps & SideCap.StrikeBonus) != 0) c += a.Side.GenAtk74;
            if (Moved(t)) c = c * 2 / 3;
            return Rng.Rand(300) < c;
        }

        /// <summary>0x43D686.</summary>
        static void StrikeAdjacent(Unit u, int dir, int crit)
        {
            var t = Grid.CellUnit(u.X + dir, u.Y);
            if (t == null && Battlefield.AttackRange(u) > 1) { FireProjectile(u); return; }
            if (t == null || t.Side == u.Side) return;
            bool hit = crit == 1 || SoldierHitRoll(u, t);
            t.Obj?.Handler(t.Obj, hit ? 0x10004 : 0x1000A, Objects.IdOf(u.Obj));
        }

        /// <summary>0x43D76C: reach 2 only against a retreating enemy general.</summary>
        static bool GeneralStrike(Unit u, int dir)
        {
            var t = Grid.CellUnit(u.X + dir, u.Y);
            if (t == null)
            {
                t = Grid.CellUnit(u.X + 2 * dir, u.Y);
                if (!(Battlefield.IsGeneral(t) && Battlefield.IsRetreating(t))) return false;
            }
            if (t.Side == u.Side) return false;
            bool hit = GeneralHitRoll(u, t);
            t.Obj?.Handler(t.Obj, hit ? 0x10004 : 0x1000A, Objects.IdOf(u.Obj));
            return hit;
        }

        /// <summary>0x43D8D2: a retreating general pushes through toward its own rear.</summary>
        static void PushThrough(Unit u)
        {
            if (!Battlefield.IsRetreating(u)) return;   // 0x43D8D2 starts with UnitFlags(u) & 0x4000; a fighting general stays put
            int dir = u.Obj.R94 < 0 ? -1 : 1;
            if (!((dir == 1 && u.Side == Battlefield.Side0) || (dir == -1 && u.Side == Battlefield.Side1))) return;
            int div = u.ActionT != 0 ? u.ActionT : 1;   // [I] the original divides by the timer (open question 3)
            Battlefield.AimObjAtCell(u, u.X + dir, u.Y, div, true);
            Grid.SetCell(u.X, u.Y, null);
            u.X += dir;
            Grid.SetCell(u.X, u.Y, u);
            u.Obj.R68 |= 4;
        }

        /// <summary>0x43D5BF: 12 px per tick in the facing direction.</summary>
        static void FireProjectile(Unit u)
        {
            int def = ForceInfo.Projectile(u.ForceBit);
            if (def == 0) return;
            var o = u.Obj;
            var p = Objects.Create(o.X / 65536 + (o.Dir == 0 ? 30 : -30), o.Y / 65536 + 2, o.Z / 65536 + 0x30, o.Dir >> 16, def);
            if (p == null) return;
            p.Ref74 = u;
            Battlefield.SetVelPolar(p, p.Dir, 0x0C, 0);
        }

        /// <summary>0x43EC54: damage of a strike on a general.</summary>
        public static int GeneralDamage(Obj victim, Obj atk)
        {
            var a = U(atk);
            // 0x43EC54: an attacker with no unit (a spell flame, an explosion) or a victim with none does no hit damage; the
            // spell scripts apply their own (halving) damage through Hurt. Returning 1 here made every fire object that
            // overlapped a general cost it 1 HP per tick, which killed generals standing in fire.
            if (a == null || U(victim) == null) return 0;
            if (!Battlefield.IsGeneral(a))
            {
                int c = a.Side.Power;
                if (Mounted(a)) c = c * 120 / 100;
                int dmg = c * 4 / 0xC0;
                return dmg < 2 ? 1 : dmg;
            }
            int S = a.Side.Gen?.Str ?? 0, h = S / 2;
            int d = (Rng.Rand(S - h) + h) / 10;
            return d < 2 ? 1 : d;
        }

        // ---- deaths ---------------------------------------------------------------------------------------------

        /// <summary>0x43DB0D.</summary>
        static void KillSoldierUnit(Unit u)
        {
            if (u == null) return;
            if (Mounted(u)) SpawnHorse(u);
            Grid.SetCell(u.X, u.Y, null);
            u.Flags |= UF.Dead;
            u.Side.Alive--;
        }

        /// <summary>0x43DC56: slide one cell away from the attacker and fly up.</summary>
        static void Knockback(Obj o, Obj atk)
        {
            var u = U(o);
            if (u == null) return;
            int tx;
            if (atk == null || o.X <= atk.X) { tx = u.X - 1; o.Dir = 0; }
            else { tx = u.X + 1; o.Dir = FaceLeft; }
            Battlefield.AimObjAtCell(u, tx, u.Y, 0x50, false);
            if (!Mounted(u)) o.Vz = Rng.Rand(0x10000) + 0x40000;
            else
            {
                o.Vz = Rng.Rand(0x10000) + 0x30000;
                if (ForceInfo.Flag1(u.ForceBit)) o.Z += 0x220000;
            }
            o.Z += 0x200000;
        }

        /// <summary>0x43DA1A: the riderless horse runs to its own rear.</summary>
        static void SpawnHorse(Unit u)
        {
            int side = u.Side == Battlefield.Side0 ? 0 : 1;
            if (ForceInfo.HorseBase(u.ForceBit) == 0) return;   // [I] the original adds 10 for side 1 even to 0
            var o = u.Obj;
            var h = Objects.Create(o.X >> 16, o.Y >> 16, 0, o.Dir >> 16, ForceInfo.HorseDef(u.ForceBit, side));
            if (h == null) return;
            h.R88 = side == 0 ? 0 : FaceLeft;
            h.R8C = u.Y == 6 ? h.R88 - 0x100000 + Rng.Rand(0x200000) : h.R88;
        }

        /// <summary>0x43DB9A.</summary>
        static void GeneralDeath(Unit u)
        {
            u.Flags |= UF.Dead;
            u.Obj.Z += 0x360000;
            BattleState.AddResult(u.Side == Battlefield.Side0 ? 4 : 8);
        }

        /// <summary>0x1000D in types 3/4: fold the hold into the timer, stop, stand.</summary>
        static int Delay(Obj o, Unit u)
        {
            if (u != null) { u.ActionT += u.Hold; u.Hold = 0; }
            Battlefield.SetVel(o, 0, 0, 0);
            if (o.Seq != 1 && o.Seq != 0x20) Anim(o, 1);
            return 0;
        }

        /// <summary>0x43DD3E: a dead body also draws the matching ground frame at z = 0.</summary>
        static int DrawCombat(Obj o)
        {
            if (o.Seq == 0x20 && o.Ground0 != null && o.Death0 != null && o.Frame != null)
            {
                int k = o.Frame.Index - o.Death0.Index;
                var f = o.Ground0;
                for (int i = 0; i < k && f?.Next != null; i++) f = f.Next;
                var d = BattleView.Data;
                BattleView.Submit(o, d != null ? f?.Shape(d) : null, 0);
            }
            BattleView.Submit(o, null, o.Z);
            return OM.Drawn;
        }

        static void FadeTick(Obj o) { o.R90--; o.Mix = o.R90 >> 2; }

        // ---- 0x43E55C common combat messages ---------------------------------------------------------------------

        public static int Common(Obj o, int msg, int arg)
        {
            switch (msg)
            {
                case 0x10003: Anim(o, 0x20); break;
                case OM.Tick:
                    if (Objects.AnimTick(o) == -1)
                    {
                        if (o.Seq == 4 && (o.R68 & 1) != 0) Anim(o, 8);
                        else Anim(o, o.Vx == 0 ? 1 : 2);
                    }
                    break;
                case 0x10007:
                    o.Dir = arg < 1 ? FaceLeft : 0;
                    if (o.Seq != 0x20) Anim(o, 4);
                    o.R68 = 0;
                    break;
                case 0x1000A:
                {
                    var a = Objects.FromId(arg);
                    if (a != null && o.Dir != a.Dir)
                    {
                        if (o.Seq == 4 || o.Seq == 0x20) o.R68 |= 1;
                        else Anim(o, 8);
                    }
                    break;
                }
                case 0x1000C:
                    if ((o.R68 & 4) != 0 && o.Seq != 0x20) Anim(o, 2);
                    break;
            }
            return 1;
        }

        static void AnimTail(Obj o)
        {
            if (o.R88 != Frame) { Common(o, OM.Tick, 0); o.R88 = Frame; }
        }

        // ---- type 3 soldier --------------------------------------------------------------------------------------

        public static int Soldier(Obj o, int msg, int arg)
        {
            ScriptEvent(o, msg, arg);
            if ((o.Flags & 0x10000000) != 0) return Objects.PhysTick(o, msg);
            var u = U(o);
            switch (msg)
            {
                case 0x10000: if (u != null) StrikeAdjacent(u, o.Dir == 0 ? 1 : -1, o.R94); return 1;
                case OM.Tick: if (u != null && u.Stamp != Frame) SoldierTick(o, u); return 1;
                case OM.Remove: Objects.Free(o); return 1;
                case OM.Draw: return DrawCombat(o);
                case 0x10001: if (o.Seq != 2 && o.Seq != 0x20) Anim(o, 2); return 1;
                case 0x10002: if (o.Seq != 1 && o.Seq != 0x20) Anim(o, 1); return 1;
                case 0x10003:
                    KillSoldierUnit(u);
                    Knockback(o, Objects.FromId(arg));
                    Anim(o, 0x10); o.Ground0 = o.Frame;
                    Anim(o, 0x20); o.Death0 = o.Frame;
                    return 1;
                case 0x10004:
                    Sound3D(o, "HIT01");
                    return Soldier(o, 0x10003, arg);
                case 0x10007:
                    o.Dir = arg > 0 ? 0 : FaceLeft;
                    if (o.Seq != 0x20)
                    {
                        if ((arg & 0xFFFF) == 0) Anim(o, 4);
                        else { Anim(o, 0x40); o.Seq = 4; }
                    }
                    o.R94 = LastCrit; o.R68 = 0;
                    return 1;
                case 0x10009: o.R8C = 1; o.R90 = 0x40; Battlefield.SetVel(o, 0, 0, 0); o.Flags |= 0x40000; o.Mix = 0x40 >> 2; return 1;
                case 0x1000B: o.R90 = 0x40; o.Flags |= 0x40000; o.Mix = 0x10; return 1;
                case 0x1000D: return Delay(o, u);
            }
            return Common(o, msg, arg);
        }

        /// <summary>0x43D125.</summary>
        static void SoldierTick(Obj o, Unit u)
        {
            if (o.Seq == 0x20)
            {
                if (o.R8C == 0)
                {
                    ObjPhysics(o);
                    if (o.Z < 1) { Objects.AnimSkip(o); o.Vz = 0x20000; }
                }
                else { FadeTick(o); if (o.R90 < 1) { Objects.Free(o); return; } }
            }
            else if ((u.Flags & UF.LeftField) != 0)
            {
                ObjPhysics(u.Obj); Battlefield.StampTick(u);
                FadeTick(o); if (o.R90 < 1) { Objects.Free(o); return; }
            }
            else if (!Battlefield.ActionTimer(u)) { ObjPhysics(u.Obj); Battlefield.StampTick(u); }
            else
            {
                u.PrevX = u.X; u.PrevY = u.Y;
                int d = Battlefield.ScanTimer(u);
                bool attacked = false;
                if (d != 0)
                {
                    LastCrit = 0;
                    int crit;
                    if (Battlefield.AttackRange(u) < 2)
                    {
                        if (Rng.Rand(8) == 0) { crit = 1; LastCrit = 1; } else crit = 0;
                    }
                    else crit = Math.Abs(d) == 1 ? 1 : 0;
                    if (!Battlefield.FacingAway(u, d))
                    {
                        u.ScanT = ForceInfo.Cooldown(u.ForceBit, Mounted(u), crit != 0);
                        SnapToCell(u); Stop(u);
                        u.Obj.Handler(u.Obj, 0x10007, d << 16 | crit);
                        Battlefield.StampTick(u);
                        attacked = true;
                    }
                }
                if (!attacked) SoldierOrder(u, Battlefield.GetGroupOrder(u));
            }
            AnimTail(o);
        }

        // ---- type 4 general --------------------------------------------------------------------------------------

        public static int General(Obj o, int msg, int arg)
        {
            ScriptEvent(o, msg, arg);
            var u = U(o);
            var side = u?.Side;
            switch (msg)
            {
                case 0x10000:
                    if (u != null && GeneralStrike(u, o.R94 < 0 ? -1 : 1)) PushThrough(u);
                    return 1;
                case OM.Tick: if (u != null) GeneralTick(o, u); return 1;
                case OM.Remove: Objects.Free(o); return 1;
                case OM.Draw: return DrawCombat(o);
                case 0x10001: if (o.Seq != 2 && o.Seq != 0x20) Anim(o, 2); return 1;
                case 0x10002: if (o.Seq != 1 && o.Seq != 0x20) Anim(o, 1); return 1;
                case 0x10003:
                    if (o.Seq != 0x20 && u != null)
                    {
                        GeneralDeath(u);
                        Knockback(o, Objects.FromId(arg));
                        Anim(o, 0x40); o.Ground0 = o.Frame;
                        Anim(o, 0x20); o.Death0 = o.Frame;
                        Rout(side);
                        side.Cmd |= 4;
                        BattleState.InputBits |= 3;
                        Script.Vm.Run(0, 0x39, Objects.IdOf(o), side == Battlefield.Side0 ? 0 : 1);   // MajorDeath
                    }
                    return 1;
                case 0x10004:
                case 0x1000E:
                {
                    if (o.Seq == 0x20 || side == null || side.Invulnerable == 1) return 0;
                    var g = side.Gen;
                    if (g == null) return 0;
                    int dmg = msg == 0x10004 ? GeneralDamage(o, Objects.FromId(arg)) : Battlefield.DamageAmount;
                    g.HP = (short)(g.HP - dmg);
                    if (g.HP <= 0) { g.HP = 0; General(o, 0x10003, arg); }
                    else Anim(o, 0x10);
                    return 1;
                }
                case 0x10007:
                {
                    if (o.Seq == 0x20) return 0;
                    bool ahead = arg < 0 ? o.Dir != 0 : o.Dir == 0;
                    if (!ahead) Anim(o, 0x800);
                    else
                    {
                        uint r = Rng.Next() & 7;
                        Anim(o, r < 5 ? 4 : r == 5 ? 0x100000 : r == 6 ? 0x200000 : 0x400000);
                    }
                    o.R68 = 0; o.R94 = arg;
                    return 1;
                }
                case 0x10009: o.R8C = 1; o.R90 = 0x40; Battlefield.SetVel(o, 0, 0, 0); o.Flags |= 0x40000; o.Mix = 0x40 >> 2; return 1;
                case 0x1000B: o.R90 = 0x40; o.Flags |= 0x40000; o.Mix = 0x10; return 1;
                case 0x1000D: return Delay(o, u);
            }
            return Common(o, msg, arg);
        }

        /// <summary>0x43E72E: max(STR, INT), scaled by the tactic gauge-rate level.</summary>
        public static int GaugeRate(SideRec s)
        {
            var g = s.Gen;
            int v = g == null ? 0 : Math.Max(g.Str, g.Int);
            if ((s.Caps & SideCap.GaugeRate) != 0)
            {
                int pct = s.Rate90 switch { 1 => 130, 2 => 150, 3 => 200, -3 => 50, -2 => 66, -1 => 76, _ => 100 };
                if (pct != 100) v = v * pct / 100;
            }
            return v;
        }

        /// <summary>0x43E847.</summary>
        public static void Regen(SideRec s)
        {
            var g = s.Gen; if (g == null) return;
            if ((s.Caps & SideCap.HpRegen) != 0)
            {
                s.Acc8C += s.Val88;
                if (s.Acc8C > 6000) { s.Acc8C -= 6000; if (g.HP < g.MaxHP) g.HP++; }
            }
            else if ((s.Caps & SideCap.MpRegen) != 0)
            {
                s.Acc8C += s.Val88;
                if (s.Acc8C > 6000) { s.Acc8C -= 6000; if (g.MP < g.MaxMP) g.MP++; }
            }
        }

        /// <summary>0x43E964.</summary>
        static void GeneralTick(Obj o, Unit u)
        {
            var side = u.Side;
            if ((u.Flags & UF.Retreat) == 0)
            {
                if (o.Seq != 0x20)
                {
                    side.Gauge += GaugeRate(side);
                    if (side.Gauge > SideRec.GaugeFull) side.Gauge = SideRec.GaugeFull;
                    Regen(side);
                }
            }
            else side.Gauge -= 0x32;
            if (o.Seq == 0x20)
            {
                if (o.R8C == 0)
                {
                    ObjPhysics(o);
                    if (o.Z < 1) { Objects.AnimSkip(o); o.Vz = 0x20000; }
                    Battlefield.StampTick(u);
                }
                else
                {
                    FadeTick(o);
                    if (o.R90 < 1) { BattleState.AddResult(0x1000); Objects.Free(o); return; }
                }
            }
            else if ((u.Flags & UF.LeftField) != 0)
            {
                ObjPhysics(o); Battlefield.StampTick(u);
                FadeTick(o);
                if (o.R90 < 1)
                {
                    BattleState.AddResult(side == Battlefield.Side0 ? 1 : 2);
                    BattleState.AddResult(0x1000);
                    Objects.Free(o);
                    return;
                }
            }
            else if (!Battlefield.ActionTimer(u)) { ObjPhysics(o); Battlefield.StampTick(u); }
            else
            {
                u.PrevX = u.X; u.PrevY = u.Y;
                int d = Battlefield.ScanTimer(u);
                if (d == 0 || Battlefield.FacingAway(u, d)) GeneralOrder(u, Battlefield.GetGroupOrder(u));
                else
                {
                    u.ScanT = 1;
                    SnapToCell(u); Stop(u);
                    o.Handler(o, 0x10007, d << 16);
                    Battlefield.StampTick(u);
                }
            }
            AnimTail(o);
        }

        // ---- type 0xC projectile ---------------------------------------------------------------------------------

        public static int Projectile(Obj o, int msg, int arg)
        {
            ScriptEvent(o, msg, arg);
            if (msg == OM.Tick)
            {
                if (Objects.PhysTick(o, OM.Tick) == 0 || !o.Live) return 0;
                if (o.R8C == 0)
                {
                    int cx = (o.X >> 16) / 0x60, cy = (o.Y >> 16) / 0x48;
                    var t = Grid.CellUnit(cx, cy); var s = o.Ref74 as Unit;
                    if (t != null && t != s)
                    {
                        if (s == null || t.Side == s.Side) Projectile(o, 0x10003, 1);
                        else
                        {
                            bool hit = SoldierHitRoll(s, t);                                    // 0x43D862
                            t.Obj?.Handler(t.Obj, hit ? 0x10004 : 0x1000A, Objects.IdOf(s.Obj));
                            Projectile(o, 0x10003, hit ? 0 : 1);
                        }
                    }
                }
                else
                {
                    o.R90--; o.Mix = Math.Min(o.R90, 16);
                    if (o.R90 < 1) { Objects.Free(o); return 0; }
                }
                return 1;
            }
            if (msg == 0x10003)
            {
                if (arg == 0) { Battlefield.SetVelPolar(o, o.Dir, 1, 0); o.R8C = 1; o.R90 = 8; }
                else
                {
                    int a = ((o.Dir >> 16) - 0xB0 + Rng.Rand(0x60)) & 0xFF;
                    o.Dir = a << 16; o.Flags &= ~0x10000u;
                    Battlefield.SetVelPolar(o, o.Dir, Rng.Rand(3) + 2, 0);
                    o.Vz = Rng.Rand(0x40000) + 0x80000;
                    Anim(o, 0x20);
                    for (int n = Rng.Rand(6); n > 0; n--) Objects.AnimSkip(o);
                    o.R8C = 1; o.R90 = 0x18;
                }
                o.Flags |= 0x40000; o.Mix = Math.Min(o.R90, 16);
                return 1;
            }
            return Objects.PhysTick(o, msg);
        }

        // ---- type 0x10 riderless horse ---------------------------------------------------------------------------

        public static int Horse(Obj o, int msg, int arg)
        {
            switch (msg)
            {
                case OM.Allocate: o.Life = 0x960; return 1;
                case OM.Tick: return Objects.PhysTick(o, OM.Tick);
                case OM.Remove: Objects.Free(o); return 1;
                case 0x10001:
                    o.Dir = o.R88;
                    Battlefield.SetVelPolar(o, o.R8C, Rng.Rand(4) + 4, 0);
                    Anim(o, 2);
                    return 1;
            }
            return Common(o, msg, arg);
        }
    }
}
