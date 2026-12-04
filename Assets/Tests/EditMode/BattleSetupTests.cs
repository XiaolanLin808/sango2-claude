using NUnit.Framework;
using Sango2.Game;
using Sango2.Game.Battle;
using Sango2.Game.Battle.Engine;
using Sango2.Game.Engine;
using Sango2.Game.Map;
using Sango2.Game.Model;

namespace Sango2.Tests
{
    /// <summary>Battle setup, end checks and write-back (SPEC_BATTLE Part 1 S3).</summary>
    public class BattleSetupTests
    {
        [SetUp]
        public void Reset()
        {
            Grid.Clear();
            Battlefield.Side0.Reset(); Battlefield.Side1.Reset();
            BattleState.Result = 0;
            Objects.Init();
        }

        [Test]
        public void GroupCounts_SplitPoolsByFormationWeights()
        {
            // form 0: w = 140, 60, 0, 0, 0
            Assert.AreEqual(70, BattleState.CountB(0, 100, 1));
            Assert.AreEqual(30, BattleState.CountB(0, 100, 2));
            Assert.AreEqual(0, BattleState.CountB(0, 100, 3));
            Assert.AreEqual(30, BattleState.CountA(0, 100, 2));
            Assert.AreEqual(70, BattleState.CountA(0, 100, 1));
            // form 4: five groups; integer division leaves the remainder in g1 (A) / g2 (B)
            for (int f = 0; f < 33; f++)
                foreach (int n in new[] { 1, 37, 99, 200 })
                {
                    int a = 0, b = 0;
                    for (int g = 1; g <= 5; g++) { a += BattleState.CountA(f, n, g); b += BattleState.CountB(f, n, g); }
                    Assert.AreEqual(n, a, $"form {f} A n={n}"); Assert.AreEqual(n, b, $"form {f} B n={n}");
                }
            Assert.AreEqual(7 * 42 / 200, BattleState.CountA(4, 7, 2));
            Assert.AreEqual(0, BattleState.CountA(33, 100, 1), "past the table");
        }

        [Test]
        public void Transform_MirrorsSideZeroAndAdvancesSmallArmies()
        {
            BattleState.Transform(9, 6, 200, false, 0, out int x, out int y);
            Assert.AreEqual((9, 6), (x, y));
            BattleState.Transform(9, 6, 100, false, 0, out x, out _);
            Assert.AreEqual(13, x);
            BattleState.Transform(9, 6, 100, true, 0, out x, out _);
            Assert.AreEqual(0x47 - 13, x);
            BattleState.Transform(9, 6, 100, false, 1, out x, out _);
            Assert.AreEqual(25, x);
            BattleState.Transform(9, 6, 100, false, 3, out x, out _);
            Assert.AreEqual(9, x, "mode 3 ignores the army size");
            BattleState.Transform(9, 6, 100, false, 4, out x, out _);
            Assert.AreEqual(0x22 - 13, x);
        }

        [Test]
        public void Resolve_PrioritisesFallenGeneralsThenScriptThenRetreat()
        {
            Assert.AreEqual(0x10, BattleState.Resolve(0x1000));
            Assert.AreEqual(0x10, BattleState.Resolve(4 | 8 | 0x1000));
            Assert.AreEqual(4, BattleState.Resolve(4 | 2 | 0x200 | 0x1000));
            Assert.AreEqual(0x100, BattleState.Resolve(0x100 | 0x200 | 1));
            Assert.AreEqual(0x200, BattleState.Resolve(0x200 | 2));
            Assert.AreEqual(0x10, BattleState.Resolve(1 | 2));
            Assert.AreEqual(2, BattleState.Resolve(2 | 0x1000));
        }

        [Test]
        public void AddResult_IgnoresRetreatOnceAGeneralFell()
        {
            BattleState.AddResult(8);
            BattleState.AddResult(1 | 0x1000);
            Assert.AreEqual(8, BattleState.Result, "a retreat with the time bit is dropped as a whole");
            BattleState.AddResult(0x1000);
            Assert.AreEqual(8 | 0x1000, BattleState.Result);
            BattleState.Result = 0;
            BattleState.AddResult(2);
            Assert.AreEqual(2, BattleState.Result);
            BattleState.ScriptDecides(0);
            Assert.AreEqual(2 | 0x200 | 0x1000, BattleState.Result);
        }

