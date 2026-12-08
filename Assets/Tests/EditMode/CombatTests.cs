using System.Text;
using NUnit.Framework;
using Sango2.Data;
using Sango2.Game;
using Sango2.Game.Battle.Engine;
using Sango2.Game.Engine;
using Sango2.Game.Model;

namespace Sango2.Tests
{
    /// <summary>Combat objects (SPEC_BATTLE Part 3 OBJ2): damage, hit rolls, the mover and a two-unit melee.</summary>
    public class CombatTests
    {
        // A cut-down THINGS.INI with the real list shapes: ATTACK fires OM_ATTACK (0x10000) mid-swing,
        // DEATH ends in OM_DEATHSTOP (0x10009), and the horse's WAIT fires OM_WALK.
        const string Things = @"[DEFINE]
TYPE_FORCE = 3
TYPE_MAJOR = 4
OM_ATTACK = 0x00010000
OM_WALK = 0x00010001
OM_DEATHSTOP = 0x00010009
[OBJECT]
Sequence= 100
Type    = %TYPE_FORCE
Process = 3
Wait    = #8, W1, W2
Walk    = #4, R1, R2
Attack  = #3, A1, A2, @%OM_ATTACK, A3, SCROVER
Defense = #8, D1, SCROVER
Death   = #5, F1, F2, #3, F3, @%OM_DEATHSTOP, SCROVER
Pain    = #5, G1, G2, #3, G3, SCROVER
[OBJECT]
Sequence= 140
Type    = %TYPE_FORCE
Process = 3
Wait    = #8, W1, W2
Walk    = #4, R1, R2
Attack  = #3, A1, A2, @%OM_ATTACK, A3, SCROVER
Death   = #5, F1, F2, F3, @%OM_DEATHSTOP, SCROVER
Pain    = #5, G1, G2, G3, SCROVER
[OBJECT]
Sequence= 180
Type    = %TYPE_FORCE
Process = 16
Wait    = #12, H1, H1, @%OM_WALK
Walk    = #6, H1, H2
[OBJECT]
Sequence= 600
Type    = %TYPE_MAJOR
Process = 4
Wait    = #8, W1, W2
Walk    = #4, R1, R2
Attack  = #3, A1, A2, @%OM_ATTACK, A3, SCROVER
Attack2 = #3, A1, @%OM_ATTACK, A3, SCROVER
Attack6 = #3, A1, @%OM_ATTACK, A3, SCROVER
Attack7 = #3, A1, @%OM_ATTACK, A3, SCROVER
Attack8 = #3, A1, @%OM_ATTACK, A3, SCROVER
Pain    = #4, P1, SCROVER
Death   = #5, F1, F2, SCROVER
Spell1  = #4, F1, SCROVER
";

        [SetUp]
        public void Reset()
        {
            Grid.Clear();
            Battlefield.Side0.Reset(); Battlefield.Side1.Reset();
            Battlefield.FrameCounter = () => _frame;
            BattleState.Result = 0;
            Objects.Init();
            Objects.LoadDefs(SangoIni.Parse(Encoding.ASCII.GetBytes(Things.Replace("\r\n", "\n").Replace("\n", "\r\n"))));
            CombatObjects.Register();
            Rng.Reset();
            _frame = 1;
        }

        static int _frame;

        static Unit Soldier(SideRec s, int x, int y, uint pool = UF.PoolA)
        {
            var u = s.Units[s.Used++]; s.Alive++;
            u.Side = s; u.Group = 1; u.Index = s.Used - 1; u.ForceBit = 1;
            BattleState.CreateUnitObj(x, y, pool == UF.PoolB ? 140 : 100, s == Battlefield.Side0 ? 0x80 : 0, u);
            u.Flags = pool;
            return u;
        }

        static SideRec General(SideRec s, int x, int y, General g)
        {
            s.Gen = g; s.Side = s;
            BattleState.CreateUnitObj(x, y, 600, 0, s);
            s.Flags = UF.General;
            return s;
        }

