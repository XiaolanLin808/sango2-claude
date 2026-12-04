using System;
using System.Collections.Generic;

namespace Sango2.Game.Script
{
    /// <summary>
    /// A VM value {int32 value, int32 type} (SPEC_SCRIPT_VM §2.4). Strings are Big5 byte arrays in <see cref="R"/>;
    /// engine pointers kept in globals (General*, ...) are carried as references in <see cref="R"/> with type 0.
    /// </summary>
    public struct Val
    {
        public int I;
        public object R;
        public bool IsStr => R is byte[];
        public byte[] Str => R as byte[] ?? Array.Empty<byte>();
        public static Val Int(int v) => new Val { I = v };
        public static Val S(byte[] s) => new Val { R = s ?? Array.Empty<byte>() };
        public static Val Ref(object o) => new Val { R = o, I = o == null ? 0 : 1 };
        public static readonly Val Zero = default;
    }

    /// <summary>A loaded .SO file (ScriptFile, §2.2/§3).</summary>
    public sealed class SoFile
    {
        public byte[] Buf;
        public Entry[] Entries;
        public byte[][] Strings;
        public Val[] Vars;

        public struct Entry { public int Code, NArgs, Id; public byte[] Name; }

        public static SoFile Load(byte[] b)
        {
            int R(int o) => BitConverter.ToInt32(b, o);
            int tbl = R(0x18), n = R(0x1C), stbl = R(0x20), ns = R(0x24), nv = R(0x28);
            var f = new SoFile { Buf = b, Entries = new Entry[n], Strings = new byte[ns][], Vars = new Val[nv + 1] };
            for (int i = 0; i < ns; i++) f.Strings[i] = CStr(b, R(stbl + 4 * i));
            for (int i = 0; i < n; i++)
            {
                int e = tbl + 16 * i;
                f.Entries[i] = new Entry { Code = R(e), NArgs = R(e + 4), Name = CStr(b, R(e + 8)), Id = R(e + 12) };
            }
            return f;
        }

        static byte[] CStr(byte[] b, int o)
        {
            int e = o; while (e < b.Length && b[e] != 0) e++;
            var r = new byte[e - o]; Array.Copy(b, o, r, 0, r.Length); return r;
        }

        public int FindId(int id) { for (int i = 0; i < Entries.Length; i++) if (Entries[i].Id == id) return i; return -1; }
        public int FindName(byte[] name)
        {
            for (int i = 0; i < Entries.Length; i++) if (Same(Entries[i].Name, name)) return i;
            return -1;
        }

        public static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }

    /// <summary>Thread (0x48 bytes, §2.3).</summary>
    public sealed class ScriptThread
    {
        public SoFile File;
        public int EntryIndex, Slot;
        public int IP, FP;
        public readonly List<Val> Stack = new List<Val>(0x20);
        public int Owner;
        public Func<bool> Wait;        // non-null = waiting while it returns true
        public byte[] Name => File.Entries[EntryIndex].Name;

        public int SP => Stack.Count;
        public void Push(Val v) => Stack.Add(v);
        public Val Pop()
        {
            if (Stack.Count == 0) return Val.Zero;
            var v = Stack[Stack.Count - 1]; Stack.RemoveAt(Stack.Count - 1); return v;
        }
        public int PopI() => Pop().I;
    }

    /// <summary>
    /// The "Smart Script" VM (0x463A30..0x468230; SPEC_SCRIPT_VM). Slot 0 = SYSTEM.SO, slot 1 = MAGIC.SO.
    /// One <see cref="Tick"/> per fixed logic step from the states that run scripts (1, 2, 3, 4, 7).
    /// </summary>
    public static class Vm
    {
        public delegate Val Native(Val[] a);

        public static readonly Val[] G = new Val[64];                 // 0x4A6878
        public static readonly SoFile[] Files = new SoFile[10];       // 0x4A6980
        public static readonly Native[] Natives = new Native[0x400];  // 0x4A69B0
        static readonly List<ScriptThread> Threads = new List<ScriptThread>();
        public static ScriptThread Current;                           // 0x4A69A8
        static Func<bool> _pending;                                   // 0x4A6860

