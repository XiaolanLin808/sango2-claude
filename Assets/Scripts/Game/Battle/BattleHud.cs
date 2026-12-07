using System;
using Sango2.Data;
using Sango2.Game.Battle.Engine;
using Sango2.Game.Model;
using Sango2.UI;
using Grid = Sango2.Game.Battle.Engine.Grid;

namespace Sango2.Game.Battle
{
    /// <summary>
    /// The bottom HUD 0x441212 (SPEC_BATTLE S4.2) with the minimap 0x44068B, the timer digits 0x440DC3 and the
    /// HP/MP bar widget 0x440F59 (OTH.5). The left half is side 1, the right half side 0.
    /// </summary>
    public static class BattleHud
    {
        const ushort NameColour = 0xFFFF, NameShadow = 0x7394;

        public static void Draw(Gfx g, int frame)
        {
            g.Draw("MENU\\WAR0D", 0, 0x158);
            Left(g, Battlefield.Side1, frame);
            Right(g, Battlefield.Side0, frame);
            Minimap(g);
            Timer(g, BattleState.TimeLeft);
        }

        static string ForceIcon(uint bits)
        {
            int i = War.ForceIndex(bits);
            return i < 0 ? null : $"MENU\\FORCE{i + 1:00}";   // 0x449169 → table 0x490598
        }

        static void Left(Gfx g, SideRec s, int frame)
        {
            var gen = s.Gen;
            if (gen == null) return;
            var face = gen.Face != null ? g.Shape(gen.Face) : null;
            g.DrawScaled(face, 0x6A, 0x160, -0x10000, 0x10000);
            g.Draw("MENU\\WAR08", 7, 0x160);
            Name(g, 0xF2, 0x194, gen.Name);
            g.ShapeText(7, 0x87, 0x168, gen.Level.ToString("00"));
            g.ShapeText(7, 0xCB, 0x1CC, gen.Str.ToString().PadRight(3));
            g.ShapeText(7, 0x8E, 0x1BC, s.Alive.ToString().PadRight(3));
            g.ShapeText(7, 0x8E, 0x1CC, gen.Int.ToString().PadRight(3));
            g.ShapeText(7, 0xCB, 0x1BC, gen.Spirit.ToString().PadRight(3));
            g.ShapeText(6, 0x86, 0x19A, $"{gen.HP}/{gen.MaxHP}");
            g.ShapeText(6, 0x86, 0x1AD, $"{gen.MP}/{gen.MaxMP}");
            var icon = ForceIcon(s.UseForce != 0 ? s.UseForce : gen.UseForce);
            if (icon != null) g.Draw(icon, 0x73, 0x1B9);
            g.Draw("MENU\\WAR0A", 0x70, 0x17A);
            int w = (int)((long)s.Gauge * 0x84 / SideRec.GaugeFull);
            if (w > 0) { g.PushClip(0x70, 0x17A, w + 0x1D, 0x12); g.Draw("MENU\\WAR09", 0x70, 0x17A); g.PopClip(); }
            if (s.Gauge == SideRec.GaugeFull) Blink(g, "MENU\\WAR0A", 0x70, 0x17A, frame);
            Bar(g, 0x84, 0x18E, gen.MaxHP, gen.HP, false, "MENU\\WAR02");
            Bar(g, 0x84, 0x1A1, gen.MaxMP, gen.MP, false, "MENU\\WAR01");
        }

