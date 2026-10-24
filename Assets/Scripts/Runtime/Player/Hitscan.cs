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
            if (found) CorrectForBigSphere(ray, ref best);
            return found;
        }

        /// <summary>
        /// 맞은 것이 천체의 충돌 구체이면 교점을 분석식(double)으로 다시 구한다. 반지름 6000m 구에 대한 물리 레이캐스트는 float 라
        /// 지평선 근처(수평 2° 이내) 광선에서 약 20cm 오차가 난다. (건설 광선은 처음부터 분석식이라 같은 점을 가리키게 된다)
        /// </summary>
        static void CorrectForBigSphere(Ray ray, ref RaycastHit hit)
        {
            if (hit.collider == null) return;
            CelestialBody body = hit.collider.GetComponentInParent<CelestialBody>();
            if (body == null || hit.collider.GetComponentInParent<Building>() != null) return;
            if (!SphereMath.RaySphere(ray, body.Center, body.Radius, out float t)) return;
            hit.distance = t;
            hit.point = ray.GetPoint(t);
            hit.normal = (hit.point - body.Center).normalized;
        }
    }
}
