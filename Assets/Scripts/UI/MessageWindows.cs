using Sango2.Data;

namespace Sango2.UI
{
    /// <summary>
    /// Message windows (SPEC_MSGWIN): 5 slots, each a menu with a typing text engine (MsgObj, vtable 0x47F118),
    /// plus the 16-entry FIFO queue 0x4BC180. Slot 0 = bottom with face, 1 = top with face, 2/3 = bottom right/left,
    /// 4 = centre (no background).
    /// </summary>
    public static class Messages
    {
        public static Gfx G;                  // set by the current scene
        public static MenuSystem Menus;
        public static int AutoDemoFlags;      // 0x4A79C8 & 0x100

        static readonly ushort[] Colours = { 0xFFFF, 0xFFE0, 0x07E0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };

        // ---- text engine (MsgObj) ----------------------------------------------------------------------------

        sealed class MsgObj
        {
            public Shp Face;
            public byte[] Text = new byte[1];
            public readonly byte[][] Str = new byte[10][];
            public int WaitMode;
            public readonly byte[][] Line = new byte[5][];
            public readonly ushort[][] LineColour = new ushort[5][];
            public readonly int[] Ring = new int[5];
            readonly System.Collections.Generic.Stack<(byte[] buf, int pos, ushort col)> _stack = new System.Collections.Generic.Stack<(byte[], int, ushort)>();
            public int Delay, Timer, CurRow, Col, RowsSinceKey, Scroll;
            public ushort Colour;
            byte[] _buf; int _rd;
            public bool Busy;

            public MsgObj()
            {
                for (int i = 0; i < 5; i++) { Line[i] = new byte[56]; LineColour[i] = new ushort[56]; }
                for (int i = 0; i < 10; i++) Str[i] = new byte[1];
                Reset();
            }

            /// <summary>0x4349A2.</summary>
            public void Reset()
            {
                Timer = 1000; Delay = 100; WaitMode = 0; Scroll = 0; Face = null; Busy = false;
                SetColour(0); ClearLines(); _stack.Clear();
            }

            void SetColour(int n) { if (n >= 0 && n < 16) Colour = Colours[n]; }

            public void SetText(byte[] s)
            {
                Text = new byte[s.Length + 1];
                System.Array.Copy(s, Text, s.Length);
                _buf = Text; _rd = 0;
            }

            void ClearLines()
            {
                CurRow = 0; Col = 0; RowsSinceKey = 0;
                for (int i = 0; i < 5; i++) { Ring[i] = i; Line[i][0] = 0; }
            }

            byte At(int i) => i < _buf.Length ? _buf[i] : (byte)0;

            /// <summary>0x434D2D: returns the code text; the read pointer moves past the closing '%'.</summary>
            string ParseCode()
            {
                while (At(_rd) == ' ') _rd++;
                var sb = new System.Text.StringBuilder();
                while (true)
                {
                    byte c = At(_rd);
                    if (c == 0) break;
                    _rd++;
                    if (c == '%') break;
                    sb.Append((char)c);
                }
                return sb.ToString();
            }

            static int Atoi(string s)
            {
                int i = 0; while (i < s.Length && (s[i] == ' ' || s[i] == '\t')) i++;
                bool neg = false; if (i < s.Length && (s[i] == '-' || s[i] == '+')) { neg = s[i] == '-'; i++; }
                long v = 0; while (i < s.Length && s[i] >= '0' && s[i] <= '9') v = v * 10 + (s[i++] - '0');
                return (int)(neg ? -v : v);
            }

            static double Atof(string s)
            {
                int i = 0; while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.' || s[i] == '-' || s[i] == '+' || s[i] == ' ')) i++;
                double.TryParse(s.Substring(0, i).Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v);
                return v;
            }

            /// <summary>0x434E04.</summary>
            void NewLine()
            {
                if (CurRow < 3) CurRow++;
                else { int t = Ring[0]; Ring[0] = Ring[1]; Ring[1] = Ring[2]; Ring[2] = Ring[3]; Ring[3] = Ring[4]; Ring[4] = t; Scroll = 30; }
                RowsSinceKey++;
                Col = 0;
                Line[Ring[CurRow]][0] = 0;
            }

