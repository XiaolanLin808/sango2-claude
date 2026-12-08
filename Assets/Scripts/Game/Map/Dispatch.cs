using System.Collections.Generic;
using Sango2.Data;
using Sango2.Game.Model;
using Sango2.UI;

namespace Sango2.Game.Map
{
    /// <summary>Shared general-list helpers (0x4082D9 name padding, 0x406400 force names, header sorts).</summary>
    static class GenText
    {
        /// <summary>0x4082D9: a 2-character Big5 name "AB" becomes "A  B"; other names are copied.</summary>
        public static byte[] Pad(byte[] n)
        {
            if (n == null) return System.Array.Empty<byte>();
            if (n.Length == 4) return new byte[] { n[0], n[1], 0x20, 0x20, n[2], n[3] };
            return n;
        }

        /// <summary>0x406400: the ForceInfo name of the lowest set bit of UseForce.</summary>
        public static byte[] Force(uint mask)
        {
            for (int i = 0; i < 13; i++) if ((mask & (1u << i)) != 0) return ExeStrings.ForceNames[i];
            return System.Array.Empty<byte>();
        }

        public static int Soldiers(General g) => g.Infantry + g.Cavalry;
        public static int SoldiersMax(General g) => g.InfantryMax + g.CavalryMax;

        /// <summary>Header click sort: bubble sorts that move the tick flags along (0x40706C..0x4079BD).</summary>
        public static void Sort(GenListMenu m, int col)
        {
            System.Func<General, General, bool> sw;
            switch (col)
            {
                case 0: sw = (a, b) => Lists.StrCmpI(a.Name, b.Name) > 0; break;
                case 1: sw = (a, b) => a.Level < b.Level || (a.Level == b.Level && a.Exp < b.Exp); break;   // level, then exp (the original sorted by exp alone)
                case 2: sw = (a, b) => a.Str < b.Str; break;
                case 3: sw = (a, b) => a.Int < b.Int; break;
                case 4: sw = (a, b) => a.HP < b.HP; break;
                case 5: sw = (a, b) => a.MP < b.MP; break;
                case 6: sw = (a, b) => a.Spirit < b.Spirit; break;
                case 7: sw = (a, b) => a.Tire < b.Tire; break;
                case 8: sw = (a, b) => (int)a.UseForce > (int)b.UseForce; break;
                case 9: sw = (a, b) => Soldiers(a) < Soldiers(b); break;
                default: return;
            }
            var l = m.Gens; var f = m.Flag;
            int n = l.Count;
            for (int i = 1; i < n; i++)
            {
                int swaps = 0;
                for (int j = 0; j < n - i; j++)
                    if (sw(l[j], l[j + 1]))
                    {
                        var t = l[j]; l[j] = l[j + 1]; l[j + 1] = t;
                        bool b = f[j]; f[j] = f[j + 1]; f[j + 1] = b;
                        swaps++;
                    }
                if (swaps == 0) break;
            }
        }
    }

    /// <summary>A list menu over generals with a parallel tick-flag array (GenList / TempLink 0x406B62).</summary>
    class GenListMenu : ListMenu
    {
        public List<General> Gens = new List<General>();
        public bool[] Flag = new bool[0];
        public GenListMenu(int x, int y, int w, int h) : base(x, y, w, h) { }

        public void SetList(List<General> l, int rows, int rowH)
        {
            Gens = l; Flag = new bool[System.Math.Max(l.Count, 1) + 16];
            Count = l.Count; Top = 0; Sel = 0; VisibleRows = rows; RowHeight = rowH;
        }

        public General Cur => Sel >= 0 && Sel < Gens.Count ? Gens[Sel] : null;
    }

    /// <summary>An image button (0x41E138): A normally, B under the pointer, C when disabled.</summary>
    sealed class ImageButton : MenuItem
    {
        readonly Gfx _g; readonly string _a, _b, _c;
        public System.Func<bool> Enabled;
        public System.Action<MenuSystem> OnActivate;
        public ImageButton(Gfx g, int x, int y, int w, int h, string a, string b, string c = null) : base(x, y, w, h) { _g = g; _a = a; _b = b; _c = c; }

        public override void Handle(int msg, MenuSystem ms)
        {
            switch (msg)
            {
                case Msg.Draw:
                {
                    var r = ScreenRect;
                    bool on = Enabled == null || Enabled();
                    _g.PushClip(Parent.CurX, Parent.CurY, Parent.W, Parent.H);
                    _g.Draw(!on && _c != null ? _c : Contains(ms.Event.X, ms.Event.Y) ? _b : _a, r.X, r.Y);
                    _g.PopClip();
                    return;
                }
                case Msg.Activate: OnActivate?.Invoke(ms); return;
            }
            base.Handle(msg, ms);
        }
    }

    /// <summary>
    /// 出征 (SPEC_COMMANDS B1): info strip 0x487F70, buttons 0x488040, money slider 0x4880D8, general list 0x4881E0,
    /// the abandon confirmation 0x4883C8, the officer pickers 0x488428/0x488488/0x4884E8/0x488548 and DoDispatch 0x412360.
    /// </summary>
    sealed class Dispatch
    {
        readonly Gfx _g;
        readonly System.Action<string> _sound;
        readonly Menu _cityPanel, _cityMenu;
        readonly System.Func<Menu> _prompt;

        readonly Strip _strip; readonly Buttons _buttons; readonly Money _money; readonly Pick _pick; readonly Abandon _abandon;
        readonly OfficerPicker[] _pickers = new OfficerPicker[4];

        // globals 0x4A646C / 0x4A6470, 0x4C2E90 carry, 0x4C3284 wholeCity, 0x4C2EA0 leader, 0x4C2E8C troopStrat,
        // 0x4C30E4 cityGov, 0x4C2E94 cityStrat
        List<General> _captives = new List<General>();
        int _carry; bool _whole;
        General _leader, _troopStrat, _cityGov, _cityStrat;

