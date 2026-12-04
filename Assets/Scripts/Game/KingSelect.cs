using Sango2.Data;
using Sango2.Game.Model;
using Sango2.UI;

namespace Sango2.Game
{
    /// <summary>
    /// Ruler selection, opened by a scenario button (0x437EDA) inside the title state:
    ///   0x48E220 ruler list  (0,0 200×360,   handler 0x43821E) with list rows 0x4258BB and scrollbar 0x4261DE;
    ///   0x48AD10 city map    (139,0 350×450, handler 0x428231);
    ///   0x48AE40 ruler info  (0,333 640×147, handler 0x4285B2).
    /// Choosing a ruler asks for confirmation (0x489D80) and then starts the game (state 0x48CD50).
    /// </summary>
    public sealed partial class TitleScene
    {
        KingListMenu _kingList;
        KingMapMenu _kingMap;
        KingInfoMenu _kingInfo;
        ConfirmDialog _confirm;
        /// <summary>The ruler shown on the map and in the info panel (DAT_004BD5AC).</summary>
        internal King Shown;

        internal void OpenKingSelect(MenuSystem ms)
        {
            _kingList = _kingList ?? new KingListMenu(this);
            _kingMap = _kingMap ?? new KingMapMenu(this);
            _kingInfo = _kingInfo ?? new KingInfoMenu(this);
            ms.Open(_kingList);
            ms.Open(_kingMap);
            ms.Open(_kingInfo);
        }

        ConfirmDialog Confirm => _confirm = _confirm ?? new ConfirmDialog(G, n => Root.Sound.Play(n));

        /// <summary>0x40975E: the general is the ruler of the king he serves.</summary>
        static bool RulesOwnKing(General g) => g != null && g.King != null && g.King.Ruler == g;

        /// <summary>0x4283A4: the n-th king (used-list order) whose ruler general rules it.</summary>
        static King KingAt(Scenario sc, int n)
        {
            foreach (var k in sc.Kings)
                if (RulesOwnKing(k.Ruler) && --n < 0) return k;
            return null;
        }

        /// <summary>The 0x800 message (confirm callback 0x438207): the player's king is KingByName(ruler name).</summary>
        void StartGame(byte[] rulerName)
        {
            var sc = Session.Scenario;
            Session.Player = sc.KingByName(rulerName);
            if (Session.Player == null) throw new System.InvalidOperationException("ErrorMsg 60");
            Session.State.YearEndPending = true;    // _DAT_004A64FC = 1
            Session.State.AutonomyUsed = false;     // DAT_004A64BC = 0
            Session.State.FirstPalace = true;       // DAT_004A6444 = 1
            // Then game state 3 (descriptor 0x48CD50, handler 0x423973).
            // Leaving the title state fades out (0x437DE7 message 2).
            FadeOutThen(() => Root.Switch(new PalaceScene()));
        }

        /// <summary>Ruler list (0x43821E).</summary>
        sealed class KingListMenu : ListMenu
        {
            readonly TitleScene _t;

