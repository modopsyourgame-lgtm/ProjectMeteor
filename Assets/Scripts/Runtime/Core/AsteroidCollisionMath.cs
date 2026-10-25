using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 운석-소행성 충돌 판정 (2차 7단계, 순수 함수). 운석은 월드에서 곧게 떨어지고 소행성도 같은 프레임에 움직인다(31~45 m/s: 운석 낙하 속도 20~45 m/s 와 비슷하다).
    /// 한 쪽만 움직인다고 보면 서로 스치는 운석을 놓치거나 없는 충돌을 만든다 -> '소행성 기준 상대 선분'으로 판정한다:
    /// 시작점 = 운석 시작 위치 - 소행성 시작 위치, 끝점 = 운석 끝 위치 - 소행성 끝 위치 (둘 다 프레임 안에서 직선으로 움직였다고 본다),
    /// 이 선분과 원점 중심 구(반지름 = 소행성 반지름 + 운석 반지름)의 교차를 <see cref="ShieldMath.SegmentSphereEntry"/> (4단계 보호막 돔 · 미사일이 쓰는 같은 함수)로 푼다.
    /// 프레임 길이와 무관하게 선분 전체를 보므로 한 프레임에 소행성 지름보다 멀리 움직여도 뚫고 지나가지 않는다(저프레임 터널링 방지).
    /// 소행성의 실제 경로는 원호지만 프레임 안에서는 직선(현)으로 근사한다: 현과 호의 최대 거리는 r(1 - cos(ωdt/2)) 이고 낮은 궤도(8500m, 주기 1200초)에서
    /// dt 0.05초 7.3E-005m, 0.5초 7.3E-003m, 5초 0.73m 이다.
    /// </summary>
    public static class AsteroidCollisionMath
    {
        /// <summary>
        /// 운석 선분(meteorFrom -> meteorTo)이 같은 프레임에 asteroidFrom -> asteroidTo 로 움직인 소행성에 처음 닿는 비율 t (0 = 프레임 시작, 1 = 끝).
        /// contactRadius = 소행성 반지름 + 운석 반지름 (운석 구가 소행성 구에 닿는 순간). 프레임 시작에 이미 겹쳐 있으면 t = 0. 안 닿으면 false.
        /// </summary>
        public static bool SegmentHit(DVec3 meteorFrom, DVec3 meteorTo, DVec3 asteroidFrom, DVec3 asteroidTo, double contactRadius, out double t)
        {
            t = 0.0;
            DVec3 start = meteorFrom - asteroidFrom;
            DVec3 end = meteorTo - asteroidTo;
            if (!ShieldMath.SegmentSphereEntry(start.ToVector3(), end.ToVector3(), (float)contactRadius, out float tf)) return false;
            t = tf;
            return true;
        }

        /// <summary>
        /// 접촉 순간(비율 t)의 소행성 중심에서 운석 중심으로 향하는 단위 방향 (월드). 소행성 지표의 충돌 지점 방향이다.
        /// 두 중심이 겹쳐 있으면(방향이 정해지지 않으면) 운석이 날아온 반대 방향(소행성 기준 상대 속도의 역)을 쓴다.
        /// </summary>
        public static DVec3 ContactDirection(DVec3 meteorFrom, DVec3 meteorTo, DVec3 asteroidFrom, DVec3 asteroidTo, double t)
        {
            DVec3 start = meteorFrom - asteroidFrom;
            DVec3 end = meteorTo - asteroidTo;
            DVec3 relative = start + (end - start) * t;
            if (relative.Length > 1e-9) return relative.Normalized;
            DVec3 travel = end - start;
            return travel.Length > 1e-9 ? (-travel).Normalized : new DVec3(0.0, 1.0, 0.0);
        }
    }
}
