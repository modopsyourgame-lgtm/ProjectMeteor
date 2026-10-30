using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 소행성 위의 플레이어 (2차 7단계): 행성과 같은 걷기 · 점프 · 중력 코드가 움직이는 소행성 위에서도 맞는가 /
    /// float 떨림(원점에서 최대 12150m: float 한 칸 1mm) - 서 있을 때 · 걸을 때 · 카메라 · 렌더 경로 정점 /
    /// 건물이 소행성에 붙어 궤도를 따라감 / 파편 낙하와 수집 / EnterBody 왕복.
    /// 플레이어 위치는 소행성의 해석 위치(double)에 대해 잰다. 테스트에는 Update 가 돌지 않으니 한 프레임 = (PlayTime +dt) -> 소행성 UpdateOrbit -> 플레이어 Step (실제 실행 순서).
    /// </summary>
    public class AsteroidWalkPlayTests
    {
        const float Dt = 1f / 60f;
        const double ThresholdMeters = 0.01; // 1단계 명세: 0.01m 이상 떨림이면 floating origin 을 도입한다
        static readonly Vector3 StartDirection = new Vector3(0.31f, 0.82f, -0.48f).normalized;
        TestWorld world;

        [SetUp]
        public void SetUp() => world = TestWorld.Create(asteroids: true);

        [TearDown]
        public void TearDown() => world.Dispose();

        Planet Planet => world.Planet;

        /// <summary>플레이어를 소행성 로컬 방향 위에 세운다 (행성에서 만들어 EnterBody 로 옮긴다)</summary>
        PlayerController LandOn(Asteroid asteroid, Vector3 localDirection)
        {
            PlayerController p = world.SpawnPlayer(Vector3.up);
            p.EnterBody(asteroid, localDirection);
            return p;
        }

        /// <summary>한 프레임: GameManager.Update(PlayTime) -> 이 소행성 Update(UpdateOrbit) -> 플레이어 Step. 다른 소행성은 안 건드린다 (프레임 수가 많다)</summary>
        void Frame(Asteroid asteroid, PlayerController p, Vector2 move, bool jump = false, float dt = Dt)
        {
            world.Gm.AdvancePlayTime(dt);
            asteroid.UpdateOrbit();
            p.Step(dt, move, jump, 0f);
        }

        /// <summary>float 양자화가 가장 큰 시작 시각: 위치 세 성분의 float 한 칸 합이 큰 구간(성분 크기가 8192m 를 넘는 쪽)을 한 구간(window초) 내내 유지하는 시각</summary>
        static double WorstQuantizationTime(Asteroid a, double window)
        {
            double best = -1.0, bestT = 0.0;
            double period = a.Orbit.periodSeconds;
            for (double t = 0.0; t < period; t += 5.0)
            {
                double minInWindow = double.MaxValue;
                for (double w = 0.0; w <= window; w += 10.0)
                {
                    minInWindow = Math.Min(minInWindow, OrbitTestUtil.UlpSum(OrbitTestUtil.D(a.ExactCenterAt(t + w))));
                }
                if (minInWindow > best + 1e-12)
                {
                    best = minInWindow;
                    bestT = t;
                }
            }
            return bestT;
        }

        static string Coords(V3d p) => $"({p.X:F0}, {p.Y:F0}, {p.Z:F0})";

        // ── EnterBody ────────────────────────────────────────────

        [Test]
        public void EnterBody_PutsThePlayerOnTheAsteroidSurface_AtRestWithGravityTowardItsCenter()
        {
            Asteroid l1 = world.AsteroidNamed("L1");
            world.SetSky(123.4);
            PlayerController p = world.SpawnPlayer(Vector3.up);
            Assert.AreSame(Planet, p.CurrentBody, "처음에는 행성 위");
            p.EnterBody(l1, StartDirection);

            Assert.AreSame(l1, p.CurrentBody);
            V3d rel = V3d.From(p.transform.position) - OrbitTestUtil.D(l1.CenterD);
            Assert.That(rel.Length, Is.EqualTo(150.0).Within(0.003), "소행성 지표 위(고도 0)");
            Assert.That(OrbitTestUtil.AngleDeg(rel, V3d.From(StartDirection)), Is.LessThan(0.001), "도착 방향 = 지정한 로컬 방향");
            Assert.That(OrbitTestUtil.AngleDeg(V3d.From(p.transform.up), rel), Is.LessThan(0.001), "머리가 소행성 중심 반대쪽");
            Assert.IsTrue(p.IsGrounded);
            Assert.AreEqual(0f, p.Velocity.magnitude, 1e-6f, "속도 0");
            Assert.That(p.Altitude, Is.EqualTo(0f).Within(0.003f));
            Assert.That(l1.GravityAt(p.transform.position).magnitude, Is.EqualTo(22f).Within(1e-3f), "중력 크기 22");
            Assert.That(OrbitTestUtil.AngleDeg(V3d.From(l1.GravityAt(p.transform.position)), new V3d(0, 0, 0) - rel), Is.LessThan(0.001), "중력 방향 = 소행성 중심");
            Metric.Log($"EnterBody: 행성 -> 소행성 L1 (PlayTime 123.4초, 중심 {Coords(OrbitTestUtil.D(l1.CenterD))}) 도착 고도 오차 {Math.Abs(rel.Length - 150.0):E2}m, 지정 방향과 도착 방향 {OrbitTestUtil.AngleDeg(rel, V3d.From(StartDirection)):E2}도, 위쪽 정렬 오차 {OrbitTestUtil.AngleDeg(V3d.From(p.transform.up), rel):E2}도, 중력 {l1.GravityAt(p.transform.position).magnitude} m/s²");
        }

        [Test]
        public void EnterBody_RoundTripsThroughEveryBody_AndTheOldBodyNoLongerMovesThePlayer()
        {
            world.SetSky(500.0);
            PlayerController p = world.SpawnPlayer(TestWorld.Dir(30f, 40f));
            var path = new List<CelestialBody>();
            foreach (CelestialBody b in CelestialBody.All.ToArray()) path.Add(b);
            Assert.AreEqual(6, path.Count);
            path.Add(Planet);               // 행성으로 돌아오기까지 왕복
            path.Add(world.AsteroidNamed("L1"));

            double worstAltitude = 0.0, worstTilt = 0.0, worstLeak = 0.0;
            var log = new List<string>();
            foreach (CelestialBody body in path)
            {
                Vector3 local = body is Planet ? TestWorld.Dir(-70f, 25f) : StartDirection;
                p.EnterBody(body, local);
                Assert.AreSame(body, p.CurrentBody);
                p.Step(Dt, Vector2.zero, false, 0f);

                V3d center = V3d.From(body.Center);
                if (body is Asteroid a) center = OrbitTestUtil.D(a.CenterD);
                V3d rel = V3d.From(p.transform.position) - center;
                worstAltitude = Math.Max(worstAltitude, Math.Abs(rel.Length - body.Radius));
                worstTilt = Math.Max(worstTilt, OrbitTestUtil.AngleDeg(V3d.From(p.transform.up), rel));
                Assert.That(p.IsGrounded, body.DisplayName);

                // 다른 천체들이 움직여도 플레이어는 따라가지 않는다 (이전 천체의 Moved 구독 해제): 행성을 돌리고 다른 소행성을 움직인다
                Vector3 before = p.transform.position;
                Quaternion beforeRotation = p.transform.rotation;
                if (!(body is Planet)) Planet.Rotate(30f);
                foreach (Asteroid other in world.Gm.Asteroids)
                {
                    if (other != body) other.UpdateOrbit();
                }
                world.Gm.AdvancePlayTime(7f);
                foreach (Asteroid other in world.Gm.Asteroids)
                {
                    if (other != body) other.UpdateOrbit();
                }
                worstLeak = Math.Max(worstLeak, Vector3.Distance(before, p.transform.position) + Quaternion.Angle(beforeRotation, p.transform.rotation));
                log.Add(body.DisplayName);

                // 그 천체 자신이 움직이면 따라간다
                if (body is Asteroid mover)
                {
                    mover.UpdateOrbit();
                    V3d relAfter = V3d.From(p.transform.position) - OrbitTestUtil.D(mover.CenterD);
                    Assert.That((relAfter - rel).Length, Is.LessThan(0.003), body.DisplayName + ": 자기 천체가 움직이면 따라간다");
                    Assert.That(Math.Abs(relAfter.Length - body.Radius), Is.LessThan(0.003));
                }
                else
                {
                    Planet.Rotate(10f);
                    Assert.That(Vector3.Distance(before, p.transform.position), Is.GreaterThan(1f), "행성이 돌면 월드 위치는 따라 움직인다");
                    Assert.That(Math.Abs((V3d.From(p.transform.position) - V3d.From(Planet.Center)).Length - Planet.Radius), Is.LessThan(0.003));
                }
            }
            Assert.Less(worstAltitude, 0.003);
            Assert.Less(worstTilt, 0.001);
            Assert.AreEqual(0.0, worstLeak, 1e-6, "떠난 천체가 움직여도 플레이어 위치/자세는 그대로");
            Metric.Log($"천체 위 플레이어 전환(EnterBody 왕복): {string.Join(" -> ", log)}, 도착 고도 오차 최대 {worstAltitude:E2}m, 위쪽 정렬 오차 최대 {worstTilt:E2}도, 떠난 천체의 이동이 플레이어에 미친 영향 {worstLeak:E2} (m + 도)");
        }

        // ── 걷기 한 바퀴 ─────────────────────────────────────────

        [TestCase("L1", false)]
        [TestCase("L1", true)]
        [TestCase("H1", false)]
        [TestCase("H1", true)]
        public void WalkingAGreatCircleLap_WhileTheAsteroidOrbits_KeepsAltitudeNormalAndDistance(string name, bool worstQuantization)
        {
            Asteroid a = world.AsteroidNamed(name);
            double t0 = worstQuantization ? WorstQuantizationTime(a, 130.0) : 0.0;
            world.SetSky(t0);
            PlayerController p = LandOn(a, StartDirection);

            float speed = world.Config.player.moveSpeed;
            float accel = world.Config.player.groundAcceleration;
            double radius = a.Radius;
            double circumference = 2.0 * Math.PI * radius;
            int steps = Mathf.RoundToInt((float)(circumference / speed / Dt));

            V3d startRel = V3d.From(p.transform.position) - OrbitTestUtil.D(a.CenterD);
            V3d prevRel = startRel;
            V3d startCenter = OrbitTestUtil.D(a.CenterD);
            double maxAltitude = 0.0, maxTilt = 0.0, arc = 0.0, maxPlane = 0.0;
            // 걷는 방향이 만드는 대원 평면의 법선: 시작 위치 x 처음 몇 걸음 뒤의 위치
            V3d planeNormal = new V3d(0, 0, 0);
            for (int i = 0; i < steps; i++)
            {
                Frame(a, p, new Vector2(0f, 1f));
                V3d center = OrbitTestUtil.D(a.CenterD);
                V3d rel = V3d.From(p.transform.position) - center;
                maxAltitude = Math.Max(maxAltitude, Math.Abs(rel.Length - radius));
                maxTilt = Math.Max(maxTilt, OrbitTestUtil.AngleDeg(V3d.From(p.transform.up), rel));
                arc += radius * OrbitTestUtil.AngleDeg(prevRel, rel) * Math.PI / 180.0;
                prevRel = rel;
                if (i == 120) planeNormal = V3d.Cross(startRel, rel).Normalized;
                if (i > 120) maxPlane = Math.Max(maxPlane, Math.Abs(V3d.Dot(rel, planeNormal)));
            }
            V3d endCenter = OrbitTestUtil.D(a.CenterD);
            double closure = (prevRel - startRel).Length;
            double time = steps * (double)Dt;
            double expectedArc = speed * time - speed * speed / (2.0 * accel); // 가속 구간 손실 보정 (WalkingSpeed_MatchesTheConfig 와 같은 식)
            double arcError = Math.Abs(arc - expectedArc);
            double asteroidTravel = (endCenter - startCenter).Length;

            Assert.Less(maxAltitude, 0.005, "걷는 동안 고도 오차 (소행성 중심 해석 위치 기준)");
            Assert.Less(maxTilt, 0.01, "머리 방향이 항상 소행성 중심 반대쪽");
            Assert.Less(arcError, 0.15, "진행 거리(소행성 로컬 호 길이 합)가 속도 x 시간과 같다 (가속 구간 손실의 연속 근사와 이산 합의 차이 0.07m 포함)");
            Assert.Less(closure, 1.5, "한 바퀴를 걸으면 출발점 근처로 돌아온다 (가속 구간 손실 0.53m + 걸음 반올림 0.07m)");
            Assert.Greater(asteroidTravel, 1000.0, "걷는 동안 소행성은 월드에서 수천 m 움직였다");
            Assert.Less(maxPlane, 0.05, "걷는 경로가 하나의 대원 평면을 벗어나지 않는다 (소행성이 움직여도 입력 방향이 소행성 로컬 기준으로 유지)");
            Metric.Log($"소행성 {name} 한 바퀴 걷기(시작 PlayTime {t0:F0}초{(worstQuantization ? ", float 양자화가 가장 큰 구간" : "")}, 소행성 중심 {Coords(startCenter)} float 한 칸 합 {OrbitTestUtil.UlpSum(startCenter):E2}m, dt 1/60초): 둘레 {circumference:F2}m / 속도 {speed}m/s -> {steps}걸음 {time:F2}초, " +
                       $"그동안 소행성은 월드에서 {asteroidTravel:F0}m 이동, 최대 고도 오차 {maxAltitude:E3}m, 최대 법선 정렬 오차 {maxTilt:E3}도, 진행 거리(호 길이 합) {arc:F4}m (기대 {expectedArc:F4}m, 오차 {arcError:F4}m), 출발점까지 {closure:F3}m, 대원 평면 이탈 최대 {maxPlane:E3}m");
        }

        [Test]
        public void TheWalkingInput_StaysAsteroidLocal_TheSamePathAsOnAFrozenAsteroid()
        {
            // 같은 입력으로 같은 걸음 수를 걷는다: (A) 소행성이 궤도를 도는 동안 / (B) PlayTime 이 멈춰 소행성이 제자리일 때. 소행성 로컬 위치는 같아야 한다.
            Asteroid a = world.AsteroidNamed("L2");
            const int steps = 1800;   // 30초 (소행성은 월드에서 약 1335m 이동)
            double t0 = 321.0;

            world.SetSky(t0);
            PlayerController p = LandOn(a, StartDirection);
            V3d centerStart = OrbitTestUtil.D(a.CenterD);
            for (int i = 0; i < steps; i++) Frame(a, p, new Vector2(0.3f, 1f));
            V3d relMoving = V3d.From(p.transform.position) - OrbitTestUtil.D(a.CenterD);
            double travel = (OrbitTestUtil.D(a.CenterD) - centerStart).Length;
            Quaternion rotMoving = p.transform.rotation;

            world.SetSky(t0);   // 소행성을 처음 위치로 되돌린다
            p.EnterBody(a, StartDirection);
            V3d centerFrozen = OrbitTestUtil.D(a.CenterD);
            for (int i = 0; i < steps; i++)
            {
                a.UpdateOrbit();   // PlayTime 이 멈춘 프레임: 제자리
                p.Step(Dt, new Vector2(0.3f, 1f), false, 0f);
            }
            V3d relFrozen = V3d.From(p.transform.position) - OrbitTestUtil.D(a.CenterD);
            Assert.AreEqual(0.0, (OrbitTestUtil.D(a.CenterD) - centerFrozen).Length, 1e-9, "대조군: 소행성이 안 움직였다");
            double difference = (relMoving - relFrozen).Length;
            double rotation = Quaternion.Angle(rotMoving, p.transform.rotation);
            double walked = OrbitTestUtil.AngleDeg(V3d.From(StartDirection) * 150.0, relFrozen) * Math.PI / 180.0 * 150.0;

            Assert.Greater(travel, 1000.0, "움직이는 쪽에서 소행성은 1km 넘게 움직였다");
            Assert.Greater(walked, 150.0, "충분히 걸었다");
            Assert.Less(difference, 0.005, "소행성 로컬 위치가 소행성이 정지했을 때와 같다 (float 한 칸 이내)");
            Assert.Less(rotation, 0.01, "자세도 같다 (도)");
            Metric.Log($"걷기 입력 방향의 소행성 로컬 유지(입력 (0.3, 1) x {steps}걸음 = 30초): 소행성이 월드에서 {travel:F1}m 움직이는 동안과 정지했을 때의 소행성 로컬 위치 차이 {difference:E3}m, 자세 차이 {rotation:E2}도 (걸은 호 길이 약 {walked:F1}m)");
        }

        // ── 떨림 (a) 가만히 서 있을 때 ────────────────────────────

        [TestCase("L1", false)]
        [TestCase("H1", false)]
        [TestCase("H1", true)]
        [TestCase("L1", true)]
        public void StandingStill_OnAnOrbitingAsteroid_TheRelativePositionJitterIsMillimeters(string name, bool worstQuantization)
        {
            Asteroid a = world.AsteroidNamed(name);
            double t0 = worstQuantization ? WorstQuantizationTime(a, 15.0) : 250.0;
            world.SetSky(t0);
            PlayerController p = LandOn(a, StartDirection);
            V3d expectedOffset = V3d.From(StartDirection.normalized) * a.Radius;

            const int frames = 600; // 10초: 소행성은 월드에서 약 445m(낮은 궤도) / 314m(높은 궤도) 이동
            double sumA = 0.0, maxA = 0.0, sumB = 0.0, maxB = 0.0, maxStep = 0.0, sumStep = 0.0;
            V3d prevRel = new V3d(0, 0, 0);
            V3d startCenter = OrbitTestUtil.D(a.CenterD);
            for (int f = 0; f < frames; f++)
            {
                Frame(a, p, Vector2.zero);
                V3d relToTransform = V3d.From(p.transform.position) - V3d.From(a.transform.position);       // 월드 float 두 개의 차 (렌더가 보는 상대 위치)
                V3d relToExact = V3d.From(p.transform.position) - OrbitTestUtil.D(a.CenterD);                // 해석 위치(double) 기준
                double dA = (relToTransform - expectedOffset).Length;
                double dB = (relToExact - expectedOffset).Length;
                maxA = Math.Max(maxA, dA); sumA += dA;
                maxB = Math.Max(maxB, dB); sumB += dB;
                if (f > 0)
                {
                    double step = (relToTransform - prevRel).Length; // 프레임 사이에 소행성에 대한 상대 위치가 흔들린 양
                    maxStep = Math.Max(maxStep, step); sumStep += step;
                }
                prevRel = relToTransform;
            }
            double travel = (OrbitTestUtil.D(a.CenterD) - startCenter).Length;
            Assert.Greater(travel, 300.0, "소행성은 그동안 월드에서 300m 넘게 움직였다");
            Assert.Less(maxA, ThresholdMeters, "소행성 transform 대비 플레이어 상대 위치 오차");
            Assert.Less(maxB, ThresholdMeters, "소행성 해석 위치 대비 플레이어 위치 오차");
            Assert.Less(maxStep, ThresholdMeters, "프레임 사이 상대 위치 변화");
            Metric.Log($"소행성 {name} 위 정지 떨림(PlayTime {t0:F0}초 시작{(worstQuantization ? ", float 양자화가 가장 큰 구간" : "")}, 중심 {Coords(startCenter)}, {frames}프레임, 그동안 소행성 월드 이동 {travel:F0}m): " +
                       $"소행성 중심 대비 플레이어 상대 위치(월드 float 두 개의 차)의 흔들림 최대 {maxA:E3}m / 평균 {sumA / frames:E3}m, 해석 중심(double) 대비 최대 {maxB:E3}m / 평균 {sumB / frames:E3}m, 프레임 간 변화 최대 {maxStep:E3}m / 평균 {sumStep / (frames - 1):E3}m (기준 {ThresholdMeters}m)");
        }

        // ── 떨림 (b) 카메라, (c) 렌더 경로 정점 ──────────────────

        [TestCase("H1", CameraMode.FirstPerson)]
        [TestCase("H1", CameraMode.ThirdPerson)]
        [TestCase("L1", CameraMode.FirstPerson)]
        public void TheCameraAndTheRenderedVertices_OnTheHighOrbitFarSide_DoNotJitterBeyondTheThreshold(string name, CameraMode mode)
        {
            Asteroid a = world.AsteroidNamed(name);
            double t0 = WorstQuantizationTime(a, 15.0);
            world.SetSky(t0);
            Camera cam = world.CreateCamera();
            PlayerController p = LandOn(a, StartDirection);
            var rig = p.GetComponent<PlayerCameraRig>();
            rig.SetMode(mode);
            rig.SetPitch(0f);

            // 플레이어 앞 3m 지표 위 포탑 (소행성의 자식): 렌더러가 쓰는 localToWorld 행렬로 정점을 변환해 정확한 값(double)과 비교한다
            Vector3 ahead = p.transform.forward;
            Vector3 buildingDir = Quaternion.AngleAxis(3f / a.Radius * Mathf.Rad2Deg, Vector3.Cross(p.transform.up, ahead).normalized) * p.transform.up;
            Building turret = world.SpawnBuilding(a, BuildingKind.Turret, buildingDir);
            MeshFilter mf = TestWorld.AddProbeCube(turret); // 아트 모델 메시는 정점을 읽을 수 없어(Read/Write 꺼짐) 정점을 읽을 수 있는 큐브를 건물에 붙여 쓴다
            Vector3[] verts = mf.sharedMesh.vertices;
            Transform mt = mf.transform;
            var local = new V3d[verts.Length];
            for (int i = 0; i < verts.Length; i++) local[i] = V3d.From(OrbitTestUtil.ToAsteroidLocal(a.transform, mt, verts[i]));

            for (int warm = 0; warm < 30; warm++)
            {
                Frame(a, p, Vector2.zero);
                rig.Place(Dt);
            }

            V3d camFirst = new V3d(0, 0, 0);
            Quaternion rotFirst = Quaternion.identity;
            V3d expectedEye = V3d.From(StartDirection.normalized) * a.Radius + V3d.From(StartDirection.normalized) * world.Config.player.eyeHeight;
            double maxCamAbs = 0.0, sumCamAbs = 0.0, maxCamDrift = 0.0, maxCamStep = 0.0, sumCamStep = 0.0, maxRotation = 0.0;
            double worstWorld = 0.0, worstCamSpace = 0.0, worstShimmer = 0.0, sumShimmer = 0.0;
            var previousCamSpace = new Vector3[verts.Length];
            const int frames = 600;
            V3d prevCamRel = new V3d(0, 0, 0);
            for (int f = 0; f < frames; f++)
            {
                Frame(a, p, Vector2.zero);
                rig.Place(Dt);
                Physics.SyncTransforms();

                V3d center = OrbitTestUtil.D(a.CenterD);
                V3d camRel = V3d.From(cam.transform.position) - center;
                if (f == 0) { camFirst = camRel; rotFirst = cam.transform.rotation; }
                if (mode == CameraMode.FirstPerson)
                {
                    double abs = (camRel - expectedEye).Length;
                    maxCamAbs = Math.Max(maxCamAbs, abs); sumCamAbs += abs;
                }
                maxCamDrift = Math.Max(maxCamDrift, (camRel - camFirst).Length);
                if (f > 0)
                {
                    double step = (camRel - prevCamRel).Length;
                    maxCamStep = Math.Max(maxCamStep, step); sumCamStep += step;
                }
                prevCamRel = camRel;
                maxRotation = Math.Max(maxRotation, Quaternion.Angle(rotFirst, cam.transform.rotation));

                // 렌더 경로: 정점 -> 월드(float 행렬) -> 카메라 공간(float 행렬). 정확한 값: 소행성 중심(double) + 로컬 정점 -> 카메라 float 자세로 옮김
                Matrix4x4 toWorld = mt.localToWorldMatrix;
                Matrix4x4 toCamera = cam.transform.worldToLocalMatrix;
                Quaternion cq = cam.transform.rotation;
                V3d camPos = V3d.From(cam.transform.position);
                double shimmer = 0.0;
                for (int i = 0; i < verts.Length; i++)
                {
                    Vector3 wf = toWorld.MultiplyPoint3x4(verts[i]);
                    V3d exact = center + local[i];
                    worstWorld = Math.Max(worstWorld, (V3d.From(wf) - exact).Length);
                    Vector3 cf = toCamera.MultiplyPoint3x4(wf);
                    V3d exactCam = OrbitTestUtil.RotateInverse(cq, exact - camPos);
                    worstCamSpace = Math.Max(worstCamSpace, (V3d.From(cf) - exactCam).Length);
                    if (f > 0) shimmer = Math.Max(shimmer, (V3d.From(cf) - V3d.From(previousCamSpace[i])).Length);
                    previousCamSpace[i] = cf;
                }
                worstShimmer = Math.Max(worstShimmer, shimmer);
                sumShimmer += shimmer;
            }
            double travel = (OrbitTestUtil.D(a.CenterD) - OrbitTestUtil.D(a.ExactCenterAt(t0))).Length;

            Assert.Less(maxCamDrift, ThresholdMeters, "소행성 중심(해석) 대비 카메라 위치가 처음 프레임에서 벗어난 거리");
            Assert.Less(maxCamStep, ThresholdMeters, "카메라 위치 프레임 간 떨림");
            if (mode == CameraMode.FirstPerson) Assert.Less(maxCamAbs, ThresholdMeters, "눈 위치의 정확한 값 대비 오차");
            Assert.Less(maxRotation, 0.01, "카메라 회전 떨림 (도)");
            Assert.Less(worstWorld, ThresholdMeters, "월드 정점 위치 양자화");
            Assert.Less(worstCamSpace, ThresholdMeters, "카메라 공간 정점 위치 양자화");
            Assert.Less(worstShimmer, ThresholdMeters, "카메라 공간 정점 위치의 프레임 간 변화(화면에서 가만히 있어야 할 물체의 흔들림)");
            Metric.Log($"소행성 {name} 카메라 떨림({mode}, 시작 PlayTime {t0:F0}초 float 양자화가 가장 큰 구간 중심 {Coords(OrbitTestUtil.D(a.ExactCenterAt(t0)))}, {frames}프레임, 소행성 월드 이동 {travel:F0}m): " +
                       $"카메라 위치(해석 중심 대비) 첫 프레임에서의 이탈 최대 {maxCamDrift:E3}m, 프레임 간 변화 최대 {maxCamStep:E3}m / 평균 {sumCamStep / (frames - 1):E3}m{(mode == CameraMode.FirstPerson ? ", 눈 위치 정확값 대비 최대 " + maxCamAbs.ToString("E3") + "m / 평균 " + (sumCamAbs / frames).ToString("E3") + "m" : "")}, 카메라 회전 변화 최대 {maxRotation:E2}도, " +
                       $"정점(포탑 {verts.Length}개) 월드 위치 오차 최대 {worstWorld:E3}m, 카메라 공간 위치 오차 최대 {worstCamSpace:E3}m, 카메라 공간 정점의 프레임 간 흔들림 최대 {worstShimmer:E3}m / 평균 {sumShimmer / (frames - 1):E3}m (기준 {ThresholdMeters}m)");
        }

        // ── 중력 / 점프 / 낙하 ───────────────────────────────────

        [Test]
        public void TheGravity_PointsAtEachAsteroidCenter_WithTheConfiguredMagnitude()
        {
            world.SetSky(777.0);
            var rng = new System.Random(22);
            double worstAngle = 0.0, worstMagnitude = 0.0;
            foreach (Asteroid a in world.Gm.Asteroids)
            {
                for (int i = 0; i < 100; i++)
                {
                    Vector3 dir = SphereMath.RandomUnitVector(rng);
                    float altitude = 5f + (float)rng.NextDouble() * 120f;
                    Vector3 point = a.Center + dir * (a.Radius + altitude);
                    Vector3 g = a.GravityAt(point);
                    V3d toCenter = OrbitTestUtil.D(a.CenterD) - V3d.From(point);
                    worstAngle = Math.Max(worstAngle, OrbitTestUtil.AngleDeg(V3d.From(g), toCenter));
                    worstMagnitude = Math.Max(worstMagnitude, Math.Abs(g.magnitude - 22f));
                    Assert.AreSame(a, CelestialBody.Nearest(point), "가장 가까운 천체는 그 소행성");
                }
            }
            Assert.Less(worstAngle, 0.05, "중력 방향 = 그 소행성 중심 (도)");
            Assert.Less(worstMagnitude, 1e-3, "중력 크기 = 22");
            Metric.Log($"소행성 중력(소행성 5개 x 무작위 지점 100개, 고도 5~125m): 방향 오차 최대 {worstAngle:E2}도 (소행성 중심), 크기 오차 최대 {worstMagnitude:E2} m/s² (기대 22)");
        }

        [TestCase("L1")]
        [TestCase("H2")]
        public void TheJump_OnAnOrbitingAsteroid_HasTheSameHeightAndAirTimeAsOnThePlanet(string name)
        {
            Asteroid a = world.AsteroidNamed(name);
            world.SetSky(40.0);
            PlayerController p = LandOn(a, StartDirection);
            float height = world.Config.player.jumpHeight;
            float g = a.Gravity;
            Frame(a, p, Vector2.zero);
            Assert.IsTrue(p.IsGrounded);

            Frame(a, p, Vector2.zero, jump: true);
            Assert.IsFalse(p.IsGrounded);
            double apex = HeightAbove(a, p);
            int airSteps = 1;
            while (!p.IsGrounded && airSteps < 600)
            {
                Frame(a, p, Vector2.zero);
                apex = Math.Max(apex, HeightAbove(a, p));
                airSteps++;
            }
            double expectedAir = 2.0 * Math.Sqrt(2.0 * height / g);
            Assert.That(apex, Is.EqualTo(height).Within(0.15), "최고 높이");
            Assert.That(airSteps * Dt, Is.EqualTo(expectedAir).Within(0.08), "체공 시간");
            Assert.That(HeightAbove(a, p), Is.LessThan(0.02));
            Metric.Log($"소행성 {name} 점프(궤도 도는 중): 최고 높이 {apex:F3}m (설정 {height}m), 체공 {airSteps * Dt:F3}초 (기대 {expectedAir:F3}초; 행성 중력이 같은 22 m/s² 라 행성과 같다), 중력 {g} m/s²");
        }

        static double HeightAbove(Asteroid a, PlayerController p) => (V3d.From(p.transform.position) - OrbitTestUtil.D(a.CenterD)).Length - a.Radius;

        [TestCase("L3")]
        [TestCase("H1")]
        public void AFreeFall_OnAnOrbitingAsteroid_AcceleratesAtTwentyTwo(string name)
        {
            Asteroid a = world.AsteroidNamed(name);
            world.SetSky(900.0);
            PlayerController p = LandOn(a, StartDirection);
            const float height = 30f;
            Vector3 up = p.transform.up;
            p.transform.position = a.Center + up * (a.Radius + height);   // 텔레포트: 다음 Step 이 새 위치를 로컬 상태로 받아들인다

            double previousSpeed = 0.0;
            double worstAcceleration = 0.0, minAcceleration = double.MaxValue, maxAcceleration = 0.0;
            int steps = 0;
            double startHeight = HeightAbove(a, p);
            while (steps < 600)
            {
                Frame(a, p, Vector2.zero);
                steps++;
                if (p.IsGrounded) break;
                double speed = -Vector3.Dot(p.Velocity, p.Up);   // 아래로 빨라지는 속도 (양수)
                double acceleration = (speed - previousSpeed) / Dt;
                previousSpeed = speed;
                if (steps >= 2)
                {
                    minAcceleration = Math.Min(minAcceleration, acceleration);
                    maxAcceleration = Math.Max(maxAcceleration, acceleration);
                    worstAcceleration = Math.Max(worstAcceleration, Math.Abs(acceleration - 22.0));
                }
            }
            double expectedFall = Math.Sqrt(2.0 * startHeight / 22.0);
            Assert.IsTrue(p.IsGrounded, "소행성 지표에 착지");
            Assert.Less(worstAcceleration, 0.01, "낙하 가속도 22 m/s²");
            Assert.That(steps * Dt, Is.EqualTo(expectedFall).Within(0.05), "낙하 시간");
            Metric.Log($"소행성 {name} 자유 낙하(고도 {startHeight:F2}m, 궤도 도는 중): 가속도 {minAcceleration:F4} ~ {maxAcceleration:F4} m/s² (오차 최대 {worstAcceleration:E2}, 기대 22), 낙하 {steps * Dt:F3}초 (연속 해 {expectedFall:F3}초), 착지 고도 {HeightAbove(a, p):E2}m");
        }

        // ── 파편 낙하 / 수집 ─────────────────────────────────────

        [Test]
        public void Debris_NearAnAsteroidFallsToIt_LandsOnItAndFollowsItsOrbit_AndThePlayerThereCanCollectIt()
        {
            Asteroid a = world.AsteroidNamed("L1");
            world.SetSky(60.0);
            PlayerController p = LandOn(a, StartDirection);
            Vector3 up = p.transform.up;
            Vector3 right = p.transform.right;
            // 플레이어 옆 3m, 지표 위 40m 에서 격추된 파편: 가장 가까운 천체는 이 소행성
            Vector3 spawnDir = Quaternion.AngleAxis(3f / a.Radius * Mathf.Rad2Deg, Vector3.Cross(up, right).normalized) * up;
            Debris d = Debris.Spawn(a.Center + spawnDir * (a.Radius + 40f), 25);
            Assert.IsNotNull(d);
            Assert.AreSame(a, d.Body, "소행성 바로 옆에서 만들어진 파편의 천체는 그 소행성");

            int steps = 0;
            while (!d.Landed && steps < 2000)
            {
                world.Gm.AdvancePlayTime(Dt);
                a.UpdateOrbit();
                d.Fall(Dt);
                steps++;
            }
            double expected = Math.Sqrt(2.0 * (40.0 - world.Config.fx.debrisRestHeight) / 22.0);
            Assert.IsTrue(d.Landed);
            Assert.That(steps * Dt, Is.EqualTo(expected).Within(0.05), "소행성 중력(22)으로 떨어지는 시간");
            Assert.AreSame(a.transform, d.transform.parent, "착지하면 소행성의 자식");
            double fallHeight = (V3d.From(d.transform.position) - OrbitTestUtil.D(a.CenterD)).Length - a.Radius;
            Assert.That(fallHeight, Is.EqualTo(world.Config.fx.debrisRestHeight).Within(0.003));

            // 착지한 파편은 소행성과 함께 움직인다
            V3d rel0 = V3d.From(d.transform.position) - OrbitTestUtil.D(a.CenterD);
            for (int i = 0; i < 300; i++)
            {
                world.Gm.AdvancePlayTime(Dt);
                a.UpdateOrbit();
            }
            V3d rel1 = V3d.From(d.transform.position) - OrbitTestUtil.D(a.CenterD);
            Assert.Less((rel1 - rel0).Length, 0.003, "5초 뒤에도 소행성 중심에 대한 상대 위치가 같다");

            // 소행성 위의 플레이어가 줍는다
            PlayerInteractor interactor = p.GetComponent<PlayerInteractor>();
            Frame(a, p, Vector2.zero);
            int before = world.Gm.Wallet.Amount;
            ResourceCost beforeBalance = world.Gm.Wallet.Balance;
            int collected = interactor.CollectNearby();
            Assert.AreEqual(25, collected, "파편 수량");
            Assert.AreEqual(before + 25, world.Gm.Wallet.Amount);
            Assert.AreEqual(beforeBalance + new ResourceCost(0, 25), world.Gm.Wallet.Balance, "소행성 파편은 광석만 지급한다");
            Assert.AreEqual(25, world.Gm.Stats.ResourcesCollected);

            // 행성 위 파편은 그대로 행성 소속 (소행성이 있어도 행성 쪽 동작 불변)
            Debris onPlanet = Debris.Spawn(Planet.Center + TestWorld.Dir(200f, -10f) * (Planet.Radius + 50f), 5);
            Assert.AreSame(Planet, onPlanet.Body, "행성 위 파편은 행성의 파편");
            int planetSteps = 0;
            while (!onPlanet.Landed && planetSteps < 1000) { onPlanet.Fall(Dt); planetSteps++; }
            Assert.IsTrue(onPlanet.Landed);
            Assert.AreSame(Planet.transform, onPlanet.transform.parent);
            Metric.Log($"소행성 파편: 40m 위에서 {steps * Dt:F3}초 낙하(기대 {expected:F3}초, 중력 22), 착지 고도 {fallHeight:F4}m, 5초 뒤 소행성 중심 대비 위치 변화 {(rel1 - rel0).Length:E2}m, 소행성 위 플레이어가 줍기 {collected}, 행성 위 파편은 행성 소속 {planetSteps * Dt:F2}초 낙하");
        }

        // ── 건물이 소행성에 붙어 같이 움직임 ─────────────────────

        [Test]
        public void BuildingsOnTheAsteroid_MoveWithItsOrbit_AndTheirWiresFollow()
        {
            Asteroid a = world.AsteroidNamed("H2");
            world.SetSky(1000.0);
            Vector3 dirA = StartDirection;
            Vector3 dirB = Quaternion.AngleAxis(20f, Vector3.Cross(dirA, Vector3.up).normalized) * dirA;
            Building turret = world.SpawnBuilding(a, BuildingKind.Turret, dirA);
            Building extractor = world.SpawnBuilding(a, BuildingKind.Extractor, dirB);
            Assert.AreSame(a, turret.Body, "건물의 천체 = 소행성");
            Assert.AreSame(a.transform, turret.transform.parent);
            Assert.IsTrue(world.Gm.Power.Connect(extractor, turret));
            Assert.AreEqual(1, world.Gm.Wires.LineCount);
            LineRenderer wire = world.Gm.Wires.LineAt(0);
            Assert.AreSame(a.transform, wire.transform.parent, "같은 소행성 건물 사이의 전선은 그 소행성의 자식");

            V3d exactStartA = OrbitTestUtil.D(a.CenterD) + V3d.From(OrbitTestUtil.ToAsteroidLocal(a.transform, turret.transform, Vector3.zero));
            V3d exactStartB = OrbitTestUtil.D(a.CenterD) + V3d.From(OrbitTestUtil.ToAsteroidLocal(a.transform, extractor.transform, Vector3.zero));
            Vector3 localA = turret.transform.localPosition, localB = extractor.transform.localPosition;
            Quaternion localRotationA = turret.transform.localRotation;
            double worstA = 0.0, worstB = 0.0, worstTilt = 0.0, worstWire = 0.0;
            int frames = 1200; // 20초: 높은 궤도 소행성이 월드에서 약 628m 이동
            for (int f = 0; f < frames; f++)
            {
                world.StepSky(Dt);
                V3d center = OrbitTestUtil.D(a.CenterD);
                worstA = Math.Max(worstA, (V3d.From(turret.transform.position) - (center + (exactStartA - OrbitTestUtil.D(a.ExactCenterAt(1000.0))))).Length);
                worstB = Math.Max(worstB, (V3d.From(extractor.transform.position) - (center + (exactStartB - OrbitTestUtil.D(a.ExactCenterAt(1000.0))))).Length);
                V3d relA = V3d.From(turret.transform.position) - center;
                worstTilt = Math.Max(worstTilt, OrbitTestUtil.AngleDeg(V3d.From(turret.transform.up), relA));
                // 전선 끝점이 건물 전선 고정점을 따라간다
                Vector3 end0 = wire.transform.TransformPoint(wire.GetPosition(0));
                Vector3 end1 = wire.transform.TransformPoint(wire.GetPosition(wire.positionCount - 1));
                worstWire = Math.Max(worstWire, Math.Min(Vector3.Distance(end0, extractor.WireAnchorPosition) + Vector3.Distance(end1, turret.WireAnchorPosition),
                    Vector3.Distance(end0, turret.WireAnchorPosition) + Vector3.Distance(end1, extractor.WireAnchorPosition)));
            }
            double travel = (OrbitTestUtil.D(a.CenterD) - OrbitTestUtil.D(a.ExactCenterAt(1000.0))).Length;
            Assert.Greater(travel, 500.0);
            Assert.AreEqual(localA, turret.transform.localPosition, "건물의 로컬 좌표는 그대로 (자식이라 부모가 옮긴다)");
            Assert.AreEqual(localB, extractor.transform.localPosition);
            Assert.AreEqual(localRotationA, turret.transform.localRotation);
            Assert.Less(worstA, 0.003, "포탑 위치 = 소행성 중심(해석) + 처음 상대 위치");
            Assert.Less(worstB, 0.003, "추출기 위치");
            Assert.Less(worstTilt, 0.01, "건물의 위쪽이 계속 소행성 중심 반대쪽");
            Assert.Less(worstWire, 0.012, "전선 양 끝이 건물 전선 고정점을 따라간다 (두 끝점 합; 로컬 변환 · 월드 변환 · 고정점이 각각 float 한 칸 1mm)");
            Assert.AreEqual(1, world.Gm.Wires.LineCount, "소행성이 움직여도 전선을 다시 만들지 않는다");
            Metric.Log($"소행성 H2 위 건물(포탑 + 추출기 Lv3 + 전선) {frames}프레임(20초) 궤도 따라 이동: 소행성 월드 이동 {travel:F0}m, 건물 위치 오차 최대 {worstA:E2}m / {worstB:E2}m, 건물 위쪽 정렬 오차 최대 {worstTilt:E2}도, 전선 끝점 오차 최대 {worstWire:E2}m, 건물 로컬 좌표 변화 0");
        }
    }
}
