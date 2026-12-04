using System.Collections.Generic;
using Sango2.Data;

namespace Sango2.Game.Model
{
    /// <summary>
    /// A loaded scenario (TIMESn.INI): the original's global entity pools and scenario state.
    /// <see cref="Load"/> is a port of LoadScenario 0x42E233 and its section parsers.
    /// </summary>
    public sealed class Scenario
    {
        public const int MapWidth = 0x500, MapHeight = 0x3C0;   // 0x4C3288 / 0x4C2E84

        public readonly GameDb Db;
        public readonly List<King> Kings = new List<King>();       // used list, allocation order
        public readonly List<City> Cities = new List<City>();
        public readonly List<General> Generals = new List<General>();
        public readonly List<Troop> Troops = new List<Troop>();
        public readonly List<Path> Paths = new List<Path>();
        readonly City[] _cityById = new City[64];                  // 0x4C6AA0

        public int StartYear;          // 0x4BD380
        public int Year;               // 0x4BD390
        public int YearTimer;          // 0x4C30E0
        public int TotalKing;          // 0x4BD394
        public int TotalGeneral;       // 0x4BD3A8
        public int TotalCity;          // 0x4BD278
        public int Options;            // 0x4BD3A0 (bit 0: also load FLAGS=1 generals)
        /// <summary>0x4BD3A0 as kept in the registry (0x42FE1C); copied into every loaded scenario.</summary>
        public static int GlobalOptions;
        public King Player;            // 0x4A64F0
        public int CheatFlags;         // 0x4A79C8

        /// <summary>Load-time diagnostics the original sends to its error log (0x450260).</summary>
        public readonly List<string> Log = new List<string>();

        /// <summary>Resolves a face shape path; returns false if missing (the original then uses its default face).</summary>
        public System.Func<string, bool> FaceExists = _ => true;

        public readonly TroopPool TroopPool;

        public Scenario(GameDb db) { Db = db; TroopPool = new TroopPool(Troops); }

        // ---------------------------------------------------------------- lookups

        public King KingByName(byte[] name)              // 0x4093F1
        {
            foreach (var k in Kings) if (SangoIni.StrCmpI(k.Name, name)) return k;
            return null;
        }

        public City CityByName(byte[] name)              // 0x40539B
        {
            foreach (var c in Cities) if (SangoIni.StrCmpI(c.Name, name)) return c;
            return null;
        }

        public int CityIdByName(byte[] name)             // 0x4053DD
        {
            var c = CityByName(name);
            return c == null ? -1 : c.Id;
        }

        public City CityById(int id) => id >= 0 && id < 64 ? _cityById[id] : null;   // 0x405450

        public General GeneralByName(byte[] name)        // 0x406A0B
        {
            if (name == null) return null;
            foreach (var g in Generals) if (SangoIni.StrCmpI(g.Name, name)) return g;
            return null;
        }

        // ---------------------------------------------------------------- loading

        public static Scenario Load(GameDb db, SangoIni ini, System.Func<string, bool> faceExists = null)
        {
            var sc = new Scenario(db);
            if (faceExists != null) sc.FaceExists = faceExists;
            sc.Options = GlobalOptions;
            foreach (var it in db.Items) it.Owned = 0;       // 0x408680
            sc.ParseSystem(ini);
            sc.ParseKings(ini);
            sc.ParseCities(ini);
            sc.ParseGenerals(ini);
            sc.ParseCityOfficers(ini);
            sc.ResolveRulers();
            sc.ParsePaths(ini);
            sc.PostLoad();
            return sc;
        }

        void Error(string msg) => Log.Add(msg);

        void ParseSystem(SangoIni ini)                   // 0x42C19E
        {
            StartYear = ini.GetInt("SYSTEM", "YEAR", 0);
            TotalKing = ini.GetInt("SYSTEM", "TotalKing", 0);
            TotalGeneral = ini.GetInt("SYSTEM", "TotalGeneral", 0);
            TotalCity = ini.GetInt("SYSTEM", "TotalCity", 0);
            Year = StartYear;
            YearTimer = 0;
        }

