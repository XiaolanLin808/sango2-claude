using System.Collections.Generic;
using Sango2.Data;
using Sango2.Game.Model;
using Sango2.UI;

namespace Sango2.Game.Map
{
    /// <summary>
    /// 部隊徵兵 (SPEC_COMMANDS B2): moves soldiers between the city reserve (City+0x86, cap +0x82) and each
    /// employed general's infantry/cavalry pools, and sets the soldier type. Header 0x4878F8, bars 0x487A38 /
    /// 0x487A98, general list 0x487F10, type window 0x487DD0.
    /// </summary>
    sealed class Recruit
    {
        readonly Gfx _g;
        readonly System.Action<string> _sound;
        readonly Menu _cityPanel, _cityMenu;
        readonly Header _header; readonly BarA _barA; readonly BarB _barB; readonly GenList _list; readonly TypeWin _type;

        General _cur;        // 0x4C2E98
        int _curIdx;         // 0x4C2E9C
        int _lastTop;        // 0x4C3280
        bool _autoFill;      // 0x4A6424
        bool _typeOpen;      // 0x4A6428
        bool _narrow;        // 0x4A642C

        static City C => MapWorld.SelCity;

        public Recruit(Gfx g, System.Action<string> sound, Menu cityPanel, Menu cityMenu)
        {
            _g = g; _sound = sound; _cityPanel = cityPanel; _cityMenu = cityMenu;
            _header = new Header(this); _barA = new BarA(this); _barB = new BarB(this); _list = new GenList(this); _type = new TypeWin(this);
        }

        /// <summary>0x415C89 msg 4.</summary>
        public void Open(MenuSystem ms)
        {
            _sound("ACCEPT");
            ms.Broadcast(_cityPanel, Msg.SlideAway); ms.Broadcast(_cityMenu, Msg.SlideAway);
            _typeOpen = false; _narrow = false; _autoFill = false;
            ms.Open(_header); ms.Open(_barA); ms.Open(_list);
        }

        void CityBack(MenuSystem ms) { ms.Broadcast(_cityPanel, Msg.SlideBack); ms.Broadcast(_cityMenu, Msg.SlideBack); }

        // ---- soldier moves -----------------------------------------------------------------------------------

        /// <summary>0x416366 Release: one soldier from the general back to the reserve.</summary>
        static bool Release(General g)
        {
            var c = C;
            if (g == null || c.Limit82 <= c.Value86) return false;
            if (g.Infantry >= 1) g.Infantry--;
            else if (g.Cavalry >= 1) g.Cavalry--;
            else return false;
            c.Value86++;
            return true;
        }

        /// <summary>0x416415 Draft: one soldier from the reserve to the current general.</summary>
        bool Draft(General g)
        {
            var c = C; var cur = _cur;
            if (g == null || c.Value86 == 0) return false;
            if (cur.Infantry < cur.InfantryMax) cur.Infantry++;
            else if (cur.Cavalry < cur.CavalryMax) cur.Cavalry++;
            else return false;
            c.Value86--;
            return true;
        }

        /// <summary>0x41A6FB: finish an auto-fill at once.</summary>
        void Flush()
        {
            if (!_autoFill) return;
            var c = C; var g = _cur;
            while (c.Value86 != 0 && g != null)
            {
                if (g.Infantry < g.InfantryMax) { g.Infantry++; c.Value86--; }
                else if (g.CavalryMax <= g.Cavalry) break;
                else { g.Cavalry++; c.Value86--; }
            }
            _autoFill = false;
        }

        /// <summary>0x416E15: put the slider on the current general's row and reset its range.</summary>
        void PlaceSlider(int row)
        {
            var s = _list.Slider;
            int y = row * 0x16 + 0x26;
            bool moved = s.Y != y || s.Gen != _cur;
            s.Y = y;
            var g = _cur; if (g == null) return;
            int total = g.InfantryMax + g.CavalryMax;
            int step = total / 5; if (step == 0) step = 1;
            // The rows re-place the slider on every draw; a drag in progress survives that unless the slider
            // actually moved to another row or general (it used to be cancelled the frame after the press).
            s.Setup(total + step, step, g.Infantry + g.Cavalry, moved);
            s.Gen = g;
        }

