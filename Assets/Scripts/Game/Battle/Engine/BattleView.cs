using System;
using System.Collections.Generic;
using Sango2.Boot;
using Sango2.Data;
using Sango2.Game.Engine;

namespace Sango2.Game.Battle.Engine
{
    /// <summary>
    /// Battle camera, perspective tables and the floor (SPEC_BATTLE S3.3, S4.2; SPEC_RENDER §3.7), and the
    /// generic object draw 0x43FF4E / 0x4402D9 (OTH.4). Coordinates are 640×480 layout pixels.
    /// </summary>
    public static class BattleView
    {
        public static int CamX, CamY;                        // 0x4AC368 / 0x4AC370
        public static int Horizon = 8, CamH = 0xEE, Focal = 0x26C;   // 0x4A8A54 / 0x4A8A5C / 0x4A8A48
        public static int FloorH;                            // 0x4B7B10 = screen h - 0x80
        public static int MaxDist;                           // 0x4B0388
        public static readonly int[] RowTab = new int[0x1000];     // 0x4AC380
        public static readonly int[] ScaleTab = new int[0x1000];   // 0x4B7B20

        public static ushort[] FloorTex;                     // 0x4B4C40, already 565 and flipped (0x46B2D0)
        public static int FloorW, FloorHt;                   // 0x4B3C9C / 0x4B4C28

        public const int ScreenH = 480, ViewW = 640;
        public const int ClipY0 = 0x60, ClipY1 = 0x162;      // forced by 0x46BD10

        /// <summary>0x441D75: the far limit, then the per-depth tables.</summary>
        public static void Setup()
        {
            FloorH = ScreenH - 0x80;
            int h = FloorH - Horizon;
            MaxDist = (CamH - h) * Focal / h - 1;
            BuildTables();
        }

        /// <summary>0x441C9A.</summary>
        static void BuildTables()
        {
            for (int i = 0; i < 0x1000; i++)
            {
                int d = i - 0x400 + MaxDist + Focal;
                if (d == 0) d = 1;
                int scale = (Focal << 16) / d;
                int row = CamH * Focal / d + Horizon;
                if (row < 0x61) row = 0x60;
                if (scale < 1) { RowTab[i] = 0x10000; ScaleTab[i] = 0x10000; }
                else { RowTab[i] = row; ScaleTab[i] = scale; }
            }
        }

        // ---- night tint (0x4A666C, tint object 0x4A7BD8) ----

        /// <summary>0x4A666C: draw the floor, layers and OF_BACKGROUND objects through the tint table.</summary>
        public static bool Night;
        static ushort[] _tint;
        static ushort[] _floorTint;
        static readonly Dictionary<Shp, Shp> _tinted = new Dictionary<Shp, Shp>();

        /// <summary>0x46CE60: channel table, pct = ftol(v·0.5555…), out = min(255, i·pct/100).</summary>
        static byte[] Channel(int v)
        {
            int pct = (int)(v * 0.5555555555555556);
            var t = new byte[256];
            for (int i = 0; i < 256; i++) t[i] = (byte)(pct == 100 ? i : Math.Min(255, i * pct / 100));
            return t;
        }

        /// <summary>0x46D0A0 + 0x43A662: build the 565 table (0x46D7A0 / 0x46D8E0) and switch the field to it.</summary>
        public static void SetTint(int r, int g, int b)
        {
            var R = Channel(r); var G = Channel(g); var B = Channel(b);
            var lut = new ushort[0x10000];
            for (int c = 0; c < 0x10000; c++)
                lut[c] = (ushort)(((((R[(c >> 8) & 0xF8] & 0xF8) << 5) | (G[(c >> 3) & 0xFC] & 0xFC)) << 3) | (B[(c & 0x1F) * 8] >> 3));
            _tint = lut; _tinted.Clear(); _floorTint = null; Night = true;
        }

        /// <summary>0x43A750: back to the normal field.</summary>
        public static void ClearTint() { Night = false; _tinted.Clear(); _floorTint = null; }

        /// <summary>The shape to draw for a layer or OF_BACKGROUND object (0x46D0C0, converted once).</summary>
        public static Shp Tinted(Shp s)
        {
            if (!Night || s == null || _tint == null) return s;
            if (!_tinted.TryGetValue(s, out var t)) _tinted[s] = t = s.Mapped(_tint);
            return t;
        }

