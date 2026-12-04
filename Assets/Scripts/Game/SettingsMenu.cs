using Sango2.UI;
using UnityEngine;

namespace Sango2.Game
{
    /// <summary>
    /// Saved settings (registry 0x42FDEA / 0x42FE1C in the original; PlayerPrefs here): music volume 0x48CD20,
    /// sound volume 0x48CD1C (0..255), the MENU\C4 option 0x48CD28 read by scripts (GetOptionC4), and 0x4BD3A0.
    /// </summary>
    public static class Settings
    {
        public static int Music = 128, Sound = 128;   // defaults of 0x486DA8: Status 0, Sound 128, Music 128, Effect 1

        // Port-only display options (the 画面增强 page, EnhanceMenu).
        /// <summary>0 original portraits; 1, 2, 3 the bundled 三国志10 / 11 / 12 packs.</summary>
        public static int Portraits;
        /// <summary>0 xBR (smooth edges), 1 sharp pixels, 2 soft.</summary>
        public static int Upscaler;
        /// <summary>One logic step per display frame at 60 Hz (no periodic double step).</summary>
        public static bool SmoothMotion = true;
        /// <summary>Fill the strips beside 640-wide screens with a blurred extension instead of black.</summary>
        public static bool SideFill = true;

        public static void Load()
        {
            Music = PlayerPrefs.GetInt("sango2.music", 128);
            Sound = PlayerPrefs.GetInt("sango2.sound", 128);
            Script.Natives.OptionC4 = PlayerPrefs.GetInt("sango2.c4", 1);
            Model.Scenario.GlobalOptions = PlayerPrefs.GetInt("sango2.options", 0);
            Portraits = PlayerPrefs.GetInt("sango2.portraits", 0);
            Upscaler = PlayerPrefs.GetInt("sango2.upscaler", 0);
            SmoothMotion = PlayerPrefs.GetInt("sango2.smooth", 1) != 0;
            SideFill = PlayerPrefs.GetInt("sango2.sidefill", 1) != 0;
            ApplyDisplay();
        }

        /// <summary>Pushes the display options to the running game.</summary>
        public static void ApplyDisplay()
        {
            var root = Boot.GameRoot.Instance;
            if (root == null) return;
            root.Data?.SetPortraits(root.Data.Pak.HasPortraitPacks ? Portraits : 0);
            if (root.Display != null) root.Display.Upscaler = Upscaler;
        }

        public static void Save()
        {
            PlayerPrefs.SetInt("sango2.music", Music);
            PlayerPrefs.SetInt("sango2.sound", Sound);
            PlayerPrefs.SetInt("sango2.c4", Script.Natives.OptionC4);
            PlayerPrefs.SetInt("sango2.options", Model.Scenario.GlobalOptions);
            PlayerPrefs.SetInt("sango2.portraits", Portraits);
            PlayerPrefs.SetInt("sango2.upscaler", Upscaler);
            PlayerPrefs.SetInt("sango2.smooth", SmoothMotion ? 1 : 0);
            PlayerPrefs.SetInt("sango2.sidefill", SideFill ? 1 : 0);
            PlayerPrefs.Save();
        }

        public static void Apply(Audio.SoundSystem s)
        {
            if (s == null) return;
            s.MusicVolume = Music / 255f; s.SfxVolume = Sound / 255f;
            s.RefreshMusicVolume();
        }
    }

    /// <summary>Settings (descriptor 0x489B38 at 204,240 231×143, handler 0x41E59C; items 0x41E8C8, 0x41E6B2, 0x41ED1A, 0x41EDBC).</summary>
    sealed class SettingsMenu : Menu
    {
        readonly FixedStepScene _s;
        Gfx G => _s.Gx;

        public SettingsMenu(FixedStepScene s) : base(204, 240, 231, 143)
        {
            _s = s;
            Add(new Volume(this, 0x44, 0x60, 0x9D, 0x10, music: true));
            Add(new Volume(this, 0x44, 0x7A, 0x9D, 0x10, music: false));
            Add(new Toggle(this, 0x49, 0x41, 0x38, 0x13, 1));
            Add(new Toggle(this, 0x90, 0x41, 0x38, 0x13, 0));
        }

        public override void Handle(int msg, MenuSystem ms)
        {
            switch (msg)
            {
                case Msg.Create: Flags |= 6; SlideIn(-600, 0, 0x3C, 0); return;
                case Msg.Tick: Animate(ms); return;
                case Msg.Draw:
                    G.Panel(CurX + 0x30, CurY + 4, 0x8B, 0x27);
                    G.Draw("MENU\\C4", CurX, CurY);
                    return;
                case Msg.CloseRequest:
                    if ((Flags & 8) == 0) { CloseWithSlide(-4, 0, -0x3C, 0, 0xF); Settings.Save(); }
                    return;
            }
            base.Handle(msg, ms);
        }

