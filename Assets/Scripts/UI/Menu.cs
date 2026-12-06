using System.Collections.Generic;
using Sango2.Data;

namespace Sango2.UI
{
    /// <summary>Messages of the original menu system (sent to menus and their items).</summary>
    public static class Msg
    {
        public const int Create = 1, Draw = 2, Activate = 4, Tick = 8, Key = 0x10, Closed = 0x20,
            HoverIn = 0x40, HoverOut = 0x80, Mouse = 0x200, CloseRequest = 0x400, Cancel = 0x80000, Resumed = 0x100000,
            SlideBack = 0x20000, SlideAway = 0x40000;
    }

    /// <summary>One pointer/key event, as the original's input record (left/right click, position, Esc).</summary>
    public struct InputEvent
    {
        public int X, Y;
        public bool LeftClick, RightClick, Escape, Space;
        public bool Moved;      // 0x40000000: pointer position update (hover)
        public bool LeftHeld;   // 1: left button held (scrollbar thumb drag)
        public bool LeftDown;   // the press that starts a hold (sliders grab on it, so press-and-drag works on touch)
    }

    /// <summary>
    /// A clickable area of a menu (the original's 0x38-byte item: x, y, w, h, flags, handler, parent, param),
    /// with coordinates relative to its menu.
    /// </summary>
    public class MenuItem
    {
        public int X, Y, W, H;
        public int Flags;
        public int Param;          // item-specific value (e.g. scenario index)
        public Menu Parent;

        public MenuItem(int x, int y, int w, int h, int param = 0) { X = x; Y = y; W = w; H = h; Param = param; }

        /// <summary>Screen rectangle clipped to the parent's size (original 0x41CDAA).</summary>
        public RectI ScreenRect
        {
            get
            {
                var p = Parent;
                int w = p.W < X + W ? p.W - X : W;
                int h = p.H < Y + H ? p.H - Y : H;
                return new RectI(p.CurX + X, p.CurY + Y, w, h);
            }
        }

        public bool Contains(int x, int y)
        {
            var r = ScreenRect;
            return r.X < x && x < r.X + r.W && r.Y < y && y < r.Y + r.H;
        }

        /// <summary>
        /// Port: true while a drag that started on this item is in progress. The menu keeps sending it the pointer even
        /// when the finger has moved off it onto a neighbour (a thumb drag drifts off a thin bar on a touch screen).
        /// </summary>
        public virtual bool Capturing => false;

        public bool IsSelected => Parent != null && Parent.Selected >= 0 && Parent.Selected < Parent.Items.Count && Parent.Items[Parent.Selected] == this;

        /// <summary>Default item behaviour (0x41D160): a left click inside the item activates it.</summary>
        public virtual void Handle(int msg, MenuSystem ms)
        {
            if (msg == Msg.Mouse && ms.Event.LeftClick && Contains(ms.Event.X, ms.Event.Y)) Handle(Msg.Activate, ms);
        }
    }

    public struct RectI
    {
        public int X, Y, W, H;
        public RectI(int x, int y, int w, int h) { X = x; Y = y; W = w; H = h; }
    }

    /// <summary>A menu / window (the original's menu descriptor). Coordinates are in the 640×480 layout.</summary>
    public class Menu
    {
        public int X, Y, W, H;
        public int CurX, CurY;              // position while open (menus can slide)
        public int Flags;                   // 1 = hidden, 2 = ticks while stacked, 4 = gets input while stacked, 8 = closing
        public int Selected;                // descriptor dword[8]; persists across opens like the original
        public int InitialSelected { set => Selected = value; }
        public int LastTick;
        public readonly List<MenuItem> Items = new List<MenuItem>();

        public Menu(int x, int y, int w, int h) { X = x; Y = y; W = w; H = h; }

        // Slide animation (0x427034 / 0x42709C / 0x42711F): an offset from (X, Y) that converges or flies off.
        int _offX, _offY, _velX, _velY, _slideFrames;
        bool _slidingIn, _slidingOut;

        internal void ResetSlide() { _offX = _offY = _velX = _velY = _slideFrames = 0; _slidingIn = _slidingOut = false; }

        /// <summary>Moves the menu (0x41BED5).</summary>
        public void MoveTo(int x, int y) { X = x; Y = y; CurX = x; CurY = y; }

