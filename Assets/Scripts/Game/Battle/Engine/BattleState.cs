using System;
using Sango2.Game.Engine;
using Sango2.Game.Model;
using UnityEngine;

namespace Sango2.Game.Battle.Engine
{
    /// <summary>
    /// Battle state globals, setup, morale desertion, end checks and write-back (SPEC_BATTLE Part 1 SETUP,
    /// S2.1, S3.1–S3.8). The war-prep side owns the hand-off (<see cref="War"/>); this reads it at state entry.
    /// </summary>
    public static class BattleState
    {
        public const int TimeLimit = 0x2E68;                  // 11880 ticks

        public static int TimeLeft;                           // 0x4AC35C g_timeLeft
        public static int Result;                             // 0x4B4C34 g_battleResult
        public static int Scripted;                           // 0x4A6670 g_battleScripted
        public static int Leave;                              // 0x4A8A28 g_leaveBattle
        public static int InputBits;                          // 0x4A665C (no setter found; always 0)
        public static int Cheat;                              // 0x4A79C8 (MapWorld.CheatFlags at entry)
        public static int BattleIdx;                          // 0x4A6694
        public static int LayerPref;                          // 0x4A6698 (only set by -BATTLE; 0 = random)
        public static readonly int[] DesertCd = { -1, -1 };   // 0x4A8A50 / 0x4B5BE8
        public static string FloorFile, BgFile, FgFile, MgFile;   // 0x4A667C / 0x4A6680 / 0x4A6684 / 0x4A6688

        static SideRec S0 => Battlefield.Side0;
        static SideRec S1 => Battlefield.Side1;

        // ---- field files (war_prep 0x446A90, before the state switch) ----------------------------------------

        /// <summary>0x446A90: floor, then background (resolving the A/B variant), then foreground and midground.</summary>
        public static void ChooseField(GameDb db, int idx, Func<string, bool> exists)
        {
            BattleIdx = idx;
            if (idx < 0 || idx > 11) Debug.LogWarning("battlefield index out of range: " + idx);   // 0x42FDA5(0x5A)
            var t = idx >= 0 && idx < 32 ? db?.Terrain[idx] : null;
            FloorFile = t?.Floor;                                                          // 0x436487
            if (t == null) { BgFile = FgFile = MgFile = null; return; }
            // 0x436278: names whose shape is missing are dropped first.
            for (int k = 0; k < 2; k++)
            {
                if (!Has(t.Fg[k], exists)) t.Fg[k] = null;
                if (!Has(t.Mg[k], exists)) t.Mg[k] = null;
                if (!Has(t.Bg[k], exists)) t.Bg[k] = null;
            }
            int v = LayerPref;   // [I] 0x446A90 passes an uninitialised stack slot; the -BATTLE path uses 0x4A6698
            BgFile = PickBg(t.Bg, ref v);                                                  // 0x4366C4
            FgFile = Pick(t.Fg, v);                                                        // 0x4364CC
            MgFile = Pick(t.Mg, v);                                                        // 0x4365C8
        }

        static bool Has(string n, Func<string, bool> exists) => !string.IsNullOrEmpty(n) && (exists == null || exists(n));
        static bool Set(string n) => !string.IsNullOrEmpty(n);

        static string PickBg(string[] p, ref int v)
        {
            if (v == 1) return p[0];
            if (v == 2) return p[1];
            if (!Set(p[0]))
            {
                if (p[0] == null || !Set(p[1])) { v = 0; return null; }   // as in 0x4366C4: a NULL A hides B too
                v = 2; return p[1];
            }
            if (!Set(p[1])) { v = 1; return p[0]; }
            if ((Rng.Next() & 1) == 0) { v = 2; return p[1]; }                         // 0x450132
            v = 1; return p[0];
        }

        static string Pick(string[] p, int v)
        {
            if (v == 1) return p[0];
            if (v == 2) return p[1];
            if (!Set(p[0])) return Set(p[1]) ? p[1] : null;
            if (!Set(p[1])) return p[0];
            return (Rng.Next() & 1) == 0 ? p[1] : p[0];
        }

        // ---- 0x43A1C4 BattleBegin (side records from the war-prep hand-off) -------------------------------------

        /// <summary>The Side records after 0x43A1C4: <see cref="War.BattleStart"/> ran the WarPrep half into War.S.</summary>
        public static void Begin()
        {
            Result = 0;
            S0.Reset(); S1.Reset();
            for (int i = 0; i < 2; i++)
            {
                var s = Battlefield.SideByIndex(i); var w = War.S[i];
                s.Advance64 = w.Advance64; s.Mode68 = w.Mode68; s.Power = w.Atk70; s.GenAtk74 = w.GenAtk74;
                s.Caps = (uint)w.Flags84; s.Val88 = w.Val88; s.Acc8C = w.Val8C; s.Rate90 = w.Charge90;
            }
            DesertCd[0] = DesertCd[1] = -1;
        }

