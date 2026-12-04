using UnityEngine;

namespace Sango2.Platform
{
    /// <summary>
    /// Mouse-style input in logical coordinates, the way the original game sees it.
    /// Touch mapping: tap = left click; long press (0.45 s without moving) or a two-finger tap
    /// = right click (cancel / info in the original); one-finger drag moves the cursor with the button held,
    /// so the game can scroll maps by dragging.
    /// </summary>
    public sealed class Pointer
    {
        public Vector2Int Pos;
        public bool LeftHeld, LeftDown, LeftUp;   // Down/Up last for exactly one frame
        public bool RightDown;
        /// <summary>A completed tap/click that was not a drag or long press. Scenes act on this.</summary>
        public bool Click;
        public bool Dragging;
        public Vector2Int DragDelta;

        const float LongPress = 0.45f;
        const float DragThresholdPx = 12f;      // screen pixels
        float _touchStart;
        Vector2 _touchOrigin;
        Vector2Int _lastPos;
        bool _longFired, _multi;
        int _injected;

        public void Update(GameDisplay display)
        {
            LeftDown = LeftUp = RightDown = Click = false;
            DragDelta = Vector2Int.zero;
            if (_injected < DevCapture.Clicks.Length && Time.realtimeSinceStartup >= DevCapture.Clicks[_injected].t)
            {
                var c = DevCapture.Clicks[_injected++];
                Pos = new Vector2Int(c.x + (DevCapture.PanelClicks ? (display.Width - 640) / 2 : 0), c.y);
                if (c.right) RightDown = true; else Click = LeftDown = LeftUp = true;
                return;
            }

            if (Input.touchSupported && Input.touchCount > 0 || _multi)
            {
                UpdateTouch(display);
                return;
            }

            Pos = display.ToLogical(Input.mousePosition);
            LeftDown = Input.GetMouseButtonDown(0);
            LeftUp = Input.GetMouseButtonUp(0);
            LeftHeld = Input.GetMouseButton(0);
            RightDown = Input.GetMouseButtonDown(1);
            if (LeftDown) _touchOrigin = Input.mousePosition;
            if (LeftHeld && !LeftDown)
            {
                DragDelta = Pos - _lastPos;
                if (((Vector2)Input.mousePosition - _touchOrigin).magnitude > DragThresholdPx) Dragging = true;
            }
            Click = LeftUp && !Dragging;
            if (!LeftHeld) Dragging = false;
            _lastPos = Pos;
        }

        void UpdateTouch(GameDisplay display)
        {
            if (Input.touchCount >= 2)
            {
                // Two fingers: right click on the first contact, then ignore until all fingers lift.
                if (!_multi) { RightDown = true; Pos = display.ToLogical(Input.GetTouch(0).position); }
                _multi = true;
                LeftHeld = false; Dragging = false;
                return;
            }
            if (Input.touchCount == 0) { _multi = false; LeftHeld = false; Dragging = false; return; }
            if (_multi) return;

            var t = Input.GetTouch(0);
            Pos = display.ToLogical(t.position);
            switch (t.phase)
            {
                case TouchPhase.Began:
                    _touchStart = Time.unscaledTime; _touchOrigin = t.position; _longFired = false;
                    Dragging = false; LeftHeld = true; LeftDown = true;
                    break;
                case TouchPhase.Moved:
                case TouchPhase.Stationary:
                    if (_longFired) break;
                    if (!Dragging && (t.position - _touchOrigin).magnitude > DragThresholdPx) Dragging = true;
                    if (Dragging) DragDelta = Pos - _lastPos;
                    else if (Time.unscaledTime - _touchStart > LongPress)
                    {
                        _longFired = true; RightDown = true; LeftHeld = false;
                    }
                    break;
                case TouchPhase.Ended:
                case TouchPhase.Canceled:
                    LeftHeld = false;
                    if (!_longFired) { LeftUp = true; Click = !Dragging; }
                    Dragging = false;
                    break;
            }
            _lastPos = Pos;
        }
    }
}
