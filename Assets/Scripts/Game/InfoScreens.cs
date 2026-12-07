using System;
using System.Collections.Generic;
using Sango2.Data;
using Sango2.Game.Map;
using Sango2.Game.Model;
using Sango2.UI;

namespace Sango2.Game
{
    /// <summary>
    /// Info screens (SPEC_COMMANDS part E): the general lists 0x48A668 / 0x4875B8 / 0x488850 (handler 0x425D1D), the
    /// general info screen 0x48A888 (0x428FEF, eight sliding panels, prev/next) and the power map's three menus
    /// 0x48AD10 / 0x48ADE0 / 0x48AE40.
    /// </summary>
    public static class InfoScreens
    {
        /// <summary>0x4C2E98: the general the info screen shows.</summary>
        public static General Current;
        /// <summary>0x4A64C0: 1 while the info screen is open.</summary>
        public static bool InfoOpen;
        /// <summary>0x4BD5AC: the king selected in the power map.</summary>
        public static King MapKing;

        const ushort CW = Gfx.White, CWS = Gfx.Grey, CG = Gfx.Grey, CGS = 0x2104;

        static byte[] Trim(byte[] b)
        {
            if (b == null) return Array.Empty<byte>();
            int n = Array.IndexOf(b, (byte)0); if (n < 0) return b;
            var r = new byte[n]; Array.Copy(b, r, n); return r;
        }

        static byte[] F(string fmtHex, params object[] a) => Big5Printf.Format(Hex(fmtHex), a);
        static byte[] Hex(string s)
        {
            var parts = s.Split(' ');
            var r = new byte[parts.Length];
            for (int i = 0; i < parts.Length; i++) r[i] = Convert.ToByte(parts[i], 16);
            return r;
        }

        // Page A formats 0x48B53C..0x48B5E0.
        static readonly byte[] FRecord = Hex("BE D4 C1 5A 20 20 20 25 64 B3 D3 20 25 64 B1 D1");     // 戰績   %d勝 %d敗
        static readonly byte[] FRuler = Hex("A7 67 A5 44 20 20 20 25 73");                          // 君主   %s
        static readonly byte[] FLevel = Hex("B5 A5 AF C5 20 20 20 25 64");                          // 等級   %d
        static readonly byte[] FLoyalNone = Hex("A9 BE B8 DB AB D7 20 2D 2D 2D");                   // 忠誠度 ---
        static readonly byte[] FLoyal = Hex("A9 BE B8 DB AB D7 20 25 64");                          // 忠誠度 %d
        static readonly byte[] FTire = Hex("AF 68 B3 D2 AB D7 20 25 64");                           // 疲勞度 %d
        static readonly byte[] FStr = Hex("AA 5A A4 4F 20 20 20 25 64");                            // 武力   %d
        static readonly byte[] FInt = Hex("B4 BC A4 4F 20 20 20 25 64");                            // 智力   %d
        static readonly byte[] FSpirit = Hex("A4 68 AE F0 20 20 20 25 64");                         // 士氣   %d
        static readonly byte[] FExp = Hex("B8 67 C5 E7 AD C8 20 25 64 2F 25 64");                   // 經驗值 %d/%d
        static readonly byte[] FHp = Hex("C5 E9 A4 4F 20 20 20 25 64 2F 25 64");                    // 體力   %d/%d
        static readonly byte[] FMp = Hex("A7 DE A4 4F 20 20 20 25 64 2F 25 64");                    // 技力   %d/%d
        static readonly byte[] FSol = Hex("B1 61 A7 4C BC C6 20 25 64 2F 25 64");                   // 帶兵數 %d/%d
        // Power map summary 0x4285B2.
        static readonly byte[] FCities = Hex("AB B0 BC C6 20 20 20 25 64");                         // 城數   %d
        static readonly byte[] FPasses = Hex("C3 F6 A5 64 BC C6 20 25 64");                         // 關卡數 %d
        static readonly byte[] FGens = Hex("AA 5A B1 4E BC C6 20 25 64");                           // 武將數 %d
        static readonly byte[] FTotal = Hex("C1 60 A7 4C BC C6 20 25 64");                          // 總兵數 %d
        static readonly byte[] FPop = Hex("A4 48 A4 66 20 25 64 A4 48");                            // 人口 %d人
        static readonly byte[] FMoney = Hex("AA F7 BF FA 20 25 64");                                // 金錢 %d
        static readonly byte[][] WiseLvl = { Array.Empty<byte>(), Hex("AA EC"), Hex("A4 A4"), Hex("B0 AA") };   // 0x486988.. 初 中 高

