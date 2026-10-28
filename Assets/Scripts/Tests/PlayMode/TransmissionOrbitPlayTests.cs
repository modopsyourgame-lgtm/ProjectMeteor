using System;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 궤도 이동에 따른 송신기-수신기 연결/끊김 (2차 9단계, 검증 (b)): 행성 위 송신기 - 소행성 L1 위 수신기, 행성 - H1, L1 - L2(위상 120도), L1 - H1, H1 - H2(위상 180도 = 행성 반대편) 각각을
    /// 한 궤도 주기 동안 0.5초 간격으로 표본 추출해 연결된 비율(%) · 연결/끊김 전환 횟수 · 첫 끊김 시각을 [METRIC] 으로 남기고, 매 표본의 판정이 테스트 쪽 독립 계산
    /// (<see cref="RelayTruth"/>: 행성 자전 · 소행성 궤도 해석식으로 구한 안테나 위치, 거리, 선분-구 판별식)과 같음(불일치 0)을 단정한다.
    /// 행성 자전을 0 으로 둔 단순 구성(극점 위 송신기 + 극점을 지나는 궤도의 소행성)에서는 닫힌 식으로 구한 기대 비율과 비교한다.
    /// </summary>
    public class TransmissionOrbitPlayTests
    {
        TestWorld world;

        [TearDown]
        public void TearDown() => world?.Dispose();

        sealed class Sweep
        {
            public string Name;
            public double Period, Dt;
            public int Samples, Connected, OutOfRange, Blocked, Flips, Ambiguous, Mismatches;
            public double FirstDisconnect = -1.0, FirstConnect = -1.0, FirstConnectedToDisconnected = -1.0;
            public double MinDistance = double.MaxValue, MaxDistance;
            public bool StartedConnected;

            public double ConnectedPercent => 100.0 * Connected / Samples;
        }

        /// <summary>
        /// 송신기(끝점 A)와 수신기(끝점 B)를 짓고 짝지은 뒤 period 초 동안 dt 간격으로 하늘(PlayTime · 행성 자전 · 소행성 공전)을 움직이며 표본을 추출한다.
        /// 끝점은 행성(asteroid == null) 또는 소행성 위의 천체 로컬 방향이다. 매 표본에서 게임의 상태(<see cref="TransmissionSystem"/>)와 독립 계산(<see cref="RelayTruth"/>)을 비교한다.
        /// </summary>
        Sweep Run(string name, double period, double dt, Asteroid asteroidA, Vector3 dirA, Asteroid asteroidB, Vector3 dirB, bool strictSpin = true)
        {
            PlanetConfig pc = world.Config.planet;
            V3d axis = RelayTruth.PlanetAxis(pc);
            double height = world.Config.transmission.antennaHeight;
            double maxDistance = world.Config.transmission.maxDistance;

            world.SetSky(0.0);
            world.Planet.Rotate((float)-world.Planet.SpinDegrees);   // 행성 자전각도 처음(0)으로 (판정의 정답은 어차피 실제 누적 각도로 구한다)
            RelayNode a = (RelayNode)world.SpawnBuildingLocal(asteroidA != null ? (CelestialBody)asteroidA : world.Planet, BuildingKind.Transmitter, dirA);
            RelayNode b = (RelayNode)world.SpawnBuildingLocal(asteroidB != null ? (CelestialBody)asteroidB : world.Planet, BuildingKind.Receiver, dirB);
            Assert.AreEqual(PairResult.Paired, world.Gm.Transmission.ClickPair(a, b, out _));

            var sweep = new Sweep { Name = name, Period = period, Dt = dt };
            bool? previous = null;
            int steps = (int)Math.Round(period / dt);
            for (int i = 0; i <= steps; i++)
            {
                if (i > 0) world.StepFrame((float)dt);
                world.Gm.Transmission.Evaluate();
                double t = world.Gm.PlayTime;
                double spin = world.Planet.SpinDegrees;

                V3d pa = asteroidA != null ? RelayTruth.AsteroidAntenna(asteroidA, t, dirA, height) : RelayTruth.PlanetAntenna(dirA, spin, axis, pc.radius, height);
                V3d pb = asteroidB != null ? RelayTruth.AsteroidAntenna(asteroidB, t, dirB, height) : RelayTruth.PlanetAntenna(dirB, spin, axis, pc.radius, height);
                TruthState truth = RelayTruth.Judge(pa, pb, maxDistance, pc.radius, out double margin);
                double distance = (pa - pb).Length;
                sweep.MinDistance = Math.Min(sweep.MinDistance, distance);
                sweep.MaxDistance = Math.Max(sweep.MaxDistance, distance);

                TransmissionState game = a.State;
                Assert.AreEqual(game, b.State, "양쪽이 같은 상태");
                sweep.Samples++;
                bool connected = game == TransmissionState.Connected;
                if (connected) sweep.Connected++;
                else if (game == TransmissionState.OutOfRange) sweep.OutOfRange++;
                else if (game == TransmissionState.Blocked) sweep.Blocked++;
                if (i == 0) sweep.StartedConnected = connected;
                if (!connected && sweep.FirstDisconnect < 0.0) sweep.FirstDisconnect = t;
                if (connected && sweep.FirstConnect < 0.0) sweep.FirstConnect = t;
                if (previous.HasValue && previous.Value != connected)
                {
                    sweep.Flips++;
                    if (previous.Value && sweep.FirstConnectedToDisconnected < 0.0) sweep.FirstConnectedToDisconnected = t;
                }
                previous = connected;

                if (margin < RelayTruth.AmbiguousMargin) { sweep.Ambiguous++; continue; }
                if (RelayTruth.Of(game) != truth) sweep.Mismatches++;
            }
            // 표본마다 건물을 다시 짓지 않도록 이 쌍은 끝에 정리한다
            world.Gm.Transmission.Unpair(a);
            a.Dismantle();
            b.Dismantle();
            return sweep;
        }

        static string Describe(Sweep s)
        {
            string firstDisconnect = s.FirstDisconnect < 0.0 ? "없음(항상 연결)" : s.FirstDisconnect == 0.0 ? "0.0초(처음부터 끊김)" : s.FirstDisconnect.ToString("F1") + "초";
            string toDisconnected = s.FirstConnectedToDisconnected < 0.0 ? "없음" : s.FirstConnectedToDisconnected.ToString("F1") + "초";
            return $"{s.Name}: 한 궤도 {s.Period}초를 {s.Dt}초 간격 표본 {s.Samples}개 -> 연결 {s.ConnectedPercent:F2}% (연결 {s.Connected} / 거리 초과 {s.OutOfRange} / 행성에 가림 {s.Blocked}), 연결/끊김 전환 {s.Flips}회, 첫 끊김 시각 {firstDisconnect} (연결에서 끊김으로 처음 바뀐 시각 {toDisconnected}), 안테나 거리 {s.MinDistance:F0}~{s.MaxDistance:F0}m, 독립 계산과 불일치 {s.Mismatches}개 (경계 {RelayTruth.AmbiguousMargin}m 이내라 건너뜀 {s.Ambiguous}개)";
        }

        // ── 다섯 쌍 ─────────────────────────────────────────────

        [Test]
        public void FivePairs_OverOneOrbitEach_AgreeWithTheIndependentCalculationAtEverySample()
        {
            world = TestWorld.Create(asteroids: true);
            Asteroid l1 = world.AsteroidNamed("L1"), l2 = world.AsteroidNamed("L2"), h1 = world.AsteroidNamed("H1"), h2 = world.AsteroidNamed("H2");
            Vector3 planetDir = TestWorld.Dir(20f, 35f);
            Vector3 up = Vector3.up;

            Sweep pl1 = Run("행성-L1", 1200.0, 0.5, null, planetDir, l1, up);
            Sweep ph1 = Run("행성-H1", 2400.0, 0.5, null, planetDir, h1, up);
            Sweep l1l2 = Run("L1-L2(위상 120도)", 1200.0, 0.5, l1, up, l2, up);
            Sweep l1h1 = Run("L1-H1", 2400.0, 0.5, l1, up, h1, up);
            Sweep h1h2 = Run("H1-H2(위상 180도, 행성 반대편)", 2400.0, 0.5, h1, up, h2, up);

            foreach (Sweep s in new[] { pl1, ph1, l1l2, l1h1, h1h2 })
            {
                Assert.AreEqual(0, s.Mismatches, s.Name + ": 독립 계산과 다른 표본");
                Assert.Less(s.Ambiguous, s.Samples / 100, s.Name + ": 경계 모호 표본은 1% 미만");
                Metric.Log("송수신기 궤도 표본 " + Describe(s));
            }

            // L1-L2는 새 15000m 안에 들어오지만 행성에 가린다. H1-H2는 약24000m여서 거리도 초과한다.
            Assert.AreEqual(0, l1l2.Connected, "L1-L2 는 항상 끊김");
            Assert.AreEqual(0, h1h2.Connected, "H1-H2 는 항상 끊김");
            Assert.Less(l1l2.MinDistance, world.Config.transmission.maxDistance, "15000m 안에 들어오지만 행성이 가린다");
            Assert.Greater(l1l2.Blocked, 0);
            Assert.Greater(h1h2.MinDistance, world.Config.transmission.maxDistance);
            Assert.AreEqual(0, l1l2.Flips);
            Assert.AreEqual(0, h1h2.Flips);
            Assert.AreEqual(0.0, l1l2.FirstDisconnect, "처음부터 끊김 -> 첫 끊김 시각 0");
            // 행성 위 송신기와 소행성은 궤도 한 바퀴 안에 연결/끊김이 모두 있다
            foreach (Sweep s in new[] { pl1, ph1, l1h1 })
            {
                Assert.Greater(s.Connected, 0, s.Name + ": 연결되는 때가 있다");
                Assert.Less(s.Connected, s.Samples, s.Name + ": 끊기는 때가 있다");
                Assert.GreaterOrEqual(s.Flips, 1, s.Name + ": 연결/끊김 전환이 있다");
            }
            Assert.Greater(pl1.Blocked, 0, "행성-L1: 소행성이 지평선 너머로 넘어가 가려지는 때가 있다");
            Assert.Greater(ph1.OutOfRange, 0, "행성-H1: 멀어서 거리 초과인 때가 있다");

            world.Config.transmission.maxDistance = 9000f;
            Sweep oldPl1 = Run("행성-L1(이전 9000m)", 1200.0, 0.5, null, planetDir, l1, up);
            Sweep oldPh1 = Run("행성-H1(이전 9000m)", 2400.0, 0.5, null, planetDir, h1, up);
            Sweep oldL1H1 = Run("L1-H1(이전 9000m)", 2400.0, 0.5, l1, up, h1, up);
            foreach (Sweep s in new[] { oldPl1, oldPh1, oldL1H1 })
            {
                Assert.AreEqual(0, s.Mismatches);
                Metric.Log("송수신기 이전 거리 비교 " + Describe(s));
            }
            world.Config.transmission.maxDistance = 15000f;
        }

        // ── 닫힌 식과 비교하는 단순 구성 ────────────────────────

        /// <summary>
        /// 평면 (e0 = 소행성 로컬 방향 = 승교점 방향, e1 = 행성 자전축) 안의 기하: 송신기 안테나 T = (0, rT), 수신기 안테나 A(θ) = (rA cosθ + s, rA sinθ) (θ = 승교점에서 잰 궤도 각도).
        /// 연결 = 거리 |A - T| &lt;= D 이고 선분 TA 가 반지름 R 의 원 안쪽을 지나지 않을 때. 경계 각도를 닫힌 식으로 구한다: 거리 경계 = 사인 곡선 K + P cosθ + Q sinθ = D^2 의 해,
        /// 가림 경계 = T 에서 원에 그은 두 접선 위에 A 가 놓일 때(접점 너머) cos(θ - ψ) = (R - s cosψ) / rA 의 해. 경계로 나뉜 구간마다 중간점 하나로 연결 여부를 직접 판정해 연결된 구간의 길이를 합한다.
        /// </summary>
        static double ExpectedConnectedFraction(double R, double rT, double rA, double s, double D, out int boundaries)
        {
            var cuts = new List<double>();
            double K = rA * rA + s * s + rT * rT, P = 2.0 * rA * s, Q = -2.0 * rA * rT;
            double amp = Math.Sqrt(P * P + Q * Q), alpha = Math.Atan2(Q, P);
            double c = (D * D - K) / amp;
            if (Math.Abs(c) <= 1.0)
            {
                double w = Math.Acos(c);
                cuts.Add(alpha + w);
                cuts.Add(alpha - w);
            }
            double beta = Math.Acos(R / rT);
            foreach (int sign in new[] { -1, 1 })
            {
                double psi = Math.PI / 2.0 + sign * beta;                       // 접점 방향 U = R (cosψ, sinψ)
                double cu = (R - s * Math.Cos(psi)) / rA;
                if (Math.Abs(cu) > 1.0) continue;
                double w = Math.Acos(cu);
                foreach (double theta in new[] { psi + w, psi - w })
                {
                    double ax = rA * Math.Cos(theta) + s, ay = rA * Math.Sin(theta);
                    double beyond = (ax - 0.0) * (R * Math.Cos(psi) - 0.0) + (ay - rT) * (R * Math.Sin(psi) - rT);   // (A - T) . (U - T) > 0 : A 가 접점 쪽에 있다
                    if (beyond > 0.0) cuts.Add(theta);
                }
            }
            for (int i = 0; i < cuts.Count; i++)
            {
                double x = cuts[i] % (2.0 * Math.PI);
                cuts[i] = x < 0.0 ? x + 2.0 * Math.PI : x;
            }
            cuts.Sort();
            boundaries = cuts.Count;
            if (cuts.Count == 0) cuts.Add(0.0);
            double connected = 0.0;
            for (int i = 0; i < cuts.Count; i++)
            {
                double from = cuts[i];
                double to = i + 1 < cuts.Count ? cuts[i + 1] : cuts[0] + 2.0 * Math.PI;
                double mid = 0.5 * (from + to);
                double ax = rA * Math.Cos(mid) + s, ay = rA * Math.Sin(mid);
                double dx = ax, dy = ay - rT;
                bool inRange = dx * dx + dy * dy <= D * D;
                // 선분 T-A 와 원점 사이 최소 거리 (2D)
                double ux = ax - 0.0, uy = ay - rT;
                double len2 = ux * ux + uy * uy;
                double tt = len2 > 0.0 ? Math.Max(0.0, Math.Min(1.0, -(0.0 * ux + rT * uy) / len2)) : 0.0;
                double px = 0.0 + ux * tt, py = rT + uy * tt;
                bool visible = Math.Sqrt(px * px + py * py) >= R;
                if (inRange && visible) connected += to - from;
            }
            return connected / (2.0 * Math.PI);
        }

        [TestCase(0, "L1")]
        [TestCase(1, "H1")]
        public void WithTheSpinStopped_ATransmitterAtThePole_AndAnAsteroidOnAnOrbitThroughThePole_MatchTheClosedFormRatio(int orbitIndex, string asteroidName)
        {
            // 단순 구성: 행성 자전 0, 궤도 기울기 90도(궤도면이 자전축을 포함), 송신기는 북극(자전축 방향), 수신기는 소행성의 승교점 방향(궤도면 안) 지표 -> 모든 것이 한 평면 안
            world = TestWorld.Create(c =>
            {
                c.planet.rotationSpeedDeg = 0f;
                c.asteroid.orbits[orbitIndex].inclinationDeg = 90f;
            }, asteroids: true);
            Asteroid a = world.AsteroidNamed(asteroidName);
            PlanetConfig pc = world.Config.planet;
            AsteroidOrbitConfig orbit = world.Config.asteroid.orbits[orbitIndex];
            Vector3 axis = world.Planet.Axis;
            OrbitMath.PlaneBasis(axis, orbit.inclinationDeg, orbit.ascendingNodeDeg, out DVec3 node, out DVec3 inPlane, out _);
            Assert.That(Vector3.Angle(inPlane.ToVector3(), axis), Is.LessThan(1e-4f), "기울기 90도: 궤도면 안의 '위쪽' 방향이 자전축이다 (송신기는 그 평면 안에 있다)");

            double height = world.Config.transmission.antennaHeight;
            double rT = pc.radius + height;
            double rA = orbit.altitude + pc.radius;
            double s = a.Radius + height;
            double D = world.Config.transmission.maxDistance;
            double expected = ExpectedConnectedFraction(pc.radius, rT, rA, s, D, out int boundaries);

            Sweep sweep = Run("극점 송신기 - " + asteroidName + " (자전 0, 기울기 90도)", orbit.periodSeconds, 0.25, null, axis, a, node.ToVector3());
            double measured = sweep.ConnectedPercent;
            double error = Math.Abs(measured - 100.0 * expected);
            Assert.AreEqual(0, sweep.Mismatches, "독립 계산과 다른 표본");
            Assert.Less(error, 0.1, "닫힌 식 기대 비율 대 측정 비율 오차 (%p): 표본 간격 0.25초 = 주기의 " + (0.25 / orbit.periodSeconds * 100.0).ToString("F3") + "%");
            Assert.Greater(expected, 0.01);
            Assert.Less(expected, 0.99);
            Metric.Log($"송수신기 닫힌 식 비교({asteroidName}, 자전 0, 극점 송신기, 궤도면이 극을 지남): 경계 각도 {boundaries}개, 기대 연결 비율 {100.0 * expected:F4}% 대 측정 {measured:F4}% (오차 {error:F4}%p, 표본 {sweep.Samples}개), 전환 {sweep.Flips}회, 거리 초과 {sweep.OutOfRange} / 가림 {sweep.Blocked}, 독립 계산과 불일치 {sweep.Mismatches}개");
        }

        // ── 비용 ────────────────────────────────────────────────

        [Test]
        public void TheEvaluationCost_ScalesWithThePairCount_AndStaysTiny()
        {
            world = TestWorld.Create(asteroids: true);
            world.SetSky(123.0);
            var rng = new System.Random(11);
            int pairs = 100;
            var bodies = new List<CelestialBody> { world.Planet };
            foreach (Asteroid a in world.Gm.Asteroids) bodies.Add(a);
            for (int i = 0; i < pairs; i++)
            {
                CelestialBody bodyA = bodies[rng.Next(bodies.Count)], bodyB = bodies[rng.Next(bodies.Count)];
                Transmitter t = (Transmitter)world.SpawnBuildingLocal(bodyA, BuildingKind.Transmitter, SphereMath.RandomUnitVector(rng));
                Receiver r = (Receiver)world.SpawnBuildingLocal(bodyB, BuildingKind.Receiver, SphereMath.RandomUnitVector(rng));
                world.Gm.Transmission.Pair(t, r);
            }
            Assert.AreEqual(pairs, Transmitter.Transmitters.Count);
            int connected = world.Gm.Power.TransmissionLinks.Count;

            for (int i = 0; i < 50; i++) world.Gm.Transmission.Evaluate();   // 워밍업
            int recomputeBefore = world.Gm.Power.TransmissionRecomputeCount;
            int rounds = 2000;
            long evaluationsBefore = world.Gm.Transmission.PairEvaluationCount;
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < rounds; i++) world.Gm.Transmission.Evaluate();
            sw.Stop();
            double perFrameMs = sw.Elapsed.TotalMilliseconds / rounds;
            long pairEvaluations = world.Gm.Transmission.PairEvaluationCount - evaluationsBefore;
            Assert.AreEqual((long)rounds * pairs, pairEvaluations, "한 번 평가에 쌍 수만큼");
            Assert.AreEqual(recomputeBefore, world.Gm.Power.TransmissionRecomputeCount, "하늘이 멈춘 채 평가만 2000번: 연결 상태가 그대로라 전력망 재계산 횟수가 늘지 않는다");
            Assert.Less(perFrameMs, 1.0, "쌍 100개를 프레임마다 평가해도 1ms 미만");
            Metric.Log($"송수신기 연결 평가 비용(PlayMode, 쌍 {pairs}개 = 건물 {pairs * 2}개를 행성/소행성에 무작위 배치, 연결된 쌍 {connected}개): Evaluate {rounds}회 평균 {perFrameMs:F5}ms/프레임 (쌍 하나당 {perFrameMs * 1000.0 / pairs:F4}us), 상태가 그대로라 전력망 재계산 {world.Gm.Power.TransmissionRecomputeCount}회(짝지을 때 쌍 집합이 바뀐 횟수)에서 늘지 않음");
        }
    }
}
