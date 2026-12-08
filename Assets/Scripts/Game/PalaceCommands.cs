using System;
using System.Collections.Generic;
using Sango2.Game.Map;
using Sango2.Game.Model;
using Sango2.UI;

namespace Sango2.Game
{
    /// <summary>
    /// Palace commands 搜索 / 開發 / 自治施行 / 使用物品 (SPEC_COMMANDS D2.13–D2.16, D1.14): the general lists with
    /// the map overlay and city panel, and the three-panel item screen.
    /// </summary>
    public static class PalaceCommands
    {
        static byte[] Trim(byte[] b) => Domestic.Trim(b);

        // ---- 搜索 / 開發 -------------------------------------------------------------------------------------------

        /// <summary>Items 0x426508 / 0x4279EB msg 4: the list, then the two overlays if it has entries.</summary>
        public static void OpenDomestic(Gfx g, MenuSystem ms, bool develop, Action close, Action reopen)
        {
            var list = new DomesticList(g, develop, close, reopen);
            var map = new MapOverlay(g); var city = new CityPanel(g);
            list.Overlays = new Menu[] { map, city };
            ms.Open(list);
            if (list.Count > 0) { ms.Open(map); ms.Open(city); }
        }

        /// <summary>General lists 0x48AA18 (handler 0x427435) and 0x48AA78 (0x427CB8).</summary>
        sealed class DomesticList : ListMenu
        {
            readonly Gfx _g; readonly bool _dev; readonly Action _close, _reopen;
            public Menu[] Overlays = Array.Empty<Menu>();
            List<General> _gens = new List<General>();

            public DomesticList(Gfx g, bool develop, Action close, Action reopen) : base(0, 0, 140, 333)
            {
                _g = g; _dev = develop; _close = close; _reopen = reopen;
                Add(new ListRowsItem(g, 17, 56, 80, 280, false));
                Add(new ListScrollBarItem(g, 118, 42, 18, 287) { Flags = 1 });
            }

            void Colour()   // 0x4273C0
            {
                Disabled = new bool[_gens.Count];
                for (int i = 0; i < _gens.Count; i++) Disabled[i] = (_gens[i].Flags & 1) != 0;
            }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create:
                    {
                        Flags |= 6;
                        var st = Session.State;
                        _gens = Lists.KingGenerals(st.Player, _dev ? 0x10000 : 0x8000, 0);
                        Labels = new byte[_gens.Count][];
                        for (int i = 0; i < _gens.Count; i++) Labels[i] = Trim(_gens[i].Name);
                        Colour();
                        Top = 0; VisibleRows = 10; RowHeight = 0x1A; Sel = 0; Count = _gens.Count;
                        if (Count == 0)
                        {
                            Flags |= 8; ms.Close(this);
                            Domestic.Message(st.Player.Ruler, Domestic.NoOne);
                        }

        /// <summary>General lists 0x48AA18 (handler 0x427435) and 0x48AA78 (0x427CB8).</summary>
        sealed class DomesticList : ListMenu
        {
            readonly Gfx _g; readonly bool _dev; readonly Action _close, _reopen;
            public Menu[] Overlays = Array.Empty<Menu>();
            List<General> _gens = new List<General>();

            public DomesticList(Gfx g, bool develop, Action close, Action reopen) : base(0, 0, 140, 333)
            {
                _g = g; _dev = develop; _close = close; _reopen = reopen;
                Add(new ListRowsItem(g, 17, 56, 80, 280, false));
                Add(new ListScrollBarItem(g, 118, 42, 18, 287) { Flags = 1 });
            }

            void Colour()   // 0x4273C0
            {
                Disabled = new bool[_gens.Count];
                for (int i = 0; i < _gens.Count; i++) Disabled[i] = (_gens[i].Flags & 1) != 0;
            }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create:
                    {
                        Flags |= 6;
                        var st = Session.State;
                        _gens = Lists.KingGenerals(st.Player, _dev ? 0x10000 : 0x8000, 0);
                        Labels = new byte[_gens.Count][];
                        for (int i = 0; i < _gens.Count; i++) Labels[i] = Trim(_gens[i].Name);
                        Colour();
                        Top = 0; VisibleRows = 10; RowHeight = 0x1A; Sel = 0; Count = _gens.Count;
                        if (Count == 0)
                        {
                            Flags |= 8; ms.Close(this);
                            Domestic.Message(st.Player.Ruler, Domestic.NoOne);
                            return;
                        }
                        _close();                                     // 0x423901
                        SlideIn(-150, 0, 40, 0);
                        return;
                    }
                    case Msg.Draw:
                        _g.Panel(CurX + 4, CurY + 4, 0x84, 0x145);
                        _g.Draw(_dev ? "MENU\\D1_33" : "MENU\\D1_31", CurX, CurY);
                        return;
                    case Msg.Activate:
                    {
                        if (!HasSelection) return;
                        var gen = _gens[Sel];
                        if ((gen.Flags & 1) != 0) return;
                        if (_dev)
                        {
                            if (gen.City == null) return;
                            if (!Domestic.CanDevelop(gen.City))
                            {
                                Domestic.Message(gen, Big5Printf.Format(Domestic.Saturated, Trim(gen.City.Name)));
                                return;
                            }
                            Domestic.Develop(gen, 1);
                        }
                        else Domestic.SearchAndReport(gen, 1);
                        gen.Flags |= 1;
                        Colour();
                        return;
                    }
                    case Msg.Tick:
                        if (HasSelection) InfoScreens.Current = _gens[Sel];
                        Animate(ms);
                        return;
                    case Msg.CloseRequest:
                        if ((Flags & 8) != 0) return;
                        CloseWithSlide(-4, 0, -40, 0, 15);
                        foreach (var o in Overlays) if (ms.Current == o || Contains(ms, o)) ms.Broadcast(o, Msg.CloseRequest);
                        _reopen();                                    // 0x4238D9
                        return;
                }
                base.Handle(msg, ms);
            }
        }

