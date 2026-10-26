using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>건설 배치 규칙. 건물 사이 간격: 두 건물의 점유 반경의 합 + 여백 (에셋 연결 3단계. 그 전에는 전역 최소 간격 8m).</summary>
    public static class BuildRules
    {
        /// <summary>두 건물의 중심이 최소 이만큼 떨어져야 한다: 점유 반경의 합 + 여백.</summary>
        public static float RequiredDistance(float radiusA, float radiusB, float gap)
        {
            return radiusA + radiusB + gap;
        }

        /// <summary>두 지점 사이 거리가 minSpacing 이상이면 true (정확히 같으면 허용).</summary>
        public static bool IsFarEnough(Vector3 point, Vector3 other, float minSpacing)
        {
            return (point - other).sqrMagnitude >= minSpacing * minSpacing;
        }

        public static bool HasClearance(Vector3 point, IReadOnlyList<Vector3> others, float minSpacing)
        {
            for (int i = 0; i < others.Count; i++)
            {
                if (!IsFarEnough(point, others[i], minSpacing)) return false;
            }
            return true;
        }
    }
}
