using System;
using System.Collections.Generic;
using Sango2.Boot;
using Sango2.Data;
using Sango2.Game.Model;

namespace Sango2.Game.Engine
{
    /// <summary>Handler protocol of the object system (SPEC_STRATEGY_MAP O.4).</summary>
    public delegate int ObjHandler(Obj o, int msg, int arg);

    public static class OM
    {
        public const int Allocate = 1, Tick = 2, Remove = 3, Draw = 4;
        public const int Attack = 0x10000, Walk = 0x10001, Wait = 0x10002, Death = 0x10003, Pain = 0x10004,
                         Toucher = 0x10005, Touched = 0x10006, InitAttack = 0x10007, InitDeath = 0x10008,
                         DeathStop = 0x10009, FleeRun = 0x1000C, SetTarget = 0x20001;
        public const int Drawn = 0x1234;   // msg 4 reply: "I drew myself"
    }

    public static class OF
    {
        public const uint Man = 1, Missile = 2, Background = 4, Cavalry = 8, BlockMan = 0x10, BlockMissile = 0x20,
                          BigShape = 0x40, TriggerMan = 0x100, TriggerMissile = 0x200, NoGravity = 0x10000,
                          NonSynchronism = 0x20000, Mixer = 0x40000, WhiteLight = 0x80000, DarkLight = 0x100000;
    }

    /// <summary>Animation frame record (0x16 bytes, O.5).</summary>
    public sealed class Frame
    {
        public string ShapePath;     // resolved on demand like the resource directory
        public int Duration;
        public Frame Next;           // circular; null after SCROVER (or for a single frame, see ParseFrameList)
        public string Sound;
        public int Event;            // N, or N | 0x80000000 for '!N'
        public int Index;
        Shp _shape; bool _loaded;

        public Shp Shape(GameData d)
        {
            if (!_loaded) { _loaded = true; _shape = ShapePath == null ? null : d?.Shape(ShapePath); }
            return _shape;
        }
    }

    /// <summary>THINGS.INI [OBJECT] definition (0x2C bytes, O.9).</summary>
    public sealed class ObjDef
    {
        public int Sequence, Type = 1;
        public int ExtX, ExtY, Top, Bottom;     // 16.16
        public uint Flags;
        public int Life;
        public int Process;                    // handler index; resolved through the type table at create
        public bool HasProcess;
        public readonly Dictionary<string, Frame> Lists = new Dictionary<string, Frame>();
        public string Name;

        /// <summary>seqId → list key per Type (O.5). Unknown ids, and the slots the parser never fills, give null.</summary>
        public Frame ListFor(int seqId)
        {
            string k = null;
            switch (Type)
            {
                case 1: if (seqId == 1) k = "WAIT"; break;
                case 2:
                    switch (seqId) { case 1: k = "WAIT"; break; case 2: k = "WALK"; break; case 0x40: k = "WIN"; break; case 0x80: k = "LOSE"; break; }
                    break;
                case 3:
                    switch (seqId)
                    {
                        case 1: k = "WAIT"; break; case 2: k = "WALK"; break; case 4: k = "ATTACK"; break; case 8: k = "DEFENSE"; break;
                        case 0x10: k = "PAIN"; break; case 0x20: k = "DEATH"; break; case 0x40: k = "WIN"; break;
                    }
                    break;
                case 4:
                    switch (seqId)
                    {
                        case 1: k = "WAIT"; break; case 2: k = "WALK"; break; case 4: k = "ATTACK"; break; case 8: k = "DEFENSE"; break;
                        case 0x10: k = "PAIN"; break; case 0x20: k = "DEATH"; break; case 0x40: k = "WIN"; break;
                        case 0x800: k = "ATTACK2"; break; case 0x1000: k = "ATTACK3"; break; case 0x2000: k = "ATTACK4"; break;
                        case 0x4000: k = "ATTACK5"; break; case 0x100000: k = "ATTACK6"; break; case 0x200000: k = "ATTACK7"; break;
                        case 0x400000: k = "ATTACK8"; break; case 0x8000: k = "SPELL1"; break; case 0x10000: k = "SPELL2"; break;
                        case 0x20000: k = "SHOT1"; break; case 0x40000: k = "SHOT2"; break; case 0x80000: k = "SHOT3"; break;
                    }
                    break;
            }
            return k != null && Lists.TryGetValue(k, out var f) ? f : null;
        }

