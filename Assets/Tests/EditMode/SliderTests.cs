using NUnit.Framework;
using Sango2.UI;

namespace Sango2.Tests
{
    /// <summary>Scrollbars follow a press-and-drag (touch), not only a tap on the thumb.</summary>
    public class SliderTests
    {
        static (MenuSystem ms, ListMenu list, ListScrollBarItem bar) Setup()
        {
            var list = new ListMenu(0, 0, 640, 480) { Count = 30, VisibleRows = 9 };
            var bar = list.Add(new ListScrollBarItem(new Gfx(null), 0, 0, 18, 300));
            var ms = new MenuSystem();
            ms.Open(list);
            return (ms, list, bar);
        }

        static void Send(MenuSystem ms, MenuItem it, int y, bool down, bool held, bool click)
        {
            ms.Event = new InputEvent { X = 9, Y = y, LeftDown = down, LeftHeld = held, LeftClick = click, Moved = true };
            it.Handle(Msg.Mouse, ms);
        }

        [Test]
        public void PressOnTrack_GrabsTheThumb_AndHoldDragsIt()
        {
            var (ms, list, bar) = Setup();
            Assert.AreEqual(0, list.Top);
            Send(ms, bar, 150, down: true, held: true, click: false);   // press mid-track, off the thumb
            int jumped = list.Top;
            Assert.Greater(jumped, 0, "thumb jumps under the finger");
            Send(ms, bar, 270, down: false, held: true, click: false);  // drag down
            Assert.Greater(list.Top, jumped, "hold drags");
            int dragged = list.Top;
            Send(ms, bar, 270, down: false, held: false, click: true);  // lift (a tap-length press also reports a click)
            Assert.AreEqual(dragged, list.Top, "the release is not also a page click");
            Send(ms, bar, 40, down: false, held: false, click: false);  // later hover does nothing
            Assert.AreEqual(dragged, list.Top);
        }

        [Test]
        public void Arrows_StillStepOnTap()
        {
            var (ms, list, bar) = Setup();
            Send(ms, bar, 290, down: false, held: false, click: true);  // down arrow
            Assert.AreEqual(1, list.Top);
            Send(ms, bar, 5, down: false, held: false, click: true);    // up arrow
            Assert.AreEqual(0, list.Top);
        }
    }
}
