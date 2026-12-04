using Sango2.UI;
using UnityEngine;

namespace Sango2.Game
{
    /// <summary>
    /// 画面增强: the port's own display options (portrait pack, upscaler, smooth motion, side fill), opened from the
    /// title screen. Not in the original, so it is drawn with the game's panel and the system-font text layer;
    /// each row cycles its value on a tap. Closes (and saves) on 返回, right click or Esc.
    /// </summary>
    public sealed class EnhanceMenu : Menu
    {
        const int RowH = 38, Top = 56, PanelW = 320, PanelH = 280;
        static readonly ushort Gold = 0xCD0A, Hover = 0x2945;
        readonly Gfx _g;
        readonly System.Action<string> _sound;

        static readonly string[] Labels = { "武将头像", "画面缩放", "动态平滑", "两侧填充", "返回" };
        static readonly string[] LabelsAscii = { "Portraits", "Upscaler", "Smooth motion", "Side fill", "Back" };
        static readonly string[] PortraitNames = { "原版", "三国志10", "三国志11", "三国志12" };
        static readonly string[] UpscalerNames = { "平滑边缘", "清晰像素", "柔和" };
        static readonly string[] PortraitAscii = { "Original", "RTK10", "RTK11", "RTK12" };
        static readonly string[] UpscalerAscii = { "xBR", "Sharp", "Soft" };

        public EnhanceMenu(Gfx g, System.Action<string> sound) : base((640 - PanelW) / 2, (480 - PanelH) / 2, PanelW, PanelH)
        {
            _g = g; _sound = sound;
            for (int i = 0; i < Labels.Length; i++) Add(new Row(this, i));
        }

        static bool PacksAvailable => Boot.GameRoot.Instance?.Data?.Pak.HasPortraitPacks ?? false;

        static string Value(int row, bool ascii)
        {
            switch (row)
            {
                case 0: return (ascii ? PortraitAscii : PortraitNames)[PacksAvailable ? Settings.Portraits : 0];
                case 1: return (ascii ? UpscalerAscii : UpscalerNames)[Settings.Upscaler];
                case 2: return Settings.SmoothMotion ? (ascii ? "On" : "开") : (ascii ? "Off" : "关");
                case 3: return Settings.SideFill ? (ascii ? "On" : "开") : (ascii ? "Off" : "关");
            }
            return "";
        }

        static void Cycle(int row)
        {
            switch (row)
            {
                case 0: if (PacksAvailable) Settings.Portraits = (Settings.Portraits + 1) % 4; break;
                case 1: Settings.Upscaler = (Settings.Upscaler + 1) % 3; break;
                case 2: Settings.SmoothMotion = !Settings.SmoothMotion; break;
                case 3: Settings.SideFill = !Settings.SideFill; break;
            }
            Settings.ApplyDisplay();
        }

        /// <summary>Draws text at layout coordinates with the system font, or with the game's ASCII font if there is none.</summary>
        void Label(string text, string ascii, int x, int y, Color32 c, ushort c565)
        {
            var d = Boot.GameRoot.Instance.Display;
            if (!d.QueueText(text, _g.OriginX + x, y, 18, c)) _g.Text(x, y + 4, ascii, c565, Gfx.Grey);
        }

        public override void Handle(int msg, MenuSystem ms)
        {
            switch (msg)
            {
                case Msg.Create: Flags |= 6; SlideIn(0, -500, 0, 0x3C); return;
                case Msg.Tick: Animate(ms); return;
                case Msg.Draw:
                    _g.Fill(CurX - 2, CurY - 2, W + 4, H + 4, Gold);
                    _g.Fill(CurX, CurY, W, H, 0);
                    _g.Panel(CurX, CurY, W, H);
                    Label("画面增强", "Display", CurX + W / 2 - 36, CurY + 14, new Color32(240, 205, 120, 255), Gold);
                    return;
                case Msg.CloseRequest:
                    if ((Flags & 8) == 0) { CloseWithSlide(0, -4, 0, -0x3C, 0xF); Settings.Save(); }
                    return;
            }
            base.Handle(msg, ms);
        }

        sealed class Row : MenuItem
        {
            readonly EnhanceMenu _m;
            public Row(EnhanceMenu m, int i) : base(16, Top + i * RowH, PanelW - 32, RowH - 6, i) { _m = m; }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Draw:
                    {
                        var r = ScreenRect;
                        bool hi = ms.Current == _m && Contains(ms.Event.X, ms.Event.Y);
                        if (hi) _m._g.Fill(r.X, r.Y, r.W, r.H, Hover);
                        var white = new Color32(235, 235, 235, 255);
                        if (Param == Labels.Length - 1)
                        {
                            _m.Label(Labels[Param], LabelsAscii[Param], r.X + r.W / 2 - 18, r.Y + 6, white, Gfx.White);
                            return;
                        }
                        _m.Label(Labels[Param], LabelsAscii[Param], r.X + 8, r.Y + 6, white, Gfx.White);
                        _m.Label("◀ " + Value(Param, false) + " ▶", Value(Param, true), r.X + 150, r.Y + 6,
                            new Color32(240, 205, 120, 255), Gold);
                        return;
                    }
                    case Msg.Activate:
                        _m._sound("ACCEPT");
                        if (Param == Labels.Length - 1) ms.Broadcast(_m, Msg.CloseRequest);
                        else Cycle(Param);
                        return;
                }
                base.Handle(msg, ms);
            }
        }
    }
}