        void Select(int idx)
        {
            _cur = _list.Gens.Count > idx && idx >= 0 ? _list.Gens[idx] : null;
            PlaceSlider(idx - _list.Top);
            _curIdx = idx;
        }

        // ---- screens -----------------------------------------------------------------------------------------

        static readonly byte[] ExpFmt = { 0xB8, 0x67, 0xC5, 0xE7, 0x20, 0x25, 0x64 };      // 經驗 %d (Big5, generated)
        static readonly byte[] NextFmt = { 0xA4, 0xC9, 0xAF, 0xC5, 0x20, 0x25, 0x64 };     // 升級 %d: exp still needed
        static readonly byte[] SpiritFmt = { 0xA4, 0x68, 0xAE, 0xF0, 0x20, 0x20, 0x20, 0x25, 0x64 };   // 士氣   %d (Big5)

        /// <summary>Header 0x4878F8.</summary>
        sealed class Header : Menu
        {
            readonly Recruit _r;
            public Header(Recruit r) : base(0, 0, 640, 147) { _r = r; }
            public override void Handle(int msg, MenuSystem ms)
            {
                var g = _r._g;
                switch (msg)
                {
                    case Msg.Create: Flags |= 6; SlideIn(0, -200, 0, 0x28); return;
                    case Msg.Tick: Animate(ms); return;
                    case Msg.CloseRequest: if (_r._typeOpen) return; CloseWithSlide(0, -4, 0, -0x28); return;
                    case Msg.Draw:
                    {
                        var c = C; var gen = _r._cur;
                        g.Panel(CurX + 4, CurY + 4, 0x279, 0x8B);
                        g.Draw("MENU\\D3_1A", CurX, CurY);
                        if (gen?.Face != null) g.Draw(g.Shape(gen.Face), CurX + 0x25, CurY + 0x0C);
                        void T(int x, int y, byte[] f, params object[] a) => g.Text(CurX + x, CurY + y, Big5Printf.Format(f, a), Gfx.White, Gfx.Grey);
                        var R = ExeStrings.Recruit;
                        if (gen != null) T(0x98, 0x12, ExeStrings.CityPanel[1], gen.Name);
                        if (gen != null)
                        {
                            T(0x98, 0x2A, SpiritFmt, (int)gen.Spirit);   // 士氣 right below the name
                            T(0x98, 0x42, ExpFmt, gen.Exp);
                            T(0x98, 0x5A, NextFmt, System.Math.Max(0, Rules.ExpForLevel(gen.Level + 1) - gen.Exp));
                        }
                        T(0x10A, 0x12, c.Flags == 2 ? ExeStrings.CityPanel[1] : ExeStrings.CityPanel[0], c.Name);
                        T(0x10A, 0x40, R[0], c.Defense);
                        if (gen != null)
                        {
                            T(0x10A, 0x58, R[1], gen.Infantry, gen.InfantryMax);
                            T(0x10A, 0x70, R[2], gen.Cavalry, gen.CavalryMax);
                        }
                        T(0x1E2, 0x40, R[3], c.Money);
                        T(0x1E2, 0x58, R[4], c.Value86);
                        T(0x1E2, 0x70, R[5], MapWorld.CityCount(c, 0x10));
                        return;
                    }
                }
                base.Handle(msg, ms);
            }
        }

        /// <summary>Bottom bar 0x487A38: 自動補充 / 兵種 / 確定.</summary>
        sealed class BarA : Menu
        {
            readonly Recruit _r;
            public BarA(Recruit r) : base(0, 408, 640, 72)
            {
                _r = r;
                Add(new AutoFill(r, 0x14D, 0x24, 0x57, 0x25));
                var type = Add(new ImageButton(r._g, 0x1A4, 0x24, 0x56, 0x25, "MENU\\BUTTON08A", "MENU\\BUTTON08B"));
                type.OnActivate = ms =>
                {
                    r._sound("ACCEPT");
                    r._typeOpen = true; r._narrow = true; ms.Close(this); ms.Open(r._barB);   // 0x40E725
                    ms.Open(r._type);
                    r.Flush();
                };
                var done = Add(new ImageButton(r._g, 0x222, 0x24, 0x57, 0x25, "MENU\\BUTTON06A", "MENU\\BUTTON06B"));
                done.OnActivate = ms =>
                {
                    r._sound("ACCEPT");
                    ms.Broadcast(r._header, Msg.CloseRequest); ms.Broadcast(this, Msg.CloseRequest); ms.Broadcast(r._list, Msg.CloseRequest);
                    r.CityBack(ms);
                };
            }