            /// <summary>0x434EDD Step: -1 finished, 0 nothing that costs time, 1 a character.</summary>
            public int Step()
            {
                Busy = true;
                byte c = At(_rd);
                if (c == '%')
                {
                    _rd++;
                    string code = ParseCode();
                    char l = code.Length > 0 ? char.ToUpperInvariant(code[0]) : '\0';
                    string arg = code.Length > 1 ? code.Substring(1) : "";
                    switch (l)
                    {
                        case 'K': if ((AutoDemoFlags & 0x100) != 0) Timer += 3000; else WaitMode = 1; break;
                        case 'T': Timer += (int)(Atof(arg) * 60.0 * 100.0); break;
                        case 'E': Busy = false; return -1;
                        case 'S': { int i = Atoi(arg); if (i >= 0 && i < 10) { _stack.Push((_buf, _rd, Colour)); _buf = Str[i]; _rd = 0; } break; }
                        case 'R': ClearLines(); break;
                        case 'F': if (arg.Length > 0) Face = G?.Shape(arg); break;
                        case 'L': Busy = false; WaitMode = 5; break;
                        case 'W': WaitMode = 3; break;
                        case 'D': Delay = Atoi(arg); break;
                        case 'C': SetColour(Atoi(arg)); break;
                    }
                    return 0;
                }
                if (c == '\\')
                {
                    _rd++;
                    if (char.ToUpperInvariant((char)At(_rd)) == 'N')
                    {
                        _rd++; Col = 50;
                        if (RowsSinceKey >= 3 && Col >= 50) WaitMode = 1;
                        return 1;
                    }
                    return 0;
                }
                if (c == 0)
                {
                    if (_stack.Count > 0) { var s = _stack.Pop(); _buf = s.buf; _rd = s.pos; Colour = s.col; return 0; }
                    Busy = false; return -1;
                }
                if (Col >= 50) NewLine();
                int b = Ring[CurRow];
                if ((c & 0x80) != 0)
                {
                    Line[b][Col] = c; Line[b][Col + 1] = At(_rd + 1);
                    LineColour[b][Col] = LineColour[b][Col + 1] = Colour;
                    Line[b][Col + 2] = 0;
                    _rd += 2; Col += 2;
                    Timer += Delay;
                }
                else
                {
                    Line[b][Col] = c; LineColour[b][Col] = Colour; Line[b][Col + 1] = 0;
                    _rd += 1; Col += 1;
                }
                if (RowsSinceKey >= 3 && Col >= 50) WaitMode = 1;
                return 1;
            }

            /// <summary>0x43561F.</summary>
            public bool IsWaiting()
            {
                if (WaitMode == 0) return false;
                if ((AutoDemoFlags & 0x100) != 0 && WaitMode == 1) WaitMode = 0;
                return WaitMode == 1 || WaitMode == 3 || WaitMode == 5;
            }

            /// <summary>0x4356E9.</summary>
            public int Tick()
            {
                if (IsWaiting()) return 1;
                Timer -= 100;
                while (Timer <= 0 && !IsWaiting())
                {
                    int r = Step();
                    if (r == -1) return -1;
                    if (r == 1) Timer += Delay;
                }
                return 1;
            }

            /// <summary>0x435799 / 0x4357EB.</summary>
            public void Advance()
            {
                if (WaitMode == 1) { WaitMode = 0; RowsSinceKey = -1; }
            }

            /// <summary>0x435447 Draw (font 1: 20 px Big5, 10 px ASCII).</summary>
            public void Draw(int x, int y)
            {
                var g = G; if (g == null) return;
                var f = g.Font(1);
                int cw = f.WideWidth, ew = f.NarrowWidth;
                g.PushClip(x, y, ew * 51, 120);
                Scroll -= 5; if (Scroll < 0) Scroll = 0;
                var one = new byte[1]; var two = new byte[2];
                for (int r = Scroll > 0 ? -1 : 0; r <= CurRow; r++)
                {
                    int yy = y + r * 30 + Scroll;
                    int bi = r == -1 ? Ring[4] : Ring[r];
                    var line = Line[bi];
                    int xx = x;
                    for (int k = 0; k < line.Length && line[k] != 0; )
                    {
                        if ((line[k] & 0x80) != 0)
                        {
                            two[0] = line[k]; two[1] = line[k + 1];
                            g.Text(xx, yy, two, LineColour[bi][k], 0x2104);
                            k += 2; xx += cw;
                        }
                        else
                        {
                            one[0] = line[k];
                            g.Text(xx, yy, one, LineColour[bi][k], 0x2104);
                            k += 1; xx += ew;
                        }
                    }
                }
                g.PopClip();
            }
        }

        // ---- windows -----------------------------------------------------------------------------------------

        static readonly MsgObj[] Obj = { new MsgObj(), new MsgObj(), new MsgObj(), new MsgObj(), new MsgObj() };
        static readonly bool[] OpenFlag = new bool[5];
        static readonly Window[] Win =
        {
            new Window(0, 0, 342, 640, 138, 120, 16, true),
            new Window(1, 0, 0, 640, 138, 120, 16, true),
            new Window(2, 113, 344, 527, 135, 6, 16, false),
            new Window(3, 3, 344, 527, 135, 6, 16, false),
            new Window(4, 60, 140, 404, 116, 12, 16, false),
        };

