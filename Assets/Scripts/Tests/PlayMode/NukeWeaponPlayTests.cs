using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    public class NukeWeaponPlayTests
    {
        TestWorld world;
        NukeSilo silo;
        Extractor source;
        Vector3 coordinate;
        Vector3 Center => world.Planet.transform.TransformPoint(coordinate * world.Planet.Radius);
        [TearDown] public void Cleanup() => world?.Dispose();

        void Setup(bool falling = false)
        {
            world = TestWorld.Create(c => { if (!falling) foreach (var m in c.meteors) m.fallSpeed = 0; });
            world.Planet.RotationSpeedDeg = 0;
            silo = (NukeSilo)world.SpawnBuilding(BuildingKind.NukeSilo, Vector3.up);
            source = world.SpawnExtractor(world.Offset(Vector3.up, 25, Vector3.right), 2, 1);
            Assert.IsTrue(world.Gm.Wiring.TryConnect(source, silo, out WireCheck result), result.ToString());
            silo.EnsureRound();
            coordinate = world.Planet.transform.InverseTransformDirection(world.Offset(Vector3.up, 700, Vector3.forward)).normalized;
        }

        void Wallet(int amount) { world.Gm.Wallet.TrySpend(world.Gm.Wallet.Balance); world.SetFunds(0, amount); }

        List<Meteor> Cluster(int count, MeteorSize size = MeteorSize.Small, float altitude = 300)
        {
            var list = new List<Meteor>();
            for (int i = 0; i < count; i++)
                list.Add(world.SpawnMeteor(size, Center + world.Planet.UpAt(Center) * altitude + Vector3.right * ((i - (count - 1) / 2f) * 20)));
            return list;
        }

        Missile Fire()
        {
            Assert.IsTrue(silo.TryOrderStrike(world.Planet, coordinate, out string reason), reason);
            Assert.AreEqual(NukeState.Warning, silo.State);
            int before = world.Gm.Wallet.Amount;
            silo.Tick(3);
            Assert.AreEqual(NukeState.Launching, silo.State);
            Assert.AreEqual(before - 2170, world.Gm.Wallet.Amount);
            Assert.AreEqual(1, Missile.Active.Count);
            return silo.FlyingMissile;
        }

        [TestCase(2, MeteorSize.Small)]
        [TestCase(3, MeteorSize.Small)]
        [TestCase(3, MeteorSize.Medium)]
        [TestCase(4, MeteorSize.Large)]
        public void NoClusterInitiatesFireAndEachCanStillBeOrderedManually(int count, MeteorSize size)
        {
            Setup(); Wallet(2170); Cluster(count, size);
            silo.Tick(0);
            silo.Tick(10); Assert.AreEqual(NukeState.Idle, silo.State);
            Assert.IsTrue(silo.TryOrderStrike(world.Planet, coordinate, out string reason), reason);
            Assert.AreEqual(NukeState.Warning, silo.State);
            Assert.IsFalse(silo.TryOrderStrike(world.Planet, -coordinate, out _), "a second order cannot replace an accepted coordinate");
            Assert.AreEqual(2170, world.Gm.Wallet.Amount, "경보 시작 시 결제하지 않는다");
            Assert.AreEqual(0, silo.LaunchCount);
        }

        [Test]
        public void CoordinatesOnBothSidesOfTheFormerRangeAreAvailableIndependentlyOfRadar()
        {
            Setup(); Wallet(10850);
            Cluster(3, altitude: 1000);
            silo.Tick(0); Assert.AreEqual(NukeState.Idle, silo.State);
            foreach (float meters in new[] { 3000f, 3001f, Mathf.PI * world.Planet.Radius })
            {
                Vector3 local = world.Planet.transform.InverseTransformDirection(world.Offset(Vector3.up, meters, Vector3.forward));
                Assert.IsTrue(silo.CanOrderStrike(world.Planet, local, out string reason), reason);
                Assert.Greater(silo.FlightSecondsTo(world.Planet, local), 0d);
            }
            world.Gm.Power.Connect(source, world.SpawnRadar(world.Offset(Vector3.up, 25, Vector3.forward)));
            silo.Tick(1); Assert.AreEqual(NukeState.Idle, silo.State);
            Assert.IsFalse(silo.CanOrderStrike(world.Planet, Vector3.zero, out _));
            Assert.IsFalse(silo.TryOrderStrike(world.Planet, new Vector3(float.NaN, 0, 0), out _));
            Assert.IsTrue(silo.TryOrderStrike(world.Planet, -coordinate, out _));
            Assert.AreEqual(NukeState.Warning, silo.State);
        }

        [TestCase(399, MeteorSize.Small)]
        [TestCase(400, MeteorSize.Small)]
        [TestCase(401, MeteorSize.Small)]
        [TestCase(399, MeteorSize.Medium)]
        [TestCase(400, MeteorSize.Medium)]
        [TestCase(401, MeteorSize.Medium)]
        [TestCase(399, MeteorSize.Large)]
        [TestCase(400, MeteorSize.Large)]
        [TestCase(401, MeteorSize.Large)]
        public void MeteorBlastPortion_UsesSizePolicyAtBoundary_AndDoesNotMutateUnrelatedObjects(float distance, MeteorSize size)
        {
            Setup();
            Vector3 center = silo.LaunchSocket.position + Vector3.up * 300;
            var meteor = world.SpawnMeteor(size, center + Vector3.right * distance);
            float life = world.Planet.Life, health = meteor.Health;
            int buildings = Building.All.Count;
            NukeWarhead.ApplyMeteorBlast(center, world.Config.nuke, out int vaporized, out int damaged);
            bool inside = distance <= 400;
            Assert.AreEqual(!inside || size == MeteorSize.Large, meteor.IsAlive);
            if (size == MeteorSize.Large) Assert.AreEqual(health - (inside ? 300 : 0), meteor.Health);
            Assert.AreEqual(inside && size != MeteorSize.Large ? 1 : 0, vaporized);
            Assert.AreEqual(inside && size == MeteorSize.Large ? 1 : 0, damaged);
            Assert.AreEqual(0, Debris.All.Count);
            Assert.AreEqual(life, world.Planet.Life);
            Assert.AreEqual(buildings, Building.All.Count);
        }

        [Test]
        public void WoundedLargeMeteor_Survives_AndLowFundsRefuseWithoutCharge()
        {
            Setup(); Cluster(3);
            Wallet(2169); silo.Tick(0); silo.Tick(10);
            Assert.AreEqual(NukeState.Idle, silo.State); Assert.AreEqual(2169, world.Gm.Wallet.Amount); Assert.AreEqual(0, silo.LaunchCount);
            var large = world.SpawnMeteor(MeteorSize.Large, silo.LaunchSocket.position + Vector3.up * 300);
            large.TakeDamage(250);
            NukeWarhead.ApplyMeteorBlast(large.TargetPosition, world.Config.nuke, out _, out _);
            Assert.IsTrue(large.IsAlive); Assert.AreEqual(1, large.Health);
        }

        [Test]
        public void WarningKeepsCoordinateAfterTargetsDieButPowerLossOrSpentFundsCancelWithoutCharging()
        {
            Setup(); Wallet(2170);
            var targets = Cluster(3);
            Assert.IsTrue(silo.TryOrderStrike(world.Planet, coordinate, out _)); silo.Tick(1);
            Assert.AreEqual(2, silo.WarningRemaining, .00001f);
            targets[0].Vaporize(); silo.Tick(.1f);
            Assert.AreEqual(NukeState.Warning, silo.State); Assert.AreEqual(2170, world.Gm.Wallet.Amount);
            Assert.IsFalse(silo.TryOrderStrike(world.Planet, -coordinate, out _));
            world.Config.energy.outputByTier[3] = 0;
            silo.Tick(.1f); Assert.AreEqual(NukeState.Idle, silo.State); Assert.AreEqual(2170, world.Gm.Wallet.Amount);
            world.Config.energy.outputByTier[3] = 90;
            silo.Tick(1); Assert.AreEqual(NukeState.Idle, silo.State, "power recovery alone does not re-order");
            Assert.IsTrue(silo.TryOrderStrike(world.Planet, coordinate, out _)); silo.Tick(1);
            Assert.AreEqual(NukeState.Warning, silo.State);
            world.Gm.Wallet.TrySpend(new ResourceCost(0, 2170)); silo.Tick(3);
            Assert.AreEqual(NukeState.Idle, silo.State); Assert.AreEqual(0, world.Gm.Wallet.Amount); Assert.AreEqual(0, silo.LaunchCount);
        }

        [TestCase(1f, 180)]
        [TestCase(.5f, 360)]
        public void ReloadTakes180EffectiveSeconds_AndPausesAtZeroPower(float efficiency, int seconds)
        {
            Setup(); Wallet(10850); Cluster(3);
            var missile = Fire();
            Assert.AreEqual(180, silo.ReloadRemaining);
            missile.Step(5);
            Assert.IsTrue(silo.LastWarhead.HasExploded); Assert.AreEqual(3, silo.LastWarhead.Vaporized);
            Object.DestroyImmediate(missile.gameObject);
            world.Config.energy.outputByTier[3] = 30 * efficiency;
            Assert.AreEqual(efficiency, silo.PowerSatisfaction);
            for (int i = 0; i < seconds - 1; i++) silo.Tick(1);
            Assert.AreEqual(efficiency, silo.ReloadRemaining, .0001f);
            Assert.IsTrue(silo.Round == null, "Unity 네이티브 객체가 파괴되었다");
            world.Config.energy.outputByTier[3] = 0;
            silo.Tick(10); Assert.AreEqual(efficiency, silo.ReloadRemaining, .0001f);
            world.Config.energy.outputByTier[3] = 30 * efficiency;
            silo.Tick(1);
            Assert.AreEqual(0, silo.ReloadRemaining);
            Assert.IsNotNull(silo.Round); Assert.AreEqual(NukeState.Idle, silo.State);
            Assert.AreEqual(1, silo.GetComponentsInChildren<Missile>(true).Length);
            Metric.Log($"핵 재장전: 전력{efficiency:P0}, {seconds}초, 추가 무전력10초 정지 확인");
        }

        [Test]
        public void SafeExit_FollowsTheRotatingBody_ThenDetaches_AndFliesAt300MetersPerSecond()
        {
            Setup(); Wallet(2170); Cluster(3);
            Missile missile = Fire();
            Assert.AreEqual(300, missile.Speed);
            Vector3 first = missile.transform.position;
            missile.Step(.01f);
            Assert.AreEqual(3, Vector3.Distance(first, missile.transform.position), .01f);
            Assert.AreSame(world.Planet.transform, missile.transform.parent);
            world.Planet.transform.Rotate(Vector3.forward, 20, Space.World);
            missile.Step(.01f);
            Vector3 relative = silo.transform.InverseTransformPoint(missile.transform.position);
            Assert.Less(new Vector2(relative.x, relative.z).magnitude, .01f, "발사관의 천체 회전을 따라 수직 이탈");
            Assert.AreEqual(1, silo.HatchOpen01);
            missile.Step(.1f);
            Assert.IsNull(missile.transform.parent);
            Assert.AreEqual(NukeState.Reloading, silo.State);
            silo.Tick(1);
            Assert.AreEqual(0, silo.HatchOpen01);
            Assert.IsTrue(missile.GetComponent<NukeExhaust>().Particles.isPlaying);
        }

        [Test]
        public void CoordinatesFollowTheRotatingSurface_WhileNearbyMovingMeteorsReceiveOneBlast()
        {
            Setup(falling: true); Wallet(2170);
            world.Gm.Power.Connect(source, world.SpawnRadar(world.Offset(Vector3.up, 25, Vector3.forward)));
            Cluster(3, altitude: 500);
            Assert.IsTrue(silo.TryOrderStrike(world.Planet, coordinate, out _));
            Assert.AreEqual(NukeState.Warning, silo.State);
            for (int frame = 0; frame < 200 && (silo.LastWarhead == null || !silo.LastWarhead.HasExploded); frame++)
            {
                world.Planet.Rotate(.002f);
                for (int i = Meteor.Active.Count - 1; i >= 0; i--) Meteor.Active[i].Advance(.05f);
                silo.Tick(.05f);
                for (int i = Missile.Active.Count - 1; i >= 0; i--) Missile.Active[i].Step(.05f);
            }
            Assert.IsNotNull(silo.LastWarhead); Assert.IsTrue(silo.LastWarhead.HasExploded);
            Assert.AreEqual(3, silo.LastWarhead.Vaporized);
            Assert.AreEqual(0, Debris.All.Count);
            Assert.Less(Vector3.Distance(Center, silo.LastWarhead.ExplosionPoint), .003f);
            Assert.AreEqual(0, world.Gm.Stats.MeteorImpacts);
            Metric.Log($"수동 핵 좌표: 자전 중 조준 지표 오차 {Vector3.Distance(Center, silo.LastWarhead.ExplosionPoint):F6}m, 비행 중 운석3개 소멸, 파편/행성 충돌0");
        }

        [UnityTest]
        public IEnumerator ConsecutiveLaunches_NeverDuplicateRounds_OrChargeDuringWarning()
        {
            Setup(); Wallet(10850);
            // 수동 틱의 정확한 수명/결제를 검사하고 프레임 끝 Destroy만 실제 루프로 처리한다.
            for (int shot = 0; shot < 3; shot++)
            {
                Cluster(3);
                var missile = Fire();
                missile.Step(5);
                Assert.IsTrue(silo.LastWarhead.HasExploded);
                yield return null;
                silo.Tick(180);
                Assert.AreEqual(shot + 1, silo.LaunchCount);
                Assert.AreEqual(10850 - (shot + 1) * 2170, world.Gm.Wallet.Amount);
                Assert.AreEqual(0, Missile.Active.Count);
                Assert.AreEqual(1, silo.GetComponentsInChildren<Missile>(true).Length);
            }
        }
    }
}
