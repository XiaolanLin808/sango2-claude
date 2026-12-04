using Sango2.Boot;
using Sango2.Data;

namespace Sango2.UI
{
    /// <summary>
    /// Drawing in the original's 640×480 layout coordinates. On wide screens the layout is centred
    /// (OriginX), so ported code keeps the original numbers.
    /// </summary>
    public sealed class Gfx
    {
        readonly GameRoot _root;
        public Gfx(GameRoot root) { _root = root; }

        public FrameBuffer Fb => _root.Display.Frame;
        public int OriginX => _root.Display.CenterX;
        public GameData Data => _root.Data;

        /// <summary>Original colours are RGB565 values; these are the ones the UI code uses most.</summary>
        public const ushort White = 0xFFFF, Grey = 0x8410, Highlight = 0xF904, HighlightShadow = 0x8082, Black = 0;

        public Shp Shape(string name) => _root.Data.Shape(name);

        /// <summary>DrawShape (0x46B890): top-left at (x, y).</summary>
        public void Draw(string shape, int x, int y) => Draw(Shape(shape), x, y);

        /// <summary>DrawShape (0x46B890): the SHP hotspot is subtracted (SPEC_RENDER §2.2).</summary>
        public void Draw(Shp s, int x, int y) => s?.Blit(Fb, OriginX + x - s.HotX, y - s.HotY, false, Level);

        /// <summary>
        /// Scaled draw 0x46B910 with x scale -1 (SPEC_RENDER §3.5): mirrored about the hotspot, so a source pixel at
        /// column c lands on x + HotX - c.
        /// </summary>
        public void DrawMirror(Shp s, int x, int y) => s?.Blit(Fb, OriginX + x + s.HotX - (s.Width - 1), y - s.HotY, true, Level);

        /// <summary>Scaled draw 0x46B910: 16.16 scales about the hotspot, negative = mirror.</summary>
        public void DrawScaled(Shp s, int x, int y, int sx, int sy) => s?.BlitScaled(Fb, OriginX + x, y, sx, sy, Level);
        public void DrawScaled(string shape, int x, int y, int sx, int sy) => DrawScaled(Shape(shape), x, y, sx, sy);

        /// <summary>Brightness for subsequent draws (0x455E4A), 0..16.</summary>
        public int Level = 16;

        /// <summary>
        /// DrawShape at a brightness level 0..16 (0x455E4A sets the level used by the next draws; 16 = normal).
        /// [I] per-channel scale level/16 until SPEC_RENDER gives the exact table at 0x4A25D0.
        /// </summary>
        public void DrawLevel(string shape, int x, int y, int level) { int l = Level; Level = level; Draw(shape, x, y); Level = l; }

        readonly System.Collections.Generic.Stack<(int, int, int, int)> _clips = new System.Collections.Generic.Stack<(int, int, int, int)>();

        /// <summary>Intersects the clip rectangle with a layout rectangle (0x46CA60 push, 0x46C970/0x46C9F0 set).</summary>
        public void PushClip(int x, int y, int w, int h)
        {
            _clips.Push((Fb.ClipX0, Fb.ClipY0, Fb.ClipX1, Fb.ClipY1));
            int x0 = System.Math.Max(Fb.ClipX0, OriginX + x), y0 = System.Math.Max(Fb.ClipY0, y);
            int x1 = System.Math.Min(Fb.ClipX1, OriginX + x + w), y1 = System.Math.Min(Fb.ClipY1, y + h);
            Fb.ClipX0 = x0; Fb.ClipY0 = y0; Fb.ClipX1 = System.Math.Max(x0, x1); Fb.ClipY1 = System.Math.Max(y0, y1);
        }

        /// <summary>Restores the previous clip rectangle (0x46CAB0).</summary>
        public void PopClip()
        {
            if (_clips.Count == 0) { Fb.ResetClip(); return; }
            var c = _clips.Pop();
            Fb.ClipX0 = c.Item1; Fb.ClipY0 = c.Item2; Fb.ClipX1 = c.Item3; Fb.ClipY1 = c.Item4;
        }

        /// <summary>Background image covering the whole frame: centred, with the side margins filled black.</summary>
        public void Background(string shape)
        {
            Fb.ResetClip();
            Fb.Clear(0);
            Draw(shape, 0, 0);
        }

