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
        public void Draw(string shape, int x, int y)
        {
            var s = Shape(shape);
            s?.Blit(Fb, OriginX + x, y);
        }

        public void Draw(Shp s, int x, int y) => s?.Blit(Fb, OriginX + x, y);

        /// <summary>
        /// DrawShape at a brightness level 0..16 (0x455E4A sets the level used by the next draws; 16 = normal).
        /// [I] per-channel scale level/16 until SPEC_RENDER gives the exact table at 0x4A25D0.
        /// </summary>
        public void DrawLevel(string shape, int x, int y, int level) => Shape(shape)?.Blit(Fb, OriginX + x, y, false, level);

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

        public void Fill(int x, int y, int w, int h, ushort c) => Fb.FillRect(OriginX + x, y, w, h, c);
        public void Dim(int x, int y, int w, int h) => Fb.DimRect(OriginX + x, y, w, h);
    }
}
