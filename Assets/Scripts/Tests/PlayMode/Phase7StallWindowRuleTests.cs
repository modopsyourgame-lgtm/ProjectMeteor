using NUnit.Framework;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 7차 4단계 (6차 독립 검사 M3): 난이도 시험의 10게임초 정체 구간 판정. 6차는 순진행 '> 0' 이라 왕복 · 미세 이동도 통과시켰다.
    /// 이제 문턱은 설정값(<c>nav.windowMinProgress</c>, 기본 0.5m)이고 구간은 HQ50 진입 · 실제 공격 · 문턱 이상의 순진행 중 하나면 정체가 아니다.
    /// 양성 대조(문턱 바로 위 · 정각은 통과)와 음성 대조(문턱 바로 아래 · 0 · 뒷걸음은 정체, 문턱 0이면 예전 규칙)를 모두 본다.
    /// 기본 문턱이 실제 값보다 얼마나 낮은지는 보고서의 5시드 실측(순진행만으로 통과한 구간의 최소 21.9m)을 볼 것.
    /// </summary>
    public sealed class Phase7StallWindowRuleTests
    {
        [Test]
        public void TheDefaultThreshold_IsHalfAMeter()
        {
            Assert.AreEqual(0.5f, new SurfaceNavConfig().windowMinProgress);
        }

        [Test]
        public void ProgressBelowTheThreshold_IsAStall_AtOrAboveIsNot()
        {
            const double minimum = 0.5;
            Assert.IsFalse(Phase6DifficultyTelemetry.WindowPasses(false, 0, 0.49999, minimum), "just under 0.5 m: dithering, not progress");
            Assert.IsFalse(Phase6DifficultyTelemetry.WindowPasses(false, 0, 1e-9, minimum), "a micro-movement that the old '> 0' rule accepted");
            Assert.IsFalse(Phase6DifficultyTelemetry.WindowPasses(false, 0, 0, minimum));
            Assert.IsFalse(Phase6DifficultyTelemetry.WindowPasses(false, 0, -3, minimum), "walking away is not progress");
            Assert.IsTrue(Phase6DifficultyTelemetry.WindowPasses(false, 0, 0.5, minimum), "exactly the threshold passes");
            Assert.IsTrue(Phase6DifficultyTelemetry.WindowPasses(false, 0, 21.9, minimum), "the smallest real progress-only window in the 5-seed runs");
        }

        [Test]
        public void AnAttackOrAnHq50Entry_PassesWithoutProgress()
        {
            Assert.IsTrue(Phase6DifficultyTelemetry.WindowPasses(false, 1, 0, 0.5), "an actual attack counts");
            Assert.IsTrue(Phase6DifficultyTelemetry.WindowPasses(true, 0, 0, 0.5), "being inside HQ50 counts");
            Assert.IsTrue(Phase6DifficultyTelemetry.WindowPasses(true, 7, -10, 0.5));
        }

        [Test]
        public void AZeroThreshold_KeepsTheOldRule()
        {
            Assert.IsTrue(Phase6DifficultyTelemetry.WindowPasses(false, 0, 1e-9, 0), "old rule: any positive progress");
            Assert.IsFalse(Phase6DifficultyTelemetry.WindowPasses(false, 0, 0, 0));
            Assert.IsFalse(Phase6DifficultyTelemetry.WindowPasses(false, 0, 0, -1), "a negative threshold is treated as 0");
        }
    }
}