        public Big5Font Font(int id) => id == 4 || id == 15 ? _root.Data.Font15 : _root.Data.Font20;

        /// <summary>Big5 text with the original's 1-pixel drop shadow (0x46CB80).</summary>
        public int Text(int x, int y, byte[] big5, ushort color, ushort shadow, int font = 1)
        {
            var f = Font(font);
            if (shadow != color) f.Draw(Fb, big5, OriginX + x + 1, y + 1, shadow);
            return f.Draw(Fb, big5, OriginX + x, y, color) - OriginX;
        }

        public int Text(int x, int y, string ascii, ushort color, ushort shadow, int font = 1)
            => Text(x, y, System.Text.Encoding.ASCII.GetBytes(ascii), color, shadow, font);

        public int Measure(byte[] big5, int font = 1) => Font(font).Measure(big5);

        static readonly string[] ShapeFontName = { null, null, "WP", "MNUM", null, "TNUM", "WS", "WB" };
        static readonly int[] ShapeFontWidth = { 0, 0, 8, 10, 0, 19, 5, 6 };

        /// <summary>Character width of a SANGO.INI font slot (EnglishWidth).</summary>
        public static int CharWidth(int font) => font >= 0 && font < 8 && ShapeFontWidth[font] != 0 ? ShapeFontWidth[font] : font == 4 ? 8 : 10;

        /// <summary>
        /// Text in a SHAPE font slot 2/3/5/6/7 (SPEC_RENDER §5): char c is SHAPE\FONTS\&lt;name&gt;&lt;c:000&gt;.SHP drawn in
        /// its own colours at the pen, which then advances by the slot width; a missing glyph draws nothing.
        /// </summary>
        public int ShapeText(int font, int x, int y, string text)
        {
            var name = font >= 0 && font < 8 ? ShapeFontName[font] : null;
            int w = CharWidth(font);
            foreach (char c in text)
            {
                if (name != null && c != ' ' && c < 0x80) Draw(Shape("FONTS\\" + name + ((int)c).ToString("000")), x, y);
                x += w;
            }
            return x;
        }

        public void Fill(int x, int y, int w, int h, ushort c) => Fb.FillRect(OriginX + x, y, w, h, c);
        public void Dim(int x, int y, int w, int h) => Fb.DimRect(OriginX + x, y, w, h);

        /// <summary>Panel fill mode (DAT_004A648C): 0 solid, 1 50% tint, 2 palace texture, 3 map texture.</summary>
        public static int PanelMode = 1;
        /// <summary>Panel colour (DAT_0048CD2C), a raw RGB565 value (0x8F / 0x90).</summary>
        public static ushort PanelColour = 0x8F;
        /// <summary>The 640×480 texture for modes 2 and 3 (DAT_004A6490).</summary>
        public static ushort[] PanelTex;

        /// <summary>Panel fill 0x41D1E0 (SPEC_RENDER §4.5).</summary>
        public void Panel(int x, int y, int w, int h)
        {
            switch (PanelMode)
            {
                case 1: Fb.TintRect(OriginX + x, y, w, h, Brightness.T(Level, PanelColour)); return;
                case 2:
                case 3:
                {
                    if (PanelTex == null) goto default;
                    int x0 = System.Math.Max(Fb.ClipX0 - OriginX, x), y0 = System.Math.Max(Fb.ClipY0, y);
                    int x1 = System.Math.Min(Fb.ClipX1 - OriginX, x + w), y1 = System.Math.Min(Fb.ClipY1, y + h);
                    for (int py = y0; py < y1; py++)
                        for (int px = x0; px < x1; px++)
                        {
                            int i = PanelMode == 2 ? py * 640 + px + 1 : (py - y) * 640 + (px - x) + 1;
                            ushort c = i >= 0 && i < PanelTex.Length ? PanelTex[i] : (ushort)0;
                            Fb.Pixels[py * Fb.Width + OriginX + px] = Brightness.T(Level, c);
                        }
                    return;
                }
                default: Fb.FillRect(OriginX + x, y, w, h, Brightness.T(Level, PanelColour)); return;
            }
        }

        /// <summary>Loads a panel texture (0x41D2D4).</summary>
        public void LoadPanelTex(string pakPath) => PanelTex = Media.DecodeTex(Data.Pak.Read(pakPath));
    }
}
