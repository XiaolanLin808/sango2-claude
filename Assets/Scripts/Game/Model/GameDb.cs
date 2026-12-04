using Sango2.Data;

namespace Sango2.Game.Model
{
    /// <summary>
    /// Tables loaded once at startup: items from SANGO.INI (0x42F11E → 0x42ECCC) and battle/strategist skills
    /// from MAGIC.INI (0x42F3C8). The other SANGO.INI sections are fonts (0x42E400, read by Big5Font from fixed
    /// files), the script list (0x42EB5C, fixed SYSTEM.SO/MAGIC.SO) and system values (0x42E2E7/0x42E353).
    /// </summary>
    public sealed class GameDb
    {
        public readonly ItemDef[] Items = new ItemDef[128];
        public readonly MagicDef[] Magic = new MagicDef[128];
        public readonly WiseDef[] Wise = new WiseDef[128];
        public readonly TerrainDef[] Terrain = new TerrainDef[32];

        public GameDb()
        {
            for (int i = 0; i < 128; i++) Items[i] = new ItemDef { Id = i };
        }

        public static GameDb Load(SangoIni sango, SangoIni magic)
        {
            var db = new GameDb();
            if (sango != null) { db.LoadItems(sango); db.LoadTerrain(sango); }
            if (magic != null) db.LoadMagic(magic);
            return db;
        }

        /// <summary>Item by id, or null if out of range (0x4086B4).</summary>
        public ItemDef Item(int id) => id >= 0 && id < 128 ? Items[id] : null;

        /// <summary>ItemByName (0x4087C1): ids 1..127, exact _strcmpi match; 0 if not found.</summary>
        public int ItemByName(byte[] name)
        {
            for (int i = 1; i < 128; i++)
                if (SangoIni.StrCmpI(Items[i].Name, name)) return i;
            return 0;
        }

        /// <summary>0x42E945 → 0x436050: [TERRAIN] by Sequence 0..31 (SoundTrack absent → 15).</summary>
        void LoadTerrain(SangoIni ini)
        {
            for (int i = 0; i < 32; i++) Terrain[i] = new TerrainDef();
            foreach (var s in ini.All("TERRAIN"))
            {
                var seq = s.Get("Sequence");
                if (seq == null) continue;
                int i = SangoIni.Atoi(seq);
                if (i < 0 || i >= 32) continue;
                var t = Terrain[i];
                t.Track = s.GetInt("SoundTrack", 15);
                t.Name = s.Get("Name");
                t.Floor = s.GetAscii("Floor");
                t.Fg[0] = s.GetAscii("Foreground", 1); t.Fg[1] = s.GetAscii("Foreground", 2);
                t.Mg[0] = s.GetAscii("Midground", 1); t.Mg[1] = s.GetAscii("Midground", 2);
                t.Bg[0] = s.GetAscii("Background", 1); t.Bg[1] = s.GetAscii("Background", 2);
            }
        }

        /// <summary>0x4364A8 TerrainName.</summary>
        public byte[] TerrainName(int i) => i >= 0 && i < 32 ? Terrain[i]?.Name : null;

        void LoadItems(SangoIni ini)
        {
            foreach (var s in ini.All("ITEM"))
            {
                var seq = s.Get("Sequence");
                if (seq == null) continue;
                var it = Item(SangoIni.Atoi(seq));
                if (it == null) continue;
                var name = s.Get("Name"); if (name != null) it.Name = name;
                var spr = s.GetAscii("Sprite"); if (spr != null) it.Sprite = spr;
                it.Level = (short)s.GetInt("Level", 1);
                it.Rate = (short)s.GetInt("Rate", 100);
                it.Str = (short)s.GetInt("STR", 0);
                it.Int = (short)s.GetInt("INT", 0);
                it.MaxHP = (short)s.GetInt("MaxHP", 0);
                it.MaxMP = (short)s.GetInt("MaxMP", 0);
                it.Force = (short)s.GetInt("Force", 0);
                it.Battle = (short)s.GetInt("Battle", 0);
                it.Skill = (short)s.GetInt("Skill", 0);
                it.Speed = (short)s.GetInt("Speed", 0);
                it.HP = (short)s.GetInt("HP", 0);
                it.MP = (short)s.GetInt("MP", 0);
                it.Spirit = (short)s.GetInt("Spirit", 0);
                it.Loyal = (short)s.GetInt("Loyal", 0);
                it.Tire = (short)s.GetInt("Tire", 0);
                it.WeaponType = (short)s.GetInt("WeaponType", 0);
                it.WeaponObject = (short)s.GetInt("WeaponObject", 0);
                it.SearchType = (short)s.GetInt("SearchType", 0);
                it.Sort = (short)s.GetInt("Sort", 0);
                it.Flags = 0;
                var attrib = s.Get("Attrib");
                if (attrib != null) it.Flags |= (ushort)AttribFlag(attrib);
                var type = s.Get("Type");
                if (type != null) it.Flags |= (ushort)TypeFlag(type);
                it.Description = s.Get("DESCRIPTION");
            }
        }