        // ---- state 2 enter (0x444459 msg 1) and BattleInit 0x443B84 --------------------------------------------

        /// <summary>The msg-1 globals of 0x444459, before BattleInit.</summary>
        public static void Enter()
        {
            InputBits = 0;
            Scripted = 1;
            Leave = 0;
            Battlefield.ScriptBusy = 1;
            Battlefield.FirstTick = 1;
            TimeLeft = TimeLimit;
        }

        /// <summary>0x443A3E: both sides placed on a cleared grid, then the desertion intervals.</summary>
        public static void SetupSides(General playerRuler)
        {
            var g0 = War.Fighter[0] ?? playerRuler;
            var g1 = War.Fighter[1] ?? playerRuler;
            Grid.Clear();                                                                 // 0x43B4A1
            int gx0 = PlaceSide(S0, 0, g0, g1, War.Form[0], War.FighterSlot[0], -1);   // 0x443498
            PlaceSide(S1, 1, g1, g0, War.Form[1], War.FighterSlot[1], gx0);             // 0x442EFA
            DesertCd[0] = DesertInterval(S0);
            DesertCd[1] = DesertInterval(S1);
        }

        /// <summary>0x404780 formation x offset (11 past the table).</summary>
        public static int FormXOff(int form) => (uint)form < 0x21 ? BattleTables.FormTab[form * 6 + 5] : 11;

        static int W(int form, int k) => BattleTables.FormTab[form * 6 + k];

        /// <summary>0x404A10: pool-A soldiers in group grp (1..5).</summary>
        public static int CountA(int form, int n, int grp)
        {
            if ((uint)form >= 0x21) return 0;
            int w0 = W(form, 0), w1 = W(form, 1), w2 = W(form, 2), w3 = W(form, 3), w4 = W(form, 4);
            int g2 = w1 != 0 ? w1 * n / 200 : 0;
            int g3 = w2 != 0 ? n * (w1 + w2) / 200 - g2 : 0;
            int g4 = w3 != 0 ? n * (w1 + w2 + w3) / 200 - g2 - g3 : 0;
            int g5 = w4 != 0 ? n * (w1 + w2 + w3 + w4) / 200 - g2 - g3 - g4 : 0;
            int g1 = w0 != 0 ? n - g2 - g3 - g4 - g5 : 0;
            switch (grp) { case 1: return g1; case 2: return g2; case 3: return g3; case 4: return g4; case 5: return g5; }
            return 0;
        }

        /// <summary>0x404D18: pool-B soldiers in group grp (1..5).</summary>
        public static int CountB(int form, int n, int grp)
        {
            if ((uint)form >= 0x21) return 0;
            int w0 = W(form, 0), w1 = W(form, 1), w2 = W(form, 2), w3 = W(form, 3), w4 = W(form, 4);
            int g1 = w0 != 0 ? w0 * n / 200 : 0;
            int g3 = w2 != 0 ? n * (w0 + w2) / 200 - g1 : 0;
            int g4 = w3 != 0 ? n * (w0 + w2 + w3) / 200 - g1 - g3 : 0;
            int g5 = w4 != 0 ? n * (w0 + w2 + w3 + w4) / 200 - g1 - g3 - g4 : 0;
            int g2 = w1 != 0 ? n - g1 - g3 - g4 - g5 : 0;
            switch (grp) { case 1: return g1; case 2: return g2; case 3: return g3; case 4: return g4; case 5: return g5; }
            return 0;
        }

        /// <summary>0x404DAF: slot position of formation form, group grp; (0,0) and error 10 without an array.</summary>
        public static void SlotPos(int form, int slot, int grp, int xoff, out int x, out int y)
        {
            x = y = 0;
            if ((uint)form >= 0x21 || grp < 1 || grp > 5) return;
            int p = BattleTables.SlotPtr[form * 5 + grp - 1];
            if (p < 0) { Debug.LogWarning($"no slot array for formation {form} group {grp}"); return; }   // 0x42FDA5(10)
            int i = p / 2 + slot * 2;
            if (i + 1 >= BattleTables.Slots.Length) return;
            x = BattleTables.Slots[i] + xoff; y = BattleTables.Slots[i + 1];
        }

