namespace Sango2.Game.Model
{
    /// <summary>
    /// Entering the palace (state 3) at a new year: 0x4238AF YearAdvance → 0x423885 YearEnd.
    /// See SPEC_COMMANDS D1.5–D1.7 and SPEC_DATA_MODEL §5.3.
    /// </summary>
    public static class YearEnd
    {
        /// <summary>Called for each king with a valid ruler (0x402711, strategic AI). Ported with SPEC_AI.</summary>
        public static System.Action<Scenario, King> KingYearAi;

        /// <summary>0x4238AF.</summary>
        public static void Advance(GameState st)
        {
            if (!st.YearEndPending) return;
            st.Sc.Year++;
            Run(st);
            st.YearEndPending = false;
        }

        /// <summary>0x423885.</summary>
        static void Run(GameState st)
        {
            var sc = st.Sc;
            AppearAndRetire(st);                                         // 0x423681
            foreach (var g in sc.Generals) g.Flags &= ~1u;               // 0x423765: "acted this year"
            foreach (var k in sc.Kings.ToArray())                         // 0x4237A6
                if (Rules.IsRuler(k.Ruler)) KingYearAi?.Invoke(sc, k);
            if (!st.FirstPalace) CityIncome(sc);                          // 0x423824
        }

        /// <summary>0x423824: every city except passes; no cap.</summary>
        public static void CityIncome(Scenario sc)
        {
            foreach (var c in sc.Cities)
                if (c.Flags != 2) c.Money += 2250 + c.Population * 75 / 10000;
        }

        static readonly int[] AppearOdds = { 3, 7, 9, 8, 12 };   // 0x48A238

        /// <summary>0x423681: generals appear (未 → 野) and free generals whose era POS is empty leave.</summary>
        static void AppearAndRetire(GameState st)
        {
            var sc = st.Sc;
            int era = Rules.EraFromYear(sc.Year);
            st.BloodJoins.Clear();                                        // 0x4A6888 = 0
            int odds = AppearOdds[era & 0xFFFF];
            foreach (var g in sc.Generals.ToArray())
            {
                if (g.Status != GenStatus.Free && g.Status != GenStatus.NotYet) continue;
                var c = sc.CityById((short)g.Pos[era & 0xFFFF]);
                bool trigger = (g.Status == GenStatus.NotYet && c != null) || (g.Status == GenStatus.Free && c == null);   // 0x4230AC
                if (!trigger) continue;
                if ((era & 0x10000) != 0 || Rng.Rand(odds) == 0) Place(st, g, c);
            }
        }

        static void Place(GameState st, General g, City c)   // 0x4235EA
        {
            if (c == null)
            {
                Scenario.LeaveFreeCity(g);
                g.City = null;
                g.Status = GenStatus.Gone;
            }
            else if (g.City == null && g.Blood != null) BloodJoin(st, g);   // 0x423476
            else
            {
                Scenario.SetFreeInCity(g, c);
                g.Status = GenStatus.Free;
            }
        }

        /// <summary>0x423476: a general with a BLOOD relative joins the relative's king.</summary>
        static void BloodJoin(GameState st, General g)
        {
            var rel = g.Blood;
            if (rel == null || rel.Status != GenStatus.Employed || rel.King == null) return;
            var k = rel.King;
            City target;
            if (rel.City != null) target = rel.City;
            else if (k.Ruler?.City != null) target = k.Ruler.City;
            else
            {
                if (k.Cities.Count == 0) return;
                target = k.Cities[Rng.Rand(k.Cities.Count)];             // 0x40127E list order
            }
            Scenario.SetFreeInCity(g, target);
            g.Status = GenStatus.Free;
            Employ(st.Sc, st.Player, k, g, target);                       // 0x4230ED
            if (k == st.Player) Rules.ResetToLevel1(g);                   // port: joining relatives of ours start at level 1
            else RecruitExp(st.Player, g);                                // 0x426B44
            if (k == st.Player)
            {
                st.BloodJoins.Add((g, rel));                              // 0x4A68E8 table; script 10 (0x41F740)
                st.BloodJoinScriptPending = true;                         // 0x4A64B4 = 1
            }
        }

        /// <summary>0x4230ED: employ in the target city if it has room, else (AI only) the first own city with room.</summary>
        public static void Employ(Scenario sc, King player, King k, General g, City c)
        {
            if (g == null || c == null) return;
            if (CountEmployed(c) < c.Capacity) { EmployIn(sc, k, g, c); return; }
            if (k != player)
                foreach (var oc in sc.Cities)                              // 0x4011AE(k, mask 1): own cities, FLAGS != 1
                {
                    if (oc.Flags == 1 || oc.Owner != k) continue;
                    if (CountEmployed(oc) < oc.Capacity) { EmployIn(sc, k, g, oc); return; }
                }
            EmployIn(sc, k, g, c);
        }

        static void EmployIn(Scenario sc, King k, General g, City c)
        {
            Scenario.LeaveFreeCity(g);                                    // 0x406FA9
            Scenario.JoinCity(g, c);
            g.Status = GenStatus.Employed; g.PrevKing = g.King; g.Flags |= 1;   // 0x406F3F
            var t = TroopOps.CreateInCity(sc, g, c);                     // 0x412099
            if (t != null) { t.Strategist = g; TroopOps.SetKing(t, k); }  // 0x4390AF, 0x438909
        }

        /// <summary>0x405540(c, 1): employed members of a city.</summary>
        public static int CountEmployed(City c)
        {
            int n = 0;
            foreach (var g in c.Members) if (g.Status == GenStatus.Employed) n++;
            return n;
        }

        /// <summary>
        /// 0x426B44: a newly joined general gets EXP from the player's top third (by EXP) —
        /// average × 3 / 4 × (90 + Rand(30)) / 100 — then levels up silently. Uses the PLAYER's generals even for AI joins.
        /// </summary>
        public static void RecruitExp(King player, General g)
        {
            var l = Lists.KingGenerals(player, 1, 2);
            int n = l.Count / 3;
            if (n < 2) n = 1;
            int sum = 0;
            for (int i = 0; i < n && i < l.Count; i++) sum += l[i].Exp;   // the original reads list[i] even if the list is empty
            int v = sum / n * 3;
            int r = Rng.Rand(0x1E);
            g.Exp = (r + 0x5A) * ((v + ((v >> 31) & 3)) >> 2) / 100;
            while (Rules.CanLevelUp(g))
            {
                Rules.LevelUpOnce(g);
                g.Infantry = g.InfantryMax; g.Cavalry = g.CavalryMax;
                g.HP = g.MaxHP; g.MP = g.MaxMP;
            }
        }
    }
}
