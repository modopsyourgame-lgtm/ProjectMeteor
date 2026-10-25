using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 소행성 생성과 궤도 (2차 7단계): 게임 시작 때 5개(낮은 궤도 3 · 높은 궤도 2) / 이름 / 궤도 반지름과 고도 / 궤도 주기 실측(여러 dt, 실제 Update 루프) /
    /// 궤도면 기울기 실측 / 같은 궤도의 위상 간격 / 위치는 PlayTime 의 해석식(적분 없음) / PlayTime 이 멈추면 같이 멈춤.
    /// 소행성은 실제 transform 위치(float)에서 잰다.
    /// </summary>
    public class AsteroidOrbitPlayTests
    {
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

        static OrbitTestUtil.Samples NewSamples() => new OrbitTestUtil.Samples();

        // ── 생성 ─────────────────────────────────────────────────

        [Test]
        public void TheGameCreatesFiveAsteroids_ThreeOnTheLowOrbitAndTwoOnTheHighOne_WithTheirNames()
        {
            IReadOnlyList<Asteroid> list = world.Gm.Asteroids;
            Assert.AreEqual(5, list.Count, "소행성 총 5개");
            string[] names = { "소행성 L1", "소행성 L2", "소행성 L3", "소행성 H1", "소행성 H2" };
            for (int i = 0; i < 5; i++)
            {
                Assert.AreEqual(names[i], list[i].DisplayName, "표시 이름");
                Assert.AreEqual(names[i], list[i].BodyName);
                Assert.AreEqual(names[i], list[i].gameObject.name);
                Assert.AreEqual(i < 3 ? 0 : 1, list[i].OrbitIndex);
                Assert.AreEqual(150f, list[i].Radius, "소행성 반지름 150m");
                Assert.AreEqual(22f, list[i].Gravity, "소행성 표면 중력 22 m/s² (행성과 같다)");
                Assert.AreSame(list[i], world.AsteroidNamed(names[i]));
                Assert.AreEqual(Vector3.one, list[i].transform.localScale, "루트 스케일 1 (건물이 자식으로 세워진다)");
                Assert.AreSame(world.Gm.transform, list[i].transform.parent);
                Assert.IsInstanceOf<CelestialBody>(list[i], "행성과 같은 천체 구조");
            }
            Assert.AreEqual("행성", Planet.DisplayName, "행성의 표시 이름");
            Assert.AreEqual(Planet.BodyName, Planet.DisplayName);
            CollectionAssert.AreEqual(new[] { 0f, 120f, 240f, 0f, 180f }, list.Select(a => a.PhaseDeg).ToArray());
            Assert.AreEqual(5, Asteroid.Active.Count);
            Assert.AreEqual(6, CelestialBody.All.Count, "행성 + 소행성 5개");
            Assert.AreEqual(5, CelestialBody.All.Count(b => b is Asteroid));
            Assert.AreEqual(3, list.Count(a => a.OrbitIndex == 0));
            Assert.AreEqual(2, list.Count(a => a.OrbitIndex == 1));
            foreach (Asteroid a in list)
            {
                Assert.IsNotNull(a.GetComponentInChildren<MeshRenderer>(), "시각 구");
                var sphere = a.GetComponentInChildren<SphereCollider>();
                Assert.IsNotNull(sphere, "구 콜라이더");
                Assert.AreEqual(150f, sphere.radius);
            }
            Metric.Log($"소행성 생성: {list.Count}개 = {string.Join(", ", list.Select(a => a.DisplayName + "(궤도 " + a.OrbitIndex + ", 위상 " + a.PhaseDeg + ")"))}, 반지름 {list[0].Radius}m, 중력 {list[0].Gravity} m/s², 행성 표시 이름 '{Planet.DisplayName}', CelestialBody.All {CelestialBody.All.Count}개");
        }

        [Test]
        public void WithoutAsteroidsInTheTestWorld_NothingChanges_ForTheOldTests()
        {
            world.Dispose();
            world = TestWorld.Create();
            Assert.AreEqual(0, world.Gm.Asteroids.Count);
            Assert.AreEqual(0, Asteroid.Active.Count);
            Assert.AreEqual(1, CelestialBody.All.Count, "소행성 없는 세계는 행성 하나뿐 (1A~6단계 테스트의 전제)");

            world.Dispose();
            world = TestWorld.Create(c => c.asteroid.asteroids = new AsteroidSlotConfig[0], asteroids: true);
            Assert.AreEqual(0, world.Gm.Asteroids.Count, "설정의 소행성 목록을 비우면 하나도 만들지 않는다");
            world.Dispose();
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("orbit 7"));   // 궤도 번호가 범위 밖인 항목은 경고만 남기고 건너뛴다
            world = TestWorld.Create(c =>
            {
                c.asteroid.asteroids = new[] { new AsteroidSlotConfig { orbit = 1, phaseDeg = 90f }, new AsteroidSlotConfig { orbit = 7, phaseDeg = 0f } };
            }, asteroids: true);
            Assert.AreEqual(1, world.Gm.Asteroids.Count);
            Assert.AreEqual("소행성 H1", world.Gm.Asteroids[0].DisplayName);
            world.Dispose();
            world = TestWorld.Create(asteroids: true);
        }

        // ── 궤도 반지름 / 고도 ───────────────────────────────────

        [Test]
        public void TheOrbitRadiusAndAltitude_AreAsConfigured_AlongTheWholeOrbit()
        {
            double[] radius = { 8500.0, 12000.0 };
            double[] altitude = { 2500.0, 6000.0 };
            double worstRadius = 0.0, worstAltitude = 0.0, worstRadiusAnalytic = 0.0;
            foreach (Asteroid a in world.Gm.Asteroids)
            {
                int orbit = a.OrbitIndex;
                Assert.AreEqual(radius[orbit], a.OrbitRadius, 1e-9, "궤도 반지름 = 행성 반지름 + 고도");
                double period = a.Orbit.periodSeconds;
                for (int i = 0; i < 480; i++)
                {
                    world.SetSky(i * period / 480.0 + 0.37);
                    V3d rel = V3d.From(a.transform.position) - V3d.From(Planet.Center);
                    worstRadius = Math.Max(worstRadius, Math.Abs(rel.Length - radius[orbit]));
                    worstAltitude = Math.Max(worstAltitude, Math.Abs(rel.Length - Planet.Radius - altitude[orbit]));
                    worstRadiusAnalytic = Math.Max(worstRadiusAnalytic, Math.Abs((OrbitTestUtil.D(a.CenterD) - V3d.From(Planet.Center)).Length - radius[orbit]));
                }
            }
            Assert.Less(worstRadius, 0.003, "transform(float) 위치의 궤도 반지름 오차: float 한 칸(12000m 에서 약 1mm) 몇 개 이내");
            Assert.Less(worstAltitude, 0.003);
            Assert.Less(worstRadiusAnalytic, 1e-8, "해석 위치(double)의 오차는 반올림 수준");
            Metric.Log($"궤도 반지름/고도 실측(소행성 5개 x 궤도 한 바퀴 480지점): 낮은 궤도 반지름 8500m(지표 위 2500m) · 높은 궤도 12000m(지표 위 6000m), 반지름 오차 최대 {worstRadius:E3}m, 고도 오차 최대 {worstAltitude:E3}m (float transform), 해석 위치(double) 반지름 오차 최대 {worstRadiusAnalytic:E3}m");
        }

        // ── 궤도 주기 실측 ───────────────────────────────────────

        static IEnumerable<TestCaseData> PeriodCases()
        {
            foreach (float dt in new[] { 1f / 60f, 0.05f, 0.5f, 5f })
            {
                yield return new TestCaseData(0, "L1", 1200.0, dt).SetName($"LowOrbit_dt{dt:0.####}");
                yield return new TestCaseData(1, "H1", 2400.0, dt).SetName($"HighOrbit_dt{dt:0.####}");
            }
        }

        [TestCaseSource(nameof(PeriodCases))]
        public void TheOrbitPeriod_IsMeasuredFromTheSimulatedPositions_AndTheAsteroidComesBackToItsStart(int orbit, string name, double period, float dt)
        {
            Asteroid a = world.AsteroidNamed(name);
            world.SetSky(0.0);
            Vector3 start = a.transform.position;
            var samples = NewSamples();
            samples.Add(world.Gm.PlayTime, a.transform.position, Planet.Center);

            int steps = Mathf.RoundToInt((float)(period / dt));
            int lastWholeStep = steps;
            for (int i = 0; i < steps + 4; i++)  // 한 바퀴를 조금 넘겨서 360도 교차를 잡는다
            {
                world.Gm.AdvancePlayTime(dt);   // GameManager.Update 와 같은 순서로 이 소행성만 갱신한다 (프레임 수가 많아 5개를 다 돌리지 않는다)
                a.UpdateOrbit();
                samples.Add(world.Gm.PlayTime, a.transform.position, Planet.Center);
                if (i == steps - 1) lastWholeStep = samples.Times.Count - 1;
            }

            double measured = samples.Period(out V3d normal);
            double periodError = Math.Abs(measured - period);
            double timeAtLap = samples.Times[lastWholeStep];
            double returnError = (samples.Relative[lastWholeStep] - samples.Relative[0]).Length;
            double playTimeError = Math.Abs(timeAtLap - period);
            double inclination = OrbitTestUtil.AngleDeg(normal, V3d.From(Planet.Axis));

            Assert.Less(periodError, 0.01, "측정한 궤도 주기와 설정 주기의 차이 (초)");
            Assert.Less(returnError, 0.03, "한 주기(PlayTime) 진행 뒤 시작 위치로 돌아온 거리 오차 (m)");
            Assert.That(inclination, Is.EqualTo(a.Orbit.inclinationDeg).Within(0.01), "표본으로 구한 법선과 자전축 사이 각도 = 기울기");
            Metric.Log($"궤도 주기 실측 {name} (dt {dt:0.####}초, {steps}프레임): 측정 주기 {measured:F4}초 (설정 {period}초, 차이 {periodError:F4}초), PlayTime {timeAtLap:F5}초(= 설정 + {playTimeError:E2}초: float dt 누적) 에서 시작 위치까지 거리 오차 {returnError:F5}m, 표본으로 구한 궤도면 기울기 {inclination:F4}도 (설정 {a.Orbit.inclinationDeg}도)");
        }

        [Test]
        public void ThePositionIsExactlyAFunctionOfPlayTime_NoIntegration_NoDrift()
        {
            Asteroid a = world.AsteroidNamed("L1");
            Asteroid h = world.AsteroidNamed("H1");
            world.SetSky(1000.0);
            Vector3 l1000 = a.transform.position, h1000 = h.transform.position;
            // 어지럽게 앞뒤로 점프하고 다시 1000초로 돌아오면 비트까지 같은 위치다 (위치를 적분해 가면 오차가 쌓여 같을 수 없다)
            double[] detours = { 5.0, 1199.9, 250.0, 2399.0, 0.0, 777.7, 1000.0 };
            foreach (double t in detours) world.SetSky(t);
            Assert.AreEqual(l1000, a.transform.position, "L1: 같은 PlayTime 이면 같은 위치");
            Assert.AreEqual(h1000, h.transform.position, "H1");

            // 같은 PlayTime 에서 한 번 더 갱신해도 안 움직인다 (MoveTo 도 부르지 않는다)
            int moves = 0;
            a.Moved += _ => moves++;
            a.UpdateOrbit();
            a.UpdateOrbit();
            Assert.AreEqual(0, moves, "PlayTime 이 그대로면 Moved 도 없다");
            Assert.AreEqual(a.CenterD.X, a.PreviousCenterD.X, "직전 위치 = 지금 위치 (움직임 없음)");

            // 1/60초씩 60000번 가도 한 번에 점프한 위치와 같다 (PlayTime 누적 오차만큼만 다르다)
            world.SetSky(0.0);
            for (int i = 0; i < 60000; i++)
            {
                world.Gm.AdvancePlayTime(1f / 60f);
                a.UpdateOrbit();
            }
            double playTime = world.Gm.PlayTime;
            Vector3 stepped = a.transform.position;
            world.SetSky(playTime);
            double gap = (V3d.From(stepped) - V3d.From(a.transform.position)).Length;
            Assert.AreEqual(0.0, gap, 1e-6, "같은 PlayTime 의 위치는 어떻게 도달했든 같다");
            Metric.Log($"위치는 PlayTime 의 해석식: 앞뒤 점프 7번 뒤 1000초 위치가 비트까지 같음(L1 {l1000}, H1 {h1000}), 같은 PlayTime 재갱신 Moved {moves}회, 1/60초 x 60000프레임(PlayTime {playTime:F5}초)과 한 번에 점프한 위치 차이 {gap:E2}m");
        }

        [Test]
        public void TheOrbitPlaneInclination_IsMeasuredFromTheAsteroidPositions_AndTheTwoOrbitsDiffer()
        {
            var normals = new Dictionary<string, V3d>();
            var inclinations = new Dictionary<string, double>();
            foreach (Asteroid a in world.Gm.Asteroids)
            {
                // 한 바퀴 위치 표본 24개 중 서로 먼 쌍(1/4 주기 차이) 24개의 법선 평균 대신 모든 쌍이 같은 법선을 주는지도 본다
                var ring = new List<V3d>();
                double period = a.Orbit.periodSeconds;
                for (int i = 0; i < 24; i++)
                {
                    world.SetSky(i * period / 24.0);
                    ring.Add(V3d.From(a.transform.position) - V3d.From(Planet.Center));
                }
                V3d first = V3d.Cross(ring[0], ring[6]).Normalized;
                double worstSpread = 0.0;
                for (int i = 0; i < 24; i++)
                {
                    V3d n = V3d.Cross(ring[i], ring[(i + 6) % 24]).Normalized;
                    worstSpread = Math.Max(worstSpread, OrbitTestUtil.AngleDeg(first, n));
                }
                double inclination = OrbitTestUtil.AngleDeg(first, V3d.From(Planet.Axis));
                normals[a.DisplayName] = first;
                inclinations[a.DisplayName] = inclination;
                Assert.Less(worstSpread, 0.01, a.DisplayName + ": 한 궤도의 모든 위치 쌍이 같은 평면 (법선 퍼짐, 도)");
                Assert.That(inclination, Is.EqualTo(a.Orbit.inclinationDeg).Within(0.01), a.DisplayName + ": 궤도 법선과 행성 자전축 사이 각도");
            }
            double lowToHigh = OrbitTestUtil.AngleDeg(normals["소행성 L1"], normals["소행성 H1"]);
            Assert.AreNotEqual(Math.Round(inclinations["소행성 L1"], 1), Math.Round(inclinations["소행성 H1"], 1), "두 궤도의 기울기가 다르다");
            Assert.Greater(lowToHigh, 10.0, "두 궤도면은 서로 다른 평면");
            // 같은 궤도의 소행성은 같은 평면
            Assert.Less(OrbitTestUtil.AngleDeg(normals["소행성 L1"], normals["소행성 L2"]), 0.01);
            Assert.Less(OrbitTestUtil.AngleDeg(normals["소행성 L1"], normals["소행성 L3"]), 0.01);
            Assert.Less(OrbitTestUtil.AngleDeg(normals["소행성 H1"], normals["소행성 H2"]), 0.01);
            Metric.Log($"궤도면 기울기 실측(소행성 transform 위치 24개의 법선 -> 행성 자전축과의 각도): {string.Join(", ", inclinations.Select(kv => kv.Key + " " + kv.Value.ToString("F4") + "도"))} (설정 낮은 {world.Config.asteroid.orbits[0].inclinationDeg}도 / 높은 {world.Config.asteroid.orbits[1].inclinationDeg}도), 두 궤도면 법선 사이 각도 {lowToHigh:F4}도");
        }

        [Test]
        public void AsteroidsOnTheSameOrbit_KeepTheirPhaseSpacing_WhileTheyOrbit()
        {
            double worstLow = 0.0, worstHigh = 0.0;
            Asteroid l1 = world.AsteroidNamed("L1"), l2 = world.AsteroidNamed("L2"), l3 = world.AsteroidNamed("L3");
            Asteroid h1 = world.AsteroidNamed("H1"), h2 = world.AsteroidNamed("H2");
            for (int s = 0; s < 60; s++)
            {
                world.SetSky(s * 97.31);
                V3d p1 = V3d.From(l1.transform.position), p2 = V3d.From(l2.transform.position), p3 = V3d.From(l3.transform.position);
                worstLow = Math.Max(worstLow, Math.Max(Math.Abs(OrbitTestUtil.AngleDeg(p1, p2) - 120.0), Math.Max(Math.Abs(OrbitTestUtil.AngleDeg(p2, p3) - 120.0), Math.Abs(OrbitTestUtil.AngleDeg(p3, p1) - 120.0))));
                worstHigh = Math.Max(worstHigh, Math.Abs(OrbitTestUtil.AngleDeg(V3d.From(h1.transform.position), V3d.From(h2.transform.position)) - 180.0));
            }
            Assert.Less(worstLow, 0.001, "낮은 궤도 3개는 계속 120도 간격");
            Assert.Less(worstHigh, 0.001, "높은 궤도 2개는 계속 반대편(180도)");
            Metric.Log($"같은 궤도 소행성 위상 간격(소행성 transform 위치, PlayTime 60개 시각): 낮은 궤도 L1-L2-L3 120도 간격 오차 최대 {worstLow:E3}도, 높은 궤도 H1-H2 180도 오차 최대 {worstHigh:E3}도");
        }

        [Test]
        public void TheAsteroidsMoveAtTheOrbitSpeed_ThirtyOneToFortyFiveMetersPerSecond()
        {
            Asteroid l = world.AsteroidNamed("L1"), h = world.AsteroidNamed("H1");
            world.SetSky(100.0);
            Vector3 l0 = l.transform.position, h0 = h.transform.position;
            world.StepSky(1f);
            double lowSpeed = (V3d.From(l.transform.position) - V3d.From(l0)).Length;
            double highSpeed = (V3d.From(h.transform.position) - V3d.From(h0)).Length;
            Assert.That(lowSpeed, Is.EqualTo(44.5058).Within(0.01), "낮은 궤도: 2π x 8500 / 1200");
            Assert.That(highSpeed, Is.EqualTo(31.4159).Within(0.01), "높은 궤도: 2π x 12000 / 2400");
            Metric.Log($"소행성 이동 속도(1초 이동): 낮은 궤도 {lowSpeed:F4} m/s (기대 {2 * Math.PI * 8500 / 1200:F4}), 높은 궤도 {highSpeed:F4} m/s (기대 {2 * Math.PI * 12000 / 2400:F4}) - 운석 낙하 속도 20~45 m/s 와 비슷하다");
        }

        [TestCase("L1")]
        [TestCase("H1")]
        public void TheMovedDelta_OfAnAsteroid_MatchesTheAnalyticTranslation_AtTwelveThousandMeters(string name)
        {
            // 1A 단계의 미해결 질문: MoveTo 의 이동 성분 dp = 새 위치 - 회전 x 이전 위치 는 큰 좌표끼리의 뺄셈이라 원점에서 멀수록 float 오차가 커지는가?
            // 소행성(원점에서 8500~12000m)의 Moved 델타 이동 성분을 해석 이동량(double)과 비교한다. (이 델타는 외부에서 옮겨진 플레이어를 따라가게 할 때만 쓰이고, 플레이어/파편의 평소 추종은 로컬 좌표 재계산이라 델타를 쓰지 않는다)
            Asteroid a = world.AsteroidNamed(name);
            world.SetSky(333.0);
            double worstTranslation = 0.0, worstRotation = 0.0, travelled = 0.0;
            int events = 0;
            a.Moved += delta =>
            {
                events++;
                var translation = new V3d(delta.m03, delta.m13, delta.m23);
                V3d expected = OrbitTestUtil.D(a.CenterD) - OrbitTestUtil.D(a.PreviousCenterD);
                worstTranslation = Math.Max(worstTranslation, (translation - expected).Length);
                worstRotation = Math.Max(worstRotation, Quaternion.Angle(Quaternion.identity, delta.rotation));
                travelled += expected.Length;
            };
            for (int i = 0; i < 600; i++) world.StepSky(1f / 60f);
            Assert.AreEqual(600, events, "프레임마다 한 번씩 Moved 가 온다");
            Assert.Less(worstTranslation, 0.003, "델타 이동 성분의 오차 (float 한 칸 몇 개 이내)");
            Assert.Less(worstRotation, 1e-3, "소행성은 자전하지 않으므로 델타 회전은 항등");
            Metric.Log($"소행성 {name} Moved 델타(원점에서 {OrbitTestUtil.D(a.CenterD).Length:F0}m, 600프레임, 합계 이동 {travelled:F1}m): 이동 성분 오차 최대 {worstTranslation:E3}m (해석 이동량 대비), 회전 오차 최대 {worstRotation:E2}도");
        }

        [Test]
        public void TheOrbitUpdate_OfFiveAsteroids_CostsLittlePerFrame()
        {
            // 프레임마다 소행성 5개가 해석식으로 위치를 구해 MoveTo(+ Physics.SyncTransforms) 한다: CPU 비용
            world.SetSky(10.0);
            for (int i = 0; i < 200; i++) world.StepSky(1f / 60f);
            const int frames = 3000;
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < frames; i++) world.StepSky(1f / 60f);
            sw.Stop();
            double perFrame = sw.Elapsed.TotalMilliseconds / frames;
            Assert.Less(perFrame, 1.0, "소행성 5개 갱신이 프레임당 1ms 를 넘으면 안 된다");
            Metric.Log($"소행성 궤도 갱신 비용(PlayMode, 소행성 5개 UpdateOrbit = 해석식 + MoveTo + SyncTransforms, {frames}프레임 평균): {perFrame:F4}ms/프레임 (소행성 하나당 {perFrame / 5.0 * 1000.0:F2}us)");
        }

        // ── 게임 오버 / 일시 정지 ────────────────────────────────

        [Test]
        public void WhenPlayTimeStops_TheAsteroidsStopWithIt()
        {
            world.SetSky(300.0);
            world.StepSky(1f);
            Vector3[] frozen = world.Gm.Asteroids.Select(a => a.transform.position).ToArray();
            double playTime = world.Gm.PlayTime;
            Assert.AreEqual(301.0, playTime, 1e-9);
            int moves = 0;
            foreach (Asteroid a in world.Gm.Asteroids) a.Moved += _ => moves++;

            Planet.SetLife(0f);   // 행성이 죽으면 게임 오버: PlayTime 이 멈춘다
            Assert.AreEqual(GameState.GameOver, world.Gm.State);
            for (int i = 0; i < 120; i++) world.StepSky(0.5f);

            Assert.AreEqual(playTime, world.Gm.PlayTime, "게임 오버 뒤 PlayTime 이 흐르지 않는다");
            for (int i = 0; i < 5; i++) Assert.AreEqual(frozen[i], world.Gm.Asteroids[i].transform.position, "소행성 " + i + " 정지");
            Assert.AreEqual(0, moves, "움직이지 않으니 Moved 도 없다");
            Metric.Log($"PlayTime 이 멈추면 소행성도 멈춘다: 게임 오버 뒤 StepSky(0.5초) 120번 -> PlayTime {world.Gm.PlayTime}초 그대로, 소행성 5개 위치 변화 0, Moved {moves}회");
        }

        // ── 실제 Update 루프 ─────────────────────────────────────

        [UnityTest]
        public IEnumerator RealUpdateLoop_TheAsteroidsFollowTheGameClock_InTheSameFrame_AndTheOrbitsClose()
        {
            // 실제 Unity 루프(Update 순서: GameManager -200 < Asteroid -50): 프레임이 끝났을 때 소행성의 transform 이 '그 프레임의 PlayTime' 의 해석 위치와 같아야 한다
            // (순서가 거꾸로면 한 프레임 전 위치라 44.5 m/s x 프레임 길이만큼 어긋난다). 프레임 길이는 captureDeltaTime 으로 0.5초에 고정해
            // 2400초(= 낮은 궤도 2바퀴 + 높은 궤도 1바퀴)를 4800프레임에 돈다.
            var probe = new GameObject("AsteroidFrameProbe").AddComponent<AsteroidFrameProbe>();
            world.Track(probe.gameObject);
            probe.Gm = world.Gm;
            world.Gm.SetPlayTime(0.0);
            Time.captureDeltaTime = 0.5f;
            var sw = Stopwatch.StartNew();
            int guard = 0;
            while (world.Gm.PlayTime < 2401.0 && guard++ < 6000) yield return null;
            sw.Stop();
            Time.captureDeltaTime = 0f;

            List<AsteroidFrameProbe.Frame> frames = probe.Frames;
            frames.RemoveAt(0);   // 첫 기록은 SetPlayTime 을 부른 프레임의 LateUpdate 라서 소행성 Update 가 아직 새 PlayTime 으로 돌기 전이다 (테스트 코루틴이 Update 뒤에 PlayTime 을 바꿨다)
            Assert.Greater(frames.Count, 4000, "프레임이 충분히 돌았다");
            double worstStale = 0.0;
            foreach (AsteroidFrameProbe.Frame f in frames)
            {
                for (int i = 0; i < 5; i++)
                {
                    DVec3 exact = world.Gm.Asteroids[i].ExactCenterAt(f.PlayTime);
                    worstStale = Math.Max(worstStale, (V3d.From(f.Positions[i]) - OrbitTestUtil.D(exact)).Length);
                }
            }
            Assert.Less(worstStale, 0.003, "프레임 끝의 소행성 transform = 그 프레임 PlayTime 의 해석 위치 (float 한 칸 이내)");

            // 한 바퀴 돌아오는 거리 오차와 주기 실측 (실제 루프의 PlayTime/위치 표본)
            string report = "";
            foreach (string name in new[] { "L1", "L2", "L3", "H1", "H2" })
            {
                int index = world.Gm.Asteroids.ToList().IndexOf(world.AsteroidNamed(name));
                var samples = NewSamples();
                foreach (AsteroidFrameProbe.Frame f in frames) samples.Add(f.PlayTime, f.Positions[index], Planet.Center);
                double period = world.AsteroidNamed(name).Orbit.periodSeconds;
                double measured = samples.Period(out _);
                Assert.That(measured, Is.EqualTo(period).Within(0.05), name + ": 실제 루프에서 잰 주기");
                // PlayTime 이 주기의 정수배에 가장 가까운 프레임의 위치와 첫 프레임 위치의 차이
                double returnError = double.MaxValue;
                for (int lap = 1; lap * period <= 2400.0 + 1e-6; lap++)
                {
                    for (int k = 1; k < frames.Count; k++)
                    {
                        if (Math.Abs(frames[k].PlayTime - frames[0].PlayTime - lap * period) > 1e-6) continue;
                        returnError = Math.Min(returnError, (V3d.From(frames[k].Positions[index]) - V3d.From(frames[0].Positions[index])).Length);
                        Assert.Less((V3d.From(frames[k].Positions[index]) - V3d.From(frames[0].Positions[index])).Length, 0.02, name + ": " + lap + "바퀴 뒤 시작 위치");
                    }
                }
                report += $"{name} 주기 {measured:F4}초(설정 {period}) 복귀 거리 오차 {returnError:E2}m / ";
            }
            Metric.Log($"궤도 주기 실측 - 실제 Update 루프(captureDeltaTime 0.5초, {frames.Count}프레임, PlayTime 0 -> {world.Gm.PlayTime:F1}초, 실제 걸린 시간 {sw.Elapsed.TotalSeconds:F1}초): 프레임 끝의 소행성 위치 대 그 프레임 PlayTime 해석 위치 최대 차이 {worstStale:E3}m (순서 정상) / {report}");
        }

        [UnityTest]
        public IEnumerator RealUpdateLoop_WithAnOrdinaryFrameRate_TheOrbitDoesNotLagTheClock()
        {
            // 보통 프레임(60fps 제한)에서도 같은 단정: 높은 궤도 소행성의 프레임 간 이동량이 속도 x 프레임 길이와 같다 (한 프레임 뒤처지면 이동량은 같지만 위치가 어긋난다)
            world.LimitFrameRate(60);
            var probe = new GameObject("AsteroidFrameProbe").AddComponent<AsteroidFrameProbe>();
            world.Track(probe.gameObject);
            probe.Gm = world.Gm;
            world.Gm.SetPlayTime(2398.0);   // 높은 궤도 2400초 경계를 실제 루프로 가로지른다
            double startTime = world.Gm.PlayTime;
            int guard = 0;
            while (world.Gm.PlayTime < 2402.0 && guard++ < 2000) yield return null;

            probe.Frames.RemoveAt(0);   // 첫 기록은 SetPlayTime 을 부른 프레임이라 소행성 Update 가 아직 새 PlayTime 으로 돌기 전이다
            double worst = 0.0;
            int crossing = -1;
            for (int k = 0; k < probe.Frames.Count; k++)
            {
                AsteroidFrameProbe.Frame f = probe.Frames[k];
                for (int i = 0; i < 5; i++)
                {
                    DVec3 exact = world.Gm.Asteroids[i].ExactCenterAt(f.PlayTime);
                    worst = Math.Max(worst, (V3d.From(f.Positions[i]) - OrbitTestUtil.D(exact)).Length);
                }
                if (crossing < 0 && f.PlayTime >= 2400.0) crossing = k;
            }
            Assert.Greater(crossing, 1, "2400초를 가로질렀다");
            Assert.Less(worst, 0.003);
            // 높은 궤도 소행성 H1 은 2400초 경계 앞뒤에서 처음 위치(PlayTime 0)를 지난다
            Asteroid h1 = world.AsteroidNamed("H1");
            Vector3 zero = h1.ExactCenterAt(0.0).ToVector3();
            double nearest = probe.Frames.Min(f => (V3d.From(f.Positions[3]) - V3d.From(zero)).Length);
            double speed = 2 * Math.PI * 12000 / 2400;
            Assert.Less(nearest, speed * 0.05 + 0.01, "경계 앞뒤 프레임(길이 약 1/60초) 중 하나는 시작 위치에서 속도 x 프레임 길이 이내");
            Metric.Log($"실제 Update 루프(60fps 제한, {probe.Frames.Count}프레임, PlayTime {startTime:F1} -> {world.Gm.PlayTime:F2}초): 프레임 끝 소행성 위치와 그 PlayTime 해석 위치 최대 차이 {worst:E3}m, H1 이 2400초 경계 앞뒤에서 시작 위치에 가장 가까운 거리 {nearest:F3}m (프레임당 이동 {speed / 60:F3}m)");
        }
    }
}
