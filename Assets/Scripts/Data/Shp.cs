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
                        int c = d[p] | (d[p + 1] << 8);
                        int r = ((c >> 11) & 31) * level >> 4, g = ((c >> 5) & 63) * level >> 4, b = (c & 31) * level >> 4;
                        px[rowBase + tx] = (ushort)((r << 11) | (g << 5) | b);
                    }
                }
            }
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