            public override void Handle(int msg, MenuSystem ms) => _r.BarHandle(this, msg, ms, true, () => base.Handle(msg, ms));
        }

        /// <summary>Bottom bar 0x487A98 while the type window is open: 確定 (back).</summary>
        sealed class BarB : Menu
        {
            readonly Recruit _r;
            public BarB(Recruit r) : base(0, 408, 538, 72)
            {
                _r = r;
                var back = Add(new ImageButton(r._g, 0x1A3, 0x24, 0x57, 0x25, "MENU\\BUTTON06A", "MENU\\BUTTON06B"));
                back.OnActivate = ms => { ms.Broadcast(r._type, Msg.CloseRequest); r.TypeBack(ms); };
            }

            public override void Handle(int msg, MenuSystem ms) => _r.BarHandle(this, msg, ms, false, () => base.Handle(msg, ms));
        }

        /// <summary>0x40E761: swap the bars back.</summary>
        void TypeBack(MenuSystem ms)
        {
            _narrow = false;
            ms.Close(_barB);
            ms.Open(_barA);
        }

        /// <summary>Handler 0x416111 shared by both bars.</summary>
        void BarHandle(Menu m, int msg, MenuSystem ms, bool wide, System.Action dflt)
        {
            switch (msg)
            {
                case Msg.Create: m.Flags |= 6; if (!_typeOpen) m.SlideIn(-400, 0, 0x3C, 0); return;
                case Msg.Draw:
                    if (wide) { _g.Panel(m.CurX + 4, m.CurY + 4, 0x278, 0x40); _g.Draw("MENU\\D3_1B", m.CurX, m.CurY); }
                    else { _g.Panel(m.CurX + 4, m.CurY + 4, 0x212, 0x40); _g.Draw("MENU\\D3_1G", m.CurX, m.CurY); }
                    return;
                case Msg.Tick: m.Animate(ms); return;
                case Msg.SlideBack: m.SlideIn(-400, 0, 0x3C, 0); return;
                case Msg.SlideAway: m.SlideOut(-4, 0, -0x28, 0, 0xF); return;
                case Msg.CloseRequest:
                    if (_typeOpen) { ms.Close(m); return; }
                    if ((m.Flags & 8) != 0) return;
                    m.Flags |= 8; m.SlideOut(-4, 0, -0x28, 0, 0xF);
                    return;
                case Msg.Cancel:
                    if (_typeOpen) return;
                    CityBack(ms); ms.Broadcast(m, Msg.CloseRequest);
                    return;
            }
            dflt();
        }

