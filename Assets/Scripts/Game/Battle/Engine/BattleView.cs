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
            FloorTex = t; FloorW = w; FloorHt = h;
            return true;
        }

        /// <summary>0x46BE10(U = camX, V = maxDist - camY) through routine R10 (SPEC_RENDER §3.7).</summary>
        public static void DrawFloor(FrameBuffer fb, int originX, int level)
        {
            if (FloorTex == null) return;
            int X = 0x140, Y = Horizon, U = CamX, V = MaxDist - CamY, K = CamH, Hc = Focal;
            int umask = FloorW - 1, vmask = FloorHt - 1, w = FloorW;
            var px = fb.Pixels; int stride = fb.Width;
            int cx0 = 0, cx1 = ViewW;
            int y1 = Math.Min(ClipY1, fb.Height);
            for (int y = Math.Max(Y, ClipY0); y < y1; y++)
            {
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
                    if (sx >= 0 && sx < stride)
                    {
                        ushort c = FloorTex[row + u];
                        px[dst + x] = level < 16 ? Brightness.T(level, c) : c;
                    }
                    frac += (uint)stepFrac; u = (u + stepInt + (int)(frac >> 16)) & umask; frac &= 0xFFFF;
                }
            }
        }

        /// <summary>The parallax offset of a background layer of width w (0x4419A0).</summary>
        public static int LayerOffset(int w)
        {
            int off = (w - 640) * (CamX + 0x100) / 0x1BA0;
            if (off < 1) off = 0;
            if (off >= w - 640) off = w - 640;
            return off;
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
        static int _seq;

        /// <summary>0x4402D9: every visible object, back to front by depth. Blend variants are Task 4.</summary>
        public static void DrawObjects(FrameBuffer fb, int originX, GameData data, int bgLevel)
        {
            _items.Clear();
            _data = data; _seq = 0;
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
            if (rx < -0x60 || rx > 0x2E0 || ry < 0 || ry > 0x2D0) return;
            if ((o.Flags & OF.BigShape) != 0) o.ScaleX = o.ScaleY = 0xBD00;
            int sx = scale, sy = scale;
            if (o.ScaleX != 0x10000) sx = (int)((double)scale * o.ScaleX / 65536.0f);
            if (o.ScaleY != 0x10000) sy = (int)((double)scale * o.ScaleY / 65536.0f);
            var shape = shapeOverride ?? o.ShapeOverride ?? o.Frame?.Shape(_data);
            if (shape == null) return;
            int depth = Math.Max(1, 0x400 - ((o.Y >> 17) + 0x80));
            if (o.Field66 != -1) depth = o.Field66;
            int fx = o.Dir == 0 ? -sx : sx;
            _items.Add(new Item { O = o, S = shape, X = rx, Y = ry, Sx = fx, Sy = sy, Depth = depth, Seq = _seq++ });
        }

        /// <summary>The frame data the draw pass resolves shapes with.</summary>
        public static GameData Data => _data;
    }
}
