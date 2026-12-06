using System;
using Sango2.Game.Model;
using Sango2.UI;

namespace Sango2.Game
{
    /// <summary>
    /// Save menu 0x48AED8 (handler 0x428A22) and load menu 0x48AF38 (handler 0x428CB9), SPEC_WARPREP_SAVE_END 4.6.
    /// Saves go to Application.persistentDataPath/SAVES (the original writes SAVES\ in the game folder).
    /// </summary>
    public static class SaveMenus
    {
        public static string Dir => UnityEngine.Application.persistentDataPath;

        /// <summary>0x433EA8 → 0x433A39: rebuild the scenario of the save, then restore it. False if invalid.</summary>
        public static bool LoadInto(Sango2.Boot.GameData d, int slot)
        {
            int times = SaveGame.TimesOf(Dir, slot);
            if (times < 1 || times > 5) return false;
            var oldSt = Session.State; int oldTimes = Session.Times;
            Session.LoadScenario(d, times);
            if (SaveGame.Load(Dir, slot, Session.State)) { AutoSave.Target = slot; return true; }
            Session.State = oldSt; Session.Times = oldTimes;   // keep playing the current game
            return false;
        }

        public sealed class SlotMenu : ListMenu
        {
            readonly Gfx _g; readonly Action<string> _sound; readonly bool _save, _titleBg, _music;
            public Action OnClose;            // save: 0x4238D9 reopens the palace menus
            public Action<int> OnLoad;        // load: switch to the palace once loaded
            public Action OnCancel;           // load from the title: back to the title menu
            (byte[] label, bool valid)[] _slots = new (byte[], bool)[0];
            ConfirmDialog _confirm;

            public SlotMenu(Gfx g, Action<string> sound, bool save, bool titleBg = false, bool music = false) : base(114, 54, 412, 315)
            {
                _g = g; _sound = sound; _save = save; _titleBg = titleBg; _music = music;
                Add(new Rows(g, 4, 54, 405, 258));
                if (!save && Sango2.Platform.SaveBackup.Available) Add(new ImportButton(0x152, 8, 0x4A, 0x22));   // port: import save files
            }

            void RefreshSlots()
            {
                _slots = SaveGame.Scan(Dir);
                Labels = new byte[_slots.Length][];
                for (int i = 0; i < _slots.Length; i++) Labels[i] = _slots[i].label;
            }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create:
                        Flags |= 6;
                        RefreshSlots();
                        Count = 10; Top = 0; VisibleRows = 10; RowHeight = 0x1A; Sel = 0;
                        SlideIn(_save ? -600 : -400, 0, 60, 0);
                        if (!_save && _music) Sango2.Boot.GameRoot.Instance?.Sound.PlayMusic(3);
                        return;
                    case Msg.Draw:
                        if (_titleBg) _g.Draw("MENU\\TITLEBG2", 0, 0);
                        _g.Panel(CurX + 0x44, CurY + 4, 0x110, 0x27);
                        _g.Draw(_save ? "MENU\\D1_8A" : "MENU\\D1_8B", CurX + 0x40, CurY);
                        _g.Panel(CurX + 0x41, CurY + 0x36, 0x157, 0x101);
                        _g.Draw("MENU\\D1_8C", CurX, CurY + 0x32);
                        return;
                    case Msg.Activate:
                    {
                        if (!HasSelection) return;
                        int slot = Sel;
                        var d = _confirm = _confirm ?? new ConfirmDialog(_g, _sound);
                        d.OnYes = () =>
                        {
                            if (_save)
                            {
                                SaveGame.Save(Dir, slot, Session.State, Session.Times);   // 0x433E68
                                AutoSave.Target = slot;
                                ms.Broadcast(this, Msg.CloseRequest);
                            }
                            else if (_slots[slot].valid)
                            {
                                ms.Broadcast(this, Msg.CloseRequest);
                                OnLoad?.Invoke(slot);
                            }
                        };
                        ms.Open(d);
                        d.MoveTo(0x100, 0x17C);
                        return;
                    }
                    case Msg.Tick: Animate(ms); return;
                    case Msg.Cancel:
                        if (!_save && OnCancel != null) { OnCancel(); return; }
                        break;
                    case Msg.CloseRequest:
                        if ((Flags & 8) != 0) return;
                        CloseWithSlide(-4, 0, -60, 0, 15);
                        OnClose?.Invoke();
                        return;
                }
                base.Handle(msg, ms);
            }

            /// <summary>
            /// Port only (iOS): 匯入存檔 opens the Files picker; the chosen save files go into free slots (see
            /// SaveBackup.PollImport). The label shows the result for a moment.
            /// </summary>
            sealed class ImportButton : MenuItem
            {
                int _note; bool _ok;
                public ImportButton(int x, int y, int w, int h) : base(x, y, w, h) { }

                public override void Handle(int msg, MenuSystem ms)
                {
                    var l = (SlotMenu)Parent;
                    switch (msg)
                    {
                        case Msg.Tick:
                        {
                            int n = Sango2.Platform.SaveBackup.PollImport(Dir);
                            if (n >= 0) { l.RefreshSlots(); _ok = n > 0; _note = 150; }
                            else if (_note > 0) _note--;
                            return;
                        }
                        case Msg.Draw:
                        {
                            var r = ScreenRect;
                            var label = _note > 0 ? (_ok ? PortText.ImportOk : PortText.ImportFail) : PortText.Import;
                            OrigButton.Draw(l._g, r.X, r.Y, r.W, r.H, label, Contains(ms.Event.X, ms.Event.Y), 4);
                            return;
                        }
                        case Msg.Activate:
                            l._sound("ACCEPT");
                            Sango2.Platform.SaveBackup.PickImport();
                            return;
                    }
                    base.Handle(msg, ms);
                }
            }

            /// <summary>The shared list item 0x4252B8: hover selects, a left click activates the menu.</summary>
            sealed class Rows : MenuItem
            {
                readonly Gfx _g;
                public Rows(Gfx g, int x, int y, int w, int h) : base(x, y, w, h) { _g = g; }

                public override void Handle(int msg, MenuSystem ms)
                {
                    var l = (SlotMenu)Parent;
                    switch (msg)
                    {
                        case Msg.Mouse:
                        {
                            var r = ScreenRect;
                            int dx = ms.Event.X - r.X, dy = ms.Event.Y - r.Y;
                            if (dx < 0 || W < dx || dy < 0 || H < dy) return;
                            int row = dy / l.RowHeight;
                            if (row < l.VisibleRows && row + l.Top < l.Count) l.Sel = row + l.Top;
                            if (ms.Event.LeftClick && l.HasSelection) l.Handle(Msg.Activate, ms);
                            return;
                        }
                        case Msg.Draw:
                        {
                            var r = ScreenRect;
                            for (int i = l.Top, n = 0; i < l.Count && n < l.VisibleRows; i++, n++)
                            {
                                bool hi = i == l.Sel && ms.Current == l;
                                _g.Text(r.X, r.Y + l.RowHeight * n + 3, l.Labels[i], hi ? Gfx.Highlight : Gfx.White, hi ? Gfx.HighlightShadow : Gfx.Grey);
                            }
                            return;
                        }
                    }
                }
            }
        }
    }
}
