using NUnit.Framework;
using Sango2.Game;
using Sango2.Game.Model;

namespace Sango2.Tests
{
    /// <summary>Domestic rules (SPEC_COMMANDS D1.10, D2.5–D2.10).</summary>
    public class DomesticTests
    {
        GameDb _old; GameDb _db;
        GameState _oldSt;

        [SetUp]
        public void SetUp()
        {
            _old = Session.Db; _db = new GameDb(); Session.Db = _db;
            _oldSt = Session.State; Session.State = new GameState { Sc = new Scenario(_db), Player = new King() };
            Rng.Reset();
        }

        [TearDown]
        public void TearDown() { Session.Db = _old; Session.State = _oldSt; }

        [Test]
        public void DevelopPopulation_FollowsD29()
        {
            var gov = new General { Int = 85 };
            var c = new City { Governor = gov, Population = 100000 };
            var g = new General { Int = 70 };
            Rng.Reset(); int r = Rng.Rand(3000);
            int inc = r + 70 * 1000 / 10; inc += inc * (85 - 70) * 2 / 300;
            Rng.Reset();
            Assert.AreEqual(inc, Domestic.DevelopPopulation(c, g));
            Assert.AreEqual(100000 + inc, c.Population);
            Assert.AreEqual(System.Math.Min(c.Population / 2500 + 110, 600), c.Limit82);
            c.Flags = 2;
            Assert.AreEqual(0, Domestic.DevelopPopulation(c, g), "passes cannot grow");
        }

        [Test]
        public void DevelopDefense_CapsAt999AndCanShrinkWithADullGovernor()
        {
            var c = new City { Governor = new General { Int = 10 }, Defense = 995 };
            var g = new General { Str = 100 };
            Rng.Reset(); int r = Rng.Rand(12);
            int inc = r + 40; inc += inc * (10 - 70) * 2 / 300;
            Rng.Reset();
            Assert.AreEqual(inc, Domestic.DevelopDefense(c, g));
            Assert.AreEqual(System.Math.Min(995 + inc, 999) == 999 && 995 + inc > 998 ? 999 : 995 + inc, c.Defense);
            c.Defense = 999;
            Assert.AreEqual(0, Domestic.DevelopDefense(c, g));
        }

        [Test]
        public void PickItem_SkipsOwnedOnlyOneAndOutOfLevelRange()
        {
            for (int i = 0; i < 128; i++) _db.Items[i].Rate = 0;
            _db.Items[5].Rate = 100; _db.Items[5].Flags = ItemDef.OnlyOne; _db.Items[5].Owned = 1;
            _db.Items[6].Rate = 200; _db.Items[6].SearchType = 1; _db.Items[6].Level = 20;   // gen level 5: out of ±4
            _db.Items[7].Rate = 50;
            var g = new General { Level = 5 };
            for (int n = 0; n < 20; n++) Assert.AreEqual(7, Domestic.PickItem(g));
            Assert.AreEqual(1, _db.Items[7].Owned, "the found item is marked owned");
        }

        [Test]
        public void PickItem_NeverFindsIdsWithoutAnItemSection()
        {
            // only ids 3 and 9 are "defined" (Rate as the [ITEM] loader sets it); the rest keep the table's zeros
            _db.Items[3].Rate = 100; _db.Items[9].Rate = 100;
            var g = new General { Level = 5 };
            for (int n = 0; n < 200; n++) { int id = Domestic.PickItem(g); Assert.IsTrue(id == 3 || id == 9, $"picked {id}"); }
        }

        [Test]
        public void UseItem_SwapsTheWeaponThroughTheStore()
        {
            var k = new King();
            var g = new General { Level = 10, Str = 50, King = k, HP = 10, MaxHP = 10, MP = 10, MaxMP = 10 };
            _db.Items[20].Flags = ItemDef.Weapon; _db.Items[20].Str = 5;
            _db.Items[21].Flags = ItemDef.Weapon; _db.Items[21].Str = 9;
            k.Store[20] = 1; k.Store[21] = 1;
            Domestic.UseItem(k, g, 20);
            Assert.AreEqual((20, 55, 0), ((int)g.Weapon, (int)g.Str, (int)k.Store[20]));
            Domestic.UseItem(k, g, 21);
            Assert.AreEqual((21, 59, 1, 0), ((int)g.Weapon, (int)g.Str, (int)k.Store[20], (int)k.Store[21]));
        }

        [Test]
        public void UseItem_TakeOffReturnsTheThing()
        {
            var k = new King();
            var g = new General { Level = 10, King = k, HP = 10, MaxHP = 10, MP = 10, MaxMP = 10 };
            _db.Items[30].Flags = ItemDef.ThingCat; _db.Items[30].Spirit = 10;
            k.Store[30] = 1;
            Domestic.UseItem(k, g, 30);
            Assert.AreEqual((30, 10), ((int)g.Thing, (int)g.Spirit));
            Domestic.UseItem(k, g, 0);
            Assert.AreEqual((0, 0, 1), ((int)g.Thing, (int)g.Spirit, (int)k.Store[30]));
        }

        [Test]
        public void CanEquip_RejectsLoyaltyItemsForTheRuler()
        {
            var k = new King(); var g = new General { Level = 10, King = k }; k.Ruler = g;
            _db.Items[40].Loyal = 5;
            Assert.IsFalse(Domestic.CanEquip(g, 40));
            k.Ruler = new General();
            Assert.IsTrue(Domestic.CanEquip(g, 40));
            Assert.IsFalse(Domestic.CanEquip(g, 0x80));
        }

        [Test]
        public void StoreCountsCapAt99()
        {
            var k = new King(); k.Store[3] = 99;
            Domestic.StoreInc(k, 3); Assert.AreEqual(99, k.Store[3]);
            Domestic.StoreDec(k, 0); Domestic.StoreInc(k, 0); Assert.AreEqual(0, k.Store[0]);
        }

        [Test]
        public void Autonomy_WithoutCitiesOnlyReports()
        {
            var k = new King { Ruler = new General() };
            byte[] said = null;
            Domestic.Message = (g, t) => said = t;
            Domestic.Autonomy(k);
            Assert.AreEqual(Domestic.NoAutonomy, said);
        }

        [Test]
        public void Autonomy_MarksEveryMemberActed()
        {
            var k = new King { Ruler = new General() };
            var c = new City { Autonomy = 2, Governor = new General { Int = 70 }, Population = 50000, Owner = k };
            k.Cities.Add(c);
            var a = new General { Int = 50, Str = 50, City = c, King = k }; var b = new General { Flags = 1, City = c, King = k };
            c.Members.Add(a); c.Members.Add(b);
            Domestic.Message = (g, t) => { };
            int pop = c.Population;
            for (int i = 0; i < 1; i++) Domestic.Autonomy(k);
            Assert.AreEqual(1u, a.Flags & 1); Assert.AreEqual(1u, b.Flags & 1);
        }
    }
}