        sealed class Window : Menu
        {
            readonly int _slot;
            public bool Instant;   // m[10]
            public Window(int slot, int x, int y, int w, int h, int tx, int ty, bool face) : base(x, y, w, h)
            {
                _slot = slot;
                if (face) Add(new FaceItem(slot));
                Add(new TextItem(slot, tx, ty));
                Selected = face ? 1 : 0;
            }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create:
                        Flags |= 0x12;
                        if (_slot <= 1 && !Instant) { if (Y < 240) SlideIn(0, -150, 0, 40); else SlideIn(0, 150, 0, -40); }
                        return;
                    case Msg.Draw:
                        if (_slot <= 1)
                        {
                            bool wasPalace = Gfx.PanelMode == 2;
                            if (wasPalace) Gfx.PanelMode = 1;
                            G.Panel(CurX + 4, CurY + 4, 632, 130);
                            if (wasPalace) Gfx.PanelMode = 2;
                            G.Draw("MENU\\D14", CurX, CurY);
                        }
                        else if (_slot <= 3)
                        {
                            G.Fill(CurX, CurY + 3, 524, 129, 0x1087);
                            G.Draw("MENU\\D15", CurX, CurY);
                        }
                        return;
                    case Msg.Tick: if (_slot <= 1) Animate(ms); return;
                    case Msg.Closed: OpenFlag[_slot] = false; Obj[_slot].Busy = false; return;
                    case Msg.CloseRequest:
                        if (_slot <= 1)
                        {
                            if ((Flags & 8) != 0) return;
                            if (Instant) { ms.Close(this); return; }
                            if (Y < 240) CloseWithSlide(0, -4, 0, -40); else CloseWithSlide(0, 4, 0, 40);
                        }
                        else ms.Close(this);
                        return;
                }
                // Input reaches only the selected item (0x41C439 / 0x41C5FD); no hover, no cancel.
            }
        }

        sealed class FaceItem : MenuItem
        {
            readonly int _slot;
            public FaceItem(int slot) : base(10, 10, -1, -1) { _slot = slot; }
            public override void Handle(int msg, MenuSystem ms)
            {
                if (msg == Msg.Draw) { var f = Obj[_slot].Face; if (f != null) G.Draw(f, Parent.CurX + 10, Parent.CurY + 9); }
            }
        }

        sealed class TextItem : MenuItem
        {
            readonly int _slot;
            public TextItem(int slot, int x, int y) : base(x, y, -1, -1) { _slot = slot; }
            public override void Handle(int msg, MenuSystem ms)
            {
                var o = Obj[_slot];
                switch (msg)
                {
                    case Msg.Draw: o.Draw(Parent.CurX + X, Parent.CurY + Y); return;
                    case Msg.Tick: if (o.Tick() == -1) ms.Broadcast(Parent, Msg.CloseRequest); return;
                    case Msg.Key:
                        if (ms.Event.Escape || ms.Event.Space) o.Advance();
                        return;
                    case Msg.Mouse:
                        if (ms.Event.LeftClick || ms.Event.RightClick) o.Advance();
                        return;
                }
            }
        }

        // ---- public API --------------------------------------------------------------------------------------

        struct QEntry { public int Slot; public Shp Face; public byte[] Text; }
        static readonly QEntry[] Q = new QEntry[16];
        static int _head, _count;

        public static bool SlotBusy(int slot) => slot >= 0 && slot < 5 && Obj[slot].Busy;

        /// <summary>Dialog vtable+0x20 (0x434B62): %S n% source line i of a window (not cleared by Reset).</summary>
        public static void SetStr(int slot, int i, byte[] s)
        {
            if (slot < 0 || slot >= 5 || i < 0 || i >= 10 || s == null) return;
            int n = System.Math.Min(s.Length, 0x80);
            var b = new byte[n]; System.Array.Copy(s, b, n);
            Obj[slot].Str[i] = b;
        }

        /// <summary>0x43451F.</summary>
        public static bool Busy()
        {
            if (_count >= 1) return true;
            for (int i = 0; i < 5; i++) if (SlotBusy(i)) return true;
            return false;
        }

        /// <summary>0x4347B6 MessageBox(slot, face, text).</summary>
        public static void Show(int slot, Shp face, byte[] text)
        {
            if (!SlotBusy(slot)) Open(slot, face, text); else Enqueue(slot, face, text);
        }

        static void Enqueue(int slot, Shp face, byte[] text)
        {
            if (_count >= 16) return;
            int i = (_head + _count) & 15;
            Q[i] = new QEntry { Slot = slot, Face = face, Text = text };
            _count++;
        }

        /// <summary>0x434682.</summary>
        static void Open(int slot, Shp face, byte[] text)
        {
            if (slot < 0 || slot >= 5 || Menus == null) return;
            var m = Win[slot];
            if (OpenFlag[slot])
            {
                m.Instant = true;
                Menus.Close(m);
                Menus.Open(m);
                m.Instant = false;
            }
            else Menus.Open(m);
            OpenFlag[slot] = true;
            var o = Obj[slot];
            o.Reset(); o.Busy = true; o.SetText(text); if (face != null) o.Face = face;
        }

        /// <summary>0x434761: open the head entry when its slot is free (one per call).</summary>
        public static void Drain()
        {
            if (_count <= 0) return;
            var e = Q[_head];
            if (SlotBusy(e.Slot)) return;
            Open(e.Slot, e.Face, e.Text);
            _head = (_head + 1) & 15; _count--;
        }

        /// <summary>0x4344C1 / state changes: drop the queue and forget open windows.</summary>
        public static void Reset()
        {
            _head = _count = 0;
            for (int i = 0; i < 5; i++) { OpenFlag[i] = false; Obj[i].Busy = false; }
        }
    }
}
