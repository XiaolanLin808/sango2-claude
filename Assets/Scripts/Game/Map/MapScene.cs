using System.Collections.Generic;
using Sango2.Data;
using Sango2.Game.Engine;
using Sango2.Game.Model;
using Sango2.UI;
using UnityEngine;

namespace Sango2.Game.Map
{
    /// <summary>
    /// Game state 1, the strategy map (descriptor 0x48CD58, handler 0x41B94A; SPEC_STRATEGY_MAP §3–§5).
    /// </summary>
    public sealed class MapScene : FixedStepScene
    {
        static bool _defsLoaded;
        byte[] _mask;
        Shp _map;
        protected override bool OwnsTickOrder => true;
        public override bool FullWidth => true;

        struct DrawItem { public Shp S; public int X, Y, Depth, Seq; public bool Mirror; }
        readonly List<DrawItem> _draws = new List<DrawItem>();

        static GameState St => Session.State;

        protected override void OnEnter()
        {
            var d = Root.Data;
            if (!_defsLoaded)
            {
                Objects.LoadDefs(SangoIni.Parse(d.Pak.Read("THINGS.INI")));   // 0x437ABD at MainLoop start
                _defsLoaded = true;
            }
            Objects.Data = d;
            MapWorld.RegisterHandlers();
            MapWorld.GameEnd = 0; MapWorld.ExitReq = 0;
            Encounters.RunBattleScript = (x, y) => Script.Vm.Run(0, 0x3A, x, y, 0x1E);   // 0x40EAB8 / 0x40EC0A → EnterMapMoveCamera
            Gfx.PanelColour = 0x90; Gfx.PanelMode = 3;
            // MapEnter 0x41AC66
            G.LoadPanelTex("SHAPE\\MAP\\TEXTURE.TEX");
            _map = G.Shape("MAP\\CHINAMAP");
            _mask = d.Pak.Read("SHAPE\\MAP\\CHINAMAP1.MSK");
            Encounters.BattlefieldAt = BattlefieldAt;
            MapWorld.Message = (g, text) => Messages.Show(0, g?.Face == null ? null : G.Shape(g.Face), text);
            MapWorld.MessagesBusy = Messages.Busy;
            Encounters.LevelMessage = null;
            bool first = St.FirstPalace;
            MapWorld.Enter(first);
            if (Encounters.PendingReport)
            {
                MapWorld.Message(St.Player.Ruler, ExeStrings.BattleOver);
                Encounters.ApplyPlayerResult();
            }
            if (first)
            {
                var r = St.Player.Ruler;
                if (r?.City != null) { MapWorld.SelCity = r.City; MapWorld.CenterView(r.City.X, r.City.Y); OpenCityMenu(false); }
                else if (r?.Troop != null) { MapWorld.SelCity = null; MapWorld.SelTroop = r.Troop; MapWorld.CenterView(r.Troop.X, r.Troop.Y); }
                St.FirstPalace = false;
            }
            if (Platform.DevCapture.WarPrep && !_devWar) { _devWar = true; DevWar(); }
            Script.Natives.Ensure(Root.Data, Root.Sound.Play);
            Script.Vm.Run(0, 0x35);                                  // EnterMapmode
            Objects.Touch = MapWorld.Touch;
            FadeIn();
            Root.Sound.PlayMusic(St.Player.Select);
        }

        static bool _devWar;

        /// <summary>Dev capture (-sango2-warprep): the player's city against the nearest enemy city, straight to war prep.</summary>
        void DevWar()
        {
            var me = St.Player.Ruler?.City; if (me == null) return;
            City best = null; int bd = int.MaxValue;
            foreach (var c in St.Sc.Cities)
            {
                if (c.Owner == null || c.Owner == St.Player || c.Governor == null) continue;
                int d = (c.X - me.X) * (c.X - me.X) + (c.Y - me.Y) * (c.Y - me.Y);
                if (d < bd) { bd = d; best = c; }
            }
            if (best == null) return;
            Encounters.FillCity(best, Encounters.A); Encounters.FillCity(me, Encounters.B);
            Encounters.PlayerSide = Encounters.B; Encounters.EnemySide = Encounters.A;
            Encounters.Battlefield = BattlefieldAt(best.X, best.Y, best);
            Encounters.PendingReport = false;
            MapWorld.ExitReq = 2;
        }

