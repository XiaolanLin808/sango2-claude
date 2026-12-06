using System;
using Sango2.Data;
using Sango2.Game.Battle.Engine;
using Sango2.Game.Engine;
using Sango2.Game.Model;
using Sango2.UI;
using T = Sango2.Game.Battle.BattleCommandTables;

namespace Sango2.Game.Battle
{
    /// <summary>
    /// Battle commands (SPEC_BATTLE Part 5 CMD): the order handlers of table 0x48EE78, the fixed commands
    /// (保護主將, 武將技, 武將出擊, 主將後退/待機, 全軍撤退), 全軍突擊 0x4448B2 and the AI helpers, plus the command menu
    /// 0x48F3F8, the skill list 0x48F618 and the skill info panel 0x48F678. The player always commands Side0.
    /// </summary>
    public static class BattleCommand
    {
        static SideRec S => Battlefield.Side0;

        static void Set(SideRec s, int g, int v) => Battlefield.SetGroupOrder(s, g, v);

        public static bool EnA(SideRec s) => (s.Cmd & 0xD) == 0 && s.Alive > 0;
        public static bool EnB(SideRec s) => (s.Cmd & 0x5) == 0 && s.Alive > 0;

        /// <summary>The 18 order handlers, by the code BattleCommandTables.OrderFn stores: (enabled?, execute).</summary>
        public static bool OrderEnabled(int code, SideRec s)
        {
            switch (code)
            {
                case 0: case 1: case 2: case 3: case 4: case 11: case 12: case 13: case 14: case 15: case 16: return EnA(s);
                default: return EnB(s);
            }
        }

        public static void OrderExecute(int code, SideRec s)
        {
            switch (code)
            {
                case 0: Set(s, 1, 1); break;                                              // 0x4449A9
                case 1: Set(s, 1, 2); s.Advance64 = 0; break;                             // 0x4449EA
                case 2: Set(s, 1, 5); s.Advance64 = 0; break;                             // 0x444A35
                case 3: Set(s, 1, 6); s.Advance64 = 0; break;                             // 0x444A80
                case 4: Set(s, 0x101, 0); break;                                          // 0x444ACB 全軍待機
                case 5: Charge(s); break;                                                 // 0x444B0F 全軍突擊
                case 6: Set(s, 3, 1); break;                                              // 0x444CCF
                case 7: Set(s, 4, 1); break;                                              // 0x444D10
                case 8: Set(s, 5, 1); break;                                              // 0x444D51
                case 9: Set(s, 2, 1); break;                                              // 0x444D92
                case 10: Set(s, 1, 2); Set(s, 5, 2); Set(s, 2, 2); break;                 // 0x444E36
                case 11: Set(s, 1, 6); Set(s, 3, 6); Set(s, 4, 6); s.Advance64 = 0; break; // 0x444EEB
                case 12: Set(s, 1, 2); break;                                             // 0x444F58
                case 13: Set(s, 1, 3); break;                                             // 0x444F99
                case 14: Set(s, 1, 4); break;                                             // 0x444FDA
                case 15: Set(s, 2, 1); break;                                             // 0x44501B 伏軍攻擊
                case 16: Set(s, 3, 1); Set(s, 4, 1); break;                               // 0x44505C 左右前進
                case 17: Set(s, 1, 2); Set(s, 5, 2); break;                               // 0x444E99
            }
        }

        static int Row => Math.Max(0, Math.Min(32, War.Form[0]));
        public static int OrderCode(int row, int slot) => T.OrderFn[row * 6 + slot];
        public static byte[] OrderLabel(int row, int slot) => T.OrderLabel[row * 6 + slot];

        /// <summary>0x4448B2 全軍突擊: script 59, every soldier group charges.</summary>
        public static void Charge(SideRec side)
        {
            Script.Vm.G[5] = Script.Val.Int(side != Battlefield.Side0 ? 1 : 0);   // 0x4A688C
            Script.Vm.G[2] = Script.Val.Int(Objects.IdOf(side.Obj));               // 0x4A6880
            Battlefield.FirstTick = 1;                                             // 0x4A6664
            Script.Vm.Run(0, 0x3B);
            Set(side, 0x101, 7);
            side.Cmd |= SideCmd.AllOut;
            side.AllOutTime = Battlefield.FrameCounter();   // [I] GetTickCount·1024/1000 kept in ticks (see BattleAi)
            side.Advance64 = 0;
        }

