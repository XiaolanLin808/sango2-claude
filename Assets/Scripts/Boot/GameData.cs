using System;
using System.Collections.Generic;
using System.IO;
using Sango2.Data;
using UnityEngine;

namespace Sango2.Boot
{
    /// <summary>
    /// Finds and opens the player's own copy of the game data. Nothing from the game ships in the app:
    /// on iOS the player copies Sango2.PAK (and optionally the MP3 folder and a Shape override folder)
    /// into the app's Documents folder with the Files app or Finder.
    /// Editor/desktop: also checks the SANGO2_DIR environment variable and the game folder next to the project.
    /// </summary>
    public sealed class GameData : IDisposable
    {
        public string Root { get; private set; }
        public PakArchive Pak { get; private set; }
        public Big5Font Font20 { get; private set; }
        public Big5Font Font15 { get; private set; }
        public string Mp3Dir { get; private set; }

        readonly Dictionary<string, Shp> _shpCache = new Dictionary<string, Shp>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, IniDoc> _iniCache = new Dictionary<string, IniDoc>(StringComparer.OrdinalIgnoreCase);
        readonly LinkedList<string> _lru = new LinkedList<string>();
        const int ShpCacheMax = 1500;

        public static IEnumerable<string> CandidateRoots()
        {
            yield return Application.persistentDataPath;   // iOS: <app>/Documents (files the player copies there take priority)
            // Data shipped inside the app (Sango2Build.StageGameData copies /GameData into StreamingAssets = <app>/Data/Raw).
            if (Directory.Exists(Application.streamingAssetsPath)) yield return Application.streamingAssetsPath;
            var env = Environment.GetEnvironmentVariable("SANGO2_DIR");
            if (!string.IsNullOrEmpty(env)) yield return env;
#if UNITY_EDITOR || UNITY_STANDALONE
            var projParent = Path.GetDirectoryName(Path.GetDirectoryName(Application.dataPath));
            if (projParent != null && Directory.Exists(projParent))
                foreach (var d in Directory.GetDirectories(projParent))
                    yield return d;
#endif
        }

        /// <summary>Case-insensitive file lookup (the iOS file system is case-sensitive).</summary>
        public static string FindFile(string dir, string name)
        {
            if (!Directory.Exists(dir)) return null;
            foreach (var f in Directory.GetFiles(dir))
                if (string.Equals(Path.GetFileName(f), name, StringComparison.OrdinalIgnoreCase)) return f;
            return null;
        }

        public static string FindDir(string dir, string name)
        {
            if (!Directory.Exists(dir)) return null;
            foreach (var d in Directory.GetDirectories(dir))
                if (string.Equals(Path.GetFileName(d), name, StringComparison.OrdinalIgnoreCase)) return d;
            return null;
        }

        public static string LocatePak(out string root)
        {
            // Sango2.pkz is the compressed copy the app ships (with the portrait packs); it wins over a Sango2.PAK
            // in any folder, such as one copied to Documents for an older build.
            foreach (var name in new[] { "Sango2.pkz", "Sango2.PAK" })
            foreach (var r in CandidateRoots())
            {
                var p = FindFile(r, name);
                if (p != null && PakArchive.LooksValid(p)) { root = r; return p; }
            }
            root = null;
            return null;
        }

        public static GameData Open()
        {
            var pak = LocatePak(out var root);
            if (pak == null) return null;
            var gd = new GameData { Root = root };
            Debug.Log("[Sango2] game data: " + pak + (FindDir(root, "MP3") != null ? " (+MP3)" : ""));
            gd.Pak = new PakArchive(pak, FindDir(root, "Shape") is string shape ? root : null);
            gd.Font20 = Big5Font.Load(gd.Pak, 20);
            gd.Font15 = Big5Font.Load(gd.Pak, 15);
            gd.Mp3Dir = FindDir(root, "MP3");
            return gd;
        }

        public IniDoc Ini(string name)
        {
            if (_iniCache.TryGetValue(name, out var doc)) return doc;
            var b = Pak.Read(name);
            doc = b == null ? null : IniDoc.Parse(b);
            _iniCache[name] = doc;
            return doc;
        }

        /// <summary>Loads a sprite by PAK path, with or without "SHAPE\" and ".SHP". Returns null if missing.</summary>
        public Shp Shape(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            string key = path.Replace('/', '\\').Trim();
            if (!key.StartsWith("SHAPE\\", StringComparison.OrdinalIgnoreCase)) key = "SHAPE\\" + key;
            if (!key.EndsWith(".SHP", StringComparison.OrdinalIgnoreCase)) key += ".SHP";
            if (_shpCache.TryGetValue(key, out var s)) return s;
            var b = Pak.Read(key);
            s = b == null ? null : new Shp(b);
            _shpCache[key] = s;
            _lru.AddLast(key);
            if (_lru.Count > ShpCacheMax) { _shpCache.Remove(_lru.First.Value); _lru.RemoveFirst(); }
            return s;
        }

        /// <summary>Switches the portrait set (0 original, 1..3 the bundled packs) and drops cached sprites.</summary>
        public void SetPortraits(int set)
        {
            if (Pak.Portraits == set) return;
            Pak.Portraits = set;
            _shpCache.Clear(); _lru.Clear();
        }

        public void Dispose() => Pak?.Dispose();
    }
}
