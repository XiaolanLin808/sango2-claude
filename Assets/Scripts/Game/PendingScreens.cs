using Sango2.UI;

namespace Sango2.Game
{
    // Screens reached from the title that are ported in later steps. Each keeps the original's
    // descriptor geometry so the title flow can be exercised end to end in the meantime.

    /// <summary>Load game (descriptor 0x48AF38 at 114,54 412×315, handler 0x428CB9). Save slots: TODO port 0x433D1C.</summary>
    sealed class LoadMenu : Menu
    {
        readonly FixedStepScene _s;
        public LoadMenu(FixedStepScene s) : base(114, 54, 412, 315) { _s = s; }

        public override void Handle(int msg, MenuSystem ms)
        {
            if (msg == Msg.Draw) _s.Gx.Dim(CurX, CurY, W, H);
            base.Handle(msg, ms);
        }
    }

    /// <summary>Settings (descriptor 0x489B38 at 204,240 231×143, handler 0x41E59C). TODO port items 0x41E8C8.. .</summary>
    sealed class SettingsMenu : Menu
    {
        readonly FixedStepScene _s;
        public SettingsMenu(FixedStepScene s) : base(204, 240, 231, 143) { _s = s; }

        public override void Handle(int msg, MenuSystem ms)
        {
            if (msg == Msg.Draw) _s.Gx.Dim(CurX, CurY, W, H);
            base.Handle(msg, ms);
        }
    }

    /// <summary>
    /// Game state 3 (descriptor 0x48CD50, handler 0x423973), entered after choosing a ruler. Ported next
    /// from SPEC_STRATEGY_MAP.md; for now it shows which scenario and ruler were chosen.
    /// </summary>
    sealed class PalaceScene : FixedStepScene
    {
        protected override void OnEnter() => FadeIn();
        protected override void LogicTick() { }

        protected override void Render()
        {
            G.Background("MENU\\TITLEBG2");
            G.Text(20, 20, $"TIMES{Session.Times}.INI", Gfx.White, Gfx.Grey);
            if (Session.Player != null) G.Text(20, 50, Session.Player.Name, Gfx.White, Gfx.Grey);
        }
    }
}