        static readonly byte[] LblType = { 0xA7, 0x4C, 0xBA, 0xD8, 0x20, 0x20, 0x20 };   // 兵種 (Big5, generated)
        static readonly byte[] LblSkill = { 0xA5, 0xB2, 0xB1, 0xFE, 0xA7, 0xDE };                  // 必殺技 (Big5, generated)

        static readonly byte[] FSkill = { 0x25, 0x2D, 0x31, 0x30, 0x73, 0x25, 0x64 };   // "%-10s%d"

        // ---- general list (0x425D1D) --------------------------------------------------------------------------

        /// <summary>
        /// A general list menu at (2,2) 140×333 with the shared items 0x48A5F8. A pick opens the info screen and
        /// slides the list away; the list slides back when the info screen closes.
        /// </summary>
        public sealed class GeneralList : ListMenu
        {
            readonly Gfx _g;
            readonly Func<List<General>> _build;
            readonly Action<string> _sound;
            readonly string _shape;
            public Action<MenuSystem> OnClose;      // after the close slide starts (0x4238D9 / 0x40E546 / ...)
            public Action<MenuSystem> OnCancel;     // msg 0x80000 before the close (army list 0x40E5AA)
            public List<General> Gens = new List<General>();

            public GeneralList(Gfx g, Action<string> sound, Func<List<General>> build, string shape = "MENU\\D1_2A") : base(2, 2, 140, 333)
            {
                _g = g; _sound = sound; _build = build; _shape = shape;
                Add(new ListRowsItem(g, 0x11, 0x38, 0x50, 0x118, false));
                Add(new ListScrollBarItem(g, 0x76, 0x2A, 0x12, 0x11F) { Flags = 1 });
                Add(new PreviewTap(0x92, 4, PreviewW, PreviewH));
            }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create:
                        Flags |= 2;
                        Gens = _build();
                        Labels = new byte[Gens.Count][];
                        for (int i = 0; i < Gens.Count; i++) Labels[i] = Trim(Gens[i].Name);
                        Count = Gens.Count; Top = 0; VisibleRows = 10; RowHeight = 0x1A; Sel = 0;
                        SlideIn(-150, 0, 40, 0);
                        return;
                    case Msg.Draw:
                        _g.Panel(CurX + 4, CurY + 4, 0x84, 0x145);
                        _g.Draw(_shape, CurX, CurY);
                        if (HasSelection && Sel < Gens.Count && (Flags & 8) == 0) DrawPreview(Gens[Sel], CurX + 0x92, CurY + 4);
                        return;
                    case Msg.Activate:
                        return;   // port: choosing a name only shows the preview; tapping the preview opens the full screen
                    case Msg.Tick: Animate(ms); return;
                    case Msg.CloseRequest:
                        if ((Flags & 8) != 0) return;
                        CloseWithSlide(-4, 0, -40, 0, 15);
                        OnClose?.Invoke(ms);
                        return;
                    case Msg.Cancel:
                        OnCancel?.Invoke(ms);
                        break;
                    case Msg.SlideBack: SlideIn(-150, 0, 40, 0); return;
                    case Msg.SlideAway: SlideOut(-4, 0, -40, 0, 30); return;
                    case Msg.Resumed: ms.Broadcast(this, Msg.SlideBack); return;
                }
                base.Handle(msg, ms);
            }

            public void OpenFull(MenuSystem ms)
            {
                if (!HasSelection || Sel >= Gens.Count) return;
                _sound("ACCEPT");
                Current = Gens[Sel];
                ms.Broadcast(this, Msg.SlideAway);
                OpenInfo(_g, ms, this);
            }

