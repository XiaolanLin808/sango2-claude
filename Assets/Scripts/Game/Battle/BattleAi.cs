using System;
using Sango2.Game.Battle.Engine;
using Sango2.Game.Model;

namespace Sango2.Game.Battle
{
    /// <summary>
    /// The battle AI (SPEC_BATTLE Part 6): the scheduler 0x444385, the seven-way decision 0x402EA5, the group
    /// commit 0x402746/0x4027FB and the magic choice 0x402A79. The war-prep AI lives in War (0x4042ED).
    /// </summary>
    public static class BattleAi
    {
        /// <summary>0x41CD11: close every open menu (the battle scene points this at its menu system).</summary>
        public static Action CloseAllMenus = () => { };

        /// <summary>
        /// [I] 0x402EA5 compares GetTickCount() − Side+0x78 &gt; 300 ms. The port stamps Side+0x78 with the battle
        /// tick counter instead, and 300 ms is 300·1024/17/1000 ≈ 18 fixed ticks.
        /// </summary>
        public const int AllOutDelayTicks = 18;

        /// <summary>0x444385, once per battle tick while not scripted.</summary>
        public static void Tick()
        {
            int cheat = BattleState.Cheat;
            var s0 = Battlefield.Side0; var s1 = Battlefield.Side1;
            if ((cheat & 2) == 0 || (cheat & 0x100) == 0)
            {
                if ((cheat & 0x10) == 0 && --s1.AiT < 1) { Decide(s1); s1.AiT = 0x3C; }
                if ((cheat & 0x102) != 0 && --s0.AiT < 1) { Decide(s0); s0.AiT = 0x3C; }
            }
            else
            {
                if ((s1.Cmd & SideCmd.AllOut) == 0) BattleCommand.Charge(s1);
                if ((s0.Cmd & SideCmd.AllOut) == 0) BattleCommand.Charge(s0);
                CloseAllMenus();
            }
        }

        static float Ratio(int a, int b) => (float)a / b;   // [I] a zero max gives ±Inf/NaN like the x87 code
        static int SolMax(General g) => g.InfantryMax + g.CavalryMax;

        static int FBit(SideRec s) => s == null ? 0 : 1 << (s.Form & 31);   // 0x43B6E4

        static int Count(SideRec s, int x0, int y0, int x1, int y1) => Grid.CountInRect(s, x0, y0, x1, y1);   // 0x402920

        static int Tier(float r, int a, int b, int c, int d, int e = 0) =>
            r < 0.0825 ? a : r < 0.16 ? b : r < 0.24 ? c : r < 0.33 ? d : e;

