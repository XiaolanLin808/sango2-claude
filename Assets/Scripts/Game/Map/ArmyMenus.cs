using System.Collections.Generic;
using Sango2.Data;
using Sango2.Game.Model;
using Sango2.UI;

namespace Sango2.Game.Map
{
    /// <summary>
    /// Army commands (SPEC_COMMANDS part C): chooser 0x488618, info panel 0x488678, command menu 0x4887F0,
    /// strategist chooser 0x4888B0, partial entry 0x488A50.
    /// </summary>
    sealed class ArmyUi
    {
        readonly Gfx _g;
        readonly System.Action<string> _sound;
        readonly System.Func<int, int, int> _terrainAt;
        public System.Action OpenCityMenu;
        public System.Func<Menu> Prompt;

        readonly ArmyPanel _panel; readonly ArmyMenu _menu; readonly Chooser _chooser;
        readonly StrategistPicker _strat; readonly PartialEntry _entry;
        int _free;   // 0x4A643C

        static Troop T => MapWorld.SelTroop;
        static King Player => Session.Player;
        static bool Owner => T != null && (T.King == Player || (MapWorld.CheatFlags & 1) != 0);

        public ArmyUi(Gfx g, System.Action<string> sound, System.Func<int, int, int> terrainAt)
        {
            _g = g; _sound = sound; _terrainAt = terrainAt;
            _panel = new ArmyPanel(this); _menu = new ArmyMenu(this); _chooser = new Chooser(this);
            _strat = new StrategistPicker(this); _entry = new PartialEntry(this);
        }

        /// <summary>0x4183EE: one troop and no city → the army menu, else the chooser.</summary>
        public void Clicked(MenuSystem ms, City city, List<Troop> troops)
        {
            MapWorld.SelCity = city;
            if (troops.Count == 1 && city == null) { MapWorld.SelTroop = troops[0]; Open(ms); return; }
            _chooser.Fill(city, troops);
            ms.Open(_chooser);
        }

        /// <summary>0x40E648.</summary>
        public void Open(MenuSystem ms)
        {
            _sound("ACCEPT");
            ms.Open(_panel); ms.Open(_menu);
        }

        void Hide(MenuSystem ms) { ms.Broadcast(_panel, Msg.SlideAway); ms.Broadcast(_menu, Msg.SlideAway); }   // 0x40E5DC
        void Show(MenuSystem ms) { ms.Broadcast(_panel, Msg.SlideBack); ms.Broadcast(_menu, Msg.SlideBack); }   // 0x40E5AA

        static byte[] Cat(byte[] a, byte[] b) { var r = new byte[a.Length + b.Length]; a.CopyTo(r, 0); b.CopyTo(r, a.Length); return r; }

        /// <summary>0x41828E Pad8.</summary>
        static byte[] Pad8(byte[] s)
        {
            s = s ?? System.Array.Empty<byte>();
            if (s.Length >= 8) { var r = new byte[8]; System.Array.Copy(s, r, 8); return r; }
            switch (s.Length)
            {
                case 2: return new byte[] { 32, 32, 32, s[0], s[1], 32, 32, 32 };
                case 4: return new byte[] { 32, s[0], s[1], 32, 32, s[2], s[3], 32 };
                case 6: return new byte[] { 32, s[0], s[1], s[2], s[3], s[4], s[5], 32 };
            }
            return s;
        }

        /// <summary>Label chooser 0x488618 (handler 0x4185BB): rect (466,70,174,226).</summary>
        sealed class Chooser : ListMenu
        {
            readonly ArmyUi _u;
            readonly List<object> _rows = new List<object>();
            bool _hasCity;
            public Chooser(ArmyUi u) : base(466, 70, 174, 226)
            {
                _u = u;
                Add(new ListRowsItem(u._g, 0xA, 0x3A, 0xA8, 0x8C));
                Add(new ListScrollBarItem(u._g, 0x97, 0x30, 0x13, 0xAE) { Flags = 1 });
            }

