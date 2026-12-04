namespace Sango2.Game.Model
{
    /// <summary>
    /// The original's random generator (0x450132): two 32-bit words rotated by each other. Fixed initial state
    /// 0x12345678 / 0x87654321 (data at 0x4922FC); only -AUTODEMO/-BATTLE reseed it (0x4500E7). In normal play the
    /// title screen calls Next() once per tick (0x437CE6), so time spent on the title is the only entropy.
    /// Shift counts are masked to 5 bits like x86, so a rotate by 0 yields x + x.
    /// </summary>
    public static class Rng
    {
        public static uint A = 0x12345678, B = 0x87654321;   // 0x4922FC, 0x492300

        public static void Reset() { A = 0x12345678; B = 0x87654321; }

        public static uint Next()
        {
            uint u = A + 1;
            int s = (int)(u & 0x1F);
            B = ((B - 1) >> s) + ((B - 1) << ((32 - s) & 0x1F));
            int t = (int)(B & 0x1F);
            A = (u << t) + (u >> ((32 - t) & 0x1F));
            return A + B;
        }

        /// <summary>0x450117: Next() % n (unsigned), 0 when n is 0.</summary>
        public static int Rand(int n) => n == 0 ? 0 : (int)(Next() % (uint)n);
    }
}
