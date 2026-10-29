using System;

namespace ProjectMeteor
{
    /// <summary>
    /// 렌더 프레임 하나를 시간 배속 구동기(<see cref="SimulationLoop"/>)가 어떻게 잘라 돌릴지 정한 계획 (5차 1단계). 값만 가진 구조체이고 <see cref="SimStepPlans.Compute"/> 가 만든다.
    /// 필드는 읽기만 한다고 보면 된다 (Unity 직렬화 대상이 아니다).
    /// </summary>
    public struct SimStepPlan
    {
        /// <summary>이 프레임에 돌릴 하위 스텝 수. 시간이 흐르지 않은 프레임(실제 프레임 시간이 0 이하이거나 숫자가 아님)이면 0</summary>
        public int Steps;

        /// <summary>하위 스텝 하나의 길이 h (게임 초). 한 프레임의 스텝은 모두 같은 길이다. 스텝이 없으면 0</summary>
        public float StepSeconds;

        /// <summary>실제로 시뮬레이션하는 게임 시간 (초) = Steps x StepSeconds</summary>
        public float SimulatedSeconds;

        /// <summary>
        /// 하위 스텝 상한(maxStepsPerFrame) 때문에 버린 게임 시간 (초). 상한에 걸리지 않으면 0.
        /// 버린 시간은 다음 프레임으로 넘기지 않는다 - 밀린 일을 따라잡느라 프레임이 더 길어지는 악순환을 만들지 않고, 대신 실제 배속이 낮아진다.
        /// </summary>
        public float DroppedSeconds;

        /// <summary>
        /// 구동기가 이 프레임을 돌리는가 (false 면 기존 Update 들이 평소처럼 돈다). 배율이 1 이고 강제하지 않았을 때만 false 이며,
        /// 프레임 시간이 0 이하라 스텝이 0 개인 경우에도 배율 · 강제 여부만 반영한다.
        /// </summary>
        public bool Drives;
    }

    /// <summary>
    /// 시간 배속 스텝 계획의 순수 계산 (5차 1단계, Unity 객체를 모른다 - EditMode 에서 표로 확인한다).
    /// 배속은 <c>Time.timeScale</c> 이 아니라 '같은 갱신 순서를 잘게 나눈 스텝을 프레임마다 M 배 돌리는 것'이다:
    /// 하위 스텝 하나는 프레임 시간을 최대 스텝 길이(<c>maxSubstepSeconds</c>, 기본 1/60초) 이하로 나눈 길이 h 이고, 프레임당 스텝 수는 배율 x 프레임을 나눈 조각 수다.
    /// 그래서 60fps 에서 배율 M 이 2의 거듭제곱이면 정확히 M 번의 '프레임 시간짜리' 스텝이 되고 (1배속 60fps 의 한 프레임과 같은 스텝 - 1배와 결과를 견주는 시험의 기준),
    /// 프레임이 길어져도(히치) 스텝 하나가 최대 길이를 넘지 않아 총알 · 미사일 · 레이저가 표적을 건너뛰지 않는다.
    /// </summary>
    public static class SimStepPlans
    {
        // 프레임 시간이 최대 스텝 길이보다 5% 까지 길어도 쪼개지 않는다: 60Hz 화면에서 Time.deltaTime 은 16.6~16.8ms 로 흔들리는데 허용오차가 0.1% 이면 16.69ms 부터 스텝 수가 두 배가 되어
        // 프레임마다 64 <-> 128 스텝을 오가며 프레임 시간이 출렁인다 (검토에서 발견). 5% 면 57fps 까지 한 조각이고, 스텝 하나가 최대 길이의 1.05 배를 넘지 않는 것은 포탑 (1/12 초 이하) · 미사일 (스윕 판정) · 레이저에 아무 문제가 없다.
        // 정확히 1/60 초 프레임(시험의 기준)은 어느 값이든 한 조각이라 1배와의 비교 결과는 같다.
        const double SplitTolerance = 0.05;

        // 최대 스텝 길이가 0 이하이거나 숫자가 아니면(손상된 설정) 이 값으로 대신한다. 스텝 수는 어차피 프레임당 상한이 막는다.
        const float MinSubstepSeconds = 1e-4f;

