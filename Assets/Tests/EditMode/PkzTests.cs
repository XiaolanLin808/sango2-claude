using System;
using System.IO;
using NUnit.Framework;
using Sango2.Data;

namespace Sango2.Tests
{
    /// <summary>
    /// The compressed Sango2.pkz (Tools/stage_data.py) holds exactly the files of the original PAK, except the
    /// GameData/patches replacements (the title backgrounds without the 1.05+ credits).
    /// </summary>
    public class PkzTests
    {
        static readonly System.Collections.Generic.HashSet<string> Patched = new System.Collections.Generic.HashSet<string>
            { @"SHAPE\MENU\TITLEBG.SHP", @"SHAPE\MENU\TITLEBG2.SHP" };

        static string RawPak()
        {
            var dir = Environment.GetEnvironmentVariable("SANGO2_DIR");
            var p = dir == null ? null : Path.Combine(dir, "Sango2.PAK");
            if (p == null || !File.Exists(p)) Assert.Ignore("Original Sango2.PAK not found (set SANGO2_DIR)");
            return p;
        }

        static string Pkz()
        {
            var p = Path.Combine(UnityEngine.Application.streamingAssetsPath, "Sango2.pkz");
            if (!File.Exists(p)) Assert.Ignore("Sango2.pkz not staged (run Tools/stage_data.py)");
            return p;
        }

        [Test]
        public void EveryEntry_MatchesTheOriginalPak()
        {
            using (var raw = new PakArchive(RawPak()))
            using (var pkz = new PakArchive(Pkz()))
            {
                Assert.AreEqual(raw.Count, pkz.Count);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                long bytes = 0;
                foreach (var e in raw.Entries)
                {
                    var a = raw.Read(e.Name); var b = pkz.Read(e.Name);
                    Assert.IsNotNull(b, e.Name);
                    if (Patched.Contains(e.Name.ToUpperInvariant()))
                    {
                        Assert.AreEqual(a.Length, b.Length, e.Name);
                        CollectionAssert.AreNotEqual(a, b, e.Name + " should be the GameData/patches copy");
                        continue;
                    }
                    CollectionAssert.AreEqual(a, b, e.Name);
                    bytes += a.Length;
                }
                UnityEngine.Debug.Log($"[PkzTests] {raw.Count} entries, {bytes / 1048576} MB identical, {sw.ElapsedMilliseconds} ms");
            }
        }
    }
}
