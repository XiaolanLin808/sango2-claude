using System;
using System.Collections.Generic;
using Sango2.Game.Script;

namespace Sango2.Game.Model
{
    /// <summary>
    /// Domestic rules (SPEC_COMMANDS D1.8, D1.10, D2.4–D2.12): search, recruit, item pick, develop, autonomy,
    /// item use, and the per-king yearly AI 0x402711.
    /// </summary>
    public static class Domestic
    {
        /// <summary>Message box hook (0x4347B6 slot 0): (face general, Big5 text).</summary>
        public static Action<General, byte[]> Message = (g, t) => { };
        /// <summary>SearchTalk hook: script 5 with G[7..9] already set; arg = the result code.</summary>
        public static Action<int> SearchTalk = r => { };

        /// <summary>0x4BD5B8: the general found by the last search (not cleared).</summary>
        public static General Found;

        static GameState St => Session.State;
        static GameDb Db => Session.Db;

        public static byte[] Trim(byte[] b)
        {
            if (b == null) return Array.Empty<byte>();
            int n = Array.IndexOf(b, (byte)0); if (n < 0) return b;
            var r = new byte[n]; Array.Copy(b, r, n); return r;
        }

        // 0x48B2E8 / 0x48B2FC / 0x48B314 / 0x48B33C / 0x48B354 / 0x48B3A0.. / 0x48B3EC
        public static readonly byte[] FoundItem = new byte[] { 0xA7, 0xE4, 0xA8, 0xEC, 0xAA, 0xAB, 0xAB, 0x7E, 0x25, 0x73, 0xA1, 0x43, 0x25, 0x25, 0x4B, 0x25, 0x25 } /* 找到物品%s。%%K%% */;
        public static readonly byte[] Joined = new byte[] { 0x25, 0x73, 0xB1, 0x4E, 0xAD, 0x78, 0xA5, 0x5B, 0xA4, 0x4A, 0xA7, 0xDA, 0xA4, 0xE8, 0xA1, 0x43, 0x25, 0x25, 0x4B, 0x25, 0x25 } /* %s將軍加入我方。%%K%% */;
        public static readonly byte[] NoOne = new byte[] { 0xA8, 0x53, 0xA6, 0xB3, 0xA5, 0x69, 0xA5, 0x48, 0xB0, 0xF5, 0xA6, 0xE6, 0xA9, 0x52, 0xA5, 0x4F, 0xAA, 0xBA, 0xAA, 0x5A, 0xB1, 0x4E, 0xA1, 0x43, 0x25, 0x4B, 0x25 } /* 沒有可以執行命令的武將。%K% */;
        public static readonly byte[] NoAutonomy = new byte[] { 0xA8, 0x53, 0xA6, 0xB3, 0xB3, 0x5D, 0xA9, 0x77, 0xA6, 0xDB, 0xAA, 0x76, 0xAA, 0xBA, 0xAB, 0xB0, 0xA5, 0xAB, 0x21, 0x21, 0x25, 0x4B, 0x25 } /* 沒有設定自治的城市!!%K% */;
        public static readonly byte[] AutonomyDone = new byte[] { 0xB0, 0xF5, 0xA6, 0xE6, 0xAB, 0xB0, 0xA5, 0xAB, 0xA6, 0xDB, 0xAA, 0x76, 0xA7, 0xB9, 0xB2, 0xA6, 0x21, 0x21, 0x25, 0x4B, 0x25 } /* 執行城市自治完畢!!%K% */;
        static readonly byte[] DevCity = new byte[] { 0x25, 0x73, 0xAB, 0xB0 } /* %s城 */, DevName = new byte[] { 0x25, 0x73 } /* %s */, DevPop = new byte[] { 0xA4, 0x48, 0xA4, 0x66, 0xBC, 0x57, 0xA5, 0x5B, 0x25, 0x64, 0xA4, 0x48, 0x20 } /* 人口增加%d人  */, DevDef = new byte[] { 0xA8, 0xBE, 0xBF, 0x6D, 0xA4, 0x4F, 0xBC, 0x57, 0xA5, 0x5B, 0x25, 0x64, 0xA1, 0x43 } /* 防禦力增加%d。 */, Wait = new byte[] { 0x25, 0x4B, 0x25 } /* %K% */;
        public static readonly byte[] Saturated = new byte[] { 0x25, 0x73, 0xAB, 0xB0, 0xA4, 0x77, 0xB8, 0x67, 0xA4, 0x48, 0xA4, 0x66, 0xB9, 0xA1, 0xA9, 0x4D, 0xA1, 0x42, 0xA8, 0xBE, 0xBF, 0x6D, 0xA4, 0x4F, 0xB3, 0xCC, 0xB0, 0xAA, 0xA4, 0x46, 0xA1, 0x43, 0x25, 0x25, 0x4B, 0x25, 0x25 } /* %s城已經人口飽和、防禦力最高了。%%K%% */;

