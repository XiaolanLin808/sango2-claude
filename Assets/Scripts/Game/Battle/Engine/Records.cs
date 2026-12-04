using Sango2.Game.Engine;
using Sango2.Game.Model;

namespace Sango2.Game.Battle.Engine
{
    // Battle records (SPEC_BATTLE Part 2 OBJ1.2, vocabulary §0.3). Offsets are the original's; the records are
    // classes and the side identity is the object (the original compares against &Side0 = 0x4A8A60).

    /// <summary>Unit+0x2C flag bits.</summary>
    public static class UF
    {
        public const uint General = 1;          // the Side's own Unit (0x43B6A8)
        public const uint PoolA = 2;            // soldier from General+0x42/+0x44 (Infantry)
        public const uint PoolB = 4;            // soldier from General+0x46/+0x48 (Cavalry); ForceInfo column B (0x43B6C9)
        public const uint FallBack = 0x100;     // general falling back (主將後退), set by 0x43C795
        public const uint F200 = 0x200;         // only tested by 0x43BDE0 (no callers); setter unknown
        public const uint Probing = 0x1000;     // temporary around the cell probe 0x43C20D
        public const uint Dead = 0x2000;        // dead / free slot (0x43B556)
        public const uint Retreat = 0x4000;     // retreating (0x43B67F)
        public const uint LeftField = 0x8000;   // walked off the grid edge while retreating
    }

    /// <summary>Side+0x80 command-state bits (§0.3).</summary>
    public static class SideCmd
    {
        public const uint AllOut = 1;           // 全軍突擊 issued (0x4448B2; AI/demo latch)
        public const uint Sortie = 2;           // 武將出擊
        public const uint Withdraw = 4;         // 全軍撤退
        public const uint Protect = 8;          // 保護主將
        public const uint HoldBack = 0x10;      // 主將後退; also blocks casting (0x43B887)
    }

    /// <summary>Side+0x84 capability bits (war-prep tactics 0x44D450, builtins).</summary>
    public static class SideCap
    {
        public const uint HpRegen = 1;          // +0x88 = HP regen rate
        public const uint MpRegen = 2;          // +0x88 = MP regen rate
        public const uint NoRetreat = 4;        // set by 0x43A924
        public const uint CanHold = 8;          // 主將待機/後退 enabled
        public const uint CanProtect = 0x10;    // 保護主將 enabled
        public const uint GaugeRate = 0x20;     // tested by 0x43E72E
        public const uint FadeOnRetreat = 0x40; // general Obj gets 0x1000B on retreat (0x4447B7)
        public const uint CostPct = 0x80;       // skill gauge cost scaled by +0x88 % (0x43BAE3)
        public const uint NoAutoSkill = 0x100;  // blocks casting (0x43B887)
        public const uint StrikeBonus = 0x200;  // +0x74 added to the general's strike (0x43D4CB)
    }

    /// <summary>Unit record (0x48 bytes): a soldier at Side+0xB4+i*0x48, or the general at Side+0x00.</summary>
    public class Unit
    {
        // +0x00..+0x07: not used by the battle code found so far.
        public int X, Y;                 // +0x08 / +0x0C current cell
        public int PrevX, PrevY;         // +0x10 / +0x14 previous cell (0x43BF26)
        public int Index;                // +0x18 index in the side's soldier array (not set for the general)
        public uint ForceBit;            // +0x1C soldier type bit (General+0x8B), the ForceInfo key
        public int Group;                // +0x20 order group 0..7 (0 = general)
        public int Order;                // +0x24 current order (0x43AEE5 / 0x43AF0C)
        public int F28;                  // +0x28 cleared at creation; meaning open (OBJ1.5 q1)
        public uint Flags;               // +0x2C UF bits
        public int Stamp;                // +0x30 frame of the last processing (0x43BE32)
        public int ActionT;              // +0x34 action countdown (0x43B574)
        public int ScanT;                // +0x38 attack cooldown / scan countdown (0x43BCA7)
        public int Hold;                 // +0x3C freeze / extra delay (9999 while paused)
        public SideRec Side;             // +0x40 owning side (the Side itself for the general Unit)
        public Obj Obj;                  // +0x44 engine object; Obj+0x84 (Obj.User) points back

        /// <summary>Links both ways: Unit+0x44 = o, o+0x84 = this (0x442A1A / 0x442B08).</summary>
        public void Link(Obj o)
        {
            Obj = o;
            if (o != null) o.User = this;
        }
    }

    /// <summary>
    /// Side record (Side0 0x4A8A60, Side1 0x4B03A0). It begins with the general's own Unit (+0x00..+0x47), so
    /// this class extends <see cref="Unit"/> and <c>Side == this</c>. Named SideRec to stay clear of Map.Side.
    /// </summary>
    public sealed class SideRec : Unit
    {
        public const int MaxUnits = 200;          // 0x43A971 rejects index 200
        public const int GaugeFull = 120000;      // 0x43B887

        public readonly int Number;               // 0 = Side0, 1 = Side1 (identity of the address)
        public General Gen;                       // +0x48 commanding general
        public int Gauge;                         // +0x4C skill gauge, 60000 at setup, max 120000
        public int StartHP;                       // +0x50 general HP at battle start
        public int Invulnerable;                  // +0x54 general invulnerable when == 1 (builtin 0x4207DC)
        public int Used;                          // +0x58 used soldier slots
        public int Alive;                         // +0x5C living soldiers
        public int Form;                          // +0x60 battle-order row (0x4A6674 / 0x4A6678)
        public int Advance64;                     // +0x64 0x43A0C0 (War.S Advance64)
        public int Mode68;                        // +0x68 war-prep mode (War.S Mode68)
        public uint UseForce;                     // +0x6C general's UseForce (+0x8B)
        public int Power = 150;                   // +0x70 combat-strength % (War.S Atk70)
        public int GenAtk74;                      // +0x74 general strike bonus with SideCap.StrikeBonus (War.S GenAtk74)
        public int AllOutTime;                    // +0x78 GetTickCount stamp of 0x4448B2
        public int AiT;                           // +0x7C AI countdown
        public uint Cmd;                          // +0x80 SideCmd bits
        public uint Caps;                         // +0x84 SideCap bits (War.S Flags84)
        public int Val88;                         // +0x88 regen rate / cost % (War.S Val88)
        public int Acc8C;                         // +0x8C regen accumulator (War.S Val8C)
        public int Rate90;                        // +0x90 gauge-rate level -3..3 (War.S Charge90)
        public readonly int[] Orders = new int[8];        // +0x94 group orders
        public readonly Unit[] Units = new Unit[MaxUnits]; // +0xB4 soldiers
        public Unit TargetCache;                  // +0x38F4 order-7 target iterator (0x43CDD3)

        public SideRec(int number)
        {
            Number = number;
            Reset();
        }

        /// <summary>All fields to zero (BSS state), the general Unit's side to this, Power 150 (0x43A1C4).</summary>
        public void Reset()
        {
            X = Y = PrevX = PrevY = Index = Group = Order = F28 = Stamp = ActionT = ScanT = Hold = 0;
            ForceBit = Flags = 0; Side = this; Obj = null;
            Gen = null; Gauge = StartHP = Invulnerable = Used = Alive = Form = Advance64 = Mode68 = 0;
            UseForce = 0; Power = 150; GenAtk74 = AllOutTime = AiT = 0; Cmd = Caps = 0; Val88 = Acc8C = Rate90 = 0;
            System.Array.Clear(Orders, 0, Orders.Length);
            for (int i = 0; i < MaxUnits; i++) Units[i] = new Unit();
            TargetCache = null;
        }
    }
}
