using System;
using System.Collections.Generic;

namespace ProjectMeteor
{
    /// <summary>
    /// 우상단 웨이브 패널 2줄 "운석 착탄까지 ..." 가 무엇을 보여 주는가 (5차 1단계).
    /// </summary>
    public enum EtaKind
    {
        /// <summary>보여 줄 착탄 시간이 없다 ("운석 착탄까지 -"): 떨어지는 운석도 생성 대기 중인 운석도 없고 다음 웨이브도 오지 않는다 (웨이브가 멈춰 있다)</summary>
        None = 0,

        /// <summary>떨어지는 중이거나 생성 대기 중인 운석 중 가장 먼저 지표에 닿을 것의 남은 시간 (정확): "운석 착탄까지 N초"</summary>
        Exact = 1,

        /// <summary>운석이 하나도 없어서 다음 웨이브 첫 운석의 예상 시간 (생성까지 남은 시간 + 낙하 시간, 하한): "운석 착탄까지 약 N초"</summary>
        Estimate = 2,
    }

    /// <summary>
    /// 운석 착탄 시간 표시의 순수 계산 (5차 1단계, Unity 객체를 모른다). 예전 "다음 웨이브까지" 는 운석을 <b>만드는</b> 시각이라 25초가 지나도 운석이 안 떨어지는 것처럼 보였다 -
    /// 이제는 지표에 <b>닿는</b> 시각을 보여 준다.
    ///   1) 정확: 떨어지는 운석(<c>Meteor.Active</c>)의 <c>SecondsToImpact</c> 와 생성 대기 중인 운석(<c>WaveManager.EarliestPendingImpactSeconds</c>) 중 가장 작은 값
    ///   2) 예상: 1) 이 하나도 없으면 다음 웨이브 첫 운석의 예상(<c>WaveManager.NextWaveImpactEstimateSeconds</c>) - 크기와 생성 시각이 웨이브가 시작될 때 뽑히므로 실제는 이 값보다 같거나 늦다
    ///   3) 없음: 둘 다 없으면 보여 줄 값이 없다
    /// 화면은 이 결과의 <see cref="DisplayValue"/> 정수(초 또는 10분의 1초)가 바뀔 때만 문자열을 새로 만든다 (HudAllocationPlayTests 규약: 정상 상태 프레임은 할당 0).
    /// 입력에 +무한대(낙하 속도 0 인 운석) · NaN 이 올 수 있어 <c>HudText.Tenths</c> 처럼 정수로 바꾸는 함수에 넣기 전에 여기서 거른다 (무한대 · NaN 을 int 로 캐스트하는 것은 정의되지 않은 동작).
    /// </summary>
    public static class ImpactEta
    {
        /// <summary>화면에 보이는 값의 상한 (초). 이보다 큰 값(낙하 속도가 0 에 가까운 시험용 운석 등)은 이 값으로 자른다 - 정수 변환이 넘치지 않게 한다</summary>
        public const float MaxDisplaySeconds = 99999f;

        /// <summary>반올림한 10분의 1초가 이 값(= 10.0초) 미만이면 소수 첫째 자리까지 보인다</summary>
        const int TenthsLimit = 100;

        /// <summary>
        /// 떨어지는 운석 중 지표에 가장 먼저 닿을 것의 남은 시간 (초). 없으면 +무한대.
        /// 살아 있지 않은 것 · 파괴된 유니티 객체 · 시간이 NaN / 무한대인 것(낙하 속도 0)은 건너뛴다. 이미 닿은 것(음수)은 0 으로 본다.
        /// <b>탐지 여부를 보지 않는다</b> - 레이더가 못 잡은 먼 운석도 세는 것이 이 표시의 목적이다 (그래서 <c>IsTargetable</c> 이 아니라 <c>IsAlive</c> 를 쓴다).
        /// 인덱스 루프, 할당 없음. 게임에서는 <c>Meteor.Active</c> 를 그대로 넘긴다.
        /// </summary>
        public static float LiveMin<T>(IReadOnlyList<T> candidates) where T : class, IDamageable, ITargetCandidate
        {
            float best = float.PositiveInfinity;
            if (candidates == null) return best;
            for (int i = 0; i < candidates.Count; i++)
            {
                T candidate = candidates[i];
                if (candidate == null) continue;
                if (candidate is UnityEngine.Object unity && unity == null) continue;   // 파괴된 유니티 객체의 가짜 null
                if (!candidate.IsAlive) continue;
                float seconds = Sanitize(candidate.SecondsToImpact);
                if (seconds < best) best = seconds;
            }
            return best;
        }

        /// <summary>
        /// 세 후보로 무엇을 보여 줄지 정한다. liveMin = 떨어지는 운석 중 최솟값 (<see cref="LiveMin{T}"/>), pending = 생성 대기 중인 운석 중 가장 먼저 닿을 것, estimate = 다음 웨이브 첫 운석 예상.
        /// min(liveMin, pending) 이 유한하면 정확, 아니면 estimate 가 유한하면 예상, 아니면 없음. 정확한 값이 있으면 예상이 더 작아도 정확을 쓴다.
        /// 세 값 모두 +무한대 · NaN · -무한대는 '없음' 으로, 음수는 0 으로 본다. 없음이면 seconds 는 0.
        /// </summary>
        public static EtaKind Compute(float liveMin, float pending, float estimate, out float seconds)
        {
            float exact = Math.Min(Sanitize(liveMin), Sanitize(pending));
            if (!float.IsPositiveInfinity(exact))
            {
                seconds = exact;
                return EtaKind.Exact;
            }

            float guess = Sanitize(estimate);
            if (!float.IsPositiveInfinity(guess))
            {
                seconds = guess;
                return EtaKind.Estimate;
            }

            seconds = 0f;
            return EtaKind.None;
        }

        /// <summary>
        /// 화면에 보이는 정수 하나 (키이자 문구의 입력): 10초 미만이면 10분의 1초 정수(0~99, tenths=true -> "9.5" 는 95), 그 이상이면 정수 초(10 이상, tenths=false -> "203").
        /// 모드는 <b>반올림한 10분의 1초</b>로 정한다 - 9.96초는 소수 모드로 "10.0" 이 되지 않고 정수 모드의 "10" 이다. 정수 초는 초 자체를 반올림한다 (10.46초는 10).
        /// 값이 NaN 이면 0, 음수는 0, <see cref="MaxDisplaySeconds"/> 보다 크면(무한대 포함) 그 값으로 자른다. 카운트다운은 이 값이 줄어드는 대로 단조롭게 보인다.
        /// </summary>
        public static int DisplayValue(float seconds, out bool tenths)
        {
            double s = float.IsNaN(seconds) ? 0.0 : Math.Min(Math.Max(0.0, seconds), MaxDisplaySeconds);
            long rounded = (long)Math.Floor(s * 10.0 + 0.5);
            if (rounded < TenthsLimit)
            {
                tenths = true;
                return (int)rounded;
            }
            tenths = false;
            return (int)Math.Floor(s + 0.5);
        }

        /// <summary>쓸 수 없는 값(NaN · ±무한대)은 +무한대로(= 후보 없음), 음수는 0 으로</summary>
        static float Sanitize(float seconds)
        {
            if (float.IsNaN(seconds) || float.IsInfinity(seconds)) return float.PositiveInfinity;
            return seconds < 0f ? 0f : seconds;
        }
    }
}
