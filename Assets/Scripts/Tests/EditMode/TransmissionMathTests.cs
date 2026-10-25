using System;
using System.Diagnostics;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 송신기-수신기 연결 규칙의 순수 계산 (2차 9단계): 거리 경계(최대 거리 안팎 +-1m) · 가림 경계(선분이 행성 구에 스치는 경우 접선 안/밖 +-1m) · 거리 초과 우선 ·
    /// 끝점이 구 안 · 선분 끝점이 가장 가까운 경우 · 독립 구현(촘촘한 표본) 교차 검증 · 문구 · 비용.
    /// </summary>
    public class TransmissionMathTests
    {
        const double R = 6000.0;
        const double Max = 9000.0;
        static readonly DVec3 Center = new DVec3(0.0, 0.0, 0.0);

        static DVec3 P(double x, double y, double z) => new DVec3(x, y, z);

        // ── (a) 거리 경계 ───────────────────────────────────────

        [Test]
        public void TheRangeBoundary_IsInclusive_AndMattersToTheMeter()
        {
            // 행성에서 충분히 떨어진 곳(구에 가려지지 않는 위치)의 두 점: x 축을 따라 거리만 바꾼다
            DVec3 a = P(20000.0, 0.0, 0.0);
            double[] distances = { Max - 1.0, Max - 0.001, Max, Max + 0.001, Max + 1.0 };
            TransmissionState[] expected =
            {
                TransmissionState.Connected, TransmissionState.Connected, TransmissionState.Connected, TransmissionState.OutOfRange, TransmissionState.OutOfRange,
            };
            var lines = new System.Collections.Generic.List<string>();
            for (int i = 0; i < distances.Length; i++)
            {
                DVec3 b = P(20000.0 + distances[i], 0.0, 0.0);
                TransmissionState state = TransmissionMath.Evaluate(a, b, Max, Center, R);
                Assert.AreEqual(expected[i], state, "거리 " + distances[i]);
                Assert.AreEqual(distances[i], TransmissionMath.Distance(a, b), 1e-6);
                lines.Add($"{distances[i]}m {TransmissionMath.Label(state)}");
            }
            Assert.IsTrue(TransmissionMath.IsWithinRange(a, P(20000.0 + Max, 0.0, 0.0), Max), "정확히 최대 거리는 연결 (경계 포함)");
            Assert.IsFalse(TransmissionMath.IsWithinRange(a, P(20000.0 + Max + 1.0, 0.0, 0.0), Max), "1m 초과는 끊김");

            // 대각 · 3D 방향도 같다 (3-4-5 비율로 정확히 9000m: (5400, 7200, 0) 은 거리 9000)
            DVec3 c = P(20000.0 + 5400.0, 7200.0, 0.0);
            Assert.AreEqual(Max, TransmissionMath.Distance(a, c), 1e-9);
            Assert.AreEqual(TransmissionState.Connected, TransmissionMath.Evaluate(a, c, Max, Center, R), "대각 방향 정확히 9000m");
            Assert.AreEqual(TransmissionState.OutOfRange, TransmissionMath.Evaluate(a, P(20000.0 + 5400.0 * 1.0001, 7200.0 * 1.0001, 0.0), Max, Center, R), "대각 방향 +0.9m");

            // 짝의 순서를 바꿔도 같다 (방향성 없음)
            Assert.AreEqual(TransmissionMath.Evaluate(a, c, Max, Center, R), TransmissionMath.Evaluate(c, a, Max, Center, R));
            Metric.Log("송수신기 연결 거리 경계(최대 " + Max + "m, 구에 가려지지 않는 위치): " + string.Join(" / ", lines) + " (정확히 최대 거리는 연결, 순서를 바꿔도 같음, 대각 방향 9000m 연결 · +0.9m 끊김)");
        }

        // ── (a) 가림 경계 ───────────────────────────────────────

        [Test]
        public void TheOcclusionBoundary_AGrazingSegmentIsBlockedOnlyWhenItPassesInsideTheSphere_PlusMinusOneMeter()
        {
            // 행성 중심 기준 높이 y = R + d 에서 x 축과 나란히 지나는 선분(양 끝 x = +-4000, 거리 8000 <= 9000, 끝점은 구 밖): 가장 가까운 점이 (0, R + d) 이므로 d = 구에서 선분까지의 최소 거리
            double[] offsets = { -1.0, -0.001, 0.0, 0.001, 1.0 };
            bool[] blocked = { true, true, false, false, false };   // d < 0 이면 구 안쪽을 지난다. 정확히 접하면(d = 0) 가리지 않는다
            var lines = new System.Collections.Generic.List<string>();
            for (int i = 0; i < offsets.Length; i++)
            {
                DVec3 a = P(-4000.0, R + offsets[i], 0.0);
                DVec3 b = P(4000.0, R + offsets[i], 0.0);
                Assert.AreEqual(blocked[i], TransmissionMath.IsBlockedBySphere(a, b, Center, R), "접선 " + offsets[i] + "m");
                TransmissionState state = TransmissionMath.Evaluate(a, b, Max, Center, R);
                Assert.AreEqual(blocked[i] ? TransmissionState.Blocked : TransmissionState.Connected, state, "접선 " + offsets[i] + "m");
                Assert.AreEqual(blocked[i] ? TransmissionState.Blocked : TransmissionState.Connected, TransmissionMath.Evaluate(b, a, Max, Center, R), "순서를 바꿔도 같다");
                lines.Add($"{offsets[i]:+0.###;-0.###;0}m {TransmissionMath.Label(state)}");
            }

            // 비스듬한 선분도 같다: 접선 방향이 y 축이 아닌 경우 (구 중심을 z 축 둘레로 30도 돌린 같은 장면)
            double c = Math.Cos(30.0 * Math.PI / 180.0), s = Math.Sin(30.0 * Math.PI / 180.0);
            DVec3 Rot(DVec3 v) => P(v.X * c - v.Y * s, v.X * s + v.Y * c, v.Z);
            Assert.IsFalse(TransmissionMath.IsBlockedBySphere(Rot(P(-4000.0, R + 1.0, 0.0)), Rot(P(4000.0, R + 1.0, 0.0)), Center, R), "돌린 장면 +1m 접선 밖");
            Assert.IsTrue(TransmissionMath.IsBlockedBySphere(Rot(P(-4000.0, R - 1.0, 0.0)), Rot(P(4000.0, R - 1.0, 0.0)), Center, R), "돌린 장면 -1m 접선 안");

            // 접선 방향이 z 성분을 갖는 3D 장면
            DVec3 a3 = P(-2000.0, R + 1.0, -3000.0), b3 = P(2000.0, R + 1.0, 3000.0);   // 선분 방향 (4000, 0, 6000): 최소 거리는 중점 (0, R + 1, 0) 의 y 성분
            Assert.IsFalse(TransmissionMath.IsBlockedBySphere(a3, b3, Center, R));
            Assert.IsTrue(TransmissionMath.IsBlockedBySphere(P(a3.X, R - 1.0, a3.Z), P(b3.X, R - 1.0, b3.Z), Center, R));
            Metric.Log("송수신기 가림 경계(행성 반지름 " + R + "m, 선분이 구에 스치는 접선, 선분 길이 8000m): " + string.Join(" / ", lines) + " (정확히 접하면 가리지 않음: 구 안쪽을 지날 때만 가림)");
        }

        [Test]
        public void ASegmentThroughTheMiddleOfThePlanet_IsBlocked_AndTheOppositeSideOfThePlanetIsBlockedToo()
        {
            // 행성 양쪽 반대편 (거리 12012m > 9000): 거리 초과가 먼저다
            DVec3 north = P(0.0, R + 6.0, 0.0), south = P(0.0, -(R + 6.0), 0.0);
            Assert.AreEqual(TransmissionState.OutOfRange, TransmissionMath.Evaluate(north, south, Max, Center, R), "거리 초과와 가림이 겹치면 거리 초과가 우선");
            Assert.IsTrue(TransmissionMath.IsBlockedBySphere(north, south, Center, R), "가림 자체는 참");
            // 최대 거리를 크게 두면 가림이 드러난다
            Assert.AreEqual(TransmissionState.Blocked, TransmissionMath.Evaluate(north, south, 20000.0, Center, R));
            // 구 안쪽 끝점
            Assert.IsTrue(TransmissionMath.IsBlockedBySphere(P(0.0, 100.0, 0.0), P(0.0, R + 5000.0, 0.0), Center, R), "끝점이 구 안");
            Assert.IsTrue(TransmissionMath.IsBlockedBySphere(P(0.0, 100.0, 0.0), P(0.0, 200.0, 0.0), Center, R), "두 끝점 모두 구 안");
            Assert.IsTrue(TransmissionMath.IsBlockedBySphere(P(1.0, 2.0, 3.0), P(1.0, 2.0, 3.0), Center, R), "길이 0 선분이 구 안");
            Assert.IsFalse(TransmissionMath.IsBlockedBySphere(P(0.0, R + 1.0, 0.0), P(0.0, R + 1.0, 0.0), Center, R), "길이 0 선분이 구 밖");
        }

        [Test]
        public void TheClosestPointCanBeAnEndpoint_AndThenOnlyTheEndpointDistanceMatters()
        {
            // 선분이 구에서 멀어지는 방향이면(가장 가까운 점이 끝점) 직선 연장 위의 구 교차는 선분과 상관없다
            DVec3 near = P(0.0, R + 1.0, 0.0);
            DVec3 away = P(0.0, R + 5001.0, 0.0);
            Assert.IsFalse(TransmissionMath.IsBlockedBySphere(near, away, Center, R), "구 위의 점에서 바깥으로 향하는 선분");
            Assert.AreEqual(TransmissionState.Connected, TransmissionMath.Evaluate(near, away, Max, Center, R));
            // 직선의 연장은 구를 지나지만 선분은 닿기 전에 끝난다
            DVec3 a = P(-9000.0, R + 3000.0, 0.0), b = P(-8000.0, R + 3000.0, 0.0);
            Assert.IsFalse(TransmissionMath.IsBlockedBySphere(a, b, Center, R));
            DVec3 c = P(-9000.0, 1.0, 0.0), d = P(-8000.0, 1.0, 0.0);
            Assert.IsFalse(TransmissionMath.IsBlockedBySphere(c, d, Center, R), "x = -9000..-8000 는 반지름 6000 구 밖");
            Assert.IsTrue(TransmissionMath.IsBlockedBySphere(P(-9000.0, 1.0, 0.0), P(0.0, 1.0, 0.0), Center, R), "원점까지 이어지면 가림");
            Assert.IsFalse(TransmissionMath.IsBlockedBySphere(P(-9000.0, 1.0, 0.0), P(-6001.0, 1.0, 0.0), Center, R), "구 직전(6001m)에서 끝나는 선분");
            Assert.IsTrue(TransmissionMath.IsBlockedBySphere(P(-9000.0, 1.0, 0.0), P(-5999.0, 1.0, 0.0), Center, R), "구 안으로 1m 들어가면 가림");
        }

        [Test]
        public void TheSphereCenterMayBeAnywhere_SoTheRuleWorksForAMovedPlanetToo()
        {
            DVec3 center = P(1234.5, -987.0, 4321.0);
            DVec3 a = P(center.X - 4000.0, center.Y + R + 1.0, center.Z), b = P(center.X + 4000.0, center.Y + R + 1.0, center.Z);
            Assert.IsFalse(TransmissionMath.IsBlockedBySphere(a, b, center, R));
            Assert.IsTrue(TransmissionMath.IsBlockedBySphere(P(a.X, a.Y - 2.0, a.Z), P(b.X, b.Y - 2.0, b.Z), center, R));
            Assert.AreEqual(8000.0, TransmissionMath.Distance(a, b), 1e-9);
            Assert.AreEqual(R + 1.0, TransmissionMath.SegmentMinDistance(a, b, center), 1e-9, "최소 거리 = 중점의 높이");
        }

        // ── 독립 구현과 교차 검증 ───────────────────────────────

        [Test]
        public void RandomSegments_AgreeWithADenseSamplingImplementation_WhereTheyAreNotAmbiguous()
        {
            // 촘촘한 표본(선분을 20000 조각으로 나눠 각 점의 구 중심 거리를 직접 봄)과 비교한다. 최소 거리가 반지름에서 0.05m 이내인 경계 모호 장면은 건너뛴다.
            var rng = new System.Random(20240131);
            int scenes = 0, blockedCount = 0, ambiguous = 0, mismatches = 0;
            for (int n = 0; n < 1500; n++)
            {
                DVec3 a = RandomOutsideSphere(rng, 6001.0, 14000.0), b = RandomOutsideSphere(rng, 6001.0, 14000.0);
                if (n % 5 == 0) b = P(a.X + (rng.NextDouble() - 0.5) * 3000.0, a.Y + (rng.NextDouble() - 0.5) * 3000.0, a.Z + (rng.NextDouble() - 0.5) * 3000.0); // 가까운 쌍도 섞는다
                double sampled = double.MaxValue;
                const int pieces = 20000;
                for (int k = 0; k <= pieces; k++)
                {
                    double t = k / (double)pieces;
                    double d = (a + (b - a) * t).Length;
                    if (d < sampled) sampled = d;
                }
                double analytic = TransmissionMath.SegmentMinDistance(a, b, Center);
                if (Math.Abs(analytic - R) < 0.05 || Math.Abs(sampled - R) < 0.05) { ambiguous++; continue; }
                scenes++;
                bool expected = sampled < R;
                if (expected) blockedCount++;
                if (TransmissionMath.IsBlockedBySphere(a, b, Center, R) != expected) mismatches++;
                Assert.That(analytic, Is.EqualTo(sampled).Within(1.5), "최소 거리: 해석 대 표본 (표본 간격 최대 1.4m: 구 중심 근처를 지나는 선분은 표본이 간격의 절반만큼 크게 나온다)");
            }
            Assert.AreEqual(0, mismatches, "독립 구현과 판정이 다른 장면");
            Assert.Greater(blockedCount, 100, "가려지는 장면도 충분히 섞여 있다");
            Assert.Greater(scenes - blockedCount, 100, "가려지지 않는 장면도 충분히 섞여 있다");
            Metric.Log($"송수신기 가림 판정 무작위 교차 검증: 장면 {scenes}개(가림 {blockedCount} / 안 가림 {scenes - blockedCount}, 경계 0.05m 이내라 건너뜀 {ambiguous}) 모두 20000조각 표본 구현과 일치(불일치 {mismatches})");
        }

        static DVec3 RandomOutsideSphere(System.Random rng, double minRadius, double maxRadius)
        {
            double z = rng.NextDouble() * 2.0 - 1.0, phi = rng.NextDouble() * 2.0 * Math.PI;
            double r = Math.Sqrt(1.0 - z * z);
            double radius = minRadius + rng.NextDouble() * (maxRadius - minRadius);
            return P(r * Math.Cos(phi) * radius, z * radius, r * Math.Sin(phi) * radius);
        }

        // ── 문구 / 비용 ─────────────────────────────────────────

        [Test]
        public void TheStateLabels_AreTheFourAgreedTexts()
        {
            Assert.AreEqual("연결됨", TransmissionMath.Label(TransmissionState.Connected));
            Assert.AreEqual("끊김: 거리 초과", TransmissionMath.Label(TransmissionState.OutOfRange));
            Assert.AreEqual("끊김: 행성에 가림", TransmissionMath.Label(TransmissionState.Blocked));
            Assert.AreEqual("짝 없음", TransmissionMath.Label(TransmissionState.NoPartner));
            Assert.AreEqual(0, (int)TransmissionState.NoPartner, "열거 번호는 뒤에 추가한다");
            Assert.AreEqual(1, (int)TransmissionState.Connected);
            Assert.AreEqual(2, (int)TransmissionState.OutOfRange);
            Assert.AreEqual(3, (int)TransmissionState.Blocked);
            Assert.AreEqual("상태  끊김: 행성에 가림", HudView.RelayStateText(TransmissionState.Blocked));
            Assert.AreEqual("상태  연결됨", HudView.RelayStateText(TransmissionState.Connected));
        }

        [Test]
        public void TheEvaluationCost_IsTinyPerPair()
        {
            // 쌍 하나의 평가 = 거리 제곱 비교 + 선분-점 최소 거리 제곱 비교 (몇 번의 사칙연산). 프레임마다 쌍 전부를 평가해도 문제 없는 비용인지 잰다.
            var rng = new System.Random(7);
            const int pairs = 64;
            var a = new DVec3[pairs];
            var b = new DVec3[pairs];
            for (int i = 0; i < pairs; i++)
            {
                a[i] = RandomOutsideSphere(rng, 6006.0, 12156.0);
                b[i] = RandomOutsideSphere(rng, 6006.0, 12156.0);
            }
            int connected = 0;
            for (int i = 0; i < pairs; i++) if (TransmissionMath.Evaluate(a[i], b[i], Max, Center, R) == TransmissionState.Connected) connected++; // 워밍업
            const int rounds = 2000;
            var sw = Stopwatch.StartNew();
            long sink = 0;
            for (int r = 0; r < rounds; r++)
            {
                for (int i = 0; i < pairs; i++) sink += (int)TransmissionMath.Evaluate(a[i], b[i], Max, Center, R);
            }
            sw.Stop();
            double perPairMicros = sw.Elapsed.TotalMilliseconds * 1000.0 / (rounds * (double)pairs);
            double perFrameMillis = perPairMicros * pairs / 1000.0;
            Assert.Greater(sink, 0);
            Assert.Less(perPairMicros, 50.0, "쌍 하나 평가는 마이크로초 수준");
            Metric.Log($"송수신기 연결 평가 비용(순수 계산, EditMode): 쌍 {pairs}개 x {rounds}회 = {rounds * pairs}번 평가, 쌍 하나당 평균 {perPairMicros:F4}us, 프레임당(쌍 {pairs}개) {perFrameMillis:F5}ms (연결 {connected}/{pairs})");
        }
    }
}
