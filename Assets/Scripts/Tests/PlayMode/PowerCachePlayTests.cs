using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>변경이 없는 동안 전력망 결과를 재사용하고, 이벤트와 공개 설정 직접 변경은 같은 프레임에 반영한다.</summary>
    public sealed class PowerCachePlayTests
    {
        TestWorld world;
        PowerNetwork Power => world.Gm.Power;

        [TearDown] public void Cleanup() => world?.Dispose();

        [UnityTest]
        public IEnumerator StableFramesReuseResults_AndLegacySwitchRestoresOneSolvePerFrame()
        {
            world = TestWorld.Create();
            Extractor source = world.SpawnExtractor(Vector3.up);
            Turret turret = world.SpawnTurret(world.Offset(Vector3.up, 20f, Vector3.forward));
            Power.Connect(source, turret);
            yield return null;
            yield return null;
            PowerGrid grid = turret.Grid;
            int before = Power.SolveCount;
            for (int i = 0; i < 8; i++)
            {
                yield return null;
                Assert.AreSame(grid, turret.Grid);
                Assert.AreEqual(before, Power.SolveCount, "프레임만 지나면 재계산하지 않는다");
            }
            Power.LegacyRefreshPerFrame = true;
            Power.Refresh(true);
            before = Power.SolveCount;
            for (int i = 1; i <= 4; i++)
            {
                yield return null;
                Power.Refresh();
                Assert.AreEqual(before + i, Power.SolveCount, "기존 경로는 매 프레임 정확히 한 번");
                Power.Refresh();
                Assert.AreEqual(before + i, Power.SolveCount, "같은 프레임의 반복 조회는 기존 경로도 재사용");
                Assert.AreEqual(30f, turret.Grid.Production);
                Assert.AreEqual(12f, turret.Grid.Consumption);
            }
            Power.LegacyRefreshPerFrame = false;
            before = Power.SolveCount;
            for (int i = 0; i < 4; i++)
            {
                yield return null;
                Power.Refresh();
            }
            Assert.AreEqual(before, Power.SolveCount, "비교 스위치를 끄면 즉시 변경 기반 계산으로 복귀");
        }

        [Test]
        public void WireAndLifeEventsInvalidateImmediately_AndForceAlwaysSolves()
        {
            world = TestWorld.Create();
            Extractor source = world.SpawnExtractor(Vector3.up);
            Turret turret = world.SpawnTurret(world.Offset(Vector3.up, 20f, Vector3.forward));
            Assert.AreEqual(0f, turret.Grid.Production);
            int before = Power.SolveCount;
            int frame = Time.frameCount;
            Assert.IsTrue(Power.Connect(source, turret));
            Assert.AreEqual(30f, turret.Grid.Production);
            Assert.AreEqual(before + 1, Power.SolveCount);
            Assert.IsFalse(Power.Connect(source, turret));
            Power.Refresh();
            Assert.AreEqual(before + 1, Power.SolveCount, "같은 연결은 무효화하지 않는다");
            world.Planet.SetLife(world.Planet.MaxLife * 0.5f);
            Assert.AreEqual(15f, turret.Grid.Production);
            Assert.AreEqual(before + 2, Power.SolveCount);
            Assert.IsTrue(Power.Disconnect(source, turret));
            Assert.AreEqual(0f, turret.Grid.Production);
            Assert.AreEqual(before + 3, Power.SolveCount);
            Power.Refresh(true);
            Assert.AreEqual(before + 4, Power.SolveCount);
            Assert.AreEqual(frame, Time.frameCount, "모든 결과가 프레임 진행 없이 바뀐다");
        }

        [Test]
        public void BuildDestroyAndUpgradeInvalidateTheCachedNodes()
        {
            world = TestWorld.Create();
            Extractor first = world.SpawnExtractor(Vector3.up);
            Power.Refresh();
            int before = Power.SolveCount;
            Extractor second = world.SpawnExtractor(world.Offset(Vector3.up, 30f, Vector3.forward), 1, 1);
            Power.Refresh();
            Assert.AreEqual(60f, Power.TotalProduction);
            Assert.AreEqual(before + 1, Power.SolveCount);
            first.Break();
            Power.Refresh();
            Assert.AreEqual(30f, Power.TotalProduction);
            Assert.AreEqual(before + 2, Power.SolveCount);
            TestWorld.Fund(world.Gm.Wallet, 500, 500);
            Assert.IsTrue(world.Gm.Buildings.TryUpgrade(second, out _));
            Assert.AreEqual(1, Power.Grids.Count);
            Assert.AreEqual(45f, Power.TotalProduction);
            Assert.AreEqual(before + 3, Power.SolveCount, "업그레이드의 여러 무효화 알림을 다음 질의에서 한 번 처리");
        }

        [Test]
        public void OutputArrayContentAndLengthChangesInvalidate_EqualCopiesDoNot()
        {
            world = TestWorld.Create();
            Extractor source = world.SpawnExtractor(Vector3.up, 2, 1);
            Assert.AreEqual(90f, source.Grid.Production);
            int before = Power.SolveCount;
            world.Config.energy.outputByTier[3] = 81f;
            Assert.AreEqual(81f, source.Grid.Production, "같은 배열의 원소 수정");
            Assert.AreEqual(before + 1, Power.SolveCount);
            PowerGrid same = source.Grid;
            world.Config.energy.outputByTier = (float[])world.Config.energy.outputByTier.Clone();
            Assert.AreSame(same, source.Grid, "참조만 바뀌고 값은 같으면 결과 재사용");
            Assert.AreEqual(before + 1, Power.SolveCount);
            world.Config.energy.outputByTier = new[] { 4f, 8f };
            Assert.AreEqual(8f, source.Grid.Production, "배열 축소 시 높은 레벨은 마지막 값");
            world.Config.energy.outputByTier = Array.Empty<float>();
            Assert.AreEqual(0f, source.Grid.Production);
            same = source.Grid;
            world.Config.energy.outputByTier = null;
            Assert.AreSame(same, source.Grid, "null과 빈 배열의 출력은 동일하게 0");
            world.Config.energy.outputByTier = new[] { 1f, 2f, 3f, 4f, 5f, 6f, 7f, 8f, 9f, 10f, 11f, 12f };
            Assert.AreEqual(4f, source.Grid.Production, "기존 9개 스냅샷 용량보다 커져도 감지");
            Assert.AreEqual(before + 4, Power.SolveCount);
        }

        [TestCase(BuildingKind.Turret)]
        [TestCase(BuildingKind.MissileLauncher)]
        [TestCase(BuildingKind.Laser)]
        [TestCase(BuildingKind.ShieldGenerator)]
        [TestCase(BuildingKind.Radar)]
        public void EveryConsumerConfigChangeInvalidatesInTheSameFrame(BuildingKind kind)
        {
            world = TestWorld.Create();
            Building consumer = world.SpawnBuilding(kind, Vector3.up);
            if (consumer is Laser laser)
            {
                world.SpawnMeteor(MeteorSize.Large, world.SurfacePoint(Vector3.up) + Vector3.up * 100f);
                laser.Tick(0f);
                Assert.IsTrue(laser.IsEngaging);
            }
            float expected = consumer.Consumption + 7f;
            Power.Refresh();
            int before = Power.SolveCount;
            int pylonBefore = Power.PylonRecomputeCount;
            switch (kind)
            {
                case BuildingKind.Turret: world.Config.turret.energyConsumption = expected; break;
                case BuildingKind.MissileLauncher: world.Config.missileLauncher.energyConsumption = expected; break;
                case BuildingKind.Laser: world.Config.laser.energyConsumption = expected; break;
                case BuildingKind.ShieldGenerator: world.Config.shield.energyConsumption = expected; break;
                case BuildingKind.Radar: world.Config.radar.energyConsumption = expected; break;
            }
            Assert.AreEqual(expected, consumer.Grid.Consumption);
            Assert.AreEqual(before + 1, Power.SolveCount);
            Assert.AreEqual(pylonBefore, Power.PylonRecomputeCount, "소비 설정은 근접 간선을 다시 만들지 않는다");
        }

        [Test]
        public void AsteroidOutputMultiplierChangesInvalidateWithoutPlanetLifeChanges()
        {
            world = TestWorld.Create(asteroids: true);
            Extractor source = (Extractor)world.SpawnBuilding(world.AsteroidNamed("L1"), BuildingKind.Extractor, Vector3.up);
            Assert.AreEqual(15f, source.Grid.Production);
            int before = Power.SolveCount;
            world.Config.asteroid.extractorOutputMultiplier = 0.25f;
            Assert.AreEqual(7.5f, source.Grid.Production);
            Assert.AreEqual(before + 1, Power.SolveCount);
            world.Planet.SetLife(world.Planet.MaxLife * 0.5f);
            Assert.AreEqual(7.5f, source.Grid.Production, "소행성 출력은 행성 생명력과 무관");
        }

        [Test]
        public void PylonRadiusChangesAreDetectedByDirectLinkAndGridQueries()
        {
            world = TestWorld.Create();
            Pylon pylon = world.SpawnPylon(Vector3.up);
            Extractor source = world.SpawnExtractor(world.Offset(Vector3.up, 90f, Vector3.forward));
            Assert.IsFalse(Power.IsPylonLinked(pylon, source));
            Assert.AreEqual(2, Power.Grids.Count);
            int solves = Power.SolveCount, links = Power.PylonRecomputeCount;
            world.Config.pylon.radius = 100f;
            Assert.IsTrue(Power.IsPylonLinked(pylon, source), "그리드를 읽기 전 근접 간선만 질의해도 갱신");
            Assert.AreEqual(links + 1, Power.PylonRecomputeCount);
            Assert.AreEqual(1, Power.Grids.Count);
            Assert.AreEqual(solves + 1, Power.SolveCount);
            world.Config.pylon.radius = 20f;
            Assert.AreEqual(2, Power.Grids.Count, "그리드 질의부터 해도 반경 변경 감지");
            Assert.AreEqual(links + 2, Power.PylonRecomputeCount);
            Assert.AreEqual(solves + 2, Power.SolveCount);
        }

        [Test]
        public void PylonRadiusCallbackRemainsAuthoritative_WithoutAConfigSource()
        {
            world = TestWorld.Create();
            Pylon pylon = world.SpawnPylon(Vector3.up);
            Extractor source = world.SpawnExtractor(world.Offset(Vector3.up, 90f, Vector3.forward));
            float radius = 60f;
            var callbackNetwork = new PowerNetwork(() => radius);
            callbackNetwork.MarkLinksDirty();
            Assert.IsFalse(callbackNetwork.IsPylonLinked(pylon, source));
            radius = 100f;
            Assert.IsTrue(callbackNetwork.IsPylonLinked(pylon, source));
            var bothSources = new PowerNetwork(() => radius, settingsSource: () => world.Config);
            bothSources.MarkLinksDirty();
            Assert.IsTrue(bothSources.IsPylonLinked(pylon, source));
            radius = 20f;
            world.Config.pylon.radius = 10000f;
            Assert.IsFalse(bothSources.IsPylonLinked(pylon, source), "기존 callback이 설정 반경보다 우선");
        }

        [Test]
        public void ConfigChangesInvalidateDetectionBeforeAnyExplicitPowerQuery()
        {
            world = TestWorld.Create();
            Radar radar = world.SpawnRadar(Vector3.up);
            Extractor source = world.SpawnExtractor(world.Offset(Vector3.up, 30f, Vector3.forward));
            Power.Connect(source, radar);
            // 레이더는 현재 머리 위가 아니라 예상 낙하 지점을 담당한다. 기본 낙하 속도/행성 자전을 유지하며
            // 실제 웨이브와 같은 선행 회전으로 생성해야 1200m의 대형이 이 레이더 위에 떨어진다.
            Assert.IsTrue(radar.TryGetPlanetDirection(world.Planet, out Vector3 impact));
            MeteorConfig meteorConfig = world.Config.GetMeteor(MeteorSize.Large);
            float fallSeconds = DropZoneMath.FallSeconds(1200f, meteorConfig.visualRadius, meteorConfig.fallSpeed);
            Vector3 direction = DropZoneMath.SpawnDirection(impact, world.Planet.Axis, world.Planet.SpinDegrees,
                world.Planet.RotationSpeedDeg, fallSeconds);
            Meteor meteor = world.SpawnMeteor(MeteorSize.Large, world.Planet.Center + direction * (world.Planet.Radius + 1200f));
            double impactOffset = DropZoneMath.AngleRad(impact, meteor.ImpactLocalDirection) * world.Planet.Radius;
            Assert.Less(impactOffset, 1d, "예상 낙하 지점이 레이더 중심과 1m 이내인 시험 준비");
            Assert.IsTrue(meteor.IsDetected);
            int before = Power.SolveCount, snapshot = world.Gm.Detection.SnapshotCount;
            int frame = Time.frameCount;
            world.Config.energy.outputByTier[0] = 5f;
            Assert.IsFalse(meteor.IsDetected, "Power.Version을 먼저 읽는 탐지 캐시도 즉시 새 효율 50%를 사용");
            Assert.AreEqual(before + 1, Power.SolveCount);
            Assert.AreEqual(snapshot + 1, world.Gm.Detection.SnapshotCount);
            world.Config.radar.energyConsumption = 5f;
            Assert.IsTrue(meteor.IsDetected, "소비 감소 후 같은 프레임에서 다시 탐지");
            Assert.AreEqual(before + 2, Power.SolveCount);
            Assert.AreEqual(frame, Time.frameCount);
        }

        [Test]
        public void LaserEngagementEventsInvalidate_StableEngagementDoesNot()
        {
            world = TestWorld.Create();
            Laser laser = world.SpawnLaser(Vector3.up);
            Extractor source = world.SpawnExtractor(world.Offset(Vector3.up, 30f, Vector3.forward));
            Power.Connect(source, laser);
            Assert.AreEqual(0f, laser.Grid.Consumption);
            int before = Power.SolveCount;
            Meteor meteor = world.SpawnMeteor(MeteorSize.Large, world.SurfacePoint(Vector3.up) + Vector3.up * 100f);
            laser.Tick(0f);
            Assert.AreEqual(18f, laser.Grid.Consumption);
            Assert.AreEqual(before + 1, Power.SolveCount);
            for (int i = 0; i < 20; i++) laser.Tick(0f);
            Assert.AreEqual(before + 1, Power.SolveCount);
            meteor.TakeDamage(meteor.Health);
            laser.Tick(0f);
            Assert.AreEqual(0f, laser.Grid.Consumption);
            Assert.AreEqual(before + 2, Power.SolveCount);
        }

        [Test]
        public void TransmissionSetChangesInvalidate_IdenticalSetsDoNot()
        {
            world = TestWorld.Create();
            Extractor source = world.SpawnExtractor(Vector3.up);
            Transmitter transmitter = world.SpawnTransmitter(world.Offset(Vector3.up, 20f, Vector3.forward));
            Receiver receiver = world.SpawnReceiver(world.Offset(Vector3.up, 200f, Vector3.forward));
            Turret turret = world.SpawnTurret(world.Offset(Vector3.up, 220f, Vector3.forward));
            Power.Connect(source, transmitter);
            Power.Connect(receiver, turret);
            Assert.AreEqual(0f, turret.Grid.Production);
            int before = Power.SolveCount;
            var pairs = new[] { new BuildingPair(transmitter, receiver) };
            Assert.IsTrue(Power.SetTransmissionPairs(pairs));
            Assert.AreEqual(30f, turret.Grid.Production);
            Assert.AreEqual(before + 1, Power.SolveCount);
            Assert.IsFalse(Power.SetTransmissionPairs(pairs));
            Power.Refresh();
            Assert.AreEqual(before + 1, Power.SolveCount);
            Assert.IsTrue(Power.SetTransmissionPairs(Array.Empty<BuildingPair>()));
            Assert.AreEqual(0f, turret.Grid.Production);
            Assert.AreEqual(before + 2, Power.SolveCount);
        }

        [Test]
        public void AnUnchangedNaNSettingDoesNotInvalidateEveryRead()
        {
            world = TestWorld.Create();
            world.SpawnExtractor(Vector3.up);
            Power.Refresh();
            world.Config.turret.energyConsumption = float.NaN;
            Power.Refresh();
            int before = Power.SolveCount, version = Power.Version;
            for (int i = 0; i < 100; i++)
            {
                Power.Refresh();
                Assert.AreEqual(version, Power.Version);
            }
            Assert.AreEqual(before, Power.SolveCount);
        }
    }
}
