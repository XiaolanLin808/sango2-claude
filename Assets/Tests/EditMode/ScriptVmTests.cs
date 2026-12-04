using System;
using System.Collections.Generic;
using NUnit.Framework;
using Sango2.Boot;
using Sango2.Data;
using Sango2.Game.Script;

namespace Sango2.Tests
{
    /// <summary>The SmartScript VM (SPEC_SCRIPT_VM): synthetic bytecode, then the shipped SYSTEM.SO when present.</summary>
    public class ScriptVmTests
    {
        const int Rec = 0x3F0;   // an unregistered native id used as a recorder

        [SetUp]
        public void Reset()
        {
            Vm.KillAll();
            Array.Clear(Vm.Files, 0, Vm.Files.Length);
            Natives.Register();
        }

        /// <summary>Builds a .SO: header, code at 0x40, then the script and string tables.</summary>
        static byte[] BuildSo(List<int> code, (string name, int id, int nargs, int at)[] scripts, string[] strings)
        {
            var b = new List<byte>(new byte[0x40]);
            foreach (var w in code) b.AddRange(BitConverter.GetBytes(w));
            var nameOff = new int[scripts.Length];
            for (int i = 0; i < scripts.Length; i++) { nameOff[i] = b.Count; b.AddRange(System.Text.Encoding.ASCII.GetBytes(scripts[i].name)); b.Add(0); }
            var strOff = new int[strings.Length];
            for (int i = 0; i < strings.Length; i++) { strOff[i] = b.Count; b.AddRange(System.Text.Encoding.ASCII.GetBytes(strings[i])); b.Add(0); }
            while (b.Count % 4 != 0) b.Add(0);
            int tbl = b.Count;
            for (int i = 0; i < scripts.Length; i++)
            {
                b.AddRange(BitConverter.GetBytes(0x40 + scripts[i].at * 4)); b.AddRange(BitConverter.GetBytes(scripts[i].nargs));
                b.AddRange(BitConverter.GetBytes(nameOff[i])); b.AddRange(BitConverter.GetBytes(scripts[i].id));
            }
            int stbl = b.Count;
            foreach (var o in strOff) b.AddRange(BitConverter.GetBytes(o));
            var a = b.ToArray();
            BitConverter.GetBytes(tbl).CopyTo(a, 0x18); BitConverter.GetBytes(scripts.Length).CopyTo(a, 0x1C);
            BitConverter.GetBytes(stbl).CopyTo(a, 0x20); BitConverter.GetBytes(strings.Length).CopyTo(a, 0x24);
            BitConverter.GetBytes(4).CopyTo(a, 0x28);
            return a;
        }

        [Test]
        public void CallsReturnsWaitsAndSpawns()
        {
            var seen = new List<int>();
            Vm.Natives[Rec] = a => { seen.Add(a[0].I); return Val.Zero; };
            // Main(x) id 7:  L1 = Add(x, 5); Rec(L1); WAIT 2; SPAWN "Kid"(L1,0,0,0); Rec(-L1); RET 1
            // Add(a, b):     RETV a + b                      Kid(a1..a4) id 0: Rec(a1 * 2); RET 4
            var c = new List<int>();
            int main = c.Count;
            c.AddRange(new[] { 0x03, 1, 0x08, -2, 0x06, 5, 0x04, 0 /*patched*/, 0x0B, 1, 0x08, 1, 0x05, Rec, 1,
                               0x06, 2, 0x42, 0x07, 0, 0x08, 1, 0x06, 0, 0x06, 0, 0x06, 0, 0x47,
                               0x08, 1, 0x1A, 0x05, Rec, 1, 0x02, 1 });
            int add = c.Count;
            c[main + 7] = 0x40 + add * 4;
            c.AddRange(new[] { 0x08, -3, 0x08, -2, 0x0F, 0x01, 2 });
            int kid = c.Count;
            c.AddRange(new[] { 0x08, -5, 0x06, 2, 0x14, 0x05, Rec, 1, 0x02, 4 });
            Vm.Files[0] = SoFile.Load(BuildSo(c, new[] { ("Main", 7, 1, main), ("Add", 0, 2, add), ("Kid", 0, 4, kid) }, new[] { "Kid" }));

            Assert.IsTrue(Vm.Run(0, 7, 10));
            Vm.Tick();
            CollectionAssert.AreEqual(new[] { 15 }, seen);
            Vm.Tick();
            CollectionAssert.AreEqual(new[] { 15 }, seen, "WAIT 2 at tick 1 resumes at tick 3");
            Vm.Tick();
            // the spawned thread is appended and runs in the same tick, after Main finishes
            CollectionAssert.AreEqual(new[] { 15, -15, 30 }, seen);
            Assert.AreEqual(0, Vm.All.Count);
            Assert.IsFalse(Vm.Run(0, 9000), "missing script id is a logged no-op");
        }

        [Test]
        public void CaseSwitchAndArrays()
        {
            var seen = new List<int>();
            Vm.Natives[Rec] = a => { seen.Add(a[0].I); return Val.Zero; };
            // S(v) id 1: switch(v) { case 1: Rec(100); case 2: Rec(200); default: Rec(-1) }; G[10+3] = 7; Rec(G[13]); RET 1
            var c = new List<int> { 0x08, -2, 0x40, 1, 0, 0x40, 2, 0, 0x0E, 0x06, -1, 0x05, Rec, 1, 0x3B, 0,
                                    0x06, 100, 0x05, Rec, 1, 0x3B, 0, 0x06, 200, 0x05, Rec, 1,
                                    0x06, 7, 0x06, 3, 0x53, 10, 0x06, 3, 0x50, 10, 0x05, Rec, 1, 0x02, 1 };
            int end = 28;
            c[4] = 0x40 + 16 * 4; c[7] = 0x40 + 23 * 4; c[15] = 0x40 + end * 4; c[22] = 0x40 + end * 4;
            Vm.Files[0] = SoFile.Load(BuildSo(c, new[] { ("S", 1, 1, 0) }, Array.Empty<string>()));
            foreach (int v in new[] { 1, 2, 5 }) { Vm.Run(0, 1, v); Vm.Tick(); }
            CollectionAssert.AreEqual(new[] { 100, 7, 200, 7, -1, 7 }, seen);
        }

        [Test]
        public void ShippedScriptsLoadAndKillGeneralCompletes()
        {
            var path = GameData.LocatePak(out _);
            if (path == null) Assert.Ignore("Sango2.PAK not found (set SANGO2_DIR); skipping real-data test");
            var pak = new PakArchive(path);
            Vm.Load(n => pak.Read(n));
            Natives.Register();
            Assert.AreEqual(39, Vm.Files[0].Entries.Length);
            Assert.AreEqual(463, Vm.Files[1].Entries.Length);

            var said = new List<int>();
            Vm.Natives[0x00A] = a => { said.Add(a[2].I); return Val.Zero; };      // SayMsgWait without a window
            Vm.Natives[0x003] = a => Val.Zero;
            int killed = 0;
            Natives.CaptiveKill = () => killed++;
            Assert.IsTrue(Vm.Run(0, 70));
            for (int i = 0; i < 25 && Vm.All.Count > 0; i++) Vm.Tick();
            Assert.AreEqual(1, killed);
            Assert.AreEqual(2, said.Count);
            Assert.That(said[0], Is.InRange(910, 930).And.Matches<int>(v => v % 2 == 0));
            Assert.AreEqual(said[0] + 1, said[1]);
            Assert.AreEqual(0, Vm.All.Count);
        }
    }
}