        public static readonly string[][] KeysByType =
        {
            new string[0],
            new[] { "WAIT" },
            new[] { "WAIT", "WALK", "WIN", "LOSE" },
            new[] { "WAIT", "WALK", "ATTACK", "DEFENSE", "PAIN", "DEATH", "WIN" },
            new[] { "FIRST", "WAIT", "WALK", "ATTACK", "DEFENSE", "PAIN", "DEATH", "WIN", "ATTACK2", "ATTACK3", "ATTACK4",
                    "ATTACK5", "ATTACK6", "ATTACK7", "ATTACK8", "SPELL1", "SPELL2", "SHOT1", "SHOT2", "SHOT3" },
        };
    }

    /// <summary>Object node (0xA8 bytes, O.2).</summary>
    public sealed class Obj
    {
        public int Magic = 0xFFFF;   // +0x00
        public int Id;               // +0x04 slot | serial<<16
        public int X, Y, Z;          // 16.16
        public int Vx, Vy, Vz;
        public int Friction, Gravity, Life;
        public int Dir;              // +0x2C angle256 << 16
        public uint Flags;           // +0x30
        public int Seq;              // +0x34
        public int Speed;            // +0x38
        public int ExtX, ExtY, Top, Bottom;   // +0x3C..+0x48
        public ObjHandler Handler;   // +0x4C
        public int Created;          // +0x50
        public int Ticks;            // +0x54
        public int Mix = 8;          // +0x58
        public int ScaleX = 0x10000, ScaleY = 0x10000;
        public int Busy;             // +0x6C
        public Shp ShapeOverride;    // +0x70
        public int Link;             // +0x74
        public Frame Frame;          // +0x78
        public ObjDef Def;           // +0x7C
        public object User;          // +0x84 (Troop* on the map)
        public readonly int[] UserData = new int[9];
        public int AnimCounter;      // +0x8C (user data slot 2)
        // Script effect objects (SPEC_SCRIPT_VM §6.0/§8); same offsets as above in the original, kept apart here.
        public int FadeParams;       // +0x8C a<<16|b
        public int FadeAcc;          // +0x90 16.16
        public int FadePeriod;       // +0x50
        public int Shrink;           // +0x94
        public int HitScript;        // +0x98
        public Obj Target;           // +0x88
        public short Field66 = -1;   // +0x66
        public readonly int[] Words = new int[3];   // +0x9C..+0xA4
        // battle combat types 3/4/0xC/0x10 (SPEC_BATTLE OBJ2): the same offsets mean other things there
        public int R68;              // +0x68 bit 1 parry after attack, bit 4 pushed forward
        public int R88, R8C, R90;    // +0x88 last anim-advance frame / horse heading, +0x8C fading / horse angle, +0x90 fade countdown
        public int R94;              // +0x94 soldier crit flag / general attack parameter
        public Frame Ground0, Death0; // +0x3C corpse frame delta, kept as the two list heads [I]
        public object Ref74;         // +0x74 as a pointer: a projectile's shooter Unit
        internal Obj NextNode;
        public bool Live => Magic == 0x1234;
    }

    /// <summary>
    /// The object pool and engine primitives (0x421520..0x422C0F, 0x406169). 0x800 nodes; used list in creation
    /// order, free list LIFO; ids slot | serial&lt;&lt;16 with the serial wrapping 0x10000 → 1.
    /// </summary>
    public static class Objects
    {
        public const int PoolSize = 0x800;
        static readonly Obj[] Pool = new Obj[PoolSize];
        static Obj _freeHead;
        static readonly List<Obj> Used = new List<Obj>();
        static int _serial = 1;
        public static int Count => Used.Count;

        public static readonly Dictionary<int, ObjDef> Defs = new Dictionary<int, ObjDef>();
        static readonly List<ObjDef> DefOrder = new List<ObjDef>();
        public static readonly ObjHandler[] Types = new ObjHandler[0x80];
        public static GameData Data;
        /// <summary>g_touchCallback 0x4862A8 (0x406150 no-op by default).</summary>
        public static Action<Obj, Obj> Touch;
        /// <summary>Positional sound queue 0x4698A0.</summary>
        public static Action<Obj, string> Sound;
        /// <summary>Clock for +0x50 (0x450410).</summary>
        public static Func<int> Now = () => 0;

        static Objects() { Init(); }