        /// <summary>0x444C37(2) 保護主將.</summary>
        public static void Protect(SideRec s) { Set(s, 0x101, 9); s.Advance64 = 0; s.Cmd |= SideCmd.Protect; }

        /// <summary>0x445282 主將後退 / 主將待機.</summary>
        public static void ToggleGeneralBack(SideRec s)
        {
            if ((s.Cmd & SideCmd.HoldBack) == 0) { Set(s, 0, 2); s.Cmd |= SideCmd.HoldBack; }
            else CombatObjects.ResetOrders(s);
        }

        /// <summary>0x444BA6 武將出擊 enable: not when the own soldier in front of the general is waiting.</summary>
        public static bool CanSortie(SideRec s)
        {
            if ((s.Cmd & SideCmd.Withdraw) != 0) return false;
            var c = Grid.CellUnit(s.X - 1, s.Y);
            return c == null || c.Side != s || c.Order != 0;
        }

        public static void Sortie(SideRec s) { Set(s, 0, 1); s.Cmd = (s.Cmd & ~SideCmd.HoldBack) | SideCmd.Sortie; }

        /// <summary>0x444B4C 全軍撤退 enable.</summary>
        public static bool CanWithdraw(SideRec s) => (s.Cmd & SideCmd.Withdraw) == 0 && (s.Caps & SideCap.NoRetreat) == 0;

        public static void Withdraw(SideRec s) { CombatObjects.Rout(s); s.Advance64 = 0; s.Cmd |= SideCmd.Withdraw; }

        // ---- AI helpers -----------------------------------------------------------------------------------------

        /// <summary>0x44489B.</summary>
        public static void AiAdvance(SideRec s, int g) => Set(s, g, 1);
        /// <summary>0x44493D: withdraw once.</summary>
        public static void AiWithdraw(SideRec s) { if ((s.Cmd & SideCmd.Withdraw) == 0) Withdraw(s); }
        /// <summary>0x44497F: general sortie (does not clear 0x10).</summary>
        public static void AiSortie(SideRec s) { Set(s, 0, 1); s.Cmd |= SideCmd.Sortie; }

        // ---- menus ----------------------------------------------------------------------------------------------

        static Gfx _g;
        static int _skillShown;   // 0x4A8A34

        public static void Open(Gfx g, MenuSystem ms)
        {
            _g = g;
            ms.Open(new CommandMenu(g));
        }