        /// <summary>Auto-fill button 0x41A7CE: one soldier per tick into the current general.</summary>
        sealed class AutoFill : MenuItem
        {
            readonly Recruit _r;
            public AutoFill(Recruit r, int x, int y, int w, int h) : base(x, y, w, h) { _r = r; }
            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Draw:
                    {
                        var rr = ScreenRect;
                        _r._g.Draw(Contains(ms.Event.X, ms.Event.Y) ? "MENU\\BUTTON07B" : "MENU\\BUTTON07A", rr.X, rr.Y);
                        return;
                    }
                    case Msg.Activate: _r._autoFill = true; return;
                    case Msg.Tick:
                    {
                        if (!_r._autoFill) return;
                        var c = C; var g = _r._cur;
                        if (c.Value86 == 0 || g == null) _r._autoFill = false;
                        else if (g.Infantry < g.InfantryMax) { g.Infantry++; c.Value86--; }
                        else if (g.Cavalry < g.CavalryMax) { g.Cavalry++; c.Value86--; }
                        else _r._autoFill = false;
                        return;
                    }
                }
                base.Handle(msg, ms);
            }
        }

        /// <summary>General list 0x487F10 (handler 0x416EAB).</summary>
        sealed class GenList : GenListMenu
        {
            readonly Recruit _r;
            public readonly SoldierSlider Slider;
            static readonly int[,] Cols = { { 0, 0x30, 0 }, { 0x48, 0x68, 1 }, { 0x80, 0xA0, 2 }, { 0xB8, 0xD8, 3 }, { 0xF0, 0x110, 4 },
                { 0x128, 0x148, 5 }, { 0x160, 0x180, 8 }, { 0x198, 0x1B8, 9 } };

            public GenList(Recruit r) : base(0, 147, 640, 261)
            {
                _r = r;
                Add(new Rows(r, 0x24, 0x23, 0x208, 0xE4));
                Add(new ColumnHeader(r._g, 0x46, 0x0C, 0x22C, 0x14, ExeStrings.RecruitHeader, Cols));
                Slider = Add(new SoldierSlider(r, 0x21A, 0x24, 0x5C, 0x0D));
                Add(new ListScrollBarItem(r._g, 5, 5, 0x12, 0xFD) { Flags = 1 });
            }

            public override void Handle(int msg, MenuSystem ms)
            {
                var g = _r._g;
                switch (msg)
                {
                    case Msg.Create:
                        SetList(MapWorld.CityGenList(C, 1, 1), 10, 0x16);
                        Flags |= 6;
                        SlideIn(400, 0, -0x3C, 0);
                        _r.Select(0);
                        _r._lastTop = Top;
                        return;
                    case Msg.Draw:
                        if (!_r._narrow) { g.Panel(CurX + 4, CurY + 4, 0x278, 0xFD); g.Draw("MENU\\D3_1C", CurX, CurY); }
                        else { g.Panel(CurX + 4, CurY + 4, 0x212, 0xFD); g.Draw("MENU\\D3_1F", CurX, CurY); }
                        return;
                    case Msg.Activate: if (HasSelection) _r.Select(Sel); return;
                    case Msg.Mouse:
                    {
                        // Port (touch): the slider keeps the input for a whole drag, and a press a little above or
                        // below its 13-pixel bar still grabs it.
                        var sr = Slider.ScreenRect;
                        bool near = ms.Event.X > sr.X && ms.Event.X < sr.X + sr.W && ms.Event.Y > sr.Y - 6 && ms.Event.Y < sr.Y + sr.H + 6;
                        if (Slider.Dragging || (ms.Event.LeftDown && near && Slider.Live))
                        {
                            int si = Items.IndexOf(Slider);
                            if (Selected != si) { if (Selected >= 0 && Selected < Items.Count) Items[Selected].Handle(Msg.HoverOut, ms); Selected = si; }
                            return;
                        }
                        break;
                    }
                    case Msg.Tick:
                        Animate(ms);
                        if (Top != _r._lastTop) { _r.PlaceSlider(_r._curIdx - Top); _r._lastTop = Top; }
                        return;
                    case Msg.CloseRequest:
                        if ((Flags & 8) != 0 || _r._typeOpen) return;
                        Flags |= 8; SlideOut(4, 0, 0x3C, 0, 0xF);
                        _r.Flush();
                        return;
                    case Msg.Cancel: _r.Flush(); ms.Broadcast(this, Msg.CloseRequest); return;
                }
                base.Handle(msg, ms);
            }

            /// <summary>Rows 0x4169E2: the current general green; a click selects (after flushing auto-fill).</summary>
            sealed class Rows : MenuItem
            {
                readonly Recruit _r;
                public Rows(Recruit r, int x, int y, int w, int h) : base(x, y, w, h) { _r = r; }
                static byte[] B(string s) => System.Text.Encoding.ASCII.GetBytes(s);

                public override void Handle(int msg, MenuSystem ms)
                {
                    var l = (GenList)Parent; var g = _r._g;
                    switch (msg)
                    {
                        case Msg.Draw:
                        {
                            int ci = l.Gens.IndexOf(_r._cur);
                            if (ci >= 0) _r.PlaceSlider(ci - l.Top);
                            var r = ScreenRect; int y = r.Y;
                            for (int i = l.Top, k = 0; i < l.Count && k < l.VisibleRows; i++, k++, y += 0x16)
                            {
                                var gen = l.Gens[i];
                                ushort c = gen == _r._cur ? (ushort)0x07E0 : Gfx.White;
                                g.Text(r.X + 0x22, y, GenText.Pad(gen.Name), c, 0, 4);
                                g.Text(r.X + 0x72, y, Big5Printf.Format(B("%02d"), gen.Level), c, 0, 4);
                                g.Text(r.X + 0xA2, y, Big5Printf.Format(B("%3d"), gen.Str), c, 0, 4);
                                g.Text(r.X + 0xDA, y, Big5Printf.Format(B("%3d"), gen.Int), c, 0, 4);
                                g.Text(r.X + 0x112, y, Big5Printf.Format(B("%3d"), gen.HP), c, 0, 4);
                                g.Text(r.X + 0x14A, y, Big5Printf.Format(B("%3d"), gen.MP), c, 0, 4);
                                g.Text(r.X + 0x17A, y, Big5Printf.Format(ExeStrings.GridForce, GenText.Force(gen.UseForce), GenText.Soldiers(gen), GenText.SoldiersMax(gen)), c, 0, 4);
                            }
                            return;
                        }
                        case Msg.Mouse:
                        {
                            var r = ScreenRect;
                            int dx = ms.Event.X - r.X, dy = ms.Event.Y - r.Y;
                            if (dx < 0 || dx > W || dy < 0 || dy > H) return;
                            int row = dy / l.RowHeight;
                            if (ms.Event.Moved && row < l.VisibleRows) l.Sel = l.Top + row;
                            if (ms.Event.LeftClick) Handle(Msg.Activate, ms);
                            return;
                        }
                        case Msg.Activate:
                            if (!l.HasSelection) return;
                            _r.Flush();
                            _r.Select(l.Sel);
                            return;
                    }
                    base.Handle(msg, ms);
                }
            }
        }

        /// <summary>
        /// The per-row soldier slider 0x4164E0 on the horizontal bar 0x41D9E1: arrows and trough move one soldier,
        /// a drag moves to the target on release. Ignores input while the type window is up or the row is hidden.
        /// </summary>
        sealed class SoldierSlider : MenuItem
        {
            readonly Recruit _r;
            int _range = 1, _thumb = 1, _value;
            bool _dragging; int _dragX, _dragPos, _pos;
        public override bool Capturing => _dragging;
            public SoldierSlider(Recruit r, int x, int y, int w, int h) : base(x, y, w, h) { _r = r; }

            int Track => W - 0x24;
            int ThumbPx => System.Math.Max(4, Track * _thumb / _range);
            int ThumbPos => _dragging ? _pos : _value * Track / _range;
            public bool Live => !_r._narrow && Y >= 0x11 && Y <= 0x101;
            public bool Dragging => _dragging;

            public General Gen;   // the general the slider was last placed for

            public void Setup(int range, int thumb, int value, bool resetDrag = true)   // 0x41D916
            {
                _range = range < 1 ? 1 : range;
                _thumb = thumb > _range ? _range : thumb;
                _value = value;
                if (resetDrag) _dragging = false;
            }

            void Sync() { var g = _r._cur; if (g != null) _value = g.Infantry + g.Cavalry; }   // 0x41D9A0

            public override void Handle(int msg, MenuSystem ms)
            {
                if (!Live) return;
                var g = _r._g;
                switch (msg)
                {
                    case Msg.Tick: if (!_dragging) Sync(); return;
                    case Msg.Draw:
                    {
                        var r = ScreenRect;
                        g.PushClip(r.X + 0x11, r.Y, W - 0x22, 0x18);
                        g.Draw("MENU\\SB_H1", r.X + 0x11, r.Y);
                        g.PopClip();
                        g.PushClip(r.X + 0x12 + ThumbPos, r.Y, ThumbPx, 0x18);
                        g.Draw("MENU\\SB_H0", r.X + 0x12 + ThumbPos, r.Y);
                        g.PopClip();
                        g.Draw("MENU\\SB_H5", r.X + 0x12 + ThumbPos + ThumbPx, r.Y);
                        g.Draw("MENU\\SB_H6", r.X, r.Y);
                        g.Draw("MENU\\SB_H7", r.X + W - 0x12, r.Y);
                        return;
                    }
                    case Msg.Mouse:
                    {
                        var r = ScreenRect;
                        int x = ms.Event.X - r.X, y = ms.Event.Y - r.Y;
                        if (_dragging)
                        {
                            if (ms.Event.LeftHeld)
                            {
                                _pos = System.Math.Max(0, System.Math.Min(Track - ThumbPx, _dragPos + x - _dragX));
                                return;
                            }
                            _dragging = false;
                            DragTo(_pos * _range / Track);
                            return;
                        }
                        if (y < -6 || y > H + 6 || x < 0 || x >= W) return;
                        // Port: a press on the track grabs the thumb (jumping under the finger) and the hold drags it;
                        // the soldiers are drafted/released on lift, as in the original drag. The original grabbed
                        // only on a click right on the thumb and stepped one soldier on the rest of the track.
                        if (ms.Event.LeftDown && x >= 0x12 && x < W - 0x12)
                        {
                            int at = x - 0x12;
                            _dragX = x;
                            _dragPos = at >= ThumbPos && at < ThumbPos + ThumbPx ? ThumbPos : at - ThumbPx / 2;
                            _dragging = true;
                            _pos = System.Math.Max(0, System.Math.Min(Track - ThumbPx, _dragPos));
                            return;
                        }
                        if (!ms.Event.LeftClick) return;
                        var cur = _r._cur;
                        if (x < 0x12) { if (Release(cur)) Sync(); }
                        else if (x >= W - 0x12) { if (_r.Draft(cur)) Sync(); }
                        return;
                    }
                }
            }

            void DragTo(int target)
            {
                var gen = _r._cur; if (gen == null) return;
                int cur = gen.Infantry + gen.Cavalry;
                if (target > _range - _thumb) target = _range - _thumb;
                while (target < cur) { if (Release(gen)) cur--; else target = cur; }
                while (cur < target) { if (_r.Draft(gen)) cur++; else target = cur; }
                _value = cur;
            }
        }

        /// <summary>Soldier-type window 0x487DD0 (handler 0x417396): rect (534,147,106,333), 13 items.</summary>
        sealed class TypeWin : Menu
        {
            readonly Recruit _r;
            public TypeWin(Recruit r) : base(534, 147, 106, 333)
            {
                _r = r;
                for (int i = 0; i < 13; i++) Add(new TypeItem(r, i));
            }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create: Flags |= 2; SlideIn(0x78, 0, -0x28, 0); _r._typeOpen = true; return;
                    case Msg.Draw:
                        _r._g.Panel(CurX + 4, CurY + 4, 0x9A, 0x14D);
                        _r._g.Draw("MENU\\D3_1E", CurX, CurY);
                        return;
                    case Msg.Tick: Animate(ms); return;
                    case Msg.Closed: _r._typeOpen = false; return;
                    case Msg.CloseRequest: CloseWithSlide(4, 0, 0x28, 0); return;
                    case Msg.Cancel: ms.Broadcast(this, Msg.CloseRequest); _r.TypeBack(ms); return;
                }
                base.Handle(msg, ms);
            }

            /// <summary>Item 0x41719C: soldier type bit i.</summary>
            sealed class TypeItem : MenuItem
            {
                readonly Recruit _r; readonly int _i;
                public TypeItem(Recruit r, int i) : base(4, 8 + 0x17 * i, 0x96, 0x17) { _r = r; _i = i; }

                public override void Handle(int msg, MenuSystem ms)
                {
                    var gen = _r._cur; uint bit = 1u << _i;
                    switch (msg)
                    {
                        case Msg.Draw:
                        {
                            var r = ScreenRect; var g = _r._g;
                            bool can = gen != null && (gen.ForceMask & bit) != 0;
                            var m = Parent;
                            bool inside = ms.Event.X > m.CurX && ms.Event.X < m.CurX + m.W && ms.Event.Y > m.CurY && ms.Event.Y < m.CurY + m.H;
                            ushort c, s;
                            if (!can) { c = Gfx.Grey; s = 0x2104; }
                            else if (IsSelected && inside) { c = Gfx.Highlight; s = Gfx.HighlightShadow; }
                            else { c = Gfx.White; s = Gfx.Grey; }
                            g.Text(r.X + 0x1C, r.Y + 2, ExeStrings.ForceNames[_i], c, s);
                            if (gen != null && (gen.UseForce & bit) != 0) g.Draw("MENU\\D3_1D", r.X + 0xC, r.Y - 2);
                            return;
                        }
                        case Msg.Activate:
                            if (gen != null && (gen.ForceMask & bit) != 0) { gen.UseForce = bit; _r._sound("ACCEPT"); }
                            return;
                    }
                    base.Handle(msg, ms);
                }
            }
        }
    }
}