        static int AttribFlag(byte[] v)   // 0x42EC13
        {
            if (Eq(v, "ONLYONE")) return 2;
            if (Eq(v, "USED")) return 1;
            return 0;
        }

        static int TypeFlag(byte[] v)     // 0x42EC52
        {
            if (Eq(v, "JEWEL_WEAPON")) return 0x10;
            if (Eq(v, "JEWEL_THING")) return 0x40;
            if (Eq(v, "JEWEL_HORSE")) return 0x20;
            return 0x80;   // JEWEL_MISC and anything else
        }

        static bool Eq(byte[] v, string ascii) => SangoIni.StrCmpI(v, System.Text.Encoding.ASCII.GetBytes(ascii));

        /// <summary>
        /// 0x42F3C8. The original reads every integer into ONE shared local and only writes it when the key exists,
        /// so a missing key inherits the previous key's value (e.g. a missing MP becomes the SEQUENCE number), and a
        /// missing Attrib/Active string re-parses the previous string. This is reproduced on purpose.
        /// </summary>
        void LoadMagic(SangoIni ini)
        {
            int a4 = 0;                 // local_a4[0]
            int attrib = 0, active = 0; // local_9c / local_b4, reused by the WISE loop below
            byte[] buf = System.Array.Empty<byte>();   // local_94
            foreach (var s in ini.All("MAGIC"))
            {
                if (!ReadInt(s, "SEQUENCE", ref a4)) continue;
                if (a4 < 0 || a4 >= 128) continue;     // 0x40A322 returns null outside the table
                var name = s.Get("NAME");
                if (name == null) continue;
                buf = name;
                var m = Magic[a4] ?? (Magic[a4] = new MagicDef { Id = a4 });
                m.Name = name;
                var title = s.Get("TITLE");
                if (title == null) continue;
                buf = title;
                m.Title = title;
                ReadInt(s, "MP", ref a4); m.MP = (short)a4;
                ReadInt(s, "POWER", ref a4); m.Power = (short)a4;
                ReadInt(s, "Attack", ref a4); m.Attack = (short)a4;
                ReadInt(s, "Script", ref a4); m.Script = a4;
                var at = s.Get("Attrib"); if (at != null) buf = at;
                attrib = MaskOf(buf, MagicAttribValue);
                m.Attrib = (short)attrib;
                var ac = s.Get("Active"); if (ac != null) buf = ac;
                active = MaskOf(buf, MagicActiveValue);
                m.Active = (short)active;
            }

            // SEQUENCE shares local_a4 with the magic loop; ATTRIB/ACTIVE start with the last magic's masks;
            // "Rate" is an uninitialized local in the original (0 here).
            int rate = 0, exec = 0, lvl = 0;
            foreach (var s in ini.All("WISE"))
            {
                if (!ReadInt(s, "SEQUENCE", ref a4)) continue;
                int seq = a4;
                var name = s.Get("NAME");
                if (name == null) continue;
                ReadInt(s, "ATTRIB", ref attrib);
                ReadInt(s, "ACTIVE", ref active);
                ReadInt(s, "Rate", ref rate);          // key does not exist in the data: stays stale (0 here)
                ReadInt(s, "Execute", ref exec);
                ReadInt(s, "WiseLevel", ref lvl);
                if (seq < 0 || seq >= 128) continue;
                Wise[seq] = new WiseDef { Id = seq, Name = name, Attrib = attrib, Active = active, Rate = rate, Execute = exec, WiseLevel = lvl };
            }
        }

        static bool ReadInt(SangoIni.Section s, string key, ref int v)
        {
            var b = s.Get(key);
            if (b == null) return false;
            v = SangoIni.Atoi(b);
            return true;
        }

        static int MaskOf(byte[] list, System.Func<byte[], int> map)
        {
            int pos = 0, mask = 0;
            while (true)
            {
                var tok = SangoIni.NextToken(list, ref pos);
                if (tok.Length == 0) break;
                mask |= map(tok);
            }
            return mask;
        }

        static readonly int[] AttribValues = { 0x10, 0x30, 0x40, 1, 2, 4, 8, 0x100, 0x200 };

        static int MagicAttribValue(byte[] t)      // 0x42F2B9
        {
            for (int i = 0; i < ExeStrings.MagicAttrib.Length; i++)
                if (SangoIni.StrCmpI(t, ExeStrings.MagicAttrib[i])) return AttribValues[i];
            return 0;
        }

        static int MagicActiveValue(byte[] t)      // 0x42F1AD: the enum value 0..8
        {
            for (int i = 0; i < ExeStrings.MagicActive.Length; i++)
                if (SangoIni.StrCmpI(t, ExeStrings.MagicActive[i])) return i;
            return 0;
        }
    }

    /// <summary>TERRAIN record (0x4BBCC0, 0x24 bytes): battle background layers and music.</summary>
    public sealed class TerrainDef
    {
        public int Track = 15;
        public byte[] Name;
        public string Floor;
        public readonly string[] Fg = new string[2], Mg = new string[2], Bg = new string[2];
    }
}
