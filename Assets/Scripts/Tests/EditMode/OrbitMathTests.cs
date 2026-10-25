using System;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 소행성 궤도 계산 (2차 7단계, 순수 함수 OrbitMath). 원 궤도 / 궤도 반지름 = 행성 반지름 + 고도 / 궤도 각도 = 위상 + 360 x 시간 / 주기 /
    /// 궤도면 기울기(법선과 자전축 사이 각도)와 승교점 / 같은 궤도 소행성의 위상 간격 / 설정 기본값(명세 값).
    /// 모든 계산은 double 이다 (실제 게임에서 float transform 에 쓰기 전까지 오차가 쌓이지 않는다).
    /// </summary>
    public class OrbitMathTests
    {
        const double PlanetRadius = 6000.0;

        /// <summary>실제 행성의 자전축: GameConfig.planet.axisTiltDeg(23.5도)만큼 기운 축 (Planet.Configure 와 같은 식)</summary>
        static Vector3 PlanetAxis => (Quaternion.AngleAxis(new PlanetConfig().axisTiltDeg, Vector3.forward) * Vector3.up).normalized;

        static AsteroidConfig Cfg => new AsteroidConfig();

        static DVec3 PositionOf(AsteroidConfig cfg, int orbit, double phaseDeg, double t, Vector3 axis)
        {
            AsteroidOrbitConfig o = cfg.orbits[orbit];
            return OrbitMath.Position(axis, OrbitMath.OrbitRadius(PlanetRadius, o.altitude), o.inclinationDeg, o.ascendingNodeDeg, phaseDeg, t, o.periodSeconds);
        }

        static double AngleDeg(DVec3 a, DVec3 b)
        {
            return Math.Atan2(DVec3.Cross(a, b).Length, DVec3.Dot(a, b)) * 180.0 / Math.PI;
        }

        /// <summary>위치 벡터 두 개로 구한 궤도 법선 (진행 방향의 오른손 법칙 축)</summary>
        static DVec3 NormalFrom(DVec3 first, DVec3 second) => DVec3.Cross(first, second).Normalized;

        // ── 반지름 / 각도 ────────────────────────────────────────

        [Test]
        public void TheOrbitRadius_IsThePlanetRadiusPlusTheAltitude_AndEveryPositionStaysOnThatCircle()
        {
            AsteroidConfig cfg = Cfg;
            Assert.AreEqual(8500.0, OrbitMath.OrbitRadius(PlanetRadius, cfg.orbits[0].altitude), "낮은 궤도: 6000 + 2500 = 8500m (소행성 중심이 지표 위 2500m)");
            Assert.AreEqual(12000.0, OrbitMath.OrbitRadius(PlanetRadius, cfg.orbits[1].altitude), "높은 궤도: 6000 + 6000 = 12000m (소행성 중심이 지표 위 6000m)");

            double worst = 0.0;
            for (int orbit = 0; orbit < 2; orbit++)
            {
                double radius = OrbitMath.OrbitRadius(PlanetRadius, cfg.orbits[orbit].altitude);
                for (int i = 0; i < 400; i++)
                {
                    double t = i * 37.3 + 0.123;
                    double phase = (i * 53) % 360;
                    double error = Math.Abs(PositionOf(cfg, orbit, phase, t, PlanetAxis).Length - radius);
                    worst = Math.Max(worst, error);
                }
            }
            Assert.Less(worst, 1e-8, "double 계산이라 원 궤도의 반지름 오차는 반올림 수준");
            Metric.Log($"궤도 반지름(순수 계산, double): 낮은 궤도 {OrbitMath.OrbitRadius(PlanetRadius, cfg.orbits[0].altitude)}m = 6000 + {cfg.orbits[0].altitude}, 높은 궤도 {OrbitMath.OrbitRadius(PlanetRadius, cfg.orbits[1].altitude)}m = 6000 + {cfg.orbits[1].altitude}, 위치 800개의 반지름 오차 최대 {worst:E3}m");
        }

        [Test]
        public void TheOrbitAngle_IsThePhasePlus360TimesTimeOverPeriod()
        {
            Assert.AreEqual(0.0, OrbitMath.AngleDeg(0.0, 0.0, 1200.0), 1e-12);
            Assert.AreEqual(90.0, OrbitMath.AngleDeg(0.0, 300.0, 1200.0), 1e-12, "주기의 1/4 = 90도");
            Assert.AreEqual(300.0, OrbitMath.AngleDeg(120.0, 600.0, 1200.0), 1e-12, "위상 120 + 반 바퀴 180");
            Assert.AreEqual(60.0, OrbitMath.AngleDeg(240.0, 600.0, 1200.0), 1e-12, "360 을 넘으면 되감긴다");
            Assert.AreEqual(0.0, OrbitMath.AngleDeg(0.0, 1200.0, 1200.0), 1e-12, "한 주기 뒤 = 처음 각도");
            Assert.AreEqual(180.0, OrbitMath.AngleDeg(180.0, 2400.0, 2400.0), 1e-12);
            Assert.AreEqual(45.0, OrbitMath.AngleDeg(0.0, 2400.0 * 3 + 300.0, 2400.0), 1e-9, "높은 궤도 주기 2400초: 3바퀴 + 300초 = 45도");

            // 오래 지난 시간(약 116일)에도 각도 오차가 없다: 주기 단위로 나머지만 쓰기 때문
            double t = 1e7 + 0.25;
            double expected = 360.0 * ((t % 1200.0) / 1200.0);
            Assert.AreEqual(expected, OrbitMath.AngleDeg(0.0, t, 1200.0), 1e-6);
            Assert.AreEqual(0.0, OrbitMath.AngleDeg(0.0, -1200.0, 1200.0), 1e-9, "음수 시간도 [0, 360) 안으로");
            Assert.AreEqual(270.0, OrbitMath.AngleDeg(0.0, -300.0, 1200.0), 1e-9);
            Metric.Log($"궤도 각도 = 위상 + 360 x 시간 / 주기: 시간 300초/주기 1200초 -> {OrbitMath.AngleDeg(0.0, 300.0, 1200.0)}도, 위상 120 + 600초 -> {OrbitMath.AngleDeg(120.0, 600.0, 1200.0)}도 (360 되감김), 1E7초 -> 오차 {Math.Abs(expected - OrbitMath.AngleDeg(0.0, t, 1200.0)):E3}도");
        }

        [Test]
        public void ThePosition_IsTheSameAfterOnePeriod_ForBothOrbits_AndAllPhases()
        {
            AsteroidConfig cfg = Cfg;
            double worst = 0.0;
            for (int orbit = 0; orbit < 2; orbit++)
            {
                double period = cfg.orbits[orbit].periodSeconds;
                for (int k = 0; k < 360; k += 30)
                {
                    for (int s = 0; s < 8; s++)
                    {
                        double t0 = s * 173.7 + 11.0;
                        DVec3 a = PositionOf(cfg, orbit, k, t0, PlanetAxis);
                        for (int laps = 1; laps <= 5; laps++)
                        {
                            DVec3 b = PositionOf(cfg, orbit, k, t0 + laps * period, PlanetAxis);
                            worst = Math.Max(worst, (a - b).Length);
                        }
                    }
                }
            }
            Assert.Less(worst, 1e-6, "한 주기(와 그 배수) 뒤 위치가 처음과 같다");
            Metric.Log($"궤도 주기 뒤 복귀(순수 계산, double): 낮은 궤도 1200초 · 높은 궤도 2400초의 1~5바퀴 뒤 위치 차이 최대 {worst:E3}m (위상 12개 x 시작 시각 8개)");
        }

        // ── 궤도면 ───────────────────────────────────────────────

        [TestCase(0, 25.0)]
        [TestCase(1, 65.0)]
        public void TheOrbitPlaneNormal_MakesTheConfiguredInclinationWithThePlanetAxis(int orbit, double expectedInclination)
        {
            AsteroidConfig cfg = Cfg;
            Vector3 axis = PlanetAxis;
            double worst = 0.0;
            // 서로 한참 떨어진 시각의 위치 벡터 쌍마다 법선을 구하고 자전축과의 각도를 잰다
            for (int i = 0; i < 20; i++)
            {
                DVec3 p1 = PositionOf(cfg, orbit, 0.0, i * 31.0, axis);
                DVec3 p2 = PositionOf(cfg, orbit, 0.0, i * 31.0 + cfg.orbits[orbit].periodSeconds * 0.2, axis); // 궤도 72도 뒤
                DVec3 normal = NormalFrom(p1, p2);
                double angle = AngleDeg(normal, DVec3.From(axis));
                worst = Math.Max(worst, Math.Abs(angle - expectedInclination));
            }
            Assert.Less(worst, 1e-9, "법선과 자전축 사이 각도 = 설정 기울기");
            Metric.Log($"궤도면 기울기 실측(위치 벡터 쌍 20개의 법선 -> 자전축과의 각도): 궤도 {orbit} 기대 {expectedInclination}도, 오차 최대 {worst:E3}도");
        }

        [Test]
        public void TheTwoOrbits_HaveDifferentInclinationsAndPlanes()
        {
            AsteroidConfig cfg = Cfg;
            Assert.AreNotEqual(cfg.orbits[0].inclinationDeg, cfg.orbits[1].inclinationDeg, "궤도면 기울기를 서로 다르게");
            Vector3 axis = PlanetAxis;
            DVec3 n0 = NormalFrom(PositionOf(cfg, 0, 0.0, 0.0, axis), PositionOf(cfg, 0, 0.0, 200.0, axis));
            DVec3 n1 = NormalFrom(PositionOf(cfg, 1, 0.0, 0.0, axis), PositionOf(cfg, 1, 0.0, 400.0, axis));
            double between = AngleDeg(n0, n1);
            Assert.Greater(between, 10.0, "두 궤도면은 서로 뚜렷하게 다른 면이다");
            Assert.AreEqual(25.0, AngleDeg(n0, DVec3.From(axis)), 1e-9);
            Assert.AreEqual(65.0, AngleDeg(n1, DVec3.From(axis)), 1e-9);
            Metric.Log($"두 궤도면: 기울기 {cfg.orbits[0].inclinationDeg}도 vs {cfg.orbits[1].inclinationDeg}도, 승교점 {cfg.orbits[0].ascendingNodeDeg}도 vs {cfg.orbits[1].ascendingNodeDeg}도, 두 법선 사이 각도 {between:F4}도");
        }

        [Test]
        public void TheInclination_HoldsForAnyAxisAnyNodeAndAnyInclination()
        {
            double worst = 0.0;
            var rng = new System.Random(7);
            for (int i = 0; i < 300; i++)
            {
                Vector3 axis = SphereMath.RandomUnitVector(rng);
                double inclination = rng.NextDouble() * 90.0;
                double node = rng.NextDouble() * 360.0;
                double radius = 8000.0 + rng.NextDouble() * 5000.0;
                DVec3 p1 = OrbitMath.Position(axis, radius, inclination, node, 10.0, 0.0, 1000.0);
                DVec3 p2 = OrbitMath.Position(axis, radius, inclination, node, 10.0, 130.0, 1000.0);
                worst = Math.Max(worst, Math.Abs(AngleDeg(NormalFrom(p1, p2), DVec3.From(axis)) - inclination));
                Assert.AreEqual(radius, p1.Length, 1e-7);
            }
            Assert.Less(worst, 1e-6);
            Metric.Log($"기울기 무작위 점검(축 300개 x 기울기 0~90도 x 승교점 0~360도): 법선-자전축 각도 오차 최대 {worst:E3}도");
        }

        [Test]
        public void TheAscendingNode_IsOnTheEquatorialPlane_AndTheAsteroidRisesThere()
        {
            Vector3 axis = PlanetAxis;
            DVec3 a = DVec3.From(axis).Normalized;
            AsteroidConfig cfg = Cfg;
            for (int orbit = 0; orbit < 2; orbit++)
            {
                AsteroidOrbitConfig o = cfg.orbits[orbit];
                double r = OrbitMath.OrbitRadius(PlanetRadius, o.altitude);
                DVec3 atNode = OrbitMath.Position(axis, r, o.inclinationDeg, o.ascendingNodeDeg, 0.0, 0.0, o.periodSeconds);
                DVec3 later = OrbitMath.Position(axis, r, o.inclinationDeg, o.ascendingNodeDeg, 0.0, 1.0, o.periodSeconds);
                Assert.AreEqual(0.0, DVec3.Dot(atNode, a), 1e-8, "위상 0 = 승교점: 적도면 위(자전축 성분 0)");
                Assert.Greater(DVec3.Dot(later, a), 0.0, "승교점에서 적도면을 아래에서 위로 가로지른다");
            }

            // 승교점 경도: 0도는 적도면의 기준 방향, 90도는 자전축 둘레로 90도 돈 방향
            DVec3 r0 = OrbitMath.ReferenceDirection(axis);
            OrbitMath.PlaneBasis(axis, 25.0, 0.0, out DVec3 node0, out _, out _);
            OrbitMath.PlaneBasis(axis, 65.0, 90.0, out DVec3 node90, out _, out _);
            Assert.AreEqual(1.0, DVec3.Dot(node0, r0), 1e-12);
            Assert.AreEqual(0.0, DVec3.Dot(node90, r0), 1e-12, "경도 90도 = 기준 방향에 수직");
            Assert.AreEqual(1.0, DVec3.Dot(node90, DVec3.Cross(a, r0)), 1e-12, "자전축 둘레로 +90도 (행성 자전과 같은 방향)");
            Assert.AreEqual(0.0, DVec3.Dot(r0, a), 1e-12, "기준 방향은 적도면 안");
            Assert.AreEqual(1.0, r0.Length, 1e-12);
        }

        [Test]
        public void TheNodeLongitude_RotatesTheWholePlaneAboutTheAxis()
        {
            Vector3 axis = PlanetAxis;
            DVec3 a = DVec3.From(axis).Normalized;
            OrbitMath.PlaneBasis(axis, 40.0, 10.0, out _, out _, out DVec3 n10);
            OrbitMath.PlaneBasis(axis, 40.0, 100.0, out _, out _, out DVec3 n100);
            // 같은 기울기에서 승교점 경도만 90도 다르면 법선도 자전축 둘레로 90도 돈 것이다 (자전축 성분은 같고 수평 성분이 90도 돌아 있다)
            Assert.AreEqual(DVec3.Dot(n10, a), DVec3.Dot(n100, a), 1e-12, "자전축 성분(= cos 기울기)은 같다");
            DVec3 h10 = n10 - a * DVec3.Dot(n10, a), h100 = n100 - a * DVec3.Dot(n100, a);
            Assert.AreEqual(90.0, AngleDeg(h10, h100), 1e-9);
            Assert.AreEqual(1.0, DVec3.Dot(DVec3.Cross(h10, h100).Normalized, a), 1e-9, "+90도 방향 (자전과 같은 방향)");
        }

        [Test]
        public void TheAsteroid_OrbitsInTheSameDirectionAsThePlanetSpin_AtConstantSpeed()
        {
            AsteroidConfig cfg = Cfg;
            Vector3 axis = PlanetAxis;
            DVec3 a = DVec3.From(axis).Normalized;
            for (int orbit = 0; orbit < 2; orbit++)
            {
                AsteroidOrbitConfig o = cfg.orbits[orbit];
                double r = OrbitMath.OrbitRadius(PlanetRadius, o.altitude);
                DVec3 p1 = PositionOf(cfg, orbit, 0.0, 100.0, axis), p2 = PositionOf(cfg, orbit, 0.0, 101.0, axis);
                DVec3 normal = NormalFrom(p1, p2);
                Assert.Greater(DVec3.Dot(normal, a), 0.0, "법선이 자전축 쪽 = 행성 자전과 같은 방향(순행)");
                Assert.AreEqual(Math.Cos(o.inclinationDeg * Math.PI / 180.0), DVec3.Dot(normal, a), 1e-9);

                double expected = OrbitMath.Speed(r, o.periodSeconds);
                double worst = 0.0;
                for (int i = 0; i < 50; i++)
                {
                    double t = i * 91.7;
                    double speed = (PositionOf(cfg, orbit, 0.0, t + 0.01, axis) - PositionOf(cfg, orbit, 0.0, t - 0.01, axis)).Length / 0.02;
                    worst = Math.Max(worst, Math.Abs(speed - expected));
                }
                Assert.Less(worst, 1e-4, "궤도 속력 = 2π r / 주기 (어느 시각에도 같다)");
                Metric.Log($"궤도 속력: 궤도 {orbit} 반지름 {r}m / 주기 {o.periodSeconds}초 -> {expected} m/s (수치 미분과 최대 차이 {worst:E3} m/s)");
            }
            double low = OrbitMath.Speed(8500.0, 1200.0), high = OrbitMath.Speed(12000.0, 2400.0);
            Assert.That(low, Is.InRange(31.0, 45.0));
            Assert.That(high, Is.InRange(31.0, 45.0), "운석 낙하 속도(20~45 m/s)와 비슷하다 -> 충돌 판정은 상대 운동이 필수");
        }

        // ── 같은 궤도의 소행성 / 설정 ────────────────────────────

        [Test]
        public void AsteroidsOnTheSameOrbit_AreSpacedByTheirPhaseDifference()
        {
            AsteroidConfig cfg = Cfg;
            Vector3 axis = PlanetAxis;
            double lowWorst = 0.0, highWorst = 0.0;
            for (int s = 0; s < 40; s++)
            {
                double t = s * 61.3;
                DVec3 l1 = PositionOf(cfg, 0, cfg.asteroids[0].phaseDeg, t, axis);
                DVec3 l2 = PositionOf(cfg, 0, cfg.asteroids[1].phaseDeg, t, axis);
                DVec3 l3 = PositionOf(cfg, 0, cfg.asteroids[2].phaseDeg, t, axis);
                lowWorst = Math.Max(lowWorst, Math.Max(Math.Abs(AngleDeg(l1, l2) - 120.0), Math.Max(Math.Abs(AngleDeg(l2, l3) - 120.0), Math.Abs(AngleDeg(l3, l1) - 120.0))));
                DVec3 h1 = PositionOf(cfg, 1, cfg.asteroids[3].phaseDeg, t, axis);
                DVec3 h2 = PositionOf(cfg, 1, cfg.asteroids[4].phaseDeg, t, axis);
                highWorst = Math.Max(highWorst, Math.Abs(AngleDeg(h1, h2) - 180.0));
            }
            Assert.Less(lowWorst, 1e-8, "낮은 궤도 3개: 위상 0 · 120 · 240 = 120도 간격");
            Assert.Less(highWorst, 1e-8, "높은 궤도 2개: 위상 0 · 180 = 반대편");
            Metric.Log($"같은 궤도 소행성 위상 간격(순수 계산, 시각 40개): 낮은 궤도 3개 120도 간격 오차 최대 {lowWorst:E3}도, 높은 궤도 2개 180도 오차 최대 {highWorst:E3}도");
        }

        [Test]
        public void TheDefaultAsteroidConfig_IsTheSpec()
        {
            AsteroidConfig cfg = Cfg;
            Assert.AreEqual(150f, cfg.radius, "소행성 반지름 150m (기존 행성 크기)");
            Assert.AreEqual(22f, cfg.surfaceGravity, "중력 22 m/s² (기존 행성(반지름 150) 설정을 그대로)");
            Assert.AreEqual(22f, new PlanetConfig().gravity, "행성과 같은 중력");
            Assert.AreEqual(2, cfg.orbits.Length, "궤도 2개");
            Assert.AreEqual(2500f, cfg.orbits[0].altitude, "낮은 궤도: 지표 위 2500m");
            Assert.AreEqual(1200f, cfg.orbits[0].periodSeconds, "낮은 궤도 주기 20분");
            Assert.AreEqual(6000f, cfg.orbits[1].altitude, "높은 궤도: 지표 위 6000m");
            Assert.AreEqual(2400f, cfg.orbits[1].periodSeconds, "높은 궤도 주기 40분");
            Assert.AreEqual(25f, cfg.orbits[0].inclinationDeg);
            Assert.AreEqual(65f, cfg.orbits[1].inclinationDeg);
            Assert.AreNotEqual(cfg.orbits[0].inclinationDeg, cfg.orbits[1].inclinationDeg, "기울기 서로 다르게");
            Assert.AreEqual(0f, cfg.orbits[0].ascendingNodeDeg);
            Assert.AreEqual(90f, cfg.orbits[1].ascendingNodeDeg);
            Assert.AreEqual(5, cfg.asteroids.Length, "소행성 총 5개");

            int low = 0, high = 0;
            foreach (AsteroidSlotConfig slot in cfg.asteroids)
            {
                Assert.That(slot.orbit, Is.InRange(0, cfg.orbits.Length - 1));
                if (slot.orbit == 0) low++;
                else high++;
            }
            Assert.AreEqual(3, low, "낮은 궤도 3개");
            Assert.AreEqual(2, high, "높은 궤도 2개");
            CollectionAssert.AreEqual(new[] { 0f, 120f, 240f, 0f, 180f }, Array.ConvertAll(cfg.asteroids, x => x.phaseDeg));
            CollectionAssert.AreEqual(new[] { 0, 0, 0, 1, 1 }, Array.ConvertAll(cfg.asteroids, x => x.orbit));
            Assert.AreEqual("L", cfg.orbits[0].label);
            Assert.AreEqual("H", cfg.orbits[1].label);
            Metric.Log($"소행성 설정 기본값: 반지름 {cfg.radius}m, 중력 {cfg.surfaceGravity} m/s², 궤도 {cfg.orbits.Length}개 (낮은: 고도 {cfg.orbits[0].altitude}m 주기 {cfg.orbits[0].periodSeconds}초 기울기 {cfg.orbits[0].inclinationDeg}도 승교점 {cfg.orbits[0].ascendingNodeDeg}도 / 높은: 고도 {cfg.orbits[1].altitude}m 주기 {cfg.orbits[1].periodSeconds}초 기울기 {cfg.orbits[1].inclinationDeg}도 승교점 {cfg.orbits[1].ascendingNodeDeg}도), 소행성 {cfg.asteroids.Length}개 (낮은 궤도 {low} + 높은 궤도 {high}), 메시 분할 {cfg.meshLongitudeSegments}x{cfg.meshLatitudeSegments}");
        }

        [Test]
        public void TheReferenceDirection_IsAlwaysOnTheEquatorialPlane_EvenForAnAxisAlongPlusX()
        {
            foreach (Vector3 axis in new[] { Vector3.up, Vector3.right, Vector3.forward, new Vector3(1f, 1f, 1f).normalized, PlanetAxis, Vector3.left })
            {
                DVec3 r = OrbitMath.ReferenceDirection(axis);
                Assert.AreEqual(1.0, r.Length, 1e-12);
                Assert.AreEqual(0.0, DVec3.Dot(r, DVec3.From(axis).Normalized), 1e-12, "축 " + axis);
            }
        }

        [Test]
        public void TheUpdateOrder_RunsTheAsteroidsAfterThePlanetAndBeforeTheMeteors()
        {
            // 소행성(-50)은 게임 시계(GameManager -200)가 PlayTime 을 올린 뒤, 행성(-100) 다음, 운석(0) 앞에서 움직여야 운석이 이번 프레임 위치의 소행성과 충돌 판정을 한다
            int manager = OrderOf(typeof(GameManager)), planet = OrderOf(typeof(Planet)), asteroid = OrderOf(typeof(Asteroid)), meteor = OrderOf(typeof(Meteor));
            Assert.AreEqual(-50, asteroid);
            Assert.Less(manager, asteroid, "PlayTime 이 먼저 올라간다");
            Assert.Less(planet, asteroid, "행성 자전 다음");
            Assert.Less(asteroid, meteor, "운석 이동 앞");
            Metric.Log($"Update 실행 순서(7단계): GameManager {manager} < Planet {planet} < Asteroid {asteroid} < Meteor {meteor}");
        }

        static int OrderOf(Type type)
        {
            var attribute = (DefaultExecutionOrder)Attribute.GetCustomAttribute(type, typeof(DefaultExecutionOrder));
            return attribute != null ? attribute.order : 0;
        }

        [Test]
        public void TheDVec3_DoesTheBasicVectorMath()
        {
            var a = new DVec3(1.0, 2.0, 3.0);
            var b = new DVec3(-4.0, 5.0, 0.5);
            Assert.AreEqual(1.0 * -4.0 + 2.0 * 5.0 + 3.0 * 0.5, DVec3.Dot(a, b), 1e-15);
            DVec3 c = DVec3.Cross(a, b);
            Assert.AreEqual(0.0, DVec3.Dot(c, a), 1e-12);
            Assert.AreEqual(0.0, DVec3.Dot(c, b), 1e-12);
            Assert.AreEqual(Math.Sqrt(14.0), a.Length, 1e-15);
            Assert.AreEqual(1.0, a.Normalized.Length, 1e-15);
            Assert.AreEqual(new Vector3(1f, 2f, 3f), a.ToVector3());
            Assert.AreEqual(5.0, (a - b).X, 1e-15);
            Assert.AreEqual(-1.0, (-a).X, 1e-15);
            Assert.AreEqual(0.0, DVec3.From(new Vector3(0f, 0f, 0f)).Length);
        }
    }
}
