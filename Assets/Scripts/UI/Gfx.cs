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
