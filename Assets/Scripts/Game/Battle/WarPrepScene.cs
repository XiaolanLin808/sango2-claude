using System;
using Sango2.Data;
using Sango2.Game.Map;
using Sango2.Game.Model;
using Sango2.UI;

namespace Sango2.Game.Battle
{
    /// <summary>
    /// Game state 4, war preparation (descriptor 0x48CD68, handler 0x447F39; SPEC_WARPREP_SAVE_END §1.A, §4).
    /// A new instance is entered for the first duel and again after every duel; the war's state lives in <see cref="War"/>.
    /// </summary>
    public sealed class WarPrepScene : FixedStepScene
    {
        MainPanel _main; OrdersMenu _orders; SideBar _barP, _barE;
        FormationMenu _formation; RowMenu _row; StrategyMenu _strategy; ConfirmDialog _confirm;
        Capture _capture;
        bool _leaving;

        static Side P => War.P;
        static Side E => War.E;
        internal Gfx Gx => G;
        internal void Sound(string n) => Root.Sound.Play(n);

        protected override void OnEnter()
        {
            Gfx.PanelColour = 0x8F; Gfx.PanelMode = 3;
            G.LoadPanelTex("SHAPE\\MAP\\TEXTURE.TEX");
            War.Message = (g, t) => Messages.Show(0, g?.Face == null ? null : G.Shape(g.Face), t);
            War.MessagesBusy = Messages.Busy;
            _main = new MainPanel(this); _orders = new OrdersMenu(this);
            _barP = new SideBar(this, true); _barE = new SideBar(this, false);
            Menus.Open(_main); Menus.Open(_orders); Menus.Open(_barP); Menus.Open(_barE);
            Script.Natives.Ensure(Root.Data, Root.Sound.Play);
            War.Setup();
            if (War.Phase != 4) { _barE.Sync(); _barP.Sync(); }
            War.RunScript(0x36, 0);
            FadeIn();
            Root.Sound.PlayMusic(0x11);
        }

        protected override void LogicTick()
        {
            Script.Vm.Tick();   // 0x41F77F, then input (base), messages, menus
            Messages.Drain();
        }

        public override void Exit() { Script.Vm.KillAll(); base.Exit(); }

        protected override void Render()
        {
            G.Fb.Clear(0);
            _kits.Clear();
            Menus.Draw();
            // The side scroll bars slide off the panel into the margins and paint over it, so the margin kits go on last.
            foreach (var k in _kits) DrawKitAt(k.gen, k.left);
        }

        readonly System.Collections.Generic.List<(General gen, bool left)> _kits = new System.Collections.Generic.List<(General, bool)>();

        /// <summary>Main panel msg 8 (0x448159): the war-over phases.</summary>
        void PhaseTick()
        {
            if (War.Phase == 4 && !War.MessagesBusy())
            {
                if (P.Result == 1)
                {
                    War.CapturedPenalty(P);
                    Encounters.DecideCaptives(E, P, true);
                    War.Phase = 1;
                    return;
                }
                War.CapturedPenalty(E);
                if (!War.HasCaptured(E)) { War.Phase = 1; return; }
                _capture = _capture ?? new Capture(this);
                _capture.Start();
                _main.Flags &= ~4; _orders.Flags &= ~4; _barP.Flags &= ~4; _barE.Flags &= ~4;
                War.Phase = 8;
            }
            else if (War.Phase == 1 && !War.MessagesBusy() && !_leaving)
            {
                _leaving = true;
                FadeOutThen(() => Root.Switch(new MapScene()));
            }
        }

        void Duel()
        {
            War.StartDuel();
            FadeOutThen(() => Root.Switch(new BattleScene()));
        }

        static byte[] Fmt(byte[] f, params object[] a) => Big5Printf.Format(f, a);
        static byte[] B(string s) => System.Text.Encoding.ASCII.GetBytes(s);
        internal static readonly byte[] F3d = B("%3d"), Fd = B("%d"), Fs = B("%s"), F8s = B("%8s");

        void Txt(int x, int y, byte[] t, ushort c = Gfx.White, ushort s = Gfx.Grey, int font = 4) => G.Text(x, y, t, c, s, font);

