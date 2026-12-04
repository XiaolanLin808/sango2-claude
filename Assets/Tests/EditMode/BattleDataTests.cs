using NUnit.Framework;
using Sango2.Game;
using Sango2.Game.Battle.Engine;
using Sango2.Game.Engine;
using Sango2.Game.Model;

namespace Sango2.Tests
{
    /// <summary>Battle data layer (SPEC_BATTLE Part 2 OBJ1): grid, influence, orders, scans, CastMagic.</summary>
    public class BattleDataTests
    {
        static SideRec S0 => Battlefield.Side0;
        static SideRec S1 => Battlefield.Side1;

        [SetUp]
        public void Reset()
        {
            Grid.Clear();
            S0.Reset(); S1.Reset();
        }

        static Unit Put(SideRec s, int i, int cx, int cy, uint force = 1)
        {
            var u = s.Units[i];
            u.Side = s; u.X = cx; u.Y = cy; u.ForceBit = force; u.Flags = UF.PoolA;
            if (i >= s.Used) s.Used = i + 1;
            s.Alive++;
            Grid.SetCell(cx, cy, u);
            return u;
        }

        [Test]
        public void Influence_StampsKernelPerSideAndRemovesExactly()
        {
            Put(S0, 0, 3, 3);
            Assert.AreEqual(7, Grid.Influence(0, 3, 3));
            Assert.AreEqual(1, Grid.Influence(0, 0, 0));
            Assert.AreEqual(4, Grid.Influence(0, 3, 0));
            Assert.AreEqual(0, Grid.Influence(0, 7, 3), "outside the 7×7 kernel");
            Assert.AreEqual(0, Grid.Influence(1, 3, 3), "Side0 lives in the high half only");

            var b = Put(S1, 0, 4, 3);
            Assert.AreEqual(7, Grid.Influence(1, 4, 3));
            Assert.AreEqual(6, Grid.Influence(0, 4, 3));
            Assert.AreEqual(6, Grid.Influence(1, 3, 3));

            Grid.SetCell(4, 3, null);
            Assert.AreEqual(0, Grid.Influence(1, 4, 3));
            Assert.AreEqual(7, Grid.Influence(0, 3, 3));
            Grid.SetCell(3, 3, null);
            for (int y = 0; y < Grid.H; y++)
                for (int x = 0; x < Grid.W; x++)
                    Assert.AreEqual(0, Grid.Influence(0, x, y) | Grid.Influence(1, x, y));
            Assert.IsNull(Grid.CellUnit(4, 3));
            Assert.AreSame(b, b.Side.Units[0]);
        }

        [Test]
        public void Grid_BoundsAndCellConversion()
        {
            Assert.IsTrue(Grid.InGrid(70, 13));
            Assert.IsFalse(Grid.InGrid(71, 0));
            Assert.IsFalse(Grid.InGrid(0, 14));
            Assert.IsFalse(Grid.InGrid(-1, 0));
            Grid.CellToPixel(2, 1, out int px, out int py);
            Assert.AreEqual((2 * 96 + 48, 72 + 36), (px, py));
            Assert.AreEqual(1, Grid.ToCellX(191));
            Assert.AreEqual(2, Grid.ToCellX(192));
        }

        [Test]
        public void RectQueries_CountAndKthInRowMajorOrder()
        {
            var a = Put(S0, 0, 5, 2);
            var b = Put(S0, 1, 2, 3);
            Put(S1, 0, 3, 2);
            var c = Put(S0, 2, 4, 2);
            Assert.AreEqual(3, Grid.CountInRect(S0, 6, 4, 1, 1), "corners are normalised");
            Assert.AreSame(c, Grid.FindInRect(S0, 1, 1, 6, 4, 0));
            Assert.AreSame(a, Grid.FindInRect(S0, 1, 1, 6, 4, 1));
            Assert.AreSame(b, Grid.FindInRect(S0, 1, 1, 6, 4, 2));
            Assert.IsNull(Grid.FindInRect(S0, 1, 1, 6, 4, 3));
            Assert.AreEqual(1, Grid.CountInRect(S1, 0, 0, 70, 13));
        }

        [Test]
        public void ScanRow_FindsEnemyInRangeAndAllyBlocks()
        {
            var archer = Put(S0, 0, 10, 5, 1u << 3);     // 弓: range 99
            Put(S1, 0, 20, 5);
            Assert.AreEqual(10, Battlefield.ScanRow(archer, 1));
            Assert.AreEqual(0, Battlefield.ScanRow(archer, -1));
            Put(S0, 1, 15, 5);                            // ally in between
            Assert.AreEqual(0, Battlefield.ScanRow(archer, 1));

            var swords = Put(S0, 2, 30, 6);               // 刀: range 1
            Put(S1, 1, 32, 6);
            Assert.AreEqual(0, Battlefield.ScanRow(swords, 1), "enemy two cells away is out of range");
            Put(S1, 2, 29, 6);
            Assert.AreEqual(-1, Battlefield.ScanRow(swords, -1));
        }