        public override void Exit()
        {
            MapWorld.Leave();
            Objects.Touch = null;
            Script.Vm.KillAll();                                     // 0x41F8BE
            base.Exit();
        }

        // ---- tick 0x41B94A msg 3 -------------------------------------------------------------------------------

        protected override void LogicTick()
        {
            Script.Vm.Tick();                                        // 0x41F77F (both branches)
            if (!Menus.Any && MapWorld.ExitReq == 0)
            {
                Encounters.Count = 0;
                Objects.Broadcast(OM.Tick);
                MapWorld.KingsAi();
                MapWorld.CitiesTick();
                MapWorld.TroopsAi(Menus.Frame);
                MapWorld.GeneralsTick();
                Input();
                if (Menus.Any) { Encounters.Count = 0; ExitChecks(); return; }
                if (!MapWorld.MessagesBusy()) AutoSave.Tick();
                Messages.Drain();
                Menus.Tick();
                Encounters.Resolve();
                MapWorld.TurnChecks();
                if (Platform.DevCapture.Clicks.Length > 0 && Menus.Frame % 600 == 0) LogState();
            }
            else
            {
                Input();
                Messages.Drain();
                Menus.Tick();
            }
            ExitChecks();
        }

        void LogState()
        {
            int moving = 0, withObj = 0;
            var sb = new System.Text.StringBuilder();
            foreach (var t in St.Sc.Troops)
            {
                if (t.Obj != null) withObj++;
                if (t.Path != null) { moving++; if (moving <= 4) sb.Append($" [t{t.Slot} {t.X},{t.Y}->c{t.Dest?.Id}]"); }
            }
            Debug.Log($"[Map] tick={Menus.Frame} view={MapWorld.ViewX},{MapWorld.ViewY} troops={St.Sc.Troops.Count} objs={withObj} moving={moving} timer={St.Sc.YearTimer}{sb}");
        }

        void ExitChecks()
        {
            if (MapWorld.ExitReq != 0 && !MapWorld.MessagesBusy())
            {
                if (MapWorld.ExitReq == 1) FadeOutThen(() => Root.Switch(new PalaceScene()));
                else if (MapWorld.ExitReq == 2) { Battle.War.Begin(); FadeOutThen(() => Root.Switch(new Battle.WarPrepScene())); }
            }
            if (MapWorld.GameEnd != 0 && !MapWorld.MessagesBusy())
            {
                if (MapWorld.GameEnd == 2) MapWorld.GameEnd = 4;
                else if (MapWorld.GameEnd == 4) { MapWorld.GameEnd = 0; FadeOutThen(() => Root.Switch(new EndingScene())); }     // state 5
                else if (MapWorld.GameEnd == 1) { MapWorld.GameEnd = 0; FadeOutThen(() => Root.Switch(new GameOverScene())); }   // state 6
            }
        }

        void Input()
        {
            if (Menus.Any) DeliverInput();
            else MapInput();
        }

