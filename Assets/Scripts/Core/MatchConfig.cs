using UnityEngine;

namespace AncientTree.Core
{
    /// <summary>
    /// Singleton runtime match configuration passed from lobby to MapGenerator & TurnManager.
    /// Apply a config before starting a match via <see cref="Apply"/> or use one of the preset factories.
    /// </summary>
    public class MatchConfig
    {
        // ── Singleton ────────────────────────────────────────────────────────────
        private static MatchConfig _current;
        public static MatchConfig Current
        {
            get
            {
                if (_current == null) _current = Preset_Standard();
                return _current;
            }
            private set => _current = value;
        }

        /// <summary>Singleton alias for compatibility.</summary>
        public static MatchConfig Instance => Current;

        /// <summary>Replaces the active runtime config. Call before <c>MapGenerator.GenerateMap</c>.</summary>
        public static void Apply(MatchConfig cfg) { Current = cfg ?? Preset_Standard(); }

        /// <summary>Resets the active config back to default values.</summary>
        public static void ResetToDefaults() { Current = Preset_Standard(); }

        /// <summary>Settlements a player may own at once.</summary>
        public int MaxSettlements { get; set; } = 5;

        // ── Scoring ───────────────────────────────────────────────────────────────
        /// <summary>First player to reach this score at round-end wins.</summary>
        public int TargetScore { get; set; } = 50;

        // ── Balance rules (design/game-brief.md, decisions 2026-11-09) ─────────────
        /// <summary>Points a Treasure surprise gives (settlement modes only).</summary>
        public int TreasurePoints { get; set; } = 5;

        /// <summary>"Cartographer" title: the player who revealed the most fog holds these bonus points.</summary>
        public int CartographerBonus { get; set; } = 5;

        /// <summary>Reveals needed before anyone can claim the Cartographer title.</summary>
        public int CartographerMinReveals { get; set; } = 5;

        /// <summary>Most points a siege can steal.</summary>
        public int SiegeStealCap { get; set; } = 3;

        /// <summary>Rounds a besieged settlement stays protected after the round it was hit.</summary>
        public int SiegeImmunityRounds { get; set; } = 1;

        /// <summary>Consolation points a Storm gives (settlement modes only).</summary>
        public int StormConsolationPoints { get; set; } = 1;

        /// <summary>Extra movement for the player in last place (0 disables catch-up).</summary>
        public int CatchUpMoveBonus { get; set; } = 1;

        // ── Tile Distribution ─────────────────────────────────────────────────────
        /// <summary>Number of impassable Mountain tiles (valid range: 10 – 35).</summary>
        public int MountainCount { get; set; } = 24;

        /// <summary>Number of high-value Glimmer tiles (valid range: 3 – 12).</summary>
        public int GlimmerCount  { get; set; } = 7;

        // Remaining tiles = 121 - 1 (center AncientTree) - MountainCount - GlimmerCount
        // Split: 40% BarrenLand, 38% FertileLand, remainder (~22%) LushValley (auto-balanced)

        /// <summary>Computed BarrenLand tile count (1P) from remaining foggy pool.</summary>
        public int BarrenCount  => ComputeBarren();

        /// <summary>Computed FertileLand tile count (2P) from remaining foggy pool.</summary>
        public int FertileCount => ComputeFertile();

        /// <summary>Computed LushValley tile count (3P); remainder after Barren + Fertile.</summary>
        public int LushCount    => FoggyPool - ComputeBarren() - ComputeFertile();

        // 120 foggy tiles total (121 - 1 AncientTree)
        // = MountainCount + GlimmerCount + BarrenCount + FertileCount + LushCount
        private int FoggyPool    => 120 - MountainCount - GlimmerCount;
        private int ComputeBarren()  => Mathf.RoundToInt(FoggyPool * 0.40f);
        private int ComputeFertile() => Mathf.RoundToInt(FoggyPool * 0.38f);

        // ── Preset factory methods ────────────────────────────────────────────────

        /// <summary>Standard balanced match (TargetScore 50, 24 mountains, 10 glimmers).</summary>
        public static MatchConfig Preset_Standard()  => new MatchConfig
        {
            TargetScore = 50, MountainCount = 24, GlimmerCount = 10
        };

        /// <summary>Labyrinth variant: high mountain density, harder navigation (TargetScore 60).</summary>
        public static MatchConfig Preset_Labyrinth() => new MatchConfig
        {
            TargetScore = 60, MountainCount = 32, GlimmerCount = 5
        };

        /// <summary>Blitz variant: fast game with fewer mountains and more glimmers (TargetScore 35).</summary>
        public static MatchConfig Preset_Blitz()     => new MatchConfig
        {
            TargetScore = 35, MountainCount = 15, GlimmerCount = 10
        };
    }
}
