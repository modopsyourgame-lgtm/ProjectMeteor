using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>9차 3단계: 위성 궤도 · 바로 아래 점 · 지정 가능 범위 (순수 함수) + 설정 기본값.</summary>
    public sealed class Phase9SatelliteMathTests
    {
        const double Radius = 6000.0;
        static readonly Vector3 TiltedAxis = (Quaternion.AngleAxis(23.5f, Vector3.forward) * Vector3.up).normalized;

        static DVec3 At(SatelliteOrbitConfig o, double phase, double t, Vector3 axis)
            => SatelliteMath.RelativePosition(axis, Radius, o.altitude, o.inclinationDeg, o.ascendingNodeDeg, phase, o.periodSeconds, t);

        [Test]
        public void Defaults_AreTheSpecifiedSatellite_ThreeOrbitsAtFourKilometersWithAnEighteenPercentOffResonancePeriod()
        {
            var c = new SatelliteConfig();
            Assert.AreEqual(3, c.maxCount);
            Assert.AreEqual(1500f, c.footprintRadius);
            var ship = new SpaceshipConfig();
            Assert.AreEqual(ship.buildCost, c.buildCost, "비용 = 우주선 건조 비용");
            Assert.AreEqual(ship.buildWood, c.buildWood);
            Assert.AreEqual(3, c.orbits.Length);
            double rotationPeriod = 360.0 / new PlanetConfig().rotationSpeedDeg;
            Assert.AreEqual(450.0, rotationPeriod, 1e-3, "행성 자전 주기 450초 (0.8f 의 float 오차 허용)");
            foreach (SatelliteOrbitConfig o in c.orbits)
            {
                Assert.AreEqual(4000f, o.altitude);
                double ratio = o.periodSeconds / rotationPeriod;
                Assert.Greater(System.Math.Abs(ratio - System.Math.Round(ratio)), 0.1, "주기가 자전 주기의 정수배에 가깝지 않다: " + ratio);
                double inverse = rotationPeriod / o.periodSeconds;
                Assert.Greater(System.Math.Abs(inverse - System.Math.Round(inverse)), 0.1, "주기가 자전 주기의 약수에 가깝지 않다: " + inverse);
            }
            Assert.AreEqual(new[] { 80f, 55f, 30f }, new[] { c.orbits[0].inclinationDeg, c.orbits[1].inclinationDeg, c.orbits[2].inclinationDeg });
            Assert.AreEqual(new[] { 0f, 120f, 240f }, new[] { c.orbits[0].ascendingNodeDeg, c.orbits[1].ascendingNodeDeg, c.orbits[2].ascendingNodeDeg });
            Assert.AreEqual(new[] { 0f, 120f, 240f }, new[] { c.orbits[0].startAngleDeg, c.orbits[1].startAngleDeg, c.orbits[2].startAngleDeg });
        }

        [Test]
        public void TheOrbit_IsACircleAtAConstantAltitudeThatClosesAfterOnePeriod()
        {
            foreach (SatelliteOrbitConfig o in new SatelliteConfig().orbits)
                foreach (Vector3 axis in new[] { Vector3.up, TiltedAxis })
                    for (double t = 0; t < 5000; t += 137.3)
                    {
                        DVec3 p = At(o, 40, t, axis), later = At(o, 40, t + o.periodSeconds, axis);
                        Assert.AreEqual(Radius + o.altitude, p.Length, 1e-6, "고도 일정");
                        Assert.AreEqual(0.0, (later - p).Length, 1e-6, "한 주기 뒤 같은 자리");
                    }
        }

        [Test]
        public void TheHighestLatitudeReached_IsTheInclination()
        {
            foreach (SatelliteOrbitConfig o in new SatelliteConfig().orbits)
            {
                double best = 0;
                for (double t = 0; t < o.periodSeconds; t += 1.0)
                {
                    DVec3 p = At(o, 0, t, Vector3.up);
                    best = System.Math.Max(best, System.Math.Abs(System.Math.Asin(p.Y / p.Length)) * 180.0 / System.Math.PI);
                }
                Assert.AreEqual(System.Math.Min(o.inclinationDeg, 180f - o.inclinationDeg), best, 0.3, "경사 " + o.inclinationDeg);
            }
        }

        [Test]
        public void ThePositionIsAPureFunctionOfTime_SoSixtyFoursOfOneSecondEqualOneSixtyFourSecondStep()
        {
            SatelliteOrbitConfig o = new SatelliteConfig().orbits[1];
            double phase = SatelliteMath.PhaseForStartAngle(o.startAngleDeg, 12.5, o.periodSeconds);
            double t = 12.5;
            for (int i = 0; i < 64 * 60; i++) t += 1.0 / 60.0;
            DVec3 stepped = At(o, phase, t, TiltedAxis), direct = At(o, phase, 12.5 + 64.0, TiltedAxis);
            Assert.AreEqual(0.0, (stepped - direct).Length, 1e-6, "작은 걸음을 모은 시간과 한 번에 계산한 시간의 위치 차이(m)");
        }

        [TestCase(0.0, 0.0, 1260.0)]
        [TestCase(120.0, 1.0 / 60.0, 1260.0)]
        [TestCase(240.0, 987.654, 1260.0)]
        [TestCase(0.0, 1260.0 * 7 + 100.0, 1260.0)]
        [TestCase(300.0, 6000.0, 900.0)]
        public void PhaseForStartAngle_PutsTheSatelliteAtTheStartAngleAtTheLaunchMoment(double wanted, double launchTime, double period)
        {
            double phase = SatelliteMath.PhaseForStartAngle(wanted, launchTime, period);
            Assert.GreaterOrEqual(phase, 0.0); Assert.Less(phase, 360.0);
            double angle = OrbitMath.AngleDeg(phase, launchTime, period);
            double difference = System.Math.Abs(((angle - wanted) % 360.0 + 540.0) % 360.0 - 180.0);
            Assert.AreEqual(0.0, difference, 1e-9, "발사 순간 궤도 각도");
        }

        [Test]
        public void TheSubPoint_FollowsThePlanetSpin_AndIsTheRadialDirectionInTheBodyFrame()
        {
            var satellite = new DVec3(0, 10000, 0);
            Assert.IsTrue(SatelliteMath.TrySubPointLocal(satellite, new DVec3(0, 0, 0), Quaternion.identity, out Vector3 local));
            Assert.AreEqual(0f, (local - Vector3.up).magnitude, 1e-6f);
            // 행성이 z 축 둘레로 30도 돌면(월드에서 본 지표 점이 돌아간다) 같은 위성 아래의 '로컬' 방향은 거꾸로 30도 돈다
            var sat2 = new DVec3(10000, 0, 0);
            Quaternion spin = Quaternion.AngleAxis(30f, Vector3.forward);
            Assert.IsTrue(SatelliteMath.TrySubPointLocal(sat2, new DVec3(0, 0, 0), spin, out Vector3 spun));
            Assert.AreEqual(0f, (spun - Quaternion.AngleAxis(-30f, Vector3.forward) * Vector3.right).magnitude, 1e-6f);
            Assert.IsFalse(SatelliteMath.TrySubPointLocal(new DVec3(5, 5, 5), new DVec3(5, 5, 5), Quaternion.identity, out _), "중심과 겹치면 방향이 없다");
        }

        [Test]
        public void TheFootprint_IncludesItsBoundary_AndRejectsJustOutside()
        {
            Vector3 sub = Vector3.up;
            Vector3 Toward(double meters) // sub 에서 x 방향으로 지표를 따라 meters 만큼 간 점
            {
                double angle = meters / Radius;
                return new Vector3((float)System.Math.Sin(angle), (float)System.Math.Cos(angle), 0f);
            }
            Assert.IsTrue(SatelliteMath.InFootprint(sub, sub, Radius, 1500.0, out double zero)); Assert.AreEqual(0.0, zero, 1e-9);
            Assert.IsTrue(SatelliteMath.InFootprint(sub, Toward(1499.9), Radius, 1500.0, out double inside)); Assert.AreEqual(1499.9, inside, 0.01);
            Assert.IsTrue(SatelliteMath.InFootprint(sub, Toward(1500.0), Radius, 1500.0, out double edge), "경계 포함: " + edge.ToString("R"));
            Assert.AreEqual(1500.0, edge, 0.01);
            Assert.IsFalse(SatelliteMath.InFootprint(sub, Toward(1500.1), Radius, 1500.0, out double outside)); Assert.AreEqual(1500.1, outside, 0.01);
            Assert.IsFalse(SatelliteMath.InFootprint(sub, -sub, Radius, 1500.0, out _), "반대편");
            Assert.IsFalse(SatelliteMath.InFootprint(Vector3.zero, sub, Radius, 1500.0, out _), "방향이 없다");
            Assert.IsFalse(SatelliteMath.InFootprint(sub, new Vector3(float.NaN, 1, 0), Radius, 1500.0, out _), "유한하지 않다");
            Assert.IsFalse(SatelliteMath.InFootprint(sub, sub, 0.0, 1500.0, out _), "반지름 0");
        }

        [Test]
        public void TheGroundSeenFromTheDefaultViewCoversTheWholeFootprintRing()
        {
            var c = new SatelliteConfig();
            double extent = SatelliteMath.GroundHalfExtent(c.orbits[0].altitude, c.viewFovDegrees);
            Assert.AreEqual(1865.4, extent, 0.5, "고도 4000m · 시야각 50도의 지표 반경");
            Assert.Greater(extent, c.footprintRadius, "기본 시야에 반경 1500m 고리가 다 들어온다");
        }
    }
}
