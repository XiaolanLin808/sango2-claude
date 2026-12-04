namespace Sango2.UI
{
    /// <summary>
    /// A text menu item (0x41DEF3 ItemText): clipped to the menu and the item rect, white/grey, or the highlight
    /// pair while selected. Activation runs <see cref="OnActivate"/>.
    /// </summary>
    public sealed class LabelItem : MenuItem
    {
        readonly Gfx _g;
        public byte[] Label;
        public System.Action<MenuSystem> OnActivate;
        public System.Func<bool> Enabled;     // null = always; disabled items draw grey and ignore activation
        public int Font = 1;

        public LabelItem(Gfx g, int x, int y, int w, int h, byte[] label, System.Action<MenuSystem> onActivate = null)
            : base(x, y, w, h) { _g = g; Label = label; OnActivate = onActivate; }

        public override void Handle(int msg, MenuSystem ms)
        {
            switch (msg)
            {
                case Msg.Draw:
                {
                    var m = Parent; var r = ScreenRect;
                    _g.PushClip(m.CurX, m.CurY, m.W, m.H);
                    _g.PushClip(r.X, r.Y, r.W, r.H);
                    bool on = Enabled == null || Enabled();
                    bool hi = on && IsSelected;
                    _g.Text(r.X, r.Y, Label, !on ? Gfx.Grey : hi ? Gfx.Highlight : Gfx.White, !on ? (ushort)0x2104 : hi ? Gfx.HighlightShadow : Gfx.Grey, Font);
                    _g.PopClip(); _g.PopClip();
                    return;
                }
                case Msg.Activate:
                    if (Enabled == null || Enabled()) OnActivate?.Invoke(ms);
                    return;
            }
            base.Handle(msg, ms);
        }
    }
}