        /// <summary>0x442CB6: smaller armies start further forward; side 0 is mirrored to the right.</summary>
        public static void Transform(int x, int y, int total, bool side0, int mode, out int ox, out int oy)
        {
            oy = y;
            int t = x + (200 - total) / 25;
            if (mode == 1 || mode == 2) t += 12;
            else if (mode == 3) t = x;
            else if (mode == 4) t = 0x22 - t;
            if (side0) t = 0x47 - t;
            ox = t;
        }

        /// <summary>0x430766 ForceVsForce (table 0x48CD88).</summary>
        public static int ForceVsForce(uint own, uint enemy)
        {
            int a = War.ForceIndex(own), b = War.ForceIndex(enemy);
            return a < 0 || b < 0 ? 0 : BattleTables.ForceVsForce[a * 13 + b];
        }

        /// <summary>0x4307E5 FormVsForm (table 0x48D2A0).</summary>
        public static int FormVsForm(int own, int enemy) =>
            (uint)own < 11 && (uint)enemy < 11 ? BattleTables.FormVsForm[own * 11 + enemy] : 0;

        /// <summary>0x406499 / 0x406501: soldier object def of pool A / B, +0x14 for side 1 (the red army).</summary>
        public static int ForceObj(uint force, int sideIdx, bool poolB)
        {
            int i = War.ForceIndex(force);
            if (i < 0) { Debug.LogError("soldier type without a force bit: " + force); return -1; }   // fatal in the original
            int d = poolB ? BattleTables.ForceObjB[i] : BattleTables.ForceObjA[i];
            return sideIdx == 0 ? d : d + 0x14;
        }

        static ItemDef Item(int id) => (uint)id < 0x80 ? Session.Db?.Items[id] : null;
        /// <summary>0x408752.</summary>
        public static int ItemWeaponType(int id) => (uint)id < 0x80 ? Item(id)?.WeaponType ?? 0 : -1;
        /// <summary>0x408772.</summary>
        public static int ItemWeaponObject(int id) => (uint)id < 0x80 ? Item(id)?.WeaponObject ?? 0 : -1;

        /// <summary>0x4428CA: general body def, 600 (+200 for side 1) + (TYPE-1)·4 + weapon type.</summary>
        public static int BodyDef(int type1, int weaponType, bool side1)
        {
            if (type1 < 0 || type1 > 14 || weaponType < 0 || weaponType > 3) return 600;
            return (side1 ? 800 : 600) + type1 * 4 + weaponType;
        }

        /// <summary>The power % of a side after 0x443498 / 0x442EFA (S3.4), from the 150 base plus tactic effects.</summary>
        public static int PowerBonus(General gen, General enemy, int baseOwn, int baseEnemy, int wpBonus, int battleIdx) =>
            ForceVsForce(gen.UseForce, enemy.UseForce) + War.TerrainBonus(gen.UseForce, battleIdx)
            + FormVsForm(baseOwn, baseEnemy) + (wpBonus + 50) / 100 + (gen.Spirit - 50) / 5;

        /// <summary>0x443498 (side 0) / 0x442EFA (side 1). Returns the general's column.</summary>
        static int PlaceSide(SideRec s, int si, General gen, General enemy, int form, Map.Slot wp, int gx0)
        {
            bool side0 = si == 0;
            int xoff = FormXOff(form);
            s.Gen = gen; s.Gauge = 60000; s.Invulnerable = 0; s.Cmd = 0; s.AllOutTime = 0; s.UseForce = gen.UseForce;
            s.AiT = side0 ? 0x14 : 10; s.StartHP = gen.HP;
            s.Power += PowerBonus(gen, enemy, War.BaseForm[si], War.BaseForm[si ^ 1], wp?.Defense ?? 0, BattleIdx);
            int nA = Math.Min(gen.Infantry, gen.InfantryMax), nB = Math.Min(gen.Cavalry, gen.CavalryMax);
            int defA = ForceObj(gen.UseForce, si, false), defB = ForceObj(gen.UseForce, si, true);
            Battlefield.ClearGroupOrders(s);
            s.Form = form; s.Used = s.Alive = nA + nB;
            int total = nA + nB;
            Transform(xoff, 6, total, side0, s.Mode68, out int gx, out int gy);   // 0x48E4D0 = 6
            if (side0) { if (gx > 0x46) gx = (gx & ~0xFF) | 0x46; }                // only the low byte is written
            else
            {
                // 1.05+ patch: limit read from a stale stack slot = side 0's general column [I] (S3.4)
                if (gx >= gx0) gx = gx0 - 1;
                while (Grid.CellUnit(gx, 6) != null) gx--;
            }
            s.Side = s;
            PlaceGeneral(gx, gy, side0 ? 0x80 : 0, s, gen);
            s.Group = 0; s.ActionT = side0 ? 0x14 : 0; s.Hold = 0; s.Flags |= UF.General;
            int zflag = side0 ? 0x80 : 0, init34 = side0 ? 0x14 : 0;
            int counter = 0;
            foreach (int grp in new[] { 1, 3, 4, 5, 2 })
            {
                int cB = CountB(form, nB, grp);
                PlaceGroup(s, grp, 0, cB, defB, true, total, form, xoff, zflag, init34, ref counter);
                int cA = CountA(form, nA, grp);
                PlaceGroup(s, grp, cB, cA, defA, false, total, form, xoff, zflag, init34, ref counter);
            }
            return gx;
        }

