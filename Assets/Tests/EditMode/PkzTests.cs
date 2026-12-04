using System;
using System.IO;
using NUnit.Framework;
using Sango2.Data;

namespace Sango2.Tests
{
    /// <summary>The compressed Sango2.pkz (Tools/stage_data.py) holds exactly the files of the original PAK.</summary>
    public class PkzTests
    {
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
                    CollectionAssert.AreEqual(a, b, e.Name);
                    bytes += a.Length;
                }
                UnityEngine.Debug.Log($"[PkzTests] {raw.Count} entries, {bytes / 1048576} MB identical, {sw.ElapsedMilliseconds} ms");
            }
        }

        [Test]
        public void Portraits_SwitchFaceFilesOnly()
        {
            using (var pkz = new PakArchive(Pkz()))
            {
                if (!pkz.HasPortraitPacks) Assert.Ignore("no portrait packs staged");
                var orig = pkz.Read("SHAPE\\FACE\\FACE001.SHP");
                var menu = pkz.Read("SHAPE\\MENU\\C4.SHP");
                for (int set = 1; set <= 3; set++)
                {
                    pkz.Portraits = set;
                    var f = pkz.Read("SHAPE\\FACE\\FACE001.SHP");
                    Assert.IsNotNull(f);
                    CollectionAssert.AreNotEqual(orig, f, "set " + set);
                    CollectionAssert.AreEqual(menu, pkz.Read("SHAPE\\MENU\\C4.SHP"));
                }
            }
        }
    }
}