        /// <summary>0x40DF78 map input: edge/key scrolling and clicks.</summary>
        void MapInput()
        {
            var p = Root.Pointer;
            int mx = p.Pos.x - Root.Display.CenterX, my = p.Pos.y;
            bool shift = UnityEngine.Input.GetKey(KeyCode.LeftShift);
            int step = shift || p.RightDown ? 32 : 16;
            bool up = UnityEngine.Input.GetKey(KeyCode.UpArrow), down = UnityEngine.Input.GetKey(KeyCode.DownArrow);
            bool left = UnityEngine.Input.GetKey(KeyCode.LeftArrow), right = UnityEngine.Input.GetKey(KeyCode.RightArrow);
            bool edges = !Application.isMobilePlatform && Platform.DevCapture.Clicks.Length == 0;   // touch screens scroll by dragging instead
            if (p.Dragging)
            {
                MapWorld.SetView(MapWorld.ViewX - p.DragDelta.x, MapWorld.ViewY - p.DragDelta.y);
                p.DragDelta = Vector2Int.zero;
            }
            if (!up && !(edges && my <= 7))
            {
                if (down || (edges && my >= MapWorld.ScreenH - 8)) { MapWorld.ViewY += step; if (MapWorld.ViewY + MapWorld.ScreenH > MapWorld.MapH) MapWorld.ViewY = MapWorld.MapH - MapWorld.ScreenH; }
            }
            else { MapWorld.ViewY -= step; if (MapWorld.ViewY < 0) MapWorld.ViewY = 0; }
            if (!left && !(edges && mx <= 7))
            {
                if (right || (edges && mx >= MapWorld.ScreenW - 8)) { MapWorld.ViewX += step; if (MapWorld.ViewX + MapWorld.ScreenW > MapWorld.MapW) MapWorld.ViewX = MapWorld.MapW - MapWorld.ScreenW; }
            }
            else { MapWorld.ViewX -= step; if (MapWorld.ViewX < 0) MapWorld.ViewX = 0; }
            bool click = p.Click || UnityEngine.Input.GetKeyDown(KeyCode.Space);
            p.Click = false; p.RightDown = false;
            if (!click) return;
            int wx = mx + MapWorld.ViewX, wy = my + MapWorld.ViewY;
            // 0x40DD76: bit 0 clickable city, bit 1 at least one troop
            var city = CityAt(wx, wy);
            int hit = (city != null ? 1 : 0) | (TroopsAt(wx, wy).Count > 0 ? 2 : 0);
            switch (hit)
            {
                case 0:
                    _system = _system ?? new SystemMenu(G, n => Root.Sound.Play(n), () => FadeOutThen(() => Root.Switch(new TitleScene())),
                        k =>
                        {
                            if (k == 0) InfoScreens.OpenPowerMap(G, Menus, null);      // 0x41F302
                            else if (k == 1) PalaceCommands.OpenFinder(G, Menus, FinderPick);   // 0x41EFB4
                            else if (k == 2) Menus.Open(new SaveMenus.SlotMenu(G, n => Root.Sound.Play(n), false) { OnLoad = LoadSlot });   // 0x41F3A1
                            else if (k == 3) Menus.Open(new SaveMenus.SlotMenu(G, n => Root.Sound.Play(n), true));                         // 0x41F426
                            else Debug.Log("[Map] unknown system menu item: " + k);
                        });
                    Menus.Open(_system);
                    _system.MoveTo(System.Math.Min(mx, 466), System.Math.Min(my, 254));
                    break;
                case 1:
                    MapWorld.SelCity = city;
                    OpenCityMenu(true);
                    break;
                default:
                    Army().Clicked(Menus, hit == 3 ? city : null, new List<Troop>(_hitTroops));
                    break;
            }
        }

        SystemMenu _system;

        void LoadSlot(int slot) => FadeOutThen(() => { if (SaveMenus.LoadInto(Root.Data, slot)) Root.Switch(new PalaceScene()); });

        /// <summary>0x41F08E msg 4: centre on the general's city (city menu) or troop (army menu) via script 0x3A.</summary>
        void FinderPick(Model.General g)
        {
            if (g.City != null)
            {
                MapWorld.SelCity = g.City;
                Script.Vm.Run(0, 0x3A, g.City.X, g.City.Y);
                OpenCityMenu(false);
            }
            else if (g.Troop != null)
            {
                MapWorld.SelCity = null; MapWorld.SelTroop = g.Troop;
                Script.Vm.Run(0, 0x3A, g.Troop.X, g.Troop.Y);
                Army().Open(Menus);
            }
        }
        ArmyUi _army;

        ArmyUi Army()
        {
            if (_army != null) return _army;
            EnsureCityUi();
            _army = new ArmyUi(G, n => Root.Sound.Play(n), TerrainAt) { OpenCityMenu = () => OpenCityMenu(true), Prompt = () => _prompt };
            return _army;
        }

        /// <summary>0x40EA29(x, y, 0): terrain index under a map point.</summary>
        int TerrainAt(int x, int y)
        {
            int v = MaskPixel(x / 2, y / 2);
            return v == 0xFF ? 5 : v;
        }
        DestinationPrompt _prompt;

