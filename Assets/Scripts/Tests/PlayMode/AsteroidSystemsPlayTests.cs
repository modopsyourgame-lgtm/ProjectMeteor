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
    /// (소행성 위 건설/수집 전체 지원은 9단계 몫이다 - 여기서는 이미 있는 코드가 소행성을 천체로 올바르게 다루는지만 본다.)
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
            int startingResources = world.Gm.Wallet.Amount;

            // 8단계: 소행성 위에는 발사대만 지을 수 있다 (BuildingRules.AllowedOn). 7단계에는 포탑으로 이 흐름을 확인했고, 지금은 발사대로 같은 단정을 하며 포탑은 거부되는 것을 따로 본다.
            Placement refused = world.Gm.Buildings.Evaluate(aim, p.transform.position, forward, BuildingKind.Turret);
            Assert.AreEqual(PlaceResult.NotAllowedOnBody, refused.Result, "8단계: 소행성 위에 포탑은 지을 수 없다");
            Assert.AreSame(a, refused.Body, "거부돼도 조준한 천체는 소행성");
            Assert.IsNull(world.Gm.Buildings.Place(BuildingKind.Turret, refused), "거부된 판정으로는 지을 수 없다");
            Assert.AreEqual(startingResources, world.Gm.Wallet.Amount, "거부되면 지출 없음");

            Placement placement = world.Gm.Buildings.Evaluate(aim, p.transform.position, forward, BuildingKind.LaunchPad);
            Assert.AreEqual(PlaceResult.Ok, placement.Result);
            Assert.AreSame(a, placement.Body, "조준 광선과 가장 가까운 교점의 천체 = 소행성");
            Assert.That(Vector3.Distance(placement.Point, target), Is.LessThan(0.01f), "배치 지점 = 조준한 지표 점");
            Assert.That(Vector3.Angle(placement.Normal, targetDir), Is.LessThan(0.01f), "배치 법선 = 소행성 중심에서 바깥쪽");

            Building turret = world.Gm.Buildings.Place(BuildingKind.LaunchPad, placement); // (변수 이름 turret 은 7단계 그대로: 이제 발사대다)
            Assert.IsNotNull(turret);
            Assert.AreSame(a.transform, turret.transform.parent, "소행성의 자식으로 세워진다");
            Assert.AreSame(a, turret.Body);
            Assert.AreEqual(startingResources - world.Gm.Buildings.CostOf(BuildingKind.LaunchPad), world.Gm.Wallet.Amount, "비용은 행성 위와 같다");

            // 간격 / 건설 가능 거리 규칙이 소행성 위에서도 같다
            Placement again = world.Gm.Buildings.Evaluate(aim, p.transform.position, forward, BuildingKind.LaunchPad);
            Assert.AreEqual(PlaceResult.TooClose, again.Result, "같은 자리는 최소 간격(8m) 위반");
            Placement far = world.Gm.Buildings.Evaluate(aim, p.transform.position + p.transform.right * 100f, forward, BuildingKind.LaunchPad);
            Assert.AreEqual(PlaceResult.TooFar, far.Result, "플레이어에서 30m 보다 멀면 건설 불가");

            // 건물이 소행성과 함께 움직이는 것은 BuildingsOnTheAsteroid_... 가 본다. 여기서는 배치 직후 위치가 지표 위인지만
            Assert.That((V3d.From(turret.transform.position) - OrbitTestUtil.D(a.CenterD)).Length, Is.EqualTo(a.Radius).Within(0.003));
            Metric.Log($"소행성 위 건설 배치(조준 광선, 8단계부터 발사대만 허용: 포탑은 {refused.Result}): 판정 {placement.Result}, 천체 {placement.Body.DisplayName}, 배치 지점과 조준 지표 점 {Vector3.Distance(placement.Point, target):E2}m, 법선 오차 {Vector3.Angle(placement.Normal, targetDir):E2}도, 설치 후 부모 = 소행성, 같은 자리 재판정 {again.Result}, 100m 옆 {far.Result}, 지출 {startingResources - world.Gm.Wallet.Amount}");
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
        public void ARadarOnAnAsteroid_DoesNotCountForThePlanetDetection_AndMeteorsAtTheOrbitHeightAreNotDetected()
        {
            Asteroid a = world.AsteroidNamed("L1");
            world.SetSky(0.0);
            Radar radar = (Radar)world.SpawnBuilding(a, BuildingKind.Radar, StartDirection);
            Assert.AreSame(a, radar.Body);
            Assert.IsFalse(radar.TryGetPlanetDirection(Planet, out _), "소행성 위 레이더는 행성 로컬 방향이 없다");
            Assert.AreEqual(0, world.Gm.Detection.RadarCount, "행성의 탐지 계산에 쓰이지 않는다");
            Assert.AreEqual(1, Radar.Radars.Count, "목록에는 있다");

            // 소행성 궤도 높이(지표 위 2500m)를 지나는 운석은 탐지되지 않는다 (기본 탐지 고도 500m), 500m 이하이면 탐지된다
            Vector3 dir = TestWorld.Dir(10f, 10f);
            Meteor high = world.SpawnMeteor(MeteorSize.Small, Planet.Center + dir * (Planet.Radius + 2500f));
            Meteor low = world.SpawnMeteor(MeteorSize.Small, Planet.Center + dir * (Planet.Radius + 400f));
            world.Gm.Detection.Refresh();
            Assert.IsFalse(high.IsDetected, "고도 2500m (소행성 낮은 궤도 높이)");
            Assert.IsTrue(low.IsDetected, "고도 400m");
            Assert.AreEqual(0.0, world.Gm.Detection.DetectionAltitudeAt(dir) - world.Config.detection.baseAltitude, 1e-6, "소행성 위 레이더가 있어도 행성 구역의 탐지 고도는 기본값 그대로");
            Metric.Log($"소행성 위 레이더: 행성 탐지 계산에 쓰이는 레이더 {world.Gm.Detection.RadarCount}개 (소행성 위 레이더는 제외), 고도 2500m 운석 탐지 {high.IsDetected} / 고도 400m 운석 탐지 {low.IsDetected}, 구역 탐지 고도 {world.Gm.Detection.DetectionAltitudeAt(dir)}m (기본 {world.Config.detection.baseAltitude}m)");
        }

        // ── 천체 간 전선 (수정 라운드 11) ────────────────────────

        [Test]
        public void AWireBetweenAPlanetBuildingAndAnAsteroidBuilding_KeepsBothEndsOnTheirAnchors_WhileBothBodiesMove()
        {
            // 서로 다른 천체 건물 사이의 전선은 월드 좌표 직선이라 만든 순간의 끝점을 그대로 두면 소행성(31 m/s)과 자전하는 행성(지표 최대 84 m/s)에서 곧 건물에서 떨어져 나간다
            Asteroid a = world.AsteroidNamed("H1");
            world.SetSky(1000.0);
            Building onPlanet = world.SpawnBuilding(BuildingKind.Turret, TestWorld.Dir(30f, 40f));
            Building onAsteroid = world.SpawnBuilding(a, BuildingKind.Extractor, StartDirection, 3);
            Assert.IsTrue(world.Gm.Power.Connect(onPlanet, onAsteroid));
            WireView wires = world.Gm.Wires;
            Assert.AreEqual(1, wires.LineCount);
            Assert.AreEqual(1, wires.CrossBodyLineCount, "천체가 다른 건물을 잇는 전선");
            LineRenderer wire = wires.LineAt(0);
            Assert.IsTrue(wire.useWorldSpace);
            Assert.AreEqual(2, wire.positionCount);
            Vector3 madeAtPlanet = wire.GetPosition(0), madeAtAsteroid = wire.GetPosition(1);
            Assert.Less(Vector3.Distance(madeAtPlanet, onPlanet.WireAnchorPosition), 1e-3f);
            Assert.Less(Vector3.Distance(madeAtAsteroid, onAsteroid.WireAnchorPosition), 1e-3f);

            float worst = 0f;
            const int frames = 1200;   // 20초
            for (int f = 0; f < frames; f++)
            {
                world.StepSky(Dt);
                Planet.Rotate(Planet.RotationSpeedDeg * Dt);
                wires.RefreshCrossBodyLines();
                float error = Mathf.Max(Vector3.Distance(wire.GetPosition(0), onPlanet.WireAnchorPosition), Vector3.Distance(wire.GetPosition(1), onAsteroid.WireAnchorPosition));
                worst = Mathf.Max(worst, error);
            }
            float asteroidTravel = Vector3.Distance(madeAtAsteroid, onAsteroid.WireAnchorPosition);
            float planetTravel = Vector3.Distance(madeAtPlanet, onPlanet.WireAnchorPosition);
            Assert.Greater(asteroidTravel, 500f, "대조군: 갱신이 없었다면 소행성 쪽 끝은 20초 뒤 건물에서 이만큼 떨어져 있다");
            Assert.Greater(planetTravel, 500f, "대조군: 자전하는 행성 쪽 끝도 마찬가지");
            Assert.Less(worst, 1e-3f, "20초 내내 두 끝점이 두 건물의 전선 고정점과 1mm 이내");
            Assert.AreSame(wire, wires.LineAt(0), "전선을 다시 만들지 않는다");
            Assert.AreEqual(1, wires.CrossBodyLineCount);

            // 끊으면 목록에서도 빠진다, 같은 천체 전선은 천체의 자식이라 대상이 아니다
            Assert.IsTrue(world.Gm.Power.Disconnect(onPlanet, onAsteroid));
            Assert.AreEqual(0, wires.LineCount);
            Assert.AreEqual(0, wires.CrossBodyLineCount);
            Building second = world.SpawnBuilding(BuildingKind.Extractor, TestWorld.Dir(31f, 41f));
            Assert.IsTrue(world.Gm.Power.Connect(onPlanet, second));
            Assert.AreEqual(1, wires.LineCount);
            Assert.AreEqual(0, wires.CrossBodyLineCount, "같은 천체 전선은 천체의 자식이라 따로 갱신하지 않는다");

            // 건물이 파괴되면 링크가 사라지면서 전선도 사라지고, 그 사이에 갱신을 불러도 안전하다
            Assert.IsTrue(world.Gm.Power.Connect(onPlanet, onAsteroid));
            Assert.AreEqual(1, wires.CrossBodyLineCount);
            onAsteroid.Break();
            wires.RefreshCrossBodyLines();
            Assert.AreEqual(0, wires.CrossBodyLineCount);
            Metric.Log($"행성 건물-공전하는 소행성(H1) 건물 전선 20초({frames}프레임, 행성 자전 포함): 두 끝점과 건물 전선 고정점 거리 최대 {worst:E2}m (갱신 없이 만든 순간의 직선이었다면 소행성 쪽 끝 {asteroidTravel:F0}m · 행성 쪽 끝 {planetTravel:F0}m 떨어짐), 전선 다시 만들기 0회, 같은 천체 전선은 갱신 대상 아님");
        }

        [UnityTest]
        public IEnumerator RealUpdateLoop_AWireBetweenAPlanetBuildingAndAnAsteroidBuilding_FollowsBothEveryFrame()
        {
            // 실제 Unity 루프: WireView.LateUpdate 가 천체 Update(행성 -100, 소행성 -50)가 모두 끝난 뒤 불려 같은 프레임의 위치로 다시 쓴다.
            // 프레임 길이를 0.5초로 고정한다(소행성 한 프레임 이동 약 16m): 한 프레임이라도 낡은 위치를 쓰면 그만큼 어긋난다.
            Time.captureDeltaTime = 0.5f;
            yield return null;
            Asteroid a = world.AsteroidNamed("H1");
            Building onPlanet = world.SpawnBuilding(BuildingKind.Turret, TestWorld.Dir(30f, 40f));
            Building onAsteroid = world.SpawnBuilding(a, BuildingKind.Extractor, StartDirection, 3);
            Assert.IsTrue(world.Gm.Power.Connect(onPlanet, onAsteroid));
            WireView wires = world.Gm.Wires;
            Assert.AreEqual(1, wires.CrossBodyLineCount);

            var probeObject = new GameObject("CrossWireProbe");
            world.Track(probeObject);
            var probe = probeObject.AddComponent<CrossWireProbe>();
            probe.Line = wires.LineAt(0);
            probe.PlanetEnd = onPlanet;
            probe.AsteroidEnd = onAsteroid;
            Vector3 asteroidAnchorStart = onAsteroid.WireAnchorPosition;
            Vector3 planetAnchorStart = onPlanet.WireAnchorPosition;
            double playTimeStart = world.Gm.PlayTime;

            int guard = 0;
            while (world.Gm.PlayTime < playTimeStart + 20.0 && guard++ < 200) yield return null;
            Time.captureDeltaTime = 0f;

            float asteroidTravel = Vector3.Distance(asteroidAnchorStart, onAsteroid.WireAnchorPosition);
            float planetTravel = Vector3.Distance(planetAnchorStart, onPlanet.WireAnchorPosition);
            Assert.GreaterOrEqual(probe.Frames, 38, "프레임 끝(LateUpdate 순서 1000)에서 잰 프레임 수");
            Assert.Greater(asteroidTravel, 300f, "소행성 쪽 고정점은 20초 동안 월드에서 이만큼 움직였다");
            Assert.Greater(planetTravel, 300f, "행성 쪽 고정점도 자전으로 이만큼 움직였다");
            Assert.Less(probe.Worst, 1e-3f, "매 프레임 끝에서 전선 두 끝점이 같은 프레임의 건물 전선 고정점과 1mm 이내");
            Metric.Log($"실제 Update 루프(프레임 0.5초 고정)의 천체 간 전선: {probe.Frames}프레임 동안 매 프레임 끝의 두 끝점-건물 전선 고정점 거리 최대 {probe.Worst:E2}m (고정점 이동: 소행성 쪽 {asteroidTravel:F0}m · 행성 쪽 {planetTravel:F0}m)");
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
    /// 실제 Update 루프 검증용 관찰자: LateUpdate(순서 1000, 전선 갱신 LateUpdate 0 보다 뒤)에서 천체 간 전선의 두 끝점이 두 건물의 전선 고정점과 얼마나 떨어져 있는지 기록한다.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public sealed class CrossWireProbe : MonoBehaviour
    {
        public LineRenderer Line;
        public Building PlanetEnd;
        public Building AsteroidEnd;
        public float Worst;
        public int Frames;

        void LateUpdate()
        {
            if (Line == null || PlanetEnd == null || AsteroidEnd == null) return;
            float error = Mathf.Max(Vector3.Distance(Line.GetPosition(0), PlanetEnd.WireAnchorPosition), Vector3.Distance(Line.GetPosition(1), AsteroidEnd.WireAnchorPosition));
            Worst = Mathf.Max(Worst, error);
            Frames++;
        }
    }
}