        public static Action<string> Log = s => UnityEngine.Debug.Log(s);

        public static bool Loaded => Files[0] != null;

        public static void Load(Func<string, byte[]> read)
        {
            Array.Clear(Files, 0, Files.Length);
            Threads.Clear();
            Array.Clear(G, 0, G.Length);
            int slot = 0;
            foreach (var name in new[] { "SCRIPT\\SYSTEM.SO", "SCRIPT\\MAGIC.SO" })
            {
                var b = read(name);
                if (b == null) { Log("Can't find Script file : " + name); continue; }
                Files[slot++] = SoFile.Load(b);
            }
        }

        public static IReadOnlyList<ScriptThread> All => Threads;

        // ---- starting threads (0x4650E0 / 0x4653F0) -----------------------------------------------------------

        static ScriptThread Start(int slot, int entry, int owner, Val[] args)
        {
            var f = Files[slot]; var e = f.Entries[entry];
            var t = new ScriptThread { File = f, Slot = slot, EntryIndex = entry, Owner = owner };
            for (int i = 0; i < e.NArgs; i++) t.Push(args != null && i < args.Length ? args[i] : Val.Zero);
            t.Push(Val.Int(0)); t.Push(Val.Int(0)); t.FP = t.SP - 1;
            t.IP = e.Code;
            Threads.Add(t);
            return t;
        }

        /// <summary>0x41F740 RunScript(obj, id, a1, a2, a3).</summary>
        public static bool Run(int owner, int id, int a1 = 0, int a2 = 0, int a3 = 0)
        {
            for (int s = 0; s < Files.Length; s++)
            {
                var f = Files[s]; if (f == null) continue;
                int e = f.FindId(id);
                if (e >= 0) { Start(s, e, owner, new[] { Val.Int(a1), Val.Int(a2), Val.Int(a3) }); return true; }
            }
            Log("\nCan't open script " + id);
            return false;
        }

        /// <summary>0x4653F0: start by name (SYSTEM.SO first).</summary>
        public static bool RunByName(int owner, byte[] name, Val[] args)
        {
            for (int s = 0; s < Files.Length; s++)
            {
                var f = Files[s]; if (f == null) continue;
                int e = f.FindName(name);
                if (e >= 0) { Start(s, e, owner, args); return true; }
            }
            return false;
        }

        public static bool AnyRunning(byte[] name)
        {
            foreach (var t in Threads) if (SoFile.Same(t.Name, name)) return true;
            return false;
        }

        public static bool AnyRunningId(int id)
        {
            foreach (var t in Threads) if (t.File.Entries[t.EntryIndex].Id == id) return true;
            return false;
        }

        /// <summary>0x464D70: the native being executed wants the thread to wait while <paramref name="stillWaiting"/> is true.</summary>
        public static void RequestWait(Func<bool> stillWaiting) => _pending = stillWaiting;

        /// <summary>0x4657C0.</summary>
        public static void KillAll() { Threads.Clear(); Current = null; }

        /// <summary>0x465700.</summary>
        public static void Tick()
        {
            int i = 0;
            while (i < Threads.Count)
            {
                var t = Threads[i]; Current = t;
                int r;
                try { r = RunThread(t); }
                catch (Exception ex) { Log($"[Vm] {System.Text.Encoding.ASCII.GetString(t.Name)} @{t.IP:x}: {ex}"); r = -1; }
                if (r == -1) { int k = Threads.IndexOf(t); if (k >= 0) Threads.RemoveAt(k); if (k >= 0 && k < i) i--; }
                else i++;
            }
        }

        static int RunThread(ScriptThread t)
        {
            if (t.Wait != null)
            {
                if (t.Wait()) return 0;
                t.Wait = null;
            }
            int r;
            do
            {
                int op = Fetch(t);
                r = op >= 0 && op < 0x5A ? Exec(t, op) : 0;
            } while (r == 1);
            return r;
        }

        static int Fetch(ScriptThread t) { int v = BitConverter.ToInt32(t.File.Buf, t.IP); t.IP += 4; return v; }