        /// <summary>0x442D38.</summary>
        static void PlaceGroup(SideRec s, int grp, int start, int count, int def, bool poolB, int total, int form, int xoff,
                               int zflag, int init34, ref int counter)
        {
            for (int k = 0; k < count; k++)
            {
                SlotPos(form, start + k, grp, xoff, out int sx, out int sy);
                Transform(sx, sy, total, s == S0, s.Mode68, out int x, out int y);
                while (Grid.CellUnit(x, y) != null)                                         // 0x43AF7A
                {
                    if (x < 2) x += 0x20;
                    if (x > 0x6F) x -= 0x20;
                    x = x < 0x36 ? x - 1 : x + 1;
                }
                if (counter >= SideRec.MaxUnits) return;   // [I] the original would overrun the record array
                var u = s.Units[counter];
                u.Side = s;
                CreateUnitObj(x, y, def, zflag, u);
                u.Index = counter; u.Group = grp; u.ForceBit = s.Gen.UseForce; u.ActionT = init34;
                Battlefield.SyncUnitOrder(u);
                u.Flags |= poolB ? UF.PoolB : UF.PoolA;
                counter++;
            }
        }

        /// <summary>0x442A1A.</summary>
        public static Obj CreateUnitObj(int x, int y, int def, int zflag, Unit u)
        {
            if (!Grid.CellFree(x, y)) Debug.Log($"無法產生士兵，x={x} y={y}");
            u.X = u.PrevX = x; u.Y = u.PrevY = y; u.Flags = 0;
            Grid.SetCell(x, y, u);
            u.F28 = u.ActionT = u.ScanT = u.Hold = 0;
            Grid.CellToPixel(x, y, out int px, out int py);
            var o = Objects.Create(px, py, 0, zflag, def);
            u.Link(o);
            return o;
        }

        /// <summary>0x442B08: body, then weapon and horse attached to it through Obj+0x74.</summary>
        static void PlaceGeneral(int x, int y, int zflag, SideRec s, General gen)
        {
            bool side1 = s.Side != S0;
            int body = BodyDef(gen.Type - 1, ItemWeaponType(gen.Weapon), side1);
            int wDef = ItemWeaponObject(gen.Weapon), hDef = ItemWeaponObject(gen.Horse);
            s.X = s.PrevX = x; s.Y = s.PrevY = y; s.Flags = 0;
            Grid.SetCell(x, y, s);
            s.F28 = 0; s.ScanT = 0;
            Grid.CellToPixel(x, y, out int px, out int py);
            var b = Objects.Create(px, py, 0, zflag, body);
            s.Link(b);
            foreach (int d in new[] { wDef, hDef })
            {
                var o = Objects.Create(px, py, 0, zflag, d);
                if (o != null) o.Link = Objects.IdOf(b);
            }
        }

        // ---- S3.7 morale desertion ----------------------------------------------------------------------------

        /// <summary>0x43A14D: 6·Spirit ticks (at least 24) below 51 Spirit, else -1 (never fires).</summary>
        public static int DesertInterval(SideRec s)
        {
            int v = s.Gen?.Spirit ?? 0;
            if (v >= 51) return -1;
            if (v < 4) v = 4;
            return v * 120 / 20;
        }

        /// <summary>0x4440AA.</summary>
        public static void DesertTick()
        {
            for (int i = 0; i < 2; i++)
            {
                if (--DesertCd[i] != 0) continue;
                var s = Battlefield.SideByIndex(i);
                DesertCd[i] = DesertInterval(s);
                Desert(s);
            }
        }

