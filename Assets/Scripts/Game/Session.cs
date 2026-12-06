using Sango2.Boot;
using Sango2.Data;
using Sango2.Game.Model;

namespace Sango2.Game
{
    /// <summary>
    /// The running game's globals: tables loaded once (SANGO.INI / MAGIC.INI), the loaded scenario
    /// (0x42E233), the player's king (DAT_004A64F0) and the bandit king 盜賊 (DAT_004A64F4).
    /// </summary>
    public static class Session
    {
        public static GameDb Db;
        public static GameState State = new GameState();
        public static Scenario Scenario { get => State.Sc; set => State.Sc = value; }
        public static King Player { get => State.Player; set => State.Player = value; }
        public static King Bandit { get => State.Bandit; set => State.Bandit = value; }
        public static int Times;

        // 盜賊
        static readonly byte[] BanditName = { 0xB5, 0x73, 0xB8, 0xE9 };

        public static GameData Data;
        static byte[][] _msg;

        /// <summary>MESSAGE.INI table DAT_004A64D4 (0x42FB76): MSGnnn for nnn &lt; 1000; backslash-n becomes 0x0A, backslash-t 8 spaces.</summary>
        public static byte[] Message(int id)
        {
            if (_msg == null)
            {
                _msg = new byte[1000][];
                var sec = Data == null ? null : SangoIni.Parse(Data.Pak.Read("MESSAGE.INI")).First("MESSAGE");
                for (int i = 0; i < 1000 && sec != null; i++)
                {
                    var v = sec.Get($"MSG{i:000}");
                    if (v == null) continue;
                    var o = new System.Collections.Generic.List<byte>(v.Length);
                    for (int k = 0; k < v.Length; k++)
                    {
                        if (v[k] == (byte)92 && k + 1 < v.Length && v[k + 1] == (byte)'n') { o.Add(10); k++; }
                        else if (v[k] == (byte)92 && k + 1 < v.Length && v[k + 1] == (byte)'t') { for (int j = 0; j < 8; j++) o.Add(32); k++; }
                        else o.Add(v[k]);
                    }
                    _msg[i] = o.ToArray();
                }
            }
            return id >= 0 && id < 1000 ? _msg[id] : null;
        }

        public static void EnsureDb(GameData d)
        {
            Data = d;
            if (Db != null) return;
            Db = GameDb.Load(SangoIni.Parse(d.Pak.Read("SANGO.INI")), SangoIni.Parse(d.Pak.Read("MAGIC.INI")));
        }

        /// <summary>0x42E233 TimesN.INI, then DAT_004A64F4 = KingByName("盜賊").</summary>
        public static void LoadScenario(GameData d, int times)
        {
            EnsureDb(d); AutoSave.Reset();
            Times = times;
            State = new GameState();
            var ini = SangoIni.Parse(d.Pak.Read($"TIMES{times}.INI"));
            Scenario = Scenario.Load(Db, ini, face => d.Pak.Contains(ShapeKey(face)));
            Bandit = Scenario.KingByName(BanditName);
            Player = null;
        }

        static string ShapeKey(string p)
        {
            string key = p.Replace('/', '\\').Trim();
            if (!key.StartsWith("SHAPE\\", System.StringComparison.OrdinalIgnoreCase)) key = "SHAPE\\" + key;
            if (!key.EndsWith(".SHP", System.StringComparison.OrdinalIgnoreCase)) key += ".SHP";
            return key;
        }
    }
}
