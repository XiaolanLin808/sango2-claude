using System.Collections.Generic;
using Sango2.Game.Model;

namespace Sango2.Game
{
    /// <summary>Game-wide flags kept by the original in globals, around the loaded scenario.</summary>
    public sealed class GameState
    {
        public Scenario Sc;
        public King Player;                  // 0x4A64F0
        public King Bandit;                  // 0x4A64F4
        public bool YearEndPending;          // 0x4A64FC
        public bool AutonomyUsed;            // 0x4A64BC
        public bool FirstPalace;             // 0x4A6444
        public bool BloodJoinScriptPending;  // 0x4A64B4
        public readonly List<(General joiner, General relative)> BloodJoins = new List<(General, General)>();   // 0x4A68E8
    }
}
