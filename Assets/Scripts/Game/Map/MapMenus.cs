using Sango2.Data;
using Sango2.UI;

namespace Sango2.Game.Map
{
    /// <summary>Map system menu 0x489CB0 (handler 0x41EED9; SPEC_STRATEGY_MAP §6), opened by clicking empty map.</summary>
    sealed class SystemMenu : Menu
    {
        readonly Gfx _g;
        ConfirmDialog _confirm;

        public SystemMenu(Gfx g, System.Action<string> sound, System.Action toTitle, System.Action<int> notPorted) : base(100, 100, 174, 226)
        {
            _g = g;
            for (int i = 0; i < 5; i++)
            {
                int k = i;
                Add(new LabelItem(g, 33, 56 + 36 * i, 120, 30, ExeStrings.MapSystem[i], ms =>
                {
                    sound("ACCEPT");
                    if (k == 4)
                    {
                        // 0x41F4C7: yes/no 0x489D80 beside the menu; yes → title (0x41F4AB).
                        var d = _confirm = _confirm ?? new ConfirmDialog(_g, sound);
                        d.OnYes = toTitle;
                        ms.Open(d);
                        d.MoveTo(CurX + 0x13E > 640 ? CurX - 0x53 : CurX + 0xB9, CurY + 0x96);
                        return;
                    }
                    ms.Broadcast(this, Msg.CloseRequest);
                    notPorted(k);   // 勢力地圖 / 找尋武將 / 讀取進度 / 保存進度: info screens and save/load are ported later
                }));
            }
        }

        public override void Handle(int msg, MenuSystem ms)
        {
            switch (msg)
            {
                case Msg.Draw:
                    _g.Panel(CurX + 0x1C, CurY + 4, 0x78, 0x20);
                    _g.Panel(CurX + 4, CurY + 0x30, 0xA6, 0xAE);
                    _g.Draw("MENU\\D5_A", CurX, CurY);
                    return;
                case Msg.Tick: return;
            }
            base.Handle(msg, ms);
        }
    }
}

namespace Sango2.Game.Map
{
    using Sango2.Game.Model;

    /// <summary>City info panel 0x4873A8 (handler 0x4176DB; SPEC_COMMANDS B2.21): rect (286,24,187,432), no items.</summary>
    sealed class CityPanel : Menu
    {
        readonly Gfx _g;
        public CityPanel(Gfx g) : base(286, 24, 187, 432) { _g = g; }

        public override void Handle(int msg, MenuSystem ms)
        {
            switch (msg)
            {
                case Msg.Create: Flags |= 2; SlideIn(400, 0, -0x3C, 0); return;
                case Msg.Tick: Animate(ms); return;
                case Msg.CloseRequest: CloseWithSlide(4, 0, 0x28, 0); return;
                case Msg.SlideBack: SlideIn(400, 0, -0x3C, 0); return;
                case Msg.SlideAway: SlideOut(4, 0, 0x28, 0, 0xF); return;
                case Msg.Draw: Draw(); return;
            }
            base.Handle(msg, ms);
        }

        void Row(int y, byte[] fmt, params object[] a) => _g.Text(CurX + 0xE, CurY + y, Big5Printf.Format(fmt, a), Gfx.White, Gfx.Grey);

