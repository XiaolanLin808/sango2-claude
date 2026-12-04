using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace Sango2.Platform
{
    /// <summary>
    /// Test-build helper: <c>-sango2-shot &lt;dir&gt; &lt;t1,t2,...&gt;</c> saves the presented back buffer as BMP
    /// at the given seconds, then quits after the last one. <c>-sango2-click &lt;t&gt;:&lt;x&gt;,&lt;y&gt;</c> (repeatable
    /// via ';') injects a logical-coordinate click; <c>-sango2-panelclicks</c> makes those coordinates relative to the
    /// centred 640-wide panel, so one recipe works at any aspect. Inactive unless the arguments are present: a
    /// player's launch never passes any; the CI simulator test passes them in the SANGO2_DEV_ARGS environment variable.
    /// </summary>
    public sealed class DevCapture : MonoBehaviour
    {
        string _dir;
        float[] _times;
        public static bool WarPrep;
        /// <summary><c>-sango2-battletime N</c>: start battles with N ticks on the clock instead of 11880.</summary>
        public static int BattleTime;
        public static bool PanelClicks;
        public static bool Charge;   // -sango2-charge: every battle group starts on order 1 (advance)
        public static (float t, int x, int y, bool right)[] Clicks = Array.Empty<(float, int, int, bool)>();

        public static void InstallIfRequested(GameObject host)
        {
            var args = Environment.GetCommandLineArgs();
            // iOS does not hand simctl launch arguments to the game, so the simulator test passes them as
            // SIMCTL_CHILD_SANGO2_DEV_ARGS (space-separated), which simctl forwards as SANGO2_DEV_ARGS.
            var env = Environment.GetEnvironmentVariable("SANGO2_DEV_ARGS");
            if (!string.IsNullOrEmpty(env))
            {
                var extra = env.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                var all = new string[args.Length + extra.Length];
                args.CopyTo(all, 0); extra.CopyTo(all, args.Length); args = all;
            }
            if (Array.Exists(args, a => a.StartsWith("-sango2-"))) Debug.Log("[Sango2] dev args: " + string.Join(" ", args, 1, args.Length - 1));
            for (int i = 0; i < args.Length; i++) if (args[i] == "-sango2-warprep") WarPrep = true;
            for (int i = 0; i < args.Length; i++) if (args[i] == "-sango2-charge") Charge = true;
            for (int i = 0; i < args.Length; i++) if (args[i] == "-sango2-panelclicks") PanelClicks = true;
            for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "-sango2-battletime") int.TryParse(args[i + 1], out BattleTime);
            for (int i = 0; i + 1 < args.Length; i++)   // -sango2-cheat 0xNN: the original's debug flags 0x4A79C8
                if (args[i] == "-sango2-cheat") Sango2.Game.Map.MapWorld.CheatFlags = Convert.ToInt32(args[i + 1], 16);
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-sango2-click")
                {
                    var list = new System.Collections.Generic.List<(float, int, int, bool)>();
                    foreach (var part in args[i + 1].Split(';'))
                    {
                        var tp = part.Split(':'); var xy = tp[1].Split(',');
                        bool r = xy[1].EndsWith("R");   // "t:x,yR" = right click
                        list.Add((float.Parse(tp[0], System.Globalization.CultureInfo.InvariantCulture), int.Parse(xy[0]), int.Parse(xy[1].TrimEnd('R')), r));
                    }
                    Clicks = list.ToArray();
                }
                if (args[i] == "-sango2-shot" && i + 2 < args.Length)
                {
                    var c = host.AddComponent<DevCapture>();
                    c._dir = args[i + 1];
                    c._times = Array.ConvertAll(args[i + 2].Split(','), s => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture));
                }
            }
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(_dir);
            foreach (var t in _times)
            {
                while (Time.realtimeSinceStartup < t) yield return null;
                yield return new WaitForEndOfFrame();
                var tex = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
                var cam = Camera.allCamerasCount > 0 ? Camera.allCameras[0] : null;
                if (Application.isBatchMode && cam != null)
                {
                    // No window to read (batch mode, or a disconnected remote session): render the camera offscreen.
                    var rt = RenderTexture.GetTemporary(Screen.width, Screen.height, 0);
                    cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
                    var prev = RenderTexture.active; RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
                    RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
                }
                else tex.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
                WriteBmp(Path.Combine(_dir, $"shot_{t:00.0}s.bmp"), tex);
                Destroy(tex);
                // The logical framebuffer straight from memory, independent of the GPU path.
                var root = Sango2.Boot.GameRoot.Instance;
                var fb = root.Display.Frame;
                var ft = new Texture2D(fb.Width, fb.Height, TextureFormat.RGB24, false);
                var cols = new Color32[fb.Width * fb.Height];
                for (int y = 0; y < fb.Height; y++)
                    for (int x = 0; x < fb.Width; x++)
                    {
                        int c = fb.Pixels[(fb.Height - 1 - y) * fb.Width + x];
                        cols[y * fb.Width + x] = new Color32((byte)((c >> 11) << 3), (byte)(((c >> 5) & 63) << 2), (byte)((c & 31) << 3), 255);
                    }
                ft.SetPixels32(cols);
                WriteBmp(Path.Combine(_dir, $"frame_{t:00.0}s.bmp"), ft);
                Destroy(ft);
                Debug.Log($"[DevCapture] t={t} scene={root.Scene?.GetType().Name} frame={fb.Width}x{fb.Height} screen={Screen.width}x{Screen.height} rect={root.Display.ScreenRect} gfx={SystemInfo.graphicsDeviceType}");
            }
            Application.Quit();
        }

        static void WriteBmp(string path, Texture2D tex)
        {
            int w = tex.width, h = tex.height, stride = (w * 3 + 3) & ~3;
            var px = tex.GetPixels32();
            using (var bw = new BinaryWriter(File.Create(path)))
            {
                bw.Write((byte)'B'); bw.Write((byte)'M'); bw.Write(54 + stride * h); bw.Write(0); bw.Write(54);
                bw.Write(40); bw.Write(w); bw.Write(h); bw.Write((short)1); bw.Write((short)24); bw.Write(0);
                bw.Write(stride * h); bw.Write(2835); bw.Write(2835); bw.Write(0); bw.Write(0);
                var row = new byte[stride];
                for (int y = 0; y < h; y++)   // texture rows are bottom-up, as BMP expects
                {
                    for (int x = 0; x < w; x++) { var c = px[y * w + x]; row[x * 3] = c.b; row[x * 3 + 1] = c.g; row[x * 3 + 2] = c.r; }
                    bw.Write(row);
                }
            }
        }
    }
}
