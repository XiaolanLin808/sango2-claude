using Sango2.Game.Engine;

namespace Sango2.Game.Battle.Engine
{
    /// <summary>
    /// The battle grid (SPEC_BATTLE OBJ1.2/OBJ1.3): 71 × 14 cells of 96 × 72 world px. Occupancy 0x4B3CA0 holds one
    /// Unit per cell; influence 0x4B4C60 packs Side0's summed 7×7 kernel in the high 16 bits and Side1's in the low 16.
    /// </summary>
    public static class Grid
    {
        public const int W = 71, H = 14;              // 0..0x46 × 0..0xD (0x43AF54)
        public const int CellW = 0x60, CellH = 0x48;  // 96 × 72 px

        static readonly Unit[,] Occ = new Unit[H, W];  // 0x4B3CA0
        static readonly int[,] Inf = new int[H, W];    // 0x4B4C60

        /// <summary>0x48E528: influence kernel, 7 at the centre, 1 at the corners.</summary>
        public static readonly sbyte[] Kernel =
        {
            1, 2, 3, 4, 3, 2, 1,
            2, 3, 4, 5, 4, 3, 2,
            3, 4, 5, 6, 5, 4, 3,
            4, 5, 6, 7, 6, 5, 4,
            3, 4, 5, 6, 5, 4, 3,
            2, 3, 4, 5, 4, 3, 2,
            1, 2, 3, 4, 3, 2, 1,
        };

        /// <summary>
        /// 0x48E560: the 8 neighbour offsets (dx, dy), counter-clockwise from +x, indexed by the direction picker
        /// 0x43C2A5 (OBJ2). // [I] exposed here as "the neighbours" of a cell; the picker itself belongs to Part 3.
        /// </summary>
        public static readonly (int dx, int dy)[] Dir =
        {
            (1, 0), (1, -1), (0, -1), (-1, -1), (-1, 0), (-1, 1), (0, 1), (1, 1),
        };

        /// <summary>0x43AF54.</summary>
        public static bool InGrid(int cx, int cy) => cx >= 0 && cx <= W - 1 && cy >= 0 && cy <= H - 1;

        /// <summary>0x43AF7A.</summary>
        public static Unit CellUnit(int cx, int cy) => InGrid(cx, cy) ? Occ[cy, cx] : null;

        /// <summary>0x43AFAA: the occupant's Obj (builtin 0x4205C6 GetGridUnit returns its handle).</summary>
        public static Obj CellObj(int cx, int cy) => CellUnit(cx, cy)?.Obj;

        /// <summary>0x43B467: in the grid and empty.</summary>
        public static bool CellFree(int cx, int cy) => InGrid(cx, cy) && CellUnit(cx, cy) == null;

        /// <summary>0x43AFD5: side 0 → high half (arithmetic shift), any other value → low half; 0 off the grid.</summary>
        public static int Influence(int sideIdx, int cx, int cy)
        {
            if (!InGrid(cx, cy)) return 0;
            int v = Inf[cy, cx];
            return sideIdx == 0 ? v >> 16 : v & 0xFFFF;
        }

        /// <summary>0x43B4A1: both grids to zero.</summary>
        public static void Clear()
        {
            System.Array.Clear(Occ, 0, Occ.Length);
            System.Array.Clear(Inf, 0, Inf.Length);
        }

        /// <summary>0x43B028: remove the old occupant's kernel, add the new one's, store the occupant.</summary>
        public static void SetCell(int cx, int cy, Unit u)
        {
            if (!InGrid(cx, cy)) return;
            var old = Occ[cy, cx];
            if (old != null) Stamp(cx, cy, old.Side == Battlefield.Side0 ? -0x10000 : -1);
            if (u != null) Stamp(cx, cy, u.Side == Battlefield.Side0 ? 0x10000 : 1);
            Occ[cy, cx] = u;
        }

        static void Stamp(int cx, int cy, int scale)
        {
            for (int r = 0; r < 7; r++)
                for (int c = 0; c < 7; c++)
                {
                    int x = cx - 3 + c, y = cy - 3 + r;
                    if (InGrid(x, y)) Inf[y, x] += Kernel[r * 7 + c] * scale;
                }
        }

        // ---- cell / world (0x43A4E0..0x43A552); C division truncates toward 0 like C# ----

        public static int CenterX(int cx) => cx * CellW + 0x30;            // 0x43A501
        public static int CenterY(int cy) => cy * CellH + 0x24;            // 0x43A50F
        /// <summary>0x43A4E0.</summary>
        public static void CellToPixel(int cx, int cy, out int px, out int py) { px = CenterX(cx); py = CenterY(cy); }
        public static int ToCellX(int x) => x / CellW;                     // 0x43A542
        public static int ToCellY(int y) => y / CellH;                     // 0x43A552
        /// <summary>0x43A51D (callers pass obj.x &gt;&gt; 16, obj.y &gt;&gt; 16).</summary>
        public static void WorldToCell(int x, int y, out int cx, out int cy) { cx = ToCellX(x); cy = ToCellY(y); }

        // ---- rectangle scans (battle_ai 0x402920 / 0x4029CB) ----

        static void Norm(ref int x0, ref int y0, ref int x1, ref int y1)
        {
            if (x1 < x0) { int t = x0; x0 = x1; x1 = t; }
            if (y1 < y0) { int t = y0; y0 = y1; y1 = t; }
        }

        /// <summary>0x402920: occupied cells of the inclusive rect whose unit belongs to <paramref name="s"/> (no dead check).</summary>
        public static int CountInRect(SideRec s, int x0, int y0, int x1, int y1)
        {
            Norm(ref x0, ref y0, ref x1, ref y1);
            int n = 0;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    var u = CellUnit(x, y);
                    if (u != null && u.Side == s) n++;
                }
            return n;
        }

        /// <summary>0x4029CB: the k-th (0-based, rows outer, columns inner) such unit, or null.</summary>
        public static Unit FindInRect(SideRec s, int x0, int y0, int x1, int y1, int k)
        {
            Norm(ref x0, ref y0, ref x1, ref y1);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    var u = CellUnit(x, y);
                    if (u != null && u.Side == s) { if (k == 0) return u; k--; }
                }
            return null;
        }
    }
}
