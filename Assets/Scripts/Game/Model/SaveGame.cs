using System;
using System.Collections.Generic;
using System.IO;

namespace Sango2.Game.Model
{
    /// <summary>
    /// Save games (SPEC_WARPREP_SAVE_END 3.C). Files are SAVES/SANGO01..10.SAV under a caller-given folder
    /// (Application.persistentDataPath on the device, not the game folder). The 0x1D0 header keeps the original's
    /// magic "SSAV", version 0x20000 and description at +0x0C, so the slot scan of 3.C.10 works unchanged.
    /// The body is the port's own: the TIMES number and every mutable field, with references stored as pool indices.
    /// Loading rebuilds the scenario from TIMESn.INI first (pools, paths and geometry never change after load),
    /// then overwrites the saved state.
    /// Ruling: the original's raw struct images are not reproduced, so original .SAV files cannot be read.
    /// </summary>
    public static class SaveGame
    {
        public const int Slots = 10;
        const uint Magic = 0x56415353, Version = 0x20000, BodyTag = 0x54503253;   // "SSAV", 0x20000, "S2PT"
        const int HeaderSize = 0x1D0;

        static readonly byte[] DescFmt = { 0x25, 0x2D, 0x36, 0x73, 0x20, 0xAB, 0xB0, 0xBC, 0xC6, 0x25, 0x30, 0x32, 0x64, 0x20, 0xAA, 0x5A, 0xB1, 0x4E, 0x25, 0x30, 0x33, 0x64, 0x20, 0xAE, 0xC9, 0xB6, 0xA1, 0x25, 0x33, 0x64, 0xA6, 0x7E };   // 0x48D840
        /// <summary>0x48D88C: the label of an empty slot.</summary>
        public static readonly byte[] EmptyLabel = { 0x20, 0x20, 0x20, 0x20, 0x20, 0x20, 0x20, 0x20, 0x20, 0xA1, 0xD5, 0xAA, 0xC5, 0x20, 0xB0, 0x4F, 0x20, 0xBF, 0xFD, 0xA1, 0xD6, 0x20, 0x20, 0x20, 0x20, 0x20, 0x20, 0x20, 0x20, 0x20, 0x20, 0x20, 0x20, 0x20 };

        /// <summary>True for the bytes of a save of this build: header magic/version and a known scenario number.</summary>
        public static bool IsSave(byte[] d)
        {
            if (d == null || d.Length < HeaderSize + 8) return false;
            if (BitConverter.ToUInt32(d, 0) != Magic || BitConverter.ToUInt32(d, 4) != Version) return false;
            return true;
        }

