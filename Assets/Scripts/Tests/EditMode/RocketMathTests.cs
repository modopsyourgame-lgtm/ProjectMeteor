using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 로켓 경로 계산 (2차 8단계, 순수 함수 RocketMath / RocketRules). 실제 게임 코드가 쓰는 입력(행성 중심 · 두 천체의 지금 위치 · 두 지점의 위쪽 방향)을
    /// 테스트가 독립적으로 만든다: 소행성 위치는 OrbitMath(7단계 해석식), 행성 위 지점은 자전 회전으로.
    /// 검증: 경로 끝점 정확도(출발 프레임 = 출발 지점, 마지막 프레임 = 움직이는 도착 지점) / 구간 경계 연속 / 프레임 간 최대 점프 / 경로가 행성 안으로 들어가지 않음(반대편 포함) /
    /// 구간 비율 15-70-15 / 반대편 slerp 의 안정 축 / 반대편 부근에서 경로가 튀지 않음 / 착륙 지점 옆 위치 / 목적지 목록 규칙.
    /// </summary>
    public class RocketMathTests
    {
        const double PlanetRadius = 6000.0;
        const double Dt = 1.0 / 60.0;

        static Vector3 Axis => (Quaternion.AngleAxis(new PlanetConfig().axisTiltDeg, Vector3.forward) * Vector3.up).normalized;
        static readonly AsteroidConfig Ast = new AsteroidConfig();
        static readonly RocketConfig Cfg = new RocketConfig();
        static readonly float SpinDegPerSecond = new PlanetConfig().rotationSpeedDeg;

        sealed class SimBody
        {
            public string Name;
            public bool IsPlanet;
            public int Orbit;
            public double Phase;
            public double Radius;
        }

        static readonly SimBody[] Bodies =
        {
            new SimBody { Name = "행성", IsPlanet = true, Radius = PlanetRadius },
            new SimBody { Name = "L1", Orbit = 0, Phase = 0.0, Radius = 150.0 },
            new SimBody { Name = "L2", Orbit = 0, Phase = 120.0, Radius = 150.0 },
            new SimBody { Name = "L3", Orbit = 0, Phase = 240.0, Radius = 150.0 },
            new SimBody { Name = "H1", Orbit = 1, Phase = 0.0, Radius = 150.0 },
            new SimBody { Name = "H2", Orbit = 1, Phase = 180.0, Radius = 150.0 },
        };

        static readonly Vector3[] Dirs =
        {
            new Vector3(0f, 1f, 0f), new Vector3(1f, 0f, 0f), new Vector3(0f, 0f, 1f), new Vector3(-1f, 0f, 0f),
            new Vector3(0f, 0f, -1f), new Vector3(0f, -1f, 0f), new Vector3(0.3f, 0.8f, -0.5f).normalized, new Vector3(-0.6f, -0.2f, 0.77f).normalized,
        };

        static DVec3 CenterAt(SimBody b, double t)
        {
            if (b.IsPlanet) return new DVec3(0.0, 0.0, 0.0);
            AsteroidOrbitConfig o = Ast.orbits[b.Orbit];
            return OrbitMath.Position(Axis, OrbitMath.OrbitRadius(PlanetRadius, o.altitude), o.inclinationDeg, o.ascendingNodeDeg, b.Phase, t, o.periodSeconds);
        }

        /// <summary>그 천체 로컬 방향의 t 시각 월드 방향: 행성은 자전 회전(축 둘레 0.8도/초), 소행성은 회전 없음(로컬 = 월드)</summary>
        static DVec3 UpAt(SimBody b, Vector3 local, double t)
        {
            Quaternion q = b.IsPlanet ? SphereMath.SpinRotation(Axis, SpinDegPerSecond * t) : Quaternion.identity;
            Vector3 w = q * local.normalized;
            return new DVec3(w.x, w.y, w.z).Normalized;
        }

        static DVec3 PointAt(SimBody b, Vector3 local, double t) => CenterAt(b, t) + UpAt(b, local, t) * b.Radius;

        static RocketRoute RouteAt(SimBody from, Vector3 fromLocal, SimBody to, Vector3 toLocal, double t, double detourStartDeg = -1.0)
        {
            return new RocketRoute(new DVec3(0.0, 0.0, 0.0), DVec3.From(Axis), PointAt(from, fromLocal, t), UpAt(from, fromLocal, t), PointAt(to, toLocal, t), UpAt(to, toLocal, t),
                Cfg.takeoffFraction, Cfg.landingFraction, Cfg.takeoffAltitude, Cfg.landingAltitude, detourStartDeg < 0.0 ? Cfg.antipodalDetourStartDeg : detourStartDeg);
        }

        static double Distance(DVec3 a, DVec3 b) => (a - b).Length;

        // ── 비행 표본 (모든 천체 쌍 · 방향 · 발사 시각) ───────────────

        sealed class FlightRecord
        {
            public string Name;
            public double StartError, EndError, FrozenEndError, Displacement, MinCenterDistance, MaxStep, MaxStepRatio, MaxSpeed, BoundaryGap;
        }

        static List<FlightRecord> survey;

        /// <summary>
        /// 경로 위치 P(tau): 발사 후 tau 초 시점. 발사 시각 t0 + tau 의 두 천체 위치로 경로 입력을 다시 만들고 진행도 u = tau / 비행 시간 에서 잰다
        /// (게임이 매 프레임 하는 것과 같다).
        /// </summary>
        static DVec3 PositionAfter(SimBody from, Vector3 fl, SimBody to, Vector3 tl, double t0, double tau, double duration)
        {
            double u = Math.Max(0.0, Math.Min(1.0, tau / duration));
            return RocketMath.PositionAt(RouteAt(from, fl, to, tl, t0 + tau), u);
        }

        static FlightRecord Fly(SimBody from, Vector3 fl, SimBody to, Vector3 tl, double t0, double duration = 20.0)
        {
            int frames = (int)Math.Round(duration / Dt);
            var rec = new FlightRecord { Name = from.Name + " -> " + to.Name, MinCenterDistance = double.MaxValue };

            DVec3 launchPoint = PointAt(from, fl, t0);
            DVec3 arrivalPoint = PointAt(to, tl, t0 + duration);           // 도착 천체가 비행 중 움직인 뒤의 도착 지점 (독립 계산)
            DVec3 frozenArrival = PointAt(to, tl, t0);                     // 발사 순간 위치에 고정했다면 가리켰을 지점
            rec.Displacement = Distance(arrivalPoint, frozenArrival);

            DVec3 previous = default;
            double previousSpeed = 0.0;
            const double h = 1e-3;
            for (int k = 0; k <= frames; k++)
            {
                double tau = k == frames ? duration : k * Dt;
                DVec3 p = PositionAfter(from, fl, to, tl, t0, tau, duration);
                if (k == 0) rec.StartError = Distance(p, launchPoint);
                if (k == frames)
                {
                    rec.EndError = Distance(p, arrivalPoint);
                    rec.FrozenEndError = Distance(p, frozenArrival);
                }
                rec.MinCenterDistance = Math.Min(rec.MinCenterDistance, p.Length);

                double lo = Math.Max(0.0, tau - h), hi = Math.Min(duration, tau + h);
                double speed = Distance(PositionAfter(from, fl, to, tl, t0, hi, duration), PositionAfter(from, fl, to, tl, t0, lo, duration)) / (hi - lo);
                rec.MaxSpeed = Math.Max(rec.MaxSpeed, speed);
                if (k > 0)
                {
                    double step = Distance(p, previous);
                    rec.MaxStep = Math.Max(rec.MaxStep, step);
                    double bound = Dt * Math.Max(speed, previousSpeed);
                    if (bound > 1e-9) rec.MaxStepRatio = Math.Max(rec.MaxStepRatio, step / bound);
                }
                previous = p;
                previousSpeed = speed;
            }

            // 구간 경계(이륙 끝 · 착륙 시작)의 왼쪽/오른쪽 극한 차이 (경계에서 위치가 이어지는가)
            double[] boundaries = { Cfg.takeoffFraction, 1.0 - Cfg.landingFraction };
            RocketRoute snapshot = RouteAt(from, fl, to, tl, t0 + 0.5 * duration);
            foreach (double ub in boundaries)
            {
                const double eps = 1e-9;
                rec.BoundaryGap = Math.Max(rec.BoundaryGap, Distance(RocketMath.PositionAt(snapshot, ub - eps), RocketMath.PositionAt(snapshot, ub + eps)));
                rec.BoundaryGap = Math.Max(rec.BoundaryGap, Distance(RocketMath.PositionAt(snapshot, ub), RocketMath.PositionAt(snapshot, ub + eps)));
                rec.BoundaryGap = Math.Max(rec.BoundaryGap, Distance(RocketMath.PositionAt(snapshot, ub), RocketMath.PositionAt(snapshot, ub - eps)));
            }
            return rec;
        }

        static List<FlightRecord> Survey()
        {
            if (survey != null) return survey;
            survey = new List<FlightRecord>();
            double[] launchTimes = { 0.0, 137.3, 1833.7 };
            int pair = 0;
            for (int i = 0; i < Bodies.Length; i++)
            {
                for (int j = 0; j < Bodies.Length; j++)
                {
                    if (i == j) continue; // 현재 천체는 목적지가 아니다
                    for (int c = 0; c < 2; c++)
                    {
                        Vector3 fd = Dirs[(pair + c * 3) % Dirs.Length];
                        Vector3 td = Dirs[(pair * 2 + c * 5 + 1) % Dirs.Length];
                        foreach (double t0 in launchTimes) survey.Add(Fly(Bodies[i], fd, Bodies[j], td, t0));
                    }
                    pair++;
                }
            }
            return survey;
        }

        // ── 끝점 정확도 ─────────────────────────────────────────

        [Test]
        public void TheFirstFrame_IsTheLaunchPoint_AndTheLastFrame_IsTheMovingDestinationPoint_ForEveryPairOfBodies()
        {
            List<FlightRecord> all = Survey();
            double worstStart = 0.0, worstEnd = 0.0, minFrozen = double.MaxValue, minDisplacement = double.MaxValue, maxDisplacement = 0.0;
            string worstName = "";
            foreach (FlightRecord r in all)
            {
                worstStart = Math.Max(worstStart, r.StartError);
                if (r.EndError > worstEnd) { worstEnd = r.EndError; worstName = r.Name; }
                minDisplacement = Math.Min(minDisplacement, r.Displacement);
                maxDisplacement = Math.Max(maxDisplacement, r.Displacement);
                if (r.Displacement > 100.0) minFrozen = Math.Min(minFrozen, r.FrozenEndError);
            }
            Assert.Less(worstStart, 1e-6, "출발 프레임의 로켓은 출발 지점 위 (m)");
            Assert.Less(worstEnd, 1e-6, "마지막 프레임의 로켓은 '그 시각'의 도착 지점 위 (m): " + worstName);
            Assert.Greater(minDisplacement, 100.0, "도착 천체는 비행 20초 동안 실제로 수백 m 움직인다 (정지한 목적지가 아니다)");
            Assert.Greater(minFrozen, 100.0, "대조군: 발사 순간의 도착 지점에 고정했다면 끝점이 수백 m 어긋난다");
            Metric.Log($"로켓 경로 끝점(순수 계산, 천체 쌍 {Bodies.Length * (Bodies.Length - 1)}개 x 방향 2 x 발사 시각 3 = 비행 {all.Count}회, 매 프레임(1/60초) 끝점 재계산): 출발 프레임 오차 최대 {worstStart:E3}m, 마지막 프레임 오차 최대 {worstEnd:E3}m, "
                + $"도착 천체가 비행 중 이동한 거리 {minDisplacement:F1} ~ {maxDisplacement:F1}m, 대조군(발사 순간 도착 지점에 고정) 마지막 프레임 오차 최소 {minFrozen:F1}m");
        }

        [Test]
        public void TheEndpointsFollowTheBodies_ForTheLowAndHighOrbitAsteroidsAndThePlanet_InTheSamePositionConvention()
        {
            // 낮은 궤도(L1) · 높은 궤도(H1) 소행성과 행성이 목적지일 때, 비행 20초 동안 도착 지점이 움직인 거리와 마지막 프레임 오차를 따로 본다
            var lines = new List<string>();
            foreach (SimBody to in new[] { Bodies[1], Bodies[4], Bodies[0] })
            {
                SimBody from = to.IsPlanet ? Bodies[2] : Bodies[0];
                FlightRecord r = Fly(from, new Vector3(0.3f, 0.8f, -0.5f).normalized, to, new Vector3(-0.6f, -0.2f, 0.77f).normalized, 500.0);
                Assert.Less(r.EndError, 1e-6, r.Name);
                Assert.Less(r.StartError, 1e-6, r.Name);
                Assert.Greater(r.Displacement, 300.0, r.Name + ": 도착 지점이 비행 중 움직인 거리");
                lines.Add($"{r.Name} 도착 지점 이동 {r.Displacement:F1}m, 마지막 프레임 오차 {r.EndError:E2}m (고정했다면 {r.FrozenEndError:F1}m)");
            }
            Metric.Log("로켓 경로 끝점, 목적지별(낮은 궤도 L1 / 높은 궤도 H1 / 행성): " + string.Join(" | ", lines));
        }

        // ── 연속성 ──────────────────────────────────────────────

        [Test]
        public void ThePositionIsContinuous_AtThePhaseBoundaries_AndFromFrameToFrame()
        {
            List<FlightRecord> all = Survey();
            double worstGap = 0.0, worstRatio = 0.0, maxStep = 0.0, maxSpeed = 0.0;
            string ratioName = "";
            foreach (FlightRecord r in all)
            {
                worstGap = Math.Max(worstGap, r.BoundaryGap);
                if (r.MaxStepRatio > worstRatio) { worstRatio = r.MaxStepRatio; ratioName = r.Name; }
                maxStep = Math.Max(maxStep, r.MaxStep);
                maxSpeed = Math.Max(maxSpeed, r.MaxSpeed);
            }
            Assert.Less(worstGap, 1e-3, "이륙 끝 / 착륙 시작 경계의 왼쪽 · 오른쪽 극한 차이 (m, 경계 양쪽 1e-9 비율)");
            Assert.Less(worstRatio, 1.25, "프레임 간 이동량이 그 프레임 양 끝의 순간 속력으로 정한 상한(dt x max(속력)) 안에 있다: 점프가 없다 (" + ratioName + ")");
            Metric.Log($"로켓 경로 연속성(순수 계산, 비행 {all.Count}회 x 1200프레임): 구간 경계 양쪽 위치 차이 최대 {worstGap:E3}m, 프레임 간 최대 이동 {maxStep:F2}m (1/60초), 순간 속력 최대 {maxSpeed:F1} m/s, (프레임 이동 / 속력 상한) 최대 비율 {worstRatio:F4}");
        }

        [Test]
        public void ThePositionIsContinuous_AlsoWithOneSecondFrames()
        {
            // 1초 프레임(20프레임짜리 비행): 프레임 하나가 한 구간 전체를 넘어서도(이륙 3초) 도착 지점에 정확히 닿는다
            double worstEnd = 0.0, worstStep = 0.0;
            int count = 0;
            for (int i = 0; i < Bodies.Length; i++)
            {
                for (int j = 0; j < Bodies.Length; j++)
                {
                    if (i == j) continue;
                    Vector3 fd = Dirs[(i + j) % Dirs.Length], td = Dirs[(i * 2 + j * 3) % Dirs.Length];
                    DVec3 previous = PositionAfter(Bodies[i], fd, Bodies[j], td, 77.0, 0.0, 20.0);
                    for (int k = 1; k <= 20; k++)
                    {
                        DVec3 p = PositionAfter(Bodies[i], fd, Bodies[j], td, 77.0, k, 20.0);
                        worstStep = Math.Max(worstStep, Distance(p, previous));
                        previous = p;
                    }
                    worstEnd = Math.Max(worstEnd, Distance(previous, PointAt(Bodies[j], td, 77.0 + 20.0)));
                    count++;
                }
            }
            Assert.Less(worstEnd, 1e-6, "1초 프레임에서도 마지막 프레임은 도착 지점 위");
            Metric.Log($"로켓 경로, 1초 프레임(비행 {count}회 x 20프레임): 마지막 프레임 오차 최대 {worstEnd:E3}m, 프레임 간 최대 이동 {worstStep:F1}m");
        }

        // ── 행성 안으로 들어가지 않는다 ───────────────────────────

        [Test]
        public void ThePathNeverGetsCloserToThePlanetCenterThanThePlanetRadius_ForEveryPairAndTime()
        {
            List<FlightRecord> all = Survey();
            double min = double.MaxValue;
            string name = "";
            foreach (FlightRecord r in all)
            {
                if (r.MinCenterDistance < min) { min = r.MinCenterDistance; name = r.Name; }
            }
            Assert.GreaterOrEqual(min, PlanetRadius - 1e-6, "경로의 행성 중심 최소 거리 >= 행성 반지름 (" + name + ")");
            Metric.Log($"로켓 경로 행성 중심 최소 거리(순수 계산, 비행 {all.Count}회 x 1201프레임, 천체 쌍 전부 + 방향 + 발사 시각 3개): 최소 {min:F6}m (행성 반지름 {PlanetRadius}m, {name})");
        }

        [Test]
        public void ThePath_ToTheExactOppositeSide_StaysOutsideThePlanet_OnAStableGreatCircle_ForAnyDirection()
        {
            double worstMargin = double.MaxValue, worstAngleError = 0.0;
            int count = 0;
            foreach (Vector3 dir in new[] { Vector3.up, Vector3.right, Vector3.forward, Vector3.down, Axis, -Axis, new Vector3(0.3f, 0.8f, -0.5f).normalized, new Vector3(1f, 1f, 1f).normalized })
            {
                DVec3 a = new DVec3(dir.x, dir.y, dir.z).Normalized;
                // 행성 위 지점 a 에서 정반대편에 있는 소행성(중심 8500m, 지표 150m)의 행성 반대쪽 점 으로: 방향이 정확히 반대
                var route = new RocketRoute(new DVec3(0.0, 0.0, 0.0), DVec3.From(Axis), a * PlanetRadius, a, a * -8650.0, -a,
                    Cfg.takeoffFraction, Cfg.landingFraction, Cfg.takeoffAltitude, Cfg.landingAltitude, Cfg.antipodalDetourStartDeg);
                Assert.AreEqual(Math.PI, RocketMath.AngleBetween(a, -a), 1e-12, "구성: 정확히 반대편");
                for (int i = 0; i <= 2000; i++)
                {
                    double u = i / 2000.0;
                    DVec3 p = RocketMath.PositionAt(route, u);
                    Assert.IsFalse(double.IsNaN(p.X) || double.IsNaN(p.Y) || double.IsNaN(p.Z), "NaN 없음");
                    worstMargin = Math.Min(worstMargin, p.Length - PlanetRadius);
                    if (u > 0.15 && u < 0.85)
                    {
                        double v = (u - 0.15) / 0.70;
                        DVec3 d = RocketMath.Direction(a, -a, v, DVec3.From(Axis), Cfg.antipodalDetourStartDeg);
                        Assert.AreEqual(1.0, d.Length, 1e-12, "방향은 단위 벡터");
                        // 반대편 부근에서는 대원 한 개(안정 축) 위를 일정한 각속도로 간다: a 에서 잰 각도 = 180도 x v
                        worstAngleError = Math.Max(worstAngleError, Math.Abs(RocketMath.AngleBetween(a, d) - Math.PI * v));
                    }
                    count++;
                }
            }
            Assert.GreaterOrEqual(worstMargin, -1e-6, "반대편 경로도 행성 안으로 들어가지 않는다");
            Assert.Less(worstAngleError, 1e-9, "정확히 반대편이면 안정 축 대원 위에서 각도가 v x 180도");
            Metric.Log($"로켓 경로, 정확히 반대편(방향 8개 x 2001점 = {count}점): 행성 중심 거리 - 행성 반지름 최소 {worstMargin:F6}m, 방향 각도 오차(180도 x v 대비) 최대 {worstAngleError:E2}rad");
        }

        // ── slerp ───────────────────────────────────────────────

        [Test]
        public void Slerp_FollowsTheGreatCircleAtAConstantAngularSpeed_AndHandlesTheOppositeAndEqualCases()
        {
            DVec3 a = new DVec3(0.3, 0.8, -0.5).Normalized, b = new DVec3(-0.6, -0.2, 0.77).Normalized;
            double total = RocketMath.AngleBetween(a, b);
            double worst = 0.0;
            for (int i = 0; i <= 20; i++)
            {
                double t = i / 20.0;
                DVec3 d = RocketMath.Slerp(a, b, t);
                worst = Math.Max(worst, Math.Abs(RocketMath.AngleBetween(a, d) - t * total));
                worst = Math.Max(worst, Math.Abs(d.Length - 1.0));
                worst = Math.Max(worst, Math.Abs(DVec3.Dot(DVec3.Cross(a, b).Normalized, d))); // 같은 평면
            }
            Assert.Less(worst, 1e-12, "일반 경우: 각도가 t x 전체 각도, 같은 평면");
            Assert.Less(Distance(RocketMath.Slerp(a, b, 0.0), a), 1e-12);
            Assert.Less(Distance(RocketMath.Slerp(a, b, 1.0), b), 1e-12);

            // 같은 방향
            Assert.Less(Distance(RocketMath.Slerp(a, a, 0.37), a), 1e-12, "같은 방향이면 그대로");

            // 정확히 반대편: 임의 안정 축, 크기 1, 중간은 a 에 수직, 끝은 -a
            foreach (Vector3 v in new[] { Vector3.up, Vector3.right, Vector3.forward, new Vector3(1f, 2f, 3f).normalized, Axis })
            {
                DVec3 p = new DVec3(v.x, v.y, v.z).Normalized;
                Assert.Less(Math.Abs(DVec3.Dot(RocketMath.Slerp(p, -p, 0.5), p)), 1e-12, "반대편 중간점은 수직");
                Assert.Less(Distance(RocketMath.Slerp(p, -p, 1.0), -p), 1e-12);
                Assert.Less(Distance(RocketMath.Slerp(p, -p, 0.0), p), 1e-12);
                DVec3 axis = RocketMath.StablePerpendicular(p);
                Assert.AreEqual(1.0, axis.Length, 1e-12);
                Assert.Less(Math.Abs(DVec3.Dot(axis, p)), 1e-12, "안정 축은 방향에 수직");
                for (int i = 0; i <= 10; i++) Assert.AreEqual(Math.PI * i / 10.0, RocketMath.AngleBetween(p, RocketMath.Slerp(p, -p, i / 10.0)), 1e-9, "반대편 호의 각도 = 180도 x t");
            }
            Metric.Log($"Slerp: 일반 방향 쌍(각도 {total * 180.0 / Math.PI:F2}도) 21점 오차 최대 {worst:E2}, 같은 방향 / 정확히 반대편 5방향(안정 축 = 가장 작은 성분의 월드 축과의 외적) 모두 단위 벡터 · 각도 180도 x t");
        }

        [Test]
        public void NearTheOppositeSide_TheDetourKeepsThePathFromJumping_WhereAPlainSlerpFlipsItsWholePlane()
        {
            // 도착 방향 b 가 출발 방향 a 의 정반대편(-a)을 '지나가는' 순간: b = -a cos(d) + e1 sin(d), d 가 +2도 -> -2도.
            // 평범한 slerp 는 두 방향의 작은 차이로 대원을 정하므로 d 의 부호가 바뀌는 순간 경로의 평면이 통째로 뒤집혀 순항 중간점이 수 km 튄다.
            DVec3 a = new DVec3(0.0, 0.0, 1.0), e1 = new DVec3(1.0, 0.0, 0.0), bias = new DVec3(0.0, 1.0, 0.0);
            const double radius = 7000.0;
            double maxPlain = 0.0, maxDetour = 0.0;
            DVec3 prevPlain = default, prevDetour = default;
            for (int i = 0; i <= 400; i++)
            {
                double d = (2.0 - 4.0 * i / 400.0) * Math.PI / 180.0;
                DVec3 b = a * (-Math.Cos(d)) + e1 * Math.Sin(d);
                DVec3 plain = RocketMath.Direction(a, b, 0.5, bias, 180.0) * radius;
                DVec3 detour = RocketMath.Direction(a, b, 0.5, bias, Cfg.antipodalDetourStartDeg) * radius;
                if (i > 0)
                {
                    maxPlain = Math.Max(maxPlain, Distance(plain, prevPlain));
                    maxDetour = Math.Max(maxDetour, Distance(detour, prevDetour));
                }
                prevPlain = plain;
                prevDetour = detour;
            }
            Assert.Greater(maxPlain, 10000.0, "대조군: detour 를 끈(180도) 평범한 slerp 는 반대편을 지나는 순간 중간점이 1만 m 넘게 튄다");
            Assert.Less(maxDetour, 50.0, "detour(160도부터 행성 자전축 쪽으로 휨)를 쓰면 같은 0.01도 간격에서 중간점이 연속이다");
            Metric.Log($"반대편 통과 연속성(출발 방향 a, 도착 방향이 정반대편을 d=+2도 -> -2도로 지남, 401표본, 반지름 7000m): 중간점 최대 이동 평범한 slerp {maxPlain:F1}m / detour(160도) {maxDetour:F3}m");
        }

        [Test]
        public void TheDetour_IsOffBelowItsStartAngle_SoTheUsualPathIsTheGreatCircle()
        {
            DVec3 a = new DVec3(0.0, 0.0, 1.0);
            DVec3 bias = new DVec3(0.0, 1.0, 0.0);
            double worst = 0.0;
            foreach (double deg in new[] { 10.0, 45.0, 90.0, 120.0, 150.0, 159.9, 160.0 })
            {
                double r = deg * Math.PI / 180.0;
                DVec3 b = new DVec3(Math.Sin(r), 0.0, Math.Cos(r));
                for (int i = 0; i <= 10; i++)
                {
                    double v = i / 10.0;
                    worst = Math.Max(worst, Distance(RocketMath.Direction(a, b, v, bias, Cfg.antipodalDetourStartDeg), RocketMath.Slerp(a, b, v)));
                }
            }
            Assert.Less(worst, 1e-12, "160도 이하로 벌어진 방향 쌍은 detour 없이 대원 slerp 그대로 (명세의 대원 구면 보간)");

            // 160도를 넘으면 경로는 대원에서 벗어나 bias 쪽으로 휜다 (연속: 160도 바로 위에서는 거의 대원)
            DVec3 b170 = new DVec3(Math.Sin(170.0 * Math.PI / 180.0), 0.0, Math.Cos(170.0 * Math.PI / 180.0));
            double bend = Distance(RocketMath.Direction(a, b170, 0.5, bias, 160.0), RocketMath.Slerp(a, b170, 0.5));
            Assert.Greater(bend, 0.1, "170도에서는 경로가 대원에서 벗어난다");
            DVec3 b1601 = new DVec3(Math.Sin(160.1 * Math.PI / 180.0), 0.0, Math.Cos(160.1 * Math.PI / 180.0));
            double justAbove = Distance(RocketMath.Direction(a, b1601, 0.5, bias, 160.0), RocketMath.Slerp(a, b1601, 0.5));
            Assert.Less(justAbove, 0.01, "160도 바로 위에서는 대원과 거의 같다 (연속)");
            Metric.Log($"detour 시작 각도 160도: 160도 이하 쌍 대원과의 차이 최대 {worst:E2}, 170도 중간점이 대원에서 벗어난 거리(단위 구) {bend:F3}, 160.1도 {justAbove:E2}");
        }

        // ── 구간 ────────────────────────────────────────────────

        [Test]
        public void ThePhases_TakeFifteenSeventyFifteenPercentOfTheFlight_AndTheFractionsAreClamped()
        {
            const int n = 1000000;
            int takeoff = 0, cruise = 0, landing = 0;
            for (int i = 0; i < n; i++)
            {
                double u = (i + 0.5) / n;
                switch (RocketMath.PhaseAt(u, Cfg.takeoffFraction, Cfg.landingFraction))
                {
                    case RocketPhase.Takeoff: takeoff++; break;
                    case RocketPhase.Cruise: cruise++; break;
                    default: landing++; break;
                }
            }
            Assert.AreEqual(0.15, takeoff / (double)n, 1e-5, "이륙 15%");
            Assert.AreEqual(0.70, cruise / (double)n, 1e-5, "순항 70%");
            Assert.AreEqual(0.15, landing / (double)n, 1e-5, "착륙 15%");
            Assert.AreEqual(RocketPhase.Takeoff, RocketMath.PhaseAt(0.0, 0.15, 0.15));
            Assert.AreEqual(RocketPhase.Landing, RocketMath.PhaseAt(1.0, 0.15, 0.15));

            RocketMath.Fractions(0.9, 0.9, out double t, out double l);
            Assert.AreEqual(RocketMath.MaxEdgeFraction, t);
            Assert.AreEqual(RocketMath.MaxEdgeFraction, l);
            RocketMath.Fractions(-1.0, 0.1, out t, out l);
            Assert.AreEqual(0.0, t);
            Assert.AreEqual(0.1, l);
            Metric.Log($"로켓 구간 비율: 이륙 {takeoff / (double)n:P3} / 순항 {cruise / (double)n:P3} / 착륙 {landing / (double)n:P3} (설정 {Cfg.takeoffFraction:P0} / {1 - Cfg.takeoffFraction - Cfg.landingFraction:P0} / {Cfg.landingFraction:P0}), 비율 상한 {RocketMath.MaxEdgeFraction}");
        }

        [Test]
        public void TheTakeoffRisesStraightUp_AndTheLandingDescendsStraightDown_AtTheConfiguredAltitudes()
        {
            SimBody from = Bodies[1], to = Bodies[4]; // L1 -> H1
            Vector3 fl = new Vector3(0.3f, 0.8f, -0.5f).normalized, tl = new Vector3(-0.6f, -0.2f, 0.77f).normalized;
            RocketRoute route = RouteAt(from, fl, to, tl, 321.0);
            double worstAngle = 0.0, worstHeight = 0.0;
            double takeoffFraction = Cfg.takeoffFraction, landingFraction = Cfg.landingFraction, takeoffAltitude = Cfg.takeoffAltitude, landingAltitude = Cfg.landingAltitude;
            for (int i = 0; i <= 100; i++)
            {
                double f = i / 100.0; // 구간 안의 진행 비율 (0 ~ 1)
                DVec3 p = RocketMath.PositionAt(route, takeoffFraction * f);
                DVec3 offset = p - route.StartPoint;
                if (offset.Length > 1e-9) worstAngle = Math.Max(worstAngle, RocketMath.AngleBetween(offset.Normalized, route.StartUp));
                worstHeight = Math.Max(worstHeight, Math.Abs(offset.Length - takeoffAltitude * f));

                DVec3 q = RocketMath.PositionAt(route, 1.0 - landingFraction * f); // 도착 끝(u=1)에서 거꾸로 착륙 구간의 시작까지
                DVec3 above = q - route.EndPoint;
                if (above.Length > 1e-9) worstAngle = Math.Max(worstAngle, RocketMath.AngleBetween(above.Normalized, route.EndUp));
                worstHeight = Math.Max(worstHeight, Math.Abs(above.Length - landingAltitude * f));
            }
            Assert.Less(worstAngle, 1e-9, "이륙/착륙은 출발/도착 지점의 위쪽 직선");
            Assert.Less(worstHeight, 1e-6, "높이는 구간 진행에 비례하고 끝에서 설정 높이(60m)");
            Assert.AreEqual(Cfg.takeoffAltitude, Distance(RocketMath.CruiseStart(route), route.StartPoint), 1e-9, "순항 시작 점 = 출발 지점 위 60m");
            Assert.AreEqual(Cfg.landingAltitude, Distance(RocketMath.CruiseEnd(route), route.EndPoint), 1e-9, "순항 끝 점 = 도착 지점 위 60m");
            Metric.Log($"이륙/착륙 직선: 위쪽 방향 오차 최대 {worstAngle:E2}rad, 높이 오차 최대 {worstHeight:E2}m (이륙 높이 {Cfg.takeoffAltitude}m / 착륙 높이 {Cfg.landingAltitude}m)");
        }

        [Test]
        public void TheProgress_IsElapsedOverDuration_Clamped()
        {
            Assert.AreEqual(0.0, RocketMath.Progress(0.0, 20.0));
            Assert.AreEqual(0.25, RocketMath.Progress(5.0, 20.0));
            Assert.AreEqual(1.0, RocketMath.Progress(20.0, 20.0));
            Assert.AreEqual(1.0, RocketMath.Progress(25.0, 20.0), "넘어도 1");
            Assert.AreEqual(0.0, RocketMath.Progress(-1.0, 20.0));
            Assert.AreEqual(1.0, RocketMath.Progress(1.0, 0.0), "비행 시간 0 이면 바로 도착");
        }

        // ── 착륙 지점 옆 위치 ───────────────────────────────────

        [Test]
        public void TheStandingPoint_IsTheConfiguredArcDistanceFromTheLandingPoint_OnTheSameBody()
        {
            double worst = 0.0;
            int count = 0;
            foreach (float radius in new[] { 150f, 6000f })
            {
                foreach (Vector3 d in new[] { Vector3.up, Vector3.right, Vector3.down, Vector3.forward, new Vector3(0f, 1f, 0f), new Vector3(0.329f, 0.8192f, -0.4699f), new Vector3(0.1f, 0.2f, 0.97f) })
                {
                    Vector3 stand = RocketMath.OffsetDirection(d, Cfg.landingOffsetMeters, radius);
                    Assert.AreEqual(1f, stand.magnitude, 1e-5f, "단위 벡터");
                    double arc = Math.Atan2(Vector3.Cross(d.normalized, stand).magnitude, Vector3.Dot(d.normalized, stand)) * radius;
                    worst = Math.Max(worst, Math.Abs(arc - Cfg.landingOffsetMeters));
                    Assert.Greater(Cfg.landingOffsetMeters, new FootprintConfig().launchPad, "발사대 점유 반경(10.7m) 밖");
                    count++;
                }
            }
            Assert.Less(worst, 5e-3, "지표를 따라 잰 거리가 설정(13m)과 같다 (float 방향 벡터의 각도 오차 범위 5mm)");
            // 로컬 +Z 쪽으로 옮긴다 (옆 방향 규칙)
            Vector3 s = RocketMath.OffsetDirection(Vector3.up, 8f, 150f);
            Assert.Greater(s.z, 0.04f, "소행성 기본 착륙 지점(+Y)에서는 로컬 +Z 쪽으로 (이 단정은 옆 방향 규칙을 보려고 거리 8m 를 직접 넣는다)");
            Assert.AreEqual(0f, s.x, 1e-6f);
            Metric.Log($"착륙 지점 옆 위치(설정 {Cfg.landingOffsetMeters}m, 반지름 150m / 6000m x 방향 7개 = {count}개): 지표를 따라 잰 거리 오차 최대 {worst:E2}m, +Y 에서의 결과 {s}");
        }

        // ── 목적지 규칙 ─────────────────────────────────────────

        [Test]
        public void TheDestinations_ExcludeTheCurrentBody_AndRequireAPadOnlyWhenTheSettingSaysSo()
        {
            var noPads = new[] { false, false, false, false, false, false };
            var pads = new[] { true, false, true, false, false, true };

            // 설정 꺼짐(기본): 현재 천체를 뺀 모든 천체 (발사대 유무와 무관)
            for (int current = 0; current < 6; current++)
            {
                List<int> list = RocketRules.DestinationIndices(6, current, pads, false);
                Assert.AreEqual(5, list.Count, "현재 천체 제외 5개 (현재 " + current + ")");
                CollectionAssert.DoesNotContain(list, current, "현재 천체는 목적지가 아니다");
                List<int> expected = new List<int>();
                for (int i = 0; i < 6; i++) if (i != current) expected.Add(i);
                CollectionAssert.AreEqual(expected, list, "순서는 천체 순서");
            }
            // 설정 켜짐: 발사대가 있는 천체만 (현재 천체는 여전히 뺀다)
            CollectionAssert.AreEqual(new[] { 2, 5 }, RocketRules.DestinationIndices(6, 0, pads, true), "발사대가 있는 천체 {0,2,5} 중 현재(0)를 뺀 {2,5}");
            CollectionAssert.AreEqual(new[] { 0, 5 }, RocketRules.DestinationIndices(6, 2, pads, true));
            CollectionAssert.AreEqual(new[] { 0, 2 }, RocketRules.DestinationIndices(6, 5, pads, true));
            Assert.AreEqual(0, RocketRules.DestinationIndices(6, 0, noPads, true).Count, "발사대가 없으면 목적지가 없다");
            Assert.AreEqual(0, RocketRules.DestinationIndices(6, 0, null, true).Count, "발사대 정보가 없으면 켜진 설정에서 목적지가 없다");
            // 현재 천체가 목록에 없는 경우 (-1)
            Assert.AreEqual(6, RocketRules.DestinationIndices(6, -1, pads, false).Count);
            // 최대 9줄 (숫자 키 1~9)
            var many = new bool[14];
            Assert.AreEqual(RocketRules.MaxDestinations, RocketRules.DestinationIndices(14, 0, many, false).Count);
            Assert.AreEqual(9, RocketRules.MaxDestinations);
            Metric.Log("목적지 규칙(순수): 천체 6개 각각이 현재일 때 5개 (현재 제외, 발사대 유무 무관) / 발사대 필수 설정 켜면 {행성, L2, H2} 중 현재를 뺀 것만 / 발사대 없으면 0개 / 최대 9줄");
        }
    }
}
