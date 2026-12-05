using System.Collections.Generic;

namespace Sango2.Game.Model
{
    // Scenario entities ported from Sango2.exe (see re\SPEC_DATA_MODEL.md for offsets and sources).
    // The original keeps them in fixed pools with intrusive singly linked lists; ownership lists insert at the
    // head (0x4094CA, 0x4056B7, 0x405763, 0x40962B), so List<T>.Insert(0, x) reproduces their iteration order.

    /// <summary>General status (+0x91).</summary>
    public static class GenStatus
    {
        public const int Employed = 1;      // 登
        public const int Captive = 2;       // 俘
        public const int Free = 8;          // 野
        public const int Gone = 0x1000;     // left the game
        public const int NotYet = 0x2000;   // 未: has not appeared yet
    }

    /// <summary>KING, pool 0x4A6190, 32 × 0x34A.</summary>
    public sealed class King
    {
        public int Slot;                         // pool index (allocation order)
        public byte[] Name;                      // +0x000, Big5
        public General Ruler;                    // +0x00C, the general with the king's name
        public readonly List<General> Generals = new List<General>();   // +0x018 via gen+0xDB (head insert)
        public int FlagNum;                      // +0x024, also the visibility bit index
        public int Power;                        // +0x01C power score (0x4016EC), written by the AI think
        public int CityCount;                    // +0x020 (0x4017A4)
        public int Flag;                         // +0x028, AI think countdown; starts as FLAGNUM
        public int YearCounter;                  // +0x02C, cleared at year start
        public int Type = 2;                     // +0x030, AI personality
        public readonly short[] Store = new short[256];   // +0x134, item counters 0..99
        public readonly List<City> Cities = new List<City>();     // +0x338 via city+0xA2 (head insert)
        public readonly List<Troop> Troops = new List<Troop>();   // +0x33C via troop+0x64 (head insert)
        public short Select;                     // +0x340
        public Sango2.Game.Engine.Obj Banner;    // +0x334 king banner object (map state only)

        public override string ToString() => Big5.Show(Name);
    }

    /// <summary>CITY, pool 0x4A6170, 64 × 0xAA.</summary>
    public sealed class City
    {
        public int Slot;                         // +0x96 pool index
        public int Id;                           // INI number nn of CITYnn (g_cityById 0x4C6AA0)
        public byte[] Name;                      // +0x04
        public King Owner;                       // +0x10
        public General Governor;                 // +0x14 (MAJOR)
        public General Strategist;               // +0x18 (WISE)
        public readonly List<General> Members = new List<General>();   // +0x24 employed/captive (head insert)
        public readonly List<General> FreeGenerals = new List<General>(); // +0x28 在野 (head insert)
        public uint Visible;                     // +0x2C, bit 1<<king.FlagNum
        public int CountEmployed, CountCaptive;  // +0x30 / +0x34 (recounted by 0x405989)
        public int Threat, Exposure;             // +0x38 / +0x3C written by the AI think
        public short Capacity;                   // +0x44 general capacity 5..15
        public readonly Path[] Paths = new Path[9]; // +0x46
        public short Autonomy;                   // +0x6A 內政自治 mode 0..4
        public short Rate = 3;                   // +0x6C
        public short X, Y;                       // +0x6E / +0x70
        public short RectX0, RectY0, RectX1, RectY1; // +0x72..+0x78
        public short FlagX, FlagY;               // +0x7A / +0x7C
        public int Limit82;                      // +0x82 min(pop/2500+110, 600)
        public int Value86;                      // +0x86
        public int Population;                   // +0x8A
        public int Defense;                      // +0x8E
        public int Money;                        // +0x92
        public int ProdTimer;                    // +0x9A reserve production countdown
        public int Flags;                        // +0x9E

        public override string ToString() => Big5.Show(Name);
    }

    /// <summary>GENERAL, pool 0x4A6180, 512 × 0xF7.</summary>
    public sealed class General
    {
        public int Slot;
        public byte[] Name;                      // +0x00
        public string Face;                      // +0x0C shape path (e.g. FACE\FACE001), null = default face
        public short MaxHP, HP, MaxMP, MP;       // +0x10 +0x12 +0x14 +0x16
        public short BaseHP, BaseMP;             // +0x18 +0x1A
        public short HpTimer, MpTimer, TireTimer, SpiritDecay, SpiritGain, LoyalDecay, LoyalGain;   // +0x1C..+0x28
        public int Exp;                          // +0x2A
        public short Level;                      // +0x2E
        public short StrRaw, IntRaw;             // +0x30 +0x32
        public short Str, Int;                   // +0x34 +0x36 (with items)
        public short Spirit;                     // +0x38
        public short Tire;                       // +0x3A
        public short Loyalty;                    // +0x3C
        public short Speed;                      // +0x40
        public short InfantryMax, Infantry;      // +0x42 max / +0x44 current (徵兵 0x416415 raises +0x44 up to +0x42)
        public short CavalryMax, Cavalry;        // +0x46 max / +0x48 current
        public readonly ushort[] Pos = new ushort[5];   // +0x4A per era: city id, 0x2000 未 or 0x1000 gone
        public readonly byte[] Skills = new byte[8];     // +0x54 learned battle skills
        public readonly byte[] WiseSkills = new byte[8]; // +0x5C learned strategist skills
        public byte WiseIndex;                   // +0x64
        public readonly byte[] SkillTable = new byte[16];     // +0x65 {lvl, id}[8]
        public readonly byte[] WiseSkillTable = new byte[16]; // +0x75 {lvl, id}[8]
        public uint ForceMask;                   // +0x87
        public uint UseForce;                    // +0x8B
        public short Type;                       // +0x8F
        public int Status;                       // +0x91
        public uint Flags;                       // +0x95
        public short Horse, Weapon, Thing;       // +0x99 +0x9B +0x9D item ids
        public short Wins, Losses, Streak, BestStreak;   // +0x9F..+0xA5 battle record (0x4084C9)
        public uint BattleArrays;                // +0xA7
        public short BattleArray;                // +0xAB
        public King LoyalKing;                   // +0xBF (always null with the shipped data)
        public General Blood;                    // +0xC3
        public short Constancy = 3;              // +0xC7
        public short ConstancyAtCapture;         // +0xC9
        public King King;                        // +0xCB
        public King PrevKing;                    // +0xCF
        public Troop Troop;                      // +0xD3
        public City City;                        // +0xD7