        [Test]
        public void WriteBack_CountsLivePoolsAndClampsToCaps()
        {
            var s = Battlefield.Side0;
            s.Gen = new General { InfantryMax = 2, CavalryMax = 10, Infantry = 50, Cavalry = 50 };
            uint[] flags = { UF.PoolA, UF.PoolA, UF.PoolA, UF.PoolB, UF.PoolB | UF.Dead, UF.PoolA | UF.Dead, UF.PoolB };
            for (int i = 0; i < flags.Length; i++) s.Units[i].Flags = flags[i];
            s.Used = flags.Length;
            s.Units[flags.Length].Flags = UF.PoolB;   // past Used: not counted
            BattleState.WriteBack(s);
            Assert.AreEqual(2, s.Gen.Infantry, "3 live pool-A soldiers capped at 2");
            Assert.AreEqual(2, s.Gen.Cavalry);
        }

        [Test]
        public void DesertInterval_SixTimesSpiritBelow51()
        {
            var s = Battlefield.Side1;
            s.Gen = new General { Spirit = 30 };
            Assert.AreEqual(180, BattleState.DesertInterval(s));
            s.Gen.Spirit = 2;
            Assert.AreEqual(24, BattleState.DesertInterval(s));
            s.Gen.Spirit = 50;
            Assert.AreEqual(300, BattleState.DesertInterval(s));
            s.Gen.Spirit = 51;
            Assert.AreEqual(-1, BattleState.DesertInterval(s));
        }

        [Test]
        public void PowerBonus_SumsTablesSpiritAndWarPrepBonus()
        {
            var own = new General { UseForce = 1u << 1, Spirit = 76 };   // 槍
            var en = new General { UseForce = 1u << 3 };                  // 弓
            // ForceVsForce[1][3] = -58, Terrain[6][1] = -8, FormVsForm[2][7] = -7, (149+50)/100 = 1, (76-50)/5 = 5
            Assert.AreEqual(-58 - 8 - 7 + 1 + 5, BattleState.PowerBonus(own, en, 2, 7, 149, 6));
            own.Spirit = 41;   // (41-50)/5 truncates toward zero: -1
            Assert.AreEqual(-58 - 8 - 7 + 1 - 1, BattleState.PowerBonus(own, en, 2, 7, 149, 6));
        }

        [Test]
        public void ChooseField_ResolvedVariantIsSharedByAllLayers()
        {
            var db = new GameDb();
            var t = db.Terrain[4] = new TerrainDef { Floor = "SHAPE\\BG\\FLOOR04.TGA" };
            t.Bg[0] = "BG\\BG04A.SHP"; t.Bg[1] = "BG\\BG04B.SHP";
            t.Fg[0] = "BG\\FG04A.SHP"; t.Fg[1] = "BG\\FG04B.SHP";
            t.Mg[0] = "BG\\MG04A.SHP"; t.Mg[1] = "BG\\MG04B.SHP";
            BattleState.LayerPref = 0;
            for (int i = 0; i < 8; i++)
            {
                BattleState.ChooseField(db, 4, n => true);
                char v = BattleState.BgFile[BattleState.BgFile.Length - 5];
                Assert.AreEqual(v, BattleState.FgFile[BattleState.FgFile.Length - 5]);
                Assert.AreEqual(v, BattleState.MgFile[BattleState.MgFile.Length - 5]);
            }
            Assert.AreEqual("SHAPE\\BG\\FLOOR04.TGA", BattleState.FloorFile);
            BattleState.ChooseField(db, 4, n => !n.Contains("FG04B"));
            Assert.AreEqual("BG\\FG04A.SHP", BattleState.FgFile, "a missing shape is dropped and the other one used");
        }

