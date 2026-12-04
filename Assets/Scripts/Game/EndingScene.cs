using Sango2.Data;
using Sango2.UI;
using UnityEngine;

namespace Sango2.Game
{
    /// <summary>
    /// Game state 5 (SPEC_WARPREP_SAVE_END 3.D.2–3.D.3): the ending text screen 0x435A5C (END1 → END2 → END3 with
    /// cross-fades), then the staff roll 0x4358B5. MOVIE\END. is a CD video that is not in the PAK, so it is skipped,
    /// like MOVIE\START on the title.
    /// </summary>
    public sealed class EndingScene : FixedStepScene
    {
        // 0x48DD4C + 0x48DD98
        static readonly byte[] Text = Concat(
            new byte[] { 0x25, 0x44, 0x35, 0x30, 0x30, 0x25, 0xB5, 0xB2, 0xA7, 0xF4, 0xA4, 0x46, 0xA6, 0x68, 0xA6, 0x7E, 0xAA, 0xBA, 0xA4, 0xC0, 0xB5, 0xF5, 0xA1, 0x41, 0xA4, 0xD1, 0xA4, 0x55, 0xA4, 0x53, 0xB6, 0x69, 0xA4, 0x4A, 0xA4, 0x46, 0xB2, 0xCE, 0xA4, 0x40, 0xAA, 0xBA, 0xAE, 0xC9, 0xA5, 0x4E, 0xA1, 0x41, 0xA9, 0xBE, 0xAB, 0x69, 0xAA, 0xBA, 0xB1, 0x4E, 0xA4, 0x68, 0xA8, 0xF8, 0xA4, 0x55, 0xA8, 0x48, 0xAD, 0xAB, 0xAA, 0xBA, 0xBE, 0xD4, 0xB3, 0x54, 0xA1, 0x41 },
            new byte[] { 0xB3, 0x75, 0xA5, 0x68, 0xAA, 0xBA, 0xAD, 0x5E, 0xBB, 0xEE, 0xA4, 0x5D, 0xA5, 0x69, 0xA5, 0x48, 0xA6, 0x62, 0xB9, 0xE7, 0xC0, 0x52, 0xA4, 0xA4, 0xA6, 0x77, 0xAE, 0xA7, 0xA4, 0x46, 0xA1, 0x41, 0xA4, 0xA3, 0xA8, 0xA3, 0xA6, 0xBF, 0xA4, 0xF4, 0xB3, 0x51, 0xC2, 0x41, 0xA6, 0xE5, 0xAC, 0x56, 0xAC, 0xF5, 0xA1, 0x41, 0xB6, 0xC0, 0xA4, 0x67, 0xA4, 0x5D, 0xA4, 0xA3, 0xA6, 0x41, 0xB3, 0x51, 0xA4, 0x60, 0xC6, 0x46, 0xB2, 0x54, 0xA8, 0x53, 0xA1, 0x41, 0xBB, 0x61, 0xA4, 0xD1, 0xAC, 0x4A, 0xA4, 0x77, 0xAD, 0xAB, 0xA5, 0xCD, 0xA1, 0x41, 0xA5, 0x75, 0xC4, 0x40, 0xA4, 0x6A, 0xA6, 0x61, 0xAF, 0xE0, 0xB8, 0x55, 0xA5, 0x40, 0xA4, 0x64, 0xAC, 0xEE, 0xA1, 0x43, 0x25, 0x54, 0x32, 0x25, 0x25, 0x45, 0x25 });

        static byte[] Concat(byte[] a, byte[] b) { var r = new byte[a.Length + b.Length]; a.CopyTo(r, 0); b.CopyTo(r, a.Length); return r; }

        int _msgDelay, _t, _phase, _y;
        bool _done, _roll, _rollDone, _exit;

        protected override bool OwnsTickOrder => true;

        protected override void OnEnter()
        {
            Root.Sound.PlayMusic(3);                 // msg 1
            _msgDelay = 1; _t = 360; _phase = 0;
            FadeIn();
        }

        static int A(int t) { int a = t / 10; if (a > 15) a = 16; if (a < 1) a = 0; return a; }

        protected override void LogicTick()
        {
            var p = Root.Pointer;
            bool press = p.Click || p.RightDown || Input.anyKeyDown;
            DeliverInput();
            if (!_roll)
            {
                if (--_msgDelay == 0) Messages.Show(4, null, Text);
                _t--;
                if (_done)
                {
                    // 0x42FE60: the ending unlocks the FLAGS=1 generals for later games (saved with the settings).
                    Model.Scenario.GlobalOptions |= 1;
                    PlayerPrefs.SetInt("sango2.options", Model.Scenario.GlobalOptions); PlayerPrefs.Save();
                    Root.Sound.StopMusic();
                    Menus.CloseAll();
                    // MOVIE\END. would play here.
                    _roll = true; _y = 360;
                    Root.Sound.PlayMusic(0x12);      // staff roll msg 1
                }
            }
            else
            {
                if (_y > -0x96A) { if (Menus.Frame % 3 != 0) _y--; }
                else
                {
                    _rollDone = true;
                    if (_exit) { _exit = false; FadeOutThen(() => Root.Switch(new TitleScene())); }
                }
                if (press && _rollDone) _exit = true;
            }
            Menus.Tick();
        }

        protected override void Render()
        {
            G.Fb.Clear(0);
            if (_roll) { G.Draw("STAFF", 0, _y); return; }
            switch (_phase)
            {
                case 0: G.Draw("END1", 0, 0); if (_t < 0) { _phase = 1; _t = 160; } break;
                case 1: G.Draw("END2", 0, 0); Blend("END1", A(_t)); if (_t < 0) { _phase = 2; _t = 360; } break;
                case 2: G.Draw("END2", 0, 0); if (_t < 0) { _phase = 3; _t = 160; } break;
                case 3: G.Draw("END3", 0, 0); Blend("END2", A(_t)); if (_t < 0) { _phase = 4; _t = 420; } break;
                case 4: G.Draw("END3", 0, 0); if (_t < 0) { _phase = 5; _t = 160; } break;
                case 5:
                    G.DrawLevel("END3", 0, 0, A(_t));
                    if (_t < 0) { _done = true; _phase = 6; }
                    break;
            }
            Menus.Draw();
        }

        void Blend(string shape, int a)
        {
            var s = G.Shape(shape);
            if (s == null || a <= 0) return;
            s.BlitScaled(G.Fb, G.OriginX, 0, 0x10000, 0x10000, 16, Shp.ModeAlpha, a);
        }
    }

    /// <summary>Game state 6 (0x435FB7): MOVIE\GAMEOVER. (not in the PAK, skipped), then back to the title.</summary>
    public sealed class GameOverScene : FixedStepScene
    {
        int _counter;
        protected override void OnEnter() { Root.Sound.StopMusic(); _counter = 1; FadeIn(); }

        protected override void LogicTick()
        {
            if (--_counter < 0) { _counter = int.MaxValue; FadeOutThen(() => Root.Switch(new TitleScene())); }
        }

        protected override void Render() => G.Fb.Clear(0);
    }
}