        [Test]
        public void GeneralDamage_SoldierFlatGeneralByStrength()
        {
            var a = Soldier(Battlefield.Side1, 3, 3);
            var g = General(Battlefield.Side0, 10, 3, new General { Str = 80, HP = 50, MaxHP = 50 });
            Assert.AreEqual(3, CombatObjects.GeneralDamage(g.Obj, a.Obj), "150 * 4 / 192");
            a.Flags |= UF.PoolB; a.Flags &= ~UF.PoolA;
            Assert.AreEqual(3, CombatObjects.GeneralDamage(g.Obj, a.Obj), "mounted 180 * 4 / 192");
            Battlefield.Side1.Power = 40;
            Assert.AreEqual(1, CombatObjects.GeneralDamage(g.Obj, a.Obj), "below 2 → 1");
            var e = General(Battlefield.Side1, 20, 5, new General { Str = 100 });
            for (int i = 0; i < 50; i++)
            {
                int d = CombatObjects.GeneralDamage(g.Obj, e.Obj);
                Assert.That(d, Is.InRange(5, 9), "(Rand(S-S/2) + S/2) / 10 for S = 100");
            }
        }

        [Test]
        public void GeneralDamage_UnitlessAttackerDoesNothing()
        {
            var g = General(Battlefield.Side0, 10, 3, new General { Str = 80, HP = 50, MaxHP = 50 });
            var fx = Objects.Create(10 * 0x60, 3 * 0x48, 0, 0, 100);   // a spell flame: no unit behind it (0x43EC54 returns 0)
            Assert.AreEqual(0, CombatObjects.GeneralDamage(g.Obj, fx));
        }

        [Test]
        public void GaugeRate_TacticLevels()
        {
            var s = Battlefield.Side0; s.Gen = new General { Str = 90, Int = 60 };
            Assert.AreEqual(90, CombatObjects.GaugeRate(s));
            s.Caps = SideCap.GaugeRate; s.Rate90 = 2;
            Assert.AreEqual(135, CombatObjects.GaugeRate(s));
            s.Rate90 = -1;
            Assert.AreEqual(90 * 76 / 100, CombatObjects.GaugeRate(s));
            s.Rate90 = 7;
            Assert.AreEqual(90, CombatObjects.GaugeRate(s), "other levels unchanged");
        }

        [Test]
        public void Regen_AccumulatesPast6000()
        {
            var s = Battlefield.Side0; s.Gen = new General { HP = 10, MaxHP = 11, MP = 0, MaxMP = 5 };
            s.Caps = SideCap.HpRegen; s.Val88 = 2500;
            CombatObjects.Regen(s); CombatObjects.Regen(s);
            Assert.AreEqual(10, s.Gen.HP);
            CombatObjects.Regen(s);
            Assert.AreEqual((11, 1500), ((int)s.Gen.HP, s.Acc8C));
            for (int i = 0; i < 10; i++) CombatObjects.Regen(s);
            Assert.AreEqual(11, s.Gen.HP, "capped at MaxHP");
        }

        [Test]
        public void PickDirs_ForwardFirstWithStraightWeights()
        {
            var o = new (int x, int y)[8];
            CombatObjects.PickDirs(-1, 0, new[] { 100, 0, 0, 0, 0, 0, 0, 0 }, o);
            Assert.AreEqual((-1, 0), o[0], "heading −x picks the left neighbour");
            Assert.AreEqual((0, 0), o[1], "weights exhausted → terminator");
            CombatObjects.PickDirs(0, 0, new[] { 100, 0, 0, 0, 0, 0, 0, 0 }, o);
            Assert.AreEqual((0, 0), o[0], "no heading → no candidates");
            CombatObjects.PickDirs(1, 0, new[] { 35, 5, 5, 5, 5, 5, 5, 35 }, o);
            var seen = new System.Collections.Generic.HashSet<(int, int)>(o);
            Assert.AreEqual(8, seen.Count, "all eight neighbours, each once");
        }