        static ushort[] FloorPixels()
        {
            if (!Night || _tint == null || FloorTex == null) return FloorTex;
            if (_floorTint == null)
            {
                _floorTint = new ushort[FloorTex.Length];
                for (int i = 0; i < FloorTex.Length; i++) _floorTint[i] = _tint[FloorTex[i]];   // 0x46D110
            }
            return _floorTint;
        }

        /// <summary>0x441E07: camX in [0xF0, 0x19A0], camY in [0, 800].</summary>
        public static void Clamp()
        {
            if (CamX < 0xF1) CamX = 0xF0;
            if (CamX > 0x199F) CamX = 0x19A0;
            if (CamY < 0) CamY = 0;
            if (CamY > 800) CamY = 800;
        }

        /// <summary>0x44270A: an 18-byte TGA header, then w·h 16-bit pixels; 0x46B2D0 makes them 565 and flips rows.</summary>
        public static bool LoadFloor(byte[] tga)
        {
            FloorTex = null;
            if (tga == null || tga.Length < 0x12) return false;
            int w = BitConverter.ToInt16(tga, 0xC), h = BitConverter.ToInt16(tga, 0xE);
            if (w <= 0 || h <= 0 || tga.Length < 0x12 + w * h * 2) return false;
            var t = new ushort[w * h];
            for (int y = 0; y < h; y++)
            {
                int src = 0x12 + (h - 1 - y) * w * 2, dst = y * w;
                for (int x = 0; x < w; x++)
                {
                    int c = tga[src + 2 * x] | (tga[src + 2 * x + 1] << 8);
                    t[dst + x] = (ushort)(((c & 0xFFE0) << 1) | (c & 0x1F));
                }
            }
            FloorTex = t; FloorW = w; FloorHt = h; _floorTint = null;
            return true;
        }

        /// <summary>0x46BE10(U = camX, V = maxDist - camY) through routine R10 (SPEC_RENDER §3.7).</summary>
        public static void DrawFloor(FrameBuffer fb, int originX, int level)
        {
            if (FloorTex == null) return;
            var tex = FloorPixels();
            int X = 0x140, Y = Horizon, U = CamX, V = MaxDist - CamY, K = CamH, Hc = Focal;
            int umask = FloorW - 1, vmask = FloorHt - 1, w = FloorW;
            var px = fb.Pixels; int stride = fb.Width;
            int cx0 = -originX, cx1 = fb.Width - originX;   // the full frame: wider screens show more ground
            // Below ClipY1 the original screen is all HUD; on a wider screen the ground continues to the bottom
            // beside the 640 HUD, so those rows draw only the side strips.
            int y1 = fb.Height;
            for (int y = Math.Max(Y, ClipY0); y < y1; y++)
            {
                bool sidesOnly = y >= ClipY1;
                if (sidesOnly && originX <= 0) break;
                int d = y - Y; if (d == 0) d = 1;
                int step = (K << 16) / d;
                int v = (V - (int)(((long)(step - 0x10000) * ((long)Hc << 16)) >> 32)) & vmask;
                int row = v * w;
                long p = (long)((cx0 - X) << 16) * step;
                int u = ((int)(p >> 32) + U) & umask;
                uint frac = (uint)p >> 16;
                int stepInt = (int)((uint)step >> 16), stepFrac = step & 0xFFFF;
                int dst = y * stride + originX;
                for (int x = cx0; x < cx1; x++)
                {
                    int sx = originX + x;
                    if (sx >= 0 && sx < stride && !(sidesOnly && x >= 0 && x < ViewW))
                    {
                        ushort c = tex[row + u];
                        px[dst + x] = level < 16 ? Brightness.T(level, c) : c;
                    }
                    frac += (uint)stepFrac; u = (u + stepInt + (int)(frac >> 16)) & umask; frac &= 0xFFFF;
                }
            }
        }

        /// <summary>The parallax offset of a background layer of width w in a view of width view (0x4419A0 at 640).</summary>
        public static int LayerOffset(int w, int view = ViewW)
        {
            int off = (w - view) * (CamX + 0x100) / 0x1BA0;
            if (off < 1) off = 0;
            if (off >= w - view) off = w - view;
            return off;
        }

