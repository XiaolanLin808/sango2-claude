using UnityEngine;

namespace Sango2.Boot
{
    /// <summary>
    /// Only reached when a build has no game data (the IPA normally carries Sango2.PAK and MP3 in Data/Raw, staged from
    /// /GameData by Sango2Build). Shows one line instead of a black screen.
    /// </summary>
    public sealed class MissingDataScene : GameScene
    {
        const string Text = "游戏数据缺失 / Game data missing from this build";

        public override void Tick(float dt)
        {
            Root.Display.Frame.Clear(0);
            var layer = Root.Display.TextLayer;
            if (layer == null) return;
            var r = Root.Display.ScreenRect;
            int fs = FontPx(r);
            layer.Queue(Text, r.center.x - layer.Measure(Text, fs) / 2, Screen.height - r.center.y - fs * 0.6f, r.width, fs, new Color32(235, 235, 235, 255));
        }

        static int FontPx(Rect r) => Mathf.Max(14, Mathf.RoundToInt(r.height / 24f));

        public override void OnGUI()
        {
            if (Root.Display.TextLayer != null) return;   // drawn by the text layer
            var r = Root.Display.ScreenRect; int fs = FontPx(r);
            GUI.Label(new Rect(r.x, Screen.height - r.center.y - fs * 0.6f, r.width, fs * 2), Text,
                new GUIStyle(GUI.skin.label) { fontSize = fs, alignment = TextAnchor.UpperCenter });
        }
    }
}