        // ---- helpers ---------------------------------------------------------------------------------------------

        /// <summary>0x4687A0 on a fixed list (no negative weights).</summary>
        static int Weighted(params int[] w)
        {
            if (w.Length == 0 || w[0] < 0) return -1;
            int sum = 0; foreach (var x in w) sum += x;
            int r = Rng.Rand(sum);
            for (int i = 0; i < w.Length; i++) { if (r < w[i]) return i; r -= w[i]; }
            return -1;
        }

        /// <summary>Table 0x48A260: rows 1..5 are {50, 30, 20, 33, 66}; row 0 is zeros.</summary>
        static int[] SearchRow(int rate) => rate >= 1 && rate <= 5 ? new[] { 50, 30, 20, 33, 66 } : new int[5];

        public static void StoreInc(King k, int id) { if (k != null && id > 0 && id < 0x100 && ++k.Store[id] > 99) k.Store[id] = 99; }   // 0x409793
        public static void StoreDec(King k, int id) { if (k != null && id > 0 && id < 0x100 && k.Store[id] > 0) k.Store[id]--; }          // 0x4097EA

        // ---- search ----------------------------------------------------------------------------------------------

        /// <summary>0x426D8C.</summary>
        public static int SearchOnce(City city, General gen)
        {
            var T = SearchRow(city.Rate);
            int kind = T[0] == 0 ? -1 : Weighted(T[0], T[1], T[2]);
            int result = 0;
            if (kind == 0)
            {
                var nb = new List<City>();
                for (int i = 0; i < 9; i++) { var c = Scenario.Neighbor(city, i); if (c == null) break; if (c.Flags != 1) nb.Add(c); }   // 0x4010C6(0xFF)
                int n = nb.Count, tries = 0;
                City src;
                do
                {
                    int k = Rng.Rand(n + 2);
                    src = k < 2 ? city : nb[k - 2];
                    tries++;
                } while (src.FreeGenerals.Count == 0 && tries < n + 2);
                var free = new List<General>();
                foreach (var g in St.Sc.Generals) if (g.City == src && g.Status == GenStatus.Free) free.Add(g);   // 0x405F38(src, 8, 0)
                if (free.Count == 0)
                {
                    Weighted(T[4], T[3]);   // discarded draw
                    kind = 1;
                }
                else
                {
                    int k = Rng.Rand(free.Count + 1);
                    if (k != free.Count) { Found = free[k]; result = Recruit(city, gen, free[k]); }
                }
            }
            if (kind == 1)
            {
                int id = PickItem(gen);
                StoreInc(gen.King, id);
                result = id | 0x1000;
            }
            return result;
        }

        /// <summary>0x426C69.</summary>
        public static int Recruit(City city, General searcher, General cand)
        {
            var my = searcher.King; var lk = cand.LoyalKing;
            if (lk != null)
            {
                if (lk == my) { Join(my, cand, city); return 0x11; }
                if (lk.Ruler.King == lk) return 0x13;
                if (lk.Ruler.King == my) { Join(my, cand, city); return 0x10; }
            }
            int w = 60; if (cand.Int > 90) w = 60 + cand.Int - 90;
            if (Weighted(w, 40) == 0) { Join(my, cand, city); return 0x10; }
            return 0x12;
        }

