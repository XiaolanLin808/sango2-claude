using Sango2.Game.Engine;
using Sango2.Game.Model;

namespace Sango2.Game.Battle.Engine
{
    /// <summary>
    /// Script-driven effect objects (SPEC_SCRIPT_VM §8, 0x40A760..0x40AE55): process 11 MagicObject, 13 Shadow,
    /// 19 Weather, 20 Ani; plus the unused magic missiles 6..9 (SPEC_BATTLE OTH.3), kept for modded THINGS.INI.
    /// </summary>
    public static class EffectObjects
    {
        const int MsgScript = unchecked((int)0x80000000);

        public static void Register()
        {
            Objects.Types[11] = Magic;
            Objects.Types[13] = Shadow;
            Objects.Types[19] = Weather;
            Objects.Types[20] = (o, m, a) => 0;   // 0x40AE55: inert
            Objects.Types[6] = Wave;
            Objects.Types[7] = Fire;
            Objects.Types[8] = Rain;
            Objects.Types[9] = Arrow;
        }

        static void RunOn(Obj o, int id) => Script.Vm.Run(Objects.IdOf(o), id, MsgScript);

        /// <summary>0x40AC82.</summary>
        public static int Magic(Obj o, int msg, int arg)
        {
            if (msg == MsgScript) { RunOn(o, arg); return 1; }
            if (msg == OM.Tick) return EffectTick(o);
            return Objects.PhysTick(o, msg);
        }

        /// <summary>0x40ACD7.</summary>
        public static int Shadow(Obj o, int msg, int arg)
        {
            switch (msg)
            {
                case OM.Allocate: Battlefield.SetVel(o, 0, 0, 0); o.FadeAcc = 16 << 16; return 1;
                case MsgScript: RunOn(o, arg); return 1;
                case OM.Tick: return EffectTick(o);
                case OM.Draw: BattleView.Submit(o, null, o.Z); return OM.Drawn;
            }
            return Objects.PhysTick(o, msg);
        }

        /// <summary>0x40AD80: the weather layer wraps around the view, modulo 0x400.</summary>
        public static int Weather(Obj o, int msg, int arg)
        {
            if (msg == OM.Draw)
            {
                int vx = BattleView.CamX, vy = BattleView.CamY;
                int x = o.X >> 16, y = o.Y >> 16;
                x = vx - 0x200 + Mod(x - (vx - 0x200), 0x400);
                y = vy + Mod(y - vy, 0x400);
                o.X = x << 16 | (o.X & 0xFFFF); o.Y = y << 16 | (o.Y & 0xFFFF);
                return 1;
            }
            return Magic(o, msg, arg);
        }

        static int Mod(int a, int m) { int r = a % m; return r < 0 ? r + m : r; }

        /// <summary>0x40A8CC effect tick: physics, shrink, fade, ground hit and the cell hit masks.</summary>
        public static int EffectTick(Obj o)
        {
            if (Objects.PhysTick(o, OM.Tick) == 0 || !o.Live) return 0;
            if (o.Shrink != 0)
            {
                o.ScaleX = Toward0(o.ScaleX, o.Shrink); o.ScaleY = Toward0(o.ScaleY, o.Shrink);
                if (o.ScaleX == 0 || o.ScaleY == 0) { Objects.Free(o); return 0; }
            }
            if (o.FadeParams != 0)
            {
                if (--o.FadePeriod < 1) { Script.Natives.Recompute(o); o.FadePeriod = o.FadeParams & 0xFFFF; }
                if (o.Mix == 0) { Objects.Free(o); return 0; }
            }
            if (o.Seq != 0x20)
            {
                uint f = o.Flags;
                if ((f & 0x400000) != 0 && o.Z < 1) { Objects.SetSequence(o, 0x20); return 1; }
                if ((f & 0x0F000000) != 0 && o.Z < 0x600000)
                {
                    var t = Grid.CellUnit((o.X >> 16) / 0x60, (o.Y >> 16) / 0x48);
                    if (t != null)
                    {
                        var owner = OwnerOf(o);
                        var ou = owner?.User as Unit;
                        uint m = t.Side == ou?.Side ? (Battlefield.IsGeneral(t) ? 0x4000000u : 0x8000000u)
                                                    : (Battlefield.IsGeneral(t) ? 0x1000000u : 0x2000000u);
                        if ((f & m) != 0)
                        {
                            t.Obj?.Handler(t.Obj, (m & 0xA000000) != 0 ? 0x10003 : 0x10004, Objects.IdOf(o));
                            if (o.HitScript != 0) Script.Vm.Run(Objects.IdOf(owner), o.HitScript, Objects.IdOf(o), Objects.IdOf(t.Obj));
                            if (((f & 0x200000) != 0 && t.Obj == o.Target) || (f & 0x400000) != 0) Objects.SetSequence(o, 0x20);
                        }
                    }
                }
            }
            return 1;
        }