        /// <summary>0x443F4B: one random soldier turns round and runs off the field.</summary>
        public static void Desert(SideRec s)
        {
            int h = Battlefield.RandomSoldier(Battlefield.IndexOf(s));
            var o = Objects.FromId(h);
            if (!(o?.User is Unit u)) return;
            if ((u.Flags & 0xE001) != 0) return;
            o.Dir = s == S0 ? 0 : Battlefield.FaceLeft;
            s.Alive--;
            Battlefield.SetVelPolar(o, o.Dir, 4, 0);
            Grid.SetCell(u.X, u.Y, null);
            u.Flags |= UF.Dead;
            o.Handler(o, 0x10001, 0);
            o.Life = 0x4B0;
            o.Flags |= 0x10000000;
        }

        // ---- S3.8 time limit and end of battle -----------------------------------------------------------------

        /// <summary>0x443CA8: retreat bits are ignored once a general has fallen.</summary>
        public static void AddResult(int f)
        {
            if (((f & 1) == 0 && (f & 2) == 0) || ((Result & 4) == 0 && (Result & 8) == 0)) Result |= f;
        }

        /// <summary>0x443CF5 (builtin 0x4209C3): a script decides the battle.</summary>
        public static void ScriptDecides(int side)
        {
            AddResult(side != 0 ? 0x100 : 0x200);
            AddResult(0x1000);
        }

        /// <summary>The single result code of 0x44411B.</summary>
        public static int Resolve(int r)
        {
            if ((r & 4) != 0 && (r & 8) != 0) return 0x10;
            if ((r & 4) != 0) return 4;
            if ((r & 8) != 0) return 8;
            if ((r & 0x100) != 0) return 0x100;
            if ((r & 0x200) != 0) return 0x200;
            if ((r & 1) != 0 && (r & 2) != 0) return 0x10;
            if ((r & 1) != 0) return 1;
            if ((r & 2) != 0) return 2;
            return 0x10;
        }

        /// <summary>0x443D29: survivors back into the general, clamped to the caps.</summary>
        public static void WriteBack(SideRec s)
        {
            int a = 0, b = 0;
            for (int i = 0; i < s.Used; i++)
            {
                var u = s.Units[i];
                if ((u.Flags & UF.Dead) != 0) continue;
                if ((u.Flags & UF.PoolB) != 0) b++; else a++;
            }
            if (s.Gen == null) return;
            s.Gen.Infantry = (short)Math.Min(a, (int)s.Gen.InfantryMax);
            s.Gen.Cavalry = (short)Math.Min(b, (int)s.Gen.CavalryMax);
        }

        /// <summary>0x443F2A: elapsed time units 0..99.</summary>
        public static int Elapsed => (TimeLimit - TimeLeft) / 0x78;

        /// <summary>0x44411B: desertion, the clock, and the decided-battle sequence (script 0x38).</summary>
        public static void EndTick()
        {
            DesertTick();
            if (--TimeLeft < 1) { TimeLeft = 0; AddResult(0x1000); }
            if ((Result & 0x1000) != 0)
            {
                int res = Resolve(Result);
                Result = res;
                WriteBack(S1); WriteBack(S0);
                Scripted = 1;
                Script.Vm.G[7] = Script.Val.Ref(S0.Gen); Script.Vm.G[8] = Script.Val.Ref(S1.Gen);
                Battlefield.RunScript(null, 0x38, res);
            }
            if ((Cheat & 2) != 0) { TimeLeft = TimeLimit; CheatRegen(S0); CheatRegen(S1); }
        }

        /// <summary>0x443E01 (cheat 2 only): regen and the AI's automatic gauge use.</summary>
        static void CheatRegen(SideRec s)
        {
            var g = s.Gen; if (g == null) return;
            g.MaxMP = 99;
            g.HP = (short)Math.Min(g.HP + 1, (int)g.MaxHP);
            g.MP = (short)Math.Min(g.MP + 1, (int)g.MaxMP);
            s.Gauge = Math.Min(s.Gauge + 1000, SideRec.GaugeFull);
            if (!Battlefield.CanAutoSkill(s)) return;
            if (s.Alive < 0x33) { Battlefield.RunBattleScript(s, 700, 0); return; }
            if (Rng.Rand(0x10) != 0) return;
            int id = Rng.Rand(0x78);
            if (Battlefield.MagicScript(id) != 0 && Battlefield.CanAffordMagic(g, id)) Battlefield.CastMagic(s, g, id);
        }

        /// <summary>The hand-back to war prep (0x447424 reads 0x443CEB and 0x443F2A).</summary>
        public static void HandBack()
        {
            War.ResultCode = Result;
            War.BattleTimer = Elapsed;
        }
    }
}