        static void Join(King k, General g, City c)
        {
            YearEnd.Employ(St.Sc, St.Player, k, g, c);   // 0x4230ED
            if (k == St.Player) Rules.ResetToLevel1(g);    // port: our searched recruits start at level 1 (surrendered captives keep theirs)
            else YearEnd.RecruitExp(St.Player, g);         // 0x426B44
        }

        /// <summary>0x408EE2.</summary>
        public static int PickItem(General gen)
        {
            var w = new int[128];
            int sum = 0;
            for (int id = 0; id < 128; id++)
            {
                var it = Db.Item(id);
                int L = gen.Level, lv = it.Level, R = it.Rate, v;
                if ((it.Flags & 2) != 0 && it.Owned == 1) v = 0;
                else if (it.SearchType == 1)
                {
                    if (L < lv - 4 || L > lv + 4) v = 0;
                    else { int d = Math.Abs(L - lv); v = d == 0 ? R : R / d; }
                }
                else if (it.SearchType == 2)
                {
                    if (L < lv - 4) v = 0;
                    else if (L < lv) v = R / Math.Abs(L - lv);
                    else v = R;
                }
                else v = R;
                w[id] = (short)v; sum += w[id];
            }
            int r = Rng.Rand(sum), pick = -1;
            for (int id = 0; id < 128; id++) { if (r < w[id]) { pick = id; break; } r -= w[id]; }
            if (pick >= 0 && pick < 0x80) Db.Item(pick).Owned = 1;   // 0x408EA6
            return pick;
        }

        /// <summary>0x426F2C; mode 1 = player 搜索, 2 = autonomy.</summary>
        public static void SearchAndReport(General gen, int mode)
        {
            int res = SearchOnce(gen.City, gen);
            if ((res & 0x1000) == 0)
            {
                if (mode == 1)
                {
                    Vm.G[7] = Val.Ref(gen);
                    Vm.G[8] = Val.Ref(gen.King?.Ruler);
                    Vm.G[9] = Val.Ref(Found);
                    SearchTalk(res);
                }
                else if (res == 0x10 || res == 0x11) Message(gen, Big5Printf.Format(Joined, Trim(Found?.Name)));
            }
            else if (mode == 1)
            {
                int id = res & ~0x1000;
                var it = Db.Item(id >= 0 && id < 0x80 ? id : 0);
                Message(gen, Big5Printf.Format(FoundItem, Trim(it?.Name)));
            }
        }

        // ---- develop ---------------------------------------------------------------------------------------------

        /// <summary>0x427A84.</summary>
        public static int DevelopPopulation(City c, General g)
        {
            if (c.Flags == 2 || c.Population >= 1000000) return 0;
            var gov = c.Governor;
            int inc = Rng.Rand(3000) + g.Int * 1000 / 10;
            inc += inc * ((gov?.Int ?? 0) - 70) * 2 / 300;   // [I] the original reads a NULL governor's INT
            c.Population += inc; if (c.Population > 999999) c.Population = 1000000;
            c.Limit82 = Math.Min(c.Population / 2500 + 110, 600);
            Scenario.UpdateCapacity(c);
            return inc;
        }

        /// <summary>0x427947.</summary>
        public static int DevelopDefense(City c, General g)
        {
            if (c.Defense >= 999) return 0;
            var gov = c.Governor;
            int inc = Rng.Rand(12) + g.Str * 4 / 10;
            inc += inc * ((gov?.Int ?? 0) - 70) * 2 / 300;
            c.Defense += inc; if (c.Defense > 998) c.Defense = 999;
            return inc;
        }

        /// <summary>0x427B9E; mode 1 reports, 0 (autonomy) is silent.</summary>
        public static void Develop(General g, int mode)
        {
            var c = g.City;
            int p = DevelopPopulation(c, g), d = DevelopDefense(c, g);
            if ((p != 0 || d != 0) && mode == 1)
            {
                var buf = new List<byte>(Big5Printf.Format(c.Flags == 2 ? DevCity : DevName, Trim(c.Name)));
                if (p != 0) buf.AddRange(Big5Printf.Format(DevPop, p));
                if (d != 0) buf.AddRange(Big5Printf.Format(DevDef, d));
                buf.AddRange(Wait);
                Message(g, buf.ToArray());
            }
        }

