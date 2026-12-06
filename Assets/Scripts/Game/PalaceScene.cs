using Sango2.Data;
using Sango2.Game.Model;
using Sango2.UI;

namespace Sango2.Game
{
    /// <summary>
    /// Game state 3, the palace (descriptor 0x48CD50, handler 0x423973; SPEC_COMMANDS D1.11–D1.15).
    /// Entered at the start of every year; left only through 內政終了 (or loading a game).
    /// </summary>
    public sealed class PalaceScene : FixedStepScene
    {
        OverviewMenu _overview;
        CommandMenu _commands;
        ConfirmDialog _confirm;
        string _bg;

        protected override void OnEnter()
        {
            var st = Session.State;
            st.BloodJoinScriptPending = false;               // 0x4A64B4 = 0
            FadeIn();                                        // 0x46B580
            YearEnd.KingYearAi = (sc, k) => Domestic.KingYear(sc, k);   // 0x402711
            Domestic.Message = (g, text) => Messages.Show(0, g?.Face == null ? null : G.Shape(g.Face), text);
            Domestic.SearchTalk = r => Script.Vm.Run(0, 5, r);      // 0x41F740(0, 5, result)
            Script.Natives.Ensure(Root.Data, Root.Sound.Play);
            YearEnd.Advance(st);                             // 0x4238AF
            // 0x423476 starts ChildGenTalkNew (script 10) for each BLOOD join of the player king during the advance.
            var vm = Script.Vm.G;
            for (int k = 0; k < st.BloodJoins.Count && 31 + 2 * k < vm.Length; k++)
            {
                var (joiner, relative) = st.BloodJoins[k];
                vm[4] = Script.Val.Int(k + 1);                                 // G[4]++
                vm[30 + 2 * k] = Script.Val.Ref(joiner);
                vm[31 + 2 * k] = Script.Val.Ref(relative);
                vm[9] = Script.Val.Ref(relative.King?.Ruler);
                Script.Vm.Run(0, 10, k);
            }
            Script.Vm.Run(0, 52);                                    // EnterPolicy
            _overview = new OverviewMenu(this);
            _commands = new CommandMenu(this);
            if (!st.BloodJoinScriptPending) OpenPalaceMenus();
            int c = KingStats.CountCities(st.Player, 4);
            int n, track;
            if (c < 9) { n = 1; track = 0xD; }
            else if (c < 18) { n = 2; track = 10; }
            else if (c < 26) { n = 3; track = 0xB; }
            else if (c < 37) { n = 4; track = 0xC; }
            else { n = 5; track = 0xE; }
            _bg = $"POLICY\\PALAIS0{n}";
            Gfx.PanelColour = 0x8F; Gfx.PanelMode = 2;      // 0x423973 msg 1
            G.LoadPanelTex($"SHAPE\\POLICY\\PALAIS0{n}.TEX");
            Root.Sound.PlayMusic(track);
        }

        public override void Exit()
        {
            Script.Vm.KillAll();
            Menus.Frame = 0;   // 0x468710 on msg 2: the tick counter 0x4A79C4 is reset only when leaving the palace
            base.Exit();
        }

        /// <summary>0x4238D9.</summary>
        internal void OpenPalaceMenus() { Menus.Open(_overview); Menus.Open(_commands); }

        /// <summary>0x423901: palace sub-commands slide both panels out first.</summary>
        internal void ClosePalaceMenus()
        {
            Menus.Broadcast(_overview, Msg.CloseRequest);
            Menus.Broadcast(_commands, Msg.CloseRequest);
        }

        protected override void LogicTick()
        {
            Script.Vm.Tick();                                        // 0x41F77F
            // reopen the palace menus whenever nothing is open
            Messages.Drain();
            if (!Menus.Any) OpenPalaceMenus();
            else if (!Messages.Busy()) AutoSave.Tick();
        }

        protected override void Render()
        {
            G.Background(_bg);
            Menus.Draw();
        }

