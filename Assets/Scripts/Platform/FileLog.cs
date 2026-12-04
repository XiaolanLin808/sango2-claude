using System;
using System.IO;
using UnityEngine;

namespace Sango2.Platform
{
    /// <summary>
    /// Mirrors the Unity log into &lt;Documents&gt;/sango2.log (visible in the iOS Files app and the
    /// Simulator's data container), so failures on a device can be read without Xcode.
    /// Exceptions are also kept for an on-screen error banner.
    /// </summary>
    public static class FileLog
    {
        static StreamWriter _w;
        public static string LastError { get; private set; }
        public static string PathName { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Init()
        {
            try
            {
                PathName = Path.Combine(Application.persistentDataPath, "sango2.log");
                // Keep one previous run for comparison.
                if (File.Exists(PathName)) File.Copy(PathName, PathName + ".1", true);
                _w = new StreamWriter(new FileStream(PathName, FileMode.Create, FileAccess.Write, FileShare.ReadWrite)) { AutoFlush = true };
                _w.WriteLine($"sango2 {Application.version} {Application.platform} {SystemInfo.deviceModel} {SystemInfo.operatingSystem} " +
                             $"gfx={SystemInfo.graphicsDeviceType} rgb565={SystemInfo.SupportsTextureFormat(TextureFormat.RGB565)} " +
                             $"screen={Screen.width}x{Screen.height} safe={Screen.safeArea} {DateTime.Now:O}");
                Application.logMessageReceivedThreaded += OnLog;
            }
            catch (Exception e) { Debug.LogWarning("FileLog disabled: " + e.Message); }
        }

        static void OnLog(string msg, string stack, LogType type)
        {
            if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert)
                LastError = msg;
            lock (typeof(FileLog))
            {
                _w?.WriteLine($"[{Time.realtimeSinceStartup,7:0.00}] {type}: {msg}");
                if (type == LogType.Exception && !string.IsNullOrEmpty(stack)) _w?.WriteLine(stack);
            }
        }
    }
}
