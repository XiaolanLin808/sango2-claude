namespace Sango2.Game.Battle.Engine
{
    /// <summary>
    /// ForceInfo table 0x4862B0 (13 × 0x38, indexed by the lowest set bit of a soldier-type mask), +0x0C onwards
    /// (SPEC_BATTLE OBJ2 "ForceInfo table"). Pool B is the cavalry column.
    /// </summary>
    public static class ForceInfo
    {
        // range A, range B, flags, def A, def B, horse, projectile, cooldown A normal/crit, cooldown B normal/crit
        static readonly int[,] T =
        {
            { 1, 1, 1, 100, 140, 180, 0, 1, 1, 1, 1 },
            { 1, 1, 1, 101, 141, 185, 0, 1, 1, 1, 1 },
            { 1, 1, 1, 102, 142, 182, 0, 1, 1, 1, 1 },
            { 99, 99, 1, 103, 143, 183, 500, 3, 2, 3, 2 },
            { 1, 6, 1, 104, 144, 185, 502, 1, 1, 2, 1 },
            { 16, 24, 2, 105, 145, 0, 501, 2, 1, 2, 1 },
            { 1, 1, 2, 106, 146, 0, 0, 1, 1, 1, 1 },
            { 1, 1, 2, 107, 147, 0, 0, 1, 1, 1, 1 },
            { 1, 1, 2, 108, 148, 0, 0, 1, 1, 1, 1 },
            { 1, 1, 1, 109, 149, 181, 0, 1, 1, 1, 1 },
            { 1, 1, 1, 110, 150, 183, 0, 1, 1, 1, 1 },
            { 99, 1, 3, 111, 151, 181, 503, 3, 2, 1, 1 },
            { 1, 1, 3, 112, 152, 184, 0, 1, 1, 1, 1 },
        };

        static int Idx(uint bits)
        {
            int i = War.ForceIndex(bits);
            if (i < 0) UnityEngine.Debug.LogWarning("ForceInfo: no soldier type bit");   // PTR_FUN_004a2c80
            return i;
        }

        /// <summary>0x4066AD(bits, which): +0x0C if which == 0 else +0x10. No bit 0..12 → error log, 1.</summary>
        public static int Range(uint bits, int which)
        {
            int i = Idx(bits);
            return i < 0 ? 1 : T[i, which == 0 ? 0 : 1];
        }

        /// <summary>0x406444: flags &amp; 1.</summary>
        public static bool Flag1(uint bits) { int i = Idx(bits); return i >= 0 && (T[i, 2] & 1) != 0; }

        /// <summary>0x406569: horse def +0x20, plus 10 for side 1.</summary>
        public static int HorseDef(uint bits, int side) { int i = Idx(bits); return i < 0 ? 0 : T[i, 5] + (side != 0 ? 10 : 0); }

        /// <summary>+0x20 without the side offset (0 = this type leaves no horse).</summary>
        public static int HorseBase(uint bits) { int i = Idx(bits); return i < 0 ? 0 : T[i, 5]; }

        /// <summary>0x4065D1: projectile def +0x24.</summary>
        public static int Projectile(uint bits) { int i = Idx(bits); return i < 0 ? 0 : T[i, 6]; }

        /// <summary>0x406717(bits, mounted, crit): attack cooldown in decisions.</summary>
        public static int Cooldown(uint bits, bool mounted, bool crit)
        {
            int i = Idx(bits);
            if (i < 0) return 1;
            return T[i, 7 + (mounted ? 2 : 0) + (crit ? 1 : 0)];
        }
    }
}
