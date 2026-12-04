using System;
using Sango2.Data;
using Sango2.Game.Battle.Engine;
using Sango2.Game.Model;
using Sango2.UI;

namespace Sango2.Game.Battle
{
    /// <summary>
    /// The six intro menus opened by 0x443AA9 and closed by 0x443AFC (SPEC_BATTLE S4.1). Closing the backdrop runs
    /// script 0x33, which starts the fight.
    /// </summary>
    public static class BattleIntro
    {
        /// <summary>Unity frame in which the intro backdrop last drew (the battle scene is a 640 panel then).</summary>
        public static int LastDrawFrame = -10;
        static Menu[] _menus;

        /// <summary>0x443AA9.</summary>
        public static void Open(Gfx g, MenuSystem ms, Action<int> music)
        {
            _music = music;
            var back = new Backdrop(g);
            back.Add(new TimerItem());
            _menus = new Menu[]
            {
                back, new PowerPanel(g), new Portrait(g, 0), new Portrait(g, 1), new TacticPanel(g, 0), new TacticPanel(g, 1),
            };
            foreach (var m in _menus) ms.Open(m);
        }

        static Action<int> _music;

        /// <summary>0x443AFC: battle music, then a close request to all six.</summary>
        static void CloseAll(MenuSystem ms)
        {
            var t = Session.Db?.Terrain[Math.Max(0, Math.Min(31, BattleState.BattleIdx))];
            _music?.Invoke(t?.Track ?? 15);
            foreach (var m in _menus) ms.Broadcast(m, Msg.CloseRequest);
        }

        /// <summary>0x445BCE: Side+0x84 bit 0x400 marks a persuaded (勸降) general; script 0x33 then runs BattleYield instead of the fight.</summary>
        public static int StartArg()
        {
            if ((Battlefield.Side0.Caps & 0x400) != 0) return 1;
            if ((Battlefield.Side1.Caps & 0x400) == 0) return 0;
            return -1;
        }