        /// <summary>C4 on/off buttons 0x41ED1A (sets 1) / 0x41EDBC (sets 0): MENU\C4_C when chosen, else C4_B.</summary>
        sealed class Toggle : MenuItem
        {
            readonly SettingsMenu _m; readonly int _v;
            public Toggle(SettingsMenu m, int x, int y, int w, int h, int v) : base(x, y, w, h) { _m = m; _v = v; }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Draw:
                        _m.G.Draw(Script.Natives.OptionC4 == _v ? "MENU\\C4_C" : "MENU\\C4_B", _m.CurX + 1 + X, _m.CurY + 4 + Y);
                        return;
                    case Msg.Activate: Script.Natives.OptionC4 = _v; return;
                }
                base.Handle(msg, ms);
            }
        }

        /// <summary>
        /// Volume bars 0x41E8C8 (music) / 0x41E6B2 (sound) on the horizontal bar 0x41D9E1: total 0x10F, page 0x10, so
        /// 0..255; arrows and the track step 16; the sound bar plays ACCEPT on each step.
        /// </summary>
        sealed class Volume : MenuItem
        {
            const int Total = 0x10F, Page = 0x10;
            readonly SettingsMenu _m; readonly bool _music;
            bool _dragging; int _dragX, _dragThumb, _thumb;
            public Volume(SettingsMenu m, int x, int y, int w, int h, bool music) : base(x, y, w, h) { _m = m; _music = music; }

            int Value { get => _music ? Settings.Music : Settings.Sound; set { if (_music) Settings.Music = value; else Settings.Sound = value; } }
            int Track => W - 0x24;
            int ThumbLen => Track * Page / Total;
            int ThumbPos => _dragging ? _thumb : Value * Track / Total;

            void Set(int v, bool click)
            {
                if (v < 0) v = 0;
                if (v + Page > Total) v = Total - Page;
                Value = v;
                Settings.Apply(Boot.GameRoot.Instance?.Sound);
                if (click && !_music) Boot.GameRoot.Instance?.Sound.Play("ACCEPT");
            }

            public override void Handle(int msg, MenuSystem ms)
            {
                var g = _m.G;
                switch (msg)
                {
                    case Msg.Draw:
                    {
                        var r = ScreenRect;
                        g.Draw("MENU\\C4_A", _m.CurX + 0x12 + X, _m.CurY + 2 + Y);
                        g.Draw("MENU\\SB_H6", r.X, r.Y);
                        g.Draw("MENU\\SB_H7", r.X + W - 0x12, r.Y);
                        g.PushClip(r.X + 0x12 + ThumbPos, r.Y + 2, ThumbLen, 0xC);
                        g.Draw("MENU\\SB_H0", r.X + 0x12 + ThumbPos, r.Y + 2);
                        g.PopClip();
                        g.Draw("MENU\\SB_H5", r.X + ThumbPos + 0x11 + ThumbLen, r.Y + 2);
                        return;
                    }
                    case Msg.Mouse:
                    {
                        var r = ScreenRect;
                        int x = ms.Event.X - r.X, y = ms.Event.Y - r.Y;
                        if (_dragging)
                        {
                            if (ms.Event.LeftHeld)
                            {
                                _thumb = System.Math.Max(0, System.Math.Min(Track - ThumbLen, _dragThumb + x - _dragX));
                                return;
                            }
                            _dragging = false;   // 0x10000 on release
                            int v = (_thumb + Track / (Total * 2)) * Total / Track;
                            if (_thumb + ThumbLen == Track) v = Total - Page;
                            Set(v, false);
                            return;
                        }
                        if (!ms.Event.LeftClick || y < 0 || y >= H || x < 0 || x >= W) return;
                        if (x < 0x12) Set(Value - 0x10, true);
                        else if (x >= W - 0x12) Set(Value + 0x10, true);
                        else if (x < ThumbPos + 0x12) Set(Value - 0x10, true);
                        else if (x < ThumbPos + 0x12 + ThumbLen) { _dragging = true; _dragX = x; _dragThumb = _thumb = ThumbPos; }
                        else Set(Value + 0x10, true);
                        return;
                    }
                }
                base.Handle(msg, ms);
            }
        }
    }
}