        void Draw()
        {
            var c = MapWorld.SelCity; if (c == null) return;
            _g.Panel(CurX + 4, CurY + 4, 0xB3, 0x1A8);
            _g.Draw("MENU\\D3_B", CurX, CurY);
            var P = ExeStrings.CityPanel;
            if (c.Governor != null)
            {
                if (c.Governor.Face != null) _g.Draw(_g.Shape(c.Governor.Face), CurX + 0xB, CurY + 9);
                Row(0x9C, c.Flags == 2 ? P[1] : P[0], c.Name);
                Row(0xB4, P[2], c.Owner?.Ruler?.Name);
                Row(0xCC, P[3], c.Governor.Name);
                Row(0xE4, P[4], c.Strategist?.Name);
                if (c.CountEmployed > c.Capacity)
                {
                    Row(0xFC, P[5]);
                    _g.Text(CurX + 0xE, CurY + 0xFC, Big5Printf.Format(P[6], c.CountEmployed, c.Capacity), Gfx.Highlight, Gfx.HighlightShadow);
                }
                else Row(0xFC, P[7], c.CountEmployed, c.Capacity);
                Row(0x114, P[8], c.Defense);
                Row(0x12C, P[9], MapWorld.CityCount(c, 0x10));
                Row(0x144, P[10], c.Population);
                if (c.Flags == 2) Row(0x15C, P[11]); else Row(0x15C, P[12], c.Value86, c.Limit82);
                Row(0x174, P[13], c.Money);
                Row(0x18C, c.Autonomy != 0 ? P[14] : P[15]);
            }
            else
            {
                var E = ExeStrings.CityPanelEmpty;
                Row(0x9C, c.Flags == 2 ? E[1] : E[0], c.Name);
                Row(0xB4, E[2]); Row(0xCC, E[3]); Row(0xE4, E[4]); Row(0xFC, E[5]);
                Row(0x114, E[6], c.Defense);
                Row(0x12C, E[7]);
                Row(0x144, E[8], c.Population);
                Row(0x15C, E[9]); Row(0x174, E[10]); Row(0x18C, E[11]);
            }
        }
    }

    /// <summary>City command menu 0x487558 (handler 0x41171D; SPEC_COMMANDS A.13, A.7).</summary>
    sealed class CityMenu : Menu
    {
        readonly Gfx _g;
        readonly CityPanel _panel;
        readonly System.Action<string> _sound;
        AutonomyMenu _autonomy;
        AppointMenu _appointGov, _appointStrat;

        static City C => MapWorld.SelCity;
        static King Player => Session.State.Player;
        static bool Dbg => (MapWorld.CheatFlags & 1) != 0;

        public Dispatch Dispatch;
        public Recruit Recruit;

        public CityMenu(Gfx g, CityPanel panel, System.Action<string> sound) : base(167, 24, 112, 207)
        {
            _g = g; _panel = panel; _sound = sound;
            var L = ExeStrings.CityMenu;
            System.Func<bool>[] en =
            {
                () => C.Owner == Player || Dbg,                                                     // 出征 B1.6
                () => C.Owner == Player && C.Flags != 2,                                            // 徵兵 B2.8
                () => !Rules.IsRuler(C.Governor) && C.CountEmployed > 1 && (C.Owner == Player || Dbg),
                () => C.CountEmployed > 1 && (C.Owner == Player || Dbg),
                () => C.Owner == Player || Dbg,
                () => C.Owner == Player,
            };
            int[] order = { 0, 1, 2, 3, 4, 5 };
            for (int i = 0; i < 6; i++)
            {
                int k = order[i];
                var it = Add(new LabelItem(g, 0x10, 0x34 + 0x18 * i, 0x50, 0x14, L[k], ms => Activate(k, ms)));
                it.Enabled = en[k];
            }
        }

        void Activate(int k, MenuSystem ms)
        {
            if (k == 0) { Dispatch.Open(ms); return; }
            if (k == 1) { Recruit.Open(ms); return; }
            _sound("ACCEPT");
            if (k == 5)
            {
                _autonomy = _autonomy ?? new AutonomyMenu(_g, _sound);
                ms.Open(_autonomy);
                return;
            }
            if (k == 2 || k == 3)
            {
                var m = k == 2 ? (_appointGov = _appointGov ?? new AppointMenu(_g, _sound, true, this, _panel))
                               : (_appointStrat = _appointStrat ?? new AppointMenu(_g, _sound, false, this, _panel));
                ms.Open(m);
                ms.Broadcast(_panel, Msg.SlideAway); ms.Broadcast(this, Msg.SlideAway);   // 0x40E578
                return;
            }
            if (k == 4)   // 武將資料 0x4118F0 → 0x4875B8
            {
                ms.Open(new InfoScreens.GeneralList(_g, _sound, () => MapWorld.CityGenList(C, 1, 1))
                {
                    OnClose = m => { m.Broadcast(_panel, Msg.SlideBack); m.Broadcast(this, Msg.SlideBack); }   // 0x40E546
                });
                ms.Broadcast(_panel, Msg.SlideAway); ms.Broadcast(this, Msg.SlideAway);   // 0x40E578
                return;
            }
            UnityEngine.Debug.Log("[Map] city command not ported yet: " + k);
        }