        /// <summary>The seven weights of 0x402EA5 (exposed for tests).</summary>
        public static int[] Weights(SideRec side)
        {
            var W = new int[7];
            var en = Battlefield.OtherSide(side);
            var g = side.Gen; var eg = en.Gen;
            if (g == null || eg == null) return W;
            float ownHpR = Ratio(g.HP, g.MaxHP), enHpR = Ratio(eg.HP, eg.MaxHP), ownHpVsStart = Ratio(g.HP, side.StartHP);
            W[0] = 100;
            bool idle = HasIdleGroup(side);
            bool canMagic = Battlefield.CanAutoSkill(side);
            if (canMagic)
            {
                canMagic = false;
                for (int i = 0; i < 8; i++)
                {
                    int id = (sbyte)g.Skills[i];
                    if (id != 0 && Battlefield.MagicMP(id) <= g.MP) { canMagic = true; break; }
                }
            }
            bool retreating = (side.Cmd & SideCmd.Withdraw) != 0;
            if (retreating) canMagic = false;
            bool mayRetreat = !retreating;
            bool allOutDone = (side.Cmd & SideCmd.AllOut) != 0, sallied = (side.Cmd & SideCmd.Sortie) != 0;
            bool enRetreat = (en.Cmd & SideCmd.Withdraw) != 0;
            if (enRetreat || (side.Caps & SideCap.NoRetreat) != 0) mayRetreat = false;
            bool haveSol = side.Alive > 0;
            if (g.Troop != null && g.Troop.Losses > 1) mayRetreat = false;   // troop+0x34 short [I]
            int own = side.Alive, ens = en.Alive;
            int oC = War.ForceClass(side.UseForce), eC = War.ForceClass(en.UseForce);
            int dx = Math.Abs(side.X - en.X);

            if (haveSol && !allOutDone && !retreating)
            {
                if (FBit(side) == 8) W[1] += 60;
                if (own * 2 < ens) W[1] += (ens - own) * 2;
                if (oC == 3) W[1] += 240;
            }
            if (haveSol && !allOutDone && !retreating && idle)
            {
                W[2] += 12;
                if (FBit(side) == 4) W[2] += 150;
                if (eC == 3 && oC != 3) W[2] += 1000;
                if (eC == 2 && oC == 1) W[2] += 300;
                if (ens <= own) W[2] += (own - ens) * 6;
                if (own > 50) W[2] += own - 50;
                if (oC == 3 && eC != 3) { W[2] -= 100; if (W[2] < 0) W[2] = 0; }
                if (eC == 3 && Count(side, side.X, side.Y, en.X, en.Y) < 2) W[2] += 100;
                if (enRetreat) W[2] += 10000;
                if (sallied) W[2] += 1000;
                if (dx < 4) W[2] += 300;
            }
            if (haveSol && !allOutDone && !retreating)
            {
                if (ens * 4 < own) W[3] += (own - ens) * 10;
                if (ens < 6) W[3] += (5 - ens) * 100;
                if (eC == 3 && oC != 3) W[3] += 200;
                if (eC == 2 && oC == 1) W[3] += 100;
                if (oC == 3 && eC != 3) { W[3] -= 100; if (W[3] < 0) W[3] = 0; }
                if (eC == 3 && Count(side, side.X, side.Y, en.X, en.Y) < 2) W[3] += 50;
                if (enRetreat) W[3] += 10000;
                if (sallied) W[3] += 500;
                W[3] += 10 * Count(en, side.X - 3, 0, side.X + 3, 0xD);
                if (dx < 4 && !idle) W[3] += 100;
            }
            if (canMagic)
            {
                if (Battlefield.HasGeneralTargetSkill(g)) { W[4] += Tier(enHpR, 400, 160, 80, 50); W[4] += 30; }
                if (Battlefield.HasAreaSkill(g)) { W[4] += 6; if ((en.Cmd & SideCmd.AllOut) != 0) W[4] += 30; W[4] += ens * 6; }
                if (Battlefield.HasHealHPSkill(g)) W[4] += Tier(ownHpR, 200, 60, 30, 12);
                if (Battlefield.HasHealSoldierSkill(g) && side.Used - own > 10) W[4] += (side.Used - own) * 2;
            }
            if (!sallied && !retreating)
            {
                int me = g.HP * g.Str, him = eg.HP * eg.Str;
                if (ens < 20 && allOutDone && Battlefield.FrameCounter() - side.AllOutTime > AllOutDelayTicks && me + 500 > him) W[5] += 8;
                if (ens < 5 && own < 5)
                {
                    W[5] += 3;
                    if (me - 200 > him) W[5] += 15;
                }
                if (own < 3)
                {
                    W[5] += 50 - ens / 2;
                    if (ownHpR > 0.9) W[5] += 40;
                    if (ownHpR > 0.8) W[5] += 20; else if (ownHpR > 0.5) W[5] += 10;
                }
                W[5] += Tier(enHpR, 200, 60, 50, 30, enHpR < 0.5 ? 10 : 0);
                W[5] = (int)(W[5] * ownHpR);
                if (enRetreat) W[5] += 10000;
            }
            if (mayRetreat)
            {
                if (own == 0 && ens > 0)
                {
                    if (eC == 3) { if (ownHpR < 0.5 && enHpR > 0.8) W[6] += 30; }
                    else if (ownHpR < 0.5 && ens >= 20) W[6] += ens / 3;
                }
                W[6] += Tier(ownHpR, 60, 30, 15, 6);
                W[6] -= Tier(enHpR, 50, 25, 12, 4);
                if (W[6] < 1) W[6] = 0;
                if (W[6] != 0 && ownHpVsStart > 0.33)
                {
                    if (ownHpVsStart <= 0.66) W[6] = (int)(W[6] * 0.8);
                    else if (ownHpVsStart <= 0.85) W[6] = (int)(W[6] * 0.6);
                    else W[6] = (int)(W[6] * 0.4);
                }
            }
            return W;
        }

        /// <summary>0x4687A0: like WeightedPick, but the list ends at the first negative weight.</summary>
        public static int WeightedPickVA(params int[] w)
        {
            int n = 0; while (n < w.Length && w[n] >= 0) n++;
            if (n == 0) return -1;
            return War.WeightedPick(w, n);
        }