        void ParseKings(SangoIni ini)                    // 0x42DD7F
        {
            for (int nn = 0; nn <= TotalKing; nn++)
            {
                string sec = $"KING{nn:00}";
                var name = ini.Get(sec, "NAME");
                if (name == null || name.Length >= 12) continue;
                if (Kings.Count >= 32) { Error("KING node overflow"); continue; }
                var k = new King { Slot = Kings.Count, Name = name };
                Kings.Add(k);
                k.FlagNum = ini.GetInt(sec, "FLAGNUM", 0);
                k.Select = (short)ini.GetInt(sec, "Select", 0);
                k.Type = ini.GetInt(sec, "Type", 2);
                k.Flag = k.FlagNum;
            }
        }

        void ParseCities(SangoIni ini)                   // 0x42D8F0
        {
            for (int nn = 0; nn <= TotalCity; nn++)
            {
                string sec = $"CITY{nn:00}";
                var name = ini.Get(sec, "NAME");
                if (name == null || name.Length >= 12) continue;
                if (Cities.Count >= 64) { Error("CITY node overflow"); continue; }
                var c = new City { Slot = Cities.Count, Id = nn, Name = name };
                Cities.Add(c);
                // KING (0x42D589)
                c.Owner = null;
                var kn = ini.Get(sec, "KING");
                var k = kn == null ? null : KingByName(kn);
                if (k != null) SetCityKing(c, k);
                if (nn < 0x40) _cityById[nn] = c;            // 0x405432
                c.Money = ini.GetInt(sec, "MONEY", 0);
                c.Defense = ini.GetInt(sec, "DEFENSE", 0);
                c.Population = ini.GetInt(sec, "POPULATION", 0);
                c.Limit82 = System.Math.Min(c.Population / 2500 + 110, 600);
                c.Value86 = 0;
                ParseCityPos(ini.Get(sec, "POS"), c, false);
                ParseCityPos(ini.Get(sec, "FLAGPOS"), c, true);
                c.Flags = ini.GetInt(sec, "FLAGS", 0);
                UpdateCapacity(c);
                c.Rate = (short)ini.GetInt(sec, "Rate", 3);
                if (c.Rate > 5 || c.Rate < 1) c.Rate = 3;
            }
        }

        /// <summary>POS (0x42D60E) and FLAGPOS (0x42D7B3).</summary>
        void ParseCityPos(byte[] v, City c, bool flag)
        {
            if (v == null)
            {
                Error($"city {c.Id}: no {(flag ? "FLAGPOS" : "POS")}");
                if (flag) { c.FlagX = 0; c.FlagY = 0; }
                else { c.X = c.Y = c.RectX0 = c.RectY0 = c.RectX1 = c.RectY1 = 0; }
                return;
            }
            int p = 0;
            short x = (short)SangoIni.Atoi(SangoIni.NextToken(v, ref p));
            if (x > MapWidth || x < 0) { Error($"city {c.Id}: bad x"); x = 0; }
            short y = (short)SangoIni.Atoi(SangoIni.NextToken(v, ref p));
            if (y > MapHeight || y < 0) { Error($"city {c.Id}: bad y"); y = 0; }
            if (flag) { c.FlagX = x; c.FlagY = y; return; }
            c.X = x; c.Y = y;
            c.RectX0 = (short)(x - 0x18); c.RectY0 = (short)(y - 0x18);
            c.RectX1 = (short)(x + 0x18); c.RectY1 = (short)(y + 0x10);
        }

        /// <summary>General capacity from population (0x406056).</summary>
        public static void UpdateCapacity(City c)
        {
            short cap = c.Population < 30001 ? (short)5 : (short)((c.Population - 30000) / 70000 + 6);
            if (cap < 6) cap = 5;
            if (cap >= 15) cap = 15;
            c.Capacity = cap;
        }

