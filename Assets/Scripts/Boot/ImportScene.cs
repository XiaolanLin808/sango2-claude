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
        }

        static Font _cjk;
        static bool _cjkChecked;

        /// <summary>The default IMGUI font lacks many simplified Chinese glyphs on iOS; use a system CJK font.</summary>
        static Font CjkFont(int size)
        {
            if (_cjk == null && !_cjkChecked)
            {
                _cjkChecked = true;
                // On iOS the OS font list includes "PingFang SC", but loading it fails in the Simulator smoke run
                // ("Unable to load font face", "No Font Asset has been assigned") and every label disappears.
                // The default font falls back to the system CJK fonts on mobile, so only desktop picks an OS font.
                if (Application.isMobilePlatform) { Debug.Log("[Sango2] mobile: using the default IMGUI font"); return null; }
                var installed = new System.Collections.Generic.HashSet<string>(Font.GetOSInstalledFontNames());
                foreach (var name in new[] { "PingFang SC", "Heiti SC", "Hiragino Sans GB", "Microsoft YaHei", "Microsoft YaHei UI", "SimHei", "Noto Sans CJK SC" })
                    if (installed.Contains(name)) { _cjk = Font.CreateDynamicFontFromOSFont(name, size); Debug.Log("[Sango2] import screen font: " + name); break; }
                if (_cjk == null) Debug.Log("[Sango2] no CJK OS font found; using the default IMGUI font");
            }
            return _cjk;   // null keeps the skin's default font
        }

        public override void OnGUI()
        {
            var r = Root.Display.ScreenRect;
            // IMGUI uses a top-left origin.
            var area = new Rect(r.x + r.width * 0.06f, Screen.height - r.yMax + r.height * 0.06f, r.width * 0.88f, r.height * 0.88f);
            int fs = Mathf.Max(14, Mathf.RoundToInt(r.height / 26f));
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label) { wordWrap = true, richText = true, font = CjkFont(fs) };
                _button = new GUIStyle(GUI.skin.button) { font = CjkFont(fs) };
            }
            _style.fontSize = fs; _button.fontSize = fs;
            GUILayout.BeginArea(area);
            GUILayout.Label(
                "<b>三国群英传2 — 需要游戏数据 / Game data needed</b>\n\n" +
                "本应用不包含游戏资源。请把你自己的游戏文件复制到本应用的文件夹：\n" +
                "This app does not include the game's files. Copy your own copy into this app's folder:\n\n" +
                "  • <b>Sango2.PAK</b>  (必需 / required)\n" +
                "  • <b>MP3</b> 文件夹 (背景音乐, 可选 / music, optional)\n" +
                "  • <b>Shape</b> 文件夹 (头像包等补丁, 可选 / face packs, optional)\n\n" +
                "iPhone: 文件 App → 我的 iPhone → 三国群英传2\n" +
                "Files app → On My iPhone → Sango2   ·   or Finder → iPhone → Files on a Mac\n\n" +
                "Data folder: " + Application.persistentDataPath, _style);
            GUILayout.Space(fs);
            if (GUILayout.Button("已复制, 重新检测 / Check again", _button, GUILayout.Height(fs * 2.4f))) Root.TryOpenData();
            GUILayout.EndArea();
        }
    }
}
