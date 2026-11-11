using System.Collections.Generic;
using System.Reflection;
using AncientTree.Board;
using AncientTree.Core;
using DG.Tweening;
using NUnit.Framework;
using UnityEngine;

namespace AncientTree.Tests
{
    /// <summary>Regression tests for the three fixed critical bugs (stuck turns, first turn, End-Turn soft-lock).</summary>
    public class RegressionTests
    {
        [Test]
        public void GameManager_Awake_DisablesDOTweenRecycling()
        {
            DOTween.defaultRecyclable = true; // simulate a bad prior state
            var go = new GameObject("GM_Test");
            var gm = go.AddComponent<GameManager>();
            try
            {
                typeof(GameManager).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(gm, null);
                Assert.IsFalse(DOTween.defaultRecyclable, "DOTween recycling must stay OFF (stale Kill() stuck-turn bug).");
            }
            finally
            {
                typeof(GameManager).GetProperty("Instance").SetValue(null, null);
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void EndTurn_SharedTileWithLegalStep_IsBlocked()
        {
            Assert.IsTrue(TurnManager.IsEndTurnBlocked(true, TurnPhase.Moving, 2, () => true));
        }

        [Test]
        public void EndTurn_SharedTileWithNoLegalStep_IsAllowed()
        {
            Assert.IsFalse(TurnManager.IsEndTurnBlocked(true, TurnPhase.Moving, 2, () => false));
        }

        [Test]
        public void EndTurn_SharedTileWithNoPointsLeft_IsAllowed()
        {
            Assert.IsFalse(TurnManager.IsEndTurnBlocked(true, TurnPhase.Moving, 0, () => true));
        }

        [Test]
        public void EndTurn_OwnTile_IsAllowed()
        {
            Assert.IsFalse(TurnManager.IsEndTurnBlocked(false, TurnPhase.Moving, 3, () => true));
        }

        [Test]
        public void DailyMode_KeepsSingleHumanSeat()
        {
            MatchConfig.ResetToDefaults();
            MatchConfig.Current.SetMode(GameMode.Daily);
            try
            {
                var slots = new List<PlayerSlotConfig>
                {
                    new PlayerSlotConfig(0, PlayerSlotType.Bot, Color.red, "Bot"),
                    new PlayerSlotConfig(1, PlayerSlotType.Human, Color.blue, "Human"),
                };
                var m = typeof(GameManager).GetMethod("SlotsForMode", BindingFlags.Static | BindingFlags.NonPublic);
                var result = (List<PlayerSlotConfig>)m.Invoke(null, new object[] { slots });
                Assert.AreEqual(1, result.Count);
                Assert.AreEqual(PlayerSlotType.Human, result[0].SlotType);
                Assert.AreEqual(0, result[0].SlotIndex);
            }
            finally { MatchConfig.ResetToDefaults(); }
        }
    }

    /// <summary>Mode presets and tile distribution invariants.</summary>
    public class MatchConfigTests
    {
        [TearDown] public void TearDown() => MatchConfig.ResetToDefaults();

        [TestCase(GameMode.Classic, 50, 5)]
        [TestCase(GameMode.Quick, 30, 3)]
        [TestCase(GameMode.FogHunt, 3, 5)]
        [TestCase(GameMode.KingOfTree, 5, 5)]
        [TestCase(GameMode.Daily, 30, 5)]
        public void SetMode_AppliesPreset(GameMode mode, int target, int maxSettlements)
        {
            var cfg = MatchConfig.Preset_Standard();
            cfg.SetMode(mode);
            Assert.AreEqual(target, cfg.TargetScore);
            Assert.AreEqual(maxSettlements, cfg.MaxSettlements);
        }

        [Test]
        public void LandIncome_OnlyInSettlementModes()
        {
            var cfg = MatchConfig.Preset_Standard();
            cfg.SetMode(GameMode.FogHunt); Assert.IsFalse(cfg.UsesLandIncome);
            cfg.SetMode(GameMode.KingOfTree); Assert.IsFalse(cfg.UsesLandIncome);
            cfg.SetMode(GameMode.Classic); Assert.IsTrue(cfg.UsesLandIncome);
        }

        [Test]
        public void TileDistribution_FillsAllFoggyTiles()
        {
            foreach (var cfg in new[] { MatchConfig.Preset_Standard(), MatchConfig.Preset_Labyrinth(), MatchConfig.Preset_Blitz() })
            {
                int total = cfg.MountainCount + cfg.GlimmerCount + cfg.BarrenCount + cfg.FertileCount + cfg.LushCount;
                Assert.AreEqual(120, total);
                Assert.GreaterOrEqual(cfg.LushCount, 0);
            }
        }
    }
}
