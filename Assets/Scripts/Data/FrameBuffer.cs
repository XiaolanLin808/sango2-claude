using System;

namespace Sango2.Data
{
    /// <summary>
    /// A 16-bit RGB565 software framebuffer, the same pixel format the original game draws in.
    /// It is uploaded to a GPU texture once per frame.
    /// </summary>
    public sealed class FrameBuffer
    {
        public readonly int Width, Height;
        public readonly ushort[] Pixels;
        public int ClipX0, ClipY0, ClipX1, ClipY1;

        public FrameBuffer(int width, int height)
        {
            Width = width; Height = height;
            Pixels = new ushort[width * height];
            ResetClip();
        }

        public void ResetClip() { ClipX0 = 0; ClipY0 = 0; ClipX1 = Width; ClipY1 = Height; }

        public void SetClip(int x, int y, int w, int h)
        {
            ClipX0 = Math.Max(0, x); ClipY0 = Math.Max(0, y);
            ClipX1 = Math.Min(Width, x + w); ClipY1 = Math.Min(Height, y + h);
        }

        public void Clear(ushort c)
        {
            for (int i = 0; i < Pixels.Length; i++) Pixels[i] = c;
        }

        public void FillRect(int x, int y, int w, int h, ushort c)
        {
            int x0 = Math.Max(ClipX0, x), y0 = Math.Max(ClipY0, y);
            int x1 = Math.Min(ClipX1, x + w), y1 = Math.Min(ClipY1, y + h);
            for (int yy = y0; yy < y1; yy++)
            {
                int row = yy * Width;
                for (int xx = x0; xx < x1; xx++) Pixels[row + xx] = c;
            }
        }

        /// <summary>Darkens a rectangle by half, as used for dimmed menu backgrounds.</summary>
        public void DimRect(int x, int y, int w, int h)
        {
            int x0 = Math.Max(ClipX0, x), y0 = Math.Max(ClipY0, y);
            int x1 = Math.Min(ClipX1, x + w), y1 = Math.Min(ClipY1, y + h);
            for (int yy = y0; yy < y1; yy++)
            {
                int row = yy * Width;
                for (int xx = x0; xx < x1; xx++) Pixels[row + xx] = (ushort)((Pixels[row + xx] >> 1) & 0x7BEF);
            }
        }

        /// <summary>TintRect (0x46B800, op 8): dst = Half(dst, colour &amp; 0xF7DE).</summary>
        public void TintRect(int x, int y, int w, int h, ushort colour)
        {
            int x0 = Math.Max(ClipX0, x), y0 = Math.Max(ClipY0, y);
            int x1 = Math.Min(ClipX1, x + w), y1 = Math.Min(ClipY1, y + h);
            int c = colour & 0xF7DE;
            for (int yy = y0; yy < y1; yy++)
            {
                int row = yy * Width;
                for (int xx = x0; xx < x1; xx++) Pixels[row + xx] = Brightness.Half(Pixels[row + xx], c);
            }
        }

        public static ushort Rgb(int r, int g, int b) => (ushort)(((r >> 3) << 11) | ((g >> 2) << 5) | (b >> 3));
    }
}