            /// <summary>Port addition: the hovered/selected general beside the list, instead of a separate screen.</summary>
            void DrawPreview(General g, int X, int Y)
            {
                const ushort Yel = 0xFFE0;
                _g.Panel(X, Y, PreviewW, PreviewH);
                if (g.Face != null) _g.Draw(g.Face, X + 8, Y + 8);
                void T(int x, int y, byte[] t, ushort c = CW, ushort sh = CWS) => _g.Text(X + x, Y + y, t, c, sh);
                void Bar(int x, int y, int w, int v, int max, ushort col)
                {
                    _g.Fill(X + x, Y + y, w, 3, 0x2104);
                    if (max > 0) _g.Fill(X + x, Y + y, Math.Max(0, Math.Min(w, w * v / max)), 3, col);
                }
                void Rule(int y) => _g.Fill(X + 6, Y + y, PreviewW - 12, 1, 0x8410);
                // header: name, record, three columns of stats with gauges
                T(0x70, 6, ListRowsItem.SpaceName(Trim(g.Name)), Gfx.Highlight, Gfx.HighlightShadow);
                T(0xE8, 6, Big5Printf.Format(FRecord, (int)g.Wins, (int)g.Losses));
                T(0x70, 0x20, Big5Printf.Format(FRuler, Trim(g.King?.Ruler?.Name)));
                T(0x70, 0x38, Big5Printf.Format(FLevel, (int)g.Level));
                T(0x70, 0x50, Rules.IsRuler(g) ? FLoyalNone : Big5Printf.Format(FLoyal, (int)g.Loyalty));
                T(0x70, 0x68, Big5Printf.Format(FTire, (int)g.Tire));
                T(0xE8, 0x20, Big5Printf.Format(FStr, (int)g.Str));
                T(0xE8, 0x38, Big5Printf.Format(FInt, (int)g.Int));
                T(0xE8, 0x50, Big5Printf.Format(FSpirit, (int)g.Spirit));
                T(0x160, 0x20, Big5Printf.Format(FHp, (int)g.HP, (int)g.MaxHP));      Bar(0x160, 0x32, 112, g.HP, g.MaxHP, 0x07E0);
                T(0x160, 0x38, Big5Printf.Format(FMp, (int)g.MP, (int)g.MaxMP));      Bar(0x160, 0x4A, 112, g.MP, g.MaxMP, 0x041F);
                T(0x160, 0x50, Big5Printf.Format(FSol, g.Infantry + g.Cavalry, g.InfantryMax + g.CavalryMax));
                Bar(0x160, 0x62, 112, g.Infantry + g.Cavalry, g.InfantryMax + g.CavalryMax, 0xFD20);
                int expNow = Rules.ExpForLevel(g.Level), expNext = Rules.ExpForLevel(g.Level + 1);
                T(0x70, 0x80, Big5Printf.Format(FExp, g.Exp, expNext));
                Bar(0x70, 0x94, 0x160, Math.Max(0, g.Exp - expNow), Math.Max(1, expNext - expNow), Yel);
                Rule(0xA0);

                // left column: troop types, formations, items
                int ly = 0xA6;
                T(8, ly, LblType, Yel, CWS);
                for (int i = 0; i < 13; i++)
                {
                    bool on = (g.ForceMask & (1u << i)) != 0, cur = g.UseForce == 1u << i;
                    T(8 + (i & 3) * 56, ly + 0x16 + (i >> 2) * 0x14, ExeStrings.ForceNames[i],
                      cur ? Gfx.Highlight : on ? CW : CG, cur ? Gfx.HighlightShadow : on ? CWS : CGS);
                }
                ly += 0x16 + 4 * 0x14 + 6;
                T(8, ly, LblArray, Yel, CWS);
                for (int i = 0; i < 9; i++)
                {
                    bool on = (g.BattleArrays & (1u << i)) != 0, cur = g.BattleArray == (short)(1 << i);
                    T(8 + (i % 3) * 76, ly + 0x16 + (i / 3) * 0x16, ExeStrings.Formations[i],
                      cur ? Gfx.Highlight : on ? CW : CG, cur ? Gfx.HighlightShadow : on ? CWS : CGS);
                }
                ly += 0x16 + 3 * 0x16 + 6;
                T(8, ly, LblItem, Yel, CWS);
                short[] ids = { g.Weapon, g.Horse, g.Thing };
                for (int i = 0; i < 3; i++)
                {
                    var it = ids[i] == 0 ? null : Session.Db?.Item(ids[i]);
                    if (it != null) T(8, ly + 0x16 + i * 0x16, Trim(it.Name));
                }

                // right column: special moves and 軍師技 with the level each needs (grey = not learned yet)
                _g.Fill(X + 238, Y + 0xA6, 1, PreviewH - 0xA6 - 8, 0x8410);
                int ry = 0xA6;
                ry = SkillBlock(T, 244, ry, LblSkill, g.SkillTable, g, false);
                SkillBlock(T, 244, ry + 6, LblWise, g.WiseSkillTable, g, true);
            }