        [Test]
        public void SetupSides_PlacesEveryoneAndRecordsGenerals()
        {
            var g0 = new General { UseForce = 1, Infantry = 60, InfantryMax = 60, Cavalry = 40, CavalryMax = 40, Spirit = 50, HP = 90, Type = 1 };
            var g1 = new General { UseForce = 2, Infantry = 20, InfantryMax = 30, Cavalry = 10, CavalryMax = 5, Spirit = 70, HP = 80, Type = 1 };
            War.Fighter[0] = g0; War.Fighter[1] = g1;
            War.FighterSlot[0] = new Slot { Gen = g0 }; War.FighterSlot[1] = new Slot { Gen = g1 };
            War.Form[0] = 4; War.Form[1] = 0; War.BaseForm[0] = 4; War.BaseForm[1] = 0;
            BattleState.BattleIdx = 5;
            BattleState.SetupSides(null);
            var s0 = Battlefield.Side0; var s1 = Battlefield.Side1;
            Assert.AreEqual(100, s0.Used); Assert.AreEqual(100, s0.Alive);
            Assert.AreEqual(25, s1.Used, "pool B uses min(current, cap)");
            Assert.AreEqual(60000, s0.Gauge);
            Assert.AreEqual((0x14, 10), (s0.AiT, s1.AiT));
            Assert.AreEqual(UF.General, s0.Flags & UF.General);
            Assert.AreSame(s0, Grid.CellUnit(s0.X, s0.Y));
            Assert.AreEqual(0x47 - (BattleState.FormXOff(4) + 4), s0.X, "side 0 general mirrored to the right");
            Assert.Less(s1.X, s0.X);
            int placed = 0, poolB = 0;
            foreach (var s in new[] { s0, s1 })
                for (int i = 0; i < s.Used; i++)
                {
                    var u = s.Units[i];
                    Assert.AreSame(s, u.Side);
                    Assert.That(u.Group, Is.InRange(1, 5));
                    if (Grid.CellUnit(u.X, u.Y) == u) placed++;
                    if ((u.Flags & UF.PoolB) != 0) poolB++;
                }
            Assert.AreEqual(125, placed, "every soldier got its own cell");
            Assert.AreEqual(45, poolB);
            Assert.AreEqual(BattleState.DesertInterval(s0), BattleState.DesertCd[0]);
            Assert.AreEqual(-1, BattleState.DesertCd[1]);
        }

        [Test]
        public void Natives_SpawnSoldierReusesDeadSlotsAndEndBattleLeaves()
        {
            var s = Battlefield.Side1;
            s.Gen = new General { UseForce = 4, Level = 10, HP = 50, MaxHP = 60 };
            s.Used = 3; s.Alive = 2; s.Units[1].Flags = UF.Dead;
            var n = new BattleNatives();
            n.Call(0x119, new[] { Sango2.Game.Script.Val.Int(1), Sango2.Game.Script.Val.Int(0x10000 | 7), Sango2.Game.Script.Val.Int(3) });
            Assert.AreEqual(3, s.Alive);
            Assert.AreEqual(3, s.Used, "the dead slot 1 was reused");
            Assert.AreEqual(UF.PoolB, s.Units[1].Flags);
            Assert.AreEqual((7, 3), (s.Units[1].X, s.Units[1].Y));
            Assert.AreSame(s.Units[1], Grid.CellUnit(7, 3));
            Assert.AreEqual(0, n.Call(0x119, new[] { Sango2.Game.Script.Val.Int(1), Sango2.Game.Script.Val.Int(7), Sango2.Game.Script.Val.Int(3) }).I, "occupied cell");

            n.Call(0x118, new[] { Sango2.Game.Script.Val.Int(1), Sango2.Game.Script.Val.Int(99) });
            Assert.AreEqual(60, s.Gen.HP);
            n.Call(0x118, new[] { Sango2.Game.Script.Val.Int(1), Sango2.Game.Script.Val.Int(-5) });
            Assert.AreEqual(-5, s.Gen.HP, "no lower clamp");

            BattleState.Leave = 0; BattleState.Scripted = 1; Battlefield.ScriptBusy = 1;
            n.Call(0x124, new Sango2.Game.Script.Val[0]);
            Assert.AreEqual((1, 0, 0), (BattleState.Leave, BattleState.Scripted, Battlefield.ScriptBusy));
        }
    }
}
