namespace Sango2.Game.Model
{
    /// <summary>Derived values and small rules from Sango2.exe (formulas verbatim, C integer arithmetic).</summary>
    public static class Rules
    {
        /// <summary>Experience needed for a level (0x409EE0).</summary>
        public static int ExpForLevel(int level) =>
            level < 100 ? ((level - 1) * 0x89 - 0x22) * level / 2 + 0x11 : 9999999;

        /// <summary>Level from experience (0x409F73). Note it can return -1 for exp &lt; 17.</summary>
        public static int LevelFromExp(int exp)
        {
            for (int l = 0; l <= 0x62; l++)
                if (exp < ExpForLevel(l)) return l - 1;
            return 99;
        }

        /// <summary>Whether the general has enough experience for the next level (0x409F0F).</summary>
        public static bool CanLevelUp(General g) =>
            g != null && g.Level < 99 && g.Exp >= ExpForLevel(g.Level + 1);

        /// <summary>Max HP (0x40A020).</summary>
        public static int MaxHP(General g)
        {
            int v = g.BaseHP + g.Level * 2 * g.Str / 100;
            if (v < g.BaseHP) v = g.BaseHP;
            return v < 0x8000 ? v : 0x7FFF;
        }

        /// <summary>Max MP (0x40A098).</summary>
        public static int MaxMP(General g)
        {
            int m = g.Int < g.Str ? (g.Str + g.Int) / 2 : g.Int;
            int v = g.BaseMP + g.Level * 2 * m / 100;
            if (v < g.BaseMP) v = g.BaseMP;
            return v < 0x8000 ? v : 0x7FFF;
        }

        /// <summary>Soldier pool A (0x409FB6).</summary>
        public static int SoldiersA(General g) => g.Level < 20 ? g.Level * 5 : 100;

        /// <summary>Soldier pool B (0x409FD8).</summary>
        public static int SoldiersB(General g)
        {
            int v = (g.Level - 20) * 5;
            if (v < 0) v = 0;
            return v > 100 ? 100 : v;
        }

        /// <summary>
        /// 0x40F23C: one level. Caps rise; current soldiers are only clamped (infantry over the cap moves to cavalry);
        /// max HP/MP keep their item bonus; current HP/MP do not change.
        /// </summary>
        public static void LevelUpOnce(General g)
        {
            int oHP = g.MaxHP, cHP = MaxHP(g), oMP = g.MaxMP, cMP = MaxMP(g);
            g.Level++;
            g.InfantryMax = (short)SoldiersA(g);
            g.CavalryMax = (short)SoldiersB(g);
            if (g.InfantryMax < g.Infantry) g.Cavalry += (short)(g.Infantry - g.InfantryMax);
            if (g.Infantry > g.InfantryMax) g.Infantry = g.InfantryMax;
            if (g.Cavalry > g.CavalryMax) g.Cavalry = g.CavalryMax;
            g.MaxHP = (short)(MaxHP(g) + (oHP - cHP));
            g.MaxMP = (short)(MaxMP(g) + (oMP - cMP));
            LearnSkills(g, g.Level);
        }

        /// <summary>
        /// 0x40F3C6: level up while possible. <paramref name="onLevel"/>(g, hpGain, mpGain) is called per level for the
        /// player's generals when showMsg (the message box text is built by the UI).
        /// </summary>
        public static void LevelUp(General g, King player, bool showMsg, System.Action<General, int, int> onLevel)
        {
            while (CanLevelUp(g))
            {
                int hp0 = g.MaxHP, mp0 = g.MaxMP;
                LevelUpOnce(g);
                if (g.King == player && showMsg) onLevel?.Invoke(g, g.MaxHP - hp0, g.MaxMP - mp0);
            }
        }