            int SkillBlock(Action<int, int, byte[], ushort, ushort> T, int x, int y, byte[] head, byte[] tab, General g, bool wise)
            {
                T(x, y, head, 0xFFE0, CWS);
                y += 0x16;
                for (int k = 0; k < 8; k++)
                {
                    int id = (sbyte)tab[2 * k + 1], lvl = tab[2 * k];
                    var name = Trim(wise ? Battle.War.WiseName(id) : (uint)id < 0x80 ? Session.Db?.Magic[id]?.Name : null);
                    if (name == null || name.Length == 0) continue;
                    bool learned = (uint)(sbyte)g.Level >= (uint)lvl;
                    T(x, y, Big5Printf.Format(FSkill, name, lvl), learned ? CW : CG, learned ? CWS : CGS);
                    y += 0x11;
                }
                return y;
            }

            const int PreviewW = 490, PreviewH = 470;
            static readonly byte[] LblArray = { 0xB0, 0x7D, 0xA7, 0xCE };                  // 陣形 (Big5, generated)
            static readonly byte[] LblWise = { 0xAD, 0x78, 0xAE, 0x76, 0xA7, 0xDE };       // 軍師技
            static readonly byte[] LblItem = { 0xAA, 0xAB, 0xAB, 0x7E };                   // 物品

            /// <summary>The preview area: tapping it opens the full info screen.</summary>
            sealed class PreviewTap : MenuItem
            {
                public PreviewTap(int x, int y, int w, int h) : base(x, y, w, h) { }
                public override void Handle(int msg, MenuSystem ms)
                {
                    if (msg == Msg.Mouse && ms.Event.LeftClick && Contains(ms.Event.X, ms.Event.Y))
                    {
                        ((GeneralList)Parent).OpenFull(ms);
                        return;
                    }
                    base.Handle(msg, ms);
                }
            }

