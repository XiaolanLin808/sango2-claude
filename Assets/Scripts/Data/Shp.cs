using System;
using System.IO;

namespace Sango2.Data
{
    /// <summary>
    /// One SHP sprite ("TLHS"). Header: 0x00 "TLHS", 0x08 bpp=2, 0x10 key colour, 0x14 width,
    /// 0x18 height, 0x1C hotspot x, 0x20 hotspot y, 0x24 u32 rowOffset[height] (absolute).
    /// Each row is a list of {u16 x, u16 n, n × RGB565}, ended by 0xFFFF. Uncovered pixels are transparent.
    /// The RLE data is kept as-is and blitted straight into an RGB565 framebuffer.
    /// </summary>
    public sealed class Shp
    {
        public readonly int Width, Height, HotX, HotY;
        readonly byte[] _d;
        readonly int[] _rows;

        public Shp(byte[] data)
        {
            if (data == null || data.Length < 0x24 || data[0] != 'T' || data[1] != 'L' || data[2] != 'H' || data[3] != 'S')
                throw new InvalidDataException("Not an SHP (missing TLHS magic)");
            _d = data;
            Width = BitConverter.ToInt32(data, 0x14);
            Height = BitConverter.ToInt32(data, 0x18);
            HotX = BitConverter.ToInt32(data, 0x1C);
            HotY = BitConverter.ToInt32(data, 0x20);
            if (Width < 0 || Height < 0 || 0x24 + 4L * Height > data.Length) throw new InvalidDataException("Bad SHP size");
            _rows = new int[Height];
            for (int y = 0; y < Height; y++) _rows[y] = BitConverter.ToInt32(data, 0x24 + 4 * y);
        }

        /// <summary>
        /// Draws the sprite with its top-left at (dx, dy), clipped to the framebuffer's clip rectangle.
        /// </summary>
        public void Blit(FrameBuffer fb, int dx, int dy, bool flipX = false, int level = 16)
        {
            if (level < 16) { BlitLevel(fb, dx, dy, flipX, level < 0 ? 0 : level); return; }
            var d = _d; var px = fb.Pixels; int stride = fb.Width;
            int cx0 = fb.ClipX0, cy0 = fb.ClipY0, cx1 = fb.ClipX1, cy1 = fb.ClipY1;
            for (int y = 0; y < Height; y++)
            {
                int ty = dy + y;
                if (ty < cy0) continue;
                if (ty >= cy1) break;
                int p = _rows[y];
                int rowBase = ty * stride;
                while (p + 2 <= d.Length)
                {
                    int x = d[p] | (d[p + 1] << 8);
                    if (x == 0xFFFF) break;
                    int n = d[p + 2] | (d[p + 3] << 8);
                    p += 4;
                    for (int i = 0; i < n; i++, p += 2)
                    {
                        int tx = flipX ? dx + Width - 1 - (x + i) : dx + x + i;
                        if (tx < cx0 || tx >= cx1) continue;
                        px[rowBase + tx] = (ushort)(d[p] | (d[p + 1] << 8));
                    }
                }
            }
        }

        void BlitLevel(FrameBuffer fb, int dx, int dy, bool flipX, int level)
        {
            var d = _d; var px = fb.Pixels; int stride = fb.Width;
            int cx0 = fb.ClipX0, cy0 = fb.ClipY0, cx1 = fb.ClipX1, cy1 = fb.ClipY1;
            for (int y = 0; y < Height; y++)
            {
                int ty = dy + y;
                if (ty < cy0) continue;
                if (ty >= cy1) break;
                int p = _rows[y];
                int rowBase = ty * stride;
                while (p + 2 <= d.Length)
                {
                    int x = d[p] | (d[p + 1] << 8);
                    if (x == 0xFFFF) break;
                    int n = d[p + 2] | (d[p + 3] << 8);
                    p += 4;
                    for (int i = 0; i < n; i++, p += 2)
                    {
                        int tx = flipX ? dx + Width - 1 - (x + i) : dx + x + i;
                        if (tx < cx0 || tx >= cx1) continue;
                        px[rowBase + tx] = Brightness.T(level, d[p] | (d[p + 1] << 8));
                    }
                }
            }
        }

        /// <summary>
        /// Scaled draw (builder 0x4566E2, SPEC_RENDER §3.5): hotspot at (x, y), 16.16 scales, negative = mirror,
        /// nearest sampling with the original's ceil/truncate rounding.
        /// </summary>
        public const int ModeCopy = 0, ModeAlpha = 1, ModeAdd = 2, ModeSub = 3;