        [Test]
        public void Advance_SoldierWalksTowardTheEnemy()
        {
            var s1 = Battlefield.Side1;
            var u = Soldier(s1, 10, 4);
            General(Battlefield.Side0, 60, 6, new General { Str = 50 });
            s1.Orders[1] = 1;
            u.ActionT = 1;
            u.Obj.Handler(u.Obj, OM.Tick, 0);
            Assert.AreEqual(11, u.X, "side 1 advances +x");
            Assert.That(u.Y, Is.InRange(3, 5));
            Assert.AreSame(u, Grid.CellUnit(u.X, u.Y));
            Assert.IsNull(Grid.CellUnit(10, 4));
            Assert.AreEqual(2, u.Obj.Seq, "walk anim");
            Assert.Greater(u.Obj.Vx, 0);
        }

        [Test]
        public void Melee_SoldierKillsAdjacentEnemyAndLeavesAHorse()
        {
            var a = Soldier(Battlefield.Side1, 10, 6);
            var t = Soldier(Battlefield.Side0, 11, 6, UF.PoolB);
            Battlefield.Side1.Gen = new General(); Battlefield.Side0.Gen = new General();
            General(Battlefield.Side0, 60, 6, new General());
            int alive0 = Battlefield.Side0.Alive;
            // the scan sees the enemy one cell right and starts the swing
            a.ActionT = 1; a.ScanT = 1;
            a.Obj.Handler(a.Obj, OM.Tick, 0);
            Assert.AreEqual(4, a.Obj.Seq, "attack anim");
            Assert.AreEqual(0, a.Obj.Dir, "faces +x");
            // the OM_ATTACK frame resolves the strike; a crit always hits (force it)
            a.Obj.R94 = 1;
            for (int i = 0; i < 12 && (t.Flags & UF.Dead) == 0; i++) { _frame++; a.Obj.Handler(a.Obj, OM.Tick, 0); }
            Assert.AreNotEqual(0u, t.Flags & UF.Dead, "struck dead");
            Assert.AreEqual(alive0 - 1, Battlefield.Side0.Alive);
            Assert.IsNull(Grid.CellUnit(11, 6));
            Assert.AreEqual(0x20, t.Obj.Seq);
            Assert.Greater(t.Obj.Z, 0, "launched");
            int horses = 0;
            foreach (var o in Objects.Snapshot()) if (o.Def.Sequence == 180) horses++;
            Assert.AreEqual(1, horses, "side-0 cavalry leaves horse def 180 (side 1 would add 10)");
        }

        [Test]
        public void StrikeBehind_OnlyARetreatingGeneralStepsBack()
        {
            var g = General(Battlefield.Side0, 30, 6, new General { Str = 100 });
            Battlefield.Side1.Gen = new General();
            void Strike() { if (Grid.CellUnit(31, 6) == null) Soldier(Battlefield.Side1, 31, 6); g.Obj.Handler(g.Obj, 0x10000, 0); }
            for (int i = 0; i < 40; i++)
            {
                Strike();   // strikes the cell behind him (dir +1 for side 0)
                Assert.AreEqual(30, g.X, "a fighting general stays in his cell");
            }
            g.Flags |= UF.Retreat;
            bool stepped = false;
            for (int i = 0; i < 40 && !stepped; i++) { Strike(); stepped = g.X == 31; }
            Assert.IsTrue(stepped, "a retreating general pushes through");
        }

        [Test]
        public void GeneralHit_DamageDeathRoutsAndFlagsResult()
        {
            var g = General(Battlefield.Side0, 30, 6, new General { Str = 50, HP = 4, MaxHP = 50 });
            var a = Soldier(Battlefield.Side1, 29, 6);
            Battlefield.Side1.Gen = new General();
            var sAlly = Soldier(Battlefield.Side0, 40, 2);
            g.Obj.Handler(g.Obj, 0x10004, Objects.IdOf(a.Obj));
            Assert.AreEqual(1, g.Gen.HP);
            Assert.AreEqual(0x10, g.Obj.Seq, "pain");
            g.Invulnerable = 1;
            g.Obj.Handler(g.Obj, 0x10004, Objects.IdOf(a.Obj));
            Assert.AreEqual(1, g.Gen.HP, "invulnerable");
            g.Invulnerable = 0;
            g.Obj.Handler(g.Obj, 0x10004, Objects.IdOf(a.Obj));
            Assert.AreEqual(0, g.Gen.HP);
            Assert.AreEqual(0x20, g.Obj.Seq);
            Assert.AreEqual(4, BattleState.Result & 4, "side 0 general fell");
            Assert.AreNotEqual(0u, sAlly.Flags & UF.Retreat, "rout");
            Assert.AreEqual(8, Battlefield.Side0.Orders[3]);
            Assert.AreEqual(3, BattleState.InputBits & 3);
        }

