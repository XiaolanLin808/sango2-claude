using NUnit.Framework;
using Sango2.Game;
using Sango2.Game.Battle;
using Sango2.Game.Battle.Engine;
using Sango2.Game.Engine;
using Sango2.Game.Model;

namespace Sango2.Tests
{
    /// <summary>Battle commands (SPEC_BATTLE Part 5 CMD).</summary>
    public class CommandTests
    {
        [SetUp]
        public void Reset()
        {
            Grid.Clear();
            Battlefield.Side0.Reset(); Battlefield.Side1.Reset();
            Objects.Init();
            Battlefield.FrameCounter = () => 77;
            Battlefield.Side0.Alive = 10;
        }

        [Test]
        public void OrderTable_Row23SwapsHandlersAgainstLabels()
        {
            Assert.AreEqual(0, BattleCommand.OrderCode(0, 0), "row 0 slot 0 = 0x4449A9");
            Assert.AreEqual(15, BattleCommand.OrderCode(23, 0), "row 23 slot 0 runs 伏軍攻擊 0x44501B");
            Assert.AreEqual(0, BattleCommand.OrderCode(23, 1));
            Assert.AreEqual(12, BattleCommand.OrderCode(9, 1), "row 9 前軍後退 keeps +0x64");
            for (int r = 0; r < 33; r++)
            {
                Assert.AreEqual(4, BattleCommand.OrderCode(r, 4), "slot 4 always 全軍待機");
                Assert.AreEqual(5, BattleCommand.OrderCode(r, 5), "slot 5 always 全軍突擊");
            }
        }

        [Test]
        public void OrderEnable_ChargeAndProtectBlockAOrders()
        {
            var s = Battlefield.Side0;
            Assert.IsTrue(BattleCommand.OrderEnabled(0, s));
            s.Cmd = SideCmd.Protect;
            Assert.IsFalse(BattleCommand.OrderEnabled(0, s), "EnA off while protecting");
            Assert.IsTrue(BattleCommand.OrderEnabled(5, s), "全軍突擊 is EnB");
            s.Cmd = SideCmd.AllOut;
            Assert.IsFalse(BattleCommand.OrderEnabled(5, s));
            s.Cmd = 0; s.Alive = 0;
            Assert.IsFalse(BattleCommand.OrderEnabled(6, s), "no soldiers left");
        }

        [Test]
        public void Orders_WriteTheGroupSlots()
        {
            var s = Battlefield.Side0; s.Advance64 = 1;
            BattleCommand.OrderExecute(11, s);
            Assert.AreEqual((6, 6, 6, 0), (s.Orders[1], s.Orders[3], s.Orders[4], s.Advance64));
            BattleCommand.OrderExecute(4, s);
            Assert.AreEqual(0, s.Orders[1]);
            s.Orders[0] = 5;
            BattleCommand.Charge(s);
            Assert.AreEqual(5, s.Orders[0], "the general keeps its order");
            for (int g = 1; g < 8; g++) Assert.AreEqual(7, s.Orders[g]);
            Assert.AreEqual(SideCmd.AllOut, s.Cmd & SideCmd.AllOut);
            Assert.AreEqual(77, s.AllOutTime);
        }

        [Test]
        public void GeneralBack_TogglesAndSortieClearsIt()
        {
            var s = Battlefield.Side0;
            BattleCommand.ToggleGeneralBack(s);
            Assert.AreEqual((2, SideCmd.HoldBack), (s.Orders[0], s.Cmd & SideCmd.HoldBack));
            BattleCommand.Sortie(s);
            Assert.AreEqual((1, 0u, SideCmd.Sortie), (s.Orders[0], s.Cmd & SideCmd.HoldBack, s.Cmd & SideCmd.Sortie));
        }

        [Test]
        public void Sortie_DisabledByAWaitingSoldierInFront()
        {
            var s = Battlefield.Side0; s.X = 40; s.Y = 6;
            Assert.IsTrue(BattleCommand.CanSortie(s));
            var u = s.Units[0]; u.Side = s; u.Order = 0; Grid.SetCell(39, 6, u);
            Assert.IsFalse(BattleCommand.CanSortie(s));
            u.Order = 1;
            Assert.IsTrue(BattleCommand.CanSortie(s));
            s.Caps = SideCap.NoRetreat;
            Assert.IsFalse(BattleCommand.CanWithdraw(s));
        }

        [Test]
        public void PadName_SpacesTwoAndThreeCharacterNames()
        {
            Assert.AreEqual(new byte[] { 0x20, 1, 2, 0x20, 0x20, 3, 4 }, BattleCommand.PadName(new byte[] { 1, 2, 3, 4, 0 }));
            Assert.AreEqual(new byte[] { 0x20, 1, 2, 3, 4, 5, 6 }, BattleCommand.PadName(new byte[] { 1, 2, 3, 4, 5, 6 }));
            Assert.AreEqual(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }, BattleCommand.PadName(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }));
        }

        [Test]
        public void Tint_GreyLevel16IsIdentityAndDarkerBelow()
        {
            BattleView.SetTint(180, 180, 180);   // TintGrey(16): 16·180/16
            var s = new Sango2.Data.Shp(TestShp(0xFFFF));
            var t = BattleView.Tinted(s);
            Assert.AreNotSame(s, t);
            Assert.AreEqual(0xFFFF, Pixel(t));
            BattleView.SetTint(90, 90, 90);      // pct 50
            Assert.AreEqual(((0x7F & 0xF8) << 8) | ((0x7F & 0xFC) << 3) | (0x7F >> 3), Pixel(BattleView.Tinted(s)));
            BattleView.ClearTint();
            Assert.AreSame(s, BattleView.Tinted(s));
        }

        static byte[] TestShp(ushort c)
        {
            var d = new byte[0x24 + 4 + 4 + 2 + 2];
            d[0] = (byte)'T'; d[1] = (byte)'L'; d[2] = (byte)'H'; d[3] = (byte)'S'; d[8] = 2;
            d[0x14] = 1; d[0x18] = 1;
            d[0x24] = 0x28;
            d[0x2A] = 1; d[0x2C] = (byte)c; d[0x2D] = (byte)(c >> 8);
            d[0x2E] = 0xFF; d[0x2F] = 0xFF;
            return d;
        }

        static int Pixel(Sango2.Data.Shp s)
        {
            var fb = new Sango2.Data.FrameBuffer(4, 4);
            s.Blit(fb, 0, 0);
            return fb.Pixels[0];
        }
    }
}
