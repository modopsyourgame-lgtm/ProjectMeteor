using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 기존 시스템의 '행성 하나' 가정 점검 (2차 7단계): 소행성이 생겨도 행성 위의 기존 동작은 그대로이고(가장 중요), 소행성과 겹치는 위치에서도
    /// 천체 조회(Nearest / RaycastNearest) · 건설 배치 광선 · 히트스캔 · 웨이브 생성 위치 · 탐지/레이더 · 송전탑 연결이 올바른가.
    /// (소행성 위 건설은 9단계에서 모든 건물을 허용하도록 바뀌었다 - 그 규칙은 <see cref="AsteroidBuildRulesPlayTests"/> / <see cref="AsteroidFacilitiesPlayTests"/> 가 본다. 여기서는 이미 있는 코드가 소행성을 천체로 올바르게 다루는지와 9단계에서 바뀐 전선 · 레이더 규칙을 본다.)
    /// </summary>
    public class AsteroidSystemsPlayTests
    {
        const float Dt = 1f / 60f;
        static readonly Vector3 StartDirection = new Vector3(0.31f, 0.82f, -0.48f).normalized;
        TestWorld world;

        [SetUp]
        public void SetUp() => world = TestWorld.Create(asteroids: true);

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            world.Dispose();
        }

        Planet Planet => world.Planet;

        // ── 천체 조회 ────────────────────────────────────────────

        [Test]
        public void Nearest_PicksThePlanetOrTheAsteroid_ByTheSignedDistanceToTheSurface()
        {
            Asteroid a = world.AsteroidNamed("L2");
            world.SetSky(300.0);
            Vector3 radial = (a.Center - Planet.Center).normalized;

            Assert.AreSame(a, CelestialBody.Nearest(a.Center + StartDirection * (a.Radius + 1f)), "소행성 지표 1m 위");
            Assert.AreSame(a, CelestialBody.Nearest(a.Center), "소행성 안쪽(중심): 부호 있는 거리가 음수라 그 소행성");
            Assert.AreSame(a, CelestialBody.Nearest(a.Center + radial * (a.Radius + 1200f)), "소행성에서 1200m 위: 행성 지표까지보다 가깝다");
            Assert.AreSame(Planet, CelestialBody.Nearest(Planet.Center + radial * (Planet.Radius + 1f)), "행성 지표 1m 위");
            Assert.AreSame(Planet, CelestialBody.Nearest(Planet.Center + radial * (Planet.Radius + 1000f)), "행성 위 1000m: 소행성(2350m 거리)보다 행성");
            Assert.AreSame(Planet, CelestialBody.Nearest(Planet.Center + TestWorld.Dir(100f, -20f) * (Planet.Radius - 50f)), "행성 안쪽");
            // 행성과 소행성 사이의 가운데: 거리 2350m 의 가운데(1175m)보다 소행성 쪽으로 조금 가면 소행성이 가까워진다
            Vector3 midLow = Planet.Center + radial * (Planet.Radius + 1100f);
            Vector3 midHigh = Planet.Center + radial * (Planet.Radius + 1250f);
            Assert.AreSame(Planet, CelestialBody.Nearest(midLow));
            Assert.AreSame(a, CelestialBody.Nearest(midHigh), "표면까지의 거리가 같아지는 경계(행성 위 약 1175m) 너머");
            Metric.Log($"CelestialBody.Nearest(소행성 포함 6개): 행성-소행성 사이 경계는 행성 지표 위 약 1175m (행성 위 1100m -> {CelestialBody.Nearest(midLow).DisplayName}, 1250m -> {CelestialBody.Nearest(midHigh).DisplayName}), 소행성 중심 -> {CelestialBody.Nearest(a.Center).DisplayName}, 천체 6개 중 각 지표 1m 위의 점은 그 천체");
            foreach (CelestialBody body in CelestialBody.All)
            {
                Assert.AreSame(body, CelestialBody.Nearest(body.Center + radial * (body.Radius + 1f)), body.DisplayName);
            }
        }

        [Test]
        public void RaycastNearest_FindsTheAsteroidOrThePlanet_WhicheverTheRayHitsFirst()
        {
            // 눈 위치: 소행성 L1 의 지표 점(PlayTime 300초) 바로 아래에서 20도 옆으로 벗어난 행성 지표 -> 소행성은 고도 약 34도, 거리 약 3500m 에 떠 있다
            Asteroid a = world.AsteroidNamed("L1");
            const double found = 300.0;
            Vector3 radialAtFound = (a.ExactCenterAt(found).ToVector3() - Planet.Center).normalized;
            Vector3 eyeUp = Quaternion.AngleAxis(20f, Vector3.Cross(radialAtFound, Vector3.up).normalized) * radialAtFound;
            Vector3 eye = Planet.Center + eyeUp * (Planet.Radius + 1.65f);
            Vector3 toAtFound = a.ExactCenterAt(found).ToVector3() - eye;
            float elevationAtFound = Mathf.Asin(Vector3.Dot(toAtFound.normalized, eyeUp)) * Mathf.Rad2Deg;
            Assert.That(elevationAtFound, Is.GreaterThan(25f), "전제: 소행성은 하늘 높이 떠 있다 (고도 " + elevationAtFound + "도)");
            world.SetSky(found);

            var toward = new Ray(eye, (a.Center - eye).normalized);
            Assert.IsTrue(CelestialBody.RaycastNearest(toward, out CelestialBody hitBody, out float distance));
            Assert.AreSame(a, hitBody, "소행성 중심을 향한 광선은 소행성에 먼저 닿는다");
            Assert.That(distance, Is.EqualTo((a.Center - eye).magnitude - a.Radius).Within(0.01f), "소행성 앞면까지의 거리 (해석)");

            var down = new Ray(eye + eyeUp * 100f, -eyeUp);
            Assert.IsTrue(CelestialBody.RaycastNearest(down, out CelestialBody downBody, out float downDistance));
            Assert.AreSame(Planet, downBody, "아래로 쏘면 행성");
            Assert.That(downDistance, Is.EqualTo(101.65f).Within(0.01f));

            // 소행성 위에서 행성 쪽으로 쏘면 행성 (소행성 자기 표면은 등 뒤)
            var fromAsteroid = new Ray(a.Center + (Planet.Center - a.Center).normalized * (a.Radius + 5f), (Planet.Center - a.Center).normalized);
            Assert.IsTrue(CelestialBody.RaycastNearest(fromAsteroid, out CelestialBody planetBody, out float planetDistance));
            Assert.AreSame(Planet, planetBody);
            Assert.That(planetDistance, Is.EqualTo((a.Center - Planet.Center).magnitude - a.Radius - 5f - Planet.Radius).Within(0.02f));

            Metric.Log($"RaycastNearest(PlayTime {found:F0}초): 소행성 중심을 향한 광선 -> {hitBody.DisplayName} {distance:F3}m (해석 {(a.Center - eye).magnitude - a.Radius:F3}m), 아래 -> {downBody.DisplayName} {downDistance:F3}m, 소행성에서 행성 쪽 -> {planetBody.DisplayName} {planetDistance:F3}m");
        }

        [Test]
        public void Hitscan_HitsTheAsteroidCollider_WithTheAnalyticDistance_AndAMeteorInFrontOfItFirst()
        {
            Asteroid a = world.AsteroidNamed("L3");
            world.SetSky(70.0);
            // 소행성 위의 플레이어가 자기 발밑 방향이 아닌 수평선 쪽으로 쏜다 + 하늘로 쏘면 빈 하늘 + 소행성 중심을 향해 쏘면 반대편 표면은 못 맞춘다 (이 소행성 자신의 콜라이더는 맞는다)
            PlayerController p = world.SpawnPlayer(Vector3.up);
            p.EnterBody(a, StartDirection);
            Vector3 eye = p.transform.position + p.transform.up * 1.65f;
            Vector3 forward = p.transform.forward;

            // 앞 15m 아래로 비스듬히 쏜다
            Vector3 aimPoint = a.Center + (Quaternion.AngleAxis(15f / a.Radius * Mathf.Rad2Deg, Vector3.Cross(p.transform.up, forward).normalized) * p.transform.up) * a.Radius;
            var ray = new Ray(eye, (aimPoint - eye).normalized);
            Assert.IsTrue(Hitscan.Cast(ray, 400f, p.transform, out RaycastHit hit));
            Assert.AreSame(a, hit.collider.GetComponentInParent<CelestialBody>(), "소행성 콜라이더에 맞는다");
            Assert.IsTrue(SphereMath.RaySphere(ray, a.Center, a.Radius, out float expected));
            Assert.That(hit.distance, Is.EqualTo(expected).Within(0.002f), "해석 교점 거리와 같다 (Hitscan 이 천체 구는 분석식으로 보정한다)");
            Assert.That(Vector3.Distance(hit.point, a.Center), Is.EqualTo(a.Radius).Within(0.003f));
            Assert.That(Vector3.Angle(hit.normal, (hit.point - a.Center).normalized), Is.LessThan(0.01f), "법선 = 소행성 중심에서 바깥쪽");

            // 하늘로 쏘면 아무것도 안 맞는다
            Assert.IsFalse(Hitscan.Cast(new Ray(eye, p.transform.up), 400f, p.transform, out _));

            // 같은 광선 위에 운석이 먼저 있으면 운석이 맞는다
            Meteor meteor = world.SpawnMeteor(MeteorSize.Medium, eye + ray.direction * 6f);
            Assert.IsTrue(Hitscan.Cast(ray, 400f, p.transform, out RaycastHit hit2));
            Assert.AreSame(meteor, hit2.collider.GetComponentInParent<Meteor>(), "더 가까운 운석이 먼저 맞는다");
            UnityEngine.Object.DestroyImmediate(meteor.gameObject);
            Metric.Log($"소행성 위 히트스캔: 15m 앞 지표를 향해 쏘면 소행성 콜라이더에 맞고 거리 {hit.distance:F4}m (해석 {expected:F4}m, 차이 {Mathf.Abs(hit.distance - expected):E2}m), 교점 반지름 오차 {Mathf.Abs(Vector3.Distance(hit.point, a.Center) - a.Radius):E2}m, 법선 오차 {Vector3.Angle(hit.normal, (hit.point - a.Center).normalized):E2}도, 하늘로 쏘면 빈 하늘, 앞에 운석이 있으면 운석");
        }

        // ── 건설 배치 광선 ───────────────────────────────────────

        [Test]
        public void BuildPlacement_AimedAtAnAsteroid_TreatsItAsTheSurface_AndTheBuildingBecomesItsChild()
        {
            Asteroid a = world.AsteroidNamed("H1");
            world.SetSky(500.0);
            PlayerController p = world.SpawnPlayer(Vector3.up);
            p.EnterBody(a, StartDirection);
            Vector3 up = p.transform.up, forward = p.transform.forward;
            Vector3 eye = p.transform.position + up * world.Config.player.eyeHeight;
            Vector3 targetDir = Quaternion.AngleAxis(12f / a.Radius * Mathf.Rad2Deg, Vector3.Cross(up, forward).normalized) * up;
            Vector3 target = a.Center + targetDir * a.Radius;
            var aim = new Ray(eye, (target - eye).normalized);
            world.SetFunds(217, 651); // exact current turret payment; this fixture tests offworld placement
            int startingResources = world.Gm.Wallet.Amount;
            ResourceCost startingBalance = world.Gm.Wallet.Balance;

            // 9단계: 소행성 위에도 모든 건물을 지을 수 있다 (BuildingRules.AllowedOn). 8단계에는 포탑이 NotAllowedOnBody 로 거부돼 발사대로 이 흐름을 확인했고, 지금은 7단계처럼 포탑으로 확인한다.
            Placement placement = world.Gm.Buildings.Evaluate(aim, p.transform.position, forward, BuildingKind.Turret);
            Assert.AreEqual(PlaceResult.Ok, placement.Result);
            Assert.AreSame(a, placement.Body, "조준 광선과 가장 가까운 교점의 천체 = 소행성");
            Assert.That(Vector3.Distance(placement.Point, target), Is.LessThan(0.01f), "배치 지점 = 조준한 지표 점");
            Assert.That(Vector3.Angle(placement.Normal, targetDir), Is.LessThan(0.01f), "배치 법선 = 소행성 중심에서 바깥쪽");

            Building turret = world.Gm.Buildings.Place(BuildingKind.Turret, placement);
            Assert.IsNotNull(turret);
            Assert.AreSame(a.transform, turret.transform.parent, "소행성의 자식으로 세워진다");
            Assert.AreSame(a, turret.Body);
            Assert.AreEqual(startingResources - world.Gm.Buildings.CostOf(BuildingKind.Turret).Total, world.Gm.Wallet.Amount, "비용은 행성 위와 같다");
            Assert.AreEqual(startingBalance - new ResourceCost(217, 651), world.Gm.Wallet.Balance);

            // 간격 / 건설 가능 거리 규칙이 소행성 위에서도 같다
            Placement again = world.Gm.Buildings.Evaluate(aim, p.transform.position, forward, BuildingKind.Turret);
            Assert.AreEqual(PlaceResult.TooClose, again.Result, "같은 자리는 최소 간격(8m) 위반");
            Placement far = world.Gm.Buildings.Evaluate(aim, p.transform.position + p.transform.right * 100f, forward, BuildingKind.Turret);
            Assert.AreEqual(PlaceResult.TooFar, far.Result, "플레이어에서 30m 보다 멀면 건설 불가");

            // 건물이 소행성과 함께 움직이는 것은 BuildingsOnTheAsteroid_... 가 본다. 여기서는 배치 직후 위치가 지표 위인지만
            Assert.That((V3d.From(turret.transform.position) - OrbitTestUtil.D(a.CenterD)).Length, Is.EqualTo(a.Radius).Within(0.003));
            Metric.Log($"소행성 위 건설 배치(조준 광선, 9단계부터 모든 건물 허용: 포탑): 판정 {placement.Result}, 천체 {placement.Body.DisplayName}, 배치 지점과 조준 지표 점 {Vector3.Distance(placement.Point, target):E2}m, 법선 오차 {Vector3.Angle(placement.Normal, targetDir):E2}도, 설치 후 부모 = 소행성, 같은 자리 재판정 {again.Result}, 100m 옆 {far.Result}, 지출 {startingResources - world.Gm.Wallet.Amount}");
        }

        // ── 웨이브 / 낙하 구역 ───────────────────────────────────

        [Test]
        public void WaveMeteors_AreCreatedFarOutsideEveryAsteroidOrbit_SoNoneStartsInsideAnAsteroid()
        {
            AsteroidConfig cfg = world.Config.asteroid;
            float highest = cfg.orbits.Max(o => o.altitude);
            float spawnAltitude = world.Config.wave.spawnAltitude;
            float clearance = spawnAltitude - highest - cfg.radius - world.Config.meteors.Max(m => m.visualRadius);
            Assert.Greater(clearance, 1000f, "생성 고도(8000m)는 가장 높은 궤도(6000m) + 소행성 반지름 + 운석 반지름보다 1km 넘게 높다");

            var rng = new System.Random(8);
            double closest = double.MaxValue;
            for (int i = 0; i < 300; i++)
            {
                world.SetSky(rng.NextDouble() * 5000.0);
                Vector3 local = SphereMath.RandomUnitVector(rng);
                var size = (MeteorSize)(i % 3);
                Meteor m = world.Gm.Waves.SpawnMeteorToTarget(size, local);
                Assert.IsNotNull(m);
                foreach (Asteroid a in world.Gm.Asteroids)
                {
                    closest = Math.Min(closest, (V3d.From(m.transform.position) - OrbitTestUtil.D(a.CenterD)).Length - a.Radius - world.Config.GetMeteor(size).visualRadius);
                }
                UnityEngine.Object.DestroyImmediate(m.gameObject);
            }
            Assert.Greater(closest, 1000.0, "생성 직후 운석과 소행성 접촉 거리의 최소 간격");
            Metric.Log($"웨이브 운석 생성 위치와 소행성: 생성 고도 {spawnAltitude}m > 가장 높은 궤도 {highest}m + 소행성 반지름 {cfg.radius}m, 여유 {clearance}m. 무작위 운석 300개 생성 직후 소행성과의 최소 접촉 간격 {closest:F0}m");
        }

        // ── 탐지 / 레이더 ────────────────────────────────────────

        [Test]
        public void ARadarOnAnAsteroid_CountsForThePlanetDetection_AtTheSurfacePointBelowIt_And2500mMeteorsStayUndetectedWithoutEnoughRadars()
        {
            // 9단계 갱신: 7단계에는 소행성 위 레이더가 행성의 탐지 계산에서 빠졌다(TryGetPlanetDirection false, RadarCount 0). 이제는 레이더 바로 아래의 행성 지표 점이 담당 구역 중심이다.
            world.Dispose();
            world = TestWorld.Create(c => c.radar.energyConsumption = 0f, asteroids: true); // 소비전력 0 이면 전력 연결 없이도 효율 100%
            Asteroid a = world.AsteroidNamed("L1");
            world.SetSky(0.0);
            // 수정 라운드 11: 행성을 37도 돌려 둔다. 자전이 0(회전 항등)이면 행성 로컬 방향 = 월드 방향이라 월드 -> 행성 로컬 변환(InverseTransformPoint)을 빼도 통과했다.
            Planet.Rotate(37f);
            Radar radar = (Radar)world.SpawnBuilding(a, BuildingKind.Radar, StartDirection);
            Assert.AreSame(a, radar.Body);
            Assert.IsTrue(radar.TryGetPlanetDirection(Planet, out Vector3 zone), "소행성 위 레이더도 행성 로컬 방향(= 레이더 바로 아래 지표)이 있다");
            // 기대값은 구현과 같은 식(InverseTransformPoint)이 아니라 독립 계산: 레이더 월드 위치(소행성 궤도 해석식 중심 + 로컬 방향 x 소행성 반지름)를 행성 중심 방향으로 정규화하고,
            // 행성 자전의 역회전(Rodrigues, 자전축 둘레 -37도)으로 행성 로컬 방향으로 바꾼다.
            V3d radarWorld = OrbitTestUtil.D(a.ExactCenterAt(0.0)) + V3d.From(StartDirection).Normalized * a.Radius;
            Vector3 expected = RelayTruth.Rotate(radarWorld.Normalized, RelayTruth.PlanetAxis(world.Config.planet), -Planet.SpinDegrees).ToFloat();
            Assert.AreEqual(37.0, Planet.SpinDegrees, 1e-9, "행성이 37도 돌아 있다");
            Assert.That(OrbitTestUtil.AngleDeg(V3d.From(zone), V3d.From(expected)), Is.LessThan(1e-3), "담당 구역 중심 = 레이더의 월드 위치를 행성 중심 방향으로 투영한 점의 행성 로컬 방향");
            Assert.Greater(Vector3.Angle(zone, radarWorld.Normalized.ToFloat()), 10f, "월드 방향을 그대로 쓰면 10도 넘게 어긋난다 (자전하는 행성에서 이 단정이 변환을 요구한다)");
            world.Gm.Detection.Refresh();
            Assert.AreEqual(1, world.Gm.Detection.RadarCount, "행성의 탐지 계산에 쓰인다");
            Assert.AreEqual(1, Radar.Radars.Count);

            // 레이더 한 대는 구역의 탐지 고도를 기본 500m 에서 1500m 로 올린다. 소행성 궤도 높이(지표 위 2500m)의 운석은 한 대로는 여전히 탐지되지 않는다 (소행성 곁 운석은 대부분 미탐지)
            Vector3 dirBelow = zone;
            Meteor high = world.SpawnMeteor(MeteorSize.Small, Planet.Center + Planet.transform.rotation * dirBelow * (Planet.Radius + 2500f));
            Meteor mid = world.SpawnMeteor(MeteorSize.Small, Planet.Center + Planet.transform.rotation * dirBelow * (Planet.Radius + 1400f));
            Meteor low = world.SpawnMeteor(MeteorSize.Small, Planet.Center + Planet.transform.rotation * dirBelow * (Planet.Radius + 400f));
            high.SetPredictedImpact(dirBelow);
            mid.SetPredictedImpact(dirBelow);
            low.SetPredictedImpact(dirBelow);
            world.Gm.Detection.Refresh();
            Assert.AreEqual(world.Config.detection.baseAltitude + world.Config.radar.altitudeBonus, world.Gm.Detection.DetectionAltitudeAt(dirBelow), 1e-6, "소행성 위 레이더 한 대: 기본 + 증가량");
            Assert.IsFalse(high.IsDetected, "고도 2500m (소행성 낮은 궤도 높이): 한 대로는 부족");
            Assert.IsTrue(mid.IsDetected, "고도 1400m: 레이더가 올린 탐지 고도 1500m 안");
            Assert.IsTrue(low.IsDetected, "고도 400m");
            Metric.Log($"소행성 위 레이더(9단계): 행성 탐지 계산에 쓰이는 레이더 {world.Gm.Detection.RadarCount}개, 구역 중심은 레이더 바로 아래 지표 점(각도 차 {OrbitTestUtil.AngleDeg(V3d.From(zone), V3d.From(expected)):E2}도 (행성 37도 자전 중, 월드 방향을 그대로 쓰면 {Vector3.Angle(zone, radarWorld.Normalized.ToFloat()):F1}도 어긋남)), 구역 탐지 고도 {world.Gm.Detection.DetectionAltitudeAt(dirBelow)}m (기본 {world.Config.detection.baseAltitude}m), 고도 2500m 운석 탐지 {high.IsDetected} / 1400m {mid.IsDetected} / 400m {low.IsDetected}");
        }

        // ── 전선 (7단계 수정 라운드 11 -> 9단계 갱신) ─────────────────────

        [Test]
        public void AWireBetweenBuildingsOfDifferentBodies_IsRefused_ButAWireOnTheSameAsteroidStillFollowsIt()
        {
            // 9단계 갱신: 7단계에는 행성 건물과 소행성 건물 사이의 전선(월드 좌표 직선)이 만들어졌고 LateUpdate 가 끝점을 매 프레임 다시 썼다.
            // 이제 전선은 같은 천체 위 건물끼리만 이을 수 있어서 천체 사이는 거부되고(송신기/수신기가 그 일을 한다), 같은 천체 위 전선이 천체와 함께 움직이는 것만 남는다.
            Asteroid a = world.AsteroidNamed("H1");
            world.SetSky(1000.0);
            Building onPlanet = world.SpawnBuilding(BuildingKind.Turret, TestWorld.Dir(30f, 40f));
            Building onAsteroid = world.SpawnBuilding(a, BuildingKind.Extractor, StartDirection);
            Assert.IsFalse(PowerNetwork.CanWire(onPlanet, onAsteroid));
            Assert.AreEqual(PowerNetwork.DifferentBodyMessage, PowerNetwork.WireRefusal(onPlanet, onAsteroid));
            Assert.IsFalse(world.Gm.Power.Connect(onPlanet, onAsteroid), "다른 천체의 건물 사이에는 전선을 이을 수 없다");
            Assert.IsFalse(world.Gm.Power.Connect(onAsteroid, onPlanet), "순서와 무관");
            Assert.AreEqual(0, world.Gm.Power.Links.Count);
            Assert.AreEqual(0, world.Gm.Wires.LineCount);

            // 같은 소행성 위의 두 건물은 이어진다: 전선은 소행성의 자식 로컬 좌표라 소행성과 함께 움직이고 끝점은 건물 전선 고정점에 붙어 있다
            Building second = world.SpawnBuilding(a, BuildingKind.Turret, Quaternion.AngleAxis(20f / a.Radius * Mathf.Rad2Deg, Vector3.right) * StartDirection);
            Assert.IsTrue(world.Gm.Power.Connect(onAsteroid, second));
            WireView wires = world.Gm.Wires;
            Assert.AreEqual(1, wires.LineCount);
            LineRenderer wire = wires.LineAt(0);
            Assert.IsFalse(wire.useWorldSpace);
            Assert.AreSame(a.transform, wire.transform.parent, "전선은 소행성의 자식");
            Vector3 madeAtA = wire.transform.TransformPoint(wire.GetPosition(0));
            Vector3 madeAtB = wire.transform.TransformPoint(wire.GetPosition(wire.positionCount - 1));
            Assert.Less(Vector3.Distance(madeAtA, onAsteroid.WireAnchorPosition), 5e-3f);
            Assert.Less(Vector3.Distance(madeAtB, second.WireAnchorPosition), 5e-3f);

            float worst = 0f;
            const int frames = 1200;   // 20초
            for (int f = 0; f < frames; f++)
            {
                world.StepSky(Dt);
                worst = Mathf.Max(worst,
                    Vector3.Distance(wire.transform.TransformPoint(wire.GetPosition(0)), onAsteroid.WireAnchorPosition),
                    Vector3.Distance(wire.transform.TransformPoint(wire.GetPosition(wire.positionCount - 1)), second.WireAnchorPosition));
            }
            float asteroidTravel = Vector3.Distance(madeAtA, onAsteroid.WireAnchorPosition);
            Assert.Greater(asteroidTravel, 500f, "소행성이 20초 동안 월드에서 움직인 거리");
            Assert.Less(worst, 5e-3f, "20초 내내 전선 끝점이 두 건물의 전선 고정점과 5mm 이내 (월드 float 한 칸 1mm)");
            Assert.AreSame(wire, wires.LineAt(0), "전선을 다시 만들지 않는다");
            Metric.Log($"다른 천체 전선 거부: 행성 포탑-소행성 H1 추출기 Connect 거부(양쪽 순서), 전선 0개 / 같은 소행성 H1 위 전선 20초({frames}프레임) 동안 소행성과 함께 {asteroidTravel:F0}m 움직이며 끝점과 건물 전선 고정점 거리 최대 {worst:E2}m, 전선 다시 만들기 0회");
        }

        [UnityTest]
        public IEnumerator RealUpdateLoop_AWireOnAnAsteroid_FollowsItEveryFrame_AndTheWireToolRefusesAcrossBodies()
        {
            // 실제 Unity 루프: 프레임 길이를 0.5초로 고정한다(소행성 한 프레임 이동 약 16m). 전선은 소행성의 자식이라 부모 transform 이 같은 프레임에 움직이므로 낡은 위치를 쓰지 않는다.
            Time.captureDeltaTime = 0.5f;
            yield return null;
            Asteroid a = world.AsteroidNamed("H1");
            Building onPlanet = world.SpawnBuilding(BuildingKind.Turret, TestWorld.Dir(30f, 40f));
            Building first = world.SpawnBuilding(a, BuildingKind.Extractor, StartDirection);
            Building second = world.SpawnBuilding(a, BuildingKind.Turret, Quaternion.AngleAxis(20f / a.Radius * Mathf.Rad2Deg, Vector3.right) * StartDirection);
            Assert.IsTrue(world.Gm.Power.Connect(first, second));
            Assert.IsFalse(world.Gm.Power.Connect(onPlanet, first), "다른 천체는 거부");
            WireView wires = world.Gm.Wires;
            Assert.AreEqual(1, wires.LineCount);

            // 전선 도구로도 거부되고 알림이 뜬다 (BuildController 의 두 번 클릭)
            var input = new FakeInput();
            GameInput.Source = input;
            world.CreateCamera();
            PlayerController player = world.SpawnPlayer(Vector3.up);
            var build = player.GetComponent<BuildController>();
            build.SelectTool(BuildTool.Wire);
            int walletBefore = world.Gm.Wallet.Amount;
            build.HandleWireClick(onPlanet);
            build.HandleWireClick(first);
            Assert.AreEqual(PowerNetwork.DifferentBodyMessage, world.Gm.ToastText, "전선 도구: 다른 천체는 거부 + 알림");
            Assert.AreEqual(1, world.Gm.Power.Links.Count, "전선은 늘지 않았다");
            Assert.AreEqual(walletBefore, world.Gm.Wallet.Amount, "거부는 지출 0 (3차 3단계: 전선에 비용이 생겼지만 거부된 전선은 값을 치르지 않는다)");
            Assert.AreSame(onPlanet, build.WireFirst, "3차 3단계: 거부된 뒤에도 선택은 남는다 (다른 건물을 다시 조준해 시도)");
            build.CloseMenu();
            Assert.IsNull(build.WireFirst, "도구를 닫으면 선택이 풀린다");

            var probeObject = new GameObject("WireProbe");
            world.Track(probeObject);
            var probe = probeObject.AddComponent<WireProbe>();
            probe.Line = wires.LineAt(0);
            probe.A = first;
            probe.B = second;
            Vector3 anchorStart = first.WireAnchorPosition;
            double playTimeStart = world.Gm.PlayTime;

            int guard = 0;
            while (world.Gm.PlayTime < playTimeStart + 20.0 && guard++ < 200) yield return null;
            Time.captureDeltaTime = 0f;

            float travel = Vector3.Distance(anchorStart, first.WireAnchorPosition);
            Assert.GreaterOrEqual(probe.Frames, 38, "프레임 끝(LateUpdate 순서 1000)에서 잰 프레임 수");
            Assert.Greater(travel, 300f, "소행성 위 고정점은 20초 동안 월드에서 이만큼 움직였다");
            Assert.Less(probe.Worst, 5e-3f, "매 프레임 끝에서 전선 끝점이 같은 프레임의 건물 전선 고정점과 5mm 이내");
            Metric.Log($"실제 Update 루프(프레임 0.5초 고정)의 소행성 위 전선: {probe.Frames}프레임 동안 매 프레임 끝의 전선 끝점-건물 전선 고정점 거리 최대 {probe.Worst:E2}m (고정점 이동 {travel:F0}m), 전선 도구의 다른 천체 클릭은 거부 알림 '{PowerNetwork.DifferentBodyMessage}' (지출 0, 선택 유지)");
        }

        // ── 송전탑 ───────────────────────────────────────────────

        [Test]
        public void APylonOnAnAsteroid_NeverLinksToAPlanetBuilding_EvenAtTheSameWorldPosition()
        {
            // 낮은 궤도의 고도를 소행성 반지름(150m)으로 바꿔 소행성이 행성 지표에 맞닿게 한다: 소행성의 행성 쪽 극과 행성 지표의 한 점이 같은 월드 위치가 된다
            world.Dispose();
            world = TestWorld.Create(c => c.asteroid.orbits[0].altitude = 150f, asteroids: true);
            Asteroid a = world.AsteroidNamed("L1");
            world.SetSky(0.0);
            Vector3 towardAsteroid = (a.Center - Planet.Center).normalized;
            Pylon asteroidPylon = (Pylon)world.SpawnBuilding(a, BuildingKind.Pylon, -towardAsteroid);    // 소행성의 행성 쪽 극
            Building planetTurret = world.SpawnBuilding(Planet, BuildingKind.Turret, towardAsteroid);     // 행성 지표의 같은 점
            Assert.That(Vector3.Distance(asteroidPylon.transform.position, planetTurret.transform.position), Is.LessThan(0.01f), "전제: 같은 월드 위치");
            Assert.AreNotSame(asteroidPylon.Body, planetTurret.Body);

            world.Gm.Power.SyncPylonLinks();
            Assert.IsFalse(world.Gm.Power.IsPylonLinked(asteroidPylon, planetTurret), "다른 천체의 건물은 월드 거리가 0 이어도 연결되지 않는다");
            Assert.AreEqual(0, world.Gm.Power.PylonLinks.Count);

            // 대조군: 같은 소행성 위의 건물은 반경(60m) 안이면 연결된다
            Vector3 near = Quaternion.AngleAxis(20f / a.Radius * Mathf.Rad2Deg, Vector3.Cross(-towardAsteroid, Vector3.right).normalized) * -towardAsteroid;
            Building asteroidTurret = world.SpawnBuilding(a, BuildingKind.Turret, near);
            world.Gm.Power.SyncPylonLinks();
            Assert.IsTrue(world.Gm.Power.IsPylonLinked(asteroidPylon, asteroidTurret), "같은 소행성 위 20m: 연결");
            Assert.IsFalse(world.Gm.Power.IsPylonLinked(asteroidPylon, planetTurret));
            Metric.Log($"소행성 위 송전탑: 행성 건물과 월드 거리 {Vector3.Distance(asteroidPylon.transform.position, planetTurret.transform.position):F4}m 인데 비연결, 같은 소행성 위 20m 건물과는 연결 (근접 간선 {world.Gm.Power.PylonLinks.Count}개). 참고: 연결 거리는 월드 직선거리라 150m 반지름 소행성에서는 반대편 건물도 60m 직선 안이면 이어진다 (지평선 22m)");
        }
    }

    /// <summary>
    /// 실제 Update 루프 검증용 관찰자: LateUpdate(순서 1000)에서 같은 천체 위 전선의 두 끝점(월드)이 두 건물의 전선 고정점과 얼마나 떨어져 있는지 기록한다.
    /// (7단계의 CrossWireProbe 를 9단계에서 같은 천체 전선용으로 바꿨다: 전선은 천체의 자식 로컬 좌표다.)
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public sealed class WireProbe : MonoBehaviour
    {
        public LineRenderer Line;
        public Building A;
        public Building B;
        public float Worst;
        public int Frames;

        void LateUpdate()
        {
            if (Line == null || A == null || B == null) return;
            Vector3 p0 = Line.useWorldSpace ? Line.GetPosition(0) : Line.transform.TransformPoint(Line.GetPosition(0));
            int last = Line.positionCount - 1;
            Vector3 p1 = Line.useWorldSpace ? Line.GetPosition(last) : Line.transform.TransformPoint(Line.GetPosition(last));
            float error = Mathf.Max(Vector3.Distance(p0, A.WireAnchorPosition), Vector3.Distance(p1, B.WireAnchorPosition));
            Worst = Mathf.Max(Worst, error);
            Frames++;
        }
    }
}
