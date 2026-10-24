using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 운석이 지표에 부딪혔을 때의 결과 계산.
    /// 피해 반경은 충돌 지점에서 지표를 따라 잰 거리이며, 그 천체 위에 있고 반경 안(경계 포함)인 시설은 전부 파괴된다.
    /// 다른 천체의 시설은 월드 좌표상 가까워도 건드리지 않는다. 행성 생명력 피해는 천체가 Planet 일 때만 적용한다.
    /// </summary>
    public static class ImpactResolver
    {
        static readonly List<Building> Snapshot = new List<Building>();

        /// <returns>파괴된 시설 수</returns>
        public static int Resolve(CelestialBody body, Vector3 impactPoint, float damageRadius, float planetDamage)
        {
            if (body == null) return 0;

            Snapshot.Clear();
            Snapshot.AddRange(Building.All); // 파괴 중 목록이 바뀌므로 복사본으로 돈다.

            int destroyed = 0;
            for (int i = 0; i < Snapshot.Count; i++)
            {
                Building b = Snapshot[i];
                if (b == null || b.IsDestroyed || b.Body != body) continue;
                float d = SphereMath.SurfaceDistance(impactPoint, b.transform.position, body.Center, body.Radius);
                if (d <= damageRadius)
                {
                    b.Break();
                    destroyed++;
                }
            }

            if (body is Planet planet) planet.ApplyDamage(planetDamage);
            return destroyed;
        }
    }
}
