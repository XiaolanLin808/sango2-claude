using Sango2.Data;
using Sango2.Game.Engine;

namespace Sango2.Game.Battle.Engine
{
    /// <summary>
    /// A general's weapon and horse layers and the fading debris (SPEC_BATTLE Part 4 OTH.3): types 0xF (0x43F870),
    /// 0x12 (0x43FADE) and 0x15 (0x43F961). The layers follow the body Obj named by +0x74 (Obj.Link).
    /// </summary>
    public static class AttachmentObjects
    {
        public static void Register()
        {
            Objects.Types[15] = Debris;
            Objects.Types[18] = Horse;
            Objects.Types[21] = Weapon;
        }

        /// <summary>0x4222F1: the frame of o's current list with the given index, or null.</summary>
        static Frame FrameByIndex(Frame f, int index)
        {
            for (int n = 0; f != null && n < 256; n++, f = f.Next)
                if (f.Index == index) return f;
            return null;
        }

        static Shp ShapeOf(Frame f) => f == null || BattleView.Data == null ? null : f.Shape(BattleView.Data);

        static int SideParam(Obj p) => (p.User as Unit)?.Side == Battlefield.Side0 ? 1 : 0;

        static void CopyFrom(Obj o, Obj p, int dy)
        {
            o.X = p.X; o.Y = p.Y + dy; o.Z = p.Z;
            o.Dir = p.Dir; o.Flags = p.Flags; o.Mix = p.Mix; o.ScaleX = p.ScaleX; o.ScaleY = p.ScaleY;
        }

        /// <summary>0x43F587: follow the parent or go.</summary>
        static void Follow(Obj o)
        {
            if (Objects.FromId(o.Link) == null) Objects.Free(o);
            else Objects.AnimTick(o);
        }

        // ---- type 0xF debris -------------------------------------------------------------------------------------

        public static int Debris(Obj o, int msg, int arg)
        {
            switch (msg)
            {
                case OM.Allocate: o.R90 = 0x50; o.Flags |= OF.Mixer; return 1;
                case OM.Tick:
                    if (o.Z > 0 && Objects.PhysTick(o, OM.Tick) == 0) return 0;
                    o.R90--;
                    o.Mix = System.Math.Min(o.R90, 0x10);
                    if (o.R90 < 1) { Objects.Free(o); return 0; }
                    return 1;
                case OM.Remove: Objects.Free(o); return 1;
            }
            return Objects.PhysTick(o, msg);
        }

        // ---- type 0x15 weapon layer ------------------------------------------------------------------------------

        public static int Weapon(Obj o, int msg, int arg)
        {
            switch (msg)
            {
                case 0x10008:
                    o.Dir = arg == 1 ? 0 : Battlefield.FaceLeft;
                    Battlefield.SetVelPolar(o, o.Dir, 3, 0);
                    o.Vz = 0x46000; o.Gravity = 0x1000; o.Z = 0x500000;
                    o.R90 = 0x50; o.Mix = 16; o.Flags |= OF.Mixer; o.ShapeOverride = null;
                    return 1;
                case OM.Tick:
                    if (o.Seq == 0x20) return Debris(o, OM.Tick, 0);
                    Follow(o);
                    return 1;
                case OM.Remove: Objects.Free(o); return 1;
                case OM.Draw:
                    if (o.Seq == 0x20) return 1;
                    RenderWeapon(o);
                    return OM.Drawn;
            }
            return Objects.DefaultHandler(o, msg, arg);
        }

        /// <summary>0x43F5C6: drawn 2 px in front of the body, frame-synced.</summary>
        static void RenderWeapon(Obj o)
        {
            var p = Objects.FromId(o.Link);
            if (p == null) return;
            if (p.Seq != o.Seq) Objects.SetSequence(o, p.Seq);
            o.ShapeOverride = ShapeOf(FrameByIndex(o.Frame, p.Frame?.Index ?? 0));
            CopyFrom(o, p, -0x20000);
            if (p.Seq == 0x20) o.Handler(o, 0x10008, SideParam(p));
            BattleView.Submit(o, null, o.Z);
        }

        // ---- type 0x12 horse layer -------------------------------------------------------------------------------

        public static int Horse(Obj o, int msg, int arg)
        {
            switch (msg)
            {
                case 0x10008:
                    o.Dir = arg == 1 ? 0 : Battlefield.FaceLeft;
                    Battlefield.SetVelPolar(o, o.Dir, 6, 0);
                    o.Z = 0; o.ShapeOverride = null;
                    return 1;
                case OM.Tick:
                {
                    if (o.Seq == 0x20) return Objects.PhysTick(o, OM.Tick);
                    var p = Objects.FromId(o.Link);
                    if (p != null && p.Vx != 0 && o.Seq != 2 && o.Seq != 0x20) Objects.SetSequence(o, 2);
                    Follow(o);
                    return 1;
                }
                case OM.Remove: Objects.Free(o); return 1;
                case OM.Draw:
                    if (o.Seq == 0x20) return 1;
                    RenderHorse(o);
                    return OM.Drawn;
            }
            return Objects.DefaultHandler(o, msg, arg);
        }

        /// <summary>0x43F6F6: drawn 2 px behind the body; its own WALK cycle while the body moves.</summary>
        static void RenderHorse(Obj o)
        {
            var p = Objects.FromId(o.Link);
            if (p == null) return;
            if (p.Seq == 0x20 && p.Seq != o.Seq) Objects.SetSequence(o, 0x20);
            else if (p.Vx == 0 && p.Seq != o.Seq) Objects.SetSequence(o, p.Seq);
            o.ShapeOverride = ShapeOf(FrameByIndex(o.Frame, p.Frame?.Index ?? 0));
            CopyFrom(o, p, 0x20000);
            if (p.Seq == 0x20) o.Handler(o, 0x10008, SideParam(p));
            else if (p.Vx != 0) o.ShapeOverride = null;
            BattleView.Submit(o, null, o.Z);
        }
    }
}
