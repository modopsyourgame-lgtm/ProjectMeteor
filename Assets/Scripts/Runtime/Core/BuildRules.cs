using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>건설 배치 규칙. 지금은 건물 사이 최소 간격만 있다.</summary>
    public static class BuildRules
    {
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