        /// <summary>0x421520.</summary>
        public static void Init()
        {
            Used.Clear();
            for (int i = 0; i < PoolSize; i++) Pool[i] = new Obj { Magic = 0xFFFF, Id = i };
            for (int i = 0; i < PoolSize; i++) Pool[i].NextNode = i + 1 < PoolSize ? Pool[i + 1] : null;
            _freeHead = Pool[0];
            _serial = 1;
        }

        // ---- definitions -------------------------------------------------------------------------------------

        /// <summary>0x437ABD ObjDefsLoad (after 0x436841 ObjDefsFree).</summary>
        public static void LoadDefs(SangoIni ini)
        {
            Defs.Clear(); DefOrder.Clear();
            var define = ini.First("DEFINE");
            foreach (var sec in ini.All("OBJECT"))
            {
                var d = ParseObject(sec, define);
                if (d == null) continue;
                if (DefOrder.Count >= 0x400) break;      // 0x43695F (the original crashes)
                DefOrder.Add(d);
                if (!Defs.ContainsKey(d.Sequence)) Defs[d.Sequence] = d;   // 0x436871 linear search: first wins
            }
        }

        static ObjDef ParseObject(SangoIni.Section sec, SangoIni.Section define)
        {
            var sv = sec.Get("Sequence");
            if (sv == null) return null;
            int seq = ParseValue(FirstToken(sv), define);
            if (seq == 0) return null;
            var d = new ObjDef { Sequence = seq };
            d.Name = sec.GetAscii("Name");
            var t = sec.Get("Type"); if (t != null) d.Type = ParseValue(FirstToken(t), define);
            var f = sec.Get("Flags");
            if (f != null) foreach (var tok in Tokens(f)) d.Flags |= (uint)ParseValue(tok, define);
            var l = sec.Get("Life"); if (l != null) d.Life = ParseValue(FirstToken(l), define);
            var sp = sec.Get("SPACE");
            var st = sp == null ? new List<string>() : Tokens(sp);
            if (st.Count >= 4)
            {
                d.ExtX = ParseValue(st[0], define) << 16; d.ExtY = ParseValue(st[1], define) << 16;
                d.Top = ParseValue(st[2], define) << 16; d.Bottom = ParseValue(st[3], define) << 16;
            }
            else { d.ExtX = 16 << 16; d.ExtY = 16 << 16; d.Top = 64 << 16; d.Bottom = 0; }
            var p = sec.Get("Process");
            if (p != null) { d.Process = ParseValue(FirstToken(p), define); d.HasProcess = true; }
            var dir = sec.GetAscii("Directory");
            if (dir == null) dir = ""; else { dir = dir.Trim(); if (!dir.EndsWith("\\")) dir += "\\"; }
            int ti = d.Type >= 1 && d.Type <= 4 ? d.Type : 0;
            foreach (var key in ObjDef.KeysByType[ti])
            {
                var v = sec.Get(key);
                if (v != null) d.Lists[key] = ParseFrameList(v, dir, define, true);
            }
            return d;
        }

        /// <summary>0x436B9A ParseFrameList: the '#' duration also rewrites the previous frame; SCROVER ends a one-shot.</summary>
        static Frame ParseFrameList(byte[] v, string dir, SangoIni.Section define, bool indexed)
        {
            int dur = 1, idx = 0;
            Frame head = null, prev = null;
            foreach (var tok in Tokens(v))
            {
                char c = tok[0];
                if (c == '#') { dur = ParseValue(tok.Substring(1), define); if (prev != null) prev.Duration = dur; }
                else if (c == '$') { if (prev != null) prev.Sound = tok.Substring(1); }
                else if (c == '@') { if (prev != null) prev.Event = ParseValue(tok.Substring(1), define); }
                else if (c == '!') { if (prev != null) prev.Event = ParseValue(tok.Substring(1), define) | unchecked((int)0x80000000); }
                else if (string.Equals(tok, "SCROVER", StringComparison.OrdinalIgnoreCase)) { if (prev != null) prev.Next = null; return head; }
                else if (tok.EndsWith("*")) { }
                else
                {
                    var fr = new Frame { ShapePath = ShapePath(dir + tok), Duration = dur, Next = head, Index = indexed ? idx++ : 0 };
                    if (head == null) head = fr;
                    if (prev != null) prev.Next = fr;
                    prev = fr;
                }
            }
            return head;
        }

        /// <summary>0x46AF90 without the SHAPE root and the .SHP extension (GameData.Shape adds both).</summary>
        static string ShapePath(string p)
        {
            p = p.TrimStart('\\');
            if (p.EndsWith(".SHP", StringComparison.OrdinalIgnoreCase)) p = p.Substring(0, p.Length - 4);
            return p.ToUpperInvariant();
        }