        /// <summary>0-based slot of a name like SANGO03.SAV, else -1.</summary>
        public static int SlotOfName(string name)
        {
            var m = System.Text.RegularExpressions.Regex.Match(name ?? "", @"^SANGO(\d\d)\.SAV$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (!m.Success) return -1;
            int n = int.Parse(m.Groups[1].Value) - 1;
            return n >= 0 && n < Slots ? n : -1;
        }

        public static string PathOf(string dir, int slot) => System.IO.Path.Combine(dir, "SAVES", $"SANGO{slot + 1:00}.SAV");

        /// <summary>The description of 0x43207C: name, cities, generals, year.</summary>
        public static byte[] Description(GameState st)
        {
            var k = st.Player;
            return Big5Printf.Format(DescFmt, Map.GenText.Pad(Domestic.Trim(k?.Ruler?.Name)), KingStats.CountCities(k, 4), KingStats.CountEmployed(k), st.Sc.Year);
        }

        /// <summary>0x433D1C: per slot, the list label (7 spaces + description) and whether it is valid.</summary>
        public static (byte[] label, bool valid)[] Scan(string dir)
        {
            var r = new (byte[], bool)[Slots];
            for (int i = 0; i < Slots; i++)
            {
                r[i] = (EmptyLabel, false);
                try
                {
                    var p = PathOf(dir, i);
                    if (!File.Exists(p)) continue;
                    using (var f = File.OpenRead(p))
                    {
                        var h = new byte[HeaderSize];
                        if (f.Read(h, 0, HeaderSize) != HeaderSize) continue;
                        if (BitConverter.ToUInt32(h, 0) != Magic || BitConverter.ToUInt32(h, 4) != Version) continue;
                        int n = 0; while (n < 0x40 && h[0xC + n] != 0) n++;
                        var lab = new byte[7 + n];
                        for (int j = 0; j < 7; j++) lab[j] = 0x20;
                        Array.Copy(h, 0xC, lab, 7, n);
                        r[i] = (lab, true);
                    }
                }
                catch (IOException) { }
            }
            return r;
        }

        // ---- write ---------------------------------------------------------------------------------------------

        /// <summary>0x43207C.</summary>
        public static void Save(string dir, int slot, GameState st, int times, byte[] descPrefix = null)
        {
            Directory.CreateDirectory(System.IO.Path.Combine(dir, "SAVES"));
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            var h = new byte[HeaderSize];
            BitConverter.GetBytes(Magic).CopyTo(h, 0);
            BitConverter.GetBytes(Version).CopyTo(h, 4);
            var d = Description(st);
            if (descPrefix != null) { var p = new byte[descPrefix.Length + d.Length]; descPrefix.CopyTo(p, 0); d.CopyTo(p, descPrefix.Length); d = p; }
            Array.Copy(d, 0, h, 0xC, Math.Min(d.Length, 0x3F));
            w.Write(h);
            WriteBody(w, st, times);
            File.WriteAllBytes(PathOf(dir, slot), ms.ToArray());
            Sango2.Platform.SaveBackup.Mirror(PathOf(dir, slot));   // port: copy into the player's backup folder, if set
        }

        sealed class Ix
        {
            public readonly Dictionary<King, int> K = new Dictionary<King, int>();
            public readonly Dictionary<General, int> G = new Dictionary<General, int>();
            public readonly Dictionary<City, int> C = new Dictionary<City, int>();
            public readonly Dictionary<Path, int> P = new Dictionary<Path, int>();
            public Ix(Scenario sc)
            {
                for (int i = 0; i < sc.Kings.Count; i++) K[sc.Kings[i]] = i;
                for (int i = 0; i < sc.Generals.Count; i++) G[sc.Generals[i]] = i;
                for (int i = 0; i < sc.Cities.Count; i++) C[sc.Cities[i]] = i;
                for (int i = 0; i < sc.Paths.Count; i++) P[sc.Paths[i]] = i;
            }
            public int Of(King k) => k != null && K.TryGetValue(k, out var i) ? i : -1;
            public int Of(General g) => g != null && G.TryGetValue(g, out var i) ? i : -1;
            public int Of(City c) => c != null && C.TryGetValue(c, out var i) ? i : -1;
            public int Of(Path p) => p != null && P.TryGetValue(p, out var i) ? i : -1;
        }

        static void WriteBody(BinaryWriter w, GameState st, int times)
        {
            var sc = st.Sc; var ix = new Ix(sc);
            w.Write(BodyTag); w.Write(1);
            w.Write(times);
            w.Write(sc.Kings.Count); w.Write(sc.Cities.Count); w.Write(sc.Generals.Count); w.Write(sc.Paths.Count);
            w.Write(Rng.A); w.Write(Rng.B);
            w.Write(sc.StartYear); w.Write(sc.Year); w.Write(sc.YearTimer); w.Write(sc.Options);
            w.Write(ix.Of(st.Player)); w.Write(ix.Of(st.Bandit));
            w.Write(st.YearEndPending); w.Write(st.AutonomyUsed); w.Write(st.FirstPalace);
            w.Write(Map.MapWorld.ViewX); w.Write(Map.MapWorld.ViewY);

            var tp = sc.TroopPool;
            w.Write(tp.Serial);
            WriteInts(w, sc.Troops.ConvertAll(t => t.Slot)); WriteInts(w, new List<int>(tp.FreeSlots()));

            foreach (var k in sc.Kings)
            {
                w.Write(ix.Of(k.Ruler));
                WriteInts(w, k.Generals.ConvertAll(ix.Of));
                w.Write(k.Power); w.Write(k.CityCount); w.Write(k.FlagNum); w.Write(k.Flag); w.Write(k.YearCounter); w.Write(k.Type);
                foreach (var s in k.Store) w.Write(s);
                WriteInts(w, k.Cities.ConvertAll(ix.Of));
                WriteInts(w, k.Troops.ConvertAll(t => t.Slot));
                w.Write(k.Select);
            }
            foreach (var c in sc.Cities)
            {
                w.Write(ix.Of(c.Owner)); w.Write(ix.Of(c.Governor)); w.Write(ix.Of(c.Strategist));
                WriteInts(w, c.Members.ConvertAll(ix.Of)); WriteInts(w, c.FreeGenerals.ConvertAll(ix.Of));
                w.Write(c.Visible); w.Write(c.CountEmployed); w.Write(c.CountCaptive); w.Write(c.Threat); w.Write(c.Exposure);
                w.Write(c.Capacity); w.Write(c.Autonomy); w.Write(c.Rate);
                w.Write(c.Limit82); w.Write(c.Value86); w.Write(c.Population); w.Write(c.Defense); w.Write(c.Money);
                w.Write(c.ProdTimer); w.Write(c.Flags);
            }
            foreach (var g in sc.Generals)
            {
                w.Write(g.Face ?? "");
                foreach (var s in new[] { g.MaxHP, g.HP, g.MaxMP, g.MP, g.BaseHP, g.BaseMP, g.HpTimer, g.MpTimer, g.TireTimer,
                             g.SpiritDecay, g.SpiritGain, g.LoyalDecay, g.LoyalGain, g.Level, g.StrRaw, g.IntRaw, g.Str, g.Int,
                             g.Spirit, g.Tire, g.Loyalty, g.Speed, g.InfantryMax, g.Infantry, g.CavalryMax, g.Cavalry, g.Type,
                             g.Horse, g.Weapon, g.Thing, g.Wins, g.Losses, g.Streak, g.BestStreak, g.BattleArray, g.Constancy, g.ConstancyAtCapture })
                    w.Write(s);
                w.Write(g.Exp);
                foreach (var p in g.Pos) w.Write(p);
                w.Write(g.Skills); w.Write(g.WiseSkills); w.Write(g.WiseIndex); w.Write(g.SkillTable); w.Write(g.WiseSkillTable);
                w.Write(g.ForceMask); w.Write(g.UseForce); w.Write(g.Status); w.Write(g.Flags); w.Write(g.BattleArrays);
                w.Write(ix.Of(g.LoyalKing)); w.Write(ix.Of(g.Blood)); w.Write(ix.Of(g.King)); w.Write(ix.Of(g.PrevKing));
                w.Write(g.Troop?.Slot ?? -1); w.Write(ix.Of(g.City));
            }
            foreach (var t in tp.Slots)
            {
                w.Write(t.Serial); w.Write(ix.Of(t.King)); w.Write(ix.Of(t.Leader)); w.Write(ix.Of(t.Strategist));
                WriteInts(w, t.Members.ConvertAll(ix.Of));
                w.Write(t.Money); w.Write(t.Immunity); w.Write(t.X); w.Write(t.Y);
                w.Write(t.State); w.Write(t.StateTimer); w.Write(t.Losses); w.Write(t.Skirmishes);
                w.Write(ix.Of(t.Assaulting)); w.Write(ix.Of(t.Origin)); w.Write(ix.Of(t.Dest)); w.Write(ix.Of(t.Next));
                w.Write(ix.Of(t.Path)); w.Write(t.PathPoints); w.Write(t.PointFrom); w.Write(t.PointTo); w.Write(t.Forward);
            }
            for (int i = 0; i < 128; i++) w.Write(sc.Db.Items[i].Owned);
        }

        static void WriteInts(BinaryWriter w, List<int> l) { w.Write(l.Count); foreach (var v in l) w.Write(v); }

        // ---- read ----------------------------------------------------------------------------------------------

        /// <summary>The TIMES number of a valid save, or 0.</summary>
        public static int TimesOf(string dir, int slot)
        {
            try
            {
                using (var r = new BinaryReader(File.OpenRead(PathOf(dir, slot))))
                {
                    r.ReadBytes(HeaderSize);
                    if (r.ReadUInt32() != BodyTag || r.ReadInt32() != 1) return 0;
                    return r.ReadInt32();
                }
            }
            catch (Exception) { return 0; }
        }

        /// <summary>
        /// 0x433A39 after the scenario of <see cref="TimesOf"/> was loaded into <paramref name="st"/>: overwrites its state.
        /// Returns false (state untouched) if the file does not match the scenario.
        /// </summary>
        public static bool Load(string dir, int slot, GameState st)
        {
            byte[] data;
            try { data = File.ReadAllBytes(PathOf(dir, slot)); } catch (Exception) { return false; }
            var r = new BinaryReader(new MemoryStream(data));
            var sc = st.Sc;
            r.ReadBytes(HeaderSize);
            if (r.ReadUInt32() != BodyTag || r.ReadInt32() != 1) return false;
            r.ReadInt32();
            if (r.ReadInt32() != sc.Kings.Count || r.ReadInt32() != sc.Cities.Count || r.ReadInt32() != sc.Generals.Count || r.ReadInt32() != sc.Paths.Count)
                return false;

            King K(int i) => i >= 0 && i < sc.Kings.Count ? sc.Kings[i] : null;
            General G(int i) => i >= 0 && i < sc.Generals.Count ? sc.Generals[i] : null;
            City C(int i) => i >= 0 && i < sc.Cities.Count ? sc.Cities[i] : null;
            Path P(int i) => i >= 0 && i < sc.Paths.Count ? sc.Paths[i] : null;
            var tp = sc.TroopPool;
            Troop T(int i) => i >= 0 && i < 128 ? tp.Slots[i] : null;

            Rng.A = r.ReadUInt32(); Rng.B = r.ReadUInt32();
            sc.StartYear = r.ReadInt32(); sc.Year = r.ReadInt32(); sc.YearTimer = r.ReadInt32(); sc.Options = r.ReadInt32();
            st.Player = sc.Player = K(r.ReadInt32()); st.Bandit = K(r.ReadInt32());
            st.YearEndPending = r.ReadBoolean(); st.AutonomyUsed = r.ReadBoolean(); st.FirstPalace = r.ReadBoolean();
            Map.MapWorld.ViewX = r.ReadInt32(); Map.MapWorld.ViewY = r.ReadInt32();

            tp.Serial = r.ReadInt32();
            var used = ReadInts(r); var free = ReadInts(r);
            tp.Restore(used, free);

            foreach (var k in sc.Kings)
            {
                k.Ruler = G(r.ReadInt32());
                Fill(k.Generals, ReadInts(r), G);
                k.Power = r.ReadInt32(); k.CityCount = r.ReadInt32(); k.FlagNum = r.ReadInt32(); k.Flag = r.ReadInt32();
                k.YearCounter = r.ReadInt32(); k.Type = r.ReadInt32();
                for (int i = 0; i < k.Store.Length; i++) k.Store[i] = r.ReadInt16();
                Fill(k.Cities, ReadInts(r), C);
                Fill(k.Troops, ReadInts(r), T);
                k.Select = r.ReadInt16();
                k.Banner = null;
            }
            foreach (var c in sc.Cities)
            {
                c.Owner = K(r.ReadInt32()); c.Governor = G(r.ReadInt32()); c.Strategist = G(r.ReadInt32());
                Fill(c.Members, ReadInts(r), G); Fill(c.FreeGenerals, ReadInts(r), G);
                c.Visible = r.ReadUInt32(); c.CountEmployed = r.ReadInt32(); c.CountCaptive = r.ReadInt32();
                c.Threat = r.ReadInt32(); c.Exposure = r.ReadInt32();
                c.Capacity = r.ReadInt16(); c.Autonomy = r.ReadInt16(); c.Rate = r.ReadInt16();
                c.Limit82 = r.ReadInt32(); c.Value86 = r.ReadInt32(); c.Population = r.ReadInt32(); c.Defense = r.ReadInt32();
                c.Money = r.ReadInt32(); c.ProdTimer = r.ReadInt32(); c.Flags = r.ReadInt32();
            }
            foreach (var g in sc.Generals)
            {
                var face = r.ReadString(); g.Face = face.Length == 0 ? null : face;
                var s = new short[37];
                for (int i = 0; i < s.Length; i++) s[i] = r.ReadInt16();
                int n = 0;
                g.MaxHP = s[n++]; g.HP = s[n++]; g.MaxMP = s[n++]; g.MP = s[n++]; g.BaseHP = s[n++]; g.BaseMP = s[n++];
                g.HpTimer = s[n++]; g.MpTimer = s[n++]; g.TireTimer = s[n++]; g.SpiritDecay = s[n++]; g.SpiritGain = s[n++];
                g.LoyalDecay = s[n++]; g.LoyalGain = s[n++]; g.Level = s[n++]; g.StrRaw = s[n++]; g.IntRaw = s[n++];
                g.Str = s[n++]; g.Int = s[n++]; g.Spirit = s[n++]; g.Tire = s[n++]; g.Loyalty = s[n++]; g.Speed = s[n++];
                g.InfantryMax = s[n++]; g.Infantry = s[n++]; g.CavalryMax = s[n++]; g.Cavalry = s[n++]; g.Type = s[n++];
                g.Horse = s[n++]; g.Weapon = s[n++]; g.Thing = s[n++]; g.Wins = s[n++]; g.Losses = s[n++]; g.Streak = s[n++];
                g.BestStreak = s[n++]; g.BattleArray = s[n++]; g.Constancy = s[n++]; g.ConstancyAtCapture = s[n++];
                g.Exp = r.ReadInt32();
                for (int i = 0; i < g.Pos.Length; i++) g.Pos[i] = r.ReadUInt16();
                ReadInto(r, g.Skills); ReadInto(r, g.WiseSkills); g.WiseIndex = r.ReadByte();
                ReadInto(r, g.SkillTable); ReadInto(r, g.WiseSkillTable);
                g.ForceMask = r.ReadUInt32(); g.UseForce = r.ReadUInt32(); g.Status = r.ReadInt32(); g.Flags = r.ReadUInt32();
                g.BattleArrays = r.ReadUInt32();
                g.LoyalKing = K(r.ReadInt32()); g.Blood = G(r.ReadInt32()); g.King = K(r.ReadInt32()); g.PrevKing = K(r.ReadInt32());
                g.Troop = T(r.ReadInt32()); g.City = C(r.ReadInt32());
            }
            foreach (var t in tp.Slots)
            {
                t.Serial = r.ReadInt32(); t.King = K(r.ReadInt32()); t.Leader = G(r.ReadInt32()); t.Strategist = G(r.ReadInt32());
                Fill(t.Members, ReadInts(r), G);
                t.Money = r.ReadInt32(); t.Immunity = r.ReadInt32(); t.X = r.ReadInt32(); t.Y = r.ReadInt32();
                t.State = r.ReadUInt16(); t.StateTimer = r.ReadInt16(); t.Losses = r.ReadInt16(); t.Skirmishes = r.ReadInt16();
                t.Assaulting = C(r.ReadInt32()); t.Origin = C(r.ReadInt32()); t.Dest = C(r.ReadInt32()); t.Next = C(r.ReadInt32());
                t.Path = P(r.ReadInt32()); t.PathPoints = r.ReadInt32(); t.PointFrom = r.ReadInt32(); t.PointTo = r.ReadInt32();
                t.Forward = r.ReadInt32();
                t.Obj = null; t.FlagObj = null;
            }
            for (int i = 0; i < 128; i++) sc.Db.Items[i].Owned = r.ReadInt16();
            // Builds before the ItemDef.Rate fix found items SANGO.INI does not define (no name, no use): drop them.
            foreach (var k in sc.Kings)
                for (int i = 0; i < k.Store.Length; i++)
                    if (k.Store[i] != 0 && (sc.Db.Item(i)?.Name.Length ?? 0) == 0) k.Store[i] = 0;
            // 0x4339D6 FixGovernors
            foreach (var c in sc.Cities)
                if (c.Governor != null && c.Governor.King != c.Owner) Scenario.SetCityKing(c, c.Governor.King);
            return true;
        }

        static int[] ReadInts(BinaryReader r)
        {
            int n = r.ReadInt32();
            var a = new int[n];
            for (int i = 0; i < n; i++) a[i] = r.ReadInt32();
            return a;
        }

        static void ReadInto(BinaryReader r, byte[] dst) { var b = r.ReadBytes(dst.Length); Array.Copy(b, dst, b.Length); }

        static void Fill<T>(List<T> l, int[] ids, Func<int, T> get) where T : class
        {
            l.Clear();
            foreach (var i in ids) { var x = get(i); if (x != null) l.Add(x); }
        }
    }
}