        /// <summary>D2.11: 開發 is offered while the city is not saturated.</summary>
        public static bool CanDevelop(City c) => c.Population < 1000000 || c.Defense < 999;

        // ---- autonomy --------------------------------------------------------------------------------------------

        /// <summary>0x427701.</summary>
        public static void Autonomy(King k)
        {
            bool any = false;
            foreach (var c in k.Cities) if (c.Autonomy != 0) { any = true; break; }   // 0x4276C5
            if (!any) { Message(k.Ruler, NoAutonomy); return; }
            foreach (var c in k.Cities.ToArray())
            {
                if (c.Autonomy == 0) continue;
                int dev, search;
                switch (c.Autonomy)
                {
                    case 1: dev = 20; search = 80; break;
                    case 2: dev = 80; search = 20; break;
                    case 4: dev = Rng.Rand(60) + 20; search = 100 - dev; break;
                    default: dev = 50; search = 50; break;
                }
                foreach (var g in c.Members.ToArray())
                {
                    if ((g.Flags & 1) == 0)
                    {
                        if (Rng.Rand(dev + search) < dev) Develop(g, 0);
                        else SearchAndReport(g, 2);
                    }
                    g.Flags |= 1;
                }
            }
            Message(k.Ruler, AutonomyDone);
        }

        // ---- items -----------------------------------------------------------------------------------------------

        /// <summary>0x408E0E.</summary>
        public static bool CanEquip(General g, int id)
        {
            if (id < 0 || id >= 0x80 || g == null) return false;
            var it = Db.Item(id);
            if (g.Level < it.Level) return false;
            if ((g.ForceMask & (uint)it.Force) != 0) return false;
            if ((g.BattleArrays & (uint)it.Battle) != 0) return false;
            if (it.Loyal != 0 && Rules.IsRuler(g)) return false;
            return true;
        }

        /// <summary>0x408BDC.</summary>
        public static void Unequip(General g, int id)
        {
            if (id < 0 || id >= 0x80 || g == null) return;
            var it = Db.Item(id);
            g.Str -= it.Str; g.Int -= it.Int; g.MaxHP -= it.MaxHP; g.MaxMP -= it.MaxMP;
            g.HP -= it.HP; g.MP -= it.MP; g.Spirit -= it.Spirit; g.Loyalty -= it.Loyal; g.Tire -= it.Tire; g.Speed -= it.Speed;
            if (g.MaxHP < g.HP) g.HP = g.MaxHP; if (g.HP < 1) g.HP = 1;
            if (g.MaxMP < g.MP) g.MP = g.MaxMP; if (g.MP < 1) g.MP = 1;
            g.Spirit = C100(g.Spirit); g.Loyalty = C100(g.Loyalty); g.Tire = C100(g.Tire);
            if ((it.Flags & 0x10) != 0) g.Weapon = 0;
            else if ((it.Flags & 0x20) != 0) g.Horse = 0;
            else if ((it.Flags & 0x40) != 0) g.Thing = 0;
        }

        static short C100(short v) => v > 100 ? (short)100 : v < 0 ? (short)0 : v;

        /// <summary>0x406FEB.</summary>
        public static void UnequipSlot(General g, int cat)
        {
            if ((cat & 0x10) != 0) Unequip(g, g.Weapon);
            else if ((cat & 0x20) != 0) Unequip(g, g.Horse);
            else if ((cat & 0x40) != 0) Unequip(g, g.Thing);
        }

        static void Equip(General g, int id) => Rules.Equip(Db, g, id, null);

