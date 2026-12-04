using System.Linq;
using NUnit.Framework;
using Sango2.Boot;
using Sango2.Data;
using Sango2.Game.Model;

namespace Sango2.Tests
{
    /// <summary>
    /// Loads the five shipped scenarios with the ported loader and checks counts (computed independently from
    /// the INI text) and the link invariants the original maintains. Skipped when Sango2.PAK is not available.
    /// </summary>
    public class ScenarioTests
    {
        static PakArchive OpenPak()
        {
            var path = GameData.LocatePak(out _);
            if (path == null) Assert.Ignore("Sango2.PAK not found (set SANGO2_DIR); skipping real-data test");
            return new PakArchive(path);
        }

        static (Scenario sc, GameDb db) Load(PakArchive pak, int times)
        {
            var db = GameDb.Load(SangoIni.Parse(pak.Read("SANGO.INI")), SangoIni.Parse(pak.Read("MAGIC.INI")));
            var sc = Scenario.Load(db, SangoIni.Parse(pak.Read($"TIMES{times}.INI")));
            return (sc, db);
        }

        [Test]
        public void Ini_ParsesLikeTheOriginal()
        {
            var text = "[A]\r\nKey = value  ; comment\r\nEmpty=\r\n// c\r\nK2=x//y\r\n\tTab\t=\t5\r\n[B] \r\nk=1\r\nk=2\r\n";
            var ini = SangoIni.Parse(System.Text.Encoding.ASCII.GetBytes(text));
            Assert.AreEqual("value", ini.First("A").GetAscii("key"));
            Assert.AreEqual("", ini.First("A").GetAscii("Empty"));              // present but empty
            Assert.AreEqual(7, ini.First("A").GetInt("Empty", 7) == 0 ? 7 : -1); // empty value reads as 0, not the default
            Assert.AreEqual("x", ini.First("A").GetAscii("K2"));
            Assert.AreEqual(5, ini.First("A").GetInt("Tab", 0));
            Assert.IsNull(ini.First("A").Get("Missing"));
            Assert.AreEqual(2, ini.First("b").GetInt("K", 0, 2));
        }

        [TestCase(1, 15, 401, 79, 63)]
        [TestCase(2, 19, 401, 114, 75)]
        [TestCase(3, 9, 401, 154, 57)]
        [TestCase(4, 9, 401, 179, 52)]
        [TestCase(5, 6, 401, 192, 46)]
        public void Scenario_LoadsWithConsistentLinks(int times, int kings, int generals, int employedMax, int freeMin)
        {
            using (var pak = OpenPak())
            {
                var (sc, _) = Load(pak, times);
                Assert.AreEqual(kings, sc.Kings.Count, "kings");
                Assert.AreEqual(60, sc.Cities.Count, "cities");
                Assert.AreEqual(116, sc.Paths.Count, "paths");
                Assert.AreEqual(generals, sc.Generals.Count, "generals");

                // Status values the INI text gives; the loader may only demote 登 to 野/未, never promote.
                int employed = sc.Generals.Count(g => g.Status == GenStatus.Employed);
                Assert.LessOrEqual(employed, employedMax);
                Assert.Greater(employed, 0);

                foreach (var k in sc.Kings)
                {
                    Assert.IsNotNull(k.Ruler, "every king has a same-named ruler general");
                    // The last king of every scenario owns no city and its ruler has not appeared (status 未).
                    if (k.Cities.Count > 0) Assert.IsTrue(Rules.IsRuler(k.Ruler), $"king {k.Slot} ({k.Cities.Count} cities): ruler status {k.Ruler.Status:X}, king slot {k.Ruler.King?.Slot}, city {k.Ruler.City?.Id}, city owner {k.Ruler.City?.Owner?.Slot}");
                    foreach (var c in k.Cities) Assert.AreSame(k, c.Owner);
                    foreach (var g in k.Generals) Assert.AreSame(k, g.King);
                }
                foreach (var c in sc.Cities)
                {
                    foreach (var g in c.Members)
                    {
                        Assert.AreSame(c, g.City);
                        Assert.AreSame(c.Owner, g.King, "a member's king is the city's owner");
                        Assert.That(g.Status == GenStatus.Employed || g.Status == GenStatus.Captive);
                    }
                    foreach (var g in c.FreeGenerals) { Assert.AreSame(c, g.City); Assert.AreEqual(GenStatus.Free, g.Status); }
                    Assert.That(c.Capacity >= 5 && c.Capacity <= 15);
                    Assert.That(c.Paths.Count(p => p != null) >= 1, "every city is on the road network");
                }
                foreach (var g in sc.Generals)
                {
                    if (g.Status == GenStatus.Employed) Assert.IsNotNull(g.City);
                    if (g.Status == GenStatus.NotYet) Assert.IsNull(g.City);
                    Assert.AreEqual(g.MaxHP >= g.HP, true);
                    Assert.AreEqual(90, g.Loyalty - Item(sc, g, i => i.Loyal), "loyalty starts at 90 (INI value ignored)");
                }
                // Every general who is not a ruler and is employed sits in exactly one city list.
                int members = sc.Cities.Sum(c => c.Members.Count);
                Assert.AreEqual(sc.Generals.Count(g => g.City != null && (g.Status == GenStatus.Employed || g.Status == GenStatus.Captive)), members);
                Assert.IsEmpty(sc.Log.Where(l => l.Contains("overflow") || l.Contains("more than 9")).ToList());
            }
        }

