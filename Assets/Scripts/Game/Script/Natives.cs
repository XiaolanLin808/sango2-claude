using System;
using Sango2.Data;
using Sango2.Game.Engine;
using Sango2.Game.Model;
using Sango2.UI;

namespace Sango2.Game.Script
{
    /// <summary>
    /// The builtin table (0x41F9xx..0x420D48, SPEC_SCRIPT_VM §6). Strategy-side natives live here; the battle
    /// engine registers its own (0x100..0x139) through <see cref="Battle"/> when a battle runs.
    /// </summary>
    public static class Natives
    {
        /// <summary>Battle-field natives; null outside battle (each then returns 0 / does nothing).</summary>
        public interface IBattle
        {
            Val Call(int id, Val[] a);
        }
        public static IBattle Battle;

        /// <summary>Captive decisions 0x44ECC2 / 0x44EDB4 / 0x44EBE2 (set by the capture screen).</summary>
        public static Action CaptiveKill, CaptiveFree, CaptiveYield;
        public static Action<string> PlaySound = s => { };
        /// <summary>Battle brightness DAT_0048E520 (16 = normal).</summary>
        public static int Brightness = 16;
        /// <summary>DAT_0048CD28, the MENU\C4 option.</summary>
        public static int OptionC4 = 1;   // 0x48CD28, Effect (效果開關), default on

        static Vm.Native[] T => Vm.Natives;

        static Obj O(Val v) => Objects.FromId(v.I);
        static General Gen(Val v) => v.R as General;
        static Val I(int v) => Val.Int(v);
        static readonly Val Z = Val.Zero;

        static double Sin8(int a) => Math.Sin(a * 0.0245436921875);
        static double Cos8(int a) => Math.Cos(a * 0.0245436921875);

        /// <summary>Resource names in the scripts are ASCII; bytes map 1:1.</summary>
        static string Latin(byte[] b)
        {
            if (b == null) return "";
            var c = new char[b.Length]; for (int i = 0; i < b.Length; i++) c[i] = (char)b[i];
            return new string(c);
        }

        static Shp Face(General g) => g?.Face == null || Messages.G == null ? null : Messages.G.Shape(g.Face);

        static void Say(int slot, Shp face, byte[] text) => Messages.Show(slot, face, text ?? Array.Empty<byte>());
        static void WaitSlot(int slot) => Vm.RequestWait(() => Messages.SlotBusy(slot));

        /// <summary>Loads SYSTEM.SO / MAGIC.SO once (0x465AB0 at boot) and fills the native table.</summary>
        public static void Ensure(Boot.GameData d, Action<string> sound)
        {
            if (sound != null) PlaySound = sound;
            if (Vm.Loaded || d == null) return;
            Vm.Load(n => d.Pak.Contains(n) ? d.Pak.Read(n) : null);
            Register();
        }

