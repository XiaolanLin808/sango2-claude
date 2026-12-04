namespace Sango2.Data
{
    /// <summary>
    /// The original's brightness transform (tables at 0x4A25D0, built by 0x457C51; SPEC_RENDER §3.2):
    /// T_n(p) = lo_n[p &amp; 0xFF] + hi_n[p &gt;&gt; 8] with f = n*255/16. Green is split over both tables, so it is
    /// truncated twice, exactly like the exe. Level 16 is the identity (the blitters bypass the table).
    /// </summary>
    public static class Brightness
    {
        static readonly ushort[][] Lo = new ushort[16][], Hi = new ushort[16][];

        static Brightness()
        {
            for (int n = 0; n < 16; n++)
            {
                int f = n * 255 / 16;
                Lo[n] = new ushort[256]; Hi[n] = new ushort[256];
                for (int b = 0; b < 256; b++)
                {
                    Lo[n][b] = (ushort)((((b & 0x1F) << 3) * f / 255 >> 3) | (((((b >> 5) & 7) << 2) * f / 255 >> 2) << 5));
                    Hi[n][b] = (ushort)((((b & 0xF8) * f / 255 >> 3) << 11) | (((((b & 7) << 5)) * f / 255 >> 2) << 5));
                }
            }
        }

        public static ushort T(int n, int p)
        {
            if (n >= 16) return (ushort)p;
            if (n <= 0) return 0;
            return (ushort)((Lo[n][p & 0xFF] + Hi[n][(p >> 8) & 0xFF]) & 0xFFFF);
        }

        /// <summary>50% tint (op 8 / Half): ((dst &amp; 0xF7DE) + C) &gt;&gt; 1, C already masked.</summary>
        public static ushort Half(int dst, int c) => (ushort)((((dst & 0xF7DE) + c) >> 1) & 0xFFFF);
    }
}