        [Test]
        public void TimerText_UsesTheTenGlyph()
        {
            Assert.AreEqual("5", Sango2.Game.Battle.BattleHud.TimerText(5 * 120, out int x)); Assert.AreEqual(0x134, x);
            Assert.AreEqual(":", Sango2.Game.Battle.BattleHud.TimerText(10 * 120 + 7, out x));
            Assert.AreEqual(":3", Sango2.Game.Battle.BattleHud.TimerText(13 * 120, out x)); Assert.AreEqual(299, x);
            Assert.AreEqual("3:", Sango2.Game.Battle.BattleHud.TimerText(30 * 120, out x));
            Assert.AreEqual("4:7", Sango2.Game.Battle.BattleHud.TimerText(47 * 120, out x)); Assert.AreEqual(0x121, x);
            Assert.AreEqual("99", Sango2.Game.Battle.BattleHud.TimerText(0x2E68 + 500, out _));
        }

        [Test]
        public void Minimap_ColoursSidesAndGenerals()
        {
            Soldier(Battlefield.Side0, 20, 0);
            Soldier(Battlefield.Side1, 70, 13);
            General(Battlefield.Side1, 5, 2, new General());
            BattleView.CamX = 0; BattleView.CamY = 0;
            var m = Sango2.Game.Battle.BattleHud.BuildMinimap();
            Assert.AreEqual(0x07E0, m[0x1A * 0x8E + 40], "side 0 green, row 0 at the bottom");
            Assert.AreEqual(0x07E0, m[0x1B * 0x8E + 41]);
            Assert.AreEqual(0xF800, m[0 * 0x8E + 140], "side 1 red, row 13 at the top");
            Assert.AreEqual(0xFFFF, m[(0x1A - 4) * 0x8E + 10], "generals white");
            Assert.AreEqual(0xFFE0, m[(0x1A - 0) * 0x8E + 2 * 3], "view box clamps to column 3, row 3: bottom edge at row 0");
        }

        [Test]
        public void SatAddSub_ClampPerChannel()
        {
            Assert.AreEqual(0xFFFF, Sango2.Data.Shp.SatAdd(0xF800 | 0x07E0 | 0x1F, 0x0841));
            Assert.AreEqual(0xF800, Sango2.Data.Shp.SatAdd(0x8000, 0x8000) & 0xF800, "red saturates");
            Assert.AreEqual(0x0000, Sango2.Data.Shp.SatSub(0x0841, 0xFFFF));
            Assert.AreEqual(0x1082, Sango2.Data.Shp.SatSub(0x18C3, 0x0841));
        }

        [Test]
        public void EffectHit_EnemySoldierMaskKillsAndRunsCallbackOnce()
        {
            EffectObjects.Register();
            var g = General(Battlefield.Side0, 30, 6, new General());
            var t = Soldier(Battlefield.Side1, 10, 6);
            var fx = Objects.Create(10 * 0x60 + 0x30, 6 * 0x48 + 0x24, 0, 0, 100);
            fx.Handler = EffectObjects.Magic;
            fx.Link = g.Obj.Id; fx.Flags = 0x2000000 | 0x10000;
            fx.Handler(fx, OM.Tick, 0);
            Assert.AreNotEqual(0u, t.Flags & UF.Dead, "OF_ENEMYFORCE kills the soldier with OM_DEATH");
            var ally = Soldier(Battlefield.Side0, 12, 6);
            fx.X = (12 * 0x60 + 0x30) << 16;
            fx.Handler(fx, OM.Tick, 0);
            Assert.AreEqual(0u, ally.Flags & UF.Dead, "allies are not in the mask");
        }
    }
}
