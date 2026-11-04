using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    public sealed class CombatTargetSelectorTests
    {
        sealed class Candidate : ICombatTarget
        {
            public CombatTargetKind Kind { get; set; }
            public float Health => IsAlive ? 1f : 0f;
            public Vector3 TargetPosition { get; set; }
            public float SecondsToImpact { get; set; } = float.PositiveInfinity;
            public bool IsAlive { get; set; } = true;
            public bool IsPresent { get; set; } = true;
            public bool IsTargetable { get; set; } = true;
            public float HitRadius => .5f;
            public Vector3 Velocity => Vector3.zero;
            public void TakeDamage(float amount) { }
        }
        static Candidate Target(CombatTargetKind kind, float distance, float eta = float.PositiveInfinity)
            => new Candidate { Kind = kind, TargetPosition = Vector3.forward * distance, SecondsToImpact = eta };

        [TestCase(TurretTargetMode.Nearest, 3)]
        [TestCase(TurretTargetMode.EnemyFirst, 3)]
        [TestCase(TurretTargetMode.EarliestImpact, 1)]
        public void MixedModes_UseExplicitMeteorPriorityInsteadOfComparingTheShipEtaToMeteorEta(TurretTargetMode mode, int expected)
        {
            var candidates = new[]
            {
                Target(CombatTargetKind.Meteor, 10, 30), Target(CombatTargetKind.Meteor, 20, 10),
                Target(CombatTargetKind.GroundEnemy, 5), Target(CombatTargetKind.InvasionShip, 2, .01f),
                Target(CombatTargetKind.Nest, 4), Target(CombatTargetKind.AirEnemy, 6)
            };
            Assert.AreSame(candidates[expected], TargetSelector.SelectCombat(candidates, Vector3.zero, 100, mode));
        }

        [Test]
        public void EnemyFirstWithoutEnemies_FallsBackToMeteorEta_AndMeteorFirstWithoutMeteorsFallsBackToDistance()
        {
            var slowNear = Target(CombatTargetKind.Meteor, 10, 30);
            var fastFar = Target(CombatTargetKind.Meteor, 20, 10);
            Assert.AreSame(fastFar, TargetSelector.SelectCombat(new[] { slowNear, fastFar }, Vector3.zero, 100, TurretTargetMode.EnemyFirst));
            var near = Target(CombatTargetKind.GroundEnemy, 5);
            var ship = Target(CombatTargetKind.InvasionShip, 10, .01f);
            Assert.AreSame(near, TargetSelector.SelectCombat(new[] { ship, near }, Vector3.zero, 100, TurretTargetMode.EarliestImpact));
        }

        [TestCase(TurretTargetMode.Nearest)]
        [TestCase(TurretTargetMode.EnemyFirst)]
        [TestCase(TurretTargetMode.EarliestImpact)]
        public void InvalidOrHiddenTargetsAreSkipped_TheRangeBoundaryAndStableInputOrderArePreserved(TurretTargetMode mode)
        {
            var dead = Target(CombatTargetKind.Meteor, 1, .1f); dead.IsAlive = false;
            var absent = Target(CombatTargetKind.Meteor, 1, .1f); absent.IsPresent = false;
            var hidden = Target(CombatTargetKind.Meteor, 1, .1f); hidden.IsTargetable = false;
            var outside = Target(CombatTargetKind.GroundEnemy, 100.01f);
            var first = Target(CombatTargetKind.Nest, 100);
            var second = Target(CombatTargetKind.GroundEnemy, 100);
            var list = new List<Candidate> { null, dead, absent, hidden, outside, first, second };
            Assert.AreSame(first, TargetSelector.SelectCombat(list, Vector3.zero, 100, mode));
            list.Reverse();
            Assert.AreSame(second, TargetSelector.SelectCombat(list, Vector3.zero, 100, mode));
            Assert.IsNull(TargetSelector.SelectCombat(list, Vector3.zero, -1, mode));
        }

        [Test]
        public void ManualCoordinateHitsTheObjectsInItsRadiusRegardlessOfTheOldWeightedScore()
        {
            var points = new[] { Vector3.zero, Vector3.right * 6, Vector3.right * 100 };
            var oldWeights = new[] { 3, 1, 1 };
            Vector3 center = Vector3.right * 3;
            int count = 0, oldScore = 0;
            for (int i = 0; i < points.Length; i++)
            {
                bool inside = NukeTargeting.Inside(points[i], center, 4);
                Assert.AreEqual(i < 2, inside);
                if (inside) { count++; oldScore += oldWeights[i]; }
            }
            Assert.AreEqual(2, count); Assert.AreEqual(4, oldScore);
            // The player can select only the distant, weight-one object, even when the other pair scores four.
            Assert.IsFalse(NukeTargeting.Inside(points[0], points[2], 4));
            Assert.IsFalse(NukeTargeting.Inside(points[1], points[2], 4));
            Assert.IsTrue(NukeTargeting.Inside(points[2], points[2], 4));
            Vector3 single = Vector3.forward * 30;
            Assert.IsTrue(NukeTargeting.Inside(single, single, 4));
            Assert.IsFalse(NukeTargeting.Inside(single, Vector3.zero, 4));
        }
    }
}
