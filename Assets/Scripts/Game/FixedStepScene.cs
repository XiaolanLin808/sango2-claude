using Sango2.Boot;
using Sango2.UI;
using UnityEngine;

namespace Sango2.Game
{
    /// <summary>
    /// Base for ported game states. The original runs logic at a fixed step of 17/1024 s (~60 Hz,
    /// at most 16 catch-up steps), then renders once; states get message 3 per tick and 4 per frame.
    /// Also owns the menu system and the palette-style fades (0x46BEE0 fade out, 0x46B580 fade in).
    /// </summary>
    public abstract class FixedStepScene : GameScene
    {
        public const float Step = 17f / 1024f;
        float _acc;
        protected Gfx G;
        internal Gfx Gx => G;
        protected MenuSystem Menus => Root.Menus;
        int _fadeDir;               // -1 fading out, +1 fading in
        System.Action _afterFade;

        public override void Enter()
        {
            G = new Gfx(Root);
            OnEnter();
        }

        protected virtual void OnEnter() { }
        protected abstract void LogicTick();
        protected abstract void Render();

        public override void Tick(float dt)
        {
            _acc += dt;
            int steps = 0;
            while (_acc >= Step && steps < 16)
            {
                _acc -= Step; steps++;
                StepFade();
                if (_fadeDir < 0) continue;          // the original blocks during a fade-out
                DeliverInput();
                LogicTick();
                Menus.Tick();
                Menus.Frame++;
            }
            if (steps == 16) _acc = 0;
            Render();
        }

        void DeliverInput()
        {
            var p = Root.Pointer;
            var e = new InputEvent
            {
                X = p.Pos.x - Root.Display.CenterX, Y = p.Pos.y,
                LeftClick = p.Click, RightClick = p.RightDown,
                Moved = true, LeftHeld = p.LeftHeld,
                Escape = Input.GetKeyDown(KeyCode.Escape)
            };
            p.Click = false; p.RightDown = false;       // consume: one event per click
            Menus.Input(e);
            if (e.Escape) Menus.Input(e, Msg.Key);
        }

        void StepFade()
        {
            var d = Root.Display;
            if (_fadeDir < 0)
            {
                d.Brightness -= 1;
                if (d.Brightness <= 0) { d.Brightness = 0; _fadeDir = 0; var a = _afterFade; _afterFade = null; a?.Invoke(); }
            }
            else if (_fadeDir > 0)
            {
                d.Brightness += 2;
                if (d.Brightness >= 16) { d.Brightness = 16; _fadeDir = 0; }
            }
        }

        /// <summary>Fade to black, then run <paramref name="then"/> (which usually changes screens) and fade back in.</summary>
        protected void FadeOutThen(System.Action then)
        {
            _fadeDir = -1;
            _afterFade = () => { then?.Invoke(); FadeIn(); };
        }

        protected void FadeIn() { _fadeDir = 1; if (Root.Display.Brightness >= 16) Root.Display.Brightness = 0; }

        public override void Exit() => Root.Display.Brightness = 16;
    }
}