            public void Fill(City city, List<Troop> troops)
            {
                _rows.Clear(); var labels = new List<byte[]>(); _hasCity = false;
                if (city != null)
                {
                    var l = Pad8(city.Name);
                    labels.Add(city.Flags == 2 ? l : Cat(l, ExeStrings.CitySuffix));
                    _rows.Add(city); _hasCity = true;
                }
                for (int i = 0; i < troops.Count && i < 0x20; i++)
                {
                    labels.Add(Cat(Pad8(troops[i].Leader?.Name), ExeStrings.TroopSuffix));
                    _rows.Add(troops[i]);
                }
                Labels = labels.ToArray(); Count = labels.Count; RowHeight = 0x1A; VisibleRows = 6; Top = 0; Sel = 0;
            }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create: Flags |= 6; SlideIn(300, 0, -0x28, 0); return;
                    case Msg.Draw:
                        _u._g.Panel(CurX + 4, CurY + 4, 0xA5, 0x20);
                        _u._g.Panel(CurX + 4, CurY + 0x30, 0xA6, 0xAE);
                        _u._g.Draw("MENU\\D28", CurX, CurY);
                        return;
                    case Msg.Tick: Animate(ms); return;
                    case Msg.CloseRequest: CloseWithSlide(4, 0, 0x3C, 0); return;
                    case Msg.Activate:
                        _u._sound("ACCEPT");
                        if (Sel == 0 && _hasCity) { MapWorld.SelCity = (City)_rows[0]; ms.Close(this); _u.OpenCityMenu(); }
                        else { MapWorld.SelTroop = (Troop)_rows[Sel]; ms.Close(this); _u._sound("ACCEPT"); ms.Open(_u._panel); ms.Open(_u._menu); }
                        return;
                }
                base.Handle(msg, ms);
            }
        }

        /// <summary>Army info panel 0x488678 (handler 0x4187CB): rect (286,75,187,329).</summary>
        sealed class ArmyPanel : Menu
        {
            readonly ArmyUi _u; int _terrain;
            public ArmyPanel(ArmyUi u) : base(286, 75, 187, 329) { _u = u; }

            public override void Handle(int msg, MenuSystem ms)
            {
                var g = _u._g;
                switch (msg)
                {
                    case Msg.Create: Flags |= 2; SlideIn(400, 0, -0x3C, 0); _terrain = _u._terrainAt(T.X, T.Y); return;
                    case Msg.Tick: Animate(ms); return;
                    case Msg.CloseRequest: CloseWithSlide(4, 0, 0x28, 0); return;
                    case Msg.SlideBack: SlideIn(400, 0, -0x3C, 0); return;
                    case Msg.SlideAway: SlideOut(4, 0, 0x28, 0, 0xF); return;
                    case Msg.Draw:
                    {
                        var t = T; if (t == null) return;
                        g.Panel(CurX + 4, CurY + 4, 0xB3, 0x141);
                        g.Draw("MENU\\D4_B", CurX, CurY);
                        if (t.Leader?.Face != null) g.Draw(g.Shape(t.Leader.Face), CurX + 0xB, CurY + 9);
                        var P = ExeStrings.ArmyPanel;
                        void Row(int y, byte[] f, params object[] a) => g.Text(CurX + 0xB, CurY + y, Big5Printf.Format(f, a), Gfx.White, Gfx.Grey);
                        Row(0x8C, P[0], t.King?.Ruler?.Name);
                        Row(0xA3, P[1], t.Leader?.Name);
                        Row(0xBA, P[2], t.Strategist?.Name);
                        if (t.Dest != null) Row(0xD1, P[3], t.Dest.Name); else Row(0xD1, P[4]);
                        if (t.King == Player)
                        {
                            Row(0xE8, P[5], MapWorld.TroopCount(t, 1));
                            Row(0xFF, P[6], MapWorld.TroopCount(t, 0x10));
                            Row(0x116, P[7], t.Money);
                        }
                        else { Row(0xE8, P[8]); Row(0xFF, P[9]); Row(0x116, P[10]); }
                        Row(0x12D, P[11], Session.Db?.TerrainName(_terrain));
                        return;
                    }
                }
                base.Handle(msg, ms);
            }

        }

        /// <summary>Army command menu 0x4887F0 (handler 0x418E5F): rect (167,75,112,182).</summary>
        sealed class ArmyMenu : Menu
        {
            readonly ArmyUi _u;
            public ArmyMenu(ArmyUi u) : base(167, 75, 112, 182)
            {
                _u = u;
                var L = ExeStrings.ArmyMenu;
                for (int k = 0; k < 5; k++)
                {
                    int i = k;
                    var it = Add(new LabelItem(u._g, 0x10, 0x34 + 0x18 * k, 0x50, 0x14, L[k], ms => Activate(i, ms)));
                    switch (k)
                    {
                        case 3: it.Enabled = () => Owner && MapWorld.TroopCount(T, 1) >= 2; break;
                        case 4: it.Enabled = () => EnterOk(); break;
                        default: it.Enabled = () => Owner; break;
                    }
                }
            }

            bool EnterOk()
            {
                var c = MapWorld.SelCity;
                return c != null && _u._free >= 1 && (c.Owner == null || c.Owner == T.King) && Owner;
            }

            void Activate(int k, MenuSystem ms)
            {
                _u._sound("ACCEPT");
                switch (k)
                {
                    case 0:   // 武將資料 → 0x488850 (C.18)
                        ms.Open(new InfoScreens.GeneralList(_u._g, _u._sound, () => MapWorld.TroopGenList(T, 1, 1))
                        {
                            OnCancel = m => _u.Show(m)   // 0x40E5AA
                        });
                        _u.Hide(ms);                     // 0x40E5DC
                        return;
                    case 1:   // 變更目的: close every menu, then the destination prompt
                        while (ms.Current != null) ms.Close(ms.Current);
                        ms.Open(_u.Prompt());
                        return;
                    case 2:   // 部隊駐防
                        ms.Broadcast(_u._panel, Msg.CloseRequest);
                        ms.Broadcast(this, Msg.CloseRequest);
                        T.State |= 0x20;
                        return;
                    case 3:
                        ms.Open(_u._strat);
                        _u.Hide(ms);
                        return;
                    case 4:
                    {
                        ms.Broadcast(this, Msg.CloseRequest);
                        var t = T; var c = MapWorld.SelCity;
                        int inCity = c.Owner != null ? MapWorld.CityCount(c, 1) : 0;
                        int n = MapWorld.TroopCount(t, 1);
                        if (inCity < c.Capacity)
                        {
                            if (c.Capacity < inCity + n) ms.Open(_u._entry);
                            else MapWorld.EnterCity(t, c);
                        }
                        return;
                    }
                }
            }

            public override void Handle(int msg, MenuSystem ms)
            {
                var g = _u._g;
                switch (msg)
                {
                    case Msg.Create:
                    {
                        Flags |= 2; SlideIn(-400, 0, 0x3C, 0);
                        var c = MapWorld.SelCity;   // 進入城內 msg 1
                        if (c != null) _u._free = c.Capacity - (c.Owner != null ? MapWorld.CityCount(c, 1) : 0);
                        return;
                    }
                    case Msg.Draw:
                        g.Panel(CurX + 4, CurY + 4, 0x68, 0x1E);
                        g.Panel(CurX + 4, CurY + 0x2C, 0x68, 0x86);
                        g.Draw("MENU\\D4_A", CurX, CurY);
                        return;
                    case Msg.Tick: Animate(ms); return;
                    case Msg.CloseRequest:
                        if ((Flags & 8) != 0) return;
                        CloseWithSlide(-4, 0, -0x28, 0);
                        ms.Broadcast(_u._panel, Msg.CloseRequest);
                        return;
                    case Msg.SlideBack: SlideIn(-400, 0, 0x3C, 0); return;
                    case Msg.SlideAway: SlideOut(-4, 0, -0x28, 0, 0xF); return;
                }
                base.Handle(msg, ms);
            }
        }

        /// <summary>任命軍師 0x4888B0 (handler 0x41936E).</summary>
        sealed class StrategistPicker : PickerMenu
        {
            readonly ArmyUi _u;
            public StrategistPicker(ArmyUi u) : base(u._g, "MENU\\D3_5") { _u = u; }
            protected override List<General> Build() => MapWorld.TroopGenList(T, 1, 1);
            protected override void Commit(MenuSystem ms, General g)
            {
                _u._sound("ACCEPT");
                if (g != null) T.Strategist = g;
                var face = T.King?.Ruler?.Face;
                Messages.Show(0, face == null ? null : G.Shape(face), Big5Printf.Format(ExeStrings.TroopStrategist, g.Name));
                ms.Broadcast(this, Msg.CloseRequest);
                _u.Show(ms);
            }
            protected override void Cancelled(MenuSystem ms) { _u.Show(ms); ms.Close(this); }
        }

        /// <summary>Partial entry 0x488A50 (handler 0x419F34): rect (94,107,451,266).</summary>
        sealed class PartialEntry : GenListMenu
        {
            readonly ArmyUi _u;
            static readonly int[,] Cols = { { 0, 0x30, 0 }, { 0x40, 0x60, 1 }, { 0x68, 0x88, 2 }, { 0x90, 0xB0, 3 }, { 0xB8, 0xD8, 4 },
                { 0xE0, 0x100, 5 }, { 0x110, 0x130, 8 }, { 0x140, 0x170, 9 } };

            public PartialEntry(ArmyUi u) : base(94, 107, 451, 266)
            {
                _u = u;
                Add(new Rows(u._g, 8, 0x50, 0x163, 0x7A));
                Add(new ColumnHeader(u._g, 0x30, 0x3A, 0x22C, 0x14, ExeStrings.GridHeader, Cols));
                var ok = Add(new ImageButton(u._g, 0x70, 0xE6, 0x57, 0x25, "MENU\\BUTTON06A", "MENU\\BUTTON06B", "MENU\\BUTTON06A"));
                ok.Enabled = () => Marked() >= 1;
                ok.OnActivate = Confirm;
                var cancel = Add(new ImageButton(u._g, 0x11D, 0xE6, 0x57, 0x25, "MENU\\BUTTON05A", "MENU\\BUTTON05B"));
                cancel.OnActivate = ms => { u._sound("ACCEPT"); ms.Broadcast(this, Msg.CloseRequest); };
            }

            int Marked() { int n = 0; for (int i = 0; i < Count; i++) if (Flag[i]) n++; return n; }

            void Confirm(MenuSystem ms)
            {
                if (Marked() < 1) return;
                _u._sound("ACCEPT");
                ms.Broadcast(this, Msg.CloseRequest);
                var t = T; var c = MapWorld.SelCity;
                for (int i = 0; i < Count; i++)
                {
                    if (!Flag[i]) continue;
                    var g = Gens[i];
                    if (c.Owner == null) { Scenario.SetCityKing(c, t.King); c.Governor = g; c.Strategist = g; }
                    Scenario.JoinCity(g, c);
                    if (Rules.IsRuler(g)) MapWorld.SetGovernor(c, g);
                    if (g == t.Leader) { var l = MapWorld.TroopGenList(t, 1, 0); if (l.Count > 0) t.Leader = l[0]; }   // 0x40CDBE
                    if (g == t.Strategist) StrategicAi.PickTroopStrategist(t);                                       // 0x40CD5D
                }
            }

            public override void Handle(int msg, MenuSystem ms)
            {
                var g = _u._g;
                switch (msg)
                {
                    case Msg.Create: SetList(MapWorld.TroopGenList(T, 1, 1), 6, 0x16); SlideIn(400, 0, -0x3C, 0); return;
                    case Msg.Draw:
                        g.Panel(CurX + 4, CurY + 4, 0x92, 0x27);
                        g.Panel(CurX + 4, CurY + 0x32, 0x1BB, 0xD4);
                        g.Draw("MENU\\D4_3", CurX, CurY);
                        g.Text(CurX + 0x13, CurY + 200, Big5Printf.Format(ExeStrings.EnterLeft, _u._free - Marked()), Gfx.White, Gfx.Grey);
                        return;
                    case Msg.Activate: return;
                    case Msg.Tick: Animate(ms); return;
                    case Msg.CloseRequest: CloseWithSlide(4, 0, 0x3C, 0); return;
                }
                base.Handle(msg, ms);
            }

            /// <summary>Item 0x41A187.</summary>
            sealed class Rows : MenuItem
            {
                readonly Gfx _g;
                public Rows(Gfx g, int x, int y, int w, int h) : base(x, y, w, h) { _g = g; }
                static byte[] B(string s) => System.Text.Encoding.ASCII.GetBytes(s);

                public override void Handle(int msg, MenuSystem ms)
                {
                    var l = (PartialEntry)Parent;
                    switch (msg)
                    {
                        case Msg.Draw:
                        {
                            var r = ScreenRect; int x = r.X, y = r.Y;
                            for (int i = l.Top, k = 0; i < l.Count && k < l.VisibleRows; i++, k++, y += l.RowHeight)
                            {
                                var gen = l.Gens[i];
                                ushort c, s;
                                if (i == l.Sel) { c = Gfx.Highlight; s = Gfx.HighlightShadow; }
                                else if (l.Flag[i]) { c = 0x07E0; s = 0x0400; }
                                else { c = Gfx.White; s = Gfx.Grey; }
                                _g.Draw(l.Flag[i] ? "MENU\\D3_2F" : "MENU\\D3_2E", x + 8, y + 2);
                                _g.Text(x + 0x28, y, GenText.Pad(gen.Name), c, s, 4);
                                _g.Text(x + 0x70, y, Big5Printf.Format(B("%02d"), gen.Level), c, s, 4);
                                _g.Text(x + 0x90, y, Big5Printf.Format(B("%3d"), gen.Str), c, s, 4);
                                _g.Text(x + 0xB8, y, Big5Printf.Format(B("%3d"), gen.Int), c, s, 4);
                                _g.Text(x + 0xE0, y, Big5Printf.Format(B("%3d"), gen.HP), c, s, 4);
                                _g.Text(x + 0x108, y, Big5Printf.Format(B("%3d"), gen.MP), c, s, 4);
                                _g.Text(x + 0x130, y, Big5Printf.Format(ExeStrings.GridForce, GenText.Force(gen.UseForce), GenText.Soldiers(gen), GenText.SoldiersMax(gen)), c, s, 4);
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
                            if (l.Flag[l.Sel]) l.Flag[l.Sel] = false;
                            else if (l.Marked() < l._u._free) l.Flag[l.Sel] = true;
                            return;
                    }
                    base.Handle(msg, ms);
                }
            }
        }
    }
}
