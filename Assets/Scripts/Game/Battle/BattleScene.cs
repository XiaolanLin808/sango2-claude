using Sango2.Data;
using Sango2.Game.Battle.Engine;
using Sango2.Game.Engine;
using Sango2.Game.Map;
using Sango2.Game.Model;
using Sango2.UI;
using UnityEngine;
using Grid = Sango2.Game.Battle.Engine.Grid;

namespace Sango2.Game.Battle
{
    /// <summary>
    /// Game state 2, the battle (descriptor 0x48CD60, handler 0x444459; SPEC_BATTLE Part 1 S1). War prep has
    /// already run BattleBegin's WarPrep half (<see cref="War.BattleStart"/>) and chosen the field files.
    /// </summary>
    public sealed class BattleScene : FixedStepScene
    {
        static bool _defsLoaded;
        Shp _bg, _mg, _fg;
        protected override bool OwnsTickOrder => true;
        /// <summary>The battlefield fills the frame; the intro screen before it is a 640 panel.</summary>
        public override bool FullWidth => UnityEngine.Time.frameCount - BattleIntro.LastDrawFrame > 1;

        /// <summary>Hook for the per-tick battle AI 0x444385 (Task 6).</summary>
        public static System.Action AiTick = () => { };

        // ---- msg 1 enter ---------------------------------------------------------------------------------------

        protected override void OnEnter()
        {
            var d = Root.Data;
            if (!_defsLoaded)
            {
                Objects.LoadDefs(SangoIni.Parse(d.Pak.Read("THINGS.INI")));
                _defsLoaded = true;
            }
            Objects.Data = d;
            CombatObjects.Register();
            AttachmentObjects.Register();
            EffectObjects.Register();
            CombatObjects.Sound3D = (o, n) => Root.Sound.Play(n);   // 0x469900 [I] no panning
            Objects.Sound = (o, n) => Root.Sound.Play(n);           // 0x4698A0: animation-frame sounds ($name), e.g. a general's strike; [I] no panning
            Objects.FreeAll();                                       // [I] nothing of the previous state survives
            Battlefield.FrameCounter = () => Menus.Frame;            // 0x4A79C4
            Script.Natives.Ensure(d, Root.Sound.Play);
            Script.Natives.Battle = new BattleNatives();
            AiTick = BattleAi.Tick;                                           // 0x444385
            BattleAi.CloseAllMenus = () => Menus.CloseAll();                  // 0x41CD11
            BattleView.ClearTint();
            BattleNatives.Tint = (r, g, b) => { if (r < 0) BattleView.ClearTint(); else BattleView.SetTint(r, g, b); };
            BattleNatives.OpenCommandMenu = () => BattleCommand.Open(G, Menus);             // 0x48F3F8
            Messages.AutoDemoFlags = MapWorld.CheatFlags & 0x100;
            BattleState.Cheat = MapWorld.CheatFlags;
            BattleState.Begin();
            Gfx.PanelColour = 0x8F; Gfx.PanelMode = 1;               // 0x48CD2C = 0x8F, 0x4A648C = 1
            BattleState.Enter();
            if (Platform.DevCapture.BattleTime > 0) BattleState.TimeLeft = Platform.DevCapture.BattleTime;
            Init();
            if (Platform.DevCapture.Charge)
                foreach (var sd in new[] { Battlefield.Side0, Battlefield.Side1 }) Battlefield.SetGroupOrder(sd, 0x100, 1);
            Battlefield.RunScript(null, 0x37, 0);                    // EnterBattle
            FadeIn();                                                // 0x46B580
        }

        /// <summary>0x443B84 BattleInit.</summary>
        void Init()
        {
            var d = Root.Data;
            if (!BattleView.LoadFloor(BattleState.FloorFile != null ? d.Pak.Read(BattleState.FloorFile) : null))
                Debug.LogError("讀取地板圖檔錯誤!! " + BattleState.FloorFile);    // fatal in the original
            _bg = G.Shape(BattleState.BgFile); _mg = G.Shape(BattleState.MgFile); _fg = G.Shape(BattleState.FgFile);
            BattleView.Horizon = 8; BattleView.CamH = 0xEE; BattleView.Focal = 0x26C;
            BattleView.Setup();
            BattleView.CamX = 4000; BattleView.CamY = 0x153;
            BattleView.Setup();
            BattleState.SetupSides(Session.State?.Player?.Ruler);
            Script.Vm.G[2] = Script.Val.Int(Objects.IdOf(Battlefield.Side0.Obj));   // 0x4A6880
            Script.Vm.G[3] = Script.Val.Int(Objects.IdOf(Battlefield.Side1.Obj));   // 0x4A6884
            Battlefield.RunScript(null, 0x32, BattleState.BattleIdx);              // LoadingBattleMap
            Script.Vm.G[7] = Script.Val.Ref(Battlefield.Side0.Gen);                // 0x4A6894
            Script.Vm.G[8] = Script.Val.Ref(Battlefield.Side1.Gen);                // 0x4A6898
            BattleIntro.Open(G, Menus, t => Root.Sound.PlayMusic(t));
        }