        static int Item(Scenario sc, General g, System.Func<ItemDef, int> f)
        {
            int s = 0;
            foreach (var id in new[] { g.Weapon, g.Horse, g.Thing }) if (id > 0) s += f(sc.Db.Items[id]);
            return s;
        }

        [Test]
        public void Big5Printf_FormatsKingInfoLines()
        {
            // 人口 %d人 → 人口 1234人 (Big5 trail bytes such as 0x64 'd' must not be read as a format char).
            var o = Sango2.Game.Big5Printf.Format(ExeStrings.KingInfo[4], 1234);
            CollectionAssert.AreEqual(new byte[] { 0xA4, 0x48, 0xA4, 0x66, 0x20, 0x31, 0x32, 0x33, 0x34, 0xA4, 0x48 }, o);
        }

        [Test]
        public void Scenario_EveryScenarioOffersSelectableRulers()
        {
            using (var pak = OpenPak())
                for (int t = 1; t <= 5; t++)
                {
                    var (sc, _) = Load(pak, t);
                    // The ruler list (0x438179) shows kings whose ruler rules them and whose Select is set.
                    int n = sc.Kings.Count(k => k.Ruler != null && k.Ruler.King == k && k.Select != 0);
                    Assert.Greater(n, 0, $"TIMES{t}");
                    Assert.Less(n, sc.Kings.Count, $"TIMES{t}: the bandit king is never selectable");
                }
        }

        [Test]
        public void YearEnd_AdvancesYearAndPaysIncomeAfterTheFirstPalace()
        {
            using (var pak = OpenPak())
            {
                var (sc, _) = Load(pak, 1);
                var st = new Sango2.Game.GameState { Sc = sc, Player = sc.Kings[1], YearEndPending = true, FirstPalace = true };
                int y0 = sc.Year;
                var money0 = sc.Cities.Select(c => c.Money).ToArray();
                Rng.Reset();
                YearEnd.Advance(st);
                Assert.AreEqual(y0 + 1, sc.Year, "the first palace already shows YEAR+1");
                Assert.IsFalse(st.YearEndPending);
                CollectionAssert.AreEqual(money0, sc.Cities.Select(c => c.Money).ToArray(), "no income in the first palace");
                YearEnd.Advance(st);
                Assert.AreEqual(y0 + 1, sc.Year, "nothing happens unless a year end is pending");

                st.FirstPalace = false; st.YearEndPending = true;
                YearEnd.Advance(st);
                for (int i = 0; i < sc.Cities.Count; i++)
                {
                    var c = sc.Cities[i];
                    int expect = c.Flags == 2 ? money0[i] : money0[i] + 2250 + c.Population * 75 / 10000;
                    Assert.AreEqual(expect, c.Money, $"city {c.Id}");
                }
                Assert.IsTrue(sc.Generals.All(g => (g.Flags & 1) == 0 || g.Status == GenStatus.Employed), "acted bits are cleared; only new employment sets them");
            }
        }

        [Test]
        public void Rng_MatchesTheSpecSequence()
        {
            // SPEC_AI §2 worked sequence from the exe's initial state (independent simulation of 0x450132's listing).
            Rng.Reset();
            Assert.AreEqual(0x4444440Bu, Rng.Next());
            Assert.AreEqual(0xC40D1A59u, Rng.Next());
            Assert.AreEqual(0xB8DA7548u, Rng.Next());
            Assert.AreEqual(0x64A8ACF2u, Rng.A);
            Assert.AreEqual(0x5431C856u, Rng.B);
            Assert.AreEqual(0, Rng.Rand(0));
            Assert.AreEqual(0x64A8ACF2u, Rng.A, "Rand(0) consumes no step");
        }

        [Test]
        public void Scenario_ReproducesDataQuirks()
        {
            using (var pak = OpenPak())
            {
                var (sc, db) = Load(pak, 1);
                // 盜賊 is the first general: its "Skill=01,02,03,04" line is read as SKILL occurrence 1 (lvl 1, id 2).
                var bandit = sc.Generals[0];
                Assert.AreEqual(1, bandit.SkillTable[0]);
                Assert.AreEqual(2, bandit.SkillTable[1]);
                Assert.AreEqual(1, bandit.SkillTable[2], "SKILL=1, 11 becomes the second entry");
                Assert.AreEqual(11, bandit.SkillTable[3]);
                // LOYAL matches the integer key Loyal=67, so no general has a loyal king.
                Assert.IsTrue(sc.Generals.All(g => g.LoyalKing == null));
                // Items and magic tables are populated.
                Assert.Greater(db.Items.Count(i => i.Name.Length > 0), 70);
                Assert.Greater(db.Magic.Count(m => m != null), 100);
                Assert.Greater(db.Wise.Count(w => w != null), 0);
                // Level formula (0x409EE0 / 0x409F73): ExpForLevel(0)=17, (1)=0, (2)=120; below 17 exp the level is -1.
                Assert.AreEqual(17, Rules.ExpForLevel(0));
                Assert.AreEqual(0, Rules.ExpForLevel(1));
                Assert.AreEqual(120, Rules.ExpForLevel(2));
                Assert.AreEqual(-1, Rules.LevelFromExp(16));
                Assert.AreEqual(1, Rules.LevelFromExp(17));
                Assert.AreEqual(2, Rules.LevelFromExp(120));
                Assert.IsTrue(sc.Generals.All(g => g.Level >= 1), "shipped BASEEXP values never give level -1");
            }
        }
    }
}
