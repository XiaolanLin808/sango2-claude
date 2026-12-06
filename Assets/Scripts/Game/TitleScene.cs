using Sango2.UI;

namespace Sango2.Game
{
    /// <summary>
    /// Game state 0, the title (handler 0x437DE7). Sub-states (table 0x48E058):
    ///   0 company logo (0x437BF0): MENU\COMPANY for 180 ticks, then fade;
    ///   1 intro movie (0x437C78): MOVIE\START is a CD video, not in the PAK, so it is skipped;
    ///   2 main menu (0x437CE6): MENU\TITLEBG with four buttons; 1800 idle ticks loop back to the logo.
    /// </summary>
    public sealed partial class TitleScene : FixedStepScene
    {
        int _sub, _timer;
        MainMenu _main;
        ScenarioMenu _scenario;
        /// <summary>Title background (0x437CD9 sets DAT_004A6628; the state draws it behind the menus).</summary>
        internal string Bg;

        protected override void OnEnter()
        {
            Gfx.PanelColour = 0x8F; Gfx.PanelMode = 1;      // 0x437DE7 msg 1
            Settings.Load(); Settings.Apply(Root.Sound);   // registry 0x42FDEA
            Root.Sound.Play("SILENCE");
            Root.Sound.StopMusic();
            _main = new MainMenu(this);
            _scenario = new ScenarioMenu(this);
            _sub = 0; _timer = 0; Bg = null;
            FadeIn();
        }

        protected override void LogicTick()
        {
            _timer++;
            switch (_sub)
            {
                case 0:
                    if (_timer > 180) { _sub = -1; FadeOutThen(() => StartMenu()); }
                    break;
                case 2:
                    Model.Rng.Next();   // 0x437CE6: the title stirs the generator every tick
                    if (Menus.Current == _main)
                    {
                        if (_main.Selected != _lastSel) { _timer = 0; _lastSel = _main.Selected; }
                        if (_timer > 1800) { _sub = -1; FadeOutThen(() => { Menus.CloseAll(); _sub = 0; _timer = 0; }); }
                    }
                    else _timer = 0;
                    break;
            }
        }

        int _lastSel = -1;

        internal void LoadSlot(int slot) => FadeOutThen(() =>
        {
            if (SaveMenus.LoadInto(Root.Data, slot)) Root.Switch(new PalaceScene());
            else { Menus.CloseAll(); StartMenu(); }
        });

        void StartMenu()
        {
            // Sub-state 1 would play MOVIE\START here.
            _sub = 2; _timer = 0;
            Root.Sound.PlayMusic(4);
            Menus.Open(_main);
        }

        protected override void Render()
        {
            if (_sub == 0 || (_sub == -1 && !Menus.Any))
            {
                G.Background("MENU\\COMPANY");
                return;
            }
            if (!Menus.Any) { G.Fb.Clear(0); return; }
            // The background chosen during the previous draw pass (menus set it in their draw handlers).
            if (Bg != null) G.Background(Bg); else G.Fb.Clear(0);
            Menus.Draw();
        }

        /// <summary>Main menu (descriptor 0x4899F8, handler 0x41E1EC).</summary>
        sealed class MainMenu : Menu
        {
            readonly TitleScene _t;
            public bool HideItems;   // DAT_004a6494: items are not drawn during transitions

            public MainMenu(TitleScene t) : base(0, 0, 640, 480)
            {
                _t = t;
                Add(new MainButton(0xB3, 0xB4, 0x7D, 0x1C, 1));
                Add(new MainButton(0x15C, 0xB6, 0x7D, 0x1C, 2));
                Add(new MainButton(0xB2, 0xD3, 0x80, 0x1D, 3));
                Add(new MainButton(0x159, 0xD2, 0x80, 0x1E, 4));
                if (Platform.SaveBackup.Available) Add(new BackupButton(0xF5, 0xFC, 0x96, 0x1C));
                InitialSelected = 0;
            }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create: HideItems = false; Flags |= 2; return;
                    case Msg.Draw:
                        _t.Bg = "MENU\\TITLEBG";
                        _t.G.Text(600, 0x1D0, "V1.05", Gfx.White, Gfx.Grey, 4);
                        return;
                    case Msg.CloseRequest: Flags |= 8; return;     // the title menu is never closed by Esc
                    case Msg.Cancel: return;
                }
                base.Handle(msg, ms);
            }