        /// <summary>
        /// 프레임 시간 realDt(실제 초) 한 프레임을 배율 multiplier 로 돌리는 계획.
        /// 규칙: 배율 1 이고 force 가 아니면 구동하지 않는다(Drives = false, 프레임 그대로 한 스텝으로 지나간다 - 기존 Update 가 돌린다).
        /// 그 밖에는 k = max(1, ceil(realDt / hMax - 0.05)) 조각으로 나눠 h = realDt / k, 스텝 수 n = 배율 x k.
        /// n 이 maxStepsPerFrame 을 넘으면 n 을 잘라 내고 나머지 시간은 버린다 (SimulatedSeconds = n x h, DroppedSeconds = 버린 게임 시간 = 배율 x realDt - n x h).
        /// realDt 가 0 이하이거나 숫자(NaN · 무한대)가 아니면 스텝이 없다. 배율 1 미만은 1, 상한 1 미만은 1 로 본다.
        /// </summary>
        /// <param name="realDt">이 프레임의 실제 시간 (초, 보통 Time.deltaTime)</param>
        /// <param name="multiplier">배속 배율 (1 이상)</param>
        /// <param name="maxSubstepSeconds">하위 스텝 최대 길이 (게임 초)</param>
        /// <param name="maxStepsPerFrame">프레임당 하위 스텝 상한</param>
        /// <param name="force">배율이 1 이어도 구동한다 (시험용)</param>
        public static SimStepPlan Compute(float realDt, int multiplier, float maxSubstepSeconds, int maxStepsPerFrame, bool force)
        {
            int m = multiplier < 1 ? 1 : multiplier;
            bool drives = m > 1 || force;
            var plan = new SimStepPlan { Drives = drives };

            // 시간이 흐르지 않은 프레임(Time.timeScale 0 의 일시정지 포함)이나 정의할 수 없는 프레임: 스텝 없음
            if (!(realDt > 0f) || float.IsInfinity(realDt)) return plan;

            if (!drives)
            {
                plan.Steps = 1;
                plan.StepSeconds = realDt;
                plan.SimulatedSeconds = realDt;
                return plan;
            }

            float hMax = maxSubstepSeconds >= MinSubstepSeconds ? maxSubstepSeconds : MinSubstepSeconds;
            int cap = maxStepsPerFrame < 1 ? 1 : maxStepsPerFrame;

            // double 로 계산한다: 아주 긴 프레임에서도 조각 수 · 스텝 수가 int 를 넘어 정의되지 않은 변환이 되지 않게 (상한으로 잘리기 전까지는 double 그대로)
            double pieces = Math.Ceiling(realDt / (double)hMax - SplitTolerance);
            if (pieces < 1.0) pieces = 1.0;
            float step = (float)(realDt / pieces);   // 조각이 1개이면 realDt 그대로 (부동소수 오차 없음)
            double wanted = m * pieces;
            bool clipped = wanted > cap;
            int steps = clipped ? cap : (int)wanted;

            plan.Steps = steps;
            plan.StepSeconds = step;
            plan.SimulatedSeconds = (float)(steps * (double)step);
            if (clipped)
            {
                double dropped = m * (double)realDt - steps * (double)step;
                plan.DroppedSeconds = dropped > 0.0 ? (float)Math.Min(dropped, float.MaxValue) : 0f;
            }
            return plan;
        }

        // ── 배속 사다리 (config.devTools.timeMultipliers) ────────────────────────────
        // 구동기의 선택 · 양 끝 규칙을 순수 함수로 둔다 (게임 없이 EditMode 에서 확인).

        /// <summary>사다리 길이가 count 일 때 index 를 [0, count-1] 로 자른다. count 가 1 미만이면 0.</summary>
        public static int ClampIndex(int index, int count)
        {
            if (count < 1 || index < 0) return 0;
            return index >= count ? count - 1 : index;
        }

        /// <summary>사다리에서 direction(양수 = 다음 단계, 음수 = 이전 단계, 0 = 그대로) 만큼 한 칸 옮긴 index. 양 끝에서는 그대로 머문다.</summary>
        public static int StepIndex(int index, int direction, int count)
        {
            int current = ClampIndex(index, count);
            if (direction > 0) return ClampIndex(current + 1, count);
            if (direction < 0) return ClampIndex(current - 1, count);
            return current;
        }

        /// <summary>사다리의 index 번째 배율 (index 는 범위로 자른다). 사다리가 없거나 비었거나 값이 1 미만이면 1.</summary>
        public static int MultiplierAt(int[] ladder, int index)
        {
            if (ladder == null || ladder.Length == 0) return 1;
            int value = ladder[ClampIndex(index, ladder.Length)];
            return value < 1 ? 1 : value;
        }
    }
}