        public override void Handle(int msg, MenuSystem ms)
        {
            switch (msg)
            {
                case Msg.Create: Flags |= 2; MapWorld.Recount(C); SlideIn(-400, 0, 0x3C, 0); return;
                case Msg.Draw:
                    _g.Panel(CurX + 4, CurY + 4, 0x68, 0x1E);
                    _g.Panel(CurX + 4, CurY + 0x2C, 0x68, 0x9F);
                    _g.Draw("MENU\\D3_A", CurX, CurY);
                    return;
                case Msg.Tick: Animate(ms); return;
                case Msg.CloseRequest:
                    if ((Flags & 8) != 0) return;
                    CloseWithSlide(-4, 0, -0x28, 0);
                    ms.Broadcast(_panel, Msg.CloseRequest);
                    return;
                case Msg.SlideBack: SlideIn(-400, 0, 0x3C, 0); return;
                case Msg.SlideAway: SlideOut(-4, 0, -0x28, 0, 0xF); return;
            }
            base.Handle(msg, ms);
        }
    }

    /// <summary>內政自治 menu 0x487730 (handler 0x411A91, items 0x411BE4; SPEC_COMMANDS A.15, A.11).</summary>
    sealed class AutonomyMenu : Menu
    {
        readonly Gfx _g;
        static readonly int[] Modes = { 1, 2, 3, 4, 0 };

        public AutonomyMenu(Gfx g, System.Action<string> sound) : base(105, 236, 174, 226)
        {
            _g = g;
            for (int i = 0; i < 5; i++)
            {
                int mode = Modes[i];
                Add(new LabelItem(g, 0x21, 0x38 + 0x24 * i, 0x78, 0x1E, ExeStrings.Autonomy[mode], ms =>
                {
                    sound("ACCEPT");
                    MapWorld.SelCity.Autonomy = (short)mode;
                    ms.Broadcast(this, Msg.CloseRequest);
                }));
            }
        }

        public override void Handle(int msg, MenuSystem ms)
        {
            switch (msg)
            {
                case Msg.Create: Flags |= 2; SlideIn(-400, 0, 0x3C, 0); return;
                case Msg.Draw:
                    _g.Panel(CurX + 0x1C, CurY + 4, 0x78, 0x20);
                    _g.Panel(CurX + 4, CurY + 0x30, 0xA6, 0xAE);
                    _g.Draw("MENU\\D3_6", CurX, CurY);
                    return;
                case Msg.Tick: Animate(ms); return;
                case Msg.CloseRequest: CloseWithSlide(-4, 0, -0x28, 0); return;
            }
            base.Handle(msg, ms);
        }
    }

    /// <summary>任命太守 0x487838 (0x4151CE) / 任命軍師 0x487898 (0x41546B); commit A.8.</summary>
    sealed class AppointMenu : PickerMenu
    {
        readonly System.Action<string> _sound;
        readonly bool _governor;
        readonly Menu _city, _panel;

        public AppointMenu(Gfx g, System.Action<string> sound, bool governor, Menu city, Menu panel)
            : base(g, governor ? "MENU\\D3_3" : "MENU\\D3_7")
        { _sound = sound; _governor = governor; _city = city; _panel = panel; }

        protected override System.Collections.Generic.List<General> Build() => MapWorld.CityGenList(MapWorld.SelCity, 1, 1);

        protected override void Commit(MenuSystem ms, General g)
        {
            _sound("ACCEPT");
            var c = MapWorld.SelCity;
            if (_governor) MapWorld.SetGovernor(c, g); else c.Strategist = g;
            var text = Big5Printf.Format(_governor ? ExeStrings.AppointGovernor : ExeStrings.AppointStrategist, g.Name, c.Name);
            var face = c.Owner?.Ruler?.Face;
            Messages.Show(0, face == null ? null : G.Shape(face), text);
            ms.Broadcast(this, Msg.CloseRequest);
            ms.Broadcast(_panel, Msg.SlideBack); ms.Broadcast(_city, Msg.SlideBack);   // 0x40E546
        }

        protected override void Cancelled(MenuSystem ms)
        {
            ms.Broadcast(_panel, Msg.SlideBack); ms.Broadcast(_city, Msg.SlideBack);
            ms.Broadcast(this, Msg.CloseRequest);
        }
    }
}