        void ParseGenerals(SangoIni ini)                 // 0x42D1A3
        {
            int flagsLocal = 0;                              // local_94 persists across sections
            foreach (var s in ini.All("GENERAL"))
            {
                var name = s.Get("NAME");
                if (name == null || name.Length >= 12) continue;
                if ((Options & 1) == 0)
                {
                    var f = s.Get("FLAGS");
                    if (f != null) flagsLocal = SangoIni.Atoi(f);
                    if (flagsLocal == 1) continue;
                }
                if (Generals.Count >= 512) { Error("GENERAL node overflow"); continue; }
                var g = new General { Slot = Generals.Count, Name = name };
                Generals.Add(g);
                ParseFace(s, g);
                ParseStatus(s, g);
                ParseCity(s, g);
                ParseForce(s, g);
                ParseUseForce(s, g);
                ParseBattleArray(s, g);
                ParsePos(s, g);
                g.Int = (short)s.GetInt("INT", 0); g.IntRaw = g.Int;
                g.Str = (short)s.GetInt("STR", 0); g.StrRaw = g.Str;
                g.BaseHP = (short)s.GetInt("BASEHP", 0);
                g.BaseMP = (short)s.GetInt("BASEMP", 0);
                g.Exp = s.GetInt("BASEEXP", 0);
                g.Level = (short)Rules.LevelFromExp(g.Exp);
                g.HP = (short)Rules.MaxHP(g); g.MaxHP = g.HP;
                g.MP = (short)Rules.MaxMP(g); g.MaxMP = g.MP;
                g.InfantryMax = (short)Rules.SoldiersA(g); g.Infantry = g.InfantryMax;
                g.CavalryMax = (short)Rules.SoldiersB(g); g.Cavalry = g.CavalryMax;
                g.Constancy = (short)s.GetInt("CONSTANCY", 3);
                g.Type = (short)s.GetInt("TYPE", 0);
                g.Spirit = 80; g.Tire = 0; g.Loyalty = 90;
                ParseEquip(s, g, "WEAPON");      // 0x42D05D
                ParseEquip(s, g, "HORSE");       // 0x42D100
                ParseEquip(s, g, "THING");       // 0x42CFBA
                g.BloodName = s.Get("BLOOD") ?? System.Array.Empty<byte>();
                var loyal = s.Get("LOYAL");      // case-insensitive: matches the integer key Loyal=67
                g.LoyalKing = loyal == null ? null : KingByName(loyal);
                ParseSkills(s, g);
            }
            foreach (var g in Generals)
            {
                g.Blood = GeneralByName(g.BloodName);
                g.BloodName = null;
            }
        }

        void ParseFace(SangoIni.Section s, General g)     // 0x42CF1E
        {
            var v = s.GetAscii("FACE");
            if (v == null) { Error($"general {g.Slot}: no FACE"); g.Face = null; return; }
            if (v.StartsWith("\\")) v = v.Substring(1);
            g.Face = FaceExists(v) ? v : null;
            if (g.Face == null) Error($"general {g.Slot}: face {v} not found");
        }

        static void ParseStatus(SangoIni.Section s, General g)   // 0x42C376
        {
            var v = s.Get("STATUS");
            if (v == null) return;
            var st = ExeStrings.Status;
            if (SangoIni.StrCmpI(v, st[0])) g.Status = GenStatus.NotYet;
            else if (SangoIni.StrCmpI(v, st[1]) || SangoIni.StrCmpI(v, st[2]) || SangoIni.Atoi(v) == 1) g.Status = GenStatus.Employed;
            else if (SangoIni.StrCmpI(v, st[3]) || SangoIni.StrCmpI(v, st[4]) || SangoIni.Atoi(v) == 8) g.Status = GenStatus.Free;
            else if (SangoIni.StrCmpI(v, st[5]) || SangoIni.StrCmpI(v, st[6]) || SangoIni.Atoi(v) == 2) g.Status = GenStatus.Captive;
            else g.Status = GenStatus.Free;
        }

