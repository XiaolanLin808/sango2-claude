namespace Sango2.UI
{
    /// <summary>
    /// The shared confirm dialog (descriptor 0x489D80, 68×59, handler 0x41F5A9): MENU\BUTTON09 (yes) above
    /// MENU\BUTTON10 (no). Modal (flags 0x12). A close request only marks it; it closes on the next tick.
    /// Yes plays ACCEPT and runs the callback the opener registered with 0x41F706.
    /// </summary>
    public sealed class ConfirmDialog : Menu
    {
        readonly Gfx _g;
        readonly System.Action<string> _sound;
        public System.Action OnYes;   // DAT_004A6498
        bool _closing;                // descriptor dword 9

        public ConfirmDialog(Gfx g, System.Action<string> sound) : base(0, 0, 68, 59)
        {
            _g = g; _sound = sound;
            Add(new Button(0, 0, 0x44, 0x1E, true));
            Add(new Button(0, 0x1E, 0x44, 0x1D, false));
        }

        public override void Handle(int msg, MenuSystem ms)
        {
            switch (msg)
            {
                case Msg.Tick: if (_closing) ms.Close(this); return;
                case Msg.Create: Flags |= 0x12; _closing = false; return;
                case Msg.Draw: return;
                case Msg.CloseRequest: _closing = true; return;
            }
            base.Handle(msg, ms);
        }

        sealed class Button : MenuItem
        {
            readonly bool _yes;
            public Button(int x, int y, int w, int h, bool yes) : base(x, y, w, h) { _yes = yes; }

            public override void Handle(int msg, MenuSystem ms)
            {
                var d = (ConfirmDialog)Parent;
                switch (msg)
                {
                    case Msg.Draw:
                    {
                        // 0x41E07C: clipped to the dialog, B image while the pointer is inside the button.
                        var r = ScreenRect;
                        bool hi = Contains(ms.Event.X, ms.Event.Y);
                        d._g.PushClip(d.CurX, d.CurY, d.W, d.H);
                        d._g.PushClip(r.X, r.Y, r.W, r.H);
                        d._g.Draw(_yes ? (hi ? "MENU\\BUTTON09B" : "MENU\\BUTTON09A") : (hi ? "MENU\\BUTTON10B" : "MENU\\BUTTON10A"), r.X, r.Y);
                        d._g.PopClip(); d._g.PopClip();
                        return;
                    }
                    case Msg.Activate:
                        if (_yes) d._sound?.Invoke("ACCEPT");
                        ms.Broadcast(d, Msg.CloseRequest);
                        if (_yes) d.OnYes?.Invoke();
                        return;
                }
                base.Handle(msg, ms);
            }
        }
    }
}