        /// <summary>0x41DEF3 item text with the enabled/disabled colour pairs of this part.</summary>
        sealed class Item : MenuItem
        {
            readonly Func<byte[]> _label;
            readonly Func<bool> _enabled;
            readonly Action<MenuSystem> _exec;
            readonly bool _closeAfter;   // false: the command opens a dialog and closes the menu itself when confirmed
            public Item(int y, Func<byte[]> label, Func<bool> enabled, Action<MenuSystem> exec, int x = 16, int w = 100, int h = 30, bool closeAfter = true)
                : base(x, y, w, h) { _label = label; _enabled = enabled; _exec = exec; _closeAfter = closeAfter; }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Draw:
                    {
                        var lab = _label(); if (lab == null) return;
                        var m = Parent; var r = ScreenRect;
                        _g.PushClip(m.CurX, m.CurY, m.W, m.H); _g.PushClip(r.X, r.Y, r.W, r.H);
                        bool on = _enabled(), hi = IsSelected;
                        ushort c = on ? (hi ? Gfx.Highlight : Gfx.White) : Gfx.Grey;
                        ushort sh = on ? (hi ? Gfx.HighlightShadow : Gfx.Grey) : (ushort)0x2104;
                        _g.Text(r.X, r.Y, lab, c, sh);
                        _g.PopClip(); _g.PopClip();
                        return;
                    }
                    case Msg.Activate:
                        if (_enabled()) { _exec(ms); if (_closeAfter) ms.Broadcast(Parent, Msg.CloseRequest); }
                        return;
                }
                base.Handle(msg, ms);
            }
        }

        /// <summary>0x48F3F8 / 0x444667.</summary>
        sealed class CommandMenu : Menu
        {
            readonly Gfx G;
            public CommandMenu(Gfx g) : base(528, 0, 112, 351)
            {
                G = g;
                int[] ys = { 50, 77, 104, 131, 158, 185, 212, 239, 266, 293, 320 };
                for (int k = 0; k < 5; k++) AddOrder(ys[k], k);
                Add(new Item(ys[5], () => T.Protect, () => Battlefield.CanProtectGeneral(S), _ => Protect(S)));
                AddOrder(ys[6], 5);
                Add(new Item(ys[7], () => T.Skill, () => Battlefield.CanAutoSkill(S), OpenSkills));
                Add(new Item(ys[8], () => T.Sortie, () => CanSortie(S), _ => Sortie(S)));
                Add(new Item(ys[9], () => Battlefield.CanGeneralHold(S) && (S.Cmd & SideCmd.HoldBack) != 0 ? T.GenWait : T.GenBack,
                    () => Battlefield.CanGeneralHold(S), _ => ToggleGeneralBack(S)));
                Add(new Item(ys[10], () => T.Withdraw, () => CanWithdraw(S), ConfirmWithdraw, closeAfter: false));
            }

            /// <summary>
            /// Port: 全軍撤退 ends the battle for the whole army, so it asks first (the game's own Yes/No dialog).
            /// No leaves the command menu open; Yes withdraws and closes it.
            /// </summary>
            void ConfirmWithdraw(MenuSystem ms)
            {
                var d = new ConfirmDialog(G, n => Sango2.Boot.GameRoot.Instance?.Sound.Play(n));
                d.OnYes = () => { if (CanWithdraw(S)) Withdraw(S); ms.Broadcast(this, Msg.CloseRequest); };
                ms.Open(d);
                d.MoveTo(432, 288);   // beside the command menu, level with the 全軍撤退 line
            }

            void AddOrder(int y, int slot) =>
                Add(new Item(y, () => OrderLabel(Row, slot), () => OrderEnabled(OrderCode(Row, slot), S), _ => OrderExecute(OrderCode(Row, slot), S)));

            static void OpenSkills(MenuSystem ms)
            {
                ms.Open(new SkillList(_g));
                ms.Open(new SkillInfo(_g));
            }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create: Flags |= 2; SlideIn(400, 0, -60, 0); return;
                    case Msg.Draw:
                        G.Panel(CurX + 4, CurY + 4, 104, 30); G.Panel(CurX + 4, CurY + 44, 104, 296);
                        G.Draw("MENU\\E1_B", CurX, CurY);
                        return;
                    case Msg.Tick: Animate(ms); return;
                    case Msg.CloseRequest: if ((Flags & 8) == 0) CloseWithSlide(4, 0, 40, 0, 0xF); return;
                }
                base.Handle(msg, ms);
            }
        }

        static General Gen => S.Gen;
        static int Learned(int k) => Gen == null ? 0 : (sbyte)Gen.Skills[k];

        /// <summary>0x40821D: a 2-character name is spaced " A  B", a 3-character one " ABC".</summary>
        public static byte[] PadName(byte[] n)
        {
            if (n == null) return null;
            int len = Array.IndexOf(n, (byte)0); if (len < 0) len = n.Length;
            if (len == 4) return new byte[] { 0x20, n[0], n[1], 0x20, 0x20, n[2], n[3] };
            var r = new byte[len + (len == 6 ? 1 : 0)];
            if (len == 6) { r[0] = 0x20; Array.Copy(n, 0, r, 1, 6); } else Array.Copy(n, r, len);
            return r;
        }

        /// <summary>0x48F618 / 0x445782: the general's eight learned skills.</summary>
        sealed class SkillList : Menu
        {
            readonly Gfx G;
            public SkillList(Gfx g) : base(528, 25, 112, 301)
            {
                G = g;
                for (int k = 0; k < 8; k++)
                {
                    int kk = k;
                    Add(new Item(50 + 26 * k,
                        () => Learned(kk) == 0 ? null : PadName(Session.Db?.Magic[Learned(kk) & 0x7F]?.Name),
                        () => Learned(kk) != 0 && Gen != null && Battlefield.CanAffordMagic(Gen, Learned(kk)),
                        ms => { CloseOthers(ms); Battlefield.CastMagic(S, Gen, Learned(kk)); },
                        18, 150, 26) { Param = k });
                }
            }

            static void CloseOthers(MenuSystem ms)
            {
                var all = new System.Collections.Generic.List<Menu>(ms.Stack);
                if (ms.Current != null) all.Add(ms.Current);
                foreach (var m in all)
                    if (m is CommandMenu || m is SkillInfo) ms.Broadcast(m, Msg.CloseRequest);
            }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create: Flags |= 6; SlideIn(400, 0, -60, 0); _skillShown = Learned(Math.Max(0, Math.Min(7, Selected))); return;
                    case Msg.Draw:
                        G.Panel(CurX + 4, CurY + 4, 104, 30); G.Panel(CurX + 4, CurY + 44, 104, 214);
                        G.Draw("MENU\\E1_C", CurX, CurY);
                        return;
                    case Msg.Tick: Animate(ms); _skillShown = Learned(Math.Max(0, Math.Min(7, Selected))); return;
                    case Msg.CloseRequest: if ((Flags & 8) == 0) CloseWithSlide(4, 0, 40, 0, 0xF); return;
                }
                base.Handle(msg, ms);
            }
        }

        /// <summary>0x48F678 / 0x44590A.</summary>
        sealed class SkillInfo : Menu
        {
            readonly Gfx G;
            public SkillInfo(Gfx g) : base(4, 220, 241, 73) { G = g; }

            public override void Handle(int msg, MenuSystem ms)
            {
                switch (msg)
                {
                    case Msg.Create: Flags |= 6; SlideIn(-400, 0, 60, 0); return;
                    case Msg.Draw:
                    {
                        int x = CurX, y = CurY;
                        G.Panel(x + 4, y + 4, 233, 65);
                        G.Draw("MENU\\E1_D", x, y);
                        var md = _skillShown == 0 ? null : Session.Db?.Magic[_skillShown & 0x7F];
                        if (md == null)
                        {
                            G.Text(x + 10, y + 13, T.TargetBare, Gfx.White, Gfx.Grey);
                            G.Text(x + 10, y + 43, T.CostBare, Gfx.White, Gfx.Grey);
                        }
                        else
                        {
                            var tn = (uint)md.Active < 9 ? T.TargetName[md.Active] : new byte[0];
                            G.Text(x + 10, y + 13, Fmt(T.TargetFmt, tn), Gfx.White, Gfx.Grey);
                            G.Text(x + 10, y + 43, Fmt(T.CostFmt, System.Text.Encoding.ASCII.GetBytes(md.MP.ToString().PadLeft(2))), Gfx.White, Gfx.Grey);
                        }
                        return;
                    }
                    case Msg.Tick: Animate(ms); return;
                    case Msg.CloseRequest: if ((Flags & 8) == 0) CloseWithSlide(-4, 0, -40, 0, 0xF); return;
                }
                base.Handle(msg, ms);
            }
        }

        /// <summary>Replaces the one %s / %2d in a Big5 format with arg.</summary>
        static byte[] Fmt(byte[] fmt, byte[] arg)
        {
            int i = 0;
            for (; i < fmt.Length - 1; i++) if (fmt[i] == '%' && fmt[i + 1] < 0x80) break;
            if (i >= fmt.Length - 1) return fmt;
            int j = i + 1; while (j < fmt.Length && (fmt[j] < 'a' || fmt[j] > 'z')) j++;
            var r = new byte[i + arg.Length + Math.Max(0, fmt.Length - j - 1)];
            Array.Copy(fmt, r, i); Array.Copy(arg, 0, r, i, arg.Length);
            if (j + 1 < fmt.Length) Array.Copy(fmt, j + 1, r, i + arg.Length, fmt.Length - j - 1);
            return r;
        }
    }
}