        static int Install(ScriptThread t)
        {
            var w = _pending; _pending = null;
            if (w == null) return 1;
            if (!w()) return 1;
            t.Wait = w;
            return 0;
        }

        static float F(int v) => BitConverter.Int32BitsToSingle(v);
        static int FI(float v) => BitConverter.SingleToInt32Bits(v);
        static Val B(bool b) => Val.Int(b ? 1 : 0);

        static int Cmp(Val a, Val b)
        {
            var x = a.IsStr ? a.Str : Array.Empty<byte>(); var y = b.IsStr ? b.Str : Array.Empty<byte>();
            int n = Math.Min(x.Length, y.Length);
            for (int i = 0; i < n; i++) if (x[i] != y[i]) return x[i] < y[i] ? -1 : 1;
            return x.Length.CompareTo(y.Length);
        }

        static void Store(Val[] arr, int k, Val v) { if (k >= 0 && k < arr.Length) arr[k] = v; }
        static Val Load(Val[] arr, int k) => k >= 0 && k < arr.Length ? arr[k] : Val.Zero;
        static void StoreL(ScriptThread t, int k, Val v) { int i = t.FP + k; if (i >= 0 && i < t.SP) t.Stack[i] = v; }
        static Val LoadL(ScriptThread t, int k) { int i = t.FP + k; return i >= 0 && i < t.SP ? t.Stack[i] : Val.Zero; }
        static void IncL(ScriptThread t, int k, int d) { int i = t.FP + k; if (i >= 0 && i < t.SP && !t.Stack[i].IsStr) { var v = t.Stack[i]; v.I += d; v.R = null; t.Stack[i] = v; } }
        static void IncA(Val[] arr, int k, int d) { if (k >= 0 && k < arr.Length && !arr[k].IsStr) { arr[k].I += d; arr[k].R = null; } }