        // ---- msg 3 tick ----------------------------------------------------------------------------------------

        protected override void LogicTick()
        {
            if (!Menus.Any)
            {
                bool skip = (BattleState.InputBits & 2) != 0 && (Menus.Frame & 1) != 0;
                if (!skip)
                {
                    if (BattleState.Scripted == 1)
                    {
                        Script.Vm.Tick();                                // 0x41F77F
                        Input();                                         // 0x4426D5
                        Menus.Tick();                                    // 0x41C24E
                    }
                    else
                    {
                        _liveTicks++;
                        Objects.Broadcast(OM.Tick);                      // 0x4226AB(2)
                        Script.Vm.Tick();
                        Input();
                        Menus.Tick();
                        AiTick();                                        // 0x444385
                        BattleState.EndTick();                           // 0x44411B
                    }
                }
            }
            else
            {
                Input();
                Menus.Tick();
            }
            Messages.Drain();
            if (BattleState.Leave == 1 && !_leaving)                    // → state 4 (0x48CD68)
            {
                _leaving = true;
                BattleState.HandBack();
                FadeOutThen(() => Root.Switch(new WarPrepScene()));
            }
            Battlefield.FirstTick = 0;
        }

        bool _leaving;

        /// <summary>0x4426D5: a menu takes the input, otherwise the battle input 0x441E61.</summary>
        void Input()
        {
            if (Menus.Any) { DeliverInput(); return; }
            BattleInput();
        }

        /// <summary>0x441E61: clicks on the minimap and faces, the command menu, and edge/key scrolling (S4.3).</summary>
        void BattleInput()
        {
            var p = Root.Pointer;
            int mx = p.Pos.x - Root.Display.CenterX, my = p.Pos.y;
            bool click = p.Click, right = p.RightDown;
            if (click && InSpeedButton(mx, my)) { if (SpeedLocked) { p.Click = false; return; } Speed = Speed >= 3 ? 1 : Speed + 1; p.Click = false; return; }
            p.Click = false; p.RightDown = false;
            if (Battlefield.ScriptBusy == 1 || Battlefield.FirstTick == 1 || (BattleState.InputBits & 1) != 0) return;
            bool up = UnityEngine.Input.GetKey(KeyCode.UpArrow), down = UnityEngine.Input.GetKey(KeyCode.DownArrow);
            bool left = UnityEngine.Input.GetKey(KeyCode.LeftArrow), rightKey = UnityEngine.Input.GetKey(KeyCode.RightArrow);
            bool fast = UnityEngine.Input.GetKey(KeyCode.LeftShift) || right;
            int step = fast ? 16 : 8;
            if (!right)
            {
                if (p.LeftHeld || click)
                {
                    if (mx >= 0xF9 && mx <= 0x186 && my >= 0x1B9 && my <= 0x1D4)
                    {
                        Grid.CellToPixel((mx - 0xF9) / 2, (0x1D5 - my) / 2 - 2, out BattleView.CamX, out BattleView.CamY);
                        BattleView.Clamp();
                    }
                    else if (my >= 0x160 && my <= 0x1D7)
                    {
                        if (mx >= 7 && mx <= 0x6A) CenterOn(Battlefield.Side1.Obj);
                        else if (mx >= 0x215 && mx <= 0x278) CenterOn(Battlefield.Side0.Obj);
                        else if (click) BattleNatives.OpenCommandMenu();
                    }
                    else if (click) BattleNatives.OpenCommandMenu();
                }
            }
            else if (mx > 7 && mx < 0x6B && my > 0x15F && my < 0x1D8)
            {
                InfoScreens.Current = Battlefield.Side1.Gen;                       // DAT_004a6650
                InfoScreens.OpenInfo(G, Menus, null);                              // 0x48A888
            }
            bool edges = !Application.isMobilePlatform && Platform.DevCapture.Clicks.Length == 0;   // touch drags instead
            if (p.Dragging)
            {
                BattleView.CamX -= p.DragDelta.x; BattleView.CamY += p.DragDelta.y;
                p.DragDelta = Vector2Int.zero;
                BattleView.Clamp();
            }
            if (!up && !(edges && my <= 7))
            {
                if (down || (edges && my >= 480 - 8)) { BattleView.CamY -= step; BattleView.Clamp(); }
            }
            else { BattleView.CamY += step; BattleView.Clamp(); }
            if (!left && !(edges && mx <= 7))
            {
                if (rightKey || (edges && mx >= 640 - 8)) { BattleView.CamX += step; BattleView.Clamp(); }
            }
            else { BattleView.CamX -= step; BattleView.Clamp(); }
        }

