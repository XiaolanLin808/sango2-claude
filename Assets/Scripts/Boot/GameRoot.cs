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
            TryOpenData();
        }

        /// <summary>Opens the game data if present; otherwise shows the import instructions.</summary>
        public void TryOpenData()
        {
            Data?.Dispose();
            Data = null;
            try { Data = GameData.Open(); }
            catch (System.Exception e) { Debug.LogError("Opening game data failed: " + e); }
            if (Data == null) { Switch(new ImportScene()); return; }
            Sound.Attach(Data);
            Switch(SceneFactory.First());
        }

        public void Switch(GameScene next)
        {
            Scene?.Exit();
            Scene = next;
            Scene.Attach(this);
            Scene.Enter();
        }

        void Update()
        {
            Pointer.Update(Display);
            Scene?.Tick(Mathf.Min(Time.unscaledDeltaTime, 0.1f));
            Display.Present();
        }

        void OnGUI() => Scene?.OnGUI();

        void OnApplicationFocus(bool focus)
        {
            // Returning from the Files app after copying the PAK: pick it up without a restart.
            if (focus && Data == null && Scene is ImportScene) TryOpenData();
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
