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
        System.Action _afterFade;

        public override void Enter()
        {
            G = new Gfx(Root);
            Messages.G = G; Messages.Menus = Menus; Messages.Reset();
            Messages.AutoDemoFlags = Map.MapWorld.CheatFlags & 0x100;   // 0x4A79C8 is global in the original
            OnEnter();
        }

        protected virtual void OnEnter() { }
        /// <summary>When true the scene calls <see cref="DeliverInput"/> and <c>Menus.Tick</c> itself, in its own order.</summary>
        protected virtual bool OwnsTickOrder => false;
        /// <summary>Port addition: game speed multiplier (the battle's speed button).</summary>
        protected virtual float TimeScale => 1f;
        protected abstract void LogicTick();
        protected abstract void Render();

        public override void Tick(float dt)
        {
            if (_fadeOut)
            {
                // 0x46BEE0(0x40): levels 15..0 of the frozen frame, 64/1024 s each; nothing else runs.
                _fadeT += dt;
                int level = 15 - (int)(_fadeT * 1024f / FadeOutDelay);
                if (level < 0)
                {
                    Root.Display.Brightness = 0;
                    _fadeOut = false;
                    var a = _afterFade; _afterFade = null; a?.Invoke();
                }
                else Root.Display.Brightness = level;
                Render();
                return;
            }
            _acc += dt * TimeScale;
            // Smooth motion: when the frame time is close to a whole number of logic steps (a 60 Hz display
            // against the 60.24 Hz step), run exactly that many and drop the remainder, so the accumulator
            // never drifts into a periodic double step (visible as a judder in scrolling). 0.4% slower game time.
            if (Settings.SmoothMotion)
            {
                float sdt = dt * TimeScale;   // the speed button scales the frame time here too, or this snap would undo it
                int n = Mathf.RoundToInt(sdt / Step);
                if (n >= 1 && n <= 4 && Mathf.Abs(sdt - n * Step) < 0.15f * Step) _acc = n * Step;
            }
            int steps = 0;
            while (_acc >= Step && steps < 16)
            {
                _acc -= Step; steps++;
                if (OwnsTickOrder) LogicTick();
                else
                {
                    DeliverInput();
                    LogicTick();
                    Menus.Tick();
                }
                Menus.Frame++;
                if (_fadeOut) { _acc = 0; break; }
            }
            if (steps == 16) _acc = 0;
            Render();
            // 0x46B580: the next presents show levels 0, 2, ..., 14, then normal.
            if (_fadeInLevel >= 0)
            {
                Root.Display.Brightness = _fadeInLevel;
                _fadeInLevel += 2;
                if (_fadeInLevel >= 16) _fadeInLevel = -1;
            }
            else Root.Display.Brightness = 16;
        }

        protected void DeliverInput()
        {
            var p = Root.Pointer;
            var e = new InputEvent
            {
                X = p.Pos.x - Root.Display.CenterX, Y = p.Pos.y,
                LeftClick = p.Click, RightClick = p.RightDown,
                Moved = true, LeftHeld = p.LeftHeld, LeftDown = p.LeftDown,
                Escape = Input.GetKeyDown(KeyCode.Escape), Space = Input.GetKeyDown(KeyCode.Space)
            };
            p.Click = false; p.RightDown = false; p.LeftDown = false;   // consume: one event per click / press
            Menus.Input(e);
            if (e.Escape || e.Space) Menus.Input(e, Msg.Key);
        }

        const float FadeOutDelay = 0x40;   // 1/1024 s per level step
        bool _fadeOut;
        float _fadeT;
        int _fadeInLevel = -1;

        /// <summary>Fade to black (0x46BEE0), then run <paramref name="then"/> (which usually changes screens) and fade back in.</summary>
        protected void FadeOutThen(System.Action then)
        {
            if (_fadeOut) return;
            _fadeOut = true; _fadeT = 0; _fadeInLevel = -1;
            _afterFade = () => { then?.Invoke(); FadeIn(); };
        }

        /// <summary>Request a fade-in (0x46B580).</summary>
        protected void FadeIn() { _fadeInLevel = 0; }

        public override void Exit() => Root.Display.Brightness = 16;
    }
}
