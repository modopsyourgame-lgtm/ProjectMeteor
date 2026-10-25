using System;
using System.Diagnostics;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 운석-소행성 충돌 판정 (2차 7단계, 순수 함수 AsteroidCollisionMath). 운석이 곧게 움직인 선분과 같은 프레임에 움직인 소행성 구의 교차를
    /// '소행성 기준 상대 선분'으로 푼다: 정면 / 비껴 맞기 경계 / 소행성이 다가오는 경우 / 큰 프레임에 뚫고 지나가는 경우(터널링) / 놓치는 경우 /
    /// 소행성 움직임을 무시하면 틀리는 경우 / 독립 구현(촘촘한 시간 표본)과의 무작위 교차 검증.
    /// </summary>
    public class AsteroidCollisionMathTests
    {
        const double AsteroidRadius = 150.0;
        const double MeteorRadius = 5.0;
        const double Contact = AsteroidRadius + MeteorRadius;

        static DVec3 V(double x, double y, double z) => new DVec3(x, y, z);

        static bool Hit(DVec3 mFrom, DVec3 mTo, DVec3 aFrom, DVec3 aTo, out double t) =>
            AsteroidCollisionMath.SegmentHit(mFrom, mTo, aFrom, aTo, Contact, out t);

        [Test]
        public void ADirectHit_OnAStaticAsteroid_TouchesAtTheContactDistance()
        {
            DVec3 asteroid = V(0.0, 0.0, 0.0);
            // 위(y=300)에서 아래(y=100)로: 접촉 거리 155m 에서 닿는다 -> 비율 (300 - 155) / 200
            Assert.IsTrue(Hit(V(0.0, 300.0, 0.0), V(0.0, 100.0, 0.0), asteroid, asteroid, out double t));
            Assert.AreEqual((300.0 - Contact) / 200.0, t, 1e-6);
            DVec3 direction = AsteroidCollisionMath.ContactDirection(V(0.0, 300.0, 0.0), V(0.0, 100.0, 0.0), asteroid, asteroid, t);
            Assert.AreEqual(1.0, direction.Y, 1e-6, "정면: 접촉 지점은 소행성의 위쪽 극");
            Assert.AreEqual(1.0, direction.Length, 1e-12);

            Assert.IsFalse(Hit(V(0.0, 300.0, 0.0), V(0.0, 160.0, 0.0), asteroid, asteroid, out _), "접촉 거리(155m) 전에 끝나면 안 닿는다");
            Assert.IsTrue(Hit(V(0.0, 300.0, 0.0), V(0.0, 155.0, 0.0), asteroid, asteroid, out double exact), "끝점이 정확히 접촉 거리면 닿는다");
            Assert.AreEqual(1.0, exact, 1e-6);
            Metric.Log($"운석-소행성 정면(순수 계산, 정지 소행성): 접촉 비율 {t:F6} (기대 {(300.0 - Contact) / 200.0:F6}), 접촉 방향 y {direction.Y:F6}");
        }

        [Test]
        public void AGrazingHit_FlipsExactlyAtTheSumOfTheRadii()
        {
            DVec3 asteroid = V(0.0, 0.0, 0.0);
            // 옆으로 L 만큼 비껴 지나가는 수직 낙하
            foreach (double inside in new[] { 0.0, 100.0, 154.9, 154.999 })
            {
                Assert.IsTrue(Hit(V(inside, 500.0, 0.0), V(inside, -500.0, 0.0), asteroid, asteroid, out _), "옆 거리 " + inside + "m 는 닿는다");
            }
            foreach (double outside in new[] { 155.001, 155.1, 200.0, 1000.0 })
            {
                Assert.IsFalse(Hit(V(outside, 500.0, 0.0), V(outside, -500.0, 0.0), asteroid, asteroid, out _), "옆 거리 " + outside + "m 는 놓친다");
            }

            // 비껴 맞기의 접촉 방향은 옆으로 기운다: 옆 거리 L 이면 위쪽 극에서 asin(L / 155) 만큼
            Assert.IsTrue(Hit(V(100.0, 500.0, 0.0), V(100.0, -500.0, 0.0), asteroid, asteroid, out double t));
            DVec3 dir = AsteroidCollisionMath.ContactDirection(V(100.0, 500.0, 0.0), V(100.0, -500.0, 0.0), asteroid, asteroid, t);
            Assert.AreEqual(100.0 / Contact, dir.X, 1e-5);
            Assert.AreEqual(Math.Sqrt(1.0 - 100.0 * 100.0 / (Contact * Contact)), dir.Y, 1e-5);
            Metric.Log($"운석-소행성 비껴 맞기(순수 계산): 옆 거리 154.999m 닿음 / 155.001m 놓침 (접촉 거리 = 150 + 5), 옆 거리 100m 의 접촉 방향 {dir.X:F5},{dir.Y:F5} (기대 {100.0 / Contact:F5},{Math.Sqrt(1.0 - 100.0 * 100.0 / (Contact * Contact)):F5})");
        }

        [Test]
        public void AnAsteroidMovingTowardAStationaryMeteor_IsAHit_WithTheContactAtTheRightMoment()
        {
            // 운석은 제자리, 소행성이 (0,-1000,0) 에서 (0,0,0) 으로 한 프레임에 1000m 이동 (운석은 y=-100 에 있다)
            DVec3 meteor = V(0.0, -100.0, 0.0);
            Assert.IsTrue(Hit(meteor, meteor, V(0.0, -1000.0, 0.0), V(0.0, 0.0, 0.0), out double t));
            // 소행성 중심이 운석에서 155m 떨어진 순간: 소행성 y = -100 - 155 = -255 -> 비율 (1000 - 255) / 1000
            Assert.AreEqual((1000.0 - 255.0) / 1000.0, t, 1e-6);
            DVec3 dir = AsteroidCollisionMath.ContactDirection(meteor, meteor, V(0.0, -1000.0, 0.0), V(0.0, 0.0, 0.0), t);
            Assert.AreEqual(1.0, dir.Y, 1e-6, "소행성 아래쪽에서 다가온 소행성의 위쪽 극이 운석에 닿는다 (운석은 소행성 중심의 +y 쪽)");
            Assert.IsFalse(Hit(meteor, meteor, V(0.0, -1000.0, 0.0), V(0.0, -300.0, 0.0), out _), "소행성이 운석에 닿기 전에 멈추면 놓친다");
        }

        [Test]
        public void ABigFrame_DoesNotTunnelThroughTheAsteroid()
        {
            // 한 프레임(예: 5초)에 운석이 225m, 소행성이 220m 움직여 서로 스쳐 지나가는 경우: 시작/끝 위치만 보면 둘 다 접촉 거리 밖이다
            DVec3 mFrom = V(0.0, 400.0, 0.0), mTo = V(0.0, 175.0, 0.0);     // 운석: 아래로 225m (45m/s x 5s)
            DVec3 aFrom = V(0.0, 40.0, 0.0), aTo = V(0.0, 360.0, 0.0);      // 소행성: 위로 320m
            Assert.Greater((mFrom - aFrom).Length, Contact, "프레임 시작에는 접촉 거리 밖");
            Assert.Greater((mTo - aTo).Length, Contact, "프레임 끝에도 접촉 거리 밖 (서로 스쳐 지나갔다)");
            Assert.IsTrue(Hit(mFrom, mTo, aFrom, aTo, out double t), "선분 전체를 보므로 놓치지 않는다");
            Assert.That(t, Is.InRange(0.0, 1.0));
            double distanceAtContact = (mFrom + (mTo - mFrom) * t - (aFrom + (aTo - aFrom) * t)).Length;
            Assert.AreEqual(Contact, distanceAtContact, 1e-3, "접촉 순간 두 중심의 거리 = 반지름 합");

            // 같은 장면을 프레임 길이를 쪼개 돌려도(1/60) 같은 접촉이 한 번 생긴다
            int hits = 0;
            double first = -1.0;
            const int n = 300;
            for (int i = 0; i < n; i++)
            {
                double s0 = (double)i / n, s1 = (double)(i + 1) / n;
                bool h = Hit(mFrom + (mTo - mFrom) * s0, mFrom + (mTo - mFrom) * s1, aFrom + (aTo - aFrom) * s0, aFrom + (aTo - aFrom) * s1, out double ti);
                if (h)
                {
                    hits++;
                    if (first < 0.0) first = s0 + ti / n;
                    break;
                }
            }
            Assert.AreEqual(1, hits);
            Assert.AreEqual(t, first, 1e-5, "프레임을 300조각으로 쪼개도 같은 접촉 시각");
            Metric.Log($"큰 프레임 터널링 방지(순수 계산): 운석 225m + 소행성 320m 가 스쳐 지나가는 프레임 - 시작 거리 {(mFrom - aFrom).Length:F1}m / 끝 거리 {(mTo - aTo).Length:F1}m (둘 다 접촉 거리 {Contact}m 밖), 선분 판정 닿음 t={t:F5}, 300조각으로 쪼갠 판정 t={first:F5}");
        }

        [Test]
        public void IgnoringTheAsteroidMotion_WouldGetItWrong_RelativeMotionIsRequired()
        {
            // 소행성이 위(y 방향)로 1000m 달아나는 프레임: 운석은 x 방향으로 소행성의 '시작' 위치를 지나간다 (y = 0).
            DVec3 mFrom = V(-300.0, 0.0, 0.0), mTo = V(300.0, 0.0, 0.0);
            DVec3 aFrom = V(0.0, 0.0, 0.0), aTo = V(0.0, 1000.0, 0.0);
            Assert.IsFalse(Hit(mFrom, mTo, aFrom, aTo, out _), "운석이 지나갈 때 소행성은 이미 멀리 갔다 -> 놓친다");
            Assert.IsTrue(Hit(mFrom, mTo, aFrom, aFrom, out _), "대조군: 소행성이 시작 위치에 가만히 있었다면 맞는다 (소행성 움직임을 무시하면 없는 충돌이 생긴다)");

            // 반대 장면: 소행성이 지나가는 길(y 0 -> 1000)의 한가운데(y = 500)를 운석이 프레임 중간에 가로지른다.
            // 소행성을 시작 위치에도 끝 위치에도 가만히 둔 판정은 둘 다 놓치지만(거리 500m) 실제로는 같은 시각에 같은 곳에 있어서 맞는다.
            DVec3 crossFrom = V(-300.0, 500.0, 0.0), crossTo = V(300.0, 500.0, 0.0);
            Assert.IsFalse(Hit(crossFrom, crossTo, aFrom, aFrom, out _), "대조군: 시작 위치 고정이면 놓친다");
            Assert.IsFalse(Hit(crossFrom, crossTo, aTo, aTo, out _), "대조군: 끝 위치 고정이면 놓친다");
            Assert.IsTrue(Hit(crossFrom, crossTo, aFrom, aTo, out double t), "실제로는 같은 시각에 같은 곳에 있어서 맞는다");
            // 상대 위치 (-300 + 600 s, 500 - 1000 s): s = 0.5 에서 원점을 지나고, 거리가 155m 가 되는 첫 시각은 0.5 - 155 / sqrt(600² + 1000²)
            Assert.AreEqual(0.5 - Contact / Math.Sqrt(600.0 * 600.0 + 1000.0 * 1000.0), t, 1e-5);

            // 운석과 소행성이 같은 속도로 같은 방향으로 움직이면 상대 위치가 일정하다: 닿지 않는다
            Assert.IsFalse(Hit(V(200.0, 0.0, 0.0), V(245.0, 0.0, 0.0), V(0.0, 0.0, 0.0), V(45.0, 0.0, 0.0), out _), "나란히 움직이는 경우");
            Metric.Log($"소행성 움직임이 필요한 장면(순수 계산): 달아나는 소행성은 놓침 / 길 한가운데를 가로지르는 운석은 시작 · 끝 위치 고정 판정은 둘 다 놓치지만 상대 선분 판정은 t={t:F5} 에 닿음 (기대 {0.5 - Contact / Math.Sqrt(600.0 * 600.0 + 1000.0 * 1000.0):F5})");
        }

        [Test]
        public void AMeteorStartingInsideTheAsteroid_TouchesAtTheStartOfTheFrame()
        {
            Assert.IsTrue(Hit(V(10.0, 20.0, 30.0), V(10.0, 10.0, 30.0), V(0.0, 0.0, 0.0), V(0.0, 0.0, 0.0), out double t));
            Assert.AreEqual(0.0, t, 1e-12, "이미 겹쳐 있으면 프레임 시작에 닿은 것");
            DVec3 dir = AsteroidCollisionMath.ContactDirection(V(10.0, 20.0, 30.0), V(10.0, 10.0, 30.0), V(0.0, 0.0, 0.0), V(0.0, 0.0, 0.0), 0.0);
            Assert.AreEqual(1.0, dir.Length, 1e-12);
            // 두 중심이 정확히 겹치면 방향이 없다 -> 날아온 반대 방향(이동의 역)
            DVec3 degenerate = AsteroidCollisionMath.ContactDirection(V(0.0, 0.0, 0.0), V(0.0, -10.0, 0.0), V(0.0, 0.0, 0.0), V(0.0, 0.0, 0.0), 0.0);
            Assert.AreEqual(1.0, degenerate.Y, 1e-12, "위에서 아래로 날아왔다면 위쪽");
        }

        [Test]
        public void ARandomSceneSearch_AgreesWithAnIndependentDenseTimeSampling()
        {
            // 독립 구현: 프레임을 2만 조각으로 쪼개 두 중심의 거리가 반지름 합 이하가 되는 첫 조각을 찾는다 (같은 직선 운동 모델)
            var rng = new System.Random(20240131);
            int hits = 0, misses = 0, disagreements = 0, bandSkipped = 0;
            double worstTimeError = 0.0;
            const int samples = 20000;
            for (int s = 0; s < 2500; s++)
            {
                DVec3 mFrom = Random(rng, 400.0), mTo = mFrom + Random(rng, 300.0);
                DVec3 aFrom = Random(rng, 200.0), aTo = aFrom + Random(rng, 300.0);

                // 상대 선분이 접촉 거리와 1mm 이내로 스치는 장면은 표본 간격(상대 이동 최대 약 0.1m) 때문에 표본 구현이 놓칠 수 있어 건너뛴다
                bool startsInside = (mFrom - aFrom).Length <= Contact;
                float minDistance = ShieldMath.SegmentMinDistanceToOrigin((mFrom - aFrom).ToVector3(), (mTo - aTo).ToVector3());
                if (!startsInside && Math.Abs(minDistance - Contact) < 1e-3) { bandSkipped++; continue; }

                bool dense = false;
                double denseT = 0.0;
                for (int i = 0; i <= samples; i++)
                {
                    double f = (double)i / samples;
                    DVec3 diff = (mFrom + (mTo - mFrom) * f) - (aFrom + (aTo - aFrom) * f);
                    if (diff.Length <= Contact)
                    {
                        dense = true;
                        denseT = f;
                        break;
                    }
                }
                bool pure = Hit(mFrom, mTo, aFrom, aTo, out double t);
                if (pure != dense) disagreements++;
                if (pure) hits++; else misses++;
                if (pure && dense) worstTimeError = Math.Max(worstTimeError, Math.Abs(t - denseT));
            }
            Assert.AreEqual(0, disagreements, "순수 판정과 촘촘한 시간 표본의 닿음/놓침이 모든 장면에서 같다");
            Assert.Greater(hits, 100, "닿는 장면도 충분히 섞여 있다");
            Assert.Greater(misses, 100, "놓치는 장면도 충분히 섞여 있다");
            Assert.Less(worstTimeError, 2.0 / samples + 1e-5, "접촉 시각은 표본 간격 이내로 같다");
            Metric.Log($"운석-소행성 판정 무작위 교차 검증: 장면 {hits + misses}개(닿음 {hits} / 놓침 {misses}, 접촉 거리 1mm 이내로 스쳐 건너뜀 {bandSkipped}) 모두 2만 조각 표본 구현과 일치(불일치 {disagreements}), 접촉 시각 차이 최대 {worstTimeError:E3} (표본 간격 {1.0 / samples:E3})");
        }

        static DVec3 Random(System.Random rng, double extent) =>
            V((rng.NextDouble() * 2.0 - 1.0) * extent, (rng.NextDouble() * 2.0 - 1.0) * extent, (rng.NextDouble() * 2.0 - 1.0) * extent);

        [Test]
        public void TheCheck_IsCheapEnoughForManyMeteors()
        {
            // 소행성 5개 x 운석 240개 = 프레임당 1200번 판정 (순수 계산만의 비용; 실제 Advance 비용은 PlayMode 에서 잰다)
            var rng = new System.Random(5);
            var mFrom = new DVec3[240];
            var mTo = new DVec3[240];
            for (int i = 0; i < 240; i++)
            {
                mFrom[i] = Random(rng, 12000.0);
                mTo[i] = mFrom[i] - mFrom[i].Normalized * 0.75;
            }
            var aFrom = new DVec3[5];
            var aTo = new DVec3[5];
            for (int a = 0; a < 5; a++)
            {
                aFrom[a] = Random(rng, 12000.0);
                aTo[a] = aFrom[a] + Random(rng, 0.75);
            }
            int hits = 0;
            for (int warm = 0; warm < 20; warm++)
                for (int i = 0; i < 240; i++)
                    for (int a = 0; a < 5; a++)
                        if (Hit(mFrom[i], mTo[i], aFrom[a], aTo[a], out _)) hits++;

            const int frames = 400;
            var sw = Stopwatch.StartNew();
            for (int f = 0; f < frames; f++)
                for (int i = 0; i < 240; i++)
                    for (int a = 0; a < 5; a++)
                        if (Hit(mFrom[i], mTo[i], aFrom[a], aTo[a], out _)) hits++;
            sw.Stop();
            double perFrameMs = sw.Elapsed.TotalMilliseconds / frames;
            Assert.Less(perFrameMs, 2.0, "프레임당 1200번 판정이 2ms 를 넘으면 안 된다 (대부분 멀리 떨어진 장면)");
            Metric.Log($"운석-소행성 판정 비용(순수 계산, EditMode): 소행성 5 x 운석 240 = 프레임당 1200번 판정, {frames}프레임 평균 {perFrameMs:F4}ms (명중 {hits}회)");
        }
    }
}