        /// <summary>
        /// 0x40E2C9 target pick for the selected troop: edge/key scrolling (step 32 only with Shift); Esc or right
        /// click cancels; Space or a left click on a clickable city orders the troop there. Returns true when done.
        /// </summary>
        bool PickTarget(UI.InputEvent e, bool mouse)
        {
            if (e.Escape || e.RightClick) return true;
            int mx = e.X, my = e.Y;
            if (mouse)
            {
                int step = UnityEngine.Input.GetKey(KeyCode.LeftShift) ? 32 : 16;
                bool edges = !Application.isMobilePlatform && Platform.DevCapture.Clicks.Length == 0;
                var p = Root.Pointer;
                if (p.Dragging) { MapWorld.SetView(MapWorld.ViewX - p.DragDelta.x, MapWorld.ViewY - p.DragDelta.y); p.DragDelta = Vector2Int.zero; }
                if (UnityEngine.Input.GetKey(KeyCode.UpArrow) || (edges && my <= 7)) { MapWorld.ViewY -= step; if (MapWorld.ViewY < 0) MapWorld.ViewY = 0; }
                else if (UnityEngine.Input.GetKey(KeyCode.DownArrow) || (edges && my >= MapWorld.ScreenH - 8)) { MapWorld.ViewY += step; if (MapWorld.ViewY + MapWorld.ScreenH > MapWorld.MapH) MapWorld.ViewY = MapWorld.MapH - MapWorld.ScreenH; }
                if (UnityEngine.Input.GetKey(KeyCode.LeftArrow) || (edges && mx <= 7)) { MapWorld.ViewX -= step; if (MapWorld.ViewX < 0) MapWorld.ViewX = 0; }
                else if (UnityEngine.Input.GetKey(KeyCode.RightArrow) || (edges && mx >= MapWorld.ScreenW - 8)) { MapWorld.ViewX += step; if (MapWorld.ViewX + MapWorld.ScreenW > MapWorld.MapW) MapWorld.ViewX = MapWorld.MapW - MapWorld.ScreenW; }
            }
            if (!(e.Space || e.LeftClick)) return false;
            var c = CityAt(mx + MapWorld.ViewX, my + MapWorld.ViewY);
            if (c == null || MapWorld.SelTroop == null) return false;
            MapWorld.Order(MapWorld.SelTroop, c);
            MapWorld.SelTroop.State &= unchecked((ushort)~0x20);   // leave garrison
            return true;
        }
        CityPanel _cityPanel;
        CityMenu _cityMenu;

        /// <summary>0x40E60E: the city info panel and the command menu for MapWorld.SelCity.</summary>
        void OpenCityMenu(bool sound)
        {
            if (sound) Root.Sound.Play("ACCEPT");
            EnsureCityUi();
            Menus.Open(_cityPanel);
            Menus.Open(_cityMenu);
        }

        void EnsureCityUi()
        {
            _cityPanel = _cityPanel ?? new CityPanel(G);
            if (_cityMenu == null)
            {
                _cityMenu = new CityMenu(G, _cityPanel, n => Root.Sound.Play(n));
                _prompt = new DestinationPrompt(G, PickTarget);
                _cityMenu.Dispatch = new Dispatch(G, n => Root.Sound.Play(n), _cityPanel, _cityMenu, () => _prompt);
                _cityMenu.Recruit = new Recruit(G, n => Root.Sound.Play(n), _cityPanel, _cityMenu);
            }
        }
        readonly List<Troop> _hitTroops = new List<Troop>();

        /// <summary>0x438C13 TroopHitTest: up to 16 troops whose object box holds the point, in pool order.</summary>
        List<Troop> TroopsAt(int x, int y)
        {
            _hitTroops.Clear();
            int fx = x << 16, fy = y << 16;
            foreach (var t in St.Sc.Troops)
            {
                var o = t.Obj; if (o == null) continue;
                int half = o.ExtX * 6 / 2;
                if (o.X - half <= fx && fx < o.X + half && o.Y - o.Top <= fy && fy < o.Y - o.Bottom)
                {
                    _hitTroops.Add(t);
                    if (_hitTroops.Count >= 16) break;
                }
            }
            return _hitTroops;
        }

        /// <summary>0x4058B6 CityHitTest.</summary>
        static City CityAt(int x, int y)
        {
            foreach (var c in St.Sc.Cities)
                if (x >= c.X - 24 && x < c.X + 24 && y >= c.Y - 24 && y < c.Y + 16) return (c.Flags & 1) != 0 ? null : c;
            return null;
        }

        // ---- terrain mask 0x44FD1B / 0x40EA29 -----------------------------------------------------------------

