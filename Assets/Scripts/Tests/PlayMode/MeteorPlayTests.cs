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
            float travelled = world.Config.wave.spawnAltitude - ms.visualRadius;
            float expectedSeconds = travelled / ms.fallSpeed;
            int maxSteps = Mathf.CeilToInt(expectedSeconds / dt) * 2;   // 생성 고도 8000m: 중형 약 266.6초 = 13329스텝 (2차 2단계: 이전 고도 200m 에서는 5000스텝 상한으로 충분했다)
            int steps = 0;
            while (meteor.IsAlive && steps < maxSteps)
            {
                meteor.Advance(dt);
                steps++;
            }

            Assert.IsFalse(meteor.IsAlive);
            Assert.That(steps * dt, Is.EqualTo(expectedSeconds).Within(dt * 2f), "낙하 시간 = 낙하 거리 ÷ 낙하 속도");
            Assert.IsTrue(below.IsDestroyed);
            Assert.IsFalse(away.IsDestroyed);
            Assert.AreEqual(1, world.Gm.Stats.MeteorImpacts);
            Assert.That(planet.Life, Is.EqualTo(planet.MaxLife - ms.planetDamage).Within(1e-4f));
            Metric.Log($"운석(중) 낙하: 고도 {spawnAltitude:F1}m, 속도 {ms.fallSpeed}m/s -> {steps * dt:F2}초 만에 충돌 (기대 {expectedSeconds:F2}초), 행성 생명력 {planet.MaxLife} -> {planet.Life}");
        }

        [Test]
        public void TheEndedEvent_ReportsTheLocalPoint_ForAnImpactAndAShotDownMeteor()
        {
            Planet planet = world.Planet;
            planet.Rotate(61f);   // 행성이 돈 상태: 월드 좌표와 행성 로컬 좌표가 다르다
            Quaternion rotation = planet.transform.rotation;
            var seen = new List<MeteorEnd>();
            System.Action<MeteorEnd> handler = e => seen.Add(e);
            Meteor.Ended += handler;
            Vector3 impactDir = TestWorld.Dir(40f, 20f);
            Vector3 killDir = TestWorld.Dir(-70f, -35f);
            try
            {
                // 충돌: 행성이 더는 돌지 않으니 월드 방향 그대로 떨어진다 -> 로컬 충돌 방향 = 회전⁻¹ x 월드 방향
                Meteor hit = world.Gm.Waves.SpawnMeteor(MeteorSize.Small, impactDir);
                hit.SetPredictedImpact(Quaternion.Inverse(rotation) * impactDir);
                int guard = 0;
                while (hit.IsAlive && guard++ < 100000) hit.Advance(1f);

                // 격추: 높이 60m 에서 맞아 죽는다 -> 그 자리 바로 아래 지표
                Meteor shot = world.SpawnMeteor(MeteorSize.Medium, planet.Center + killDir * (planet.Radius + 60f));
                shot.TakeDamage(1e6f);
            }
            finally
            {
                Meteor.Ended -= handler;
            }

            Assert.AreEqual(2, seen.Count);
            MeteorEnd impact = seen[0], kill = seen[1];
            Assert.IsTrue(impact.Impacted);
            Assert.AreEqual(MeteorSize.Small, impact.Size);
            Assert.IsTrue(impact.HasPrediction);
            Assert.IsFalse(kill.Impacted);
            Assert.AreEqual(MeteorSize.Medium, kill.Size);
            Assert.IsFalse(kill.HasPrediction, "웨이브가 아니라 직접 만든 운석에는 목표가 없다");

            Vector3 expectedImpact = Quaternion.Inverse(rotation) * impactDir;
            Vector3 expectedKill = Quaternion.Inverse(rotation) * killDir;
            Assert.That(impact.LocalPoint.magnitude, Is.EqualTo(planet.Radius).Within(0.01f), "지표 위");
            Assert.That(kill.LocalPoint.magnitude, Is.EqualTo(planet.Radius).Within(0.01f));
            double impactError = DropZoneMath.AngleRad(impact.LocalPoint, expectedImpact) * planet.Radius;
            double killError = DropZoneMath.AngleRad(kill.LocalPoint, expectedKill) * planet.Radius;
            Assert.Less(impactError, 0.01, "충돌 지점(행성 로컬)");
            Assert.Less(killError, 0.01, "격추 지점 바로 아래(행성 로컬)");
            Assert.AreEqual(1, world.Gm.Stats.MeteorImpacts);
            Assert.AreEqual(1, world.Gm.Stats.MeteorsShotDown);
            Metric.Log($"운석 종료 이벤트(Meteor.Ended): 충돌 지점 오차 {impactError:F5}m, 격추 지점 오차 {killError:F5}m (행성 61° 회전 상태, 행성 로컬 좌표), 충돌 {impact.Impacted}/격추 {!kill.Impacted}");
        }

        [TestCase(MeteorSize.Small, 0.0)]
        [TestCase(MeteorSize.Small, 0.3)]
        [TestCase(MeteorSize.Medium, 0.6)]
        [TestCase(MeteorSize.Large, 0.9)]
        public void TheImpactFrame_UsesTheSpinAtTheContactMoment_NotTheEndOfTheFrame(MeteorSize size, double contactFraction)
        {
            // 일부러 긴 프레임(10초: 행성이 8° = 약 840m 돈다)의 중간(contactFraction 지점)에서 구체가 지표에 닿게 한다.
            // 올바른 충돌 지점 = 접촉 순간의 자전 각도(프레임 시작 각도 + contactFraction x 프레임 동안 돈 각도)로 되돌린 행성 로컬 방향이고,
            // 프레임 끝 각도를 그대로 쓰면 (1 - contactFraction) x 8° 만큼 틀린다. 건물로 피해 지점도 확인한다.
            Planet planet = world.Planet;
            MeteorConfig ms = world.Config.GetMeteor(size);
            const float dt = 10f;
            double step = (double)ms.fallSpeed * dt;
            double contact = planet.Radius + ms.visualRadius;
            Vector3 dir = TestWorld.Dir(35f, 10f);   // 자전축에서 먼 방향
            planet.Rotate(17f);
            double spinStart = planet.SpinDegrees;
            double turnPerFrame = (double)planet.RotationSpeedDeg * dt;

            Vector3 expectedLocal = Quaternion.Inverse(planet.RotationAtSpin(spinStart + contactFraction * turnPerFrame)) * dir;
            Vector3 endOfFrameLocal = Quaternion.Inverse(planet.RotationAtSpin(spinStart + turnPerFrame)) * dir;
            double naiveGap = DropZoneMath.AngleRad(expectedLocal, endOfFrameLocal) * planet.Radius;

            // 피해 판정: 접촉 지점(행성 로컬)에 선 건물은 부서지고, 프레임 끝 방향에 선 건물(피해 반경보다 충분히 멀 때만)은 무사하다
            Building atContact = world.SpawnBuilding(BuildingKind.Turret, planet.transform.rotation * expectedLocal);
            Building atFrameEnd = naiveGap > ms.damageRadius * 2.5 ? world.SpawnBuilding(BuildingKind.Turret, planet.transform.rotation * endOfFrameLocal) : null;

            Meteor meteor = world.SpawnMeteor(size, planet.Center + dir * (float)(contact + contactFraction * step));
            var seen = new List<MeteorEnd>();
            System.Action<MeteorEnd> handler = e => seen.Add(e);
            Meteor.Ended += handler;
            try
            {
                planet.Rotate((float)turnPerFrame);   // 게임의 Update 순서: Planet.Update(-100)가 먼저 이 프레임만큼 돌린다
                meteor.Advance(dt);
            }
            finally
            {
                Meteor.Ended -= handler;
            }

            Assert.IsFalse(meteor.IsAlive);
            Assert.AreEqual(1, seen.Count);
            double error = DropZoneMath.AngleRad(seen[0].LocalPoint, expectedLocal) * planet.Radius;
            double errorWithoutInterpolation = DropZoneMath.AngleRad(seen[0].LocalPoint, endOfFrameLocal) * planet.Radius;
            Assert.Less(error, 0.02, "충돌 지점(행성 로컬)은 접촉 순간의 자전 각도로 정해진다");
            if (contactFraction <= 0.6) Assert.Greater(naiveGap, 100.0, "테스트 전제: 프레임 끝 각도를 쓰면 크게 틀린다");
            Assert.IsTrue(atContact.IsDestroyed, "피해는 접촉 지점의 건물에 닿는다");
            if (atFrameEnd != null) Assert.IsFalse(atFrameEnd.IsDestroyed, "프레임 끝 방향(접촉 지점에서 " + naiveGap.ToString("F1") + "m)의 건물은 무사하다");
            Metric.Log($"충돌 프레임 보간({size}, 프레임 10초 동안 행성 {turnPerFrame:F1}°, 접촉 시각 프레임의 {contactFraction:P0} 지점): 충돌 지점 오차 {error:F5}m, 프레임 끝 각도를 썼다면 {naiveGap:F1}m 틀림 (실제 충돌 지점과 프레임 끝 방향 거리 {errorWithoutInterpolation:F1}m), 접촉 지점 건물 파괴 {atContact.IsDestroyed}{(atFrameEnd != null ? ", 프레임 끝 방향 건물 파괴 " + atFrameEnd.IsDestroyed : "")}");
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
            ResourceCost beforeBalance = world.Gm.Wallet.Balance;
            int got = interactor.CollectNearby();

            Assert.AreEqual(25, got);
            Assert.AreEqual(before + 25, world.Gm.Wallet.Amount);
            Assert.AreEqual(beforeBalance + new ResourceCost(0, 25), world.Gm.Wallet.Balance);
            Assert.IsTrue(near.Collected);
            Assert.IsFalse(far.Collected, "반경 밖 파편은 줍지 않는다");
            Assert.AreEqual(25, world.Gm.Stats.ResourcesCollected);

            // 가까이 가서 다시 주우면 나머지도 얻는다
            player.PlaceOnSurface(farDir);
            Assert.AreEqual(40, interactor.CollectNearby());
            Assert.AreEqual(before + 65, world.Gm.Wallet.Amount);
            Assert.AreEqual(beforeBalance + new ResourceCost(0, 65), world.Gm.Wallet.Balance, "행성 파편도 나무는 지급하지 않는다");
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
            c.wave.eventMeteorMin = c.wave.eventMeteorMax = 30;
            c.wave.eventMeteorGrowth = 0;
            c.wave.eventMeteorCap = 30;
            // 2차 2단계: 운석 충돌 목표는 낙하 허용 구역 안에서만 뽑는다. 시작 구역(반경 300m = 2.9°)은 원뿔(10°~60°)보다 훨씬 작아 원뿔이 잘리므로,
            // 원뿔의 의미를 검증하는 이 테스트들은 구역을 구 전체(시작 반경 = 대척점까지 π x 반지름)로 키운다. 구역에 의한 제한은 DropZone*PlayTests 가 검증한다.
            c.dropZone.startRadius = Mathf.PI * c.planet.radius;
        }

        [TestCase(10f)]
        [TestCase(25f)]
        [TestCase(60f)]
        public void WaveSpawns_StayInsideTheConfiguredCone(float halfAngle)
        {
            world = TestWorld.Create(c => BeltConfig(c, halfAngle));
            Planet planet = world.Planet;
            WaveManager waves = world.Gm.Waves;

            // 운석은 월드에서 곧게 떨어지고 그동안 행성이 자전하므로 '생성 위치'가 아니라 '충돌 지점(행성 좌표계)'이 운석대 원뿔 안이어야 한다.
            // 충돌 지점은 생성 위치와 설정에서 역산하고(DropZoneTestUtil.LocalImpactFromSpawn), 웨이브가 저장한 목표와도 일치하는지 본다.
            float maxAngle = 0f;
            float maxSpawnAngle = 0f;
            float maxPredictionGap = 0f;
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
                    Vector3 impact = DropZoneTestUtil.LocalImpactFromSpawn(planet, m);
                    float angle = SphereMath.AngleBetween(impact, waves.BeltCenter);
                    maxAngle = Mathf.Max(maxAngle, angle);
                    maxPredictionGap = Mathf.Max(maxPredictionGap, SphereMath.AngleBetween(impact, m.PredictedImpactLocal));
                    // 참고: 생성 위치(월드 방향)는 자전 보정 때문에 원뿔 밖일 수 있다 (이 값은 단정하지 않고 보고만 한다)
                    maxSpawnAngle = Mathf.Max(maxSpawnAngle, SphereMath.AngleBetween(offset.normalized, waves.BeltCenter));
                    total++;
                    Assert.That(offset.magnitude, Is.EqualTo(planet.Radius + world.Config.wave.spawnAltitude).Within(0.01f), "생성 고도");
                    Object.DestroyImmediate(m.gameObject);
                }
            }

            Assert.LessOrEqual(maxAngle, halfAngle + 0.05f, "운석대 밖으로 충돌하는 운석이 있다");
            Assert.GreaterOrEqual(maxAngle, halfAngle * 0.9f, "원뿔 가장자리까지 쓰여야 한다");
            Assert.Less(maxPredictionGap, 0.01f, "웨이브가 저장한 목표(°)와 생성 위치 역산이 일치한다");
            int differentCenters = 0;
            for (int i = 1; i < centers.Count; i++)
            {
                if (SphereMath.AngleBetween(centers[i], centers[i - 1]) > 5f) differentCenters++;
            }
            Assert.GreaterOrEqual(differentCenters, 35, "웨이브마다 중심 방향이 새로 정해진다");
            Metric.Log($"운석대 충돌 지점(행성 좌표계, 구역=구 전체): 설정 반각 {halfAngle}° / 웨이브 40회 × 30개 = {total}개 / 운석대 중심에서 충돌 지점까지 최대 각도 {maxAngle:F3}° / 중심이 바뀐 웨이브 {differentCenters}/39 / 참고: 생성 위치(월드)의 최대 각도 {maxSpawnAngle:F1}° (자전 보정으로 원뿔과 무관) / 저장한 목표와 역산 차이 최대 {maxPredictionGap:F5}°");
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
                    float angle = SphereMath.AngleBetween(DropZoneTestUtil.LocalImpactFromSpawn(planet, m), waves.BeltCenter);
                    maxAngle = Mathf.Max(maxAngle, angle);
                    if (angle > 90f) behind++;
                    total++;
                    Object.DestroyImmediate(m.gameObject);
                }
            }

            float fraction = behind / (float)total;
            Assert.AreEqual(0.5f, fraction, 0.05f, "운석대가 없으면 중심 반대쪽 반구에도 절반이 생성");
            Assert.Greater(maxAngle, 170f);
            Metric.Log($"운석대 해제(반각 180°, 구역=구 전체): 충돌 지점 {total}개 중 운석대 중심 반대쪽 반구 {fraction:P1}, 최대 각도 {maxAngle:F1}°");
        }

        [Test]
        public void WaveTimer_StartsTheFirstWaveAfterTheDelay_ThenEveryInterval()
        {
            world = TestWorld.Create(c =>
            {
                c.wave.firstEventDelayMin = c.wave.firstEventDelayMax = 10f;
                c.wave.eventIntervalMin = c.wave.eventIntervalMax = 20f;
                c.wave.spawnSpreadSeconds = 0f;
                c.wave.eventMeteorMin = c.wave.eventMeteorMax = 1;
                c.wave.eventMeteorGrowth = 0;
            }, withWaves: true);
            WaveManager waves = world.Gm.Waves;
            Assert.That(waves.TimeToNextWave, Is.EqualTo(10f).Within(1e-4f));

            const float dt = 0.1f;
            var times = new List<float>();
            int last = 0;
            for (int i = 1; i <= 700; i++)
            {
                world.Gm.AdvancePlayTime(dt);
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

        [Test, Timeout(5000)]
        public void AFirstEventAtZero_WithASubframePrecisionInterval_UsesTheDefaultNextDeadlineWithoutCatchupStalling()
        {
            world=TestWorld.Create(c=>
            {
                c.wave.firstEventDelayMin=c.wave.firstEventDelayMax=0;
                c.wave.eventIntervalMin=c.wave.eventIntervalMax=float.Epsilon;
                c.wave.eventMeteorMin=c.wave.eventMeteorMax=1; c.wave.eventMeteorGrowth=0; c.wave.eventMeteorCap=1;
                c.wave.spawnSpreadSeconds=0;
            },withWaves:true);
            const float dt=.016f;
            world.Gm.AdvancePlayTime(dt); world.Gm.Waves.Tick(dt);
            Assert.AreEqual(1,world.Gm.Waves.WaveNumber); Assert.AreEqual(1,world.Gm.Stats.MeteorsSpawned);
            Assert.AreEqual(WaveConfig.DefaultEventMinimumSeconds,world.Gm.PlayTime+world.Gm.Waves.TimeToNextWave,1e-4,
                "the unresolvable repeat period falls back to a real 600-second deadline");
            Assert.AreEqual(float.Epsilon,world.Config.wave.eventIntervalMin); Assert.AreEqual(float.Epsilon,world.Config.wave.eventIntervalMax);
        }

        [Test]
        public void SpawnSpread_StaggersTheMeteorsOverTime()
        {
            world = TestWorld.Create(c =>
            {
                c.wave.spawnSpreadSeconds = 10f;
                c.wave.eventMeteorMin = c.wave.eventMeteorMax = 20;
                c.wave.eventMeteorGrowth = 0;
                c.wave.eventMeteorCap = 20;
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
        public void MeteorSizes_AppearOnlyFromTheirMinimumGameTime()
        {
            world = TestWorld.Create();
            WaveManager waves = world.Gm.Waves;
            MeteorConfig[] ms = world.Config.meteors;
            ms[0].minimumGameSeconds=0; ms[1].minimumGameSeconds=25; ms[2].minimumGameSeconds=75;
            foreach(MeteorConfig meteor in ms) meteor.lateWeightMultiplier=1;

            var seenByTime = new Dictionary<double, HashSet<MeteorSize>>();
            foreach (double seconds in new[] { 0.0, ms[1].minimumGameSeconds, ms[2].minimumGameSeconds, 100.0 })
            {
                var set = new HashSet<MeteorSize>();
                for (int i = 0; i < 4000; i++) set.Add(waves.PickSize(seconds));
                seenByTime[seconds] = set;
            }

            CollectionAssert.AreEquivalent(new[] { MeteorSize.Small }, seenByTime[0]);
            CollectionAssert.IsSubsetOf(seenByTime[ms[1].minimumGameSeconds], new[] { MeteorSize.Small, MeteorSize.Medium });
            CollectionAssert.Contains(seenByTime[ms[1].minimumGameSeconds], MeteorSize.Medium);
            CollectionAssert.AreEquivalent(new[] { MeteorSize.Small, MeteorSize.Medium, MeteorSize.Large }, seenByTime[ms[2].minimumGameSeconds]);
            CollectionAssert.AreEquivalent(new[] { MeteorSize.Small, MeteorSize.Medium, MeteorSize.Large }, seenByTime[100]);
        }
    }

    /// <summary>
    /// 낙하 상태(방향, 거리)의 규칙 (2차 2단계): Advance 가 스스로 쓴 위치는 외부 이동으로 오인하지 않고(float 반올림 누적 방지),
    /// 누군가 transform 을 직접 옮기면(넉백, 디버그 이동, 테스트의 텔레포트) 그 위치를 새 낙하 상태로 받아들인다.
    /// </summary>
    public class MeteorFallStatePlayTests
    {
        TestWorld world;

        [SetUp]
        public void SetUp() => world = TestWorld.Create();

        [TearDown]
        public void TearDown() => world.Dispose();

        double Distance(Meteor m) => (m.transform.position - world.Planet.Center).magnitude;

        double ArcFrom(Meteor m, Vector3 worldDirection) =>
            DropZoneMath.AngleRad(m.transform.position - world.Planet.Center, worldDirection) * world.Planet.Radius;

        [Test]
        public void MovedByHand_TheNextAdvanceContinuesFromTheNewPosition_NotFromTheOldTrajectory()
        {
            Planet planet = world.Planet;
            Vector3 dirA = TestWorld.Dir(40f, 20f);
            Vector3 dirB = TestWorld.Dir(-100f, -35f);
            Vector3 dirC = TestWorld.Dir(150f, 50f);
            Meteor m = world.Gm.Waves.SpawnMeteor(MeteorSize.Medium, dirA);
            float speed = m.Settings.fallSpeed;   // 30 m/s
            const float dt = 0.5f;
            double move = speed * dt;
            double radius = planet.Radius;
            double start = radius + world.Config.wave.spawnAltitude;
            Assert.AreEqual(1, m.FallStateCaptures, "생성할 때 한 번 읽는다");

            // (1) 아무도 건드리지 않으면 스스로 쓴 위치를 외부 이동으로 오인하지 않는다
            for (int i = 0; i < 10; i++) m.Advance(dt);
            Assert.AreEqual(1, m.FallStateCaptures, "자기가 쓴 위치는 다시 읽지 않는다");
            Assert.AreEqual(start - 10 * move, Distance(m), 0.01);
            Assert.Less(ArcFrom(m, dirA), 0.01, "방향 유지");
            Vector3 oldTrajectoryNext = planet.Center + dirA * (float)(start - 11 * move);   // 옮기지 않았다면 다음 Advance 가 가 있을 자리

            // (2) 다른 방향, 다른 고도로 옮긴다
            const float altitudeB = 3000f;
            m.transform.position = planet.Center + dirB * (planet.Radius + altitudeB);
            m.Advance(dt);
            Assert.AreEqual(2, m.FallStateCaptures, "외부 이동을 한 번 받아들였다");
            double distanceAfterMove = Distance(m);
            double arcAfterMove = ArcFrom(m, dirB);
            float awayFromOldTrajectory = Vector3.Distance(m.transform.position, oldTrajectoryNext);
            Assert.AreEqual(radius + altitudeB - move, distanceAfterMove, 0.01, "새 위치에서 (속도 x dt) 만큼 중심에 가까워졌다");
            Assert.Less(arcAfterMove, 0.01, "새 방향 유지");
            Assert.Greater(awayFromOldTrajectory, 1000f, "옛 궤적으로 되돌려 놓지 않았다");

            // (3) 이어서 계속 떨어진다: 새 방향 유지, 다시 읽지 않는다
            for (int i = 0; i < 20; i++) m.Advance(dt);
            Assert.AreEqual(2, m.FallStateCaptures);
            Assert.AreEqual(radius + altitudeB - 21 * move, Distance(m), 0.01);
            Assert.Less(ArcFrom(m, dirB), 0.01);

            // (4) 지표 가까이로 옮기면 그 자리에서 충돌한다 (새 방향 dirC 의 지표 점, 행성은 돌지 않았으므로 로컬 = 월드)
            var seen = new List<MeteorEnd>();
            System.Action<MeteorEnd> handler = e => seen.Add(e);
            Meteor.Ended += handler;
            try
            {
                m.transform.position = planet.Center + dirC * (planet.Radius + 10f);
                m.Advance(1f);   // 이동량 30m > 남은 거리 -> 충돌
            }
            finally
            {
                Meteor.Ended -= handler;
            }
            Assert.IsFalse(m.IsAlive);
            Assert.AreEqual(3, m.FallStateCaptures);
            Assert.AreEqual(1, seen.Count);
            Assert.IsTrue(seen[0].Impacted);
            Assert.Less(DropZoneMath.AngleRad(seen[0].LocalPoint, Quaternion.Inverse(planet.transform.rotation) * dirC) * planet.Radius, 0.01, "충돌 지점 = 옮긴 위치 바로 아래");
            Metric.Log($"운석 외부 이동 재포착: 10회 낙하 뒤(중심 거리 {start - 10 * move:F2}m) 다른 방향/고도(3000m)로 옮기자 다음 Advance 후 중심 거리 {distanceAfterMove:F2}m (기대 {radius + altitudeB - move:F2}m), 새 방향에서 벗어난 거리 {arcAfterMove:F5}m, 옛 궤적이 있을 자리와의 거리 {awayFromOldTrajectory:F1}m, 낙하 상태 읽기 횟수 1 -> 2 (지표 근처로 한 번 더 옮기면 3, 그 자리 바로 아래에서 충돌)");
        }

        [Test]
        public void WithoutAnyOutsideMove_ThousandsOfAdvances_NeverRecaptureTheFallState()
        {
            // 매 프레임 transform.position 을 float 로 읽어 도로 계산하는 방식으로 되돌아가면(스스로 쓴 위치를 외부 이동으로 오인) 6000m 이상 좌표의 float 반올림이 쌓인다
            Planet planet = world.Planet;
            Vector3 dir = TestWorld.Dir(-20f, 33f);
            Meteor m = world.Gm.Waves.SpawnMeteor(MeteorSize.Small, dir);
            const float dt = 1f / 60f;
            const int frames = 6000;
            double move = (double)m.Settings.fallSpeed * dt;
            double start = planet.Radius + world.Config.wave.spawnAltitude;
            for (int i = 0; i < frames; i++)
            {
                m.Advance(dt);
                if (i % 1000 == 999) Assert.AreEqual(1, m.FallStateCaptures, i + "프레임째");
            }
            Assert.IsTrue(m.IsAlive);
            Assert.AreEqual(1, m.FallStateCaptures, "6000번 낙하하는 동안 낙하 상태를 다시 읽지 않았다");
            double expected = start - frames * move;
            Assert.AreEqual(expected, Distance(m), 0.01, "누적 오차 없이 계산값과 같은 거리");
            double drift = DropZoneMath.AngleRad(m.transform.position - planet.Center, dir) * planet.Radius;
            Assert.Less(drift, 0.01);
            Metric.Log($"운석 낙하 상태 읽기: {frames}프레임(1/60초) 낙하 동안 {m.FallStateCaptures}회(생성 때만), 거리 {Distance(m):F4}m (계산 {expected:F4}m), 직선 방향에서 벗어난 거리 {drift:F5}m");
        }
    }

    /// <summary>
    /// 새 부하 측정 (2차 2단계 수정 라운드): 생성 고도가 200m -> 8000m 가 되어 한 운석의 체공이 약 8초에서 177.7~399.8초가 됐다. 웨이브당 최대 24개를 40초마다 만들므로
    /// 정상 상태에서 동시에 100~240개가 떠 있고, 각 운석의 SphereCollider(Rigidbody 없음 = 정적 콜라이더)가 매 프레임 transform 으로 움직인다
    /// (Auto Sync Transforms 꺼짐 -> Planet.Rotate/PlayerCameraRig/Hitscan 이 Physics.SyncTransforms 로 더러워진 콜라이더를 한꺼번에 동기화).
    /// 이 클래스는 그 비용을 잰다: 프레임당 CPU 시간(Advance + 행성 회전/SyncTransforms)과 실제 Unity 프레임 시간.
    /// </summary>
    public class MeteorLoadPlayTests
    {
        TestWorld world;
        RenderTexture target;
        bool settingsSaved;
        int savedVSync, savedTargetFrameRate;

        [TearDown]
        public void TearDown()
        {
            if (settingsSaved)
            {
                QualitySettings.vSyncCount = savedVSync;
                Application.targetFrameRate = savedTargetFrameRate;
                settingsSaved = false;
            }
            if (world != null && world.Camera != null) world.Camera.targetTexture = null;
            if (target != null)
            {
                target.Release();
                Object.Destroy(target);
                target = null;
            }
            world?.Dispose();
            world = null;
        }

        static void Mixed(GameConfig c)
        {
            c.wave.spawnSpreadSeconds = 0f;
            for (int i = 0; i < c.meteors.Length; i++)
            { c.meteors[i].minimumGameSeconds = 0; c.meteors[i].lateWeightMultiplier = 1; }
        }

        /// <summary>count 개의 운석을 생성 고도 8000m 의 무작위 방향에 만든다 (소/중/대 번갈아). 구 전체에 흩어진다.</summary>
        List<Meteor> SpawnMany(int count, Vector3? coneAxis = null, float coneHalfDeg = 180f)
        {
            var list = new List<Meteor>();
            var rng = new System.Random(99);
            for (int i = 0; i < count; i++)
            {
                Vector3 dir = coneAxis.HasValue ? MeteorBelt.SampleDirection(coneAxis.Value, coneHalfDeg, rng) : SphereMath.RandomUnitVector(rng);
                Meteor m = world.Gm.Waves.SpawnMeteor((MeteorSize)(i % 3), dir);
                Assert.IsNotNull(m);
                list.Add(m);
            }
            return list;
        }

        struct FrameCost
        {
            public double AdvanceMs, RotateMs, ExtraSyncMs;
            public double Total => AdvanceMs + RotateMs + ExtraSyncMs;
        }

        /// <summary>게임의 Update 순서대로 frames 프레임을 돌려 프레임당 평균 비용(ms)을 잰다: 행성 회전(MoveTo -> Physics.SyncTransforms) -> 모든 운석 Advance -> Advance 가 옮긴 콜라이더의 SyncTransforms(카메라 리그/Hitscan 이 부르는 것)</summary>
        FrameCost MeasureFrames(Planet planet, int frames, float dt)
        {
            // 주의: ExtraSyncMs 는 Advance 가 transform 으로 옮긴 콜라이더를 동기화하는 비용이다 (게임에서는 그 프레임의 첫 SyncTransforms 호출이 치른다)
            double advance = 0, rotate = 0, extra = 0;
            double toMs = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            var meteors = new List<Meteor>(Meteor.Active);
            for (int f = 0; f < frames + 30; f++)   // 앞 30프레임은 워밍업
            {
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                planet.Rotate(planet.RotationSpeedDeg * dt);
                long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
                for (int i = 0; i < meteors.Count; i++) meteors[i].Advance(dt);
                long t2 = System.Diagnostics.Stopwatch.GetTimestamp();
                Physics.SyncTransforms();
                long t3 = System.Diagnostics.Stopwatch.GetTimestamp();
                if (f < 30) continue;
                rotate += (t1 - t0) * toMs;
                advance += (t2 - t1) * toMs;
                extra += (t3 - t2) * toMs;
            }
            return new FrameCost { AdvanceMs = advance / frames, RotateMs = rotate / frames, ExtraSyncMs = extra / frames };
        }

        [Test]
        public void HundredsOfFlyingMeteors_CpuCostPerFrame_IsMeasured()
        {
            world = TestWorld.Create(Mixed);
            Planet planet = world.Planet;
            const float dt = 1f / 60f;
            const int frames = 300;

            var results = new List<(int count, FrameCost cost)>();
            foreach (int count in new[] { 0, 130, 240 })
            {
                foreach (Meteor m in Meteor.Active.ToArray()) Object.DestroyImmediate(m.gameObject);
                SpawnMany(count);
                Assert.AreEqual(count, Meteor.Active.Count);
                Physics.SyncTransforms();
                results.Add((count, MeasureFrames(planet, frames, dt)));
            }

            FrameCost baseline = results[0].cost;
            string line = "";
            foreach (var r in results)
            {
                double extraPerFrame = r.cost.Total - baseline.Total;
                line += $" 운석 {r.count}개: 프레임당 합계 {r.cost.Total:F4}ms (행성 회전+SyncTransforms {r.cost.RotateMs:F4} + Advance {r.cost.AdvanceMs:F4} + 옮겨진 콜라이더 {r.count}개의 SyncTransforms {r.cost.ExtraSyncMs:F4}), 0개 대비 추가 {extraPerFrame:F4}ms /";
            }
            FrameCost heavy = results[results.Count - 1].cost;
            Metric.Log($"운석 동시 비행 CPU 비용(생성 고도 8000m, 소/중/대 혼합, dt 1/60초, {frames}프레임 평균, 콜라이더는 Rigidbody 없는 정적 SphereCollider):{line.TrimEnd('/')}");
            Assert.Less(heavy.Total - baseline.Total, 2.0, "운석 240개가 매 프레임 움직이는 비용이 프레임 예산(16.7ms)의 약 12%(2ms)를 넘지 않는다");
        }

        [UnityTest]
        [Timeout(300000)]
        public IEnumerator HundredsOfFlyingMeteors_RealFrameTime_IsMeasured()
        {
            // 실제 Unity 루프(Update + FixedUpdate 물리 + 카메라 렌더)의 프레임 시간: 운석 0개 대 240개. 지표에서 위를 보는 카메라의 시야 원뿔 안에 운석을 모아 렌더 비용도 포함한다.
            world = TestWorld.Create(Mixed);
            Planet planet = world.Planet;
            Camera cam = world.CreateCamera();
            cam.farClipPlane = 60000f;
            Vector3 up = Vector3.up;
            cam.transform.position = planet.Center + up * (planet.Radius + 1.65f);
            cam.transform.rotation = Quaternion.LookRotation(up, Vector3.forward);
            cam.fieldOfView = 80f;
            Assert.AreNotEqual(UnityEngine.Rendering.GraphicsDeviceType.Null, SystemInfo.graphicsDeviceType, "실제 렌더가 필요하다: -NoGraphics 로 돌리면 렌더가 생략된다");
            target = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);   // 실제 GPU 렌더를 강제 (PlanetPerformancePlayTests 와 같은 방식)
            target.Create();
            cam.targetTexture = target;

            savedVSync = QualitySettings.vSyncCount;
            savedTargetFrameRate = Application.targetFrameRate;
            settingsSaved = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;

            const int warmup = 40;
            const int frames = 240;
            var means = new List<(int count, double meanMs, double maxMs, double p95Ms)>();
            foreach (int count in new[] { 0, 240, 0, 240 })   // 순서를 번갈아 워밍업/온도 편차를 줄인다
            {
                foreach (Meteor m in Meteor.Active.ToArray()) Object.DestroyImmediate(m.gameObject);
                SpawnMany(count, up, 40f);   // 시야 원뿔(반각 40°) 안, 위쪽 8000m 고도
                for (int i = 0; i < warmup; i++) yield return null;

                var times = new double[frames];
                for (int i = 0; i < frames; i++)
                {
                    yield return null;
                    times[i] = Time.unscaledDeltaTime * 1000.0;
                }
                Assert.AreEqual(count, Meteor.Active.Count, "측정 동안 운석이 떠 있어야 한다");
                double sum = 0, max = 0;
                foreach (double t in times) { sum += t; max = System.Math.Max(max, t); }
                System.Array.Sort(times);
                means.Add((count, sum / frames, max, times[(int)(frames * 0.95)]));
            }

            double base0 = (means[0].meanMs + means[2].meanMs) * 0.5;
            double load = (means[1].meanMs + means[3].meanMs) * 0.5;
            string line = "";
            foreach (var r in means) line += $" {r.count}개 평균 {r.meanMs:F3}ms (최대 {r.maxMs:F3} / 95% {r.p95Ms:F3}) /";
            Metric.Log($"운석 동시 비행 실제 프레임 시간(Unity 루프, 1280x720 RT 카메라 렌더 포함, 운석은 시야 원뿔 안, vSync 끔, 워밍업 {warmup} 뒤 {frames}프레임, 0개/240개/0개/240개 순서):{line.TrimEnd('/')} -> 0개 평균 {base0:F3}ms, 240개 평균 {load:F3}ms, 추가 {load - base0:F3}ms/프레임");
            Assert.Less(load - base0, 3.0, "운석 240개가 실제 프레임 시간에 더하는 비용(ms)");
        }
    }
}
