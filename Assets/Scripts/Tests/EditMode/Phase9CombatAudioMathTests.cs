using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>9차 4단계: 전투 소리의 순수 수식 (거리 감쇠 · 중요도 · 선분과 점 · 스쳐 가는 탄 · 루프 음량 · 페이드). Unity 객체 없이 값으로만 확인한다.</summary>
    public sealed class Phase9CombatAudioMathTests
    {
        [Test]
        public void Gain_IsOneInsideMinDistance_FallsAsMinOverDistance_AndIsZeroFromMaxDistance()
        {
            Assert.AreEqual(1f, CombatAudioMath.Gain(0f, 4f, 250f));
            Assert.AreEqual(1f, CombatAudioMath.Gain(4f, 4f, 250f), "경계(minDistance)는 아직 최대");
            Assert.AreEqual(.5f, CombatAudioMath.Gain(8f, 4f, 250f), 1e-6f);
            Assert.AreEqual(.1f, CombatAudioMath.Gain(40f, 4f, 250f), 1e-6f);
            Assert.AreEqual(4f / 249.5f, CombatAudioMath.Gain(249.5f, 4f, 250f), 1e-6f, "maxDistance 바로 안쪽은 아직 min/거리");
            Assert.AreEqual(0f, CombatAudioMath.Gain(250f, 4f, 250f), "maxDistance 부터는 소리를 만들지 않는다 (경계 포함)");
            Assert.AreEqual(0f, CombatAudioMath.Gain(1e9f, 4f, 250f));
        }

        [TestCase(float.NaN, 4f, 250f)]
        [TestCase(-1f, 4f, 250f)]
        [TestCase(float.PositiveInfinity, 4f, 250f)]
        [TestCase(10f, 0f, 250f)]
        [TestCase(10f, -3f, 250f)]
        [TestCase(10f, 4f, 4f)]
        [TestCase(10f, 4f, 2f)]
        [TestCase(10f, float.NaN, 250f)]
        [TestCase(10f, 4f, float.NaN)]
        public void Gain_IsZeroForInputsThatMakeNoSense(float distance, float min, float max)
        {
            Assert.AreEqual(0f, CombatAudioMath.Gain(distance, min, max));
        }

        [Test]
        public void Gain_NeverIncreasesWithDistance_AndStaysInsideZeroToOne()
        {
            float previous = 2f;
            for (float d = 0f; d <= 300f; d += .25f)
            {
                float g = CombatAudioMath.Gain(d, 5f, 250f);
                Assert.LessOrEqual(g, previous, "거리 " + d); Assert.GreaterOrEqual(g, 0f); Assert.LessOrEqual(g, 1f);
                previous = g;
            }
        }

        [Test]
        public void Audibility_IsVolumeTimesScaleTimesGain_AndOrdersCloserFirst()
        {
            Assert.AreEqual(.45f, CombatAudioMath.Audibility(.45f, 1f, 2f, 4f, 250f), 1e-6f);
            Assert.AreEqual(.45f * .5f * .25f, CombatAudioMath.Audibility(.45f, .5f, 16f, 4f, 250f), 1e-6f);
            Assert.AreEqual(0f, CombatAudioMath.Audibility(.45f, 1f, 300f, 4f, 250f), "너무 멀면 0 (요청은 버려진다)");
            Assert.AreEqual(0f, CombatAudioMath.Audibility(-1f, 1f, 2f, 4f, 250f), "음수 음량은 0");
            Assert.AreEqual(0f, CombatAudioMath.Audibility(.45f, -2f, 2f, 4f, 250f), "음수 배율은 0");
            Assert.Greater(CombatAudioMath.Audibility(.45f, 1f, 20f, 4f, 250f), CombatAudioMath.Audibility(.45f, 1f, 21f, 4f, 250f));
            // 같은 거리라면 음량이 큰 쪽이 중요하다 (미사일 폭발 > 총알 명중)
            Assert.Greater(CombatAudioMath.Audibility(.8f, 1f, 30f, 8f, 900f), CombatAudioMath.Audibility(.45f, 1f, 30f, 4f, 250f));
        }

        [Test]
        public void ClosestPointOnSegment_ClampsToTheEndsAndHandlesAZeroLengthSegment()
        {
            var a = new Vector3(0, 0, 0); var b = new Vector3(100, 0, 0);
            Vector3 mid = CombatAudioMath.ClosestPointOnSegment(a, b, new Vector3(40, 7, -3), out float t);
            Assert.AreEqual(.4f, t, 1e-6f); Assert.AreEqual(40f, mid.x, 1e-4f); Assert.AreEqual(0f, mid.y, 1e-6f); Assert.AreEqual(0f, mid.z, 1e-6f);
            Vector3 before = CombatAudioMath.ClosestPointOnSegment(a, b, new Vector3(-30, 5, 0), out t);
            Assert.AreEqual(0f, t); Assert.AreEqual(a, before, "선분 앞쪽 바깥은 시작점");
            Vector3 after = CombatAudioMath.ClosestPointOnSegment(a, b, new Vector3(160, 5, 0), out t);
            Assert.AreEqual(1f, t); Assert.AreEqual(b, after, "선분 뒤쪽 바깥은 끝점");
            Vector3 degenerate = CombatAudioMath.ClosestPointOnSegment(new Vector3(3, 4, 5), new Vector3(3, 4, 5), new Vector3(9, 9, 9), out t);
            Assert.AreEqual(0f, t); Assert.AreEqual(new Vector3(3, 4, 5), degenerate, "길이 0 선분은 그 점");
        }

        [Test]
        public void WhizTriggered_JudgesTheClosestPassAgainstTheDistanceAndTheTravel()
        {
            var from = Vector3.zero; var to = new Vector3(100, 0, 0);
            // 6m 경계: 5.9m 에서는 울리고 6.1m 에서는 울리지 않는다
            Assert.IsTrue(CombatAudioMath.WhizTriggered(from, to, new Vector3(50, 5.9f, 0), 6f, 8f, out Vector3 closest));
            Assert.AreEqual(50f, closest.x, 1e-4f); Assert.AreEqual(0f, closest.y, 1e-6f, "소리는 리스너 곁이 아니라 탄이 지나간 점에서");
            Assert.IsFalse(CombatAudioMath.WhizTriggered(from, to, new Vector3(50, 6.1f, 0), 6f, 8f, out _));
            Assert.IsTrue(CombatAudioMath.WhizTriggered(from, to, new Vector3(50, 6f, 0), 6f, 8f, out _), "경계(정확히 6m)는 포함");
            // 쏜 자리 곁(8m 미만)에서는 울리지 않는다
            Assert.IsFalse(CombatAudioMath.WhizTriggered(from, to, new Vector3(4, 1, 0), 6f, 8f, out _));
            Assert.IsTrue(CombatAudioMath.WhizTriggered(from, to, new Vector3(8, 1, 0), 6f, 8f, out _), "경계(정확히 8m)는 포함");
            Assert.IsTrue(CombatAudioMath.WhizTriggered(from, to, new Vector3(4, 1, 0), 6f, 0f, out _), "whizMinTravel 이 0 이면 쏜 자리 곁에서도 울린다");
            // 선분 끝 너머에 서 있으면 끝점까지의 거리로 판정한다
            Assert.IsFalse(CombatAudioMath.WhizTriggered(from, to, new Vector3(120, 1, 0), 6f, 8f, out _));
            Assert.IsTrue(CombatAudioMath.WhizTriggered(from, to, new Vector3(103, 1, 0), 6f, 8f, out Vector3 end));
            Assert.AreEqual(to, end);
            // 길이 0 선분 · 값이 이상한 입력
            Assert.IsFalse(CombatAudioMath.WhizTriggered(from, from, new Vector3(3, 0, 0), 6f, 8f, out _), "길이 0 이면 쏜 자리뿐이라 이동 거리 0");
            Assert.IsFalse(CombatAudioMath.WhizTriggered(new Vector3(float.NaN, 0, 0), to, Vector3.zero, 6f, 8f, out _));
            Assert.IsFalse(CombatAudioMath.WhizTriggered(from, new Vector3(0, float.PositiveInfinity, 0), Vector3.zero, 6f, 8f, out _));
            Assert.IsFalse(CombatAudioMath.WhizTriggered(from, to, new Vector3(0, 0, float.NaN), 6f, 8f, out _));
        }

        [Test]
        public void LoopCrowdGain_IsOneOverSqrtN_SoManyLoopsOnlyGetSlowlyLouder()
        {
            Assert.AreEqual(1f, CombatAudioMath.LoopCrowdGain(0)); Assert.AreEqual(1f, CombatAudioMath.LoopCrowdGain(1));
            Assert.AreEqual(.5f, CombatAudioMath.LoopCrowdGain(4), 1e-6f); Assert.AreEqual(1f / 3f, CombatAudioMath.LoopCrowdGain(9), 1e-6f);
            float previousTotal = 0f;
            for (int n = 1; n <= 16; n++)
            {
                float total = n * CombatAudioMath.LoopCrowdGain(n);
                Assert.AreEqual(Mathf.Sqrt(n), total, 1e-4f, "n개의 합은 sqrt(n) (선형으로 늘지 않는다)");
                Assert.Greater(total, previousTotal); previousTotal = total;
            }
        }

        [Test]
        public void FadeToward_MovesOneStepPerFrame_ReachesTheTargetExactly_AndZeroFadeJumps()
        {
            Assert.AreEqual(.25f, CombatAudioMath.FadeToward(0f, 1f, .02f, .08f), 1e-6f, "dt / fade 만큼");
            Assert.AreEqual(.75f, CombatAudioMath.FadeToward(1f, 0f, .02f, .08f), 1e-6f);
            Assert.AreEqual(1f, CombatAudioMath.FadeToward(.9f, 1f, .5f, .08f), "목표를 넘지 않는다");
            Assert.AreEqual(0f, CombatAudioMath.FadeToward(.05f, 0f, 1f, .08f));
            Assert.AreEqual(1f, CombatAudioMath.FadeToward(0f, 1f, .016f, 0f), "fade 가 0 이면 바로 목표");
            Assert.AreEqual(0f, CombatAudioMath.FadeToward(1f, 0f, .016f, -1f));
            Assert.AreEqual(.4f, CombatAudioMath.FadeToward(.4f, 1f, 0f, .08f), "dt 가 0 이면 그대로 (설정 메뉴가 열려 시간이 멎어도)");
            Assert.AreEqual(.4f, CombatAudioMath.FadeToward(.4f, 1f, -1f, .08f), "음수 dt 는 뒤로 가지 않는다");
            float level = 0f;
            for (int i = 0; i < 5; i++) level = CombatAudioMath.FadeToward(level, 1f, .016f, .08f);
            Assert.AreEqual(1f, level, 1e-5f, "5프레임(.08초)이면 다 켜진다");
        }

        [Test]
        public void IsFinite_RejectsNaNAndInfinityInAnyComponent()
        {
            Assert.IsTrue(CombatAudioMath.IsFinite(new Vector3(1, -2, 3)));
            Assert.IsFalse(CombatAudioMath.IsFinite(new Vector3(float.NaN, 0, 0)));
            Assert.IsFalse(CombatAudioMath.IsFinite(new Vector3(0, float.PositiveInfinity, 0)));
            Assert.IsFalse(CombatAudioMath.IsFinite(new Vector3(0, 0, float.NegativeInfinity)));
        }
    }
}
