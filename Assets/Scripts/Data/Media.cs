using System;
using System.IO;

namespace Sango2.Data
{
    /// <summary>Decoders for the PAK's non-sprite media: TGA/TEX (16-bit X1R5G5B5) and WAV (PCM).</summary>
    public static class Media
    {
        /// <summary>
        /// Uncompressed type-2 16-bit TGA (also used by .TEX backgrounds) converted to an RGB565 image.
        /// Handles both bottom-up and top-down origin.
        /// </summary>
        public static FrameBuffer DecodeTga(byte[] d)
        {
            if (d == null || d.Length < 18) throw new InvalidDataException("TGA too short");
            int idLen = d[0], type = d[2], bpp = d[16], desc = d[17];
            int w = d[12] | (d[13] << 8), h = d[14] | (d[15] << 8);
            if (type != 2 || bpp != 16) throw new InvalidDataException($"Unsupported TGA type {type}/{bpp}");
            int cmapLen = d[5] | (d[6] << 8), cmapBits = d[7];
            int p = 18 + idLen + cmapLen * ((cmapBits + 7) / 8);
            bool topDown = (desc & 0x20) != 0;
            var fb = new FrameBuffer(w, h);
            for (int y = 0; y < h; y++)
            {
                int ty = topDown ? y : h - 1 - y;
                for (int x = 0; x < w; x++, p += 2)
                {
                    if (p + 1 >= d.Length) return fb;
                    int c = d[p] | (d[p + 1] << 8);
                    // 555 -> 565: widen green to 6 bits.
                    int r = (c >> 10) & 31, g = (c >> 5) & 31, b = c & 31;
                    fb.Pixels[ty * w + x] = (ushort)((r << 11) | (g << 6) | ((g >> 4) << 5) | b);
                }
            }
            return fb;
        }

        /// <summary>
        /// TEX loader 0x41D2D4: skip an 18-byte header, read 640×480 16-bit pixels, convert 1555 → 565 as
        /// ((p &amp; 0xFFE0) &lt;&lt; 1 | p &amp; 0x1F) (green LSB 0, alpha dropped), and always flip vertically.
        /// </summary>
        public static ushort[] DecodeTex(byte[] d)
        {
            var o = new ushort[640 * 480];
            if (d == null) return o;
            for (int i = 0; i < 640 * 480; i++)
            {
                int p = 18 + i * 2;
                if (p + 1 >= d.Length) break;
                int c = d[p] | (d[p + 1] << 8);
                int row = i / 640, col = i % 640;
                o[(479 - row) * 640 + col] = (ushort)((((c & 0xFFE0) << 1) | (c & 0x1F)) & 0xFFFF);
            }
            return o;
        }

        public struct Pcm { public float[] Samples; public int Channels; public int Rate; }

        /// <summary>RIFF/WAVE PCM 8- or 16-bit.</summary>
        public static Pcm DecodeWav(byte[] d)
        {
            if (d == null || d.Length < 12 || d[0] != 'R' || d[1] != 'I' || d[2] != 'F' || d[3] != 'F')
                throw new InvalidDataException("Not a WAV");
            int p = 12, ch = 1, rate = 22050, bits = 16;
            while (p + 8 <= d.Length)
            {
                string id = IniDoc.Ascii(d, p, 4);
                int len = BitConverter.ToInt32(d, p + 4);
                int body = p + 8;
                if (id == "fmt ")
                {
                    ch = BitConverter.ToInt16(d, body + 2);
                    rate = BitConverter.ToInt32(d, body + 4);
                    bits = BitConverter.ToInt16(d, body + 14);
                }
                else if (id == "data")
                {
                    len = Math.Min(len, d.Length - body);
                    float[] s;
                    if (bits == 16)
                    {
                        s = new float[len / 2];
                        for (int i = 0; i < s.Length; i++) s[i] = BitConverter.ToInt16(d, body + i * 2) / 32768f;
                    }
                    else
                    {
                        s = new float[len];
                        for (int i = 0; i < s.Length; i++) s[i] = (d[body + i] - 128) / 128f;
                    }
                    return new Pcm { Samples = s, Channels = ch, Rate = rate };
                }
                p = body + len + (len & 1);
            }
            throw new InvalidDataException("WAV has no data chunk");
        }
    }
}