        // ---- main panel 0x490870 --------------------------------------------------------------------------------

        sealed class MainPanel : Menu
        {
            readonly WarPrepScene _s;
            public MainPanel(WarPrepScene s) : base(0, 0, 640, 480)
            {
                _s = s;
                for (int i = 0; i < 5; i++) Add(new Row(s, 466, 84 + 78 * i, true, i));
                for (int i = 0; i < 5; i++) Add(new Row(s, 34, 84 + 78 * i, false, i));
                Add(new Info(s, 189, 8, false));
                Add(new Info(s, 347, 8, true));
            }

            public override void Handle(int msg, MenuSystem ms)
            {
                var g = _s.G;
                switch (msg)
                {
                    case Msg.Create: Flags |= 6; return;
                    case Msg.Tick: _s.PhaseTick(); return;
                    case Msg.CloseRequest: return;
                    case Msg.Draw:
                        g.DrawScaled("MENU\\WARPREP07", CurX, CurY, 0x20000, 0x20000);
                        g.Draw("MENU\\WARPREP01", CurX, CurY);
                        DrawSide(E, 0x40, 0x80, 0x91);
                        DrawSide(P, 0x1F1, 0x231, 0x242);
                        return;
                }
                base.Handle(msg, ms);
            }

            void DrawSide(Side side, int x, int tagX, int numX)
            {
                var s = _s; var m = War.MainGen(side);
                if (m?.King?.Ruler != null) s.Txt(x, 4, Fmt(ExeStrings.ArmyOf, m.King.Ruler.Name));
                if (m != null) s.Txt(x, 0x18, m.Name);
                var st = side.Strategist;
                side.Wise = War.CurrentWise(st);
                if (st != null)
                {
                    s.Txt(x, 0x2D, st.Name);
                    s.Txt(x, 0x41, War.WiseName(side.Wise));
                    if (War.WiseLevel(side.Wise) != 0) s.Txt(tagX, 0x41, War.LevelTag(side.Wise), 0x7E0, 0x400);
                }
                s.Txt(numX, 0x18, Fmt(F3d, War.CountAvail(side)));
                s.Txt(numX, 0x2D, Fmt(F3d, War.SoldiersAvail(side)));
            }
        }

        /// <summary>List rows 0x449780 (player) / 0x44960B (enemy), drawn by 0x4491E9.</summary>
        sealed class Row : MenuItem
        {
            readonly WarPrepScene _s; readonly bool _player; readonly int _k;
            public Row(WarPrepScene s, int x, int y, bool player, int k) : base(x, y, 140, 76) { _s = s; _player = player; _k = k; }

            Side Side => _player ? P : E;
            SideBar Bar => _player ? _s._barP : _s._barE;
            int Index => Bar.Top + _k;

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Draw: if (Index < Side.Count) Draw(Index, Index == Side.Cursor); return;
                    case Msg.Mouse:
                        if (ms.Event.RightClick && Contains(ms.Event.X, ms.Event.Y) && Index < Side.Count)
                        {
                            InfoScreens.Current = Side.Slots[Index].Gen;                 // 0x44960B / 0x449780
                            InfoScreens.OpenInfo(_s.G, ms, null);
                        }
                        break;
                    case Msg.Activate:
                        if (Index >= Side.Count) return;
                        if (!_player && (MapWorld.CheatFlags & 1) == 0) return;
                        Side.Cursor = Index;
                        Bar.Sync();
                        return;
                }
                base.Handle(msg, ms);
            }