            /// <summary>The prev/next step of E.3c.</summary>
            public void Step(int d)
            {
                if (d < 0) { Sel--; if (Sel < 0) Sel = 0; if (Sel < Top) Top = Sel; }
                else
                {
                    Sel++; if (Sel >= Count) Sel = Count - 1;
                    if (Sel >= Top + VisibleRows) Top = Sel - VisibleRows + 1;
                }
                foreach (var it in Items) if (it is ListScrollBarItem sb) sb.Resync();
                if (Sel >= 0 && Sel < Gens.Count) Current = Gens[Sel];
            }
        }

        // ---- info screen 0x48A888 ------------------------------------------------------------------------------

        /// <summary>Opens the info screen for <see cref="Current"/>; prev/next follow <paramref name="source"/> (null: none).</summary>
        public static void OpenInfo(Gfx g, MenuSystem ms, GeneralList source)
        {
            if (Current == null) return;
            var m = new InfoMenu(g);
            ms.Open(m);
            m.Source = source;
        }

        const int MsgPrev = 0x1000, MsgNext = 0x2000;

        sealed class InfoMenu : Menu
        {
            public GeneralList Source;   // +0x2C
            bool _closing; int _timer;
            readonly Gfx _g;

            public InfoMenu(Gfx g) : base(0, 0, 640, 480)
            {
                _g = g;
                Add(new Page(g, 0, 0, 640, 138, 0, -640, 0, 80, 0, -4, 0, -50, 0));
                Add(new Page(g, 579, 14, 24, 24, 1, -640, 0, 80, 0, -4, 0, -50, 0));
                Add(new Page(g, 600, 14, 24, 24, 2, -640, 0, 80, 0, -4, 0, -50, 0));
                Add(new Page(g, 522, 138, 118, 342, 3, 0, -640, 0, 80, 0, -4, 0, -50));
                Add(new Page(g, 112, 138, 410, 108, 4, 640, 0, -80, 0, 4, 0, 50, 0));
                Add(new Page(g, 112, 246, 410, 118, 5, 0, 640, 0, -80, 0, 4, 0, 50));
                Add(new Page(g, 0, 138, 112, 342, 6, -200, 0, 80, 0, -4, 0, -50, 0));
                Add(new Page(g, 113, 365, 410, 114, 7, -640, 0, 80, 0, -4, 0, -50, 0));
            }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create: Flags |= 0x12; _closing = false; Source = null; InfoOpen = true; return;
                    case Msg.CloseRequest:
                        InfoOpen = false;
                        if (_closing) return;
                        _closing = true; _timer = 20;
                        return;
                    case Msg.Tick:
                        if (_closing && --_timer < 1) ms.Close(this);
                        return;
                    case MsgPrev: Source?.Step(-1); return;
                    case MsgNext: Source?.Step(1); return;
                }
                base.Handle(msg, ms);
            }
        }

        /// <summary>One of the eight info panels, with the motion of 0x429231 / 0x42946A / 0x429264.</summary>
        sealed class Page : MenuItem
        {
            readonly Gfx _g;
            readonly int _x0, _y0, _vx0, _vy0, _x1, _y1, _vx1, _vy1;
            int _xo, _yo, _vx, _vy, _mode;
            bool _pressed;

            public Page(Gfx g, int x, int y, int w, int h, int kind, int x0, int y0, int vx0, int vy0, int x1, int y1, int vx1, int vy1)
                : base(x, y, w, h, kind)
            { _g = g; _x0 = x0; _y0 = y0; _vx0 = vx0; _vy0 = vy0; _x1 = x1; _y1 = y1; _vx1 = vx1; _vy1 = vy1; }

            InfoMenu M => (InfoMenu)Parent;

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create: _xo = _x0; _yo = _y0; _vx = _vx0; _vy = _vy0; _mode = 0; _pressed = false; return;
                    case Msg.Tick: Step(ms.Frame); return;
                    case Msg.CloseRequest:
                        if (_mode != 1) { _xo = _x1; _yo = _y1; _vx = _vx1; _vy = _vy1; _mode = 1; }
                        return;
                    case Msg.Draw: Draw(); return;
                    case Msg.Activate:
                        if ((Param == 1 || Param == 2) && M.Source != null)
                        {
                            _pressed = true;
                            ms.Broadcast(M, Param == 1 ? MsgPrev : MsgNext);
                        }
                        return;
                }
                base.Handle(msg, ms);
            }

            void Step(int frame)   // 0x42946A
            {
                if (_mode == 0)
                {
                    if ((frame & 1) == 0) return;
                    _xo = Math.Abs(_xo >> 1) > Math.Abs(_vx) ? _xo + _vx : _xo >> 1;
                    _yo = Math.Abs(_yo >> 1) > Math.Abs(_vy) ? _yo + _vy : _yo >> 1;
                }
                else
                {
                    int s = _xo != 0 ? _xo : Math.Sign(_vx);
                    _xo += Math.Abs(_vx) < Math.Abs(s) ? _vx : s;
                    s = _yo != 0 ? _yo : Math.Sign(_vy);
                    _yo += Math.Abs(_vy) < Math.Abs(s) ? _vy : s;
                }
            }

            void Draw()
            {
                var gen = Current; if (gen == null) return;
                int X = Parent.CurX + base.X + _xo, Y = Parent.CurY + base.Y + _yo;
                switch (Param)
                {
                    case 0: PageA(gen, X, Y); return;
                    case 1:
                    case 2:
                        if (M.Source == null) return;
                        _g.Draw(Param == 1 ? (_pressed ? "MENU\\D12K" : "MENU\\D12H") : (_pressed ? "MENU\\D12L" : "MENU\\D12I"), X, Y);
                        _pressed = false;
                        return;
                    case 3: Arrays(gen, X, Y); return;
                    case 4: Forces(gen, X, Y); return;
                    case 5: Skills(gen, X, Y, false); return;
                    case 6: Equipment(gen, X, Y); return;
                    case 7: Skills(gen, X, Y, true); return;
                }
            }

            void T(int x, int y, byte[] s, ushort c = CW, ushort sh = CWS) => _g.Text(x, y, s, c, sh);

            void PageA(General g, int X, int Y)   // 0x429634
            {
                _g.Panel(X + 4, Y + 4, 632, 130);
                _g.Draw("MENU\\D12A", X, Y);
                if (g.Face != null) _g.Draw(g.Face, X + 10, Y + 9);
                T(X + 0x70, Y + 0x10, ListRowsItem.SpaceName(Trim(g.Name)));
                T(X + 0x124, Y + 0x10, Big5Printf.Format(FRecord, (int)g.Wins, (int)g.Losses));
                T(X + 0x7A, Y + 0x28, Big5Printf.Format(FRuler, Trim(g.King?.Ruler?.Name)));
                T(X + 0x7A, Y + 0x40, Big5Printf.Format(FLevel, (int)g.Level));
                T(X + 0x7A, Y + 0x58, Rules.IsRuler(g) ? FLoyalNone : Big5Printf.Format(FLoyal, (int)g.Loyalty));
                T(X + 0x7A, Y + 0x70, Big5Printf.Format(FTire, (int)g.Tire));
                T(X + 0x124, Y + 0x28, Big5Printf.Format(FStr, (int)g.Str));
                T(X + 0x124, Y + 0x40, Big5Printf.Format(FInt, (int)g.Int));
                T(X + 0x124, Y + 0x58, Big5Printf.Format(FSpirit, (int)g.Spirit));
                T(X + 0x124, Y + 0x70, Big5Printf.Format(FExp, g.Exp, Rules.ExpForLevel(g.Level + 1)));
                T(X + 0x1DA, Y + 0x28, Big5Printf.Format(FHp, (int)g.HP, (int)g.MaxHP));
                T(X + 0x1DA, Y + 0x40, Big5Printf.Format(FMp, (int)g.MP, (int)g.MaxMP));
                T(X + 0x1DA, Y + 0x58, Big5Printf.Format(FSol, g.Infantry + g.Cavalry, g.InfantryMax + g.CavalryMax));
            }

            void Arrays(General g, int X, int Y)   // 0x429E15
            {
                _g.Panel(X + 3, Y + 4, 111, 334);
                _g.Draw("MENU\\D12B", X, Y);
                bool marked = false;
                for (int i = 0; i < 9; i++)
                {
                    bool on = (g.BattleArrays & (1u << i)) != 0;
                    T(X + 0x1E, Y + 0x30 + i * 0x20, ExeStrings.Formations[i], on ? CW : CG, on ? CWS : CGS);
                    if (!marked && g.BattleArray == (short)(1 << i)) { _g.Draw("MENU\\D12F", X + 0xF, Y + 0x2E + i * 0x20); marked = true; }
                }
            }

            void Forces(General g, int X, int Y)   // 0x429F78
            {
                _g.Panel(X + 3, Y + 3, 403, 102);
                _g.Draw("MENU\\D12C", X, Y);
                for (int i = 0; i < 13; i++)
                {
                    var n = ExeStrings.ForceNames[i];
                    bool on = (g.ForceMask & (1u << i)) != 0;
                    for (int j = 0; j < 3 && j * 2 + 1 < n.Length; j++)
                        T(X + 0x2C + i * 0x1C, Y + 0x2A + j * 0x14, new[] { n[j * 2], n[j * 2 + 1] }, on ? CW : CG, on ? CWS : CGS);
                    if (g.UseForce == 1u << i) _g.Draw("MENU\\D12F", X + 0x34 + i * 0x1C, Y + 10);
                }
            }

            void Skills(General g, int X, int Y, bool wise)   // 0x42A4A9 / 0x42A4F8
            {
                if (wise) { _g.Panel(X + 3, Y + 4, 403, 107); _g.Draw("MENU\\D12J", X, Y); }
                else { _g.Panel(X + 3, Y + 3, 403, 112); _g.Draw("MENU\\D12D", X, Y); }
                var tab = wise ? g.WiseSkillTable : g.SkillTable;
                for (int k = 0; k < 8; k++)
                {
                    int id = (sbyte)tab[2 * k + 1], lvl = tab[2 * k];
                    var name = Trim(wise ? Battle.War.WiseName(id) : MagicName(id));
                    if (name.Length == 0) continue;
                    var s = Big5Printf.Format(FSkill, name, lvl);
                    bool learned = (uint)(sbyte)g.Level >= (uint)lvl;
                    int x = X + 0x40 + k * 0x28;
                    for (int j = 0; j < 6 && j * 2 + 1 < Math.Min(12, s.Length); j++)
                        T(x, Y + 4 + j * 0x12, new[] { s[j * 2], s[j * 2 + 1] }, learned ? CW : CG, learned ? CWS : CGS);
                    if (wise)
                    {
                        int wl = Battle.War.WiseLevel(id);
                        T(x, Y + 4 - 0x24, wl >= 1 && wl <= 3 ? WiseLvl[wl] : WiseLvl[0], 0x07E0, 0x0400);
                    }
                }
            }

            static byte[] MagicName(int id) => (uint)id < 0x80 ? Session.Db?.Magic[id]?.Name : null;   // 0x40A34B

            void Equipment(General g, int X, int Y)   // 0x42A86B
            {
                _g.Panel(X + 4, Y + 3, 104, 335);
                _g.Draw("MENU\\D12E", X, Y);
                short[] ids = { g.Weapon, g.Horse, g.Thing };
                int[] sy = { 0x34, 0x90, 0xED }, ty = { 0x70, 0xCC, 0x129 };
                for (int i = 0; i < 3; i++)
                {
                    if (ids[i] == 0) continue;
                    var it = Session.Db?.Item(ids[i]); if (it == null) continue;
                    if (it.Sprite != null) _g.Draw(it.Sprite, X + 0x1A, Y + sy[i]);
                    T(X + 6, Y + ty[i], ItemNameFmt(Trim(it.Name)));
                }
            }
        }

        /// <summary>0x408373: centre an item name in 10 bytes.</summary>
        public static byte[] ItemNameFmt(byte[] n)
        {
            var l = new List<byte>();
            switch (n.Length)
            {
                case 2: l.AddRange(new byte[] { 0x20, 0x20, 0x20, 0x20 }); l.AddRange(n); break;
                case 4: l.AddRange(new byte[] { 0x20, 0x20, n[0], n[1], 0x20, 0x20, n[2], n[3] }); break;
                case 6: l.AddRange(new byte[] { 0x20, 0x20 }); l.AddRange(n); break;
                case 8: l.Add(0x20); l.AddRange(n); break;
                default: l.AddRange(n); break;
            }
            return l.ToArray();
        }

        // ---- power map ------------------------------------------------------------------------------------------

        /// <summary>勢力地圖: opens the map, the king list and the king summary.</summary>
        public static void OpenPowerMap(Gfx g, MenuSystem ms, Action<MenuSystem> onClose)
        {
            MapKing = null;
            var map = new PowerMapPanel(g); var sum = new KingSummary(g);
            ms.Open(map);
            ms.Open(new KingList(g, map, sum, onClose));
            ms.Open(sum);
        }

        /// <summary>0x428324: rulers of the live kings, pool order.</summary>
        static List<King> LiveKings()
        {
            var l = new List<King>();
            foreach (var k in Session.Scenario.Kings) if (Rules.IsRuler(k.Ruler)) l.Add(k);
            return l;
        }

        sealed class PowerMapPanel : Menu   // 0x48AD10 / 0x428231
        {
            readonly Gfx _g;
            public PowerMapPanel(Gfx g) : base(139, 0, 350, 450) { _g = g; }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create: Flags |= 6; SlideIn(400, 0, -60, 0); return;
                    case Msg.Draw:
                        _g.Draw("MENU\\D1_1B", CurX, CurY);
                        foreach (var c in Session.Scenario.Cities)   // 0x42810F
                        {
                            if (c.Flags == 1) continue;
                            string icon = c.Flags == 2 ? "MENU\\S02B" : "MENU\\S01B";
                            int x = CurX + 4 + c.X * 0x1EC / 0x500, y = CurY + 5 + c.Y * 0x192 / 0x3C0;
                            if (MapKing == null || c.Owner == MapKing) _g.Draw(icon, x, y);
                            else { int lv = _g.Level; _g.Level = 8; _g.Draw(icon, x, y); _g.Level = lv; }
                        }
                        return;
                    case Msg.Tick: Animate(ms); return;
                    case Msg.CloseRequest: CloseWithSlide(4, 0, 40, 0, 15); return;
                }
                base.Handle(msg, ms);
            }
        }

        sealed class KingList : ListMenu   // 0x48ADE0 / 0x4283F1
        {
            readonly Gfx _g; readonly Menu _map, _sum; readonly Action<MenuSystem> _onClose;
            List<King> _kings = new List<King>();

            public KingList(Gfx g, Menu map, Menu sum, Action<MenuSystem> onClose) : base(0, 0, 140, 333)
            {
                _g = g; _map = map; _sum = sum; _onClose = onClose;
                Add(new ListRowsItem(g, 17, 56, 80, 280, true));
                Add(new ListScrollBarItem(g, 118, 42, 18, 287) { Flags = 1 });
            }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create:
                        Flags |= 6;
                        _kings = LiveKings();
                        Labels = new byte[_kings.Count][];
                        for (int i = 0; i < _kings.Count; i++) Labels[i] = Trim(_kings[i].Ruler.Name);
                        Count = _kings.Count; Top = 0; VisibleRows = 10; RowHeight = 26; Sel = 0;
                        SlideIn(-150, 0, 40, 0);
                        return;
                    case Msg.Draw:
                        _g.Panel(CurX + 4, CurY + 4, 132, 325);
                        _g.Draw("MENU\\C3_B3", CurX, CurY);
                        return;
                    case Msg.Activate: return;
                    case Msg.Tick:
                        Animate(ms);
                        MapKing = Sel >= 0 && Sel < _kings.Count ? _kings[Sel] : null;   // 0x4283A4
                        return;
                    case Msg.CloseRequest:
                        if ((Flags & 8) != 0) return;
                        CloseWithSlide(-4, 0, -40, 0, 15);
                        // [I] E.6 q2: the map and the summary close with the list (the framework cancel reaches all).
                        ms.Broadcast(_map, Msg.CloseRequest); ms.Broadcast(_sum, Msg.CloseRequest);
                        _onClose?.Invoke(ms);
                        return;
                }
                base.Handle(msg, ms);
            }
        }

        sealed class KingSummary : Menu   // 0x48AE40 / 0x4285B2
        {
            readonly Gfx _g;
            public KingSummary(Gfx g) : base(0, 333, 640, 147) { _g = g; }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create: Flags |= 6; SlideIn(0, 400, 0, -80); return;
                    case Msg.Draw:
                    {
                        _g.Panel(CurX + 4, CurY + 4, 132, 139);
                        _g.Panel(CurX + 0x8C, CurY + 0x51, 496, 62);
                        _g.Draw("MENU\\C3_B2", CurX, CurY);
                        var k = MapKing;
                        if (k == null) return;
                        if (k.Ruler?.Face != null) _g.Draw(k.Ruler.Face, CurX + 0x13, CurY + 0x0E);
                        int x = CurX, y = CurY;
                        _g.Text(x + 0x92, y + 0x56, Big5Printf.Format(FCities, KingStats.CountCities(k, 4)), CW, CWS);
                        _g.Text(x + 0x92, y + 0x74, Big5Printf.Format(FPasses, KingStats.CountCities(k, 2)), CW, CWS);
                        _g.Text(x + 0x13A, y + 0x56, Big5Printf.Format(FGens, KingStats.CountEmployed(k)), CW, CWS);
                        _g.Text(x + 0x13A, y + 0x74, Big5Printf.Format(FTotal, KingStats.TotalSoldiers(k)), CW, CWS);
                        _g.Text(x + 0x1DC, y + 0x56, Big5Printf.Format(FPop, KingStats.Population(k)), CW, CWS);
                        _g.Text(x + 0x1DC, y + 0x74, Big5Printf.Format(FMoney, KingStats.Money(k)), CW, CWS);
                        return;
                    }
                    case Msg.Tick: Animate(ms); return;
                    case Msg.CloseRequest: CloseWithSlide(0, 4, 0, 50, 15); return;
                }
                base.Handle(msg, ms);
            }
        }
    }
}