        [Test]
        public void AttackRange_UsesPoolBColumnAndGeneralIsOne()
        {
            var u = Put(S0, 0, 1, 1, 1u << 5);            // 飛: 16 / 24
            Assert.AreEqual(16, Battlefield.AttackRange(u));
            u.Flags = UF.PoolB;
            Assert.AreEqual(24, Battlefield.AttackRange(u));
            S0.Flags = UF.General; S0.ForceBit = 1u << 5;
            Assert.AreEqual(1, Battlefield.AttackRange(S0));
        }

        [Test]
        public void SetGroupOrder_SelectorsAndSync()
        {
            Battlefield.SetGroupOrder(S0, 0x101, 9);
            CollectionAssert.AreEqual(new[] { 0, 9, 9, 9, 9, 9, 9, 9 }, S0.Orders);
            Battlefield.SetGroupOrder(S0, 3, 2);
            Assert.AreEqual(2, S0.Orders[3]);
            Battlefield.SetGroupOrder(S0, 0x100, 8);
            CollectionAssert.AreEqual(new[] { 8, 8, 8, 8, 8, 8, 8, 8 }, S0.Orders);
            Battlefield.SetGroupOrder(S0, 12, 1);
            CollectionAssert.AreEqual(new[] { 1, 1, 1, 1, 1, 1, 1, 1 }, S0.Orders);
            var u = Put(S0, 0, 0, 0); u.Group = 4; S0.Orders[4] = 7;
            Battlefield.SyncUnitOrder(u);
            Assert.AreEqual(7, u.Order);
            Assert.IsTrue(Battlefield.OrderDiffers(u, 8));
        }

        [Test]
        public void CastMagic_PaysMpAndGaugeWithOptionalPercent()
        {
            var db = new GameDb();
            db.Magic[5] = new MagicDef { Id = 5, MP = 12, Power = 37, Attack = 80, Script = 0 };
            var old = Session.Db; Session.Db = db;
            try
            {
                var g = new General { MP = 30 };
                S0.Gen = g; S0.Gauge = SideRec.GaugeFull;
                Battlefield.CastMagic(S0, g, 5);
                Assert.AreEqual(18, g.MP);
                Assert.AreEqual(120000 - 37 * 120000 / 100, S0.Gauge);

                S0.Gauge = SideRec.GaugeFull; S0.Caps = SideCap.CostPct; S0.Val88 = 66;
                Battlefield.CastMagic(S0, g, 5);
                Assert.AreEqual(6, g.MP);
                Assert.AreEqual(120000 - 44400 * 66 / 100, S0.Gauge);

                Battlefield.CastMagic(S0, g, 5);
                Assert.AreEqual(0, g.MP, "MP floors at 0");
                Assert.AreEqual(80, Sango2.Game.Script.Vm.G[4].I);
            }
            finally { Session.Db = old; }
        }

        [Test]
        public void CanAutoSkill_NeedsExactlyFullGaugeAndNoBlocks()
        {
            Battlefield.ScriptBusy = 0; Battlefield.FirstTick = 0;
            S0.Gauge = SideRec.GaugeFull;
            Assert.IsTrue(Battlefield.CanAutoSkill(S0));
            S0.Gauge = SideRec.GaugeFull - 1;
            Assert.IsFalse(Battlefield.CanAutoSkill(S0));
            S0.Gauge = SideRec.GaugeFull; S0.Cmd = SideCmd.HoldBack;
            Assert.IsFalse(Battlefield.CanAutoSkill(S0));
            S0.Cmd = 0; Battlefield.FirstTick = 1;
            Assert.IsFalse(Battlefield.CanAutoSkill(S0));
            Battlefield.FirstTick = 0;
        }

        [Test]
        public void ActionTimer_RetreatingGeneralSlowedByFasterEnemy()
        {
            S0.Gen = new General { Speed = 3 }; S1.Gen = new General { Speed = 8 };
            S0.Flags = UF.General | UF.Retreat; S0.ActionT = 1;
            Assert.IsTrue(Battlefield.ActionTimer(S0));
            Assert.AreEqual(0x2E + (8 - 3) * 2, S0.ActionT);
            var u = Put(S0, 0, 0, 0); u.ActionT = 2;
            Assert.IsFalse(Battlefield.ActionTimer(u));
            Assert.IsTrue(Battlefield.ActionTimer(u));
            Assert.AreEqual(0x28, u.ActionT);
        }

        [Test]
        public void DensestUnit_PicksFirstMaximumOfOwnInfluence()
        {
            Objects.Init();
            var a = Put(S0, 0, 10, 5); var b = Put(S0, 1, 11, 5); var c = Put(S0, 2, 30, 5);
            foreach (var u in new[] { a, b, c }) u.Link(MakeObj());
            Assert.AreEqual(a.Obj.Id, Battlefield.DensestUnit(0), "a and b tie at 7+6; the first wins");
            a.Flags |= UF.Dead;
            Assert.AreEqual(b.Obj.Id, Battlefield.DensestUnit(0));
            Assert.AreEqual(0, Battlefield.DensestUnit(1));
        }

        static Obj MakeObj()
        {
            if (!Objects.Defs.ContainsKey(9999))
            {
                var d = new ObjDef { Name = "test" };
                d.Lists["WAIT"] = new Frame { Duration = 1 };
                Objects.Defs[9999] = d;
            }
            return Objects.Create(0, 0, 0, 0, 9999);
        }
    }
}