        public static void Register()
        {
            Array.Clear(T, 0, T.Length);

            // ---- dialogs and flow ----
            T[0x001] = a => { Vm.Run(Vm.Current?.Owner ?? 0, a[0].I, a[1].I, a[2].I, a[3].I); return Z; };
            T[0x002] = a => { Say(a[0].I, Face(Gen(a[1])), a[2].Str); return Z; };
            T[0x003] = a => { Say(a[0].I, Face(Gen(a[1])), a[2].Str); WaitSlot(a[0].I); return Z; };
            T[0x004] = a => { Say(a[0].I, a[1].IsStr && a[1].Str.Length > 0 ? Messages.G?.Shape(Latin(a[1].Str)) : null, a[2].Str); return Z; };
            T[0x005] = a => { T[0x004](a); WaitSlot(a[0].I); return Z; };
            T[0x006] = a => { if (a[2].IsStr) Messages.SetStr(a[0].I, a[1].I, a[2].Str); return Z; };
            T[0x007] = a => Z;   // PreloadShape: shapes load on demand
            T[0x008] = a => { if (O(a[0]) != null && Vm.Current != null) Vm.Current.Owner = a[0].I; return Z; };
            T[0x009] = a => { Say(a[0].I, Face(Gen(a[1])), Session.Message(a[2].I) ?? Array.Empty<byte>()); return Z; };
            T[0x00A] = a =>
            {
                var m = Session.Message(a[2].I);
                if (m != null) { Say(a[0].I, Face(Gen(a[1])), m); WaitSlot(a[0].I); }
                return Z;
            };
            T[0x00B] = a => I(Vm.Current?.Owner ?? 0);

            // ---- objects ----
            T[0x010] = a =>
            {
                var o = Objects.Create(a[0].I, a[1].I, a[2].I, a[3].I, a[4].I);
                if (o == null) return Z;
                o.Link = Vm.Current?.Owner ?? 0;
                return I(o.Id);
            };
            T[0x011] = a =>
            {
                var h = O(a[0]); if (h == null) return Z;
                var o = Objects.Create(h.X >> 16, h.Y >> 16, (h.Z >> 16) + a[3].I, a[2].I, a[1].I);
                if (o == null) return Z;
                o.Link = Vm.Current?.Owner ?? 0;
                return I(o.Id);
            };
            T[0x012] = a => I(O(a[0]) != null ? 1 : 0);
            T[0x013] = a => { Objects.Free(O(a[0])); return Z; };
            T[0x014] = a => { var o = O(a[0]); if (o != null) { o.X = a[1].I << 16; o.Y = a[2].I << 16; o.Z = a[3].I << 16; } return Z; };
            T[0x015] = a =>
            {
                var o = O(a[0]); var r = O(a[1]); if (o == null || r == null) return Z;
                int ang = a[2].I, rad = a[3].I;
                o.X = r.X + (int)(Cos8(ang) * rad * 65536.0);
                o.Y = r.Y + (int)(Sin8(ang) * rad * 65536.0);
                o.Z = r.Z + a[4].I * 65536;
                return Z;
            };
            T[0x016] = a =>
            {
                var o = O(a[0]); var r = O(a[1]); if (o == null || r == null) return Z;
                int yaw = a[2].I, pitch = a[3].I, rad = a[4].I;
                o.X = r.X + (int)(Cos8(pitch) * Cos8(yaw) * rad * 65536.0);
                o.Y = r.Y + (int)(Cos8(pitch) * Sin8(yaw) * rad * 65536.0);
                o.Z = r.Z + (int)(Sin8(pitch) * rad * 65536.0) + a[5].I * 65536;
                return Z;
            };
            T[0x017] = a =>
            {
                var o = O(a[0]); if (o == null) return Z;
                double th = o.Dir * Math.PI / 8388608.0; int sp = a[1].I;
                o.Vx = (int)(Math.Cos(th) * sp * 65536.0); o.Vy = (int)(Math.Sin(th) * sp * 65536.0); o.Vz = a[2].I << 16;
                return Z;
            };
            T[0x018] = a =>
            {
                var o = O(a[0]); if (o == null) return Z;
                int yaw = a[1].I, pitch = a[2].I, sp = a[3].I;
                o.Vx = (int)(Cos8(yaw) * Cos8(pitch) * sp * 65536.0);
                o.Vy = (int)(Sin8(yaw) * Cos8(pitch) * sp * 65536.0);
                o.Vz = (int)((float)Sin8(pitch) * sp * 65536f);
                return Z;
            };
            T[0x019] = a =>
            {
                var o = O(a[0]); var t = O(a[1]); if (o == null || t == null) return Z;
                int dx = t.X - o.X, dy = t.Y - o.Y, dz = t.Z - o.Z, sp = a[2].I;
                float fx = dx / 65536f, fy = dy / 65536f, fz = dz / 65536f;
                int dist = (int)((float)Math.Sqrt(fx * fx + fy * fy + fz * fz) * 65536f);
                if (dist != 0)
                {
                    o.Vx = unchecked(dx * sp) / dist << 16;
                    o.Vy = unchecked(dy * sp) / dist << 16;
                    o.Vz = unchecked(dz * sp) / dist << 16;
                }
                return Z;
            };
            T[0x01A] = a => { var o = O(a[0]); return I(o == null ? 0 : o.Dir >> 16); };
            T[0x01B] = a => { var o = O(a[0]); if (o != null) { if (a[1].I != 0) o.ScaleX = a[1].I; if (a[2].I != 0) o.ScaleY = a[2].I; } return Z; };
            T[0x01C] = a => { var o = O(a[0]); if (o != null) o.ShapeOverride = a[1].IsStr && a[1].Str.Length > 0 ? Messages.G?.Shape(Latin(a[1].Str)) : null; return Z; };
            T[0x01D] = a => { var o = O(a[0]); if (o != null) o.Gravity = a[1].I; return Z; };
            T[0x01E] = a =>
            {
                var o = O(a[0]); if (o == null) return Z;
                if (a[1].I == 1) o.Flags &= ~0x10000u; else if (a[1].I == 0) o.Flags |= 0x10000u;
                return Z;
            };
            T[0x01F] = a => { var o = O(a[0]); if (o != null) o.Life = a[1].I; return Z; };
            T[0x020] = a => { var o = O(a[0]); if (o != null) o.Friction = a[1].I << 16; return Z; };
            T[0x021] = a => { var o = O(a[0]); if (o != null) o.Friction = a[1].I; return Z; };
            T[0x023] = a => Ghost(a[0], a[1].I, a[2].I, 0);
            T[0x024] = a => Ghost(a[0], a[1].I, a[2].I, a[3].I);
            T[0x025] = a => { var o = O(a[0]); if (o != null) o.Shrink = a[1].I; return Z; };
            T[0x026] = a => { var o = O(a[0]); if (o != null) SetFade(o, a[1].I, a[2].I); return Z; };
            T[0x027] = a => { var o = O(a[0]); if (o != null) o.Mix = a[1].I; return Z; };
            T[0x028] = a => { var o = O(a[0]); if (o != null) { o.X += a[1].I << 16; o.Y += a[2].I << 16; o.Z += a[3].I << 16; } return Z; };
            T[0x029] = a => { var o = O(a[0]); if (o != null) o.Flags |= (uint)a[1].I; return Z; };
            T[0x02A] = a => { var o = O(a[0]); return I(o == null ? 0 : (int)o.Flags); };
            T[0x02B] = a => { var o = O(a[0]); if (o != null) o.Flags &= ~(uint)a[1].I; return Z; };
            T[0x02C] = a => { var o = O(a[0]); if (o != null) o.HitScript = a[1].I; return Z; };
            T[0x02D] = a => { var o = O(a[0]); return I(o?.Def == null ? 0 : o.Def.Type); };
            T[0x02E] = a => { var o = O(a[0]); if (o != null && (uint)a[1].I < 3) o.Words[a[1].I] = a[2].I; return Z; };
            T[0x02F] = a => { var o = O(a[0]); return I(o == null || (uint)a[1].I > 2 ? 0 : o.Words[a[1].I]); };
            T[0x030] = a => { var o = O(a[0]); if (o != null) o.Dir = a[1].I << 16; return Z; };
            T[0x031] = a => { var o = O(a[0]); if (o != null) o.Field66 = (short)a[1].I; return Z; };

            // ---- battle field: delegated ----
            for (int id = 0x100; id <= 0x139; id++)
            {
                int k = id;
                T[k] = a => Battle != null ? Battle.Call(k, a) : Z;
            }
            T[0x103] = a => I(a[0].I * 0x60 + 0x30);
            T[0x104] = a => I(a[0].I * 0x48 + 0x24);
            T[0x105] = a => { var o = O(a[0]); return I(o == null ? 0 : o.X >> 16); };
            T[0x106] = a => { var o = O(a[0]); return I(o == null ? 0 : o.Y >> 16); };
            T[0x107] = a => { var o = O(a[0]); return I(o == null ? 0 : o.Z >> 16); };
            T[0x108] = a => I(a[0].I / 0x60);
            T[0x109] = a => I(a[0].I / 0x48);
            T[0x12D] = a => I(0x47);
            T[0x12E] = a => I(0x0E);
            T[0x12F] = a => { Brightness = Math.Min(a[0].I, 16); return Z; };
            T[0x130] = a => I(Brightness);
            T[0x132] = a => I(0x1AA0);
            T[0x133] = a => I(0x3F0);

            // ---- utilities ----
            T[0x200] = a => a[0].R is General g ? Val.S(g.Name) : a[0].R is King k2 ? Val.S(k2.Name) : a[0].IsStr ? a[0] : Val.S(null);
            T[0x201] = a => I((int)(Sin8(a[0].I) * a[1].I + 0.5));
            T[0x202] = a => I((int)(Cos8(a[0].I) * a[1].I + 0.5));
            T[0x203] = a => I(0x140 + Map.MapWorld.ViewX);
            T[0x204] = a => I(0xF0 + Map.MapWorld.ViewY);
            T[0x205] = a => { Map.MapWorld.CenterView(a[0].I, a[1].I); return Z; };
            T[0x206] = a =>
            {
                var g = Gen(a[0]); if (g == null) return Z;
                if (g.Str >= 90 || g.Int >= 90) return Z;
                return I(g.Str >= 75 || g.Int >= 75 ? 1 : 2);
            };
            T[0x209] = a => { CaptiveKill?.Invoke(); return Z; };
            T[0x210] = a => { CaptiveFree?.Invoke(); return Z; };
            T[0x211] = a => { CaptiveYield?.Invoke(); return Z; };
            T[0x212] = a => I(OptionC4);

            // ---- sound, debug, random, spawn ----
            T[0x300] = a => { if (O(a[0]) != null && a[1].IsStr) PlaySound(Latin(a[1].Str)); return Z; };
            T[0x301] = a => { if (a[0].IsStr) PlaySound(Latin(a[0].Str)); return Z; };
            T[0x302] = a => { Vm.Log("[script] " + Latin(a[0].Str)); return Z; };
            T[0x303] = a =>
            {
                int lo = Math.Min(a[0].I, a[1].I), hi = Math.Max(a[0].I, a[1].I);
                return I(Rng.Rand(hi - lo + 1) + lo);
            };
            for (int n = 5; n <= 10; n++)
            {
                T[0x310 + n - 5] = a =>
                {
                    var args = new Val[a.Length - 1];
                    Array.Copy(a, 1, args, 0, args.Length);
                    Vm.RunByName(Vm.Current?.Owner ?? 0, a[0].Str, args);
                    return Z;
                };
            }
        }

