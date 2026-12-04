using System.Collections.Generic;
using System.Linq;
using Sango2.Boot;
using Sango2.Data;

namespace Sango2.Game
{
    /// <summary>
    /// Developer viewer: pages through every SHP in the PAK and shows Big5 text from MESSAGE.INI,
    /// to verify sprites, hotspots, fonts and the screen-fit on a device. Tap the right/left half to
    /// step, drag to jump faster, long-press to switch folder.
    /// </summary>
    public sealed class AssetViewerScene : GameScene
    {
        List<string> _names;
        string[] _folders;
        int _folder, _index;
        byte[] _sample;

        public override void Enter()
        {
            var all = Root.Data.Pak.Entries.Select(e => e.Name)
                .Where(n => n.EndsWith(".SHP", System.StringComparison.OrdinalIgnoreCase))
                .OrderBy(n => n, System.StringComparer.OrdinalIgnoreCase).ToList();
            _folders = all.Select(Folder).Distinct().ToArray();
            _allNames = all;
            SelectFolder(0);
            var msg = Root.Data.Ini("MESSAGE.INI")?.First("MESSAGE");
            _sample = msg?.Items.Count > 0 ? msg.Items[0].Value : System.Text.Encoding.ASCII.GetBytes("MESSAGE.INI missing");
        }

        List<string> _allNames;

        static string Folder(string n)
        {
            int i = n.LastIndexOf('\\');
            return i < 0 ? "" : n.Substring(0, i);
        }

        void SelectFolder(int f)
        {
            _folder = (f + _folders.Length) % _folders.Length;
            _names = _allNames.Where(n => Folder(n) == _folders[_folder]).ToList();
            _index = 0;
        }

        public override void Tick(float dt)
        {
            var p = Root.Pointer;
            var fb = Root.Display.Frame;
            if (p.RightDown) SelectFolder(_folder + 1);
            else if (p.Click) _index = (_index + (p.Pos.x > fb.Width / 2 ? 1 : -1) + _names.Count) % _names.Count;
            else if (p.Dragging && p.DragDelta.x != 0) _index = ((_index + p.DragDelta.x / 4) % _names.Count + _names.Count) % _names.Count;

            fb.ResetClip();
            fb.Clear(FrameBuffer.Rgb(24, 32, 48));
            // 640x480 reference frame, so the fit on wide screens is visible.
            fb.FillRect(Root.Display.CenterX, 0, 640, 1, FrameBuffer.Rgb(90, 90, 90));
            fb.FillRect(Root.Display.CenterX, 479, 640, 1, FrameBuffer.Rgb(90, 90, 90));
            fb.FillRect(Root.Display.CenterX, 0, 1, 480, FrameBuffer.Rgb(90, 90, 90));
            fb.FillRect(Root.Display.CenterX + 639, 0, 1, 480, FrameBuffer.Rgb(90, 90, 90));

            string name = _names[_index];
            var shp = Root.Data.Shape(name);
            if (shp != null) shp.Blit(fb, (fb.Width - shp.Width) / 2, 60 + System.Math.Max(0, (380 - shp.Height) / 2));

            var f = Root.Data.Font20;
            var white = FrameBuffer.Rgb(255, 255, 255);
            string info = $"{_folders[_folder]}  [{_index + 1}/{_names.Count}]  {name.Substring(name.LastIndexOf('\\') + 1)}" +
                          (shp != null ? $"  {shp.Width}x{shp.Height} hot {shp.HotX},{shp.HotY}" : "  (decode failed)");
            f.Draw(fb, System.Text.Encoding.ASCII.GetBytes(info), 8, 8, white);
            f.Draw(fb, _sample, 8, 34, FrameBuffer.Rgb(255, 220, 120));
            Root.Data.Font15.Draw(fb, System.Text.Encoding.ASCII.GetBytes($"screen {fb.Width}x{fb.Height}   tap: next/prev   long-press: next folder"), 8, fb.Height - 22, white);
        }
    }

    /// <summary>Placeholder title until the original menu (state 0, handler 0x437DE7) is ported.</summary>
    public sealed class TitleScene : GameScene
    {
        public override void Enter() => Root.Switch(new AssetViewerScene());
        public override void Tick(float dt) { }
    }
}