        /// <summary>0x424509: use or equip item <paramref name="id"/> from the king's store (0 = take off the thing).</summary>
        public static void UseItem(King k, General g, int id)
        {
            if (id == 0)
            {
                if (g.Thing != 0) { StoreInc(k, g.Thing); UnequipSlot(g, 0x40); }
                return;
            }
            if (!CanEquip(g, id)) return;
            var it = Db.Item(id);
            if ((it.Flags & 1) != 0) { Equip(g, id); StoreDec(k, id); return; }
            int cat = it.Flags & 0xF0;
            int old = (cat & 0x10) != 0 ? g.Weapon : (cat & 0x20) != 0 ? g.Horse : (cat & 0x40) != 0 ? g.Thing : 0;
            if (old == 0) { Equip(g, id); StoreDec(k, id); return; }
            UnequipSlot(g, cat); Equip(g, id); StoreInc(k, old); StoreDec(k, id);
        }

        // ---- yearly AI 0x402711 ----------------------------------------------------------------------------------

        /// <summary>0x402711: 0x402004, 0x402128, 0x40221F, 0x4024F8.</summary>
        public static void KingYear(Scenario sc, King k)
        {
            var player = St.Player;
            DomesticAi(k, player);
            ExpPush(k, player);
            ExpCatchUp(k, player);
            AutoEquip(k, player);
        }

        static void DomesticAi(King k, King player)   // 0x402004
        {
            if (k == player) return;
            foreach (var g in Lists.KingGenerals(k, 1, 0))
            {
                if (g.City == null) continue;
                int s = g.Str, i = g.Int, choice;
                if (s < 0 || i < 0) choice = s < 0 ? (i >= 0 ? 2 : 0) : 1;
                else choice = (Rng.Next() & 1) != 0 ? 1 : 2;
                if (choice == 1) SearchOnce(g.City, g);
                if (choice == 2) { DevelopPopulation(g.City, g); DevelopDefense(g.City, g); }
            }
        }

        static void ExpPush(King k, King player)   // 0x402128
        {
            if (k == player) return;   // port: the player's generals get no year-end exp
            int pc = player.YearCounter, pn = KingStats.CountEmployed(player);
            int kc = k.YearCounter, kn = KingStats.CountEmployed(k);
            if (pn == 0 || kn == 0) return;
            int t = (int)((uint)((Rng.Rand(35) + 100) * (pc * kn / pn)) / 100);
            if (kc >= t) return;
            foreach (var g in k.Generals.ToArray())
            {
                if (g.Status != GenStatus.Employed) continue;
                g.Exp += (Rng.Rand(40) + 80) * ((t - kc) / kn) / 100;
                Rules.LevelUp(g, player, false, null);
            }
        }

        static void ExpCatchUp(King k, King player)   // 0x40221F
        {
            if (k == player) return;   // port: the player's generals get no year-end exp
            if (player.Generals.Count == 0) return;
            var L = Lists.KingGenerals(player, 1, 2);
            int n = L.Count / 2; if (n < 2) n = 1;
            int m = Math.Min(n, 10), sum = 0;
            for (int i = 0; i < m && i < L.Count; i++) sum += L[i].Exp;
            int avg = sum / m;
            foreach (var g in k.Generals.ToArray())
            {
                if (g.Status != GenStatus.Employed || g.Exp >= avg) continue;
                g.Exp += (avg - g.Exp) / 2;
                Rules.LevelUp(g, player, false, null);
            }
        }

        static void AutoEquip(King k, King player)   // 0x4024F8
        {
            if (k == player) return;
            foreach (var g in Lists.KingGenerals(k, 1, 2))
                for (int id = 127; id >= 0; id--)
                {
                    if (k.Store[id] == 0) continue;
                    int cat = Db.Item(id).Flags & 0xF0, old;
                    bool better;
                    if ((cat & 0x10) != 0) { better = g.Weapon < id; old = g.Weapon; }
                    else if ((cat & 0x20) != 0) { better = g.Horse < id; old = g.Horse; }
                    else if ((cat & 0x40) != 0) { better = g.Thing < id; old = g.Thing; }
                    else continue;
                    if (better && CanEquip(g, id))
                    {
                        UnequipSlot(g, cat); Equip(g, id);
                        StoreInc(k, old); StoreDec(k, id);
                    }
                }
        }
    }
}