        // ---- 找尋武將 (map system item 1, SPEC_STRATEGY_MAP §6.1) ------------------------------------------------

        /// <summary>0x41EFB4: the finder 0x489DE0 with the map overlay and city panel.</summary>
        public static void OpenFinder(Gfx g, MenuSystem ms, Action<General> onPick)
        {
            ms.Open(new GeneralTable(g, onPick));   // port: dispatch-style table of every general, sortable, 士氣 filter
            return;
            var map = new MapOverlay(g); var city = new CityPanel(g);
            ms.Open(new FinderList(g, new Menu[] { map, city }, onPick));
            ms.Open(map); ms.Open(city);
        }

        /// <summary>General finder 0x489DE0 (handler 0x41F08E).</summary>
        sealed class FinderList : ListMenu
        {
            readonly Gfx _g; readonly Menu[] _overlays; readonly Action<General> _pick;
            List<General> _gens = new List<General>();

            public FinderList(Gfx g, Menu[] overlays, Action<General> pick) : base(0, 0, 140, 333)
            {
                _g = g; _overlays = overlays; _pick = pick;
                Add(new ListRowsItem(g, 17, 56, 80, 280, false));
                Add(new ListScrollBarItem(g, 118, 42, 18, 287) { Flags = 1 });
            }

            void CloseAll(MenuSystem ms)   // 0x41F053
            {
                ms.Broadcast(this, Msg.CloseRequest);
                foreach (var o in _overlays) ms.Broadcast(o, Msg.CloseRequest);
            }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create:
                        Flags |= 6;
                        _gens = Lists.KingGenerals(Session.State.Player, 1, 2);
                        Labels = new byte[_gens.Count][];
                        for (int i = 0; i < _gens.Count; i++) Labels[i] = Trim(_gens[i].Name);
                        Count = _gens.Count; Top = 0; VisibleRows = 10; RowHeight = 0x1A; Sel = 0;
                        SlideIn(-150, 0, 40, 0);
                        return;
                    case Msg.Draw:
                        _g.Panel(CurX + 4, CurY + 4, 0x84, 0x145);
                        _g.Draw("MENU\\D1_34", CurX, CurY);
                        return;
                    case Msg.Tick:
                        if (HasSelection) InfoScreens.Current = _gens[Sel];
                        Animate(ms);
                        return;
                    case Msg.Activate:
                        CloseAll(ms);
                        if (HasSelection) _pick(_gens[Sel]);
                        return;
                    case Msg.CloseRequest:
                        if ((Flags & 8) != 0) return;
                        CloseWithSlide(-4, 0, -40, 0, 15);
                        foreach (var o in _overlays) ms.Broadcast(o, Msg.CloseRequest);
                        return;
                }
                base.Handle(msg, ms);
            }
        }

        static bool Contains(MenuSystem ms, Menu m) { foreach (var x in ms.Stack) if (x == m) return true; return false; }

        /// <summary>Map overlay 0x48A8E8 (handler 0x4266C5).</summary>
        sealed class MapOverlay : Menu
        {
            readonly Gfx _g;
            public MapOverlay(Gfx g) : base(139, 0, 350, 450) { _g = g; }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create: Flags |= 6; SlideIn(400, 0, -60, 0); return;
                    case Msg.Draw:
                    {
                        _g.Draw("MENU\\D1_1B", CurX, CurY);
                        var cur = InfoScreens.Current?.City;
                        foreach (var c in Session.Scenario.Cities)   // 0x4265A1
                        {
                            if (c.Flags == 1) continue;
                            string icon = c.Flags == 2 ? "MENU\\S02B" : "MENU\\S01B";
                            int x = CurX + 4 + c.X * 492 / 1280, y = CurY + 5 + c.Y * 402 / 960;
                            if (c == cur) _g.Draw(icon, x, y);
                            else { int lv = _g.Level; _g.Level = 8; _g.Draw(icon, x, y); _g.Level = lv; }
                        }
                        return;
                    }
                    case Msg.Tick: Animate(ms); return;
                    case Msg.CloseRequest: if ((Flags & 8) == 0) CloseWithSlide(4, 0, 40, 0, 15); return;
                }
                base.Handle(msg, ms);
            }
        }

        // 0x48B294.. city panel formats
        static readonly byte[][] CityFmt =
        {
            new byte[] { 0xAB, 0xB0, 0xA6, 0x57, 0x20, 0x20, 0x20, 0x25, 0x73 },                         // 0x48B294 城名   %s
            new byte[] { 0xA8, 0xBE, 0xBF, 0x6D, 0xA4, 0x4F, 0x20, 0x25, 0x64 },                         // 0x48B2A0 防禦力 %d
            new byte[] { 0xAA, 0x5A, 0xB1, 0x4E, 0x20, 0x20, 0x20, 0x25, 0x64 },                         // 0x48B2AC 武將   %d
            new byte[] { 0xB9, 0x77, 0xB3, 0xC6, 0xA7, 0x4C, 0x20, 0x25, 0x64, 0x2F, 0x25, 0x64 },       // 0x48B2B8 預備兵 %d/%d
            new byte[] { 0xA4, 0x48, 0xA4, 0x66, 0x20, 0x25, 0x64, 0xA4, 0x48 },                         // 0x48B2C8 人口 %d人
            new byte[] { 0xAA, 0xF7, 0xBF, 0xFA, 0x20, 0x25, 0x64 },                                     // 0x48B2D4 金錢 %d
        };
        static readonly byte[] Sortie = { 0xA5, 0x58, 0xB0, 0x7D, 0xA4, 0xA4, 0x21, 0x21 };              // 0x48B2DC 出陣中!!

        /// <summary>City panel 0x48A948 (handler 0x4267B8).</summary>
        sealed class CityPanel : Menu
        {
            readonly Gfx _g;
            public CityPanel(Gfx g) : base(0, 333, 640, 147) { _g = g; }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create: Flags |= 6; SlideIn(0, 200, 0, -80); return;
                    case Msg.Draw:
                    {
                        int X = CurX, Y = CurY;
                        _g.Panel(X + 4, Y + 4, 0x84, 0x8B);
                        _g.Panel(X + 0x8C, Y + 0x51, 0x1F0, 0x3E);
                        _g.Draw("MENU\\D1_35", X, Y);
                        var gen = InfoScreens.Current;
                        if (gen == null) return;
                        var c = gen.City;
                        if (c != null)
                        {
                            if (gen.Face != null) _g.Draw(_g.Shape(gen.Face), X + 0x13, Y + 0xE);
                            T(X + 0x92, Y + 0x56, Big5Printf.Format(CityFmt[0], Trim(c.Name)));
                            T(X + 0x92, Y + 0x74, Big5Printf.Format(CityFmt[1], c.Defense));
                            T(X + 0x13A, Y + 0x56, Big5Printf.Format(CityFmt[2], YearEnd.CountEmployed(c)));
                            T(X + 0x13A, Y + 0x74, Big5Printf.Format(CityFmt[3], c.Value86, c.Limit82));
                            T(X + 0x1E2, Y + 0x56, Big5Printf.Format(CityFmt[4], c.Population));
                            T(X + 0x1E2, Y + 0x74, Big5Printf.Format(CityFmt[5], c.Money));
                        }
                        else if (gen.Troop != null)
                        {
                            if (gen.Face != null) _g.Draw(_g.Shape(gen.Face), X + 0x13, Y + 0xE);
                            T(X + 0x92, Y + 0x65, Sortie);
                        }
                        return;
                    }
                    case Msg.Tick: Animate(ms); return;
                    case Msg.CloseRequest: if ((Flags & 8) == 0) CloseWithSlide(0, 4, 0, 0x32, 15); return;
                }
                base.Handle(msg, ms);
            }

            void T(int x, int y, byte[] s) => _g.Text(x, y, s, Gfx.White, Gfx.Grey);
        }

        // ---- 使用物品 ----------------------------------------------------------------------------------------------

        /// <summary>0x4A64C8: header sort mode, applied once at the next open.</summary>
        public static int ItemSortMode;
        static int _selItem; static bool _selUsable;   // 0x4BD5B0 / 0x4BD5B4

        static readonly byte[] ItemHeader =   // 0x48B1DC 武將名   等級 武力 智力    武器      馬匹     物品
        { 0xAA, 0x5A, 0xB1, 0x4E, 0xA6, 0x57, 0x20, 0x20, 0x20, 0xB5, 0xA5, 0xAF, 0xC5, 0x20, 0xAA, 0x5A, 0xA4, 0x4F, 0x20, 0xB4, 0xBC, 0xA4, 0x4F, 0x20, 0x20, 0x20, 0x20, 0xAA, 0x5A, 0xBE, 0xB9, 0x20, 0x20, 0x20, 0x20, 0x20, 0x20, 0xB0, 0xA8, 0xA4, 0xC7, 0x20, 0x20, 0x20, 0x20, 0x20, 0xAA, 0xAB, 0xAB, 0x7E };
        static readonly byte[] RowFmt = System.Text.Encoding.ASCII.GetBytes("%-8s %3d  %3d  %3d  %-10s %-8s %-8s");   // 0x48B1A8
        static readonly byte[] TakeOff = { 0xA8, 0xF8, 0xA4, 0x55, 0xAA, 0xAB, 0xAB, 0x7E };                         // 0x48A250 卸下物品
        static readonly byte[] LoyalFmt = { 0xA9, 0xBE, 0xB8, 0xDB, 0xAB, 0xD7, 0x20, 0x25, 0x64, 0x20, 0x2D, 0x3E, 0x20, 0x25, 0x64 };   // 0x48B180 忠誠度 %d -> %d

        /// <summary>0x4240CF msg 4: generals panel, items panel, bottom bar.</summary>
        public static void OpenItems(Gfx g, MenuSystem ms, Action close, Action reopen)
        {
            close();
            var gens = new ItemGenerals(g); var items = new ItemList(g, reopen); var bar = new ItemBar(g);
            gens.Items2 = items; items.Gens = gens; items.Others = new Menu[] { gens, bar };
            ms.Open(gens); ms.Open(items); ms.Open(bar);
        }

        /// <summary>0x41C7CD: the pointer is inside the menu.</summary>
        static bool MouseIn(Menu m, MenuSystem ms) =>
            ms.Event.X >= m.CurX && ms.Event.X < m.CurX + m.W && ms.Event.Y >= m.CurY && ms.Event.Y < m.CurY + m.H;

        static byte[] Name(int id) => Trim(Session.Db.Item(id >= 0 && id < 0x80 ? id : 0)?.Name);

        static int StrCmpI(byte[] a, byte[] b)
        {
            for (int i = 0; ; i++)
            {
                int x = i < a.Length ? a[i] : 0, y = i < b.Length ? b[i] : 0;
                if (x >= 'A' && x <= 'Z') x += 32; if (y >= 'A' && y <= 'Z') y += 32;
                if (x != y) return x - y;
                if (x == 0) return 0;
            }
        }

        /// <summary>Stable bubble sorts of 0x424AC6 (early exit, strict compare).</summary>
        static void SortGens(List<General> l, int mode)
        {
            Comparison<General> c;
            switch (mode)
            {
                case 1: c = (a, b) => StrCmpI(Trim(a.Name), Trim(b.Name)); break;
                case 7: c = (a, b) => b.Exp.CompareTo(a.Exp); break;
                case 2: c = (a, b) => b.Str.CompareTo(a.Str); break;
                case 3: c = (a, b) => b.Int.CompareTo(a.Int); break;
                case 4: c = (a, b) => b.Weapon.CompareTo(a.Weapon); break;
                case 5: c = (a, b) => b.Horse.CompareTo(a.Horse); break;
                case 6: c = (a, b) => b.Thing.CompareTo(a.Thing); break;
                default: return;
            }
            for (int pass = 0; pass < l.Count; pass++)
            {
                bool swapped = false;
                for (int i = 0; i + 1 < l.Count; i++)
                    if (c(l[i], l[i + 1]) > 0) { var t = l[i]; l[i] = l[i + 1]; l[i + 1] = t; swapped = true; }
                if (!swapped) break;
            }
        }

        static byte[] Row(General g) => Big5Printf.Format(RowFmt, GenText.Pad(Trim(g.Name)), (int)g.Level, (int)g.Str, (int)g.Int,
            InfoScreens.ItemNameFmt(Name(g.Weapon)), GenText.Pad(Name(g.Horse)), GenText.Pad(Name(g.Thing)));

        /// <summary>Generals panel 0x48AC50 (handler 0x424D15).</summary>
        sealed class ItemGenerals : ListMenu
        {
            readonly Gfx _g;
            public ItemList Items2;
            public List<General> Gens = new List<General>();

            public ItemGenerals(Gfx g) : base(191, 0, 449, 410)
            {
                _g = g;
                Add(new Rows(g, 9, 40, 364, 400));
                Add(new ListScrollBarItem(g, 432, 4, 18, 402) { Flags = 1 });
                Add(new Header(g, 9, 12, 420, 20));
            }

            public void Refresh()
            {
                Labels = new byte[Gens.Count][];
                for (int i = 0; i < Gens.Count; i++) Labels[i] = Row(Gens[i]);
                Count = Gens.Count;
            }

            public void Sort(int mode) { SortGens(Gens, mode); ItemSortMode = mode; Refresh(); }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create:
                        Flags |= 6;
                        Gens = Lists.KingGenerals(Session.State.Player, 1, 2);
                        SortGens(Gens, ItemSortMode);
                        Refresh();
                        Top = 0; VisibleRows = 14; RowHeight = 26; Sel = 0;
                        InfoScreens.Current = Gens.Count > 0 ? Gens[0] : null;
                        SlideIn(400, 0, -0x3C, 0);
                        ItemSortMode = 0;
                        return;
                    case Msg.Draw:
                        _g.Panel(CurX + 4, CurY + 4, 0x1B9, 0x192);
                        _g.Draw("MENU\\D1_6B", CurX, CurY);
                        return;
                    case Msg.Activate:
                        if (!HasSelection || Gens[Sel] == InfoScreens.Current) return;
                        InfoScreens.Current = Gens[Sel];
                        Refresh();
                        Items2?.Rebuild();
                        return;
                    case Msg.Tick: Animate(ms); return;
                    case Msg.CloseRequest: if ((Flags & 8) == 0) CloseWithSlide(4, 0, 0x28, 0, 0xF); return;
                }
                base.Handle(msg, ms);
            }

            /// <summary>Item 0x42554F on the shared widget 0x4252B8.</summary>
            sealed class Rows : MenuItem
            {
                readonly Gfx _g;
                public Rows(Gfx g, int x, int y, int w, int h) : base(x, y, w, h) { _g = g; }

                public override void Handle(int msg, MenuSystem ms)
                {
                    var l = (ItemGenerals)Parent;
                    switch (msg)
                    {
                        case Msg.Mouse:
                        {
                            var r = ScreenRect;
                            int dx = ms.Event.X - r.X, dy = ms.Event.Y - r.Y;
                            if (dx < 0 || W < dx || dy < 0 || H < dy) return;
                            int row = dy / l.RowHeight;
                            if (row < l.VisibleRows && row + l.Top < l.Count) l.Sel = row + l.Top;
                            if (ms.Event.LeftClick && l.HasSelection) l.Handle(Msg.Activate, ms);
                            return;
                        }
                        case Msg.Draw:
                        {
                            var r = ScreenRect;
                            for (int i = l.Top, n = 0; i < l.Count && n < l.VisibleRows; i++, n++)
                            {
                                ushort c = i == l.Sel && MouseIn(l, ms) ? Gfx.Highlight : l.Gens[i] == InfoScreens.Current ? (ushort)0x07E0 : Gfx.White;
                                _g.Text(r.X, r.Y + 26 * n, l.Labels[i], c, 0, 4);
                            }
                            return;
                        }
                    }
                }
            }

            /// <summary>Header 0x42568B: a left click on a column sorts by it.</summary>
            sealed class Header : MenuItem
            {
                readonly Gfx _g;
                public Header(Gfx g, int x, int y, int w, int h) : base(x, y, w, h) { _g = g; }
                static readonly int[,] Cols = { { 0, 48, 1 }, { 72, 104, 7 }, { 112, 144, 2 }, { 152, 184, 3 }, { 216, 248, 4 }, { 296, 328, 5 }, { 368, 400, 6 } };

                public override void Handle(int msg, MenuSystem ms)
                {
                    var r = ScreenRect;
                    switch (msg)
                    {
                        case Msg.Draw: _g.Text(r.X, r.Y, ItemHeader, Gfx.White, 0, 4); return;
                        case Msg.Mouse:
                        {
                            if (!ms.Event.LeftClick || !Contains(ms.Event.X, ms.Event.Y)) return;
                            int x = ms.Event.X - r.X;
                            for (int i = 0; i < Cols.GetLength(0); i++)
                                if (x >= Cols[i, 0] && x <= Cols[i, 1]) { ((ItemGenerals)Parent).Sort(Cols[i, 2]); return; }
                            return;
                        }
                    }
                }
            }
        }

        /// <summary>Items panel 0x48AB48 (handler 0x4246B2).</summary>
        sealed class ItemList : ListMenu
        {
            readonly Gfx _g; readonly Action _reopen;
            public ItemGenerals Gens;
            public Menu[] Others = Array.Empty<Menu>();
            public List<(int id, int val)> Entries = new List<(int, int)>();

            public ItemList(Gfx g, Action reopen) : base(0, 0, 191, 410)
            {
                _g = g; _reopen = reopen;
                Add(new Rows(g, 10, 56, 144, 357));
                Add(new ListScrollBarItem(g, 168, 42, 18, 364) { Flags = 1 });
            }

            /// <summary>0x4243CE.</summary>
            void Build()
            {
                Entries.Clear();
                var k = Session.State.Player; var gen = InfoScreens.Current;
                for (int id = 0; id < 256; id++)
                {
                    int cnt = k.Store[id];
                    if (cnt <= 0) continue;
                    Entries.Add((id, Domestic.CanEquip(gen, id) ? cnt : -cnt));
                }
                if (gen != null && gen.Thing != 0) Entries.Add((0, 0));
                Count = Entries.Count;
            }

            public void Rebuild()
            {
                Build();
                if (Count < Top + 13) Top = Math.Max(Count - 13, 0);
                ScrollBar()?.Resync();
            }

            ListScrollBarItem ScrollBar() { foreach (var it in Items) if (it is ListScrollBarItem s) return s; return null; }

            void Pick()
            {
                if (HasSelection) { _selItem = Entries[Sel].id; _selUsable = Entries[Sel].val >= 0; }
            }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create:
                        Flags |= 6;
                        Build();
                        RowHeight = 26; VisibleRows = 13; Top = 0; Sel = 0;
                        ScrollBar()?.Resync();
                        SlideIn(-400, 0, 0x28, 0);
                        _selItem = Count > 0 ? Entries[0].id : 0; _selUsable = Count > 0 && Entries[0].val >= 0;
                        return;
                    case Msg.Draw:
                        _g.Panel(CurX + 4, CurY + 4, 0xB7, 0x192);
                        _g.Draw("MENU\\D1_6A", CurX, CurY);
                        return;
                    case Msg.Activate:
                    {
                        Pick();
                        if (!HasSelection || Entries[Sel].val < 0) return;
                        var gen = InfoScreens.Current; if (gen == null) return;
                        Domestic.UseItem(gen.King, gen, Entries[Sel].id);
                        Rebuild();
                        Gens?.Refresh();
                        return;
                    }
                    case Msg.Tick: Animate(ms); return;
                    case Msg.CloseRequest:
                        if ((Flags & 8) != 0) return;
                        CloseWithSlide(-4, 0, -0x28, 0, 0xF);
                        foreach (var o in Others) ms.Broadcast(o, Msg.CloseRequest);
                        _reopen();
                        return;
                }
                base.Handle(msg, ms);
            }

            /// <summary>Item 0x424FA4.</summary>
            sealed class Rows : MenuItem
            {
                readonly Gfx _g;
                public Rows(Gfx g, int x, int y, int w, int h) : base(x, y, w, h) { _g = g; }

                public override void Handle(int msg, MenuSystem ms)
                {
                    var l = (ItemList)Parent;
                    switch (msg)
                    {
                        case Msg.Mouse:
                        {
                            var r = ScreenRect;
                            int dx = ms.Event.X - r.X, dy = ms.Event.Y - r.Y;
                            if (dx < 0 || W < dx || dy < 0 || H < dy) return;
                            int row = dy / 26;
                            if (row < l.VisibleRows && row + l.Top < l.Count) { l.Sel = row + l.Top; l.Pick(); }
                            if (ms.Event.LeftClick && l.HasSelection) l.Handle(Msg.Activate, ms);
                            return;
                        }
                        case Msg.Draw:
                        {
                            var r = ScreenRect;
                            for (int i = l.Top, n = 0; i < l.Count && n < l.VisibleRows; i++, n++)
                            {
                                var (id, val) = l.Entries[i];
                                ushort c = val < 0 ? (ushort)0x8410 : i == l.Sel && MouseIn(l, ms) ? Gfx.Highlight : Gfx.White;
                                int y = r.Y + 26 * n + 3;
                                _g.Text(r.X, y, val == 0 && id == 0 ? TakeOff : Name(id), c, 0);
                                if (val != 0) _g.Text(r.X + 0x82, y, Big5Printf.Format(new byte[] { 0x25, 0x32, 0x64 }, Math.Abs(val)), c, 0);
                            }
                            return;
                        }
                    }
                }
            }
        }

        /// <summary>Bottom bar 0x48ACB0 (handler 0x42420E).</summary>
        sealed class ItemBar : Menu
        {
            readonly Gfx _g;
            public ItemBar(Gfx g) : base(0, 410, 640, 70) { _g = g; }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create: Flags |= 6; SlideIn(0, 200, 0, -0x50); return;
                    case Msg.Draw:
                    {
                        int X = CurX, Y = CurY;
                        _g.Panel(X + 4, Y + 4, 0x278, 0x3E);
                        _g.Draw("MENU\\D1_6C", X, Y);
                        if (_selItem == 0) return;
                        var it = Session.Db.Item(_selItem);
                        if (it == null) return;
                        if (it.Sprite != null) _g.Draw(it.Sprite, X + 9, Y + 7);
                        if (it.Description != null) _g.Text(X + 0x48, Y + 0x15, Trim(it.Description), Gfx.White, 0);
                        var gen = InfoScreens.Current;
                        if (_selUsable && gen != null && it.Loyal > 0)   // 0x424164
                        {
                            int cur = gen.Loyalty, nv = cur + it.Loyal > 99 ? 100 : cur + it.Loyal;
                            _g.Text(X + 0x188, Y + 0x15, Big5Printf.Format(LoyalFmt, cur, nv), Gfx.White, 0);
                        }
                        return;
                    }
                    case Msg.Tick: Animate(ms); return;
                    case Msg.CloseRequest: if ((Flags & 8) == 0) CloseWithSlide(0, 4, 0, 0x32, 0xF); return;
                }
                base.Handle(msg, ms);
            }
        }
    }
}