        internal byte[] BloodName;               // load-time only

        public override string ToString() => Big5.Show(Name);
    }

    /// <summary>TROOP, pool 0x4A662C, 128 × 0x6C (SPEC_STRATEGY_MAP §7.3).</summary>
    public sealed class Troop
    {
        public int Slot;
        public int Serial;                       // +0x04 high word; 0 while free
        public int Id => Slot | (Serial << 16);
        public King King;                        // +0x08
        public General Leader;                   // +0x0C
        public General Strategist;               // +0x10
        public readonly List<General> Members = new List<General>();   // +0x1C via gen+0xDF (head insert)
        public int Money;                        // +0x20
        public int Immunity;                     // +0x24
        public int X, Y;                         // +0x28 / +0x2C
        public ushort State;                     // +0x30: 2 won, 4 lost, 0x20 halted
        public short StateTimer;                 // +0x32
        public short Losses;                     // +0x34
        public short Skirmishes;                 // +0x36
        public City Assaulting;                  // +0x38
        public City Origin;                      // +0x3C
        public City Dest;                        // +0x40
        public City Next;                        // +0x44
        public Path Path;                        // +0x48
        public int PathPoints, PointFrom, PointTo, Forward;   // +0x4C .. +0x58
        public Sango2.Game.Engine.Obj Obj;       // +0x5C map object (def 51)
        public Sango2.Game.Engine.Obj FlagObj;   // +0x60 banner above it
    }

    /// <summary>Path between two cities (0x4BD5C0, 0x14 bytes); undirected.</summary>
    public sealed class Path
    {
        public City Start, End;
        public int Length;
        public short[] Points = System.Array.Empty<short>();   // x0,y0,x1,y1,...

        /// <summary>The other end (0x422FD7).</summary>
        public City Other(City c) => c == null ? null : Start == c ? End : End == c ? Start : null;
    }

    /// <summary>ITEM from SANGO.INI (0x4C3A60, 128 × 0x56).</summary>
    public sealed class ItemDef
    {
        public int Id;
        public byte[] Name = System.Array.Empty<byte>();   // +0x00
        public ushort Flags;                     // +0x14 Attrib | Type
        public short WeaponType, WeaponObject, SearchType, Sort;   // +0x16 .. +0x1C
        public short Rate;                       // +0x1E: 100 when an [ITEM] section omits it; 0 for ids with no section (never found)
        public short Owned;                      // +0x20
        public string Sprite;                    // +0x26
        public short Level;                      // +0x36
        public short Str, Int, MaxHP, MaxMP;     // +0x38 .. +0x3E
        public short Force, Battle, Skill, Speed;// +0x40 .. +0x46
        public short HP, MP, Spirit, Loyal, Tire;// +0x48 .. +0x50
        public byte[] Description;               // +0x52

        public const ushort Used = 1, OnlyOne = 2, Weapon = 0x10, Horse = 0x20, ThingCat = 0x40, Misc = 0x80;
        public int Category => Flags & 0xF0;
    }

    /// <summary>MAGIC from MAGIC.INI (0x4A61A0, 128 × 0x16).</summary>
    public sealed class MagicDef
    {
        public int Id;
        public byte[] Name, Title;
        public short MP, Power, Attack;
        public short Attrib;     // target shape mask (主將 0x10, 全體 1, ...)
        public short Active;     // OR of target-side enum values (as the original computes it)
        public int Script;
    }

    /// <summary>WISE (strategist skill) from MAGIC.INI (0x4A61A8, 128 × 0x18).</summary>
    public sealed class WiseDef
    {
        public int Id;
        public byte[] Name;
        public int Attrib, Active, Rate, Execute, WiseLevel;
    }

    public static class Big5
    {
        /// <summary>Readable form for logs and debugging (cp950 is not available in IL2CPP by default, so this is approximate).</summary>
        public static string Show(byte[] b) => b == null ? "" : System.BitConverter.ToString(b);
    }
}
