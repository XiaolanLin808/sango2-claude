using System.Collections.Generic;
using NUnit.Framework;
using Sango2.Game;
using Sango2.Game.Model;

namespace Sango2.Tests
{
    /// <summary>Info screens (SPEC_COMMANDS part E).</summary>
    public class InfoTests
    {
        [Test]
        public void ItemNameFmt_CentresInTenBytes()
        {
            Assert.AreEqual(new byte[] { 0x20, 0x20, 0x20, 0x20, 1, 2 }, InfoScreens.ItemNameFmt(new byte[] { 1, 2 }));
            Assert.AreEqual(new byte[] { 0x20, 0x20, 1, 2, 0x20, 0x20, 3, 4 }, InfoScreens.ItemNameFmt(new byte[] { 1, 2, 3, 4 }));
            Assert.AreEqual(new byte[] { 0x20, 1, 2, 3, 4, 5, 6, 7, 8 }, InfoScreens.ItemNameFmt(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }));
        }

        [Test]
        public void PrevNext_ClampsAndScrollsTheSourceList()
        {
            var gens = new List<General>();
            for (int i = 0; i < 12; i++) gens.Add(new General { Name = new byte[] { (byte)('A' + i) } });
            var l = new InfoScreens.GeneralList(null, _ => { }, () => gens);
            l.Gens = gens; l.Count = 12; l.VisibleRows = 10; l.Top = 0; l.Sel = 9;
            l.Step(1);
            Assert.AreEqual((10, 1), (l.Sel, l.Top));
            Assert.AreSame(gens[10], InfoScreens.Current);
            l.Step(1); l.Step(1);
            Assert.AreEqual((11, 2), (l.Sel, l.Top), "clamped at the last row");
            l.Sel = 2; l.Step(-1);
            Assert.AreEqual((1, 1), (l.Sel, l.Top));
            l.Sel = 0; l.Step(-1);
            Assert.AreEqual((0, 0), (l.Sel, l.Top));
        }
    }
}