        static Val Ghost(Val h, int fa, int fb, int shrink)
        {
            var o = O(h); if (o == null) return Z;
            var g = Objects.Create(o.X >> 16, o.Y >> 16, o.Z >> 16, o.Dir >> 16, 0x3F4);
            if (g == null) return Z;
            g.X = o.X; g.Y = o.Y; g.Z = o.Z; g.Dir = o.Dir;
            SetFade(g, fa, fb);
            if (shrink != 0) g.Shrink = shrink;
            g.Flags = o.Flags | 0x40000;
            g.ShapeOverride = o.ShapeOverride ?? o.Frame?.Shape(Objects.Data);
            g.ScaleX = o.ScaleX; g.ScaleY = o.ScaleY;
            g.Link = o.Id;
            return I(g.Id);
        }

        /// <summary>0x40A828 SetFade, then Recompute 0x40A760.</summary>
        public static void SetFade(Obj o, int a, int b)
        {
            o.FadeAcc = 16 << 16; o.FadeParams = a << 16 | (b & 0xFFFF); o.FadePeriod = b; o.Flags |= 0x40000;
            Recompute(o);
        }

        public static void Recompute(Obj o)
        {
            int a = o.FadeParams >> 16;
            double f = o.FadeAcc / 65536.0 - (a == 0 ? 0 : 16.0 / a);
            if (f <= 0) f = 0;
            o.Mix = (int)f; o.FadeAcc = (int)(f * 65536.0);
        }
    }
}