        /// <summary>0x445BCE: full-screen backdrop; fades for 16 ticks after the close request.</summary>
        sealed class Backdrop : Menu
        {
            readonly Gfx G;
            int _fade = -1;
            public Backdrop(Gfx g) : base(0, 0, 640, 480) { G = g; }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create: Flags |= 0x16; _fade = -1; return;
                    case Msg.Draw:
                        LastDrawFrame = UnityEngine.Time.frameCount;
                        // The original screen was the 640 panel; on a wider screen the battlefield drawn under the
                        // intro would show beside it, so the strips outside the panel are blacked out.
                        G.Fb.FillRect(0, 0, G.OriginX, 480, 0);
                        G.Fb.FillRect(G.OriginX + 640, 0, G.Fb.Width - G.OriginX - 640, 480, 0);
                        if (_fade == -1)
                        {
                            G.DrawScaled("MENU\\WARPREP02", CurX, CurY, 0x20000, 0x20000);
                            G.Draw("MENU\\WARINFO03", CurX + 0x11E, CurY + 0xE4);
                        }
                        else
                        {
                            int l = G.Level; G.Level = _fade;          // [I] 0x46BAC0 alpha fade shown as brightness
                            G.DrawScaled("MENU\\WARPREP02", CurX, CurY, 0x20000, 0x20000);
                            G.Level = l;
                        }
                        return;
                    case Msg.CloseRequest:
                        if ((Flags & 8) == 0) { Flags |= 8; _fade = 0x10; }
                        return;
                    case Msg.Tick:
                        if ((Flags & 8) == 0) return;
                        if (--_fade <= 0)
                        {
                            ms.Close(this);
                            Battlefield.RunScript(null, 0x33, StartArg());
                        }
                        return;
                    case Msg.Cancel: return;
                }
                base.Handle(msg, ms);
            }
        }

        /// <summary>0x44636D: clicks close the intro once 0x47 ticks have passed.</summary>
        sealed class TimerItem : MenuItem
        {
            int _n;
            public TimerItem() : base(0, 0, 640, 480) { }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create: _n = 0; return;
                    case Msg.Tick:
                        _n++;
                        if ((BattleState.Cheat & 0x100) != 0 && _n >= 0x47) CloseAll(ms);
                        return;
                    case Msg.Activate:
                    case Msg.Cancel:
                        if (_n >= 0x47) CloseAll(ms);
                        return;
                }
                base.Handle(msg, ms);
            }
        }

        abstract class Panel : Menu
        {
            protected readonly Gfx G;
            readonly int _dir;
            protected Panel(Gfx g, int x, int y, int w, int h, int dir) : base(x, y, w, h) { G = g; _dir = dir; }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create: Flags |= 2; SlideIn(0x280 * _dir, 0, -0x28 * _dir, 0); return;   // [I] flag 2: slides while stacked
                    case Msg.Tick: Animate(ms); return;
                    case Msg.CloseRequest: CloseWithSlide(4 * _dir, 0, 0x28 * _dir, 0, 0xF); return;
                    case Msg.Draw: Draw(); return;
                }
                base.Handle(msg, ms);
            }

            protected abstract void Draw();
        }

        /// <summary>0x445DBF: power comparison; column x+0x72 is side 0, x+0x0C side 1.</summary>
        sealed class PowerPanel : Panel
        {
            public PowerPanel(Gfx g) : base(g, 241, 340, 158, 107, 1) { }

            protected override void Draw()
            {
                int x = CurX, y = CurY;
                G.Draw("MENU\\WARINFO05", x, y);
                for (int si = 0; si < 2; si++)
                {
                    var s = Battlefield.SideByIndex(si); var g = s.Gen; var e = Battlefield.SideByIndex(si ^ 1).Gen;
                    if (g == null || e == null) continue;
                    int cx = x + (si == 0 ? 0x72 : 0x0C);
                    int terr = War.TerrainBonus(g.UseForce, BattleState.BattleIdx);
                    if (si == 1) terr += ((War.FighterSlot[1]?.Defense ?? 0) + 50) / 100;
                    int ff = BattleState.FormVsForm(War.BaseForm[si], War.BaseForm[si ^ 1]);
                    if (s.Mode68 == 2) ff -= 20; else if (s.Mode68 == 4) ff -= 15;
                    T(cx, y + 3, $"{BattleState.ForceVsForce(g.UseForce, e.UseForce),3}");
                    T(cx, y + 0x13, $"{terr,3}");
                    T(cx, y + 0x23, $"{ff,3}");
                    T(cx, y + 0x33, $"{g.Spirit,3}%");
                    int n = g.Infantry + g.Cavalry;
                    T(cx, y + 0x44, $"{n,3}");
                    string p = $"{n * s.Power,3}";
                    T(p.Length >= 5 ? cx - 8 : cx, y + 0x58, p);
                }
            }

            void T(int x, int y, string s) => G.Text(x, y, s, Gfx.White, Gfx.Grey, 4);
        }

        /// <summary>0x44646B (side 0, right) / 0x44661F (side 1, left).</summary>
        sealed class Portrait : Panel
        {
            readonly int _side;
            public Portrait(Gfx g, int side) : base(g, side == 0 ? 377 : 52, 42, 212, 293, side == 0 ? 1 : -1) { _side = side; }

            protected override void Draw()
            {
                int x = CurX, y = CurY;
                var gen = Battlefield.SideByIndex(_side).Gen;
                var face = gen?.Face != null ? G.Shape(gen.Face) : null;
                if (_side == 0) G.DrawScaled(face, x + 6, y + 6, 0x20000, 0x20000);
                else G.DrawScaled(face, x + 0xCE, y + 6, -0x20000, 0x20000);
                G.Draw(_side == 0 ? "MENU\\WARINFO02" : "MENU\\WARINFO01", x, y);
                if (gen != null) G.Text(x + (_side == 0 ? 0x76 : 0x0D), y + 0x106, War.NameWide(gen.Name), Gfx.White, Gfx.Grey);
            }
        }

        /// <summary>0x4467D9: m[9] = 1 is side 0 (right), 0 is side 1 (left).</summary>
        sealed class TacticPanel : Panel
        {
            readonly int _m9;
            public TacticPanel(Gfx g, int m9) : base(g, m9 == 1 ? 413 : 53, 341, 175, 106, m9 == 1 ? 1 : -1) { _m9 = m9; }

            protected override void Draw()
            {
                int x = CurX, y = CurY;
                G.Draw("MENU\\WARINFO04", x, y);
                var slot = War.FighterSlot[_m9 == 1 ? 0 : 1];
                G.Text(x + 8, y + 0x20, Big5Printf.Format(ExeStrings.UseWise, War.WiseName(slot?.Wise ?? 0)), Gfx.White, Gfx.Grey, 4);
                var s = War.TacticText[_m9 ^ 1] ?? Array.Empty<byte>();
                if (s.Length < 0x11) G.Text(x + 8, y + 0x38, s, Gfx.White, Gfx.Grey, 4);
                else
                {
                    var a = new byte[16]; Array.Copy(s, a, 16);
                    var b = new byte[s.Length - 16]; Array.Copy(s, 16, b, 0, b.Length);
                    G.Text(x + 8, y + 0x38, a, Gfx.White, Gfx.Grey, 4);
                    G.Text(x + 8, y + 0x50, b, Gfx.White, Gfx.Grey, 4);
                }
            }
        }
    }
}
