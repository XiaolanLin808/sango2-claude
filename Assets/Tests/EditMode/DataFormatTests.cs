using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Sango2.Boot;
using Sango2.Data;

namespace Sango2.Tests
{
    /// <summary>
    /// Format tests. The synthetic tests always run (CI has no game data); the PAK tests run when the
    /// player's game folder is found (SANGO2_DIR, or the game folder next to the project).
    /// </summary>
    public class DataFormatTests
    {
        // --- synthetic: always run -------------------------------------------------------------

        static byte[] MakeShp()
        {
            // 3x2 sprite. Row 0: pixels at x=1..2 (red, green). Row 1: pixel at x=0 (blue).
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(Encoding.ASCII.GetBytes("TLHS")); w.Write(0); w.Write(2); w.Write(0); w.Write(0xFFFF);
            w.Write(3); w.Write(2); w.Write(1); w.Write(2);
            int rows = 0x24 + 8;
            int row0 = rows, row0Len = 4 + 4 + 2;   // segment {x=1,n=2,2 px} + terminator
            w.Write(row0); w.Write(row0 + row0Len);
            w.Write((ushort)1); w.Write((ushort)2); w.Write((ushort)0xF800); w.Write((ushort)0x07E0); w.Write((ushort)0xFFFF);
            w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)0x001F); w.Write((ushort)0xFFFF);
            return ms.ToArray();
        }

        [Test]
        public void Shp_HeaderAndBlit()
        {
            var shp = new Shp(MakeShp());
            Assert.AreEqual(3, shp.Width); Assert.AreEqual(2, shp.Height);
            Assert.AreEqual(1, shp.HotX); Assert.AreEqual(2, shp.HotY);
            var fb = new FrameBuffer(4, 3);
            fb.Clear(0x1234);
            shp.Blit(fb, 1, 1);
            Assert.AreEqual(0x1234, fb.Pixels[1 * 4 + 1], "uncovered pixel must stay transparent");
            Assert.AreEqual(0xF800, fb.Pixels[1 * 4 + 2]);
            Assert.AreEqual(0x07E0, fb.Pixels[1 * 4 + 3]);
            Assert.AreEqual(0x001F, fb.Pixels[2 * 4 + 1]);
        }

        [Test]
        public void Shp_ClipsAtFrameEdges()
        {
            var shp = new Shp(MakeShp());
            var fb = new FrameBuffer(2, 2);
            fb.Clear(0);
            Assert.DoesNotThrow(() => shp.Blit(fb, 1, 1));
            Assert.DoesNotThrow(() => shp.Blit(fb, -5, -5));
            Assert.AreEqual(0, fb.Pixels[0]);
        }

        [Test]
        public void Ini_DuplicateSectionsAndBig5Values()
        {
            // [GENERAL] twice; NAME holds Big5 何進 (A6F3 B669); B669's trail byte is not '='.
            var text = new byte[] { }.Concat(Encoding.ASCII.GetBytes("[GENERAL]\r\nNAME=")).Concat(new byte[] { 0xA6, 0xF3, 0xB6, 0x69 })
                .Concat(Encoding.ASCII.GetBytes("\r\nSTR = 87\r\nSKILL=3, 501\r\nSKILL=1, 502\r\n[GENERAL]\r\nNAME=X\r\n")).ToArray();
            var doc = IniDoc.Parse(text);
            var gens = doc.All("GENERAL").ToList();
            Assert.AreEqual(2, gens.Count);
            CollectionAssert.AreEqual(new byte[] { 0xA6, 0xF3, 0xB6, 0x69 }, gens[0].GetBytes("NAME"));
            Assert.AreEqual(87, gens[0].GetInt("STR"));
            Assert.AreEqual(2, gens[0].GetAll("SKILL").Count());
            CollectionAssert.AreEqual(new[] { 3, 501 }, gens[0].GetInts("SKILL"));
        }

        [Test]
        public void Tga_555ToRgb565()
        {
            var d = new byte[18 + 4];
            d[2] = 2; d[12] = 2; d[14] = 1; d[16] = 16; d[17] = 0x20;   // 2x1, top-down
            d[18] = 0x00; d[19] = 0x7C;   // 555 pure red
            d[20] = 0x1F; d[21] = 0x00;   // 555 pure blue
            var fb = Media.DecodeTga(d);
            Assert.AreEqual(0xF800, fb.Pixels[0]);
            Assert.AreEqual(0x001F, fb.Pixels[1]);
        }

        // --- real data: run when the PAK is available --------------------------------------------

        static PakArchive OpenPak()
        {
            var path = GameData.LocatePak(out var root);
            if (path == null) Assert.Ignore("Sango2.PAK not found (set SANGO2_DIR); skipping real-data test");
            return new PakArchive(path);
        }

        [Test]
        public void Pak_DirectoryMatchesKnownLayout()
        {
            using (var pak = OpenPak())
            {
                Assert.AreEqual(11110, pak.Count);
                Assert.IsTrue(pak.Contains("SANGO.INI"));
                Assert.IsTrue(pak.Contains(@"shape\face\face001.shp"), "lookups are case-insensitive");
                Assert.AreEqual(10969, pak.Entries.Count(e => e.Name.EndsWith(".SHP", System.StringComparison.OrdinalIgnoreCase)));
            }
        }

        [Test]
        public void Pak_EverySpriteDecodes()
        {
            using (var pak = OpenPak())
            {
                var fb = new FrameBuffer(640, 480);
                int n = 0;
                foreach (var e in pak.Entries.Where(e => e.Name.EndsWith(".SHP", System.StringComparison.OrdinalIgnoreCase)))
                {
                    var shp = new Shp(pak.Read(e.Name));
                    Assert.That(shp.Width, Is.InRange(0, 2048), e.Name);
                    Assert.That(shp.Height, Is.InRange(0, 4096), e.Name);
                    shp.Blit(fb, 0, 0);
                    n++;
                }
                Assert.AreEqual(10969, n);
            }
        }

        [Test]
        public void Font_KnownGlyphsResolve()
        {
            using (var pak = OpenPak())
            {
                var f = Big5Font.Load(pak, 20);
                // Big5: 中 A4A4, 國 B0EA, 劉 BC42, 備 B3C6
                foreach (var (a, b) in new[] { (0xA4, 0xA4), (0xB0, 0xEA), (0xBC, 0x42), (0xB3, 0xC6) })
                    Assert.Greater(f.GlyphOf((byte)a, (byte)b), 0, $"{a:X2}{b:X2}");
                var fb = new FrameBuffer(40, 20);
                f.Draw(fb, new byte[] { 0xA4, 0xA4 }, 0, 0, 0xFFFF);
                Assert.Greater(fb.Pixels.Count(p => p == 0xFFFF), 10, "中 must set some pixels");
                var one = new FrameBuffer(40, 20);
                f.Draw(one, new byte[] { 0xA4, 0x40 }, 0, 0, 0xFFFF);
                Assert.Greater(one.Pixels.Count(p => p == 0xFFFF), 5, "一 (A440) is glyph 0 and must draw");
            }
        }

        [Test]
        public void Ini_ScenarioCounts()
        {
            using (var pak = OpenPak())
            {
                var times1 = IniDoc.Parse(pak.Read("TIMES1.INI"));
                Assert.Greater(times1.All("GENERAL").Count(), 300);
                Assert.IsNotNull(times1.First("CITY01"));
                var magic = IniDoc.Parse(pak.Read("MAGIC.INI"));
                Assert.AreEqual(110, magic.All("MAGIC").Count());
                var sango = IniDoc.Parse(pak.Read("SANGO.INI"));
                Assert.AreEqual(77, sango.All("ITEM").Count());
            }
        }
    }
}
