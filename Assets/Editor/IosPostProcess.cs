#if UNITY_IOS
using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;

/// <summary>
/// Xcode project tweaks for the iOS export:
/// - Exposes the app's Documents folder in the Files app and Finder, so the player can copy in
///   their own Sango2.PAK / MP3 / Shape folders (the game data is never bundled).
/// - Unsigned build: no team or signing identity, no bitcode, ARM64 only.
/// </summary>
public static class IosPostProcess
{
    [PostProcessBuild(1000)]
    public static void OnPostProcessBuild(BuildTarget target, string path)
    {
        if (target != BuildTarget.iOS) return;

        string plistPath = Path.Combine(path, "Info.plist");
        var plist = new PlistDocument();
        plist.ReadFromFile(plistPath);
        var root = plist.root;
        root.SetBoolean("UIFileSharingEnabled", true);
        root.SetBoolean("LSSupportsOpeningDocumentsInPlace", true);
        root.SetBoolean("ITSAppUsesNonExemptEncryption", false);
        root.SetBoolean("UIRequiresFullScreen", true);
        root.SetString("CFBundleDisplayName", "三国群英传2");
        plist.WriteToFile(plistPath);

        string projPath = PBXProject.GetPBXProjectPath(path);
        var proj = new PBXProject();
        proj.ReadFromFile(projPath);
        foreach (var guid in new[] { proj.GetUnityMainTargetGuid(), proj.GetUnityFrameworkTargetGuid(), proj.ProjectGuid() })
        {
            proj.SetBuildProperty(guid, "ENABLE_BITCODE", "NO");
            proj.SetBuildProperty(guid, "CODE_SIGNING_ALLOWED", "NO");
            proj.SetBuildProperty(guid, "CODE_SIGNING_REQUIRED", "NO");
            proj.SetBuildProperty(guid, "CODE_SIGN_IDENTITY", "");
            proj.SetBuildProperty(guid, "DEVELOPMENT_TEAM", "");
            proj.SetBuildProperty(guid, "DEBUG_INFORMATION_FORMAT", "dwarf");   // no dSYM: smaller and faster
            proj.SetBuildProperty(guid, "DEAD_CODE_STRIPPING", "YES");
            proj.SetBuildProperty(guid, "STRIP_INSTALLED_PRODUCT", "YES");
            proj.SetBuildProperty(guid, "GCC_OPTIMIZATION_LEVEL", "s");
        }
        // The product name is Chinese, which Unity reduces to "2" for the bundle/executable name.
        // Use an ASCII bundle name; the home screen still shows CFBundleDisplayName.
        proj.SetBuildProperty(proj.GetUnityMainTargetGuid(), "PRODUCT_NAME", "Sango2");
        proj.WriteToFile(projPath);
    }
}
#endif
