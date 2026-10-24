using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>운석 충돌: 피해 반경 안 시설만 파괴 / 행성 생명력 감소 / 게임오버</summary>
    public class MeteorImpactPlayTests
    {
        TestWorld world;

        [SetUp]
        public void SetUp() => world = TestWorld.Create();

        [TearDown]
        public void TearDown() => world.Dispose();

        [TestCase(MeteorSize.Small)]
        [TestCase(MeteorSize.Medium)]
        [TestCase(MeteorSize.Large)]
        public void Impact_DestroysOnlyBuildingsInsideTheDamageRadius(MeteorSize size)
        {
            Planet planet = world.Planet;
            MeteorConfig ms = world.Config.GetMeteor(size);
            float radius = ms.damageRadius;
            Vector3 impactDir = TestWorld.Dir(0f, 90f);
            Vector3 impactPoint = world.SurfacePoint(impactDir);

            // 반경의 0 / 50% / 98% 안쪽 3개, 102% / 150% / 250% 바깥쪽 3개 (방향을 돌려가며 배치)
            float[] insideDistances = { 0f, radius * 0.5f, radius * 0.98f };
            float[] outsideDistances = { radius * 1.02f, radius * 1.5f, radius * 2.5f };
            var inside = new List<Building>();
            var outside = new List<Building>();
            for (int i = 0; i < 3; i++)
            {
                BuildingKind kind = i % 2 == 0 ? BuildingKind.Turret : BuildingKind.Extractor;
                inside.Add(world.SpawnBuilding(kind, world.Ring(impactDir, insideDistances[i], i * 120f)));
                outside.Add(world.SpawnBuilding(kind, world.Ring(impactDir, outsideDistances[i], i * 120f + 60f)));
            }
            float lifeBefore = planet.Life;

            int destroyed = ImpactResolver.Resolve(planet, impactPoint, radius, ms.planetDamage);

            Assert.AreEqual(3, destroyed);
            Assert.IsTrue(inside.All(b => b.IsDestroyed), "반경 안의 시설은 전부 파괴");
            Assert.IsTrue(outside.All(b => !b.IsDestroyed), "반경 밖의 시설은 멀쩡");
            Assert.AreEqual(3, Building.All.Count);
            Assert.That(planet.Life, Is.EqualTo(lifeBefore - ms.planetDamage).Within(1e-4f));
            Metric.Log($"운석 충돌 {size}: 피해 반경 {radius}m -> 안쪽 {inside.Count}개 중 {inside.Count(b => b.IsDestroyed)}개 파괴, 바깥쪽 {outside.Count}개 중 {outside.Count(b => b.IsDestroyed)}개 파괴, 행성 생명력 {lifeBefore} -> {planet.Life} (-{ms.planetDamage})");
        }

        [Test]
        public void Impact_MeasuresDistanceAlongTheSurface_NotThroughThePlanet()
        {
            // 행성 반대편 건물은 직선거리(지구 내부 관통)가 아니라 지표 거리로 판정되므로 멀다.
            Vector3 impactDir = Vector3.up;
            Building far = world.SpawnBuilding(BuildingKind.Turret, Vector3.down);
            Building near = world.SpawnBuilding(BuildingKind.Turret, world.Ring(impactDir, 5f, 0f));

            ImpactResolver.Resolve(world.Planet, world.SurfacePoint(impactDir), world.Config.GetMeteor(MeteorSize.Large).damageRadius, 0f);

            Assert.IsTrue(near.IsDestroyed);
            Assert.IsFalse(far.IsDestroyed);
        }

        [Test]
        public void Impact_StillWorks_OnARotatedPlanet()
        {
            Planet planet = world.Planet;
            MeteorConfig ms = world.Config.GetMeteor(MeteorSize.Medium);
            Building inside = world.SpawnBuilding(BuildingKind.Turret, Vector3.up);
            Building outside = world.SpawnBuilding(BuildingKind.Turret, world.Ring(Vector3.up, ms.damageRadius * 2f, 0f));

            planet.Rotate(137f); // 건물은 행성의 자식이므로 함께 돈다.
            Vector3 impact = planet.SurfacePointBelow(inside.transform.position);
            ImpactResolver.Resolve(planet, impact, ms.damageRadius, ms.planetDamage);

            Assert.IsTrue(inside.IsDestroyed);
            Assert.IsFalse(outside.IsDestroyed);
        }

        [UnityTest]
        public IEnumerator Impact_ActuallyRemovesTheGameObjects_AfterTheFrame()
        {
            Building victim = world.SpawnBuilding(BuildingKind.Turret, Vector3.up);
            Building bystander = world.SpawnBuilding(BuildingKind.Turret, world.Ring(Vector3.up, 100f, 0f));

            ImpactResolver.Resolve(world.Planet, world.SurfacePoint(Vector3.up), 16f, 80f);
            yield return null;

            Assert.IsTrue(victim == null, "파괴된 시설의 GameObject가 사라져야 한다");
            Assert.IsTrue(bystander != null);
        }

        [Test]
        public void FallingMeteor_HitsTheSurface_AndWipesOutWhatIsBelowIt()
        {
            Planet planet = world.Planet;
            MeteorConfig ms = world.Config.GetMeteor(MeteorSize.Medium);
            Vector3 dir = TestWorld.Dir(40f, 20f);
            Building below = world.SpawnBuilding(BuildingKind.Turret, dir);
            Building away = world.SpawnBuilding(BuildingKind.Turret, world.Ring(dir, 200f, 0f));

            Meteor meteor = world.Gm.Waves.SpawnMeteor(MeteorSize.Medium, dir);
            float spawnAltitude = (meteor.transform.position - planet.Center).magnitude - planet.Radius;
            Assert.That(spawnAltitude, Is.EqualTo(world.Config.wave.spawnAltitude).Within(0.01f));

            const float dt = 0.02f;
            int steps = 0;
            while (meteor.IsAlive && steps < 5000)
            {
                meteor.Advance(dt);
                steps++;
            }

            float travelled = world.Config.wave.spawnAltitude - ms.visualRadius;
            float expectedSeconds = travelled / ms.fallSpeed;
            Assert.IsFalse(meteor.IsAlive);
            Assert.That(steps * dt, Is.EqualTo(expectedSeconds).Within(dt * 2f), "낙하 시간 = 낙하 거리 ÷ 낙하 속도");
            Assert.IsTrue(below.IsDestroyed);
            Assert.IsFalse(away.IsDestroyed);
            Assert.AreEqual(1, world.Gm.Stats.MeteorImpacts);
            Assert.That(planet.Life, Is.EqualTo(planet.MaxLife - ms.planetDamage).Within(1e-4f));
            Metric.Log($"운석(중) 낙하: 고도 {spawnAltitude:F1}m, 속도 {ms.fallSpeed}m/s -> {steps * dt:F2}초 만에 충돌 (기대 {expectedSeconds:F2}초), 행성 생명력 {planet.MaxLife} -> {planet.Life}");
        }

        [Test]
        public void ThePlanetDying_EndsTheGame()
        {
            Planet planet = world.Planet;
            GameState? seen = null;
            world.Gm.StateChanged += s => seen = s;
            Assert.AreEqual(GameState.Playing, world.Gm.State);

            planet.SetLife(20f);
            MeteorConfig small = world.Config.GetMeteor(MeteorSize.Small);
            ImpactResolver.Resolve(planet, world.SurfacePoint(Vector3.up), small.damageRadius, small.planetDamage);

            Assert.That(planet.Life, Is.EqualTo(0f));
            Assert.IsTrue(planet.IsDead);
            Assert.AreEqual(GameState.GameOver, world.Gm.State);
            Assert.AreEqual(GameState.GameOver, seen);
            Assert.IsFalse(world.Gm.Waves.Running, "게임오버 후 웨이브 정지");
        }
    }

    /// <summary>격추: 파편 드롭 / 중력 낙하 / 줍기</summary>
    public class DebrisPlayTests
    {
        TestWorld world;

        [SetUp]
        public void SetUp() => world = TestWorld.Create();

        [TearDown]
        public void TearDown() => world.Dispose();

        [Test]
        public void ShootingDownAMeteor_DropsDebrisOnTheSurfaceBelowIt()
        {
            Planet planet = world.Planet;
            Vector3 dir = TestWorld.Dir(70f, 35f);
            Vector3 deathPosition = planet.Center + dir * (planet.Radius + 60f);
            Meteor meteor = world.SpawnMeteor(MeteorSize.Medium, deathPosition);
            int amount = world.Config.GetMeteor(MeteorSize.Medium).debrisAmount;
            float lifeBefore = planet.Life;

            meteor.TakeDamage(1e6f);

            Assert.IsFalse(meteor.IsAlive);
            Assert.AreEqual(0, Meteor.Active.Count);
            Assert.AreEqual(1, Debris.All.Count);
            Assert.AreEqual(lifeBefore, planet.Life, "격추된 운석은 행성을 해치지 않는다");

            Debris debris = Debris.All[0];
            Assert.AreEqual(amount, debris.Amount);
            Assert.IsFalse(debris.Landed);

            // 행성 중심 방향 중력으로 떨어진다
            float previous = (debris.transform.position - planet.Center).magnitude;
            int steps = 0;
            while (!debris.Landed && steps < 2000)
            {
                debris.Fall(0.02f);
                float now = (debris.transform.position - planet.Center).magnitude;
                Assert.LessOrEqual(now, previous + 1e-4f, "계속 아래로만 이동");
                previous = now;
                steps++;
            }

            Assert.IsTrue(debris.Landed);
            float offAxis = SphereMath.AngleBetween((debris.transform.position - planet.Center).normalized, dir);
            Assert.That(offAxis, Is.LessThan(0.01f), "격추 지점 바로 아래에 떨어진다");
            Assert.That(previous, Is.EqualTo(planet.Radius + world.Config.fx.debrisRestHeight).Within(1e-3f));
            Assert.AreSame(planet.transform, debris.transform.parent, "착지하면 행성과 함께 돈다");

            float expectedFall = Mathf.Sqrt(2f * 60f / planet.Gravity);
            Metric.Log($"파편 낙하: 고도 60m에서 {steps * 0.02f:F2}초 (자유낙하 기대 {expectedFall:F2}초), 격추 지점과의 각도 오차 {offAxis:F4}°, 수량 {amount}");
        }

        [Test]
        public void FallingDebris_FollowsThePlanetRotation_SoItLandsBelowTheKillPoint()
        {
            Planet planet = world.Planet;
            Vector3 dir = TestWorld.Dir(10f, 10f);
            Meteor meteor = world.SpawnMeteor(MeteorSize.Small, planet.Center + dir * (planet.Radius + 80f));
            meteor.TakeDamage(1e6f);
            Debris debris = Debris.All[0];
            Transform landing = new GameObject("marker").transform;
            landing.SetParent(planet.transform, true); // 행성 좌표계 기준 표식
            world.Track(landing.gameObject);
            landing.position = planet.SurfacePointBelow(debris.transform.position);

            int steps = 0;
            while (!debris.Landed && steps < 2000)
            {
                planet.Rotate(world.Config.planet.rotationSpeedDeg * 0.02f); // 낙하하는 동안 행성이 돈다
                debris.Fall(0.02f);
                steps++;
            }

            float error = Vector3.Distance(planet.SurfacePointBelow(debris.transform.position), landing.position);
            Assert.That(error, Is.LessThan(0.05f), "행성 좌표계에서 같은 자리에 떨어져야 한다 (오차 " + error + "m)");
        }

        [Test]
        public void PickingUp_AddsTheAmountToTheWallet_OnlyForDebrisInRange()
        {
            Planet planet = world.Planet;
            PlayerController player = world.SpawnPlayer(Vector3.up);
            var interactor = player.GetComponent<PlayerInteractor>();
            float pickupRadius = world.Config.player.pickupRadius;

            Vector3 nearDir = world.Ring(Vector3.up, pickupRadius * 0.5f, 90f);
            Vector3 farDir = world.Ring(Vector3.up, pickupRadius * 4f, 90f);
            Debris near = LandedDebris(nearDir, 25);
            Debris far = LandedDebris(farDir, 40);

            int before = world.Gm.Wallet.Amount;
            int got = interactor.CollectNearby();

            Assert.AreEqual(25, got);
            Assert.AreEqual(before + 25, world.Gm.Wallet.Amount);
            Assert.IsTrue(near.Collected);
            Assert.IsFalse(far.Collected, "반경 밖 파편은 줍지 않는다");
            Assert.AreEqual(25, world.Gm.Stats.ResourcesCollected);

            // 가까이 가서 다시 주우면 나머지도 얻는다
            player.PlaceOnSurface(farDir);
            Assert.AreEqual(40, interactor.CollectNearby());
            Assert.AreEqual(before + 65, world.Gm.Wallet.Amount);
            Metric.Log($"파편 줍기: 자원 {before} -> {world.Gm.Wallet.Amount} (반경 {pickupRadius}m 안 25, 밖 40은 이동 후 획득)");
        }

        Debris LandedDebris(Vector3 dir, int amount)
        {
            Planet planet = world.Planet;
            Debris d = Debris.Spawn(planet.Center + dir * (planet.Radius + 0.3f), amount);
            int guard = 0;
            while (!d.Landed && guard++ < 200) d.Fall(0.02f);
            Assert.IsTrue(d.Landed);
            return d;
        }
    }

    /// <summary>웨이브: 운석대(원뿔) 생성 위치, 완전 무작위 전환, 타이머, 크기 등장 시점</summary>
    public class WavePlayTests
    {
        TestWorld world;

        [TearDown]
        public void TearDown() => world?.Dispose();

        static void BeltConfig(GameConfig c, float halfAngle)
        {
            c.wave.beltHalfAngleDeg = halfAngle;
            c.wave.spawnSpreadSeconds = 0f;   // 웨이브 시작과 동시에 전부 생성
            c.wave.baseMeteorCount = 30;
            c.wave.meteorCountGrowth = 0;
            c.wave.maxMeteorCount = 30;
        }

        [TestCase(10f)]
        [TestCase(25f)]
        [TestCase(60f)]
        public void WaveSpawns_StayInsideTheConfiguredCone(float halfAngle)
        {
            world = TestWorld.Create(c => BeltConfig(c, halfAngle));
            Planet planet = world.Planet;
            WaveManager waves = world.Gm.Waves;

            float maxAngle = 0f;
            int total = 0;
            var centers = new List<Vector3>();
            for (int wave = 0; wave < 40; wave++)
            {
                waves.StartWave();
                centers.Add(waves.BeltCenter);
                Assert.AreEqual(30, Meteor.Active.Count, "웨이브 " + (wave + 1));
                foreach (Meteor m in Meteor.Active.ToArray())
                {
                    Vector3 offset = m.transform.position - planet.Center;
                    float angle = SphereMath.AngleBetween(offset.normalized, waves.BeltCenter);
                    maxAngle = Mathf.Max(maxAngle, angle);
                    total++;
                    Assert.That(offset.magnitude, Is.EqualTo(planet.Radius + world.Config.wave.spawnAltitude).Within(0.01f), "생성 고도");
                    Object.DestroyImmediate(m.gameObject);
                }
            }

            Assert.LessOrEqual(maxAngle, halfAngle + 0.05f, "운석대 밖에서 생성된 운석이 있다");
            Assert.GreaterOrEqual(maxAngle, halfAngle * 0.9f, "원뿔 가장자리까지 쓰여야 한다");
            int differentCenters = 0;
            for (int i = 1; i < centers.Count; i++)
            {
                if (SphereMath.AngleBetween(centers[i], centers[i - 1]) > 5f) differentCenters++;
            }
            Assert.GreaterOrEqual(differentCenters, 35, "웨이브마다 중심 방향이 새로 정해진다");
            Metric.Log($"운석대 생성 위치: 설정 반각 {halfAngle}° / 웨이브 40회 × 30개 = {total}개 / 최대 각도 {maxAngle:F3}° / 중심이 바뀐 웨이브 {differentCenters}/39");
        }

        [Test]
        public void HalfAngle180_SpawnsFromAnywhere()
        {
            world = TestWorld.Create(c => BeltConfig(c, 180f));
            WaveManager waves = world.Gm.Waves;
            Planet planet = world.Planet;

            int behind = 0, total = 0;
            float maxAngle = 0f;
            for (int wave = 0; wave < 60; wave++)
            {
                waves.StartWave();
                foreach (Meteor m in Meteor.Active.ToArray())
                {
                    float angle = SphereMath.AngleBetween((m.transform.position - planet.Center).normalized, waves.BeltCenter);
                    maxAngle = Mathf.Max(maxAngle, angle);
                    if (angle > 90f) behind++;
                    total++;
                    Object.DestroyImmediate(m.gameObject);
                }
            }

            float fraction = behind / (float)total;
            Assert.AreEqual(0.5f, fraction, 0.05f, "운석대가 없으면 중심 반대쪽 반구에도 절반이 생성");
            Assert.Greater(maxAngle, 170f);
            Metric.Log($"운석대 해제(반각 180°): {total}개 중 중심 반대쪽 반구 {fraction:P1}, 최대 각도 {maxAngle:F1}°");
        }

        [Test]
        public void WaveTimer_StartsTheFirstWaveAfterTheDelay_ThenEveryInterval()
        {
            world = TestWorld.Create(c =>
            {
                c.wave.firstWaveDelay = 10f;
                c.wave.waveInterval = 20f;
                c.wave.spawnSpreadSeconds = 0f;
                c.wave.baseMeteorCount = 1;
                c.wave.meteorCountGrowth = 0;
            }, withWaves: true);
            WaveManager waves = world.Gm.Waves;
            Assert.That(waves.TimeToNextWave, Is.EqualTo(10f).Within(1e-4f));

            const float dt = 0.1f;
            var times = new List<float>();
            int last = 0;
            for (int i = 1; i <= 700; i++)
            {
                waves.Tick(dt);
                if (waves.WaveNumber != last)
                {
                    times.Add(i * dt);
                    last = waves.WaveNumber;
                }
            }

            Assert.GreaterOrEqual(times.Count, 3);
            Assert.That(times[0], Is.EqualTo(10f).Within(0.15f));
            Assert.That(times[1], Is.EqualTo(30f).Within(0.15f));
            Assert.That(times[2], Is.EqualTo(50f).Within(0.15f));
            Metric.Log($"웨이브 타이머: 1웨이브 {times[0]:F1}초, 2웨이브 {times[1]:F1}초, 3웨이브 {times[2]:F1}초 (설정: 첫 웨이브 10초, 간격 20초)");
        }

        [Test]
        public void SpawnSpread_StaggersTheMeteorsOverTime()
        {
            world = TestWorld.Create(c =>
            {
                c.wave.spawnSpreadSeconds = 10f;
                c.wave.baseMeteorCount = 20;
                c.wave.meteorCountGrowth = 0;
                c.wave.maxMeteorCount = 20;
            });
            WaveManager waves = world.Gm.Waves;
            waves.Running = true; // Tick이 진행되도록 (테스트 월드는 기본적으로 웨이브가 꺼져 있다)

            waves.StartWave();
            int immediately = Meteor.Active.Count;
            Assert.Less(immediately, 20, "한꺼번에 나오지 않고 흩어져 나온다");
            Assert.AreEqual(20, immediately + waves.PendingCount);

            for (int i = 0; i < 110; i++) waves.Tick(0.1f); // 11초
            Assert.AreEqual(20, Meteor.Active.Count);
            Assert.AreEqual(0, waves.PendingCount);
        }

        [Test]
        public void MeteorSizes_AppearOnlyFromTheirFirstWave()
        {
            world = TestWorld.Create();
            WaveManager waves = world.Gm.Waves;
            MeteorConfig[] ms = world.Config.meteors;

            var seenByWave = new Dictionary<int, HashSet<MeteorSize>>();
            foreach (int wave in new[] { 1, ms[1].firstWave, ms[2].firstWave, 99 })
            {
                var set = new HashSet<MeteorSize>();
                for (int i = 0; i < 4000; i++) set.Add(waves.PickSize(wave));
                seenByWave[wave] = set;
            }

            CollectionAssert.AreEquivalent(new[] { MeteorSize.Small }, seenByWave[1]);
            CollectionAssert.IsSubsetOf(seenByWave[ms[1].firstWave], new[] { MeteorSize.Small, MeteorSize.Medium });
            CollectionAssert.Contains(seenByWave[ms[1].firstWave], MeteorSize.Medium);
            CollectionAssert.AreEquivalent(new[] { MeteorSize.Small, MeteorSize.Medium, MeteorSize.Large }, seenByWave[99]);
        }
    }
}
