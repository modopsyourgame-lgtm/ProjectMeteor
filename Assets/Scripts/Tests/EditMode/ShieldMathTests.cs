using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 선분-구 교차 판정 (2차 4단계, 순수 함수 ShieldMath): 보호막 돔의 접촉과 미사일 명중이 같이 쓴다.
    /// 핵심: 한 프레임에 구의 지름보다 멀리 움직여도 뚫고 지나가지 않는다 (터널링 방지) - 끝점 표본으로는 놓치는 경우와 비교한다.
    /// </summary>
    public class ShieldMathTests
    {
        [Test]
        public void HeadOnSegment_ReportsTheExactEntryFraction()
        {
            // 원점 중심 반지름 30 인 구, (0,0,-100) -> (0,0,100) 선분: 구 표면(z = -30)에 닿는 비율 = 70/200
            Assert.IsTrue(ShieldMath.SegmentSphereEntry(new Vector3(0f, 0f, -100f), new Vector3(0f, 0f, 100f), 30f, out float t));
            Assert.AreEqual(0.35f, t, 1e-6f);

            // 비스듬히: (-50, 18, 0) -> (50, 18, 0), 반지름 30: x = -sqrt(900 - 324) = -24 에서 닿는다 -> t = 26/100
            Assert.IsTrue(ShieldMath.SegmentSphereEntry(new Vector3(-50f, 18f, 0f), new Vector3(50f, 18f, 0f), 30f, out t));
            Assert.AreEqual(0.26f, t, 1e-6f);
            Metric.Log($"선분-구 교차: 정면 (0,0,-100)->(0,0,100) 반지름 30 -> t=0.35 / 비스듬히 (-50,18,0)->(50,18,0) -> t={t:F6} (기대 0.26)");
        }

        [Test]
        public void ASegmentLongerThanTheDiameter_DoesNotTunnelThroughTheSphere()
        {
            // 한 프레임에 2000m 를 움직여 지름 60m 구의 한가운데를 지난다: 시작점(-1000)과 끝점(+1000) 모두 구 밖이다.
            Vector3 start = new Vector3(-1000f, 5f, 0f), end = new Vector3(1000f, 5f, 0f);
            Assert.Greater(start.magnitude, 30f);
            Assert.Greater(end.magnitude, 30f);
            Assert.IsTrue(ShieldMath.SegmentSphereEntry(start, end, 30f, out float t), "끝점 표본으로는 놓치는 경우도 선분으로는 잡는다");
            float entryX = start.x + (end.x - start.x) * t;
            Assert.AreEqual(-Mathf.Sqrt(30f * 30f - 25f), entryX, 1e-3f);

            // 반복: 1/60초 ~ 10초 프레임 길이(속도 45m/s 라면 0.75m ~ 450m 이동)에서 지름 60m 구 한가운데를 지나는 경로 전부 잡힌다
            int caught = 0, total = 0;
            foreach (float dt in new[] { 1f / 60f, 0.1f, 0.333f, 1f, 2f, 5f, 10f })
            {
                float length = 45f * dt;
                // 구 중심을 지나는 선분: 시작 -length/2 - 40 쯤에서 끝 +length/2 + 40 쯤 (시작·끝 모두 구 밖이 되도록 충분히 떨어뜨림)
                Vector3 s = new Vector3(0f, 0f, -(length * 0.5f + 40f));
                Vector3 e = new Vector3(0f, 0f, length * 0.5f + 40f);
                total++;
                if (ShieldMath.SegmentSphereEntry(s, e, 30f, out _)) caught++;
            }
            Assert.AreEqual(total, caught);
            Metric.Log($"선분-구 터널링: 시작 (-1000,5,0) 끝 (1000,5,0) 선분(길이 2000m, 구 지름 60m) 시작·끝 모두 구 밖인데 t={t:F6} (x={entryX:F4}m, 기대 {-Mathf.Sqrt(30f * 30f - 25f):F4}m)에서 접촉 / 프레임 길이 1/60~10초({caught}/{total}개) 모두 접촉 판정");
        }

        [Test]
        public void Boundaries_StartInside_Tangent_JustMissed_TooShort_MovingAway()
        {
            // 시작점이 이미 구 안: 닿은 것으로 본다 (t = 0)
            Assert.IsTrue(ShieldMath.SegmentSphereEntry(new Vector3(1f, 2f, 3f), new Vector3(100f, 0f, 0f), 30f, out float t));
            Assert.AreEqual(0f, t);
            // 정확히 표면 위에서 시작: 포함
            Assert.IsTrue(ShieldMath.SegmentSphereEntry(new Vector3(30f, 0f, 0f), new Vector3(60f, 0f, 0f), 30f, out t));
            Assert.AreEqual(0f, t);
            // 접선 (최단 거리 = 반지름): 닿는다. 1mm 밖으로 지나가면 닿지 않는다.
            Assert.IsTrue(ShieldMath.SegmentSphereEntry(new Vector3(-50f, 30f, 0f), new Vector3(50f, 30f, 0f), 30f, out t));
            Assert.AreEqual(0.5f, t, 1e-6f);
            Assert.IsFalse(ShieldMath.SegmentSphereEntry(new Vector3(-50f, 30.001f, 0f), new Vector3(50f, 30.001f, 0f), 30f, out _));
            // 구에 못 미쳐 끝나는 선분 (끝점이 표면 1mm 앞)
            Assert.IsFalse(ShieldMath.SegmentSphereEntry(new Vector3(-100f, 0f, 0f), new Vector3(-30.001f, 0f, 0f), 30f, out _));
            Assert.IsTrue(ShieldMath.SegmentSphereEntry(new Vector3(-100f, 0f, 0f), new Vector3(-29.999f, 0f, 0f), 30f, out _));
            // 구에서 멀어지는 선분, 구 뒤쪽 연장선에 구가 있는 경우 (t < 0)
            Assert.IsFalse(ShieldMath.SegmentSphereEntry(new Vector3(-40f, 0f, 0f), new Vector3(-100f, 0f, 0f), 30f, out _));
            // 움직이지 않은 점 (구 밖)
            Assert.IsFalse(ShieldMath.SegmentSphereEntry(new Vector3(0f, 0f, 50f), new Vector3(0f, 0f, 50f), 30f, out _));
            // 반지름 0 / 음수
            Assert.IsFalse(ShieldMath.SegmentSphereEntry(new Vector3(-10f, 1f, 0f), new Vector3(10f, 1f, 0f), 0f, out _));
            Assert.IsFalse(ShieldMath.SegmentSphereEntry(new Vector3(-10f, 0f, 0f), new Vector3(10f, 0f, 0f), -1f, out _));
        }

        [Test]
        public void ARelativeSegment_OfAMovingSphere_FindsContactThatNeitherEndpointSampleSees()
        {
            // 구도 움직인다: 점은 가만히 있고 구 중심이 x = -100 에서 +100 까지 지난다 (점은 원점, 구 반지름 30).
            // 상대 위치 = 점 - 구 중심: 시작 (100,0,0), 끝 (-100,0,0). 점과 구의 시작/끝 위치 표본은 모두 거리 100 으로 밖이지만 한 프레임 중간에 구가 점을 덮는다.
            Vector3 relStart = new Vector3(100f, 0f, 0f), relEnd = new Vector3(-100f, 0f, 0f);
            Assert.Greater(relStart.magnitude, 30f);
            Assert.Greater(relEnd.magnitude, 30f);
            Assert.IsTrue(ShieldMath.SegmentSphereEntry(relStart, relEnd, 30f, out float t));
            Assert.AreEqual(0.35f, t, 1e-6f, "(100 - 30) / 200");
            Assert.AreEqual(0f, ShieldMath.SegmentMinDistanceToOrigin(relStart, relEnd), 1e-4f);
        }

        [Test]
        public void MinDistance_ToTheOrigin_IsReportedForSegments()
        {
            // 선분 위 최단점이 안쪽에 있는 경우 / 시작점이 최단점인 경우 / 끝점이 최단점인 경우 / 점 선분
            Assert.AreEqual(18f, ShieldMath.SegmentMinDistanceToOrigin(new Vector3(-50f, 18f, 0f), new Vector3(50f, 18f, 0f)), 1e-4f);
            Assert.AreEqual(10f, ShieldMath.SegmentMinDistanceToOrigin(new Vector3(10f, 0f, 0f), new Vector3(60f, 0f, 0f)), 1e-4f);
            Assert.AreEqual(25f, ShieldMath.SegmentMinDistanceToOrigin(new Vector3(-100f, 0f, 0f), new Vector3(-25f, 0f, 0f)), 1e-4f);
            Assert.AreEqual(5f, ShieldMath.SegmentMinDistanceToOrigin(new Vector3(0f, 3f, 4f), new Vector3(0f, 3f, 4f)), 1e-4f);
        }

        [Test]
        public void LargeCoordinates_AreHandledAsRelativeVectors_WithoutLosingCentimeters()
        {
            // 행성 반지름 6000m 근처의 절대 좌표 (float 한 칸 0.5mm): 상대 벡터를 만든 뒤 판정하므로 경계가 mm 단위로 정확하다.
            Vector3 center = new Vector3(0f, 6000f, 0f);
            Vector3 from = center + new Vector3(31.2f - 0.002f, 100f, 0f); // 소형 운석(반지름 1.2) + 돔(30): 접촉 반경 31.2 보다 2mm 안쪽 수평 거리
            Vector3 to = center + new Vector3(31.2f - 0.002f, -10f, 0f);
            Assert.IsTrue(ShieldMath.SegmentSphereEntry(from - center, to - center, 31.2f, out _), "2mm 안쪽: 닿는다");
            from = center + new Vector3(31.2f + 0.003f, 100f, 0f);
            to = center + new Vector3(31.2f + 0.003f, -10f, 0f);
            Assert.IsFalse(ShieldMath.SegmentSphereEntry(from - center, to - center, 31.2f, out _), "3mm 바깥: 닿지 않는다");
        }
    }
}
