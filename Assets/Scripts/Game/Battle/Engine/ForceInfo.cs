namespace Sango2.Game.Battle.Engine
{
    /// <summary>
    /// ForceInfo table 0x4862B0 (13 × 0x38, indexed by the lowest set bit of a soldier-type mask). Only the attack
    /// ranges are needed by the data layer; the combat columns (defs, projectile, cooldowns) join when Part 3 needs them.
    /// </summary>
    public static class ForceInfo
    {
        /// <summary>+0x0C range for pool-A soldiers, +0x10 range for pool-B soldiers, in cells.</summary>
        static readonly int[,] Ranges =
        {
            { 1, 1 }, { 1, 1 }, { 1, 1 }, { 99, 99 }, { 1, 6 }, { 16, 24 }, { 1, 1 },
            { 1, 1 }, { 1, 1 }, { 1, 1 }, { 1, 1 }, { 99, 1 }, { 1, 1 },
        };

        /// <summary>0x4066AD(bits, which): +0x0C if which == 0 else +0x10. No bit 0..12 → error log, 1.</summary>
        public static int Range(uint bits, int which)
        {
            int i = War.ForceIndex(bits);
            if (i < 0) { UnityEngine.Debug.LogWarning("ForceInfo: no soldier type bit"); return 1; }   // PTR_FUN_004a2c80
            return Ranges[i, which == 0 ? 0 : 1];
        }
    }
}