        /// <summary>0x436A1C ParseValue.</summary>
        static int ParseValue(string s, SangoIni.Section define, int depth = 0)
        {
            if (string.IsNullOrEmpty(s) || depth > 16) return 0;
            if (s[0] == '%') s = s.Substring(1);
            else if (s[0] >= '0' && s[0] <= '9') return StrToL(s);
            var v = define?.Get(s);
            if (v == null) return 0;
            return ParseValue(FirstToken(v), define, depth + 1);
        }

        /// <summary>strtol(s, 0, 0): 0x hex, leading-0 octal, decimal; stops at the first invalid char.</summary>
        static int StrToL(string s)
        {
            int i = 0; bool neg = false;
            if (i < s.Length && (s[i] == '-' || s[i] == '+')) { neg = s[i] == '-'; i++; }
            int b = 10;
            if (i + 1 < s.Length && s[i] == '0' && (s[i + 1] == 'x' || s[i + 1] == 'X')) { b = 16; i += 2; }
            else if (i < s.Length && s[i] == '0') b = 8;
            long v = 0;
            for (; i < s.Length; i++)
            {
                int dg = s[i] >= '0' && s[i] <= '9' ? s[i] - '0' : s[i] >= 'a' && s[i] <= 'f' ? s[i] - 'a' + 10 : s[i] >= 'A' && s[i] <= 'F' ? s[i] - 'A' + 10 : 99;
                if (dg >= b) break;
                v = v * b + dg;
            }
            return (int)(neg ? -v : v);
        }

        static string FirstToken(byte[] v) { var t = Tokens(v); return t.Count > 0 ? t[0] : ""; }

        /// <summary>NextToken 0x4682B0: separators space, TAB, CR/LF, '+', ',', '='.</summary>
        static List<string> Tokens(byte[] v)
        {
            var r = new List<string>();
            var sb = new System.Text.StringBuilder();
            foreach (byte b in v)
            {
                if (b == ' ' || b == '\t' || b == '\n' || b == '\r' || b == '+' || b == ',' || b == '=')
                { if (sb.Length > 0) { r.Add(sb.ToString()); sb.Clear(); } }
                else sb.Append((char)b);
            }
            if (sb.Length > 0) r.Add(sb.ToString());
            return r;
        }

        // ---- pool --------------------------------------------------------------------------------------------

        /// <summary>0x421639.</summary>
        static Obj Alloc()
        {
            var o = _freeHead;
            if (o == null) { UnityEngine.Debug.LogWarning("AllocateObjectNode : Overflow !!"); return null; }
            _freeHead = o.NextNode;
            Used.Add(o);
            o.Magic = 0x1234;
            o.Id |= _serial << 16;
            if (++_serial == 0x10000) _serial = 1;
            o.NextNode = null;
            return o;
        }

        /// <summary>0x421725 / 0x421A43: no message; a double free is ignored.</summary>
        public static void Free(Obj o)
        {
            if (o == null || !Used.Remove(o)) return;
            o.Magic = 0xFFFF;
            o.Id &= 0xFFFF;
            o.NextNode = _freeHead;
            _freeHead = o;
        }

        /// <summary>0x421A54: free everything without messages.</summary>
        public static void FreeAll() { foreach (var o in Used.ToArray()) Free(o); }

        /// <summary>0x4227FF: msg 3 to each, then free if the handler did not.</summary>
        public static void RemoveAll()
        {
            foreach (var o in Snapshot()) { if (!o.Live) continue; o.Handler(o, OM.Remove, 0); if (o.Live) Free(o); }
        }

        /// <summary>0x421A80.</summary>
        public static Obj FromId(int id)
        {
            if (id == 0) return null;
            int slot = id & 0xFFFF;
            if (slot >= PoolSize) return null;
            var o = Pool[slot];
            return o.Id == id ? o : null;
        }

        public static int IdOf(Obj o) => o == null ? 0 : o.Id;

        /// <summary>Safe iteration (0x421B15/0x421B6F): a snapshot; entries freed since are skipped by callers.</summary>
        public static Obj[] Snapshot() => Used.ToArray();
        public static IReadOnlyList<Obj> All => Used;

        /// <summary>0x4226AB.</summary>
        public static void Broadcast(int msg)
        {
            foreach (var o in Snapshot()) if (o.Live) o.Handler(o, msg, 0);
        }

