using Sango2.Game.Model;
using Sango2.UI;

namespace Sango2.Game.Battle
{
    /// <summary>
    /// Game state 2, the battle (0x48CD60). PLACEHOLDER until SPEC_BATTLE is ported: it only writes the result code
    /// (0x4B4C34) and the timer the war-prep side reads, then returns to war prep, which applies the duel (0x447424).
    /// It must not touch slots, exp or records itself.
    /// </summary>
    public sealed class BattleScene : FixedStepScene
    {
        float _t;
        bool _done;

        protected override void OnEnter() => FadeIn();

        protected override void LogicTick()
        {
            _t += Step;
            if (_done || _t < 1.5f) return;
            _done = true;
            var a = War.Fighter[0]; var b = War.Fighter[1];
            int pa = a.Str + a.Infantry + 2 * a.Cavalry + a.HP / 4, pb = b.Str + b.Infantry + 2 * b.Cavalry + b.HP / 4;
            War.ResultCode = pa * 5 > pb * 6 ? 8 : pa >= pb ? 2 : pb * 5 > pa * 6 ? 4 : 1;   // E captured / E routed / P captured / P routed
            if (Platform.DevCapture.WarPrep) War.ResultCode = 8;   // dev: exercise the capture UI
            War.BattleTimer = -1;
            FadeOutThen(() => Root.Switch(new WarPrepScene()));
        }

        protected override void Render()
        {
            G.Fb.Clear(0);
            G.Text(20, 20, "BATTLE (not ported yet)", Gfx.White, Gfx.Grey);
            if (War.Fighter[0] != null) G.Text(20, 50, War.Fighter[0].Name, Gfx.White, Gfx.Grey);
            if (War.Fighter[1] != null) G.Text(20, 80, War.Fighter[1].Name, Gfx.White, Gfx.Grey);
            G.Text(20, 110, War.TacticText[0], Gfx.White, Gfx.Grey);
            G.Text(20, 140, War.TacticText[1], Gfx.White, Gfx.Grey);
        }
    }
}
