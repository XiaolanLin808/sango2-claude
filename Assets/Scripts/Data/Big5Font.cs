using System;

namespace Sango2.Data
{
    /// <summary>
    /// The game's own 1bpp bitmap fonts, addressed directly by Big5 byte pairs (all game text is Big5).
    /// SANGO.IDX: u16 glyph index per Big5 cell, at (lead-0x81)*157 + (trail&lt;0x80 ? trail-0x40 : trail-0x62).
    /// SANGO.20: 20 rows × 3 bytes per glyph. SANGO.15: 15 rows × 2 bytes per glyph. MSB is the leftmost pixel.
    /// ASCII: MINGASC.20 is 256 × (20 rows × 2 bytes, 10 px wide); OLDASC.15 is 256 × 15 bytes (8 px wide).
    /// </summary>
    public sealed class Big5Font
    {
        public readonly int Size;          // 15 or 20 (line height)
        public readonly int WideWidth;     // full-width glyph advance
        public readonly int NarrowWidth;   // ASCII glyph advance
        readonly byte[] _wide, _narrow;
        readonly ushort[] _index;
        readonly int _wideBytesPerRow, _narrowBytesPerRow;

        Big5Font(int size, byte[] wide, byte[] narrow, ushort[] index)
        {
            Size = size; _wide = wide; _narrow = narrow; _index = index;
            if (size == 20) { WideWidth = 20; _wideBytesPerRow = 3; NarrowWidth = 10; _narrowBytesPerRow = 2; }
            else { WideWidth = 15; _wideBytesPerRow = 2; NarrowWidth = 8; _narrowBytesPerRow = 1; }
        }

        public static Big5Font Load(PakArchive pak, int size)
        {
            var idxBytes = pak.Read("SANGO.IDX") ?? throw new InvalidOperationException("SANGO.IDX missing");
            var index = new ushort[idxBytes.Length / 2];
            Buffer.BlockCopy(idxBytes, 0, index, 0, index.Length * 2);
            var wide = pak.Read(size == 20 ? "SANGO.20" : "SANGO.15");
            var narrow = pak.Read(size == 20 ? "MINGASC.20" : "OLDASC.15");
            return new Big5Font(size, wide, narrow, index);
        }

        public static bool IsLead(byte b) => b >= 0x81 && b <= 0xFE;

        /// <summary>Glyph number for a Big5 pair, or -1.</summary>
        public int GlyphOf(byte lead, byte trail)
        {
            if (!IsLead(lead)) return -1;
            int t;
            if (trail >= 0x40 && trail <= 0x7E) t = trail - 0x40;
            else if (trail >= 0xA1 && trail <= 0xFE) t = trail - 0x62;
            else return -1;
            int cell = (lead - 0x81) * 157 + t;
            if (cell >= _index.Length) return -1;
            return _index[cell];   // glyph 0 is real: it is 一 (A440), the first common character
        }

        /// <summary>Width in pixels of a Big5 byte string.</summary>
        public int Measure(byte[] s, int start = 0, int len = -1)
        {
            if (len < 0) len = s.Length - start;
            int w = 0, end = start + len;
            for (int i = start; i < end; i++)
            {
                if (s[i] == 0) break;
                if (IsLead(s[i]) && i + 1 < end) { w += WideWidth; i++; }
                else w += NarrowWidth;
            }
            return w;
        }

        /// <summary>Draws a Big5 string; returns the x after the last glyph. '\n' starts a new line.</summary>
        public int Draw(FrameBuffer fb, byte[] s, int x, int y, ushort color, int start = 0, int len = -1)
        {
            if (len < 0) len = s.Length - start;
            int x0 = x, end = start + len;
            bool rec = HiText.Recording(fb);
            for (int i = start; i < end; i++)
            {
                byte b = s[i];
                if (b == 0) break;
                if (b == (byte)'\n') { x = x0; y += Size + 2; continue; }
                if (IsLead(b) && i + 1 < end)
                {
                    int g = GlyphOf(b, s[i + 1]);
                    if (g >= 0)
                    {
                        int h = rec ? HiText.Begin(fb, b, s[i + 1], x, y, WideWidth, Size, color) : -1;
                        DrawBits(fb, _wide, g * _wideBytesPerRow * Size, _wideBytesPerRow, WideWidth, x, y, color, h);
                        if (h >= 0) HiText.End(h);
                    }
                    x += WideWidth; i++;
                }
                else
                {
                    if (_narrow != null)
                    {
                        int h = rec ? HiText.Begin(fb, 0, b, x, y, NarrowWidth, Size, color) : -1;
                        DrawBits(fb, _narrow, b * _narrowBytesPerRow * Size, _narrowBytesPerRow, NarrowWidth, x, y, color, h);
                        if (h >= 0) HiText.End(h);
                    }
                    x += NarrowWidth;
                }
            }
            return x;
        }

        void DrawBits(FrameBuffer fb, byte[] bits, int off, int bpr, int w, int x, int y, ushort color, int hi)
        {
            var px = fb.Pixels;
            for (int r = 0; r < Size; r++)
            {
                int ty = y + r;
                if (ty < fb.ClipY0 || ty >= fb.ClipY1) continue;
                int ro = off + r * bpr;
                if (ro + bpr > bits.Length) return;
                for (int c = 0; c < w; c++)
                {
                    if ((bits[ro + (c >> 3)] & (0x80 >> (c & 7))) == 0) continue;
                    int tx = x + c;
                    if (tx < fb.ClipX0 || tx >= fb.ClipX1) continue;
                    int p = ty * fb.Width + tx;
                    if (hi >= 0) HiText.Log(hi, p, px[p]);
                    px[p] = color;
                }
            }
        }
    }
}
