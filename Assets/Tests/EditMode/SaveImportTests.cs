using NUnit.Framework;
using Sango2.Game.Model;

namespace Sango2.Tests
{
    /// <summary>The file rules of the save import (names and headers); the iOS picker itself is native.</summary>
    public class SaveImportTests
    {
        [TestCase("SANGO01.SAV", 0)]
        [TestCase("sango10.sav", 9)]
        [TestCase("SANGO11.SAV", -1)]
        [TestCase("SANGO00.SAV", -1)]
        [TestCase("backup.sav", -1)]
        [TestCase("SANGO1.SAV", -1)]
        public void SlotOfName(string name, int slot) => Assert.AreEqual(slot, SaveGame.SlotOfName(name));

        [Test]
        public void IsSave_RejectsShortAndForeignFiles()
        {
            Assert.IsFalse(SaveGame.IsSave(null));
            Assert.IsFalse(SaveGame.IsSave(new byte[10]));
            Assert.IsFalse(SaveGame.IsSave(new byte[0x300]), "no SSAV magic");
            var ok = new byte[0x300];
            System.BitConverter.GetBytes(0x56415353u).CopyTo(ok, 0);
            System.BitConverter.GetBytes(0x20000u).CopyTo(ok, 4);
            Assert.IsTrue(SaveGame.IsSave(ok));
        }
    }
}