        void ParseCity(SangoIni.Section s, General g)    // 0x42C21E
        {
            g.City = null;
            var v = s.Get("CITY");
            if (v == null) return;
            var c = CityByName(v);
            if (c == null)
            {
                if (v.Length > 0) Error($"general {g.Slot}: city not found");
                g.Status = GenStatus.NotYet;
                g.City = null;
                return;
            }
            if (g.Status == GenStatus.Free) { SetFreeInCity(g, c); return; }
            if (g.Status != GenStatus.NotYet)
            {
                if (c.Owner == null)
                {
                    Error($"general {g.Slot}: employed in a city without a king");
                    g.Status = GenStatus.Free;
                    SetFreeInCity(g, c);
                    return;
                }
                JoinCity(g, c);
                g.PrevKing = g.King;
                return;
            }
            g.City = null;
        }

        static uint ForceBit(byte[] t)                   // 0x42C9C2
        {
            for (int i = 0; i < ExeStrings.Force.Length; i++)
                if (SangoIni.StrCmpI(t, ExeStrings.Force[i])) return 1u << i;
            return 0;
        }

        static void ParseForce(SangoIni.Section s, General g)    // 0x42CB4D
        {
            uint mask = 0;
            var v = s.Get("FORCE");
            if (v != null)
            {
                int p = 0;
                while (true)
                {
                    var t = SangoIni.NextToken(v, ref p);
                    if (t.Length == 0) break;
                    mask |= ForceBit(t);
                }
            }
            if (mask == 0) mask = 2;
            g.ForceMask = mask;
        }

        static void ParseUseForce(SangoIni.Section s, General g) // 0x42CBEE
        {
            uint use = 0;                                     // uninitialized in the original when the key is missing
            var v = s.Get("USEFORCE");
            if (v != null) { int p = 0; use = ForceBit(SangoIni.NextToken(v, ref p)); }
            if (use == 0 || (use & g.ForceMask) == 0)
            {
                if (use == 0)
                {
                    if (g.ForceMask == 0) g.ForceMask = 2;
                    for (int b = 0; b < 10; b++)
                        if ((g.ForceMask & (1u << b)) != 0) { use = 1u << b; break; }
                }
                else g.ForceMask |= use;
            }
            g.UseForce = use;
        }

        static void ParseBattleArray(SangoIni.Section s, General g)  // 0x42C8F4
        {
            uint mask = 0;
            var v = s.Get("BattleArray");
            if (v != null)
            {
                int p = 0;
                while (true)
                {
                    var t = SangoIni.NextToken(v, ref p);
                    if (t.Length == 0) break;
                    uint bit = 0;
                    for (int i = 0; i < ExeStrings.BattleArray.Length; i++)
                        if (SangoIni.StrCmpI(t, ExeStrings.BattleArray[i])) { bit = 1u << i; break; }
                    mask |= bit;
                    if (bit != 0) g.BattleArray = (short)bit;
                }
            }
            if (mask == 0) mask = 1;
            g.BattleArrays = mask;
        }

        void ParsePos(SangoIni.Section s, General g)     // 0x42CDB9
        {
            var v = s.Get("POS");
            if (v == null) return;
            int p = 0;
            bool seen = false;
            for (int i = 0; i < 5; i++)
            {
                var t = SangoIni.NextToken(v, ref p);
                ushort none = (ushort)(seen ? 0x1000 : 0x2000);
                if (t.Length == 0 || SangoIni.StrCmpI(t, ExeStrings.Status[0])) { g.Pos[i] = none; continue; }
                int id = CityIdByName(t);
                if (id == -1) { Error($"general {g.Slot}: POS city not found"); g.Pos[i] = none; continue; }
                g.Pos[i] = (ushort)id;
                seen = true;
            }
        }

        void ParseEquip(SangoIni.Section s, General g, string key)
        {
            var v = s.Get(key);
            if (v == null)
            {
                if (key == "WEAPON") g.Weapon = 0; else if (key == "HORSE") g.Horse = 0; else g.Thing = 0;
                return;
            }
            int id = Db.ItemByName(v);
            if (id == 0) { if (v.Length > 0) Error($"general {g.Slot}: item not found"); return; }
            Rules.Equip(Db, g, id, null);
            Db.Items[id].Owned = 1;                          // 0x408EA6
        }