            public KingListMenu(TitleScene t) : base(0, 0, 200, 360)
            {
                _t = t;
                Add(new ListRowsItem(t.G, 0x11, 0x38, 0x50, 0x118));
                Add(new ListScrollBarItem(t.G, 0x76, 0x2A, 0x12, 0x11F));
            }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Tick:
                        Animate(ms);
                        _t.Shown = KingAt(Session.Scenario, Sel);
                        return;
                    case Msg.Create:
                    {
                        Flags |= 6;
                        // 0x438179: rulers whose general rules his king and whose king has a Select (music) value.
                        var names = new System.Collections.Generic.List<byte[]>();
                        foreach (var k in Session.Scenario.Kings)
                            if (RulesOwnKing(k.Ruler) && k.Select != 0) names.Add(k.Ruler.Name);
                        Labels = names.ToArray();
                        Disabled = new bool[Labels.Length];
                        Count = Labels.Length;
                        Top = 0; VisibleRows = 9; RowHeight = 0x1E; Sel = 0;
                        SlideIn(-0x96, 0, 0x28, 0);
                        return;
                    }
                    case Msg.Draw:
                        _t.Bg = "MENU\\TITLEBG2";
                        _t.G.Panel(CurX + 4, CurY + 4, 0x84, 0x145);
                        _t.G.Draw("MENU\\C3_B1", CurX, CurY);
                        return;
                    case Msg.Activate:
                    {
                        _t.Root.Sound.Play("ACCEPT");
                        var d = _t.Confirm;
                        ms.Open(d);
                        int sel = Sel;
                        d.OnYes = () => { if (sel >= 0 && sel < Count) _t.StartGame(Labels[sel]); };
                        d.MoveTo(0x96, (Sel - Top) * 0x1E + 0x32);
                        return;
                    }
                    case Msg.CloseRequest:
                        CloseWithSlide(-4, 0, -0x28, 0);
                        return;
                    case Msg.Cancel:
                        // Back to the scenario list (0x80000).
                        ms.Broadcast(this, Msg.CloseRequest);
                        ms.Broadcast(_t._kingMap, Msg.CloseRequest);
                        ms.Broadcast(_t._kingInfo, Msg.CloseRequest);
                        ms.Open(_t._scenario);
                        return;
                }
                base.Handle(msg, ms);
            }
        }

        /// <summary>City map (0x428231 / markers 0x42810F): other rulers' cities are drawn at brightness 8.</summary>
        sealed class KingMapMenu : Menu
        {
            readonly TitleScene _t;
            public KingMapMenu(TitleScene t) : base(139, 0, 350, 450) { _t = t; }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Tick: Animate(ms); return;
                    case Msg.Create: Flags |= 6; SlideIn(400, 0, -0x3C, 0); return;
                    case Msg.Draw:
                    {
                        var g = _t.G;
                        g.Draw("MENU\\D1_1B", CurX, CurY);
                        var shown = _t.Shown;
                        foreach (var c in Session.Scenario.Cities)
                        {
                            if (c.Flags == 1) continue;
                            string shape = c.Flags == 2 ? "MENU\\S02B" : "MENU\\S01B";
                            int x = CurX + 4 + c.X * 0x1EC / 0x500;
                            int y = CurY + 5 + c.Y * 0x192 / 0x3C0;
                            if (shown == null || c.Owner == shown) g.Draw(shape, x, y);
                            else g.DrawLevel(shape, x, y, 8);
                        }
                        return;
                    }
                    case Msg.CloseRequest: CloseWithSlide(4, 0, 0x28, 0); return;
                }
                base.Handle(msg, ms);
            }
        }

        /// <summary>Ruler info panel (0x4285B2): face and six totals.</summary>
        sealed class KingInfoMenu : Menu
        {
            readonly TitleScene _t;
            public KingInfoMenu(TitleScene t) : base(0, 333, 640, 147) { _t = t; }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Tick: Animate(ms); return;
                    case Msg.Create: Flags |= 6; SlideIn(0, 400, 0, -0x50); return;
                    case Msg.Draw:
                    {
                        var g = _t.G;
                        g.Panel(CurX + 4, CurY + 4, 0x84, 0x8B);
                        g.Panel(CurX + 0x8C, CurY + 0x51, 0x1F0, 0x3E);
                        g.Draw("MENU\\C3_B2", CurX, CurY);
                        var k = _t.Shown;
                        if (k == null) return;
                        if (k.Ruler?.Face != null) g.Draw(k.Ruler.Face, CurX + 0x13, CurY + 0xE);
                        int cities = 0, passes = 0, gens = 0, soldiers = 0, pop = 0, money = 0;
                        foreach (var c in k.Cities)                      // 0x409C1D / 0x409C6A / 0x409CAD
                        {
                            if ((c.Flags & 4) != 0) cities++;
                            if ((c.Flags & 2) != 0) passes++;
                            pop += c.Population;
                            money += c.Money;
                        }
                        foreach (var t in k.Troops) money += t.Money;
                        foreach (var ge in k.Generals)                   // 0x409D19 / 0x409D5F
                            if (ge.Status == GenStatus.Employed) { gens++; soldiers += ge.Cavalry + ge.Infantry; }
                        Line(g, 0x92, 0x56, 0, cities);
                        Line(g, 0x92, 0x74, 1, passes);
                        Line(g, 0x13A, 0x56, 2, gens);
                        Line(g, 0x13A, 0x74, 3, soldiers);
                        Line(g, 0x1DC, 0x56, 4, pop);
                        Line(g, 0x1DC, 0x74, 5, money);
                        return;
                    }
                    case Msg.CloseRequest: CloseWithSlide(0, 4, 0, 0x32); return;
                }
                base.Handle(msg, ms);
            }

            void Line(Gfx g, int dx, int dy, int label, int value)
                => g.Text(CurX + dx, CurY + dy, Big5Printf.Format(ExeStrings.KingInfo[label], value), Gfx.White, Gfx.Grey);
        }
    }

    /// <summary>The subset of sprintf the UI strings use: %d and %s (0x46E3B0). Width digits are not supported yet.</summary>
    /// <summary>The C runtime's sprintf over Big5 bytes: %%, %d, %s, %c, %x with optional '-', '0' and width.</summary>
    public static class Big5Printf
    {
        public static byte[] Format(byte[] fmt, params object[] args)
        {
            var o = new System.Collections.Generic.List<byte>(fmt.Length + 8);
            int a = 0;
            for (int i = 0; i < fmt.Length; i++)
            {
                byte b = fmt[i];
                if (b >= 0x81 && i + 1 < fmt.Length) { o.Add(b); o.Add(fmt[++i]); continue; }   // Big5 lead + trail
                if (b != (byte)'%' || i + 1 >= fmt.Length) { o.Add(b); continue; }
                int j = i + 1;
                if (fmt[j] == (byte)'%') { o.Add(b); i = j; continue; }
                bool left = false, zero = false; int width = 0;
                while (j < fmt.Length && (fmt[j] == (byte)'-' || fmt[j] == (byte)'0')) { if (fmt[j] == (byte)'-') left = true; else zero = true; j++; }
                while (j < fmt.Length && fmt[j] >= (byte)'0' && fmt[j] <= (byte)'9') width = width * 10 + fmt[j++] - '0';
                if (j >= fmt.Length) { o.Add(b); continue; }
                byte conv = fmt[j];
                byte[] body;
                var v = a < args.Length ? args[a] : null;
                switch (conv)
                {
                    case (byte)'d': a++; body = System.Text.Encoding.ASCII.GetBytes(System.Convert.ToInt32(v ?? 0).ToString()); break;
                    case (byte)'x': a++; body = System.Text.Encoding.ASCII.GetBytes(System.Convert.ToInt32(v ?? 0).ToString("x")); break;
                    case (byte)'c': a++; body = new[] { (byte)System.Convert.ToInt32(v ?? 0) }; break;
                    case (byte)'s': a++; body = v is byte[] bb ? bb : System.Text.Encoding.ASCII.GetBytes(v?.ToString() ?? "(null)"); break;
                    default: o.Add(b); continue;   // not a conversion: keep the '%' and go on (control codes like %K%)
                }
                int pad = width - body.Length;
                if (pad > 0 && !left) for (int k = 0; k < pad; k++) o.Add(zero && conv != (byte)'s' ? (byte)'0' : (byte)' ');
                o.AddRange(body);
                if (pad > 0 && left) for (int k = 0; k < pad; k++) o.Add((byte)' ');
                i = j;
            }
            return o.ToArray();
        }
    }
}