        static int Exec(ScriptThread t, int op)
        {
            var f = t.File;
            switch (op)
            {
                case 0x00: case 0x41: case 0x43: case 0x44: return 1;
                case 0x01:   // RETV n
                {
                    int n = Fetch(t);
                    var rv = t.Pop();
                    int r = Return(t, n);
                    t.Push(rv);
                    return r;
                }
                case 0x02: return Return(t, Fetch(t));
                case 0x03: { int n = Fetch(t); for (int i = 0; i < n; i++) t.Push(Val.Zero); return 1; }
                case 0x04:
                {
                    int addr = Fetch(t);
                    t.Push(Val.Int(t.IP)); t.Push(Val.Int(t.FP));
                    t.IP = addr; t.FP = t.SP - 1;
                    return 1;
                }
                case 0x05: return CallNative(t, Fetch(t), Fetch(t));
                case 0x06: t.Push(Val.Int(Fetch(t))); return 1;
                case 0x07: { int i = Fetch(t); t.Push(Val.S(i >= 0 && i < f.Strings.Length ? f.Strings[i] : null)); return 1; }
                case 0x08: t.Push(LoadL(t, Fetch(t))); return 1;
                case 0x09: t.Push(Load(f.Vars, Fetch(t))); return 1;
                case 0x0A: t.Push(Load(G, Fetch(t))); return 1;
                case 0x0B: { int k = Fetch(t); StoreL(t, k, t.Pop()); return 1; }
                case 0x0C: { int k = Fetch(t); Store(f.Vars, k, t.Pop()); return 1; }
                case 0x0D: { int k = Fetch(t); Store(G, k, t.Pop()); return 1; }
                case 0x0E: t.Pop(); return 1;
                case 0x1A: t.Push(Val.Int(-t.PopI())); return 1;
                case 0x1B: t.Push(Val.Int(FI(-F(t.PopI())))); return 1;
                case 0x1C: t.Push(Val.Int(~t.PopI())); return 1;
                case 0x1D: IncL(t, Fetch(t), 1); return 1;
                case 0x1E: IncA(f.Vars, Fetch(t), 1); return 1;
                case 0x1F: { int k = Fetch(t); if ((uint)k < 64) IncA(G, k, 1); return 1; }
                case 0x20: IncL(t, Fetch(t), -1); return 1;
                case 0x21: IncA(f.Vars, Fetch(t), -1); return 1;
                case 0x22: { int k = Fetch(t); if ((uint)k < 64) IncA(G, k, -1); return 1; }
                case 0x38: t.Push(B(!Truthy(t.Pop()))); return 1;
                case 0x3B: t.IP = Fetch(t); return 1;
                case 0x3C: { int a = Fetch(t); if (t.PopI() != 0) t.IP = a; return 1; }
                case 0x3D: { int a = Fetch(t); var v = t.Pop(); if (v.I == 0 && v.R == null) t.IP = a; return 1; }
                case 0x40:
                {
                    int k = Fetch(t), a = Fetch(t);
                    var v = t.Pop();
                    if (v.R == null && v.I == k) t.IP = a; else t.Push(v);
                    return 1;
                }
                case 0x42:
                {
                    int n = t.PopI();
                    if (n <= 0) return 1;
                    int c = n - 1;   // CountDown is tested immediately: n ticks later the thread continues
                    t.Wait = () => { if (c > 0) { c--; return true; } return false; };
                    return 0;
                }
                case 0x45:
                {
                    var name = t.Pop().Str;
                    _pending = () => AnyRunning(name);
                    return Install(t);
                }
                case 0x46: t.Push(B(AnyRunning(t.Pop().Str))); return 1;
                case 0x47:
                {
                    var a4 = t.Pop(); var a3 = t.Pop(); var a2 = t.Pop(); var a1 = t.Pop(); var name = t.Pop().Str;
                    RunByName(t.Owner, name, new[] { a1, a2, a3, a4 });
                    return 1;
                }
                case 0x48: t.Push(Val.Int(FI(t.PopI()))); return 1;
                case 0x49: t.Push(Val.S(System.Text.Encoding.ASCII.GetBytes(t.PopI().ToString()))); return 1;
                case 0x4A: t.Push(Val.Int((int)F(t.PopI()))); return 1;
                case 0x4B: t.Push(Val.S(System.Text.Encoding.ASCII.GetBytes(((double)F(t.PopI())).ToString("G10", System.Globalization.CultureInfo.InvariantCulture)))); return 1;
                case 0x4C: case 0x4D: t.Pop(); t.Push(Val.Zero); return 1;
                case 0x4E: { int b = Fetch(t); int i = t.PopI(); t.Push(LoadL(t, b + i)); return 1; }
                case 0x4F: { int b = Fetch(t); int i = t.PopI(); t.Push(Load(f.Vars, b + i)); return 1; }
                case 0x50: { int b = Fetch(t); int i = t.PopI(); t.Push(Load(G, b + i)); return 1; }
                case 0x51: { int b = Fetch(t); int i = t.PopI(); var v = t.Pop(); StoreL(t, b + i, v); return 1; }
                case 0x52: { int b = Fetch(t); int i = t.PopI(); var v = t.Pop(); Store(f.Vars, b + i, v); return 1; }
                case 0x53: { int b = Fetch(t); int i = t.PopI(); var v = t.Pop(); Store(G, b + i, v); return 1; }
                case 0x54: { int b = Fetch(t); IncL(t, b + t.PopI(), 1); return 1; }
                case 0x55: { int b = Fetch(t); IncA(f.Vars, b + t.PopI(), 1); return 1; }
                case 0x56: { int b = Fetch(t); int k = b + t.PopI(); if ((uint)k < 64) IncA(G, k, 1); return 1; }
                case 0x57: { int b = Fetch(t); IncL(t, b + t.PopI(), -1); return 1; }
                case 0x58: { int b = Fetch(t); IncA(f.Vars, b + t.PopI(), -1); return 1; }
                case 0x59: { int b = Fetch(t); int k = b + t.PopI(); if ((uint)k < 64) IncA(G, k, -1); return 1; }
            }
            // binary operators: b = first pop (right), a = second pop (left)
            var vb = t.Pop(); var va = t.Pop();
            int x = va.I, y = vb.I;
            switch (op)
            {
                case 0x0F: t.Push(Val.Int(x + y)); break;
                case 0x10: t.Push(Val.Int(FI(F(x) + F(y)))); break;
                case 0x11:
                {
                    var s1 = va.IsStr ? va.Str : Array.Empty<byte>(); var s2 = vb.IsStr ? vb.Str : Array.Empty<byte>();
                    var r = new byte[s1.Length + s2.Length]; s1.CopyTo(r, 0); s2.CopyTo(r, s1.Length);
                    t.Push(Val.S(r)); break;
                }
                case 0x12: t.Push(Val.Int(x - y)); break;
                case 0x13: t.Push(Val.Int(FI(F(x) - F(y)))); break;
                case 0x14: t.Push(Val.Int(unchecked(x * y))); break;
                case 0x15: t.Push(Val.Int(FI(F(x) * F(y)))); break;
                case 0x16: t.Push(Val.Int(y == 0 ? 0 : (x == int.MinValue && y == -1 ? x : x / y))); break;
                case 0x17: t.Push(Val.Int(FI(F(x) / F(y)))); break;
                case 0x18: t.Push(Val.Int(y == 0 || y == -1 ? 0 : x % y)); break;
                case 0x19: t.Push(Val.Zero); break;
                case 0x23: t.Push(Val.Int(x & y)); break;
                case 0x24: t.Push(Val.Int(x | y)); break;
                case 0x25: t.Push(Val.Int(x ^ y)); break;
                case 0x26: case 0x27: t.Push(B(Eq(va, vb))); break;
                case 0x28: t.Push(B(Cmp(va, vb) == 0)); break;
                case 0x29: case 0x2A: t.Push(B(!Eq(va, vb))); break;
                case 0x2B: t.Push(B(Cmp(va, vb) != 0)); break;
                case 0x2C: t.Push(B(x > y)); break;
                case 0x2D: t.Push(B(!(F(x) <= F(y)))); break;
                case 0x2E: t.Push(B(Cmp(va, vb) > 0)); break;
                case 0x2F: t.Push(B(x >= y)); break;
                case 0x30: t.Push(B(!(F(x) < F(y)))); break;
                case 0x31: t.Push(B(Cmp(va, vb) >= 0)); break;
                case 0x32: t.Push(B(x < y)); break;
                case 0x33: t.Push(B(F(x) < F(y))); break;
                case 0x34: t.Push(B(Cmp(va, vb) < 0)); break;
                case 0x35: t.Push(B(x <= y)); break;
                case 0x36: t.Push(B(F(x) <= F(y))); break;
                case 0x37: t.Push(B(Cmp(va, vb) <= 0)); break;
                case 0x39: t.Push(B(Truthy(va) && Truthy(vb))); break;
                case 0x3A: t.Push(B(Truthy(va) || Truthy(vb))); break;
                case 0x3E: t.Push(Val.Int(x << (y & 31))); break;
                case 0x3F: t.Push(Val.Int(x >> (y & 31))); break;
                default: return 0;
            }
            return 1;
        }

        static bool Truthy(Val v) => v.I != 0 || v.R != null;
        static bool Eq(Val a, Val b) => a.R != null || b.R != null ? ReferenceEquals(a.R, b.R) : a.I == b.I;

        static int Return(ScriptThread t, int n)
        {
            while (t.SP > t.FP + 1) t.Pop();
            int fp = t.PopI(); int ret = t.PopI();
            for (int i = 0; i < n; i++) t.Pop();
            t.FP = fp;
            if (ret == 0) return -1;
            t.IP = ret;
            return 1;
        }

        static int CallNative(ScriptThread t, int id, int sig)
        {
            _pending = null;
            int argc = sig & 0xFFFF, ret = sig >> 16;
            var args = new Val[argc];
            for (int k = argc - 1; k >= 0; k--) args[k] = t.Pop();
            var fn = id >= 0 && id < Natives.Length ? Natives[id] : null;
            Val r = fn != null ? fn(args) : Val.Zero;
            if (ret == 1 || ret == 2) t.Push(r.IsStr ? Val.Int(0) : r);
            else if (ret == 3) t.Push(Val.S(r.IsStr ? r.Str : null));
            return Install(t);
        }
    }
}