        /// <summary>0x4217FE ObjCreate.</summary>
        public static Obj Create(int x, int y, int z, int arg4, int seqId)
        {
            if (!Defs.TryGetValue(seqId, out var def)) { UnityEngine.Debug.LogWarning("找不到物件編號 : " + seqId); return null; }
            var o = Alloc();
            if (o == null) return null;
            o.X = x << 16; o.Y = y << 16; o.Z = z << 16; o.Dir = (arg4 & 0xFF) << 16;
            o.Vx = o.Vy = o.Vz = 0; o.Friction = 0; o.Gravity = 0; o.Speed = 0;
            o.ExtX = def.ExtX; o.ExtY = def.ExtY; o.Top = def.Top; o.Bottom = def.Bottom;
            o.Flags = def.Flags; o.Life = def.Life;
            o.Frame = def.ListFor(1);   // 0x4368BC: head of the WAIT list
            if (o.Frame == null) throw new InvalidOperationException($"物件[{seqId}] : 無法取得最初始的shape");
            o.Seq = 1; o.Busy = 0; o.Link = 0; o.Mix = 8; o.ScaleX = o.ScaleY = 0x10000; o.ShapeOverride = null;
            o.Ticks = o.Frame.Duration;
            o.Handler = Resolve(def);
            o.Created = Now(); o.Def = def; o.User = null; Array.Clear(o.UserData, 0, 9); o.AnimCounter = 0;
            o.FadeParams = o.FadeAcc = o.FadePeriod = o.Shrink = o.HitScript = 0; o.Target = null; o.Field66 = -1; Array.Clear(o.Words, 0, 3);
            o.R68 = o.R88 = o.R8C = o.R90 = o.R94 = 0; o.Ground0 = o.Death0 = null; o.Ref74 = null;
            o.Handler(o, OM.Allocate, 0);
            return o;
        }

        /// <summary>Def +0x20: TypeHandler(Process) (0x422BEB); absent, out of range or unregistered → 0x422847.</summary>
        static ObjHandler Resolve(ObjDef d)
        {
            if (!d.HasProcess) return DefaultHandler;
            if (d.Process == 0) return NoOp;                       // slot 0 = 0x422C0A
            if (d.Process < 0 || d.Process >= 0x80) return DefaultHandler;
            return Types[d.Process] ?? DefaultHandler;
        }

        static int NoOp(Obj o, int msg, int arg) => 0;

        /// <summary>0x422847 DefaultObjectProcess.</summary>
        public static int DefaultHandler(Obj o, int msg, int arg)
        {
            if (msg == OM.Tick) AnimTick(o);
            else if (msg == OM.Remove) Free(o);
            return 1;
        }

        // ---- animation ---------------------------------------------------------------------------------------

        static void Fire(Obj o, Frame f)
        {
            if (f.Event != 0)
            {
                if ((f.Event & unchecked((int)0x80000000)) != 0) o.Handler(o, unchecked((int)0x80000000), f.Event & 0x7FFFFFFF);
                else o.Handler(o, f.Event, 0);
            }
            if (f.Sound != null) Sound?.Invoke(o, f.Sound);
        }

        /// <summary>0x421BF2: 1 advanced, 0 not, -1 a one-shot ended.</summary>
        public static int AnimTick(Obj o)
        {
            o.Ticks -= 1;
            int r = 0;
            while (o.Ticks == 0)
            {
                var nxt = o.Frame.Next;
                if (nxt == null) { o.Busy = 0; return -1; }
                o.Frame = nxt; o.Ticks = nxt.Duration;
                Fire(o, nxt); r = 1;
            }
            return r;
        }

        /// <summary>0x421CF5.</summary>
        public static int AnimSkip(Obj o) { o.Ticks = 1; return AnimTick(o); }

        /// <summary>0x421E1B SetSequence: 1 ok, 0 refused (busy commander), -1 no such list.</summary>
        public static int SetSequence(Obj o, int seqId)
        {
            var list = o.Def.ListFor(seqId);
            if (o.Def.Type == 4 && !(o.Busy == 0 || seqId == 0x20 || seqId == 0x40)) return 0;
            o.Ticks = 0;
            var f = list;
            do
            {
                if (f == null) { o.Busy = 0; return -1; }
                o.Frame = f; o.Seq = seqId; o.Ticks = f.Duration;
                Fire(o, f);
                f = o.Frame.Next;
            } while (o.Ticks == 0);
            if ((o.Flags & OF.NonSynchronism) != 0) o.Ticks += Rng.Rand(5);
            return 1;
        }

