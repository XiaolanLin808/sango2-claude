using NUnit.Framework;
using Sango2.Game.Battle;
using Sango2.Game.Battle.Engine;
using Sango2.Game.Engine;
using Sango2.Game.Model;

namespace Sango2.Tests
{
    /// <summary>Battle AI (SPEC_BATTLE Part 6).</summary>
    public class AiTests
    {
        SideRec S0 => Battlefield.Side0;
        SideRec S1 => Battlefield.Side1;

        [SetUp]
        public void Reset()
        {
            Grid.Clear();
            S0.Reset(); S1.Reset();
            Objects.Init();
            Rng.Reset();
            BattleState.Cheat = 0;
            Battlefield.ScriptBusy = 0; Battlefield.FirstTick = 0;
            Battlefield.FrameCounter = () => 100;
            S0.Gen = new General { HP = 30, MaxHP = 100, Str = 50 }; S0.StartHP = 100;
            S1.Gen = new General { HP = 100, MaxHP = 100, Str = 50 }; S1.StartHP = 100;
            S0.Alive = S0.Used = 10; S1.Alive = S1.Used = 30;
            S0.X = 50; S0.Y = 6; S1.X = 10; S1.Y = 6;
        }

        [Test]
        public void WeightedPickVA_StopsAtFirstNegative()
        {
            for (int i = 0; i < 20; i++) Assert.AreEqual(1, BattleAi.WeightedPickVA(0, 5, -1, 100));
            Assert.AreEqual(-1, BattleAi.WeightedPickVA(-1, 5));
            Assert.AreEqual(-1, BattleAi.WeightedPickVA(0, 0, -1));
        }

        [Test]
        public void Weights_OutnumberedAndHurt()
        {
            // W1: own·2 < ens → (30−10)·2; W2: 12 (idle group 1); W6: ownHpR 0.3 → 6, hpVsStart 0.3 ≤ 0.33 unscaled.
            Assert.AreEqual(new[] { 100, 40, 12, 0, 0, 0, 6 }, BattleAi.Weights(S0));
        }

        [Test]
        public void Weights_EnemyRetreatingInvitesThePursuit()
        {
            S1.Cmd = SideCmd.Withdraw;
            var w = BattleAi.Weights(S0);
            Assert.AreEqual(10012, w[2]);
            Assert.AreEqual(10000, w[3]);
            Assert.AreEqual(10000, w[5], "W5 = trunc(0·0.3) + 10000");
            Assert.AreEqual(0, w[6], "no retreat while the enemy retreats");
        }

        [Test]
        public void Weights_W6ScaledByHpVsStart()
        {
            S0.Gen.HP = 20; S0.StartHP = 25;   // ownHpR 0.2 → 15; vsStart 0.8 → ×0.6 = 9
            Assert.AreEqual(9, BattleAi.Weights(S0)[6]);
            S0.Caps = SideCap.NoRetreat;
            Assert.AreEqual(0, BattleAi.Weights(S0)[6]);
        }

        [Test]
        public void CommitGroup_FishTakesFirstIdleOf152()
        {
            S0.Form = 5;   // 1 << 5 = 0x20 魚
            S0.Orders[1] = 1;
            Assert.IsTrue(BattleAi.HasIdleGroup(S0));
            BattleAi.CommitGroup(S0);
            Assert.AreEqual(1, S0.Orders[5]);
            BattleAi.CommitGroup(S0);
            Assert.AreEqual(1, S0.Orders[2]);
            Assert.IsFalse(BattleAi.HasIdleGroup(S0));
        }

        [Test]
        public void Decide_PickHasItsEffect()
        {
            int commits = 0, retreats = 0, idle = 0;
            for (int i = 0; i < 40; i++)
            {
                S0.Orders[1] = 0; S0.Cmd = 0;
                int p = BattleAi.Decide(S0);
                if (p == 2) { Assert.AreEqual(1, S0.Orders[1]); commits++; }
                else if (p == 6) { Assert.AreEqual(SideCmd.Withdraw, S0.Cmd & SideCmd.Withdraw); retreats++; }
                else { Assert.That(p, Is.InRange(0, 1)); idle++; }
            }
            Assert.Greater(idle, commits + retreats, "W0 = 100 dominates 158");
            Battlefield.ScriptBusy = 1;
            Assert.AreEqual(-1, BattleAi.Decide(S0));
        }

        [Test]
        public void Tick_CountsDownSide1Only()
        {
            S1.AiT = 2; S0.AiT = 1;
            BattleAi.Tick();
            Assert.AreEqual((1, 1), (S1.AiT, S0.AiT));
            BattleAi.Tick();
            Assert.AreEqual(0x3C, S1.AiT, "reloaded after a decision");
            BattleState.Cheat = 0x10;
            BattleAi.Tick();
            Assert.AreEqual(0x3C, S1.AiT, "enemy AI off");
        }
    }
}