        static void ParseSkills(SangoIni.Section s, General g)   // 0x42C61C
        {
            int lvl = 0, id = 0;                              // local_90 / local_c persist between lines
            for (int i = 0; i < 8; i++)
            {
                g.SkillTable[i * 2] = 0; g.SkillTable[i * 2 + 1] = 0;
                var v = s.Get("SKILL", i + 1);
                if (v == null) continue;
                ReadPair(v, ref lvl, ref id);
                g.SkillTable[i * 2] = (byte)lvl; g.SkillTable[i * 2 + 1] = (byte)id;
            }
            for (int i = 0; i < 8; i++)
            {
                g.WiseSkillTable[i * 2] = 0; g.WiseSkillTable[i * 2 + 1] = 0;
                var v = s.Get("WISESKILL", i + 1);
                if (v == null) continue;
                ReadPair(v, ref lvl, ref id);
                g.WiseSkillTable[i * 2] = (byte)lvl; g.WiseSkillTable[i * 2 + 1] = (byte)id;
            }
            Rules.LearnSkills(g, g.Level);
        }

        static void ReadPair(byte[] v, ref int a, ref int b)    // 0x42C5B8
        {
            int p = 0;
            var t = SangoIni.NextToken(v, ref p);
            if (t.Length > 0) a = SangoIni.Atoi(t);
            t = SangoIni.NextToken(v, ref p);
            if (t.Length > 0) b = SangoIni.Atoi(t);
        }

        void ParseCityOfficers(SangoIni ini)             // 0x42DB46
        {
            foreach (var c in Cities)
            {
                string sec = $"CITY{c.Id:00}";
                var major = ini.Get(sec, "MAJOR");
                if (major == null) { if (c.Members.Count > 0) Error($"city {c.Id}: no MAJOR"); }
                else
                {
                    var g = GeneralByName(major);
                    if (g == null && c.Members.Count > 0) Error($"city {c.Id}: bad MAJOR");
                    c.Governor = g;
                }
                var wise = ini.Get(sec, "WISE");
                if (wise == null) Error($"city {c.Id}: no WISE");
                else
                {
                    var g = GeneralByName(wise);
                    if (g == null && c.Members.Count > 0) Error($"city {c.Id}: bad WISE");
                    c.Strategist = g;
                }
            }
        }

        void ResolveRulers()                             // 0x42DEB1
        {
            foreach (var k in Kings)
            {
                var g = GeneralByName(k.Name);
                if (g == null) Error($"king {k.Slot}: no ruler general");
                else k.Ruler = g;
            }
        }

        void ParsePaths(SangoIni ini)                    // 0x42DF10
        {
            for (int n = 0; n <= 0x80; n++)
            {
                string sec = $"PATH{n:000}";
                var start = ini.Get(sec, "START");
                var end = start == null ? null : ini.Get(sec, "END");
                var len = end == null ? null : ini.Get(sec, "LENGTH");
                var pts = len == null ? null : ini.Get(sec, "POINT");
                if (pts == null) continue;
                var a = CityByName(start);
                if (a == null) { Error($"path {n}: start city not found"); continue; }
                var b = CityByName(end);
                if (b == null) { Error($"path {n}: end city not found"); continue; }
                int length = SangoIni.Atoi(len);
                if (length == 0) { Error($"path {n}: zero length"); continue; }
                var list = new List<short>();
                int p = 0, count = 0;
                do
                {
                    var tx = SangoIni.NextToken(pts, ref p);
                    if (tx.Length == 0) break;
                    int x = SangoIni.Atoi(tx);
                    var ty = SangoIni.NextToken(pts, ref p);
                    if (ty.Length == 0) break;
                    int y = SangoIni.Atoi(ty);
                    list.Add((short)x); list.Add((short)y);
                    count++;
                } while (count < 50);
                if (count == 0) Error($"path {n}: no points");
                AddPath(new Path { Start = a, End = b, Length = length, Points = list.ToArray() });
            }
        }

