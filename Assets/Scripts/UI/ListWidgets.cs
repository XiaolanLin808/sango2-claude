namespace Sango2.UI
{
    /// <summary>
    /// A menu that owns a scrolling list (the original stores the list model in the menu descriptor:
    /// +0x24 row height, +0x28 visible rows, +0x2C first visible row, +0x30 entry array with a parallel
    /// enable array at +0x804 (-1 = disabled), +0x34 count, +0x38 selected entry).
    /// </summary>
    public class ListMenu : Menu
    {
        public int RowHeight = 0x1E;
        public int VisibleRows = 9;
        public int Top;
        public int Count;
        public int Sel;
        public byte[][] Labels = System.Array.Empty<byte[]>();
        public bool[] Disabled = System.Array.Empty<bool>();

        public ListMenu(int x, int y, int w, int h) : base(x, y, w, h) { }

        /// <summary>Valid selection (0x41F713).</summary>
        public bool HasSelection => Sel >= 0 && Sel < Count;
    }

    /// <summary>
    /// List rows (item handlers 0x4258BB / 0x425F8A): hover selects the row under the pointer, a click activates
    /// the menu (message 4 to the list menu). Rows draw white/grey, the selection 0xF904/0x8082, disabled 0x8410/0x2104.
    /// Names of 2 Big5 characters are spaced out like "　劉 備" (0x40821D).
    /// </summary>
    public sealed class ListRowsItem : MenuItem
    {
        readonly Gfx _g;
        readonly bool _hoverNeedsMove;   // 0x4258BB requires the move flag; 0x425F8A does not
        public ListRowsItem(Gfx g, int x, int y, int w, int h, bool hoverNeedsMove = true) : base(x, y, w, h)
        { _g = g; _hoverNeedsMove = hoverNeedsMove; }

        ListMenu L => (ListMenu)Parent;

        public override void Handle(int msg, MenuSystem ms)
        {
            var l = L;
            switch (msg)
            {
                case Msg.Mouse:
                {
                    var r = ScreenRect;
                    int dx = ms.Event.X - r.X, dy = ms.Event.Y - r.Y;
                    if (dx < 0 || W < dx || dy < 0 || H < dy) return;
                    int row = dy / l.RowHeight;
                    if ((!_hoverNeedsMove || ms.Event.Moved) && row < l.VisibleRows && (!_hoverNeedsMove || row + l.Top < l.Count))
                        l.Sel = row + l.Top;
                    if (ms.Event.LeftClick) Handle(Msg.Activate, ms);
                    return;
                }
                case Msg.Create: return;
                case Msg.Draw:
                {
                    var r = ScreenRect;
                    int y = r.Y;
                    for (int i = l.Top, n = 0; i < l.Count && n < l.VisibleRows; i++, n++, y += l.RowHeight)
                    {
                        var label = SpaceName(l.Labels[i]);
                        if (l.Disabled.Length > i && l.Disabled[i]) _g.Text(r.X, y, label, 0x8410, 0x2104);
                        else if (i == l.Sel) _g.Text(r.X, y, label, Gfx.Highlight, Gfx.HighlightShadow);
                        else _g.Text(r.X, y, label, Gfx.White, Gfx.Grey);
                    }
                    return;
                }
                case Msg.Activate:
                    if (l.HasSelection) l.Handle(Msg.Activate, ms);
                    return;
            }
            base.Handle(msg, ms);
        }

        /// <summary>0x40821D: 4-byte names become " X  Y" (two Big5 characters spread), 6-byte names get a leading space.</summary>
        public static byte[] SpaceName(byte[] n)
        {
            if (n.Length == 4) return new byte[] { 0x20, n[0], n[1], 0x20, 0x20, n[2], n[3] };
            if (n.Length == 6) { var r = new byte[7]; r[0] = 0x20; System.Array.Copy(n, 0, r, 1, 6); return r; }
            return n;
        }
    }

    /// <summary>
    /// Vertical scrollbar for a list (item 0x4261DE on top of the generic bar 0x41D446): MENU\SB_V0..V7 pieces,
    /// arrows at both ends step one row, clicks on the track page, the thumb can be dragged.
    /// </summary>
    public sealed class ListScrollBarItem : MenuItem
    {
        readonly Gfx _g;
        int _thumbPos, _thumbLen, _value, _page, _total;   // item +0x20, +0x2C, +0x28, +0x24, +0x30
        bool _dragging, _upPressed, _downPressed;
        public override bool Capturing => _dragging;
        int _dragStartY, _dragStartThumb;

        public ListScrollBarItem(Gfx g, int x, int y, int w, int h) : base(x, y, w, h) { _g = g; }

        ListMenu L => (ListMenu)Parent;

        void Setup(int total, int page, int value)   // 0x41D37B
        {
            _total = total < 1 ? 1 : total;
            _page = _total < page ? _total : page;
            _value = value;
            int track = H - 0x30;
            _thumbLen = track * _page / _total;
            _thumbPos = _value * track / _total;
        }

        /// <summary>Re-read count/page/top from the list (message 0x800 to the bar).</summary>
        public void Resync() { var l = L; Setup(l.Count, l.VisibleRows, l.Top); }

        void SetValue(int v)                            // 0x41D405
        {
            if (_dragging) return;
            _value = v;
            _thumbPos = _value * (H - 0x30) / _total;
        }

        public override void Handle(int msg, MenuSystem ms)
        {
            var l = L;
            switch (msg)
            {
                case Msg.Create:
                    Setup(l.Count, l.VisibleRows, l.Top);
                    _dragging = _upPressed = _downPressed = false;
                    return;
                case Msg.Draw:
                {
                    // Refresh from the list (0x800 in the original is sent when the list changes).
                    if (_total != System.Math.Max(1, l.Count)) Setup(l.Count, l.VisibleRows, l.Top);
                    var r = ScreenRect;
                    _g.Draw(_upPressed ? "MENU\\SB_V2" : "MENU\\SB_V6", r.X, r.Y);
                    _g.Draw(_downPressed ? "MENU\\SB_V3" : "MENU\\SB_V7", r.X, r.Y - 0x18 + r.H);
                    _g.PushClip(r.X + 4, r.Y + 0x18 + _thumbPos, 0x12, _thumbLen);
                    _g.Draw("MENU\\SB_V0", r.X + 4, r.Y + 0x18 + _thumbPos);
                    _g.PopClip();
                    _g.PushClip(r.X, r.Y + 0x17, 0x18, H - 0x2E);
                    _g.Draw("MENU\\SB_V1", r.X, r.Y + 0x17);
                    _g.PopClip();
                    _g.Draw("MENU\\SB_V5", r.X + 4, r.Y + 0x18 + _thumbPos + _thumbLen);
                    _upPressed = _downPressed = false;
                    return;
                }
                case Msg.Mouse:
                {
                    var r = ScreenRect;
                    int y = ms.Event.Y - r.Y;
                    if (_dragging)
                    {
                        if (ms.Event.LeftHeld) { DragTo(l, y); return; }
                        int track = H - 0x30;
                        _dragging = false;
                        _value = (_thumbPos + track / (_total << 1)) * _total / track;
                        if (_thumbPos + _thumbLen >= track) _value = _total - _page;
                        if (_value < 0) _value = 0;
                        Changed(l);
                        return;   // the release that ends a drag is not also a click on the track
                    }
                    bool inX = ms.Event.X - r.X >= -6 && ms.Event.X - r.X < W + 6;
                    // Port: the press on the track grabs the thumb (it jumps under the finger when the press is
                    // beside it) and the hold drags it, so a list scrolls by press-and-drag on a touch screen. The
                    // original only grabbed on a click right on the thumb and paged on the rest of the track.
                    if (ms.Event.LeftDown && inX && y >= 0x18 && y < H - 0x18 && _total > _page)
                    {
                        int at = y - 0x18;
                        _dragging = true; _dragStartY = y;
                        _dragStartThumb = at >= _thumbPos && at < _thumbPos + _thumbLen ? _thumbPos : at - _thumbLen / 2;
                        DragTo(l, y);
                        return;
                    }
                    if (ms.Event.LeftClick && inX)
                    {
                        if (y >= 0 && y < 0x18) { StepRows(l, -1); _upPressed = true; }
                        else if (y >= H - 0x18 && y < H) { StepRows(l, 1); _downPressed = true; }
                    }
                    return;
                }
            }
            base.Handle(msg, ms);
        }

        void DragTo(ListMenu l, int y)                 // thumb drag (0x41D446 mouse-held path)
        {
            int track = H - 0x30;
            _thumbPos = y + (_dragStartThumb - _dragStartY);
            if (_thumbPos < 0) { _thumbPos = 0; _value = 0; }
            else if (_thumbPos + _thumbLen < track) _value = (_thumbPos + track / (_total << 1)) * _total / track;
            else { _thumbPos = track - _thumbLen; _value = _total - _page; }
            Changed(l);
        }

        void Changed(ListMenu l)                       // 0x10000 in 0x4261DE
        {
            l.Top = _value;
            if (l.Sel < l.Top) l.Sel = l.Top;
            if (l.Top + l.VisibleRows <= l.Sel) l.Sel = l.Top - 1 + l.VisibleRows;
            SetValue(l.Top);
        }

        void StepRows(ListMenu l, int d)                // 0x1000 / 0x2000 in 0x4261DE
        {
            if (d < 0)
            {
                l.Top = _value - 1;
                if (l.Top < 0) l.Top = 0;
                if (l.Top + l.VisibleRows <= l.Sel) l.Sel = l.Top - 1 + l.VisibleRows;
            }
            else
            {
                l.Top = _value + 1;
                if (l.Count <= l.Top + l.VisibleRows) l.Top = l.Count - l.VisibleRows;
                if (l.Top < 0) l.Top = 0;
                if (l.Sel < l.Top) l.Sel = l.Top;
            }
            SetValue(l.Top);
        }

        void Page(ListMenu l, int d)                    // 0x4000 / 0x8000 in 0x4261DE
        {
            if (d < 0) { _value -= _page; if (_value < 0) _value = 0; }
            else { _value += _page; if (_total < _page + _value) _value = _total - _page; }
            SetValue(_value);
            Changed(l);
        }
    }
}
