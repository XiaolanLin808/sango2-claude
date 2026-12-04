namespace Sango2.Game.Model
{
    /// <summary>King totals shown in the palace and ruler panels.</summary>
    public static class KingStats
    {
        /// <summary>0x409C1D: cities with FLAGS &amp; mask (4 = city, 2 = pass).</summary>
        public static int CountCities(King k, int mask)
        {
            int n = 0;
            foreach (var c in k.Cities) if ((c.Flags & mask) != 0) n++;
            return n;
        }

        /// <summary>0x409D19: employed generals.</summary>
        public static int CountEmployed(King k)
        {
            int n = 0;
            foreach (var g in k.Generals) if (g.Status == GenStatus.Employed) n++;
            return n;
        }

        /// <summary>0x409D5F: current infantry + cavalry of employed generals.</summary>
        public static int TotalSoldiers(King k)
        {
            int n = 0;
            foreach (var g in k.Generals) if (g.Status == GenStatus.Employed) n += g.Cavalry + g.Infantry;
            return n;
        }

        /// <summary>0x409C6A.</summary>
        public static int Population(King k)
        {
            int n = 0;
            foreach (var c in k.Cities) n += c.Population;
            return n;
        }

        /// <summary>0x409CAD: city money plus money carried by troops.</summary>
        public static int Money(King k)
        {
            int n = 0;
            foreach (var c in k.Cities) n += c.Money;
            foreach (var t in k.Troops) n += t.Money;
            return n;
        }
    }
}