        void AddPath(Path p)                             // 0x422CCE
        {
            if (Paths.Count > 0xFF) { Error("too many paths"); return; }
            Paths.Add(p);
            CityAddPath(p.Start, p);
            CityAddPath(p.End, p);
        }

        void CityAddPath(City c, Path p)                 // 0x405939
        {
            for (int i = 0; i < 9; i++)
                if (c.Paths[i] == null) { c.Paths[i] = p; return; }
            Error($"city {c.Id}: more than 9 paths");
        }

        void PostLoad()                                  // 0x409E4C / 0x409DC8
        {
            var tmp = new List<City>();
            foreach (var k in Kings)
            {
                if (!Rules.IsRuler(k.Ruler)) continue;
                foreach (var c in k.Cities)
                {
                    Neighbors(c, tmp, 7);
                    foreach (var nb in tmp) nb.Visible |= 1u << (k.FlagNum & 31);
                }
            }
        }

        // ---------------------------------------------------------------- graph helpers

        /// <summary>The i-th adjacent city whose FLAGS != 1 (0x4054B9).</summary>
        public static City Neighbor(City c, int i)
        {
            if (i < 0 || i >= 9 || c == null) return null;
            int n = -1;
            for (int s = 0; s < 9; s++)
            {
                var p = c.Paths[s];
                if (p != null)
                {
                    var o = p.Other(c);
                    if (o.Flags != 1) n++;
                    if (n == i) return o;
                }
            }
            return null;
        }

        /// <summary>Adjacent cities filtered by owner: 1 same, 2 unowned, 4 enemy (0x4010C6).</summary>
        public static int Neighbors(City c, List<City> outList, int mask)
        {
            outList.Clear();
            for (int i = 0; i < 9; i++)
            {
                var nb = Neighbor(c, i);
                if (nb == null) break;
                if ((mask & 1) != 0 && nb.Owner == c.Owner) outList.Add(nb);
                else if ((mask & 2) != 0 && nb.Owner == null) outList.Add(nb);
                else if ((mask & 4) != 0 && nb.Owner != null && nb.Owner != c.Owner) outList.Add(nb);
            }
            return outList.Count;
        }

        // ---------------------------------------------------------------- link operations

        public static void SetCityKing(City c, King k)   // 0x405678
        {
            if (c.Owner != null) c.Owner.Cities.Remove(c);   // 0x405654
            if (k != null) k.Cities.Insert(0, c);           // 0x4094CA
            c.Owner = k;
        }

        public static void SetFreeInCity(General g, City c)  // 0x406ED2
        {
            if (g == null || c == null) return;
            LeaveFreeCity(g);
            c.FreeGenerals.Insert(0, g);
            g.City = c;
        }

        public static void LeaveFreeCity(General g)       // 0x406E8F
        {
            if (g?.City == null) return;
            g.City.FreeGenerals.Remove(g);
            g.City = null;
        }

        public static void JoinCity(General g, City c)   // 0x406D93
        {
            if (g == null || c == null) return;
            LeaveCity(g);
            LeaveTroop(g);
            if (g.King != c.Owner)
            {
                ClearKing(g);
                SetKing(g, c.Owner);
            }
            c.Members.Insert(0, g);
            g.City = c;
        }

        public static void LeaveCity(General g)          // 0x406CCF
        {
            if (g?.City == null) return;
            g.City.Members.Remove(g);
            g.City = null;
        }

        public static void LeaveTroop(General g)         // 0x406D12
        {
            if (g?.Troop == null) return;
            g.Troop.Members.Remove(g);
            g.Troop = null;
        }

        public static void SetKing(General g, King k)    // 0x406D55
        {
            if (g.King != null) ClearKing(g);
            k?.Generals.Insert(0, g);
            g.King = k;
        }

        public static void ClearKing(General g)          // 0x406C5C
        {
            if (g?.King == null) return;
            if (g.City != null) LeaveCity(g);
            if (g.Troop != null) LeaveTroop(g);
            g.King.Generals.Remove(g);
            g.King = null;
        }
    }
}