        /// <param name="mode">ModeCopy op 1; ModeAlpha op 0xA (T_a(src) + T_(16-a)(dst), no saturation);
        /// ModeAdd op 0x18 (SatAdd); ModeSub op 0x1B (SatSub from dst).</param>
        public void BlitScaled(FrameBuffer fb, int X, int Y, int sx, int sy, int level = 16, int mode = ModeCopy, int alpha = 16)
        {
            if (Math.Abs(sx) <= 2 || Math.Abs(sy) <= 2) return;
            var d = _d; var px = fb.Pixels; int stride = fb.Width;
            int cx0 = fb.ClipX0, cy0 = fb.ClipY0, cx1 = fb.ClipX1, cy1 = fb.ClipY1;
            int ya = Y + (int)(((long)-HotY * sy + 0xFFFF) >> 16);
            long hh = (long)Height * sy + 0xFFFF;
            int rows, first;
            if (sy > 0) { rows = (int)(hh >> 16); first = ya; }
            else { rows = (int)((uint)(-hh) >> 16); first = ya - (rows - 1); }
            long invx = (1L << 32) / sx, invy = (1L << 32) / sy;
            long acc = invy < 0 ? -invy * (rows - 1) : 0;
            for (int r = 0; r < rows; r++, acc += invy)
            {
                int ty = first + r;
                if (ty < cy0 || ty >= cy1) continue;
                int srcRow = (int)((ulong)acc >> 16);
                if (srcRow < 0 || srcRow >= Height) continue;
                int p = _rows[srcRow]; int rowBase = ty * stride;
                while (p + 2 <= d.Length)
                {
                    int x = d[p] | (d[p + 1] << 8);
                    if (x == 0xFFFF) break;
                    int c = d[p + 2] | (d[p + 3] << 8);
                    int src = p + 4;
                    p = src + 2 * c;
                    long o = x - HotX;
                    int start = X + (int)(((o * sx + 0xFFFF) & ~0xFFFFL) >> 16);
                    int n = (int)(((long)c * sx + 0xFFFF) >> 16);
                    long si, step = invx;
                    int count;
                    if (n >= 0) { count = n; si = 0; }
                    else { count = -n; start -= count - 1; si = -invx * (count - 1); }
                    for (int k = 0; k < count; k++, si += step)
                    {
                        int tx = start + k;
                        if (tx < cx0 || tx >= cx1) continue;
                        int i = (int)(si >> 16);
                        if (i < 0 || i >= c) continue;
                        int v = d[src + 2 * i] | (d[src + 2 * i + 1] << 8);
                        if (mode == ModeCopy) px[rowBase + tx] = level < 16 ? Brightness.T(level < 0 ? 0 : level, v) : (ushort)v;
                        else px[rowBase + tx] = BlendPixel(mode, px[rowBase + tx], v, level, alpha);
                    }
                }
            }
        }

        static ushort BlendPixel(int mode, int dst, int src, int level, int alpha)
        {
            int lv = level < 0 ? 0 : level;
            switch (mode)
            {
                case ModeAlpha:
                {
                    int a = alpha * lv >> 4;   // [I] the level scales the source weight like 0x46BA30
                    return (ushort)((Brightness.T(a, src) + Brightness.T(16 - alpha, dst)) & 0xFFFF);
                }
                case ModeAdd: return SatAdd(lv < 16 ? Brightness.T(lv, src) : src, dst);
                case ModeSub: return SatSub(dst, lv < 16 ? Brightness.T(lv, src) : src);
            }
            return (ushort)src;
        }

        /// <summary>SPEC_RENDER §3.3 saturating 565 add, with the exe's carry quirks.</summary>
        public static ushort SatAdd(int a, int b)
        {
            int s = a + b; int c = s >> 16; s = ((s & 0xFFFF) + c) & 0xFFFF;
            int k = (a ^ b ^ s) & 0xFFF;
            return (ushort)(s | ((k & 1) != 0 ? 0xF800 : 0) | ((k & 0x800) != 0 ? 0x07E0 : 0) | ((k & 0x20) != 0 ? 0x001F : 0));
        }

        /// <summary>SPEC_RENDER §3.3 saturating 565 subtract a − b.</summary>
        public static ushort SatSub(int a, int b)
        {
            int s = a - b; int br = s < 0 ? 1 : 0; s = (s - br) & 0xFFFF;
            int k = (a ^ b ^ s) & 0xFFF;
            int m = 0xFFFF; if ((k & 1) != 0) m &= 0x07FF; if ((k & 0x800) != 0) m &= 0xF81F; if ((k & 0x20) != 0) m &= 0xFFE0;
            return (ushort)(s & m);
        }

        /// <summary>0x46CED0: a copy with every pixel passed through a 64K colour table.</summary>
        public Shp Mapped(ushort[] lut)
        {
            var d = (byte[])_d.Clone();
            for (int y = 0; y < Height; y++)
            {
                int p = _rows[y];
                while (p + 2 <= d.Length)
                {
                    int x = d[p] | (d[p + 1] << 8);
                    if (x == 0xFFFF) break;
                    int n = d[p + 2] | (d[p + 3] << 8);
                    p += 4;
                    for (int i = 0; i < n; i++, p += 2)
                    {
                        ushort c = lut[d[p] | (d[p + 1] << 8)];
                        d[p] = (byte)c; d[p + 1] = (byte)(c >> 8);
                    }
                }
            }
            return new Shp(d);
        }

        /// <summary>Draws the sprite so that its hotspot lands on (x, y).</summary>
        public void BlitAtHotspot(FrameBuffer fb, int x, int y, bool flipX = false)
            => Blit(fb, flipX ? x - (Width - HotX) : x - HotX, y - HotY, flipX);

        /// <summary>Decodes to RGBA32 (top-down rows) for tools and tests.</summary>
        public byte[] ToRgba32()
        {
            var o = new byte[Width * Height * 4];
            for (int y = 0; y < Height; y++)
            {
                int p = _rows[y];
                while (true)
                {
                    int x = _d[p] | (_d[p + 1] << 8);
                    if (x == 0xFFFF) break;
                    int n = _d[p + 2] | (_d[p + 3] << 8);
                    p += 4;
                    for (int i = 0; i < n; i++, p += 2)
                    {
                        if (x + i >= Width) continue;
                        int c = _d[p] | (_d[p + 1] << 8), k = (y * Width + x + i) * 4;
                        o[k] = (byte)(((c >> 11) & 31) * 255 / 31);
                        o[k + 1] = (byte)(((c >> 5) & 63) * 255 / 63);
                        o[k + 2] = (byte)((c & 31) * 255 / 31);
                        o[k + 3] = 255;
                    }
                }
            }
            return o;
        }
    }
}
