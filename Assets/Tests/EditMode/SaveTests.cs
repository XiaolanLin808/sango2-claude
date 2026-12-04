using System.IO;
using NUnit.Framework;
using Sango2.Boot;
using Sango2.Data;
using Sango2.Game;
using Sango2.Game.Model;

namespace Sango2.Tests
{
    /// <summary>Save / load (SPEC_WARPREP_SAVE_END 3.C).</summary>
    public class SaveTests
    {
        string _dir;

        [SetUp] public void SetUp() { _dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sango2-save-" + System.Guid.NewGuid().ToString("N")); }
        [TearDown] public void TearDown() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

        static PakArchive OpenPak()
        {
            var path = GameData.LocatePak(out _);
            if (path == null) Assert.Ignore("Sango2.PAK not found (set SANGO2_DIR); skipping real-data test");
            return new PakArchive(path);
        }

        static Scenario Load(PakArchive pak, int times)
        {
            var db = GameDb.Load(SangoIni.Parse(pak.Read("SANGO.INI")), SangoIni.Parse(pak.Read("MAGIC.INI")));
            return Scenario.Load(db, SangoIni.Parse(pak.Read($"TIMES{times}.INI")));
        }

        [Test]
        public void SaveLoadSave_IsByteIdentical()
        {
            using (var pak = OpenPak())
            {
                var sc = Load(pak, 2);
                var st = new GameState { Sc = sc, Player = sc.Kings[1], Bandit = sc.Kings[0], AutonomyUsed = true };
                sc.Year += 3; sc.YearTimer = 1234;
                sc.Cities[5].Money = 98765; sc.Cities[5].Autonomy = 4;
                var g = sc.Generals[10]; g.Exp = 4321; g.Flags |= 1;
                st.Player.Store[12] = 7;
                var c = st.Player.Cities[0];
                var t = TroopOps.CreateInCity(sc, st.Player.Generals[0], c);
                Assert.IsNotNull(t);
                t.X = 400; t.Y = 300; t.Money = 555;
                sc.Db.Items[20].Owned = 1;
                Rng.A = 0xDEADBEEF; Rng.B = 0x12345;

                SaveGame.Save(_dir, 0, st, 2);
                Assert.AreEqual(2, SaveGame.TimesOf(_dir, 0));

                var sc2 = Load(pak, 2);
                var st2 = new GameState { Sc = sc2 };
                Rng.Reset();
                Assert.IsTrue(SaveGame.Load(_dir, 0, st2));
                Assert.AreEqual((0xDEADBEEFu, 0x12345u), (Rng.A, Rng.B));
                Assert.AreSame(sc2.Kings[1], st2.Player);
                Assert.AreEqual(98765, sc2.Cities[5].Money);
                Assert.AreEqual(1, sc2.Troops.Count);
                Assert.AreSame(sc2.Troops[0], sc2.Kings[1].Troops[0]);

                SaveGame.Save(_dir, 1, st2, 2);
                CollectionAssert.AreEqual(File.ReadAllBytes(SaveGame.PathOf(_dir, 0)), File.ReadAllBytes(SaveGame.PathOf(_dir, 1)));
            }
        }

        [Test]
        public void Scan_LabelsValidAndEmptySlots()
        {
            using (var pak = OpenPak())
            {
                var sc = Load(pak, 1);
                var st = new GameState { Sc = sc, Player = sc.Kings[1] };
                SaveGame.Save(_dir, 3, st, 1);
                var s = SaveGame.Scan(_dir);
                Assert.IsTrue(s[3].valid);
                Assert.IsFalse(s[0].valid);
                Assert.AreEqual(SaveGame.EmptyLabel, s[0].label);
                var desc = SaveGame.Description(st);
                Assert.AreEqual(7 + desc.Length, s[3].label.Length);
                Assert.AreEqual(0x20, s[3].label[6]);
            }
        }

        [Test]
        public void Load_RejectsAnotherScenario()
        {
            using (var pak = OpenPak())
            {
                var sc = Load(pak, 1);
                SaveGame.Save(_dir, 0, new GameState { Sc = sc, Player = sc.Kings[1] }, 1);
                var other = Load(pak, 5);
                if (other.Generals.Count == sc.Generals.Count && other.Kings.Count == sc.Kings.Count) Assert.Ignore("same pool sizes");
                Assert.IsFalse(SaveGame.Load(_dir, 0, new GameState { Sc = other }));
            }
        }
    }
}
