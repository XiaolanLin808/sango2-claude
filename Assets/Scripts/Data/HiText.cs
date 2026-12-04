using System.Collections.Generic;

namespace Sango2.Data
{
    /// <summary>
    /// Records every glyph <see cref="Big5Font"/> draws into the display framebuffer during a frame, with the
    /// pixels it wrote and what they covered. At present time <see cref="Resolve"/> keeps the glyphs whose pixels are
    /// all still on screen (nothing drew over them after), erases those from the uploaded copy, and the display
    /// redraws them with a system font at screen resolution. Glyphs that were covered, dimmed or tinted stay as
    /// the original bitmap, so layering is always correct.
    /// </summary>
    public static class HiText
    {
        public struct Glyph
        {
            public char Ch;                         // Unicode, 0 = no system-font form (keep the bitmap)
            public short X, Y, W, Size;             // cell in framebuffer pixels
            public short Cx0, Cy0, Cx1, Cy1;        // clip at draw time
            public ushort Color;
            public int LogStart, LogEnd;            // range in the pixel log
            public bool Valid;
        }

        /// <summary>Set by the display: only text drawn into this framebuffer is recorded.</summary>
        public static FrameBuffer Target;
        public static bool Enabled = true;

        static ushort[] _map;                       // SANGO.IDX cell -> Unicode (Resources/Big5Map.bytes)
        public static readonly List<Glyph> Glyphs = new List<Glyph>(1024);
        static int[] _logPix = new int[1 << 16];
        static ushort[] _logOld = new ushort[1 << 16];
        static int _logN;
        static int[] _owner;                        // per pixel: index+1 of the last glyph that wrote it
        static bool[] _locked;

        public static void SetMap(byte[] bytes)
        {
            if (bytes == null) { _map = null; return; }
            _map = new ushort[bytes.Length / 2];
            System.Buffer.BlockCopy(bytes, 0, _map, 0, _map.Length * 2);
        }

        public static bool Recording(FrameBuffer fb) => Enabled && _map != null && fb == Target && fb != null;

        static char Unicode(byte lead, byte trail)
        {
            if (lead == 0)
                return trail > 0x20 && trail < 0x7F ? (char)trail : '\0';
            int t;
            if (trail >= 0x40 && trail <= 0x7E) t = trail - 0x40;
            else if (trail >= 0xA1 && trail <= 0xFE) t = trail - 0x62;
            else return '\0';
            int cell = (lead - 0x81) * 157 + t;
            return cell >= 0 && cell < _map.Length ? (char)_map[cell] : '\0';
        }

        /// <summary>Starts a glyph (lead 0 = single-byte). Returns its index for <see cref="Log"/>.</summary>
        public static int Begin(FrameBuffer fb, byte lead, byte trail, int x, int y, int w, int size, ushort color)
        {
            if (_owner == null || _owner.Length != fb.Pixels.Length) { _owner = new int[fb.Pixels.Length]; _locked = new bool[fb.Pixels.Length]; }
            Glyphs.Add(new Glyph
            {
                Ch = Unicode(lead, trail), X = (short)x, Y = (short)y, W = (short)w, Size = (short)size, Color = color,
                Cx0 = (short)fb.ClipX0, Cy0 = (short)fb.ClipY0, Cx1 = (short)fb.ClipX1, Cy1 = (short)fb.ClipY1,
                LogStart = _logN, LogEnd = _logN
            });
            return Glyphs.Count - 1;
        }

        /// <summary>Called before glyph <paramref name="g"/> writes pixel <paramref name="p"/>.</summary>
        public static void Log(int g, int p, ushort old)
        {
            if (_logN == _logPix.Length)
            {
                System.Array.Resize(ref _logPix, _logN * 2);
                System.Array.Resize(ref _logOld, _logN * 2);
            }
            _logPix[_logN] = p; _logOld[_logN] = old; _logN++;
            _owner[p] = g + 1;
        }

        public static void End(int g)
        {
            var e = Glyphs[g]; e.LogEnd = _logN; Glyphs[g] = e;
        }

        /// <summary>
        /// Decides which glyphs are still intact and writes into <paramref name="upload"/> (a copy of the frame)
        /// what was under them. Returns the number of glyphs to redraw.
        /// </summary>
        public static int Resolve(ushort[] frame, ushort[] upload)
        {
            int n = 0;
            for (int i = 0; i < Glyphs.Count; i++)
            {
                var e = Glyphs[i];
                bool ok = e.Ch != '\0' && e.LogEnd > e.LogStart;
                for (int k = e.LogStart; ok && k < e.LogEnd; k++)
                {
                    int p = _logPix[k];
                    ok = frame[p] == Glyphs[_owner[p] - 1].Color;   // still the colour of the glyph on top
                }
                e.Valid = ok; Glyphs[i] = e;
            }
            // Undo in reverse order; a pixel a later bitmap glyph still shows is left alone.
            for (int i = Glyphs.Count - 1; i >= 0; i--)
            {
                var e = Glyphs[i];
                if (e.Valid)
                {
                    n++;
                    for (int k = e.LogStart; k < e.LogEnd; k++)
                    {
                        int p = _logPix[k];
                        if (!_locked[p]) upload[p] = _logOld[k];
                    }
                }
                else
                    for (int k = e.LogStart; k < e.LogEnd; k++) _locked[_logPix[k]] = true;
            }
            return n;
        }

        /// <summary>Forgets the frame's glyphs.</summary>
        public static void Clear()
        {
            for (int k = 0; k < _logN; k++) { int p = _logPix[k]; _owner[p] = 0; _locked[p] = false; }
            _logN = 0;
            Glyphs.Clear();
        }
    }
}