        // ---- port addition: speed button (x1 / x2 / x3), kept between battles --------------------------------------

        static int Speed = 1;
        protected override float TimeScale => SpeedLocked ? 1 : Speed;
        // Port addition: the first 30 s of live battle always run at normal speed.
        int _liveTicks;
        const int LockTicks = (int)(30f * 1024f / 17f);
        // Either side's general retreating ends the wait for good (sticky).
        bool _retreatSeen;
        bool SpeedLocked
        {
            get
            {
                if (!_retreatSeen)
                    _retreatSeen = ((Battlefield.Side0.Cmd | Battlefield.Side1.Cmd) & SideCmd.Withdraw) != 0
                        || (Battlefield.Side0.Cmd & SideCmd.AllOut) != 0;   // the player's 全軍突擊 also ends the wait
                return !_retreatSeen && _liveTicks < LockTicks;
            }
        }
        byte[] SpeedText()
        {
            if (!SpeedLocked) return SpeedLabel[Speed - 1];
            int s = (LockTicks - _liveTicks) * 17 / 1024 + 1;
            var t = new System.Collections.Generic.List<byte> { 0xB3, 0x74, 0xAB, 0xD7, 0x20 };
            t.AddRange(System.Text.Encoding.ASCII.GetBytes(s + "s"));
            return t.ToArray();
        }
        const int SpeedX = 0x120, SpeedY = 4, SpeedW = 80, SpeedH = 24;
        static readonly byte[][] SpeedLabel =
        {
            new byte[] { 0xB3, 0x74, 0xAB, 0xD7, 0x20, 0x78, 0x31 },   // 速度 x1 (Big5, generated)
            new byte[] { 0xB3, 0x74, 0xAB, 0xD7, 0x20, 0x78, 0x32 },   // 速度 x2
            new byte[] { 0xB3, 0x74, 0xAB, 0xD7, 0x20, 0x78, 0x33 },   // 速度 x3
        };
        static bool InSpeedButton(int mx, int my) => mx >= SpeedX && mx < SpeedX + SpeedW && my >= SpeedY && my < SpeedY + SpeedH;

        static void CenterOn(Obj o)
        {
            if (o == null) return;
            BattleView.CamX = o.X >> 16; BattleView.CamY = (o.Y >> 16) - 0x90;
            BattleView.Clamp();
        }

        // ---- msg 4 render --------------------------------------------------------------------------------------

        protected override void Render()
        {
            G.Fb.Clear(0);
            int fade = Script.Natives.Brightness;
            int level = fade != 16 ? fade & 0xF : 16;
            BattleView.DrawFloor(G.Fb, G.OriginX, level);                          // 0x46BE10
            int l = G.Level; G.Level = level;
            foreach (var s in new[] { _bg, _mg, _fg })
                if (s != null) BattleView.DrawLayer(G.Fb, BattleView.Tinted(s), G.Level);
            G.Level = l;
            BattleView.DrawObjects(G.Fb, G.OriginX, Root.Data, fade);              // 0x4402D9
            BattleHud.Draw(G, Menus.Frame);                                        // 0x441212
            if (!Menus.Any) OrigButton.Draw(G, SpeedX, SpeedY, SpeedW, SpeedH, SpeedText(), false, 4);
            Menus.Draw();
        }

        // ---- msg 2 exit ----------------------------------------------------------------------------------------

        public override void Exit()
        {
            Objects.FreeAll();                                       // 0x443C57 BattleFree [I] 0x421A54
            Script.Vm.KillAll();                                     // 0x41F8BE
            Script.Natives.Battle = null;
            Script.Natives.Brightness = 16;
            base.Exit();
        }
    }
}
