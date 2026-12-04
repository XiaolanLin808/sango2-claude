using UnityEngine;

namespace Sango2.Boot
{
    /// <summary>
    /// Shown until the player has copied their own game data onto the device.
    /// Uses IMGUI because the game's bitmap fonts live inside the PAK that is not there yet.
    /// </summary>
    public sealed class ImportScene : GameScene
    {
        GUIStyle _style, _button;
        float _nextScan;

        public override void Tick(float dt)
        {
            DrawTestPattern(Root.Display);
            // Poll occasionally: the Files app can copy while the app stays in the foreground (iPad split view).
            if (Time.unscaledTime > _nextScan) { _nextScan = Time.unscaledTime + 2f; if (GameData.LocatePak(out _) != null) Root.TryOpenData(); }
        }

        /// <summary>
        /// Background drawn through the game's own framebuffer path (RGB565 texture, present shader), so this
        /// screen also proves that path works on a device: a dark gradient, the 640×480 game area outlined in
        /// gold, and red/green/blue/white bars along its bottom edge.
        /// </summary>
        static void DrawTestPattern(Sango2.Platform.GameDisplay d)
        {
            var fb = d.Frame;
            fb.ResetClip();
            for (int y = 0; y < fb.Height; y++)
                fb.FillRect(0, y, fb.Width, 1, Sango2.Data.FrameBuffer.Rgb(8, 12, 24 + y * 40 / fb.Height));
            int x0 = d.CenterX;
            ushort gold = Sango2.Data.FrameBuffer.Rgb(200, 160, 60);
            fb.FillRect(x0, 0, 640, 2, gold); fb.FillRect(x0, 478, 640, 2, gold);
            fb.FillRect(x0, 0, 2, 480, gold); fb.FillRect(x0 + 638, 0, 2, 480, gold);
            ushort[] bars = { Sango2.Data.FrameBuffer.Rgb(255, 0, 0), Sango2.Data.FrameBuffer.Rgb(0, 255, 0),
                              Sango2.Data.FrameBuffer.Rgb(0, 0, 255), Sango2.Data.FrameBuffer.Rgb(255, 255, 255) };
            for (int i = 0; i < 4; i++) fb.FillRect(x0 + 8 + i * 40, 462, 32, 10, bars[i]);
            if (d.TextLayer != null)
            {
                // The "check again" button frame (its label is system-font text, the click area an invisible IMGUI button).
                var b = ButtonRect(d);
                float sx = fb.Width / d.ScreenRect.width, sy = fb.Height / d.ScreenRect.height;
                int bx = Mathf.RoundToInt((b.x - d.ScreenRect.x) * sx), by = Mathf.RoundToInt((b.y - (Screen.height - d.ScreenRect.yMax)) * sy);
                int bw = Mathf.RoundToInt(b.width * sx), bhh = Mathf.RoundToInt(b.height * sy);
                fb.FillRect(bx, by, bw, bhh, Sango2.Data.FrameBuffer.Rgb(40, 44, 70));
                fb.FillRect(bx, by, bw, 1, gold); fb.FillRect(bx, by + bhh - 1, bw, 1, gold);
                fb.FillRect(bx, by, 1, bhh, gold); fb.FillRect(bx + bw - 1, by, 1, bhh, gold);
            }
        }

        static Rect Area(Sango2.Platform.GameDisplay d)
        {
            var r = d.ScreenRect;   // IMGUI uses a top-left origin.
            return new Rect(r.x + r.width * 0.06f, Screen.height - r.yMax + r.height * 0.06f, r.width * 0.88f, r.height * 0.88f);
        }
        static int FontPx(Sango2.Platform.GameDisplay d) => Mathf.Max(14, Mathf.RoundToInt(d.ScreenRect.height / 26f));
        static Rect ButtonRect(Sango2.Platform.GameDisplay d)
        {
            var a = Area(d); float bh = FontPx(d) * 2.4f;
            return new Rect(a.x, a.yMax - bh, a.width, bh);
        }

        const string Body =
            "本应用不包含游戏资源。请把你自己的游戏文件复制到本应用的文件夹：\n" +
            "This app does not include the game's files. Copy your own copy into this app's folder:\n\n" +
            "  • Sango2.PAK  (必需 / required)\n" +
            "  • MP3 文件夹 (背景音乐, 可选 / music, optional)\n" +
            "  • Shape 文件夹 (头像包等补丁, 可选 / face packs, optional)\n\n" +
            "iPhone: 文件 App → 我的 iPhone → 三国群英传2\n" +
            "Files app → On My iPhone → Sango2   ·   or Finder → iPhone → Files on a Mac\n\n";

        public override void OnGUI()
        {
            var area = Area(Root.Display);
            int fs = FontPx(Root.Display);
            var layer = Root.Display.TextLayer;
            if (layer != null)
            {
                // Unity's IMGUI text cannot load the iOS CJK system font (labels vanish) and its default font
                // shows simplified characters as boxes, so the text goes through the system-font text layer.
                var br = ButtonRect(Root.Display); float bh = br.height, by = br.y;
                if (GUI.Button(br, GUIContent.none, GUIStyle.none)) Root.TryOpenData();
                if (Event.current.type != EventType.Repaint) return;
                var white = new Color32(235, 235, 235, 255); var gold = new Color32(240, 200, 90, 255);
                float y = area.y;
                y += layer.Queue("三国群英传2 — 需要游戏数据 / Game data needed", area.x, y, area.width, Mathf.RoundToInt(fs * 1.25f), gold) + fs * 0.5f;
                y += layer.Queue(Body + "Data folder: " + Application.persistentDataPath, area.x, y, area.width, fs, white, by - fs * 0.3f);
                const string label = "已复制, 重新检测 / Check again";
                layer.Queue(label, area.center.x - layer.Measure(label, fs) / 2, by + (bh - fs * 1.2f) / 2, area.width, fs, white);
                return;
            }
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label) { wordWrap = true, richText = true };
                _button = new GUIStyle(GUI.skin.button);
            }
            _style.fontSize = fs; _button.fontSize = fs;
            GUILayout.BeginArea(area);
            GUILayout.Label("<b>三国群英传2 — 需要游戏数据 / Game data needed</b>\n\n" + Body + "Data folder: " + Application.persistentDataPath, _style);
            GUILayout.Space(fs);
            if (GUILayout.Button("已复制, 重新检测 / Check again", _button, GUILayout.Height(fs * 2.4f))) Root.TryOpenData();
            GUILayout.EndArea();
        }
    }
}