        int MaskPixel(int x, int y)
        {
            var m = _mask;
            if (m == null || m.Length < 0x80) return -1;
            int x0 = (short)(m[4] | m[5] << 8), y0 = (short)(m[6] | m[7] << 8), x1 = (short)(m[8] | m[9] << 8), y1 = (short)(m[10] | m[11] << 8);
            int w = (ushort)(x1 - x0) + 1, h = (ushort)(y1 - y0) + 1;
            if (x >= w || y >= h || x < 0 || y < 0) return -1;
            int idx = y * w + x, p = 0x80, val = -1;
            do
            {
                if (p >= m.Length) return -1;
                int b = m[p++], len;
                if ((b & 0xC0) == 0) { val = b; len = 1; }
                else { len = b & 0x3F; val = p < m.Length ? m[p++] : 0; }
                idx -= len;
            } while (idx >= 0);
            return val;
        }

        int BattlefieldAt(int x, int y, City city)
        {
            int v = MaskPixel(x / 2, y / 2);
            if (v == 1 || v == 2)
            {
                if (city != null) v = SizeClass(city) - 1;
                v = v < 1 ? 0 : v; if (v > 1) v = 2;
            }
            if (v == 0xFF || v < 0) v = 5;   // -1 (outside) is the original's 0xFFFFFFFF, rejected later by 0x446A90
            return v;
        }

        static int SizeClass(City c) => c.Capacity < 6 ? 0 : c.Capacity < 9 ? 1 : c.Capacity < 13 ? 2 : 3;   // 0x4060F8

        // ---- render msg 4 ---------------------------------------------------------------------------------------

        static readonly int[] FlagDx = { 1, -12, -16, -20 }, FlagDy = { -5, -1, -2, -2 };

        protected override void Render()
        {
            G.Fb.ResetClip();
            G.Fb.Clear(0);
            int vx = MapWorld.ViewX, vy = MapWorld.ViewY;
            G.Draw(_map, -vx, -vy);
            // DrawCities 0x40D97A: city at layer 0, the owner's banner frame at layer 1
            var flags = new List<DrawItem>();
            foreach (var c in St.Sc.Cities)
            {
                int cls = SizeClass(c);
                G.Draw("MAP\\CITY0" + (cls + 1), c.X - vx, c.Y - vy);
                var b = c.Owner?.Banner;
                if (b != null) flags.Add(new DrawItem { S = b.Frame?.Shape(Root.Data), X = c.X + FlagDx[cls] - vx, Y = c.Y + FlagDy[cls] - vy });
            }
            foreach (var f in flags) G.Draw(f.S, f.X, f.Y);
            // DrawObjects 0x40DBE0: msg 4, else default draw at depth = screen y
            _draws.Clear();
            int seq = 0;
            MapWorld.DrawObject = (o, s, mirror) =>
            {
                int sx = (o.X >> 16) - vx, sy = (o.Y >> 16) - vy;
                if (sx > -0x61 && sx < 0x2E1 && sy >= 0 && sy < 0x241)
                    _draws.Add(new DrawItem { S = s, X = sx, Y = sy, Depth = sy, Mirror = mirror, Seq = seq++ });
            };
            foreach (var o in Objects.Snapshot())
            {
                if (!o.Live) continue;
                if (o.Handler(o, OM.Draw, 0) != OM.Drawn)
                {
                    int sx = (o.X >> 16) - vx, sy = (o.Y >> 16) - vy;
                    _draws.Add(new DrawItem { S = o.Frame?.Shape(Root.Data), X = sx, Y = sy, Depth = sy, Seq = seq++ });
                }
            }
            _draws.Sort((a, b) => a.Depth != b.Depth ? a.Depth.CompareTo(b.Depth) : a.Seq.CompareTo(b.Seq));
            foreach (var d in _draws) { if (d.Mirror) G.DrawMirror(d.S, d.X, d.Y); else G.Draw(d.S, d.X, d.Y); }
            DrawDate();
            Menus.Draw();
        }

        /// <summary>0x41B7F2 DrawDate.</summary>
        void DrawDate()
        {
            if (Menus.Any) return;
            G.Panel(6, 6, 0xAF, 0x20);
            G.Draw("MENU\\D25", 2, 2);
            int e = 3600 - St.Sc.YearTimer;
            int month = e / 300 + 1; if (month < 1) month = 1; if (month > 12) month = 12;
            int day = (e % 300) / 10 + 1;
            G.Text(0x1E, 0x0E, Big5Printf.Format(ExeStrings.Date, St.Sc.Year, month, day), Gfx.White, Gfx.Grey);
        }
    }
}