        static void Right(Gfx g, SideRec s, int frame)
        {
            var gen = s.Gen;
            if (gen == null) return;
            var face = gen.Face != null ? g.Shape(gen.Face) : null;
            g.Draw(face, 0x215, 0x160);
            g.Draw("MENU\\WAR08", 0x215, 0x160);
            Name(g, 0x14E, 0x195, gen.Name);
            g.ShapeText(7, 0x1EF, 0x168, gen.Level.ToString("00"));
            g.ShapeText(7, 0x1A0, 0x1CC, gen.Str.ToString().PadRight(3));
            g.ShapeText(7, 0x1DD, 0x1BC, s.Alive.ToString().PadRight(3));
            g.ShapeText(7, 0x1DD, 0x1CC, gen.Int.ToString().PadRight(3));
            g.ShapeText(7, 0x1A0, 0x1BC, gen.Spirit.ToString().PadRight(3));
            string hp = $"{gen.HP}/{gen.MaxHP}", mp = $"{gen.MP}/{gen.MaxMP}";
            g.ShapeText(6, 0x1F6 - hp.Length * Gfx.CharWidth(6), 0x19A, hp);
            g.ShapeText(6, 0x1F6 - mp.Length * Gfx.CharWidth(6), 0x1AD, mp);
            var icon = ForceIcon(s.UseForce != 0 ? s.UseForce : gen.UseForce);
            if (icon != null) g.Draw(icon, 0x1FE, 0x1B9);
            g.Draw("MENU\\WAR0C", 0x20F, 0x17A);
            int w = (int)((long)s.Gauge * 0x84 / SideRec.GaugeFull);
            if (w > 0) { g.PushClip(0x1F2 - w, 0x17A, w, 0x12); g.Draw("MENU\\WAR0B", 0x20F, 0x17A); g.PopClip(); }
            if (s.Gauge == SideRec.GaugeFull) Blink(g, "MENU\\WAR0C", 0x20F, 0x17A, frame);
            Bar(g, 0x1FB, 0x18E, gen.MaxHP, gen.HP, true, "MENU\\WAR04");
            Bar(g, 0x1FB, 0x1A1, gen.MaxMP, gen.MP, true, "MENU\\WAR03");
        }

        /// <summary>0x46BA30 alpha draw over the full gauge: alpha = |(frame &amp; 0x1F) − 0x10| / 2.</summary>
        static void Blink(Gfx g, string shape, int x, int y, int frame)
        {
            var s = g.Shape(shape);
            if (s == null) return;
            int a = Math.Abs((frame & 0x1F) - 0x10) / 2;
            s.BlitScaled(g.Fb, g.OriginX + x, y, 0x10000, 0x10000, 16, Shp.ModeAlpha, a);
        }

        /// <summary>0x441134: font 4; a 2-character name is spaced "A␠␠B".</summary>
        static void Name(Gfx g, int x, int y, byte[] name)
        {
            if (name == null) return;
            int n = Array.IndexOf(name, (byte)0); if (n < 0) n = name.Length;
            byte[] t;
            if (n == 8) t = Sub(name, n);
            else if (n == 4) { t = new byte[] { name[0], name[1], 0x20, 0x20, name[2], name[3] }; x += 10; }
            else { t = Sub(name, n); x += 10; }
            g.Text(x, y, t, NameColour, NameShadow, 4);
        }

        static byte[] Sub(byte[] b, int n) { var r = new byte[n]; Array.Copy(b, r, n); return r; }

        /// <summary>0x440F59 HP/MP bar: length max·107/150 (≤ 107), fill clipped to cur/max of it.</summary>
        static void Bar(Gfx g, int x, int y, int max, int cur, bool mirrored, string fillShape)
        {
            if (max <= 0) return;   // [I] the original divides by max
            int w = Math.Min(max * 0x6B / 0x96, 0x6B);
            int f = cur * w / max;
            var fill = g.Shape(fillShape);
            if (!mirrored)
            {
                g.PushClip(x, y, w + 2, 12);
                g.Draw("MENU\\WAR05", x, y);
                if (cur > 0) { g.PushClip(x, y + 4, f, 6); g.DrawScaled(fill, x, y + 4, (w << 16) / 0x6B, 0x10000); g.PopClip(); }
                g.PopClip();
                g.Draw("MENU\\WAR07", x + w, y);
            }
            else
            {
                g.PushClip(x - (w + 4), y, w + 4, 12);
                g.Draw("MENU\\WAR06", x - (w + 4), y);
                if (cur > 0) { g.PushClip(x - f, y + 4, f, 6); g.DrawScaled(fill, x - w, y + 4, (w << 16) / 0x6B, 0x10000); g.PopClip(); }
                g.PopClip();
            }
        }