        /// <summary>Start at (X+dx, Y+dy) and move back to (X, Y) at speed (vx, vy), slowing down near the end.</summary>
        public void SlideIn(int dx, int dy, int vx, int vy)
        {
            _offX = dx; _offY = dy; _velX = vx; _velY = vy;
            _slidingIn = true; _slidingOut = false;
            CurX = X + _offX; CurY = Y + _offY;
        }

        /// <summary>Accelerate away for <paramref name="frames"/> ticks; the menu closes afterwards if it is closing (flag 8).</summary>
        public void SlideOut(int dx, int dy, int vx, int vy, int frames)
        {
            if (_offX == 0) _offX = dx;
            if (_offY == 0) _offY = dy;
            _velX = vx; _velY = vy; _slideFrames = frames;
            _slidingOut = true; _slidingIn = false;
            CurX = X + _offX; CurY = Y + _offY;
        }

        /// <summary>Per-tick slide update; call from the menu's Tick handler.</summary>
        public void Animate(MenuSystem ms)
        {
            if (_slidingIn)
            {
                if ((ms.Frame & 1) != 0)
                {
                    _offX = SlideInStep(_offX, _velX);
                    _offY = SlideInStep(_offY, _velY);
                }
            }
            else if (_slidingOut && _slideFrames > 0)
            {
                _offX = SlideOutStep(_offX, _velX);
                _offY = SlideOutStep(_offY, _velY);
            }
            CurX = X + _offX; CurY = Y + _offY;
            _slideFrames--;
            if (_slideFrames < 1 && (Flags & 8) != 0) ms.Close(this);
        }

        static int SlideInStep(int off, int vel)
        {
            if (System.Math.Abs(vel) < System.Math.Abs(off >> 1)) return off + vel;
            return off == -1 ? 0 : off >> 1;
        }

        static int SlideOutStep(int off, int vel)
        {
            int step = off != 0 ? off : System.Math.Sign(vel);
            return System.Math.Abs(vel) < System.Math.Abs(step) ? off + vel : off + step;
        }

        /// <summary>Starts closing with a slide-out instead of closing at once (the common 0x400 handling).</summary>
        protected void CloseWithSlide(int dx, int dy, int vx, int vy, int frames = 15)
        {
            if ((Flags & 8) != 0) return;
            Flags |= 8;
            SlideOut(dx, dy, vx, vy, frames);
        }

        public T Add<T>(T item) where T : MenuItem { item.Parent = this; Items.Add(item); return item; }

        /// <summary>Index of the topmost item under (x, y), or -1 (0x41CEEB).</summary>
        public int HitTest(int x, int y)
        {
            for (int i = Items.Count - 1; i >= 0; i--) if (Items[i].Contains(x, y)) return i;
            return -1;
        }

        /// <summary>Default menu behaviour (0x41CFCA): hover tracking, right click / Esc cancels, cancel closes.</summary>
        public virtual void Handle(int msg, MenuSystem ms)
        {
            switch (msg)
            {
                case Msg.Mouse:
                {
                    int hit = HitTest(ms.Event.X, ms.Event.Y);
                    if (hit != -1 && hit != Selected)
                    {
                        if (Selected >= 0 && Selected < Items.Count) Items[Selected].Handle(Msg.HoverOut, ms);
                        Selected = hit;
                        Items[hit].Handle(Msg.HoverIn, ms);
                    }
                    if (ms.Event.RightClick) ms.Broadcast(this, Msg.Cancel);
                    break;
                }
                case Msg.Key:
                    if (ms.Event.Escape) ms.Broadcast(this, Msg.Cancel);
                    break;
                case Msg.CloseRequest:
                    ms.Close(this);
                    break;
                case Msg.Cancel:
                    ms.Broadcast(this, Msg.CloseRequest);
                    break;
            }
        }
    }

    /// <summary>
    /// The menu stack (original 0x41C889 open, 0x41CBB3 close, 0x41C24E tick, 0x41C5FD mouse, 0x41C08A draw).
    /// One menu is current; opening another pushes it (max 16). Opens/closes requested while menus are
    /// being ticked or receive input are deferred until that pass ends, like the original.
    /// </summary>
    public sealed class MenuSystem
    {
        public Menu Current { get; private set; }
        readonly List<Menu> _stack = new List<Menu>();
        readonly List<(Menu menu, bool open)> _deferred = new List<(Menu, bool)>();
        bool _inPass;
        int _tick;
        public int TickCount => _tick;
        /// <summary>Logic-step counter (DAT_004A79C4, 0x468720), advanced after every game-state tick.</summary>
        public int Frame;
        public InputEvent Event;

