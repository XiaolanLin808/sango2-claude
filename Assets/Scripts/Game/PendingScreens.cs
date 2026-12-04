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
    /// Game state 1, the strategy map (descriptor 0x48CD58, handler 0x41B94A). Ported next from SPEC_STRATEGY_MAP.md.
    /// </summary>
    sealed class MapScene : FixedStepScene
    {
        protected override void OnEnter() => FadeIn();
        protected override void LogicTick() { }

        protected override void Render()
        {
            G.Fb.Clear(0);
            G.Text(20, 20, $"MAP  year {Session.Scenario?.Year}  timer {Session.Scenario?.YearTimer}", Gfx.White, Gfx.Grey);
        }
    }
}
