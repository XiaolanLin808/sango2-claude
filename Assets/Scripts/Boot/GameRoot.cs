using Sango2.Platform;
using UnityEngine;

namespace Sango2.Boot
{
    /// <summary>A full-screen game state (title, strategy map, battle, viewer...). Draws into the framebuffer.</summary>
    public abstract class GameScene
    {
        protected GameRoot Root;
        public void Attach(GameRoot root) => Root = root;
        public virtual void Enter() { }
        public virtual void Exit() { }
        public abstract void Tick(float dt);
        public virtual void OnResize() { }
        /// <summary>IMGUI overlay, only for screens that run before the game's fonts exist.</summary>
        public virtual void OnGUI() { }
        /// <summary>True when the scene draws across the whole frame (map, battle); otherwise its screen is the
        /// centred 640 panel and the side strips may be filled by the display.</summary>
        public virtual bool FullWidth => false;
    }

    /// <summary>
    /// Entry point. Created automatically at startup, so the project needs no scene content:
    /// one empty scene is enough for the build.
    /// </summary>
    public sealed class GameRoot : MonoBehaviour
    {
        public static GameRoot Instance { get; private set; }
        public GameDisplay Display { get; private set; }
        public Pointer Pointer { get; } = new Pointer();
        public GameData Data { get; private set; }
        public Sango2.Audio.SoundSystem Sound { get; private set; }
        public GameScene Scene { get; private set; }
        public Sango2.UI.MenuSystem Menus { get; } = new Sango2.UI.MenuSystem();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance != null) return;
            var go = new GameObject("Sango2");
            DontDestroyOnLoad(go);
            go.AddComponent<GameRoot>();
        }

        void Awake()
        {
            Instance = this;
            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 0;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            Screen.orientation = ScreenOrientation.AutoRotation;
            Screen.autorotateToPortrait = false;
            Screen.autorotateToPortraitUpsideDown = false;
            Screen.autorotateToLandscapeLeft = true;
            Screen.autorotateToLandscapeRight = true;
            Display = gameObject.AddComponent<GameDisplay>();
            Sound = gameObject.AddComponent<Sango2.Audio.SoundSystem>();
            Display.Resized += () => Scene?.OnResize();
            DevCapture.InstallIfRequested(gameObject);
            Debug.Log($"[Sango2] boot: frame {Display.Width}x{Display.Height}, data dir {Application.persistentDataPath}");
            TryOpenData();
        }

        /// <summary>Opens the game data (bundled in the app, or copied to Documents); without it shows one error line.</summary>
        public void TryOpenData()
        {
            Data?.Dispose();
            Data = null;
            try { Data = GameData.Open(); }
            catch (System.Exception e) { Debug.LogError("Opening game data failed: " + e); }
            if (Data == null) { Switch(new MissingDataScene()); return; }
            Sound.Attach(Data);
            Game.Settings.Load();   // also applies the display options (portrait pack, upscaler)
            Platform.SaveBackup.RestoreMissing(Application.persistentDataPath);   // saves of the backup folder that this install lacks
            Switch(SceneFactory.First());
        }

        public void Switch(GameScene next)
        {
            Menus.CloseAll();
            Debug.Log("[Sango2] scene -> " + next.GetType().Name);
            Scene?.Exit();
            Scene = next;
            Scene.Attach(this);
            Scene.Enter();
        }

        void Update()
        {
            // One failing frame must not stop presentation (that shows up as a black screen on iOS).
            try
            {
                Pointer.Update(Display);
                Scene?.Tick(Mathf.Min(Time.unscaledDeltaTime, 0.1f));
            }
            catch (System.Exception e) { Debug.LogException(e); }
            Display.FillSides = Game.Settings.SideFill && Scene != null && !Scene.FullWidth;
            Display.Present();
            Perf();
        }

        // Frame-rate log: every 10 s, the average rate and the slowest frame, so a device log shows performance.
        float _perfStart = -1, _perfWorst;
        int _perfFrames;

        void Perf()
        {
            float now = Time.realtimeSinceStartup, dt = Time.unscaledDeltaTime;
            if (_perfStart < 0) { _perfStart = now; return; }
            _perfFrames++;
            if (dt > _perfWorst) _perfWorst = dt;
            if (now - _perfStart < 10f) return;
            Debug.Log($"[Sango2] perf: {Scene?.GetType().Name} {_perfFrames / (now - _perfStart):0.0} fps, slowest frame {_perfWorst * 1000:0} ms");
            _perfStart = now; _perfFrames = 0; _perfWorst = 0;
        }

        GUIStyle _errStyle;

        void OnGUI()
        {
            try { Scene?.OnGUI(); }
            catch (System.Exception e) { Debug.LogException(e); }
            // Last error on screen, so a device failure is visible without a debugger.
            if (FileLog.LastError != null)
            {
                if (_errStyle == null) _errStyle = new GUIStyle(GUI.skin.label) { wordWrap = true, fontSize = Mathf.Max(12, Screen.height / 40) };
                _errStyle.normal.textColor = Color.red;
                GUI.Label(new Rect(10, 10, Screen.width - 20, Screen.height / 3f), "Error: " + FileLog.LastError, _errStyle);
            }
        }

        void OnApplicationFocus(bool focus)
        {
            // Returning from the Files app after copying the PAK: pick it up without a restart.
            if (focus && Data == null && Scene is MissingDataScene) TryOpenData();
        }

        void OnDestroy() => Data?.Dispose();
    }

    /// <summary>Which scene starts the game once data is available. Replaced as the port grows.</summary>
    public static class SceneFactory
    {
        public static System.Func<GameScene> FirstOverride;
        public static GameScene First() => FirstOverride != null ? FirstOverride() : new Sango2.Game.TitleScene();
    }
}