        static readonly ushort[] _mini = new ushort[0x8E * 0x1C];

        /// <summary>0x44068B: 2×2 px per cell, rows flipped, plus the 7×7-cell view box.</summary>
        public static ushort[] BuildMinimap()
        {
            Array.Clear(_mini, 0, _mini.Length);
            for (int r = 0; r < Grid.H; r++)
                for (int c = 0; c < Grid.W; c++)
                {
                    var u = Grid.CellUnit(c, r);
                    ushort col = 0;
                    if (u != null)
                    {
                        bool gen = Battlefield.IsGeneral(u);
                        col = u.Side == Battlefield.Side0 ? (gen ? (ushort)0xFFFF : (ushort)0x07E0)
                            : u.Side == Battlefield.Side1 ? (gen ? (ushort)0xFFFF : (ushort)0xF800) : (ushort)0xFFE0;
                    }
                    Cell(r, c, col);
                }
            int cc = BattleView.CamX / 0x60, cr = BattleView.CamY / 0x48;
            int bc = Math.Max(3, Math.Min(0x43, cc));
            int br = cr + 2; if (br < 4) br = 3; if (br >= 10) br = 10;
            for (int i = 0; i < 7; i++)
            {
                Cell(br - 3, bc - 3 + i, 0xFFE0); Cell(br + 3, bc - 3 + i, 0xFFE0);
                Cell(br - 3 + i, bc - 3, 0xFFE0); Cell(br - 3 + i, bc + 3, 0xFFE0);
            }
            return _mini;
        }

        static void Cell(int r, int c, ushort col)
        {
            if (r < 0 || r > 13 || c < 0 || c > 70) return;
            int y0 = 0x1A - 2 * r;
            foreach (int y in new[] { y0, y0 + 1 })
            {
                if (y < 0 || y >= 0x1C) continue;
                _mini[y * 0x8E + 2 * c] = col; _mini[y * 0x8E + 2 * c + 1] = col;
            }
        }

        static void Minimap(Gfx g)
        {
            var m = BuildMinimap();
            var fb = g.Fb;
            for (int y = 0; y < 0x1C; y++)
            {
                int ty = 0x1B9 + y;
                if (ty < fb.ClipY0 || ty >= fb.ClipY1) continue;
                for (int x = 0; x < 0x8E; x++)
                {
                    int tx = g.OriginX + 0xF9 + x;
                    if (tx < fb.ClipX0 || tx >= fb.ClipX1) continue;
                    fb.Pixels[ty * fb.Width + tx] = m[y * 0x8E + x];   // 0x458B0C raw blit
                }
            }
        }

        /// <summary>0x440DC3: t/120 in font 5, whose ':' glyph (TNUM058) is the "10" ligature.</summary>
        public static string TimerText(int t, out int x)
        {
            int n = Math.Max(0, Math.Min(99, t / 0x78));
            if (n < 11) { x = 0x134; return n == 10 ? ":" : ((char)('0' + n)).ToString(); }
            if (n < 20) { x = 299; return ":" + (char)('0' + n % 10); }
            if (n % 10 == 0) { x = 299; return (char)('0' + n / 10) + ":"; }
            x = 0x121; return $"{(char)('0' + n / 10)}:{(char)('0' + n % 10)}";   // 0x440DC3: tens, the ':' glyph, units
        }

        static void Timer(Gfx g, int t)
        {
            var s = TimerText(t, out int x);
            g.ShapeText(5, x, 0x163, s);
        }
    }
}
