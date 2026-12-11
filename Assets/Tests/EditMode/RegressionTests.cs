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
    }

    /// <summary>Classic preset and tile distribution invariants.</summary>
    public class MatchConfigTests
    {
        [TearDown] public void TearDown() => MatchConfig.ResetToDefaults();

        [Test]
        public void StandardPreset_IsClassicRules()
        {
            var cfg = MatchConfig.Preset_Standard();
            Assert.AreEqual(50, cfg.TargetScore);
            Assert.AreEqual(5, cfg.MaxSettlements);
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