        static City C => MapWorld.SelCity;

        public Dispatch(Gfx g, System.Action<string> sound, Menu cityPanel, Menu cityMenu, System.Func<Menu> prompt)
        {
            _g = g; _sound = sound; _cityPanel = cityPanel; _cityMenu = cityMenu; _prompt = prompt;
            _strip = new Strip(this); _buttons = new Buttons(this); _money = new Money(this); _pick = new Pick(this); _abandon = new Abandon(this);
            string[] shapes = { "MENU\\D3_3", "MENU\\D3_4", "MENU\\D3_7", "MENU\\D3_5" };
            for (int i = 0; i < 4; i++) _pickers[i] = new OfficerPicker(g, shapes[i], i % 2 == 1, this, i);
        }

        /// <summary>0x41334F msg 4.</summary>
        public void Open(MenuSystem ms)
        {
            _sound("ACCEPT");
            ms.Broadcast(_cityPanel, Msg.SlideAway); ms.Broadcast(_cityMenu, Msg.SlideAway);   // 0x40E578
            ms.Open(_strip); ms.Open(_buttons); ms.Open(_money); ms.Open(_pick);
        }

        void Panels(MenuSystem ms, int msg) { foreach (var m in new Menu[] { _strip, _buttons, _money, _pick }) ms.Broadcast(m, msg); }
        void CityBack(MenuSystem ms) { ms.Broadcast(_cityPanel, Msg.SlideBack); ms.Broadcast(_cityMenu, Msg.SlideBack); }   // 0x40E546

        int Ticked() { int n = 0; for (int i = 0; i < _pick.Gens.Count; i++) if (_pick.Flag[i]) n++; return n; }
        bool GoesFlag(General g) { int i = g == null ? -1 : _pick.Gens.IndexOf(g); return i >= 0 && _pick.Flag[i]; }

        General Last(bool ticked)
        {
            General r = null;
            for (int i = 0; i < _pick.Gens.Count; i++) if (_pick.Flag[i] == ticked) r = _pick.Gens[i];
            return r;
        }

        /// <summary>出陣 0x41463E.</summary>
        void Go(MenuSystem ms)
        {
            int sel = Ticked(), n = _pick.Gens.Count;
            if (sel <= 0) return;
            _sound("ACCEPT");
            if (sel == n) ms.Open(_abandon);
            else if (MapWorld.CityCount(C, 2) <= 0) ResolveGovernor(ms);
            // else: the city holds captives and not everyone leaves → nothing happens (B1.7)
        }

        /// <summary>0x4126C2.</summary>
        void ResolveGovernor(MenuSystem ms)
        {
            var c = C;
            int n = _pick.Gens.Count, sel = Ticked();
            if (GoesFlag(c.Strategist)) { _troopStrat = c.Strategist; _cityStrat = null; }
            else { _cityStrat = c.Strategist; _troopStrat = null; }
            if (GoesFlag(c.Governor))
            {
                _leader = c.Governor;
                if (n - sel == 1)
                {
                    var g = Last(false); _cityGov = g; _cityStrat = g;
                    if (_cityStrat == null || _troopStrat == null) { Panels(ms, Msg.SlideAway); ResolveStrategist(ms); }
                    else DoDispatch(ms);
                }
                else { Panels(ms, Msg.SlideAway); Ask(ms, 0); }
            }
            else
            {
                _cityGov = c.Governor;
                if (sel == 1)
                {
                    var g = Last(true); _leader = g; _troopStrat = g;
                    if (_cityStrat == null || _troopStrat == null) { Panels(ms, Msg.SlideAway); ResolveStrategist(ms); }
                    else DoDispatch(ms);
                }
                else { Panels(ms, Msg.SlideAway); Ask(ms, 1); }
            }
        }

        /// <summary>0x41258E.</summary>
        void ResolveStrategist(MenuSystem ms)
        {
            var c = C;
            int n = _pick.Gens.Count, sel = Ticked();
            if (GoesFlag(c.Strategist))
            {
                if (n - sel == 1) { var g = Last(false); _cityGov = g; _cityStrat = g; DoDispatch(ms); }
                else { _troopStrat = c.Strategist; Ask(ms, 2); }
            }
            else if (sel == 1) { var g = Last(true); _leader = g; _troopStrat = g; DoDispatch(ms); }
            else { _cityStrat = c.Strategist; Ask(ms, 3); }
        }

        // ---- port addition: auto-assign the officers a dispatch asks for ------------------------------------------------

        /// <summary>True only while the 自動出陣 button runs one dispatch: the officer prompts answer themselves.</summary>
        bool _auto;

        static readonly byte[] AutoLabel = { 0xA6, 0xDB, 0xB0, 0xCA, 0xA5, 0x58, 0xB0, 0x7D };   // 自動出陣 (Big5, generated)

        /// <summary>Opens the picker, or answers it: strategists and the staying governor by intelligence, the leader by strength.</summary>
        void Ask(MenuSystem ms, int which)
        {
            if (_auto)
            {
                bool ticked = which % 2 == 1;
                General best = null;
                for (int i = 0; i < _pick.Gens.Count; i++)
                {
                    if (_pick.Flag[i] != ticked) continue;
                    var g = _pick.Gens[i];
                    if (best == null) { best = g; continue; }
                    int a = which == 1 ? g.Str : g.Int, bb = which == 1 ? best.Str : best.Int;
                    if (a > bb || (a == bb && g.Level > best.Level)) best = g;
                }
                if (best != null) { Picked(ms, which, best); return; }
            }
            ms.Open(_pickers[which]);
        }