            void Draw(int idx, bool selected)
            {
                var g = _s.G; var r = ScreenRect; int x = r.X, y = r.Y;
                var sl = Side.Slots[idx]; var gen = sl.Gen;
                var face = gen.Face == null ? null : g.Shape(gen.Face);
                var icon = War.ForceIndex(gen.UseForce);
                if (_player)
                {
                    g.Draw("MENU\\WARPREP04", x, y);
                    if (sl.State != 0) g.Level = 8;
                    g.DrawScaled(face, x + 0x4E, y + 2, 0x9EB8, 0x9DDD);
                    g.Level = 16;
                    if (icon >= 0) g.Draw($"MENU\\FORCE{icon + 1:00}", x + 0x39, y + 0x38);
                    _s.Txt(x + 8, y + 2, Fmt(F8s, gen.Name));
                    _s.Txt(x + 0x1F, y + 0x1B, Fmt(F3d, gen.HP));
                    _s.Txt(x + 0x1F, y + 0x2A, Fmt(F3d, gen.MP));
                    _s.Txt(x + 0x1F, y + 0x39, Fmt(F3d, gen.Infantry + gen.Cavalry));
                    if (selected && (_s.Menus.Frame & 4) != 0) g.Draw("MENU\\WarPrep05", x + 1, y + 1);
                }
                else
                {
                    g.Draw("MENU\\WARPREP03", x, y);
                    if (sl.State != 0) g.Level = 8;
                    g.DrawScaled(face, x + 0x3F, y + 2, unchecked((int)0xFFFF5EB9), 0x9DDD);
                    g.Level = 16;
                    if (icon >= 0) g.Draw($"MENU\\FORCE{icon + 1:00}", x + 0x43, y + 0x38);
                    _s.Txt(x + 0x44, y + 2, gen.Name);
                    _s.Txt(x + 0x54, y + 0x1B, Fmt(Fd, gen.HP));
                    _s.Txt(x + 0x54, y + 0x2A, Fmt(Fd, gen.MP));
                    _s.Txt(x + 0x54, y + 0x39, Fmt(Fd, gen.Infantry + gen.Cavalry));
                    if (selected && (_s.Menus.Frame & 4) != 0) g.Draw("MENU\\WarPrep06", x + 1, y + 1);
                }
            }
        }

        static readonly byte[] LblType = { 0xA7, 0x4C, 0xBA, 0xD8, 0x20 };      // 兵種 (Big5, generated)
        static readonly byte[] LblSkill = { 0xA5, 0xB2, 0xB1, 0xFE, 0xA7, 0xDE };         // 必殺技 (Big5, generated)

        /// <summary>Info panels 0x449FCD (enemy, also the 後選出陣 counter-pick) / 0x44A0B4 (player), drawn by 0x449900.</summary>
        sealed class Info : MenuItem
        {
            readonly WarPrepScene _s; readonly bool _player;
            public Info(WarPrepScene s, int x, int y, bool player) : base(x, y, 120, 120) { _s = s; _player = player; }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Draw: Draw(); return;
                    case Msg.Tick:
                        if (!_player && War.CounterPick()) _s._barE.Sync();
                        return;
                }
                base.Handle(msg, ms);
            }

            void Draw()
            {
                var side = _player ? P : E;
                var sl = War.CurSlot(side); if (sl == null) return;
                var gen = sl.Gen; var g = _s.G; var r = ScreenRect; int x = r.X, y = r.Y;
                var face = gen.Face == null ? null : g.Shape(gen.Face);
                if (_player) g.Draw(face, x + 2, y + 2);
                else g.DrawScaled(face, x + 0x65, y + 2, unchecked((int)0xFFFF0000), 0x10000);
                _s.Txt(x + 0xC, y + 0x7E, War.NameWide(gen.Name), font: 1);
                void Num(int bx, int by, int v) { var t = Fmt(Fd, v); _s.Txt(bx + (3 - t.Length) * 4, by, t); }
                Num(x + 0x16, y + 0x96, gen.Level);
                Num(x + 0x4A, y + 0x96, gen.Str);
                Num(x + 0x16, y + 0xAA, gen.Spirit);
                Num(x + 0x4A, y + 0xAA, gen.Int);
                var def = Fmt(Fd, side.Defense);
                var bonus = Fmt(Fd, War.TerrainBonus(gen.UseForce, Encounters.Battlefield));
                var form = sl.Array >= 0 && sl.Array < ExeStrings.Formations.Length ? ExeStrings.Formations[sl.Array] : Array.Empty<byte>();
                var row = sl.Row == 0 ? ExeStrings.RowBack : ExeStrings.RowFront;
                if (_player)
                {
                    _s.Txt(x, y + 0xCA, def); _s.Txt(x, y + 0xEC, bonus);
                    _s.Txt(x, y + 0x10C, form); _s.Txt(x, y + 0x12F, row);
                }
                else
                {
                    _s.Txt(x + 0x66 - def.Length * 8, y + 0xCA, def);
                    _s.Txt(x + 0x66 - bonus.Length * 8, y + 0xEC, bonus);
                    _s.Txt(x + 0x26, y + 0x10C, form); _s.Txt(x + 0x46, y + 0x12F, row);
                }
                _s.DrawKit(gen, !_player, x, y + 0x14C);
            }
        }

        /// <summary>Port addition: the selected general's troop type and learned special moves, in the side margin when the screen is wide enough, else under the info panel.</summary>
        void DrawKit(General gen, bool leftSide, int x, int y)
        {
            // Wide screens: the blurred margin beside the 640 panel (left for the left-hand army, right for the right-hand).
            bool margin = G.OriginX >= 130;
            if (margin) { _kits.Add((gen, leftSide)); return; }
            DrawKitAt(gen, leftSide, x, y);
        }

        void DrawKitAt(General gen, bool leftSide) => DrawKitAt(gen, leftSide, leftSide ? -146 : 648, 36);

        void DrawKitAt(General gen, bool leftSide, int x, int y)
        {
            bool margin = G.OriginX >= 130;
            var type = new System.Collections.Generic.List<byte>(LblType);
            type.AddRange(GenText.Force(gen.UseForce));
            type.AddRange(System.Text.Encoding.ASCII.GetBytes("  " + (gen.Infantry + gen.Cavalry)));   // troop amount
            Txt(x, y, type.ToArray());
            Txt(x, y + 0x12, LblSkill, 0xFFE0, Gfx.Grey);
            var names = new System.Collections.Generic.List<byte[]>();
            int widest = 0;
            for (int i = 0; i < gen.Skills.Length; i++)
            {
                if (gen.Skills[i] == 0) continue;
                var nm = Session.Db?.Magic[(sbyte)gen.Skills[i] & 0x7F]?.Name; if (nm == null) continue;
                names.Add(nm); widest = System.Math.Max(widest, G.Measure(nm, 4));
            }
            // One column in the margin (names must not run past the screen edge); under the 120-wide info panel two
            // columns only when the widest name fits half of it.
            int colW = widest + 8, cols = !margin && colW * 2 <= 120 ? 2 : 1;
            for (int n = 0; n < names.Count; n++)
                Txt(x + (n % cols) * colW, y + 0x26 + (n / cols) * 0x16, names[n]);
        }

        // ---- scroll bars 0x491000 (P) / 0x491060 (E) ------------------------------------------------------------

        sealed class SideBar : ListMenu
        {
            readonly WarPrepScene _s; readonly bool _player; readonly ListScrollBarItem _bar;
            public SideBar(WarPrepScene s, bool player) : base(player ? 616 : 5, 10, 19, 464)
            {
                _s = s; _player = player; VisibleRows = 5;
                _bar = Add(new ListScrollBarItem(s.G, 0, 0, 19, 464));
            }

            Side Side => _player ? P : E;

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create:
                        if (_player) CurX = Side.Count < 6 ? 0x280 : 0x268;
                        else CurX = Side.Count < 6 ? -100 : 5;
                        Flags |= 6;
                        Count = Side.Count; Top = 0; Sel = 0;
                        return;
                    case Msg.Draw: case Msg.Tick: return;
                    case Msg.Cancel: case Msg.CloseRequest: return;
                }
                base.Handle(msg, ms);
            }

            /// <summary>Message 0x800: bring the side's current general into view (pages of 5).</summary>
            public void Sync()
            {
                int cur = Side.Cursor; Count = Side.Count; Sel = cur;
                if (cur < Top || Top + 5 <= cur)
                {
                    Top = cur < 5 ? 0 : cur < 10 ? 5 : 10;
                    if (Count < Top + VisibleRows) Top = Count - VisibleRows;
                    if (Top < 0) Top = 0;
                }
                _bar.Resync();
            }
        }

        // ---- orders 0x4909E8 ------------------------------------------------------------------------------------

        static bool CanAct() { var s = War.CurSlot(P); return s != null && s.State == 0; }   // 0x448D0A

        sealed class OrdersMenu : Menu
        {
            readonly WarPrepScene _s;
            int _auto;
            public OrdersMenu(WarPrepScene s) : base(265, 337, 113, 118)
            {
                _s = s;
                var L = ExeStrings.WarOrders;
                var go = Add(new LabelItem(s.G, 16, 4, 80, 22, L[0], ms =>
                {
                    s.Sound("ACCEPT");
                    s.Duel();
                }));
                go.Enabled = CanAct;
                Add(new LabelItem(s.G, 16, 26, 80, 22, L[1], ms => { s.Sound("ACCEPT"); ms.Open(s._formation = s._formation ?? new FormationMenu(s)); })).Enabled = CanAct;
                Add(new LabelItem(s.G, 16, 48, 80, 22, L[2], ms => { s.Sound("ACCEPT"); ms.Open(s._row = s._row ?? new RowMenu(s)); })).Enabled = CanAct;
                Add(new LabelItem(s.G, 16, 70, 80, 22, L[3], ms => { s.Sound("ACCEPT"); ms.Open(s._strategy = s._strategy ?? new StrategyMenu(s)); }));
                Add(new LabelItem(s.G, 16, 92, 80, 22, L[4], ms =>
                {
                    s.Sound("ACCEPT");
                    var d = s._confirm = s._confirm ?? new ConfirmDialog(s.G, s.Sound);
                    d.OnYes = War.Retreat;
                    ms.Open(d);
                    d.MoveTo(0x18B, 0x18B);
                }));
            }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create: Flags |= 6; _auto = 120; return;
                    case Msg.Draw: return;
                    case Msg.CloseRequest: return;
                    case Msg.Tick:
                        // 出戰 auto-click under debug flag 0x100 (auto battle).
                        if ((MapWorld.CheatFlags & 0x100) != 0 && War.Phase != 1 && --_auto < 1 && CanAct()) { _auto = 120; Items[0].Handle(Msg.Activate, ms); }
                        return;
                }
                base.Handle(msg, ms);
            }
        }

        // ---- sub-menus 0x490C40 / 0x490F30 / 0x490E60 -------------------------------------------------------------

        abstract class SubMenu : Menu
        {
            protected readonly WarPrepScene S;
            protected SubMenu(WarPrepScene s, int x, int y, int w, int h) : base(x, y, w, h) { S = s; }
            protected abstract void DrawFrame();
            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create: Flags |= 0x16; SlideIn(400, 0, -0x3C, 0); return;
                    case Msg.Tick: Animate(ms); return;
                    case Msg.Draw: DrawFrame(); return;
                    case Msg.CloseRequest:
                        if ((Flags & 8) == 0) { Flags |= 8; SlideOut(4, 0, 0x28, 0, 0xF); }
                        return;
                }
                base.Handle(msg, ms);
            }
        }

        sealed class FormationMenu : SubMenu
        {
            public FormationMenu(WarPrepScene s) : base(s, 395, 160, 182, 300) { for (int i = 0; i < 9; i++) Add(new Item(s, i)); }
            protected override void DrawFrame()
            {
                var g = S.G;
                g.Panel(CurX + 4, CurY + 4, 0x77, 0x1E); g.Panel(CurX + 4, CurY + 0x2C, 0x77, 0xF2);
                g.Draw("MENU\\D0_C", CurX, CurY);
            }

            /// <summary>Item 0x44A26F.</summary>
            sealed class Item : MenuItem
            {
                readonly WarPrepScene _s; readonly int _i;
                public Item(WarPrepScene s, int i) : base(8, 50 + 26 * i, 150, 26) { _s = s; _i = i; }
                public override void Handle(int msg, MenuSystem ms)
                {
                    var sl = War.CurSlot(P); var gen = sl?.Gen; uint bit = 1u << _i;
                    switch (msg)
                    {
                        case Msg.Create: return;
                        case Msg.Draw:
                        {
                            if (gen == null) return;
                            var r = ScreenRect; var name = ExeStrings.Formations[_i];
                            if ((gen.BattleArrays & bit) == 0) _s.Txt(r.X + 0x18, r.Y + 2, name, Gfx.Grey, 0x2104, 1);
                            else if (IsSelected && ms.Current == Parent) _s.Txt(r.X + 0x18, r.Y + 2, name, Gfx.Highlight, Gfx.HighlightShadow, 1);
                            else _s.Txt(r.X + 0x18, r.Y + 2, name, Gfx.White, Gfx.Grey, 1);
                            if ((gen.BattleArray & bit) != 0) _s.G.Draw("MENU\\D3_1D", r.X + 8, r.Y - 2);
                            return;
                        }
                        case Msg.Activate:
                            if (gen == null || (gen.BattleArrays & bit) == 0) return;
                            gen.BattleArray = (short)bit;
                            sl.Array = _i;
                            ms.Broadcast(Parent, Msg.CloseRequest);
                            return;
                    }
                    base.Handle(msg, ms);
                }
            }
        }

        sealed class RowMenu : SubMenu
        {
            public RowMenu(WarPrepScene s) : base(s, 395, 360, 64, 68)
            {
                for (int k = 0; k < 2; k++)
                {
                    int v = k == 0 ? 1 : 0;
                    Add(new LabelItem(s.G, 12, 11 + 30 * k, 150, 30, v == 0 ? ExeStrings.RowBack : ExeStrings.RowFront, ms =>
                    {
                        var sl = War.CurSlot(P); if (sl != null) sl.Row = v;
                        ms.Broadcast(this, Msg.CloseRequest);
                    }));
                }
            }
            protected override void DrawFrame()
            {
                S.G.Panel(CurX + 4, CurY + 4, 0x38, 0x3C);
                S.G.Draw("MENU\\D0_B", CurX, CurY);
            }
        }

        sealed class StrategyMenu : SubMenu
        {
            public StrategyMenu(WarPrepScene s) : base(s, 395, 190, 182, 300) { for (int i = 0; i < 8; i++) Add(new Item(s, i)); }
            protected override void DrawFrame()
            {
                var g = S.G;
                g.Panel(CurX + 4, CurY + 4, 0x91, 0x1E); g.Panel(CurX + 4, CurY + 0x2C, 0x91, 0xD6);
                g.Draw("MENU\\D0_D", CurX, CurY);
            }

            /// <summary>Item 0x44A800.</summary>
            sealed class Item : MenuItem
            {
                readonly WarPrepScene _s; readonly int _i;
                public Item(WarPrepScene s, int i) : base(8, 50 + 26 * i, 150, 26) { _s = s; _i = i; }
                public override void Handle(int msg, MenuSystem ms)
                {
                    var st = P.Strategist;
                    switch (msg)
                    {
                        case Msg.Create: return;
                        case Msg.Draw:
                        {
                            if (st == null || st.WiseSkills[_i] == 0) return;
                            int id = st.WiseSkills[_i]; var r = ScreenRect;
                            bool hi = IsSelected && ms.Current == Parent;
                            _s.Txt(r.X + 0x18, r.Y + 2, War.WiseName(id), hi ? Gfx.Highlight : Gfx.White, hi ? Gfx.HighlightShadow : Gfx.Grey, 1);
                            if (War.WiseLevel(id) != 0)
                                _s.Txt(r.X + 0x68, r.Y + 2, War.LevelTag(id), hi ? Gfx.Highlight : (ushort)0x7E0, hi ? Gfx.HighlightShadow : (ushort)0x400, 1);
                            if ((st.WiseIndex & 0xFF) == _i) _s.G.Draw("MENU\\D3_1D", r.X + 8, r.Y - 2);
                            return;
                        }
                        case Msg.Activate:
                            if (st == null || st.WiseSkills[_i] == 0) return;
                            st.WiseIndex = (byte)_i;
                            ms.Broadcast(Parent, Msg.CloseRequest);
                            return;
                    }
                    base.Handle(msg, ms);
                }
            }
        }

        // ---- capture UI (0x44E8FD; menus 0x491C70, 0x491CD0, 0x491D30) -------------------------------------------

        sealed class Capture
        {
            readonly WarPrepScene _s;
            readonly Background _bg; readonly Actions _act; readonly InfoPanel _info;
            int _lock;              // 0x4A66EC
            bool _firstPrompt;      // 0x4A809C
            General _captive;       // 0x4A80A4
            int _slot = -1;         // 0x4A8090
            bool _success;          // 0x4A8094
            General _speaker;       // 0x4A80A0
            ConfirmDialog _confirm;

            static Side Cs => E;    // 0x4A8098

            public Capture(WarPrepScene s) { _s = s; _bg = new Background(this); _act = new Actions(this); _info = new InfoPanel(this); }

            public void Start()
            {
                if (!War.HasCaptured(E)) return;
                _s.Root.Sound.PlayMusic(3);
                _lock = 0; _firstPrompt = true;
                Gfx.PanelMode = 2;
                _s.G.LoadPanelTex("SHAPE\\POLICY\\YIELD.TEX");
                _captive = null;
                _speaker = War.MainGen(P);
                var ms = _s.Menus;
                ms.Open(_bg); ms.Open(_act); ms.Open(_info);
                Next();
            }

            /// <summary>0x44E820.</summary>
            void Next()
            {
                int i = Cs.Slots.FindIndex(e => e.State == 3);
                if (i < 0) { _slot = -1; return; }
                _slot = i; _captive = Cs.Slots[i].Gen;
                _captive.Tire = (short)Math.Max(0, Math.Min(100, (int)_captive.Tire));
                _captive.Spirit = (short)Math.Max(0, Math.Min(100, (int)_captive.Spirit));
                _captive.Loyalty = (short)Math.Max(0, Math.Min(100, (int)_captive.Loyalty));
                _success = StrategicAi.Yields(Session.State.Player, _captive);
                if (_firstPrompt) { _firstPrompt = false; War.Message(_speaker, ExeStrings.CaptureAsk); }
            }

            // Scripts 0x48 / 0x46 / 0x47 (YieldGeneral / KillGeneral / FreeGeneral) play the dialogue, then finish
            // through builtins 0x420B12 / 0x420AFE / 0x420B08. G[7] = player ruler, G[8] = captive.
            void RunCaptive(int id, int arg, Action done)
            {
                _lock = 0x1000;                                                    // 0x44E9A4
                Script.Vm.G[7] = Script.Val.Ref(Session.State.Player?.Ruler);
                Script.Vm.G[8] = Script.Val.Ref(_captive);
                Script.Natives.CaptiveYield = Script.Natives.CaptiveKill = Script.Natives.CaptiveFree = done;
                if (!Script.Vm.Run(0, id, arg)) done();
            }

            void Persuade() => RunCaptive(0x48, _success ? 1 : 0, () =>             // 0x44EC10 → 0x44EBE2
            {
                if (_success) { Cs.Slots[_slot].State = 6; Next(); }
                _lock = 6;
            });

            void Behead() => RunCaptive(0x46, 0, () => { Cs.Slots[_slot].State = 5; Next(); _lock = 6; });    // 0x44ECE7 → 0x44ECC2
            void Release() => RunCaptive(0x47, 0, () => { Cs.Slots[_slot].State = 2; Next(); _lock = 6; });   // 0x44EDD9 → 0x44EDB4

            void Confirm(MenuSystem ms, Action yes)
            {
                var d = _confirm = _confirm ?? new ConfirmDialog(_s.G, _s.Sound);
                d.OnYes = yes;
                ms.Open(d);
                d.MoveTo(0xAA, 0xB0);
            }

            sealed class Background : Menu
            {
                readonly Capture _c;
                public Background(Capture c) : base(0, 0, 0, 0) { _c = c; }
                public override void Handle(int msg, MenuSystem ms)
                {
                    if (msg == Msg.Draw) { _c._s.G.Draw("POLICY\\YIELD", CurX, CurY); return; }
                    if (msg == Msg.Cancel || msg == Msg.CloseRequest) return;
                    base.Handle(msg, ms);
                }
            }

            sealed class Actions : Menu
            {
                readonly Capture _c;
                public Actions(Capture c) : base(147, 24, 112, 138)
                {
                    _c = c; var g = c._s.G; var L = ExeStrings.Capture;
                    Add(new LabelItem(g, 15, 52, 100, 22, L[0], ms => { if (c._lock < 1) c.Persuade(); }));
                    Add(new LabelItem(g, 15, 76, 100, 22, L[1], ms => { if (c._lock < 1) c.Confirm(ms, c.Behead); }));
                    Add(new LabelItem(g, 15, 100, 100, 22, L[2], ms => { if (c._lock < 1) c.Confirm(ms, c.Release); }));
                }

                public override void Handle(int msg, MenuSystem ms)
                {
                    var g = _c._s.G;
                    switch (msg)
                    {
                        case Msg.Create: Flags |= 0x16; SlideIn(-400, 0, 0x3C, 0); return;
                        case Msg.Tick:
                            _c._lock--;
                            Animate(ms);
                            if (!War.HasCaptured(Cs)) { ms.Broadcast(this, Msg.CloseRequest); ms.Broadcast(_c._info, Msg.CloseRequest); }
                            return;
                        case Msg.Draw:
                            g.Panel(CurX + 4, CurY + 4, 0x68, 0x1E); g.Panel(CurX + 4, CurY + 0x2C, 0x68, 0x5A);
                            g.Draw("MENU\\D8_A", CurX, CurY);
                            return;
                        case Msg.Closed: War.Phase = 1; return;   // 0x44801F
                        case Msg.CloseRequest:
                            if ((Flags & 8) == 0) { Flags |= 8; SlideOut(-4, 0, -0x28, 0, 0xF); }
                            return;
                        case Msg.Cancel: return;
                    }
                    base.Handle(msg, ms);
                }
            }

            /// <summary>0x491D30 (handler 0x44EEA6): the captive's details.</summary>
            sealed class InfoPanel : Menu
            {
                readonly Capture _c;
                public InfoPanel(Capture c) : base(266, 24, 226, 432) { _c = c; }
                public override void Handle(int msg, MenuSystem ms)
                {
                    switch (msg)
                    {
                        case Msg.Create: Flags |= 2; SlideIn(400, 0, -0x3C, 0); return;
                        case Msg.Tick: Animate(ms); return;
                        case Msg.Draw: Draw(); return;
                        case Msg.SlideBack: SlideIn(400, 0, -0x3C, 0); return;
                        case Msg.SlideAway: SlideOut(4, 0, 0x28, 0, 0xF); return;
                        case Msg.CloseRequest:
                            if ((Flags & 8) == 0) { Flags |= 8; SlideOut(4, 0, 0x28, 0, 0xF); }
                            return;
                        case Msg.Cancel: return;
                    }
                    base.Handle(msg, ms);
                }

                void Draw()
                {
                    var c = _c._captive; if (c == null) return;
                    var s = _c._s; var g = s.G; int x = CurX, y = CurY;
                    g.Panel(x + 4, y + 4, 0xDA, 0x1A8);
                    g.Draw("MENU\\D8_B", x, y);
                    if (c.Face != null) g.Draw(c.Face, x + 0xB, y + 9);
                    void T(int dy, byte[] f, params object[] a) => s.Txt(x + 0xE, y + dy, Fmt(f, a), font: 1);
                    var I = ExeStrings.CaptureInfo;
                    T(0x8C, Fs, c.Name);
                    if (Rules.IsRuler(c)) T(0xA4, I[0]); else T(0xA4, I[1], c.Loyalty);
                    T(0xBC, I[2], c.Level);
                    T(0xD4, I[3], c.Str);
                    T(0xEC, I[4], c.Int);
                    T(0x104, I[5], c.Spirit);
                    T(0x11C, I[6], c.Tire);
                    T(0x134, I[7], ItemName(c.Weapon));
                    T(0x14C, I[8], ItemName(c.Horse));
                    if (c.Thing == 0) T(0x164, I[10]); else T(0x164, I[9], ItemName(c.Thing));
                    T(0x17C, I[11], c.Wins);
                    T(0x194, I[12], c.Losses);
                }

                static byte[] ItemName(int id) => Session.Db?.Item(id < 0 || id >= 0x80 ? 0 : id)?.Name ?? Array.Empty<byte>();   // 0x4086D1
            }
        }
    }
}
