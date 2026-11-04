using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    public sealed class Phase8NuclearImpactPlayTests
    {
        TestWorld world;
        GameManager Gm => world.Gm;
        Planet Planet => world.Planet;
        [TearDown] public void Cleanup() => world?.Dispose();

        void Create(bool player = false, bool headquarters = false, bool resources = false)
        {
            world = TestWorld.Create(c =>
            {
                c.planet.rotationSpeedDeg = 0;
                c.resources.spawnClearRadius = 0; // the resource fixture needs its natural geometry, including initially unstreamed cells
            }, withPlayer: player, withHeadquarters: headquarters, withResources: resources);
        }
        Vector3 AlongMeridian(double metres)
        {
            double angle = metres / Planet.Radius;
            return new Vector3((float)Math.Sin(angle), (float)Math.Cos(angle), 0);
        }
        void Blast(Vector3 local) => NuclearImpact.Detonate(Gm, Planet, local, world.Config.nuke);

        [TestCase(399.9, true)]
        [TestCase(400.0, true)]
        [TestCase(400.1, false)]
        public void BlastFootprintUsesTheSameInclusiveEdgeForFriendlyWarningAndActualActors(double metres, bool inside)
        {
            Create();
            Vector3 local = AlongMeridian(metres);
            var enemy = Enemy.Spawn(Gm, EnemyKind.Spider, Planet, local);
            var nest = Nest.Spawn(Gm, Planet, local, 8001);
            var building = world.SpawnBuildingLocal(Planet, BuildingKind.Turret, local);
            Assert.That(MapMath.SurfaceDistance(Vector3.up, nest.LocalDirection, Planet.Radius), Is.EqualTo(metres).Within(.0001));
            Assert.AreEqual(inside, NuclearImpact.HasFriendlyBuilding(Planet, Vector3.up, world.Config.nuke.blastRadius));
            float eHp = enemy.Health, nHp = nest.Health, bHp = building.HitPoints;
            Blast(Vector3.up);
            Assert.AreEqual(!inside, enemy.IsAlive);
            Assert.AreEqual(!inside, nest.IsAlive);
            Assert.AreEqual(!inside, building.IsAlive);
            Assert.AreEqual(inside ? 0 : eHp, enemy.Health);
            Assert.AreEqual(inside ? 0 : nHp, nest.Health);
            Assert.AreEqual(inside ? 0 : bHp, building.HitPoints);
            Assert.AreEqual(1, Gm.Radiation.Zones.Count);
        }

        [Test]
        public void BlastingOwnHeadquartersResolvesOtherBuildingsActorsAndEffectsBeforeEndingTheGame()
        {
            Create(headquarters: true);
            Headquarters hq = Gm.Headquarters;
            Vector3 origin = hq.transform.localPosition.normalized;
            var turret = world.SpawnBuildingLocal(Planet, BuildingKind.Turret, world.Offset(origin, 35, Vector3.forward));
            var enemy = Enemy.Spawn(Gm, EnemyKind.Insect, Planet, world.Offset(origin, 90, Vector3.right));
            var remote = world.SpawnBuildingLocal(Planet, BuildingKind.Radar, -origin);
            Assert.IsTrue(NuclearImpact.HasFriendlyBuilding(Planet, origin, world.Config.nuke.blastRadius));
            Blast(origin);
            Assert.IsFalse(hq.IsAlive); Assert.IsFalse(turret.IsAlive); Assert.IsFalse(enemy.IsAlive);
            Assert.IsTrue(remote.IsAlive); Assert.AreEqual(GameState.GameOver, Gm.State);
            Assert.AreEqual(GameOverReason.HeadquartersDestroyed, Gm.EndReason);
            Assert.AreEqual(1, Gm.Radiation.Zones.Count);
        }

        ResourceNode UnstreamedNode(ResourceKind kind)
        {
            Assert.AreEqual(0, Gm.Resources.LoadedCellCount);
            var records = new List<ResourceNode>();
            int depth = world.Config.resources.cellDepth, mid = (1 << depth) / 2;
            for (int x = mid - 2; x < mid + 8; x++)
            for (int y = mid - 2; y < mid + 8; y++)
            {
                // Generate the real seed's geometry without loading/caching a field cell.
                ResourceMath.GenerateCell(world.Config.resources, Planet.Radius, new ChunkId(2, depth, x, y), records);
                foreach (var node in records) if (node.Kind == kind) return node;
            }
            Assert.Fail("the fixed world needs a natural " + kind + " in the test neighbourhood"); return default;
        }
        Vector3 CentreAt(ResourceNode node, double metres)
        {
            // The target is a real arbitrary float direction from the seed. Pick a bearing where its
            // requested distance is representable as that exact float, before applying any damage.
            // A shape constructor using float Quaternion.AngleAxis can put a nominal 400m just outside.
            DVec3 n = DVec3.From(node.LocalDirection).Normalized;
            DVec3 east = OrbitMath.ReferenceDirection(node.LocalDirection), north = DVec3.Cross(n, east);
            double distanceAngle = metres / Planet.Radius;
            for (int i = 0; i < 360; i++)
            {
                double bearing = i * Math.PI / 180;
                DVec3 tangent = east * Math.Cos(bearing) + north * Math.Sin(bearing);
                Vector3 centre = (n*Math.Cos(distanceAngle) + tangent*Math.Sin(distanceAngle)).ToVector3();
                Vector3 unit = DVec3.From(centre).Normalized.ToVector3();
                double actual = MapMath.SurfaceDistance(unit, node.LocalDirection, Planet.Radius);
                if ((float)actual == (float)metres) return centre;
            }
            Assert.Fail("could not construct the requested exact single-precision surface distance " + metres); return default;
        }
        [TestCase(ResourceKind.Wood, 399.9, true)]
        [TestCase(ResourceKind.Wood, 400.0, true)]
        [TestCase(ResourceKind.Wood, 400.1, false)]
        [TestCase(ResourceKind.Ore, 399.9, true)]
        [TestCase(ResourceKind.Ore, 400.0, true)]
        [TestCase(ResourceKind.Ore, 400.1, false)]
        public void ActualUnstreamedSeedNodesRespectBlastThenRemainDepletedThroughContamination(ResourceKind kind, double metres, bool destroyed)
        {
            Create(resources: true);
            ResourceNode node = UnstreamedNode(kind);
            ResourceHandle handle = new ResourceHandle(Planet, node.Id);
            var field = Gm.Resources;
            int reserve = field.Remaining(handle); Assert.Greater(reserve, 0);
            Vector3 centre = CentreAt(node, metres);
            int beforeVersion = field.GetObstacleVersion(Planet, node.Id.Cell);
            ResourceCost beforeWallet = Gm.Wallet.Balance; int beforeCollected = Gm.Stats.ResourcesCollected;
            Blast(centre);
            Assert.AreEqual(0, field.LoadedCellCount, "blast operates even outside every rendered resource cell");
            Assert.AreEqual(beforeWallet, Gm.Wallet.Balance); Assert.AreEqual(beforeCollected, Gm.Stats.ResourcesCollected);
            Assert.AreEqual(destroyed ? 0 : reserve, field.Remaining(handle));
            if (destroyed) Assert.Greater(field.GetObstacleVersion(Planet, node.Id.Cell), beforeVersion);
            else
            {
                int granted = 0;
                while (field.Remaining(handle) > 0)
                {
                    Assert.IsTrue(field.TryGather(handle, out ResourceCost gained));
                    granted += gained.Total;
                    Assert.LessOrEqual(granted, reserve);
                }
                Assert.AreEqual(reserve, granted, "living nodes in the 400–600m annulus can still be harvested");
            }
            Gm.SetPlayTime(601);
            Assert.IsFalse(field.IsAvailable(handle), "both vanilla regrowth deadlines have elapsed");
            Gm.SetPlayTime(7199.99);
            Assert.AreEqual(0, field.Remaining(handle)); Assert.IsFalse(field.TryGather(handle, out _));
            Gm.SetPlayTime(7200);
            Assert.IsTrue(field.IsAvailable(handle)); Assert.AreEqual(reserve, field.Remaining(handle));
            Assert.AreEqual(0, field.LoadedCellCount);
        }
        [TestCase(0, 5)]
        [TestCase(300, 3)]
        [TestCase(600, 1)]
        [TestCase(600.1, 0)]
        public void ExposureDamagesPlayerAndEnemyUsingTheirActualPositions(double metres, float dps)
        {
            Create(player: true);
            Vector3 dir = AlongMeridian(metres);
            Gm.Player.EnterBody(Planet, dir, 0, Vector3.forward);
            Enemy enemy = Enemy.Spawn(Gm, EnemyKind.Spider, Planet, dir);
            Gm.Radiation.Add(Planet, Vector3.up);
            float playerHp = Gm.PlayerHealth.HitPoints, enemyHp = enemy.Health;
            Gm.AdvancePlayTime(1); Gm.Radiation.SimStep(1);
            Assert.That(playerHp - Gm.PlayerHealth.HitPoints, Is.EqualTo(dps).Within(.0001f));
            Assert.That(enemyHp - enemy.Health, Is.EqualTo(dps).Within(.0001f));
            Assert.AreEqual(dps > 0, Gm.Radiation.RemainingAt(Gm.Player.transform.position) > 0);
            Gm.Radiation.SimStep(1);
            Assert.That(playerHp - Gm.PlayerHealth.HitPoints, Is.EqualTo(dps).Within(.0001f), "a duplicate step at the same clock cannot apply dose twice");
        }
        [TestCase(1)]
        [TestCase(64)]
        public void SimulationPipelineAppliesOnlyTheFractionOfAFrameBeforeTwoHourExpiry(int multiplier)
        {
            Create(player: true);
            Gm.Player.EnterBody(Planet, Vector3.up, 0, Vector3.forward);
            Gm.Radiation.Add(Planet, Vector3.up);
            Assert.AreEqual(7200, Gm.Radiation.Zones[0].ExpiresAt);
            const double activeTail = 129d / 256;
            Gm.SetPlayTime(7200 - activeTail);
            float hp = Gm.PlayerHealth.HitPoints;
            world.UseMultiplier(multiplier); world.RunSimFrames(64/multiplier, 1f/64);
            Assert.That(Gm.PlayTime, Is.EqualTo(7201 - activeTail).Within(.000001));
            Assert.AreEqual(0, Gm.Radiation.Zones.Count);
            Assert.That(hp - Gm.PlayerHealth.HitPoints, Is.EqualTo(5 * activeTail).Within(.0001),
                "the final partial step is identical at 1x and 64x");
            Assert.AreEqual(0, Gm.Radiation.RemainingAt(Gm.Player.transform.position));
        }

        [Test]
        public void PilotWarningAndActualDoseFollowTheShipAcrossTheZone()
        {
            Create(player: true);
            var pad = (LaunchPad)world.SpawnBuildingLocal(Planet, BuildingKind.LaunchPad, Vector3.up);
            world.SetFunds(5000, 5000);
            Assert.IsTrue(Gm.Ships.UseShipyard(pad, Gm.Player));
            Spaceship ship = Gm.Ships.Ship;
            Assert.IsNotNull(ship);
            Gm.Player.transform.position = ship.BoardSocket.position;
            Assert.IsTrue(Gm.Ships.Board(Gm.Player));
            Gm.Radiation.Add(Planet, Vector3.down);
            ship.BeginFlight(Planet.CenterExact + DVec3.From(Vector3.down) * (Planet.Radius + 10), Vector3.zero, Quaternion.identity);
            var root = new GameObject("Pilot warning fixture", typeof(RectTransform));
            world.Track(root);
            var vitals = new HudVitalsPanel(Gm, root.transform);
            Assert.AreEqual(0, Gm.Radiation.RemainingAt(Gm.Player.transform.position));
            Assert.Greater(Gm.Radiation.PlayerRemaining, 0);
            vitals.Refresh(); StringAssert.Contains("방사능 경고", vitals.Content);
            float hp = Gm.PlayerHealth.HitPoints;
            Gm.AdvancePlayTime(1); Gm.Radiation.SimStep(1);
            Assert.Less(Gm.PlayerHealth.HitPoints, hp);
            ship.BeginFlight(Planet.CenterExact + DVec3.From(Vector3.down) * (Planet.Radius + 650), Vector3.zero, Quaternion.identity);
            Assert.AreEqual(0, Gm.Radiation.PlayerRemaining);
            vitals.Refresh(); StringAssert.DoesNotContain("방사능", vitals.Content);
            hp = Gm.PlayerHealth.HitPoints; Gm.AdvancePlayTime(1); Gm.Radiation.SimStep(1);
            Assert.AreEqual(hp, Gm.PlayerHealth.HitPoints);
        }
    }
}
