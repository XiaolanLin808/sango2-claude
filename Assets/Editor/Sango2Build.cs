using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Build entry points, used by CI and locally:
///   Unity -batchmode -quit -buildTarget iOS -executeMethod Sango2Build.ExportIos      (Linux CI → Builds/iOS)
///   Unity -batchmode -quit -buildTarget Win64 -executeMethod Sango2Build.BuildWindows (local test build)
/// Player settings are applied in code so the project files stay the single source of truth.
/// </summary>
public static class Sango2Build
{
    public const string ScenePath = "Assets/Scenes/Main.unity";
    public const string BundleId = "com.xiaolanlin808.sango2claude";

    [MenuItem("Sango2/Apply Player Settings")]
    public static void Configure()
    {
        EnsureScene();
        PlayerSettings.companyName = "sango2-claude";
        PlayerSettings.productName = "三国群英传2";
        PlayerSettings.bundleVersion = "0.1.0";

        // Landscape only, both directions; the game re-fits on rotation.
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
        PlayerSettings.allowedAutorotateToPortrait = false;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.allowedAutorotateToLandscapeLeft = true;
        PlayerSettings.allowedAutorotateToLandscapeRight = true;
        PlayerSettings.statusBarHidden = true;
        PlayerSettings.runInBackground = false;
        PlayerSettings.SplashScreen.show = false;
        PlayerSettings.colorSpace = ColorSpace.Gamma;
        PlayerSettings.stripEngineCode = true;
        PlayerSettings.gcIncremental = true;

        foreach (var t in new[] { NamedBuildTarget.iOS, NamedBuildTarget.Standalone })
        {
            PlayerSettings.SetApplicationIdentifier(t, BundleId);
            PlayerSettings.SetManagedStrippingLevel(t, ManagedStrippingLevel.High);
        }
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.iOS, ScriptingImplementation.IL2CPP);
        PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.iOS, Il2CppCodeGeneration.OptimizeSize);
        PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.iOS, Il2CppCompilerConfiguration.Master);
        PlayerSettings.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
        PlayerSettings.SetStackTraceLogType(LogType.Warning, StackTraceLogType.None);

        PlayerSettings.iOS.targetOSVersionString = "15.0";
        PlayerSettings.iOS.targetDevice = iOSTargetDevice.iPhoneAndiPad;
        PlayerSettings.iOS.requiresFullScreen = true;
        PlayerSettings.iOS.hideHomeButton = true;
        PlayerSettings.iOS.deferSystemGesturesMode = UnityEngine.iOS.SystemGestureDeferMode.All;
        PlayerSettings.iOS.appleEnableAutomaticSigning = false;
        PlayerSettings.accelerometerFrequency = 0;   // the game never reads the accelerometer

        // Windows test build: a resizable window, to check the auto-fit at several aspect ratios.
        PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
        PlayerSettings.defaultScreenWidth = 1280;
        PlayerSettings.defaultScreenHeight = 590;   // about 19.5:9, an iPhone in landscape
        PlayerSettings.resizableWindow = true;

        SetOldInputManager();
        AssetDatabase.SaveAssets();
    }

    /// <summary>The game reads touches with UnityEngine.Input; Unity 6 has no public API for this switch.</summary>
    static void SetOldInputManager()
    {
        var asset = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset").FirstOrDefault();
        if (asset == null) return;
        var so = new SerializedObject(asset);
        var prop = so.FindProperty("activeInputHandler");
        if (prop != null && prop.intValue != 0) { prop.intValue = 0; so.ApplyModifiedProperties(); }
    }

    static void EnsureScene()
    {
        if (!File.Exists(ScenePath))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorSceneManager.SaveScene(scene, ScenePath);
        }
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
    }

    /// <summary>
    /// Copies the game data from /GameData into Assets/StreamingAssets, so it ships inside the app (Data/Raw on iOS):
    /// Sango2.PAK is rejoined from its parts and checked against its SHA-256, and the MP3 folder is copied.
    /// The optional patches in /GameData/可选补丁 are kept in the repository but not bundled.
    /// </summary>
    public static void StageGameData()
    {
        const string src = "GameData", dst = "Assets/StreamingAssets";
        // CI stages the compressed copy first (Tools/stage_data.py: Sango2.pkz + 128 kbps music); keep it.
        if (File.Exists(Path.Combine(dst, "Sango2.pkz")) && Directory.Exists(Path.Combine(dst, "MP3")))
        {
            if (File.Exists(Path.Combine(dst, "Sango2.PAK"))) File.Delete(Path.Combine(dst, "Sango2.PAK"));
            Debug.Log($"[Sango2Build] using staged Sango2.pkz ({new FileInfo(Path.Combine(dst, "Sango2.pkz")).Length / 1048576} MB)");
            AssetDatabase.Refresh();
            return;
        }
        var parts = Directory.Exists(src) ? Directory.GetFiles(src, "Sango2.PAK.part*").OrderBy(f => int.Parse(f.Substring(f.LastIndexOf("part") + 4))).ToArray() : new string[0];
        if (parts.Length == 0) throw new Exception("GameData/Sango2.PAK.part* missing: the build would have no game data");
        Directory.CreateDirectory(dst);
        string pak = Path.Combine(dst, "Sango2.PAK");
        using (var o = File.Create(pak))
            foreach (var p in parts) using (var i = File.OpenRead(p)) i.CopyTo(o);
        string want = File.ReadAllText(Path.Combine(src, "Sango2.PAK.sha256")).Split(' ')[0].Trim();
        string got;
        using (var sha = System.Security.Cryptography.SHA256.Create()) using (var f = File.OpenRead(pak))
            got = BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "").ToLowerInvariant();
        if (got != want) throw new Exception($"Sango2.PAK checksum mismatch: {got} != {want}");
        string mp3 = Path.Combine(dst, "MP3");
        Directory.CreateDirectory(mp3);
        int n = 0;
        if (Directory.Exists(Path.Combine(src, "MP3")))
            foreach (var f in Directory.GetFiles(Path.Combine(src, "MP3"), "*.mp3")) { File.Copy(f, Path.Combine(mp3, Path.GetFileName(f)), true); n++; }
        Debug.Log($"[Sango2Build] staged game data: Sango2.PAK {new FileInfo(pak).Length / 1048576} MB (sha256 ok), {n} MP3 tracks");
        AssetDatabase.Refresh();
    }

    public static void ExportIos()
    {
        Configure();
        StageGameData();
        // Options come as command-line arguments: game-ci runs Unity in Docker and does not forward arbitrary env vars.
        string build = Arg("-sango2BuildNumber") ?? Environment.GetEnvironmentVariable("IOS_BUILD_NUMBER");
        if (!string.IsNullOrEmpty(build) && int.TryParse(build, out _)) PlayerSettings.iOS.buildNumber = build;
        PlayerSettings.iOS.sdkVersion = iOSSdkVersion.DeviceSDK;
        Run(new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = "Builds/iOS",
            target = BuildTarget.iOS,
            options = BuildOptions.None
        });

        // Simulator project for the CI smoke test (same Unity process, so no second license activation).
        if (HasArg("-sango2Simulator") || Environment.GetEnvironmentVariable("IOS_SIMULATOR") == "1")
        {
            PlayerSettings.iOS.sdkVersion = iOSSdkVersion.SimulatorSDK;
            PlayerSettings.iOS.simulatorSdkArchitecture = AppleMobileArchitectureSimulator.ARM64;   // GitHub macOS runners are Apple silicon
            Run(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = "Builds/iOS-sim",
                target = BuildTarget.iOS,
                options = BuildOptions.None
            });
            PlayerSettings.iOS.sdkVersion = iOSSdkVersion.DeviceSDK;
        }
    }

    /// <summary>
    /// Unity Remote 5 on an iPhone over USB (Windows needs iTunes / Apple Devices): picks the iOS device, sends
    /// full-resolution PNG frames so text stays sharp, and opens the game scene ready for Play.
    /// </summary>
    [MenuItem("Sango2/Setup Unity Remote (iPhone)")]
    public static void SetupRemote()
    {
        EnsureScene();
        EditorSettings.unityRemoteDevice = "Any iOS Device";
        EditorSettings.unityRemoteCompression = "PNG";
        EditorSettings.unityRemoteResolution = "Normal";
        EditorSceneManager.OpenScene(ScenePath);
        AssetDatabase.SaveAssets();
        Debug.Log("[Sango2Build] Unity Remote: Any iOS Device, PNG, Normal; scene " + ScenePath);
    }

    [MenuItem("Sango2/Build Windows Test")]
    public static void BuildWindows()
    {
        Configure();
        Run(new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = "Builds/Windows/Sango2.exe",
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        });
    }

    static string Arg(string name)
    {
        var a = Environment.GetCommandLineArgs();
        for (int i = 0; i < a.Length - 1; i++) if (a[i] == name) return a[i + 1];
        return null;
    }

    static bool HasArg(string name) => Environment.GetCommandLineArgs().Contains(name);

    static void Run(BuildPlayerOptions o)
    {
        var report = BuildPipeline.BuildPlayer(o);
        Debug.Log($"[Sango2Build] {o.target}: {report.summary.result}, {report.summary.totalSize / 1024} KB, {report.summary.totalErrors} errors");
        if (report.summary.result != BuildResult.Succeeded)
        {
            if (Application.isBatchMode) EditorApplication.Exit(1);
            throw new Exception($"Build failed: {report.summary.result}");
        }
    }
}