        /// <summary>0x433A39 ends in SwitchState(state 3): a loaded game always restarts in the palace.</summary>
        internal void LoadSlot(int slot) => FadeOutThen(() => { if (SaveMenus.LoadInto(Root.Data, slot)) Root.Switch(new PalaceScene()); });

        /// <summary>0x427FD6 → 0x41BBF5: start the map year and switch to state 1.</summary>
        void EndDomestic()
        {
            var sc = Session.Scenario;
            if (sc.YearTimer == 0)
            {
                foreach (var k in sc.Kings) k.YearCounter = 0;
                sc.YearTimer = 0xE10;
            }
            FadeOutThen(() => Root.Switch(new Map.MapScene()));
        }

        /// <summary>Overview panel 0x48A340 (handler 0x423BAA, item 0x423C46).</summary>
        sealed class OverviewMenu : Menu
        {
            readonly PalaceScene _p;
            public OverviewMenu(PalaceScene p) : base(286, 88, 187, 303) { _p = p; Add(new Body(0, 0, 640, 480)); }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create: Flags |= 2; SlideIn(600, 0, -0x28, 0); return;
                    case Msg.Tick: Animate(ms); return;
                    case Msg.CloseRequest: CloseWithSlide(4, 0, 0x28, 0); return;
                }
                base.Handle(msg, ms);
            }

            sealed class Body : MenuItem
            {
                public Body(int x, int y, int w, int h) : base(x, y, w, h) { }