            internal TitleScene Title => _t;
        }

        /// <summary>
        /// 备份文件夹 (port only, iOS): picks the Files folder that every save is also copied into, so the saves survive
        /// deleting the app. The label shows whether it is on; tapping it again picks another folder.
        /// </summary>
        sealed class BackupButton : MenuItem
        {
            public BackupButton(int x, int y, int w, int h) : base(x, y, w, h) { }

            public override void Handle(int msg, MenuSystem ms)
            {
                var menu = (MainMenu)Parent;
                var t = menu.Title;
                switch (msg)
                {
                    case Msg.Create: Platform.SaveBackup.Refresh(); return;
                    case Msg.Tick: Platform.SaveBackup.PollPicked(SaveMenus.Dir); return;
                    case Msg.Draw:
                    {
                        if (menu.HideItems) return;
                        var r = ScreenRect;
                        bool hi = Contains(ms.Event.X, ms.Event.Y);
                        t.G.Dim(r.X, r.Y, r.W, r.H);
                        int s = Platform.SaveBackup.Status;
                        string label = s == 1 ? "备份：已开启" : s == 2 ? "备份：文件夹不可用" : "设置备份文件夹";
                        var c = s == 2 ? new UnityEngine.Color32(255, 170, 120, 255) : hi ? new UnityEngine.Color32(150, 255, 255, 255) : new UnityEngine.Color32(255, 255, 255, 255);
                        if (!t.Root.Display.QueueText(label, t.G.OriginX + r.X + 12, r.Y + 3, 18, c))
                            t.G.Text(r.X + 12, r.Y + 8, "Backup", Gfx.White, Gfx.Grey);
                        return;
                    }
                    case Msg.Activate:
                        t.Root.Sound.Play("ACCEPT");
                        Platform.SaveBackup.Pick();
                        return;
                }
                base.Handle(msg, ms);
            }
        }

        /// <summary>Main menu buttons (0x41E2E9 / 0x41E42E / 0x41E4F3 / 0x41EE5E): MENU\MAIN0nA, B when highlighted.</summary>
        sealed class MainButton : MenuItem
        {
            public MainButton(int x, int y, int w, int h, int n) : base(x, y, w, h, n) { }

            public override void Handle(int msg, MenuSystem ms)
            {
                var menu = (MainMenu)Parent;
                var t = menu.Title;
                switch (msg)
                {
                    case Msg.Draw:
                    {
                        if (menu.HideItems) return;
                        // Current menu: highlight follows the pointer; otherwise the remembered selection (0x41E07C / 0x41DFB8).
                        bool hi = ms.Current == menu ? Contains(ms.Event.X, ms.Event.Y) || IsSelected : IsSelected;
                        var r = ScreenRect;
                        t.G.Draw($"MENU\\MAIN{Param:00}{(hi ? "B" : "A")}", r.X, r.Y);
                        return;
                    }
                    case Msg.Activate:
                        t.Root.Sound.Play("ACCEPT");
                        switch (Param)
                        {
                            case 1:   // new game → scenario select (0x48E1C0), CD track 3; the title menu stays stacked below
                                t.FadeOutThen(() =>
                                {
                                    t.Root.Sound.PlayMusic(3);
                                    ms.Broadcast(menu, Msg.CloseRequest);
                                    ms.Open(t._scenario);
                                    menu.HideItems = true;
                                });
                                return;
                            case 2:   // load game 0x41E42E: fade, hide the title items, open 0x48AF38
                                t.FadeOutThen(() =>
                                {
                                    menu.HideItems = true;
                                    var m = new SaveMenus.SlotMenu(t.G, n => t.Root.Sound.Play(n), false, true, true) { OnLoad = t.LoadSlot };
                                    m.OnCancel = () => t.FadeOutThen(() =>   // 0x80000: back to the title menu, music 4
                                    {
                                        ms.Close(m); menu.HideItems = false; t.Root.Sound.PlayMusic(4);
                                    });
                                    ms.Open(m);
                                });
                                return;
                            case 3:   // settings (0x489B38)
                                ms.Open(new SettingsMenu(t));
                                return;
                            case 4:   // quit (0x430621); iOS apps do not quit themselves
#if !UNITY_IOS
                                UnityEngine.Application.Quit();
#endif
                                return;
                        }
                        return;
                }
                base.Handle(msg, ms);
            }
        }

        /// <summary>
        /// Scenario select (descriptor 0x48E1C0 at 233,92 174×226, handler 0x437FC0): slides in from the right,
        /// MENU\TITLEBG2 behind, MENU\C3_A frame, five scenario names (strings 0x48E068).
        /// </summary>
        sealed class ScenarioMenu : Menu
        {
            readonly TitleScene _t;

            // Big5: 黃 巾 之 亂 / 討 伐 董 卓 / 群 雄 割 據 / 赤 壁 之 戰 / 三 國 鼎 立
            internal static readonly byte[][] Names =
            {
                new byte[] { 0xB6, 0xC0, 0x20, 0xA4, 0x79, 0x20, 0xA4, 0xA7, 0x20, 0xB6, 0xC3 },
                new byte[] { 0xB0, 0x51, 0x20, 0xA5, 0xEF, 0x20, 0xB8, 0xB3, 0x20, 0xA8, 0xF4 },
                new byte[] { 0xB8, 0x73, 0x20, 0xB6, 0xAF, 0x20, 0xB3, 0xCE, 0x20, 0xBE, 0xDA },
                new byte[] { 0xA8, 0xAA, 0x20, 0xBE, 0xC0, 0x20, 0xA4, 0xA7, 0x20, 0xBE, 0xD4 },
                new byte[] { 0xA4, 0x54, 0x20, 0xB0, 0xEA, 0x20, 0xB9, 0xA9, 0x20, 0xA5, 0xDF },
            };

            internal TitleScene Title => _t;

            public ScenarioMenu(TitleScene t) : base(233, 92, 174, 226)
            {
                _t = t;
                for (int i = 0; i < 5; i++) Add(new ScenarioItem(0x21, 0x38 + i * 0x24, 0x78, 0x1E, i));
            }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create: Flags |= 0x12; SlideIn(400, 0, -0x3C, 0); return;
                    case Msg.Tick: _t._main.HideItems = true; Animate(ms); return;
                    case Msg.CloseRequest: CloseWithSlide(4, 0, 0x28, 0); return;
                    case Msg.Draw:
                        _t.Bg = "MENU\\TITLEBG2";
                        _t.G.Panel(CurX + 0x1C, CurY + 4, 0x78, 0x20);
                        _t.G.Panel(CurX + 4, CurY + 0x30, 0xA6, 0xAE);
                        _t.G.Draw("MENU\\C3_A", CurX, CurY);
                        return;
                    case Msg.Cancel:
                        // Back to the title menu (0x437FC0 msg 0x80000).
                        _t.FadeOutThen(() => { ms.Close(this); _t._main.HideItems = false; _t.Root.Sound.PlayMusic(4); });
                        return;
                }
                base.Handle(msg, ms);
            }
        }

        /// <summary>Scenario name button (0x437EDA): white/grey, highlighted 0xF904/0x8082; selects TIMESn.INI.</summary>
        sealed class ScenarioItem : MenuItem
        {
            public ScenarioItem(int x, int y, int w, int h, int n) : base(x, y, w, h, n) { }

            public override void Handle(int msg, MenuSystem ms)
            {
                var t = ((ScenarioMenu)Parent).Title;
                switch (msg)
                {
                    case Msg.Draw:
                    {
                        var r = ScreenRect;
                        bool hi = IsSelected;
                        t.G.Text(r.X, r.Y, ScenarioMenu.Names[Param], hi ? Gfx.Highlight : Gfx.White, hi ? Gfx.HighlightShadow : Gfx.Grey);
                        return;
                    }
                    case Msg.Activate:
                        // 0x437EDA: close the scenario menu (it slides out), load TIMESn.INI, open the three ruler-select menus.
                        t.Root.Sound.Play("ACCEPT");
                        ms.Broadcast(Parent, Msg.CloseRequest);
                        Session.LoadScenario(t.Root.Data, Param + 1);
                        t.OpenKingSelect(ms);
                        return;
                }
                base.Handle(msg, ms);
            }
        }

    }
}
