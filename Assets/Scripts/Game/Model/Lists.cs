using System.Collections.Generic;

namespace Sango2.Game.Model
{
    /// <summary>The temporary general lists the original builds (TempLink 0x406B62) and their sorts.</summary>
    public static class Lists
    {
        /// <summary>
        /// 0x409B66 KingGenList(k, mode, sort): king list order (+0x18), filtered by mode (0x409892), bubble-sorted
        /// (stable, early exit), then the ruler is moved to index 0 (0x4080E4).
        /// </summary>
        public static List<General> KingGenerals(King k, int mode, int sort)
        {
            var l = new List<General>();
            if (k == null) return l;
            foreach (var g in k.Generals)
                if (Filter(g, mode)) l.Add(g);
            switch (sort)
            {
                case 2: Bubble(l, (a, b) => a.Exp < b.Exp); break;   // 0x407EC9
                case 3: Bubble(l, (a, b) => a.Str < b.Str); break;   // 0x407F7A
                case 4: Bubble(l, (a, b) => a.Int < b.Int); break;   // 0x40802F
                case 1: Bubble(l, (a, b) => StrCmpI(a.Name, b.Name) > 0); break;   // 0x407E12
            }
            RulerFirst(l, k.Ruler);
            return l;
        }

        static bool Filter(General g, int mode)   // 0x409892
        {
            switch (mode)
            {
                case 1: return g.Status == GenStatus.Employed;
                case 2: return g.Status == GenStatus.Captive;
                case 0x4000: return g.Status == 1 && g.City != null && g.Str > -6 && !Rules.IsRuler(g);
                case 0x8000: return g.Status == 1 && g.City != null && (g.Str > -1 || g.Int > -1) && !Rules.IsRuler(g);
                case 0x10000: return g.Status == 1 && g.City != null && g.Int > -6 && !Rules.IsRuler(g);
                case 0x20000:
                    return g.Status == 1 && !Rules.IsRuler(g) &&
                           ((g.Level > 9 && g.Skills[1] == 0) || (g.Level > 0x13 && g.Skills[2] == 0) || (g.Level > 0x27 && g.Skills[3] == 0));
            }
            return false;
        }

        /// <summary>MSVC _strcmpi on Big5 bytes: ASCII letters folded to lower case, unsigned byte compare.</summary>
        public static int StrCmpI(byte[] a, byte[] b)
        {
            a = a ?? System.Array.Empty<byte>(); b = b ?? System.Array.Empty<byte>();
            for (int i = 0; ; i++)
            {
                int x = i < a.Length ? a[i] : 0, y = i < b.Length ? b[i] : 0;
                if (x >= 'A' && x <= 'Z') x += 32;
                if (y >= 'A' && y <= 'Z') y += 32;
                if (x != y) return x - y;
                if (x == 0) return 0;
            }
        }

        /// <summary>The original's bubble sort: swap neighbours while <paramref name="swap"/>(a, b), stop after a clean pass.</summary>
        public static void Bubble<T>(List<T> l, System.Func<T, T, bool> swap)
        {
            int n = l.Count;
            for (int i = 1; i < n; i++)
            {
                int swaps = 0;
                for (int j = 0; j < n - i; j++)
                    if (swap(l[j], l[j + 1])) { var t = l[j]; l[j] = l[j + 1]; l[j + 1] = t; swaps++; }
                if (swaps == 0) break;
            }
        }

        /// <summary>0x4080E4: move <paramref name="first"/> to index 0, shifting the ones before it down.</summary>
        public static void RulerFirst(List<General> l, General first)
        {
            int i = l.IndexOf(first);
            if (i <= 0) return;
            l.RemoveAt(i);
            l.Insert(0, first);
        }
    }
}
