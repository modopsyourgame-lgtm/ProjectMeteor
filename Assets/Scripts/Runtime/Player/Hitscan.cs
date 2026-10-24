using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>광선 한 줄로 가장 가까운 충돌을 찾는 히트스캔. 권총, 조준 대상 선택, 배치 판정이 같이 쓴다.</summary>
    public static class Hitscan
    {
        static readonly RaycastHit[] Buffer = new RaycastHit[64];

        /// <param name="ignoreRoot">이 트랜스폼 아래의 콜라이더는 무시한다 (플레이어 자신)</param>
        public static bool Cast(Ray ray, float range, Transform ignoreRoot, out RaycastHit best)
        {
            Physics.SyncTransforms(); // 운석/행성이 이번 프레임에 움직인 위치를 반영
            int n = Physics.RaycastNonAlloc(ray, Buffer, range, ~0, QueryTriggerInteraction.Ignore);

            best = default;
            float bestDistance = float.MaxValue;
            bool found = false;
            for (int i = 0; i < n; i++)
            {
                RaycastHit h = Buffer[i];
                if (ignoreRoot != null && h.collider.transform.IsChildOf(ignoreRoot)) continue;
                if (h.distance < bestDistance)
                {
                    bestDistance = h.distance;
                    best = h;
                    found = true;
                }
            }
            return found;
        }
    }
}