        /// <summary>Port addition: a recruit of ours starts over at level 1 (caps, skills and gauges recomputed; item bonuses kept).</summary>
        public static void ResetToLevel1(General g)
        {
            int oHP = g.MaxHP, cHP = MaxHP(g), oMP = g.MaxMP, cMP = MaxMP(g);
            g.Level = 1; g.Exp = ExpForLevel(1);
            g.InfantryMax = (short)SoldiersA(g); g.CavalryMax = (short)SoldiersB(g);
            g.Infantry = g.InfantryMax; g.Cavalry = g.CavalryMax;
            g.MaxHP = (short)(MaxHP(g) + (oHP - cHP)); g.MaxMP = (short)(MaxMP(g) + (oMP - cMP));
            g.HP = g.MaxHP; g.MP = g.MaxMP;
            System.Array.Clear(g.Skills, 0, g.Skills.Length); System.Array.Clear(g.WiseSkills, 0, g.WiseSkills.Length);
            LearnSkills(g, 1);
        }

        /// <summary>Learned skills for levels 1..level (0x40A183 / 0x40A227).</summary>
        public static void LearnSkills(General g, int level)
        {
            Learn(g.SkillTable, g.Skills, level);
            Learn(g.WiseSkillTable, g.WiseSkills, level);
        }

        static void Learn(byte[] table, byte[] learned, int level)
        {
            int n = 0;
            for (int l = 1; l <= level && n < 8; l++)
            {
                byte id = 0;
                for (int i = 0; i < 8; i++) if (table[i * 2] == l) { id = table[i * 2 + 1]; break; }
                if (id != 0) learned[n++] = id;
            }
        }

        /// <summary>Whether the general is his king's ruler (0x40975E).</summary>
        public static bool IsRuler(General g) => g?.King != null && g == g.King.Ruler;

        /// <summary>
        /// Equip an item (0x4088FA). Applies only if item level ≤ general level. <paramref name="notify"/> receives the
        /// side messages the original shows for Force/Battle/Loyal items (0x408818 / 0x408865 / 0x4088B2); pass null
        /// while loading, where the original's message helpers would dereference unset pointers.
        /// </summary>
        public static void Equip(GameDb db, General g, int id, System.Action<General, string, int> notify)
        {
            if (id >= 0x80 || g == null) return;
            var it = db.Item(id);
            if (it.Level > g.Level) return;
            g.Str += it.Str; g.Int += it.Int;
            g.MaxHP += it.MaxHP; g.MaxMP += it.MaxMP;
            g.HP += it.HP; g.MP += it.MP;
            g.Spirit += it.Spirit; g.Loyalty += it.Loyal; g.Tire += it.Tire;
            g.Speed += it.Speed;
            if (g.HP > g.MaxHP) g.HP = g.MaxHP;
            if (g.HP < 1) g.HP = 1;
            if (g.MP > g.MaxMP) g.MP = g.MaxMP;
            if (g.MP < 1) g.MP = 1;
            g.Spirit = Clamp100(g.Spirit); g.Loyalty = Clamp100(g.Loyalty); g.Tire = Clamp100(g.Tire);
            if (it.Force != 0) { g.ForceMask |= (uint)it.Force; notify?.Invoke(g, "force", it.Force); }
            if (it.Battle != 0) { g.BattleArrays |= (uint)it.Battle; notify?.Invoke(g, "battle", it.Battle); }
            if (it.Loyal != 0) notify?.Invoke(g, "loyal", it.Loyal);
            if ((it.Flags & 0x10) != 0) g.Weapon = (short)id;
            else if ((it.Flags & 0x20) != 0) g.Horse = (short)id;
            else if ((it.Flags & 0x40) != 0) g.Thing = (short)id;
        }

        static short Clamp100(short v) => v > 100 ? (short)100 : v < 0 ? (short)0 : v;

        /// <summary>Era index from the year (0x423020); bit 0x10000 marks a forced transition year.</summary>
        public static int EraFromYear(int y)
        {
            if (y < 187) return 0;
            if (y < 194) return 1;
            if (y == 194) return 0x10001;
            if (y < 204) return 2;
            if (y == 204) return 0x10002;
            if (y < 213) return 3;
            if (y == 213) return 0x10003;
            return 4;
        }
    }
}