        /// <summary>0x402EA5.</summary>
        public static int Decide(SideRec side)
        {
            if (Battlefield.ScriptBusy == 1) return -1;
            var W = Weights(side);
            int pick = WeightedPickVA(W[0], W[1], W[2], W[3], W[4], W[5], W[6], -1);
            switch (pick)
            {
                case 2: CommitGroup(side); break;
                case 3: BattleCommand.Charge(side); CloseAllMenus(); break;
                case 4: CastMagic(side); break;
                case 5: BattleCommand.AiSortie(side); break;
                case 6: BattleCommand.AiWithdraw(side); break;
            }
            return pick;
        }

        /// <summary>0x402746.</summary>
        public static bool HasIdleGroup(SideRec s)
        {
            var o = s.Orders; int f = FBit(s);
            if (f == 0x10) return o[1] == 0 || o[4] == 0 || o[3] == 0;
            if (f == 0x20) return o[1] == 0 || o[5] == 0 || o[2] == 0;
            return o[1] == 0;
        }

        /// <summary>0x4027FB.</summary>
        public static void CommitGroup(SideRec s)
        {
            var o = s.Orders; int f = FBit(s);
            if (f == 0x10)
            {
                if (o[1] == 0) BattleCommand.AiAdvance(s, 1);
                else if ((Rng.Next() & 1) == 0) { if (o[4] == 0) BattleCommand.AiAdvance(s, 4); else if (o[3] == 0) BattleCommand.AiAdvance(s, 3); }
                else { if (o[3] == 0) BattleCommand.AiAdvance(s, 3); else if (o[4] == 0) BattleCommand.AiAdvance(s, 4); }
            }
            else if (f == 0x20)
            {
                if (o[1] == 0) BattleCommand.AiAdvance(s, 1);
                else if (o[5] == 0) BattleCommand.AiAdvance(s, 5);
                else if (o[2] == 0) BattleCommand.AiAdvance(s, 2);
            }
            else BattleCommand.AiAdvance(s, 1);
        }

        /// <summary>0x402A79: the weights of the eight learned skills plus the "don't cast" weight (exposed for tests).</summary>
        public static int[] MagicWeights(SideRec side)
        {
            var w = new int[9];
            var en = Battlefield.OtherSide(side); var g = side.Gen; var eg = en.Gen;
            if (g == null || eg == null) { w[8] = 1; return w; }
            float ownHpR = Ratio(g.HP, g.MaxHP), enHpR = Ratio(eg.HP, eg.MaxHP), ownSolR = Ratio(side.Alive, SolMax(g));
            for (int i = 0; i < 8; i++)
            {
                int id = (sbyte)g.Skills[i];
                if (id == 0) { w[i] = 0; continue; }
                w[i] = (i + 1) * 10;
                if (g.MP < Battlefield.MagicMP(id)) { w[i] = 0; continue; }
                int a = Battlefield.MagicAttrib(id);
                if ((a & 0x100) != 0) w[i] = ownHpR < 0.7 ? w[i] + (int)(w[i] * (0.7 - ownHpR)) : 0;
                else if ((a & 0x200) != 0) w[i] = ownSolR < 0.4 ? w[i] + (int)(2 * w[i] * (0.4 - ownSolR)) : 0;
                else
                {
                    int k = 0;
                    if ((a & 0x10) != 0) k = Battlefield.MagicAttackOf(id) / 2;
                    if ((a & 0x20) != 0) w[i] += Tier(enHpR, 400, 60, 30, 12, 6);
                    if ((a & 0x40) != 0)
                    {
                        if (Math.Abs(side.X - en.X) == 1) { w[i] += 50; k = 8; }
                        else w[i] = 0;
                    }
                    if ((a & 2) != 0) k += Count(en, side.X, side.Y - 1, en.X, en.Y + 1);
                    else if ((a & 4) != 0) k += Count(en, 0, 0, 0x36, 3) + Count(en, 0, 9, 0x36, 0xD);
                    else if ((a & 8) != 0) k += Count(en, side.X - 2, side.Y - 2, side.X + 2, side.Y + 2);
                    else if ((a & 1) != 0) k += en.Alive / 3;
                    w[i] = w[i] * k / 4;
                }
            }
            w[8] = 1;
            return w;
        }

        /// <summary>0x402A79.</summary>
        public static void CastMagic(SideRec side)
        {
            var w = MagicWeights(side);
            int p = War.WeightedPick(w, 9);
            if (p != -1 && p != 8)
            {
                Battlefield.CastMagic(side, side.Gen, (sbyte)side.Gen.Skills[p]);
                CloseAllMenus();
            }
        }
    }
}