        static int Toward0(int v, int s) => v > 0 ? System.Math.Max(0, v - s) : v < 0 ? System.Math.Min(0, v + s) : 0;

        /// <summary>Climbs the +0x74 parents until one belongs to a general's unit.</summary>
        static Obj OwnerOf(Obj o)
        {
            var p = Objects.FromId(o.Link);
            for (int n = 0; p != null && n < 16; n++)
            {
                if (p.User is Unit u && Battlefield.IsGeneral(u)) return p;
                var q = Objects.FromId(p.Link);
                if (q == null || q == p) break;
                p = q;
            }
            return p;
        }

        // ---- unused magic missiles (OTH.3) -----------------------------------------------------------------------

        /// <summary>0x43FC39: kills the cell occupant, any side, every tick.</summary>
        public static int Wave(Obj o, int msg, int arg)
        {
            if (msg != OM.Tick) return Objects.PhysTick(o, msg);
            if (Objects.PhysTick(o, OM.Tick) == 0 || !o.Live) return 0;
            var u = Grid.CellUnit((o.X >> 16) / 0x60, (o.Y >> 16) / 0x48);
            u?.Obj?.Handler(u.Obj, 0x10003, Objects.IdOf(o));
            return 1;
        }

        /// <summary>0x43FCDC: on landing spawns 3 × def 1104 (absent in the shipped data).</summary>
        public static int Fire(Obj o, int msg, int arg)
        {
            if (msg == OM.Allocate) return 1;
            if (msg != OM.Tick) return Objects.PhysTick(o, msg);
            if (Objects.PhysTick(o, OM.Tick) == 0 || !o.Live) return 0;
            if (o.Z < 1)
            {
                for (int i = 0; i < 3; i++)
                {
                    int x = (o.X >> 16) - 0x20 + Rng.Rand(0x40);
                    int y = (o.Y >> 16) - 0x20 + Rng.Rand(0x40);
                    int z = (o.Z >> 16) + Rng.Rand(0x20);
                    var p = Objects.Create(x, y, z, 0, 0x450);
                    if (p != null) p.Ticks += 1 + i;
                }
                Objects.Free(o);
                return 0;
            }
            return 1;
        }

        /// <summary>0x43FEEC.</summary>
        public static int Rain(Obj o, int msg, int arg)
        {
            if (msg == OM.Allocate) return 1;
            if (msg != OM.Tick) return Objects.PhysTick(o, msg);
            if (Objects.PhysTick(o, OM.Tick) == 0 || !o.Live) return 0;
            if (o.Z < 1) { Objects.Free(o); return 0; }
            return 1;
        }

        /// <summary>0x43FDF0: kills soldiers in its cell, breaks on a general.</summary>
        public static int Arrow(Obj o, int msg, int arg)
        {
            if (msg == MsgScript) { RunOn(o, arg); return 1; }
            if (msg != OM.Tick) return Objects.PhysTick(o, msg);
            if (Objects.PhysTick(o, OM.Tick) == 0 || !o.Live) return 0;
            if (o.Seq != 0x20)
            {
                var u = Grid.CellUnit((o.X >> 16) / 0x60, (o.Y >> 16) / 0x48);
                if (u == null) return 0;
                if (Battlefield.IsGeneral(u)) Objects.SetSequence(o, 0x20);
                else u.Obj?.Handler(u.Obj, 0x10003, Objects.IdOf(o));
            }
            return 1;
        }
    }
}
