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
            Root.Display.Frame.Clear(0);
            // Poll occasionally: the Files app can copy while the app stays in the foreground (iPad split view).
            if (Time.unscaledTime > _nextScan) { _nextScan = Time.unscaledTime + 2f; if (GameData.LocatePak(out _) != null) Root.TryOpenData(); }
        }

        public override void OnGUI()
        {
            var r = Root.Display.ScreenRect;
            // IMGUI uses a top-left origin.
            var area = new Rect(r.x + r.width * 0.06f, Screen.height - r.yMax + r.height * 0.06f, r.width * 0.88f, r.height * 0.88f);
            int fs = Mathf.Max(14, Mathf.RoundToInt(r.height / 26f));
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label) { wordWrap = true, richText = true };
                _button = new GUIStyle(GUI.skin.button);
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