        public IReadOnlyList<Menu> Stack => _stack;
        public bool Any => Current != null;

        public void Open(Menu m)
        {
            if (m == Current) return;
            if (_inPass) { _deferred.Add((m, true)); return; }
            if (Current != null)
            {
                if (_stack.Count >= 16) throw new System.InvalidOperationException("Menu overflow");
                _stack.Add(Current);
            }
            Current = m;
            m.Flags = 0;
            m.ResetSlide();
            m.CurX = m.X; m.CurY = m.Y;
            foreach (var it in m.Items) it.Parent = m;
            m.Handle(Msg.Create, this);
            if (Current != m) return;
            foreach (var it in m.Items)
            {
                it.Handle(Msg.Create, this);
                if (Current != m) return;
            }
        }

        public void Close(Menu m)
        {
            if (m == null || Current == null) return;
            if (_inPass) { _deferred.Add((m, false)); return; }
            if (m == Current)
            {
                Broadcast(m, Msg.Closed);
                if (_stack.Count == 0) { Current = null; return; }
                Current = _stack[_stack.Count - 1];
                _stack.RemoveAt(_stack.Count - 1);
                Broadcast(Current, Msg.Resumed);
            }
            else if (_stack.Remove(m))
            {
                Broadcast(m, Msg.Closed);
            }
        }

        /// <summary>Closes every menu (used when the game changes state).</summary>
        public void CloseAll()
        {
            while (Current != null) Close(Current);
        }

        /// <summary>Sends a message to every item of a menu, then to the menu (0x41CAB5).</summary>
        public void Broadcast(Menu m, int msg)
        {
            if (m == null) return;
            foreach (var it in m.Items.ToArray()) it.Handle(msg, this);
            m.Handle(msg, this);
        }

        /// <summary>Per-logic-tick update.</summary>
        public void Tick()
        {
            _tick++;
            var cur = Current;
            if (cur == null) return;
            cur.LastTick = _tick;
            cur.Handle(Msg.Tick, this);
            if (Current == cur)
                foreach (var it in cur.Items.ToArray())
                {
                    it.Handle(Msg.Tick, this);
                    if (Current != cur) break;
                }
            BeginPass();
            for (int i = _stack.Count - 1; i >= 0; i--)
            {
                var m = _stack[i];
                if ((m.Flags & 2) == 0 || m.LastTick == _tick) continue;
                m.LastTick = _tick;
                m.Handle(Msg.Tick, this);
                foreach (var it in m.Items.ToArray()) it.Handle(Msg.Tick, this);
            }
            EndPass();
        }

        /// <summary>Delivers a pointer event: current menu, then its hovered item, then stacked menus with flag 4.</summary>
        public void Input(InputEvent e, int msg = Msg.Mouse)
        {
            _tick++;
            Event = e;
            var cur = Current;
            if (cur == null) return;
            cur.LastTick = _tick;
            cur.Handle(msg, this);
            if (cur == Current && msg == Msg.Mouse)
                for (int i = 0; i < cur.Items.Count; i++)
                    if (cur.Items[i].Capturing) { cur.Selected = i; break; }   // a drag keeps the input
            if (cur == Current && cur.Selected >= 0 && cur.Selected < cur.Items.Count)
                cur.Items[cur.Selected].Handle(msg, this);
            if ((cur.Flags & 0x10) != 0) return;   // a modal current menu keeps input from stacked menus
            BeginPass();
            for (int i = _stack.Count - 1; i >= 0; i--)
            {
                var m = _stack[i];
                if ((m.Flags & 4) == 0 || m.LastTick == _tick) continue;
                m.LastTick = _tick;
                m.Handle(msg, this);
                foreach (var it in m.Items.ToArray()) it.Handle(msg, this);
            }
            EndPass();
        }

        /// <summary>Draws stacked menus bottom to top, then the current one (0x41C08A).</summary>
        public void Draw()
        {
            foreach (var m in _stack.ToArray()) DrawMenu(m);
            if (Current != null) DrawMenu(Current);
        }

        void DrawMenu(Menu m)
        {
            if ((m.Flags & 1) != 0) return;
            m.Handle(Msg.Draw, this);
            foreach (var it in m.Items.ToArray()) it.Handle(Msg.Draw, this);
        }

        void BeginPass() => _inPass = true;

        void EndPass()
        {
            _inPass = false;
            var ops = _deferred.ToArray();
            _deferred.Clear();
            foreach (var (m, open) in ops) { if (open) Open(m); else Close(m); }
        }
    }
}
