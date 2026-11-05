using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 9차 4단계: 전투 소리의 순수 수식 (Unity 객체를 모른다). 거리 감쇠 · 중요도 · 선분과 점의 최단 거리(스쳐 가는 탄) · 여러 대가 동시에 낼 때의 음량 조절.
    /// 3D 소리의 실제 감쇠는 AudioSource 의 로그 곡선이 하지만, '어느 소리를 살릴지' 는 코드가 아래 수식으로 정한다 (장치가 없는 배치 모드에서도 같은 결과).
    /// </summary>
    public static class CombatAudioMath
    {
        /// <summary>
        /// 거리 d 에서의 상대 음량 (0~1): minDistance 안은 1, 밖은 minDistance / d (Unity 로그 감쇠와 같은 모양). maxDistance 이상은 0 (그 밖은 소리를 만들지 않는다).
        /// 입력이 유한하지 않거나 거리가 음수면 0.
        /// </summary>
        public static float Gain(float distance, float minDistance, float maxDistance)
        {
            if (!(distance >= 0f) || float.IsInfinity(distance) || !(minDistance > 0f) || !(maxDistance > minDistance)) return 0f;
            if (distance >= maxDistance) return 0f;
            return distance <= minDistance ? 1f : minDistance / distance;
        }

        /// <summary>소리 요청의 중요도 = 기본 음량 x 요청 배율 x 거리 감쇠. 클수록 중요하다 (가까운 것이 먼저 살아남는다).</summary>
        public static float Audibility(float volume, float scale, float distance, float minDistance, float maxDistance)
        {
            return Mathf.Max(0f, volume) * Mathf.Max(0f, scale) * Gain(distance, minDistance, maxDistance);
        }

        /// <summary>선분 [a, b] 위에서 점 p 에 가장 가까운 점과 그 곳의 비율 t(0~1). 길이가 0 인 선분이면 a.</summary>
        public static Vector3 ClosestPointOnSegment(Vector3 a, Vector3 b, Vector3 p, out float t)
        {
            Vector3 ab = b - a;
            float lengthSquared = ab.sqrMagnitude;
            if (!(lengthSquared > 1e-12f)) { t = 0f; return a; }
            t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / lengthSquared);
            return a + ab * t;
        }

        /// <summary>
        /// 스쳐 가는 소리가 나는가: 선분 [from, to] 가 리스너 p 에서 whizDistance 이하로 지나가고, 그 가장 가까운 점이 쏜 자리(from)에서 whizMinTravel 이상 떨어져 있을 때만
        /// (쏜 사람 바로 곁에서 매 발 울리지 않게). 소리가 나는 자리는 closest 로 돌려준다.
        /// </summary>
        public static bool WhizTriggered(Vector3 from, Vector3 to, Vector3 listener, float whizDistance, float whizMinTravel, out Vector3 closest)
        {
            closest = from;
            if (!IsFinite(from) || !IsFinite(to) || !IsFinite(listener)) return false;
            closest = ClosestPointOnSegment(from, to, listener, out _);
            if ((closest - listener).magnitude > whizDistance) return false;
            return (closest - from).magnitude >= whizMinTravel;
        }

        /// <summary>같은 종류의 루프 소리가 n 개 동시에 나올 때 하나당 음량 배율 (1/sqrt(n)): 대수가 늘어도 총 음량이 천천히만 늘어난다.</summary>
        public static float LoopCrowdGain(int count) => count <= 1 ? 1f : 1f / Mathf.Sqrt(count);

        public static bool IsFinite(Vector3 v) => !(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) || float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z));

        /// <summary>선형 음량(0~1)을 한 단계씩 목표로 보낸다 (루프를 끌 때 딱 소리가 나지 않게 짧게 줄인다). fadeSeconds 가 0 이하면 바로 목표.</summary>
        public static float FadeToward(float current, float target, float dt, float fadeSeconds)
        {
            if (!(fadeSeconds > 0f)) return target;
            return Mathf.MoveTowards(current, target, Mathf.Max(0f, dt) / fadeSeconds);
        }
    }
}
