using System.Collections.Generic;
using AncientTree.Board;
using AncientTree.Core;
using NUnit.Framework;
using UnityEngine;

namespace AncientTree.Tests
{
    /// <summary>Balance rules decided 2026-11-09 (design/game-brief.md).</summary>
    public class BalanceRulesTests
    {
        [TearDown] public void TearDown() => MatchConfig.ResetToDefaults();

        [Test]
        public void Defaults_MatchBriefDecisions()
        {
            var cfg = MatchConfig.Preset_Standard();
            Assert.AreEqual(50, cfg.TargetScore);
            Assert.AreEqual(5, cfg.TreasurePoints);
            Assert.AreEqual(5, cfg.CartographerBonus);
            Assert.AreEqual(3, cfg.SiegeStealCap);
            Assert.AreEqual(1, cfg.SiegeImmunityRounds);
            Assert.AreEqual(1, cfg.StormConsolationPoints);
            Assert.AreEqual(1, cfg.CatchUpMoveBonus);
            Assert.AreEqual(10, cfg.GlimmerCount);
        }

        [Test]
        public void TileMix_IsRicherThanBefore()
        {
            var cfg = MatchConfig.Preset_Standard(); // 120 - 24 - 10 = 86 foggy land tiles
            Assert.AreEqual(34, cfg.BarrenCount);   // 40%
            Assert.AreEqual(33, cfg.FertileCount);  // 38%
            Assert.AreEqual(19, cfg.LushCount);     // remainder ~22%
        }

        [TestCase(6, 10, 3, 3)]  // capped
        [TestCase(2, 10, 3, 2)]  // yield below cap
        [TestCase(6, 1, 3, 1)]   // victim has little
        [TestCase(6, 0, 3, 0)]
        public void SiegeSteal_IsCapped(int yield, int victimScore, int cap, int expected)
        {
            Assert.AreEqual(expected, TurnManager.SiegeSteal(yield, victimScore, cap));
        }

        [Test]
        public void CatchUp_OnlyForLastPlace()
        {
            var scores = new List<int> { 10, 4, 4, 20 };
            Assert.AreEqual(1, TurnManager.CatchUpBonus(4, scores, 1));
            Assert.AreEqual(0, TurnManager.CatchUpBonus(10, scores, 1));
            Assert.AreEqual(0, TurnManager.CatchUpBonus(0, new List<int> { 0, 0, 0 }, 1)); // all equal
            Assert.AreEqual(0, TurnManager.CatchUpBonus(0, new List<int> { 0 }, 1));       // solo
        }

        [Test]
        public void Crown_RequiresMovingOntoTheTree()
        {
            var c = MapGenerator.CenterCoords;
            Assert.IsTrue(TurnManager.IsCrownEarned(c + Vector2Int.right, c, c));
            Assert.IsFalse(TurnManager.IsCrownEarned(c, c, c));                          // camping
            Assert.IsFalse(TurnManager.IsCrownEarned(c, c + Vector2Int.up, c));
        }

        [Test]
        public void Cartographer_NeedsMinimumAndStrictLead()
        {
            Assert.AreEqual(-1, TurnManager.CartographerLeader(new List<int> { 4, 3 }, -1, 5));
            Assert.AreEqual(0, TurnManager.CartographerLeader(new List<int> { 5, 3 }, -1, 5));
            Assert.AreEqual(0, TurnManager.CartographerLeader(new List<int> { 6, 6 }, 0, 5)); // holder keeps ties
            Assert.AreEqual(1, TurnManager.CartographerLeader(new List<int> { 6, 7 }, 0, 5));
        }

        [Test]
        public void SiegeProtection_LastsTheRoundPlusOne()
        {
            var go = new GameObject("tile");
            try
            {
                var tile = go.AddComponent<TileController>();
                tile.PlaceSettlement(0, Color.red);
                tile.MarkSieged(3);
                Assert.IsTrue(tile.IsSiegeProtected(3, 1));
                Assert.IsTrue(tile.IsSiegeProtected(4, 1));
                Assert.IsFalse(tile.IsSiegeProtected(5, 1));
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