                public override void Handle(int msg, MenuSystem ms)
                {
                    if (msg != Msg.Draw) { base.Handle(msg, ms); return; }
                    var m = (OverviewMenu)Parent;
                    var g = m._p.G;
                    int X = m.CurX, Y = m.CurY;
                    var st = Session.State;
                    var k = st.Player;
                    g.Panel(X + 4, Y + 4, 0xB3, 0x127);           // panel fill (texture mode: SPEC_RENDER)
                    g.Draw("MENU\\D1B_B", X, Y);
                    if (k.Ruler?.Face != null) g.Draw(k.Ruler.Face, X + 11, Y + 9);
                    object[] v =
                    {
                        st.Sc.Year, k.Ruler?.Name ?? System.Array.Empty<byte>(), KingStats.CountCities(k, 4), KingStats.CountCities(k, 2),
                        KingStats.CountEmployed(k), KingStats.TotalSoldiers(k), KingStats.Money(k), KingStats.Population(k)
                    };
                    for (int i = 0; i < 8; i++)
                        g.Text(X + 0x10, Y + 0x8C + 0x14 * i, Big5Printf.Format(ExeStrings.PalaceInfo[i], v[i]), Gfx.White, Gfx.Grey, 4);
                }
            }
        }

        /// <summary>Command menu 0x48A598 (handler 0x423F12): nine label items; right click and Esc do not cancel.</summary>
        sealed class CommandMenu : Menu
        {
            readonly PalaceScene _p;

            public CommandMenu(PalaceScene p) : base(167, 88, 112, 303)
            {
                _p = p;
                for (int i = 0; i < 9; i++) Add(new Command(18, 50 + 28 * i, 100, 20, i));
            }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create: Flags |= 2; SlideIn(-600, 0, 0x28, 0); return;
                    case Msg.Tick: Animate(ms); return;
                    case Msg.Draw:
                        _p.G.Panel(CurX + 4, CurY + 4, 0x68, 0x1E);
                        _p.G.Panel(CurX + 4, CurY + 0x2C, 0x68, 0xFF);
                        _p.G.Draw("MENU\\D1B_A", CurX, CurY);
                        return;
                    case Msg.Key: if (ms.Event.Escape) return; break;          // [I] event flag 0x200000 = Esc
                    case Msg.Mouse: if (ms.Event.RightClick) return; break;     // event 0x20000 = right button
                    case Msg.CloseRequest: CloseWithSlide(-4, 0, -0x28, 0); return;
                }
                base.Handle(msg, ms);
            }

            sealed class Command : MenuItem
            {
                public Command(int x, int y, int w, int h, int i) : base(x, y, w, h, i) { }

                public override void Handle(int msg, MenuSystem ms)
                {
                    var m = (CommandMenu)Parent;
                    var p = m._p;
                    switch (msg)
                    {
                        case Msg.Draw:
                        {
                            // 0x41DEF3: clipped to the menu and the item; highlighted when selected.
                            var r = ScreenRect;
                            p.G.PushClip(m.CurX, m.CurY, m.W, m.H);
                            p.G.PushClip(r.X, r.Y, r.W, r.H);
                            bool hi = IsSelected;
                            if (Param == 0 && Session.State.AutonomyUsed)   // 0x48B378 with the disabled colours
                                p.G.Text(r.X, r.Y, ExeStrings.PalaceCommands[0], hi ? (ushort)0x2104 : Gfx.Grey, hi ? Gfx.Grey : (ushort)0x2104);
                            else
                                p.G.Text(r.X, r.Y, ExeStrings.PalaceCommands[Param], hi ? Gfx.Highlight : Gfx.White, hi ? Gfx.HighlightShadow : Gfx.Grey);
                            p.G.PopClip(); p.G.PopClip();
                            return;
                        }
                        case Msg.Activate:
                            Activate(p, ms);
                            return;
                    }
                    base.Handle(msg, ms);
                }

                void Activate(PalaceScene p, MenuSystem ms)
                {
                    switch (Param)
                    {
                        case 8:   // 內政終了 0x427FE0
                        {
                            p.Root.Sound.Play("ACCEPT");
                            var d = p._confirm = p._confirm ?? new ConfirmDialog(p.G, n => p.Root.Sound.Play(n));
                            ms.Open(d);
                            d.OnYes = p.EndDomestic;
                            d.MoveTo(190, 400);
                            return;
                        }
                        case 4:   // 武將資料 0x425CA2
                            p.Root.Sound.Play("ACCEPT");
                            p.ClosePalaceMenus();
                            ms.Open(new InfoScreens.GeneralList(p.G, n => p.Root.Sound.Play(n),
                                () => Lists.KingGenerals(Session.State.Player, 1, 1)) { OnClose = _ => p.OpenPalaceMenus() });
                            return;
                        case 5:   // 勢力地圖 0x42807A
                            p.Root.Sound.Play("ACCEPT");
                            p.ClosePalaceMenus();
                            InfoScreens.OpenPowerMap(p.G, ms, _ => p.OpenPalaceMenus());
                            return;
                        case 0:   // 自治施行 0x427893
                            if (Session.State.AutonomyUsed) return;
                            p.Root.Sound.Play("ACCEPT");
                            Domestic.Autonomy(Session.State.Player);   // 0x427701
                            Session.State.AutonomyUsed = true;
                            return;
                        case 1:   // 搜索 0x426508
                        case 2:   // 開發 0x4279EB
                            p.Root.Sound.Play("ACCEPT");
                            PalaceCommands.OpenDomestic(p.G, ms, Param == 2, p.ClosePalaceMenus, p.OpenPalaceMenus);
                            return;
                        case 3:   // 使用物品 0x4240CF
                            p.Root.Sound.Play("ACCEPT");
                            PalaceCommands.OpenItems(p.G, ms, p.ClosePalaceMenus, p.OpenPalaceMenus);
                            return;
                        case 6:   // 進度存檔 0x4288C3
                            p.Root.Sound.Play("ACCEPT");
                            p.ClosePalaceMenus();
                            ms.Open(new SaveMenus.SlotMenu(p.G, n => p.Root.Sound.Play(n), true) { OnClose = p.OpenPalaceMenus });
                            return;
                        case 7:   // 進度讀取 0x42893E
                            p.Root.Sound.Play("ACCEPT");
                            p.ClosePalaceMenus();
                            ms.Open(new SaveMenus.SlotMenu(p.G, n => p.Root.Sound.Play(n), false) { OnLoad = p.LoadSlot });
                            return;
                    }
                }
            }
        }
    }
}