        sealed class AutoButton : MenuItem
        {
            readonly Dispatch _d;
            public AutoButton(Dispatch d, int x, int y, int w, int h) : base(x, y, w, h) { _d = d; }
            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Draw:
                    {
                        var r = ScreenRect;
                        OrigButton.Draw(_d._g, r.X, r.Y, W, H, AutoLabel, Contains(ms.Event.X, ms.Event.Y), 4);
                        return;
                    }
                    case Msg.Mouse:
                        if (ms.Event.LeftClick && Contains(ms.Event.X, ms.Event.Y) && _d.Ticked() > 0)
                        {
                            _d._auto = true;
                            try { _d.Go(ms); } finally { _d._auto = false; }   // one dispatch only
                        }
                        return;
                }
                base.Handle(msg, ms);
            }
        }

        void Picked(MenuSystem ms, int which, General g)
        {
            switch (which)
            {
                case 0: _cityGov = g; ResolveStrategist(ms); break;
                case 1: _leader = g; ResolveStrategist(ms); break;
                case 2: _cityStrat = g; DoDispatch(ms); break;
                case 3: _troopStrat = g; DoDispatch(ms); break;
            }
        }

        /// <summary>是 0x4135D9: the whole city leaves.</summary>
        void WholeCity(MenuSystem ms)
        {
            var c = C;
            _leader = c.Governor; _troopStrat = c.Strategist;
            _cityGov = null; _cityStrat = null;
            _carry = c.Money; _whole = true;
            DoDispatch(ms);
        }

        /// <summary>0x412360 DoDispatch.</summary>
        void DoDispatch(MenuSystem ms)
        {
            var c = C;
            int sel = Ticked(), n = _pick.Gens.Count;
            if (sel <= 0) return;
            int cap = System.Math.Min(sel, 5);
            var members = new List<General>();
            for (int i = 0; i < n && members.Count < cap; i++) if (_pick.Flag[i]) members.Add(_pick.Gens[i]);
            if (_whole) foreach (var g in _captives) { if (members.Count >= 0x200) break; members.Add(g); }
            if (_carry > c.Money) _carry = c.Money;
            var leader = _leader ?? members[0];   // the original dereferences NULL here (B1.9 hazard)
            MapWorld.Create(c.X, c.Y, members, members.Count, leader, _troopStrat, _carry);
            c.Money -= _carry;
            if (cap == n) { MapWorld.SetGovernor(c, null); c.Strategist = null; }
            else { MapWorld.SetGovernor(c, _cityGov); c.Strategist = _cityStrat; }
            // 0x41CB32(0x400): close request to every open menu
            var all = new List<Menu>(ms.Stack); if (ms.Current != null) all.Add(ms.Current);
            foreach (var m in all) ms.Broadcast(m, Msg.CloseRequest);
            ms.Open(_prompt());
        }

        // ---- screens -----------------------------------------------------------------------------------------

        /// <summary>0x487F70 city info strip.</summary>
        sealed class Strip : Menu
        {
            readonly Dispatch _d;
            public Strip(Dispatch d) : base(0, 0, 640, 147) { _d = d; }
            public override void Handle(int msg, MenuSystem ms)
            {
                var g = _d._g;
                switch (msg)
                {
                    case Msg.Create: Flags |= 6; SlideIn(0, -200, 0, 0x28); return;
                    case Msg.Tick: Animate(ms); return;
                    case Msg.CloseRequest: CloseWithSlide(0, -4, 0, -0x28); return;
                    case Msg.SlideAway: SlideOut(0, -4, 0, -0x28, 0xF); return;
                    case Msg.SlideBack: SlideIn(0, -200, 0, 0x28); return;
                    case Msg.Draw:
                    {
                        var c = C;
                        g.Panel(CurX + 4, CurY + 4, 0x278, 0x8B);
                        g.Draw("MENU\\D3_2A", CurX, CurY);
                        if (c?.Governor == null) return;
                        if (c.Governor.Face != null) g.Draw(g.Shape(c.Governor.Face), CurX + 0x25, CurY + 0x0C);
                        g.Text(CurX + 0x98, CurY + 0x12, c.Governor.Name, Gfx.White, Gfx.Grey);
                        g.Text(CurX + 0x10A, CurY + 0x12, Big5Printf.Format(c.Flags == 2 ? ExeStrings.CityPanel[1] : ExeStrings.CityPanel[0], c.Name), Gfx.White, Gfx.Grey);
                        var S = ExeStrings.DispatchStrip;
                        g.Text(CurX + 0x10A, CurY + 0x40, Big5Printf.Format(S[0], c.Defense), Gfx.White, Gfx.Grey);
                        g.Text(CurX + 0x10A, CurY + 0x64, Big5Printf.Format(S[1], c.Money), Gfx.White, Gfx.Grey);
                        g.Text(CurX + 0x1E2, CurY + 0x40, Big5Printf.Format(S[2], c.Value86), Gfx.White, Gfx.Grey);
                        g.Text(CurX + 0x1E2, CurY + 0x64, Big5Printf.Format(S[3], MapWorld.CityCount(c, 0x10)), Gfx.White, Gfx.Grey);
                        return;
                    }
                }
                base.Handle(msg, ms);
            }
        }

        /// <summary>0x488040 出陣 / 取消.</summary>
        sealed class Buttons : Menu
        {
            readonly Dispatch _d;
            public Buttons(Dispatch d) : base(304, 408, 336, 71)
            {
                _d = d;
                var go = Add(new ImageButton(d._g, 0xB9, 0x24, 0x44, 0x1E, "MENU\\Button03A", "MENU\\Button03B", "MENU\\Button03C"));
                go.Enabled = () => d.Ticked() > 0;
                go.OnActivate = d.Go;
                Add(new AutoButton(d, 8, 0x24, 0xA8, 0x1E));
                var cancel = Add(new ImageButton(d._g, 0xFD, 0x24, 0x43, 0x1E, "MENU\\Button04A", "MENU\\Button04B"));
                cancel.OnActivate = ms =>
                {
                    d._sound("ACCEPT");
                    d.Panels(ms, Msg.CloseRequest);
                    d.CityBack(ms);
                };
            }
            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create: Flags |= 6; SlideIn(400, 0, -0x3C, 0); return;
                    case Msg.Tick: Animate(ms); return;
                    case Msg.CloseRequest: CloseWithSlide(4, 0, 0x3C, 0); return;
                    case Msg.SlideAway: SlideOut(4, 0, 0x3C, 0, 0xF); return;
                    case Msg.SlideBack: SlideIn(400, 0, -0x3C, 0); return;
                    case Msg.Cancel: _d.CityBack(ms); ms.Broadcast(this, Msg.CloseRequest); return;
                    case Msg.Draw:
                        _d._g.Panel(CurX + 4, CurY + 4, 0x149, 0x40);
                        _d._g.Draw("MENU\\D3_2B", CurX, CurY);
                        return;
                }
                base.Handle(msg, ms);
            }
        }

        /// <summary>0x4880D8 money to carry, with the horizontal slider 0x414A31 (B1.8).</summary>
        sealed class Money : Menu
        {
            readonly Dispatch _d;
            public Money(Dispatch d) : base(0, 408, 306, 71) { _d = d; Add(new Slider(d, 0x7C, 0x0F, 0xA9, 0x0D)); }
            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create: Flags |= 6; SlideIn(-400, 0, 0x3C, 0); return;
                    case Msg.Tick: Animate(ms); return;
                    case Msg.CloseRequest: CloseWithSlide(-4, 0, -0x28, 0); return;
                    case Msg.SlideAway: SlideOut(-4, 0, -0x28, 0, 0xF); return;
                    case Msg.SlideBack: SlideIn(-400, 0, 0x3C, 0); return;
                    case Msg.Draw:
                        _d._g.Panel(CurX + 4, CurY + 7, 299, 0x3D);
                        _d._g.Draw("MENU\\D3_2C", CurX, CurY);
                        _d._g.Text(CurX + 0xB4, CurY + 0x2C, Big5Printf.Format(ExeStrings.Carry, _d._carry), Gfx.White, Gfx.Grey);
                        return;
                }
                base.Handle(msg, ms);
            }
        }

        /// <summary>
        /// Horizontal scrollbar (framework 0x41D9E1 with the 0x414A31 overrides). The pieces SB_H0..H7 mirror the
        /// vertical bar; the arrows step 100 and the track pages 1000, rounded down to hundreds.
        /// </summary>
        sealed class Slider : MenuItem
        {
            readonly Dispatch _d;
            int _v, _page, _max;
            bool _dragging; int _dragX, _dragThumb, _thumb;
        public override bool Capturing => _dragging;
            public Slider(Dispatch d, int x, int y, int w, int h) : base(x, y, w, h) { _d = d; }

            int Track => W - 0x24;
            int ThumbLen => System.Math.Max(4, Track * _page / _max);
            int ThumbPos => _dragging ? _thumb : Track * _v / _max;

            public override void Handle(int msg, MenuSystem ms)
            {
                var g = _d._g;
                switch (msg)
                {
                    case Msg.Create:
                    {
                        int money = C.Money;
                        _page = money / 10; if (_page == 0) _page = 1;
                        _max = money + _page; if (_max < 1) _max = 1;
                        if (_page > _max) _page = _max;
                        _v = 0; _d._carry = 0; _dragging = false;
                        return;
                    }
                    case Msg.Draw:
                    {
                        var r = ScreenRect;
                        g.PushClip(r.X + 0x11, r.Y, W - 0x22, 0x18);
                        g.Draw("MENU\\SB_H1", r.X + 0x11, r.Y);
                        g.PopClip();
                        g.PushClip(r.X + 0x12 + ThumbPos, r.Y, ThumbLen, 0x18);
                        g.Draw("MENU\\SB_H0", r.X + 0x12 + ThumbPos, r.Y);
                        g.PopClip();
                        g.Draw("MENU\\SB_H5", r.X + 0x12 + ThumbPos + ThumbLen, r.Y);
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
                            if (ms.Event.LeftHeld) { DragTo(x); return; }
                            _dragging = false;
                            Release();
                            return;
                        }
                        if (y < -8 || y > H + 8 || x < 0 || x >= W) return;
                        // Port: a press on the track grabs the thumb (jumping under the finger) and the hold drags it;
                        // the original grabbed only on a click right on the thumb and paged 1000 on the rest.
                        if (ms.Event.LeftDown && x >= 0x12 && x < W - 0x12)
                        {
                            int at = x - 0x12;
                            _dragX = x;
                            _dragThumb = at >= ThumbPos && at < ThumbPos + ThumbLen ? ThumbPos : at - ThumbLen / 2;
                            _dragging = true;
                            DragTo(x);
                            return;
                        }
                        if (!ms.Event.LeftClick) return;
                        if (x < 0x12) Step(-100);
                        else if (x >= W - 0x12) Step(100);
                        return;
                    }
                }
                base.Handle(msg, ms);
            }

            void Step(int d)   // 0x1000 / 0x2000 / 0x4000 / 0x8000
            {
                _v = (_v + d) / 100 * 100;
                if (_v < 0) _v = 0;
                if (d > 0 && _max < _v + _page) _v = _max - _page;
                _d._carry = _v;
            }

            void DragTo(int x)
            {
                _thumb = System.Math.Max(0, System.Math.Min(Track - ThumbLen, _dragThumb + x - _dragX));
                _v = _thumb * _max / Track;
                Release();     // the carried amount follows the thumb while it moves
            }

            void Release()     // 0x10000
            {
                _d._carry = _v < C.Money ? _v / 100 * 100 : C.Money;
            }
        }

        /// <summary>0x4881E0 general pick list.</summary>
        sealed class Pick : GenListMenu
        {
            readonly Dispatch _d;
            public Pick(Dispatch d) : base(0, 147, 640, 261)
            {
                _d = d;
                Add(new Rows(d, 0x24, 0x23, 0x208, 0xE4));
                Add(new ColumnHeader(d._g, 0x46, 0x0C, 0x22C, 0x14, ExeStrings.DispatchHeader, DispatchCols));
                Add(new ListScrollBarItem(d._g, 5, 5, 0x12, 0xFD) { Flags = 1 });
            }

            static readonly int[,] DispatchCols = { { 0, 0x30, 0 }, { 0x48, 0x68, 1 }, { 0x80, 0xA0, 2 }, { 0xB8, 0xD8, 3 }, { 0xF0, 0x110, 4 },
                { 0x128, 0x148, 5 }, { 0x160, 0x180, 6 }, { 0x198, 0x1B8, 7 }, { 0x1D0, 0x1F0, 8 }, { 0x208, 0x228, 9 } };

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create:
                        _d._carry = 0; _d._whole = false;
                        SetList(MapWorld.CityGenList(C, 1, 1), 10, 0x16);
                        _d._captives = MapWorld.CityGenList(C, 2, 1);
                        Flags |= 2;
                        SlideIn(0, 400, 0, -0x50);
                        return;
                    case Msg.Draw:
                        _d._g.Panel(CurX + 4, CurY + 4, 0x278, 0xFD);
                        _d._g.Draw("MENU\\D3_2D", CurX, CurY);
                        return;
                    case Msg.Tick:
                    {
                        bool top = ms.Current == this;
                        foreach (var m in new Menu[] { _d._strip, _d._buttons, _d._money })
                            if (top) m.Flags |= 6; else m.Flags &= ~4;
                        Animate(ms);
                        return;
                    }
                    case Msg.CloseRequest: CloseWithSlide(0, 4, 0, 0x32); return;
                    case Msg.SlideAway: SlideOut(0, 4, 0, 0x32, 0xF); return;
                    case Msg.SlideBack: SlideIn(0, 400, 0, -0x50); return;
                    case Msg.Activate: return;
                }
                base.Handle(msg, ms);
            }

            /// <summary>Rows 0x413C32: ticked rows green with marker D3_2F; a click toggles (max 5 ticked).</summary>
            sealed class Rows : MenuItem
            {
                readonly Dispatch _d;
                public Rows(Dispatch d, int x, int y, int w, int h) : base(x, y, w, h) { _d = d; }
                public override void Handle(int msg, MenuSystem ms)
                {
                    var l = (Pick)Parent; var g = _d._g;
                    switch (msg)
                    {
                        case Msg.Draw:
                        {
                            var r = ScreenRect; int y = r.Y;
                            for (int i = l.Top, k = 0; i < l.Count && k < l.VisibleRows; i++, k++, y += l.RowHeight)
                            {
                                var gen = l.Gens[i];
                                bool t = l.Flag[i];
                                ushort col = t ? (ushort)0x07E0 : Gfx.White;
                                g.Draw(t ? "MENU\\D3_2F" : "MENU\\D3_2E", r.X + 8, y + 2);
                                g.Text(r.X + 0x22, y, GenText.Pad(gen.Name), col, 0, 4);
                                g.Text(r.X + 0x72, y, Big5Printf.Format(B("%02d"), gen.Level), col, 0, 4);
                                g.Text(r.X + 0xA2, y, Big5Printf.Format(B("%3d"), gen.Str), col, 0, 4);
                                g.Text(r.X + 0xDA, y, Big5Printf.Format(B("%3d"), gen.Int), col, 0, 4);
                                g.Text(r.X + 0x112, y, Big5Printf.Format(B("%3d"), gen.HP), col, 0, 4);
                                g.Text(r.X + 0x14A, y, Big5Printf.Format(B("%3d"), gen.MP), col, 0, 4);
                                g.Text(r.X + 0x182, y, Big5Printf.Format(B("%3d"), gen.Spirit), col, 0, 4);
                                g.Text(r.X + 0x1BA, y, Big5Printf.Format(B("%3d"), gen.Tire), col, 0, 4);
                                g.Text(r.X + 0x1EA, y, Big5Printf.Format(ExeStrings.ForceCount, GenText.Force(gen.UseForce), GenText.Soldiers(gen)), col, 0, 4);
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
                        {
                            if (!l.HasSelection) return;
                            if (l.Flag[l.Sel]) l.Flag[l.Sel] = false;
                            else if (_d.Ticked() < 5) l.Flag[l.Sel] = true;
                            return;
                        }
                    }
                    base.Handle(msg, ms);
                }
            }
        }

        static byte[] B(string s) => System.Text.Encoding.ASCII.GetBytes(s);

        /// <summary>0x4883C8 "abandon the city?" (handler 0x4134BB).</summary>
        sealed class Abandon : Menu
        {
            readonly Dispatch _d;
            public Abandon(Dispatch d) : base(160, 120, 360, 40)
            {
                _d = d;
                Add(new LabelItem(d._g, 0xDA, 0x0A, 0x1E, 0x1E, ExeStrings.Yes, ms => { ms.Close(this); d.WholeCity(ms); }));
                Add(new LabelItem(d._g, 0x102, 0x0A, 0x1E, 0x1E, ExeStrings.No, ms => ms.Close(this)));
            }
            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create: return;
                    case Msg.Draw:
                    {
                        var g = _d._g; var c = C;
                        g.Panel(CurX + 4, CurY + 4, 300, 0x20);
                        g.Draw("MENU\\D3_2H", CurX, CurY);
                        g.Text(CurX + 10, CurY + 10, Big5Printf.Format(c.Flags == 2 ? ExeStrings.AbandonPass : ExeStrings.AbandonCity, c.Name), Gfx.White, Gfx.Grey);
                        g.Text(CurX + 0xDA + 0x18, CurY + 0x0A, "/", Gfx.White, Gfx.Grey);
                        return;
                    }
                }
                base.Handle(msg, ms);
            }
        }

        /// <summary>Officer pickers 0x488428 / 0x488488 / 0x4884E8 / 0x488548 (B1.20).</summary>
        sealed class OfficerPicker : PickerMenu
        {
            readonly Dispatch _d; readonly bool _ticked; readonly int _which;
            public OfficerPicker(Gfx g, string shape, bool ticked, Dispatch d, int which) : base(g, shape) { _d = d; _ticked = ticked; _which = which; }

            protected override List<General> Build()
            {
                var l = new List<General>();
                for (int i = 0; i < _d._pick.Gens.Count; i++) if (_d._pick.Flag[i] == _ticked) l.Add(_d._pick.Gens[i]);
                return l;
            }

            protected override void Commit(MenuSystem ms, General g)
            {
                _d._sound("ACCEPT");
                ms.Broadcast(this, Msg.CloseRequest);
                _d.Picked(ms, _which, g);
            }

            protected override void Cancelled(MenuSystem ms) { _d.Panels(ms, Msg.SlideBack); ms.Broadcast(this, Msg.CloseRequest); }
        }
    }

    /// <summary>
    /// The 412×219 general picker (rect (114,54), items 0x487790: grid 0x415904, header 0x415708, scrollbar 0x4261DE;
    /// SPEC_COMMANDS A.10, A.16, B1.20). Hover selects, a click commits.
    /// </summary>
    abstract class PickerMenu : GenListMenu
    {
        protected readonly Gfx G;
        readonly string _shape;

        static readonly int[,] Cols = { { 0, 0x30, 0 }, { 0x40, 0x60, 1 }, { 0x68, 0x88, 2 }, { 0x90, 0xB0, 3 }, { 0xB8, 0xD8, 4 },
            { 0xE0, 0x100, 5 }, { 0x110, 0x130, 8 }, { 0x140, 0x170, 9 } };

        protected PickerMenu(Gfx g, string shape) : base(114, 54, 412, 219)
        {
            G = g; _shape = shape;
            Add(new Grid(g, 8, 0x50, 0x163, 0x7A));
            Add(new ColumnHeader(g, 8, 0x3A, 0x22C, 0x14, ExeStrings.GridHeader, Cols));
            Add(new ListScrollBarItem(g, 0x186, 0x32, 0x12, 0xA5) { Flags = 1 });
        }

        protected abstract List<General> Build();
        protected abstract void Commit(MenuSystem ms, General g);
        protected virtual void Cancelled(MenuSystem ms) => ms.Broadcast(this, Msg.CloseRequest);

        public override void Handle(int msg, MenuSystem ms)
        {
            switch (msg)
            {
                case Msg.Create: Flags |= 2; SetList(Build(), 6, 0x16); SlideIn(-400, 0, 0x3C, 0); return;
                case Msg.Draw:
                    G.Panel(CurX + 4, CurY + 4, 0x92, 0x27);
                    G.Panel(CurX + 4, CurY + 0x32, 0x194, 0xA5);
                    G.Draw(_shape, CurX, CurY);
                    return;
                case Msg.Tick: Animate(ms); return;
                case Msg.Activate: if (Cur != null) Commit(ms, Cur); return;
                case Msg.CloseRequest: CloseWithSlide(-4, 0, -0x3C, 0); return;
                case Msg.Cancel: Cancelled(ms); return;
            }
            base.Handle(msg, ms);
        }

        /// <summary>Grid 0x415904.</summary>
        sealed class Grid : MenuItem
        {
            readonly Gfx _g;
            public Grid(Gfx g, int x, int y, int w, int h) : base(x, y, w, h) { _g = g; }
            static byte[] B(string s) => System.Text.Encoding.ASCII.GetBytes(s);

            public override void Handle(int msg, MenuSystem ms)
            {
                var l = (PickerMenu)Parent;
                switch (msg)
                {
                    case Msg.Create: return;
                    case Msg.Draw:
                    {
                        var r = ScreenRect; int x = r.X, y = r.Y;
                        for (int i = l.Top, k = 0; i < l.Count && k < l.VisibleRows; i++, k++, y += l.RowHeight)
                        {
                            var g = l.Gens[i];
                            bool hi = i == l.Sel;
                            ushort c = hi ? Gfx.Highlight : Gfx.White, s = hi ? Gfx.HighlightShadow : Gfx.Grey;
                            _g.Text(x, y, GenText.Pad(g.Name), c, s, 4);
                            _g.Text(x + 0x48, y, Big5Printf.Format(B("%02d"), g.Level), c, s, 4);
                            _g.Text(x + 0x68, y, Big5Printf.Format(B("%3d"), g.Str), c, s, 4);
                            _g.Text(x + 0x90, y, Big5Printf.Format(B("%3d"), g.Int), c, s, 4);
                            _g.Text(x + 0xB8, y, Big5Printf.Format(B("%3d"), g.HP), c, s, 4);
                            _g.Text(x + 0xE0, y, Big5Printf.Format(B("%3d"), g.MP), c, s, 4);
                            _g.Text(x + 0x108, y, Big5Printf.Format(ExeStrings.GridForce, GenText.Force(g.UseForce), GenText.Soldiers(g), GenText.SoldiersMax(g)), c, s, 4);
                        }
                        return;
                    }
                    case Msg.Mouse:
                    {
                        var r = ScreenRect;
                        int dx = ms.Event.X - r.X, dy = ms.Event.Y - r.Y;
                        if (dx < 0 || dx > W || dy < 0 || dy > H) return;
                        if (ms.Event.Moved && dy / l.RowHeight < l.VisibleRows) l.Sel = dy / l.RowHeight + l.Top;
                        if (ms.Event.LeftClick) Handle(Msg.Activate, ms);
                        return;
                    }
                    case Msg.Activate:
                        if (l.HasSelection) l.Handle(Msg.Activate, ms);
                        return;
                }
                base.Handle(msg, ms);
            }
        }
    }

    /// <summary>
    /// Port addition: the map's 找尋武將 as a dispatch-style table of every general of the player's king. Header
    /// clicks sort (a second click on the same column reverses); the 士氣 chip cycles a minimum-morale filter.
    /// Picking a row centres the map on that general like the old name list.
    /// </summary>
    sealed class GeneralTable : GenListMenu
    {
        static readonly byte[] Morale = { 0xA4, 0x68, 0xAE, 0xF0 };   // 士氣 (Big5, generated)
        static readonly byte[] All = { 0xA5, 0xFE, 0xB3, 0xA1 };      // 全部 (Big5, generated)
        static readonly int[] Steps = { 0, 50, 70, 90 };
        static readonly int[,] Cols = { { 0, 0x30, 0 }, { 0x48, 0x68, 1 }, { 0x80, 0xA0, 2 }, { 0xB8, 0xD8, 3 }, { 0xF0, 0x110, 4 },
            { 0x128, 0x148, 5 }, { 0x160, 0x180, 6 }, { 0x198, 0x1B8, 7 }, { 0x1D0, 0x1F0, 8 }, { 0x208, 0x228, 9 } };

        static byte[] B(string s) => System.Text.Encoding.ASCII.GetBytes(s);
        readonly Gfx _g; readonly System.Action<General> _pick; readonly Chip _chip;
        List<General> _all = new List<General>();
        int _step, _lastCol = -1;

        public GeneralTable(Gfx g, System.Action<General> pick) : base(0, 147, 640, 261)
        {
            _g = g; _pick = pick; _chip = new Chip(this);
            Add(new Rows(this));
            Add(new SortHeader(this));
            Add(new ListScrollBarItem(g, 5, 5, 0x12, 0xFD) { Flags = 1 });
        }

        byte[] ChipText()
        {
            var t = new List<byte>(Morale); t.Add(0x20);
            if (_step == 0) t.AddRange(All);
            else t.AddRange(System.Text.Encoding.ASCII.GetBytes(Steps[_step] + "+"));
            return t.ToArray();
        }

        void Refilter()
        {
            var keep = new List<General>();
            foreach (var x in _all) if (x.Spirit >= Steps[_step]) keep.Add(x);
            SetList(keep, 10, 0x16);
            if (_lastCol >= 0) GenText.Sort(this, _lastCol);
        }

        void SortBy(int col)
        {
            if (col == _lastCol) { Gens.Reverse(); Sel = 0; Top = 0; return; }
            _lastCol = col; GenText.Sort(this, col); Sel = 0; Top = 0;
        }

        public override void Handle(int msg, MenuSystem ms)
        {
            switch (msg)
            {
                case Msg.Create:
                    _all = Lists.KingGenerals(Session.State.Player, 1, 2);
                    Refilter();
                    Flags |= 2;
                    SlideIn(0, 400, 0, -0x50);
                    ms.Open(_chip);
                    return;
                case Msg.Draw:
                    _g.Panel(CurX + 4, CurY + 4, 0x278, 0xFD);
                    _g.Draw("MENU\\D3_2D", CurX, CurY);
                    return;
                case Msg.Tick: Animate(ms); return;
                case Msg.CloseRequest:
                    CloseWithSlide(0, 4, 0, 0x32);
                    ms.Broadcast(_chip, Msg.CloseRequest);
                    return;
                case Msg.Activate: return;
            }
            base.Handle(msg, ms);
        }

        sealed class Rows : MenuItem
        {
            readonly GeneralTable _t;
            public Rows(GeneralTable t) : base(0x24, 0x23, 0x208, 0xE4) { _t = t; }
            public override void Handle(int msg, MenuSystem ms)
            {
                var l = _t; var g = _t._g;
                switch (msg)
                {
                    case Msg.Draw:
                    {
                        var r = ScreenRect; int y = r.Y;
                        for (int i = l.Top, k = 0; i < l.Count && k < l.VisibleRows; i++, k++, y += l.RowHeight)
                        {
                            var gen = l.Gens[i];
                            ushort col = i == l.Sel ? Gfx.Highlight : Gfx.White;
                            g.Text(r.X + 0x22, y, GenText.Pad(gen.Name), col, 0, 4);
                            g.Text(r.X + 0x72, y, Big5Printf.Format(B("%02d"), gen.Level), col, 0, 4);
                            g.Text(r.X + 0xA2, y, Big5Printf.Format(B("%3d"), gen.Str), col, 0, 4);
                            g.Text(r.X + 0xDA, y, Big5Printf.Format(B("%3d"), gen.Int), col, 0, 4);
                            g.Text(r.X + 0x112, y, Big5Printf.Format(B("%3d"), gen.HP), col, 0, 4);
                            g.Text(r.X + 0x14A, y, Big5Printf.Format(B("%3d"), gen.MP), col, 0, 4);
                            g.Text(r.X + 0x182, y, Big5Printf.Format(B("%3d"), gen.Spirit), col, 0, 4);
                            g.Text(r.X + 0x1BA, y, Big5Printf.Format(B("%3d"), gen.Tire), col, 0, 4);
                            g.Text(r.X + 0x1EA, y, Big5Printf.Format(ExeStrings.ForceCount, GenText.Force(gen.UseForce), GenText.Soldiers(gen)), col, 0, 4);
                        }
                        return;
                    }
                    case Msg.Mouse:
                    {
                        var r = ScreenRect;
                        int dx = ms.Event.X - r.X, dy = ms.Event.Y - r.Y;
                        if (dx < 0 || dx > W || dy < 0 || dy > H) return;
                        int row = dy / l.RowHeight;
                        if (ms.Event.Moved && row < l.VisibleRows && l.Top + row < l.Count) l.Sel = l.Top + row;
                        if (ms.Event.LeftClick && l.Top + row < l.Count)
                        {
                            l.Sel = l.Top + row;
                            var gen = l.Gens[l.Sel];
                            ms.Broadcast(l, Msg.CloseRequest);
                            l._pick(gen);
                        }
                        return;
                    }
                }
                base.Handle(msg, ms);
            }
        }

        sealed class SortHeader : MenuItem
        {
            readonly GeneralTable _t;
            public SortHeader(GeneralTable t) : base(0x46, 0x0C, 0x22C, 0x14) { _t = t; }
            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Draw: { var r = ScreenRect; _t._g.Text(r.X, r.Y, ExeStrings.DispatchHeader, Gfx.White, Gfx.Grey, 4); return; }
                    case Msg.Mouse:
                    {
                        if (!ms.Event.LeftClick || !Contains(ms.Event.X, ms.Event.Y)) return;
                        int dx = ms.Event.X - ScreenRect.X;
                        for (int i = 0; i < Cols.GetLength(0); i++)
                            if (dx >= Cols[i, 0] && dx <= Cols[i, 1]) { _t.SortBy(Cols[i, 2]); return; }
                        return;
                    }
                }
                base.Handle(msg, ms);
            }
        }

        /// <summary>The 士氣 filter button, floating just above the table.</summary>
        sealed class Chip : Menu
        {
            readonly GeneralTable _t;
            public Chip(GeneralTable t) : base(486, 118, 150, 26) { _t = t; Add(new Btn(t)); }
            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create: Flags |= 6; return;
                    case Msg.CloseRequest: CloseWithSlide(0, 0, 0, 0); return;
                }
                base.Handle(msg, ms);
            }
            sealed class Btn : MenuItem
            {
                readonly GeneralTable _t;
                public Btn(GeneralTable t) : base(0, 0, 150, 26) { _t = t; }
                public override void Handle(int msg, MenuSystem ms)
                {
                    switch (msg)
                    {
                        case Msg.Draw:
                        {
                            var r = ScreenRect;
                            OrigButton.Draw(_t._g, r.X, r.Y, W, H, _t.ChipText(), Contains(ms.Event.X, ms.Event.Y), 4);
                            return;
                        }
                        case Msg.Mouse:
                            if (ms.Event.LeftClick && Contains(ms.Event.X, ms.Event.Y)) { _t._step = (_t._step + 1) % Steps.Length; _t.Refilter(); }
                            return;
                    }
                    base.Handle(msg, ms);
                }
            }
        }
    }

    /// <summary>Column header (0x414090 / 0x415708): draws the header in font 4, a left click sorts by the column under it.</summary>
    sealed class ColumnHeader : MenuItem
    {
        readonly Gfx _g; readonly byte[] _text; readonly int[,] _cols;
        public ColumnHeader(Gfx g, int x, int y, int w, int h, byte[] text, int[,] cols) : base(x, y, w, h) { _g = g; _text = text; _cols = cols; }

        public override void Handle(int msg, MenuSystem ms)
        {
            switch (msg)
            {
                case Msg.Create: return;
                case Msg.Draw: { var r = ScreenRect; _g.Text(r.X, r.Y, _text, Gfx.White, Gfx.Grey, 4); return; }
                case Msg.Mouse:
                {
                    if (!ms.Event.LeftClick || !Contains(ms.Event.X, ms.Event.Y)) return;
                    int dx = ms.Event.X - ScreenRect.X;
                    for (int i = 0; i < _cols.GetLength(0); i++)
                        if (dx >= _cols[i, 0] && dx <= _cols[i, 1]) { GenText.Sort((GenListMenu)Parent, _cols[i, 2]); return; }
                    return;
                }
            }
            base.Handle(msg, ms);
        }
    }

    /// <summary>Destination prompt 0x488910 (handler 0x41756D; SPEC_COMMANDS B2.22) with the target pick 0x40E2C9.</summary>
    sealed class DestinationPrompt : Menu
    {
        readonly Gfx _g;
        readonly System.Func<InputEvent, bool, bool> _pick;
        public DestinationPrompt(Gfx g, System.Func<InputEvent, bool, bool> pick) : base(203, 10, 234, 40) { _g = g; _pick = pick; }

        public override void Handle(int msg, MenuSystem ms)
        {
            switch (msg)
            {
                case Msg.Create: case Msg.Closed: return;
                case Msg.Draw:
                    _g.Panel(CurX + 4, CurY + 4, 0xD9, 0x20);
                    _g.Draw("MENU\\D3_2G", CurX, CurY);
                    _g.Text(CurX + 0x18, CurY + 0xC, ExeStrings.PickDest, Gfx.White, Gfx.Grey);
                    return;
                case Msg.Tick:
                    // dodge the pointer
                    if (Y == 10 && ms.Event.Y < 100) MoveTo(X, 0x1A4);
                    else if (Y == 0x1A4 && ms.Event.Y >= 0x191) MoveTo(X, 10);
                    return;
                case Msg.Key: if (_pick(ms.Event, false)) ms.Close(this); return;
                case Msg.Mouse: if (_pick(ms.Event, true)) ms.Close(this); return;
            }
        }
    }
}