        /// <summary>
        /// Draws a background layer across the whole frame. At 640 this is the original 0x4419A0 placement; on a wider
        /// screen a layer at least as wide as the frame scrolls over the full width, and a narrower one is stretched
        /// horizontally just enough to fill it (it then stays put).
        /// </summary>
        public static void DrawLayer(FrameBuffer fb, Shp s, int level)
        {
            int W = fb.Width;
            if (s.Width >= W) s.Blit(fb, -LayerOffset(s.Width, W) - s.HotX, -s.HotY, false, level);
            else s.BlitScaled(fb, 0, 0, (int)(((long)W << 16) / s.Width) + 1, 0x10000, level);
        }

        /// <summary>0x43A562: world → screen with the per-depth tables; off-screen gives sx = sy = -0x100.</summary>
        public static void Project(int x, int y, int z, out int sx, out int sy, out int scale)
        {
            int idx = ((y >> 16) - CamY + 0x400) & 0x3FFF;
            if (idx >= 0x1000) { sx = sy = -0x100; scale = 0; return; }
            scale = ScaleTab[idx];
            sy = RowTab[idx] - (int)(((long)(z >> 16) * scale) >> 16);
            sx = (int)(((long)((x >> 16) - CamX) * scale) >> 16) + 0x140;
        }

        struct Item { public Obj O; public Shp S; public int X, Y, Sx, Sy, Depth, Seq; }
        static readonly List<Item> _items = new List<Item>();

        static GameData _data;
        static int _seq, _extra;

        /// <summary>0x4402D9: every visible object, back to front by depth. Blend variants are Task 4.</summary>
        public static void DrawObjects(FrameBuffer fb, int originX, GameData data, int bgLevel)
        {
            _items.Clear();
            _data = data; _seq = 0; _extra = originX;
            foreach (var o in Objects.Snapshot())
            {
                if (!o.Live || (o.Flags & 0x80) != 0) continue;
                if (o.Handler(o, OM.Draw, 0) == OM.Drawn) continue;
                Submit(o, null, o.Z);
            }
            _items.Sort((a, b) => a.Depth != b.Depth ? a.Depth.CompareTo(b.Depth) : a.Seq.CompareTo(b.Seq));
            foreach (var it in _items)
            {
                var o = it.O; uint f = o.Flags;
                int level = (f & OF.Background) != 0 && bgLevel != 16 ? (bgLevel & 0xF) : 16;   // 0x48E520
                int mix = Math.Max(0, Math.Min(16, o.Mix));
                int mode = Shp.ModeCopy;
                if ((f & OF.WhiteLight) != 0) mode = Shp.ModeAdd;
                else if ((f & OF.DarkLight) != 0) mode = Shp.ModeSub;
                else if ((f & OF.Mixer) != 0) mode = Shp.ModeAlpha;
                // 0x43FF4E: OF_MIXER with a light draw sets the global alpha (0x455E4A) for that one draw
                if (mode != Shp.ModeAlpha && mode != Shp.ModeCopy && (f & OF.Mixer) != 0) level = Math.Min(level, mix);
                it.S.BlitScaled(fb, originX + it.X, it.Y, it.Sx, it.Sy, level, mode, mix);
            }
        }

        /// <summary>0x43FF4E DrawObject: queue o with an optional shape (the +0x70 override) and z.</summary>
        public static void Submit(Obj o, Shp shapeOverride, int z)
        {
            Project(o.X, o.Y, z, out int rx, out int ry, out int scale);
            if (rx < -0x60 - _extra || rx > 0x2E0 + _extra || ry < 0 || ry > 0x2D0) return;   // widened by the side margins
            if ((o.Flags & OF.BigShape) != 0) o.ScaleX = o.ScaleY = 0xBD00;
            int sx = scale, sy = scale;
            if (o.ScaleX != 0x10000) sx = (int)((double)scale * o.ScaleX / 65536.0f);
            if (o.ScaleY != 0x10000) sy = (int)((double)scale * o.ScaleY / 65536.0f);
            var shape = shapeOverride ?? o.ShapeOverride ?? o.Frame?.Shape(_data);
            if (shape == null) return;
            if ((o.Flags & OF.Background) != 0) shape = Tinted(shape);
            int depth = Math.Max(1, 0x400 - ((o.Y >> 17) + 0x80));
            if (o.Field66 != -1) depth = o.Field66;
            int fx = o.Dir == 0 ? -sx : sx;
            _items.Add(new Item { O = o, S = shape, X = rx, Y = ry, Sx = fx, Sy = sy, Depth = depth, Seq = _seq++ });
        }

        /// <summary>The frame data the draw pass resolves shapes with.</summary>
        public static GameData Data => _data;
    }
}