        // ---- movement and collision --------------------------------------------------------------------------

        /// <summary>0x4684D0: float32 length of a 16.16 vector, back in 16.16.</summary>
        public static int VecLen(int a, int b, int c)
        {
            float x = a / 65536f, y = b / 65536f, z = c / 65536f;
            return (int)((float)Math.Sqrt(x * x + y * y + z * z) * 65536f);
        }

        /// <summary>0x4228B3: slow the velocity by Friction along its direction; an axis that would flip stops.</summary>
        public static void ApplyFriction(Obj o)
        {
            int fr = o.Friction, fx, fy, fz;
            int d = VecLen(o.Vx, o.Vy, o.Vz);
            if (d != 0) { fx = (int)((double)o.Vx / d * fr); fy = (int)((double)o.Vy / d * fr); fz = (int)((double)o.Vz / d * fr); }
            else fx = fy = fz = Math.Sign(fr);
            o.Vx = Decel(o.Vx, fx); o.Vy = Decel(o.Vy, fy); o.Vz = Decel(o.Vz, fz);
        }

        static int Decel(int v, int f)
        {
            int s = Math.Sign(v); v -= f;
            return s != 0 && Math.Sign(v) != s ? 0 : v;
        }

        /// <summary>0x422AB1: the generic physics object (msg 2 moves, gravity, anim, lifetime; msg 3 destroys).</summary>
        public static int PhysTick(Obj o, int msg)
        {
            if (msg == OM.Tick)
            {
                o.X += o.Vx; o.Y += o.Vy; o.Z += o.Vz;
                if ((o.Friction != 0 && (o.Vx != 0 || o.Vy != 0 || o.Vz != 0)) || o.Friction < 0) ApplyFriction(o);
                if (((o.Flags & OF.NoGravity) == 0 || o.Gravity != 0) && o.Z > 0) o.Vz -= 2 * (o.Gravity != 0 ? o.Gravity : 0xA000);
                else if (o.Z < 0) { o.Z = 0; o.Vz = 0; }
                AnimTick(o);
                if (o.Life != 0 && --o.Life == 0) { Free(o); return 0; }
            }
            else if (msg == OM.Remove) Free(o);
            return 1;
        }

        /// <summary>0x422443.</summary>
        public static void Translate(Obj o, int dx, int dy, int dz) { o.X += dx; o.Y += dy; o.Z += dz; }

        /// <summary>0x4223CE: move only if the collision scan allows it; triggers fire either way.</summary>
        public static void MoveCollide(Obj o, int dx, int dy, int dz)
        {
            if (CollideScan(o, dx, dy, dz)) Translate(o, dx, dy, dz);
        }

        /// <summary>0x422348: angle in 1/0x1000000 turns; ftol truncation toward zero.</summary>
        public static int MovePolar(Obj o, int angle, int speed)
        {
            if (o == null) return 0;
            double rad = angle * 3.1415926 / 8388608.0;
            int dx = (int)(Math.Cos(rad) * speed * 65536.0);
            int dy = (int)(Math.Sin(rad) * speed * 65536.0);
            MoveCollide(o, dx, dy, 0);
            return 1;
        }

        /// <summary>0x406169 CollideScan. Uses the mover's extX for the y test too (original bug).</summary>
        public static bool CollideScan(Obj o, int dx, int dy, int dz)
        {
            int nx = o.X + dx, ny = o.Y + dy, nz = o.Z + dz;
            bool ok = true;
            foreach (var p in Snapshot())
            {
                if (p == o || !p.Live) continue;
                if (Math.Abs((long)nx - p.X) <= (long)o.ExtX + p.ExtX && Math.Abs((long)ny - p.Y) <= (long)o.ExtX + p.ExtY
                    && (long)nz + o.Bottom <= (long)p.Z + p.Top && (long)p.Z + p.Bottom <= (long)nz + o.Top)
                {
                    if (((o.Flags & OF.Man) != 0 && (p.Flags & OF.BlockMan) != 0) || ((o.Flags & OF.Missile) != 0 && (p.Flags & OF.BlockMissile) != 0)) ok = false;
                    if (((o.Flags & OF.TriggerMan) != 0 && (p.Flags & OF.Man) != 0) || ((o.Flags & OF.TriggerMissile) != 0 && (p.Flags & OF.Missile) != 0))
                        Touch?.Invoke(o, p);
                }
            }
            return ok;
        }
    }
}
