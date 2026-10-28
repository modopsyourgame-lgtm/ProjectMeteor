using System;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 운석 낙하 허용 구역의 순수 계산 (상태 없음). 모든 방향은 행성 로컬 단위 벡터, 거리는 지표를 따라 잰 호 길이(m)다.
    ///  - 구역 = 플레이어 최초 스폰 지점(행성 로컬 방향)을 중심으로 한 구면 캡. 반경(t) = startRadius + (최대반경 - startRadius) x clamp01(t / maxReachSeconds)^exponent,
    ///    최대반경 = π x 행성 반지름 (스폰 지점의 대척점까지 = 구 전체).
    ///  - 운석은 월드에서 행성 중심으로 곧게 떨어지고 그동안 행성이 자전하므로, 충돌 지점(행성 좌표계)을 구역 안에 두려면
    ///    생성 방향을 낙하 시간 동안의 자전만큼 미리 돌려야 한다 (<see cref="SpawnDirection"/>).
    /// </summary>
    public static class DropZoneMath
    {
        /// <summary>목표 방향이 구역 밖이면 다시 뽑는 최대 횟수. 알고리즘 보호용 상수이지 게임 수치가 아니다 (원뿔이 구역을 덮지 못하는 경우의 채택률은 약 25% 이상이라 평소에는 몇 번 안에 끝난다).</summary>
        public const int MaxResampleAttempts = 4096;

        /// <summary>그래도 구역 밖이면 경계에서 이만큼(rad) 안쪽으로 클램프한다. float 반올림(약 6e-8 rad)이 경계를 넘지 않게 하는 여유다 (반지름 6000m 에서 6mm).</summary>
        public const double ClampInsetRad = 1e-6;

        /// <summary>구 전체를 덮는 호 길이 = π x 행성 반지름 (스폰 지점의 대척점까지)</summary>
        public static float MaxRadius(float planetRadius) => (float)(Math.PI * planetRadius);

        /// <summary>0~1 시간 비율의 거듭제곱. 유효하지 않은 지수는 선형으로 처리한다.</summary>
        static double Shape(float exponent, double u)
        {
            double p = exponent > 0f && !float.IsInfinity(exponent) ? exponent : 1.0;
            return Math.Pow(u, p);
        }

        /// <summary>시각 seconds(게임 진행 시간)의 구역 반경 (m, 호 길이). 0 ~ π x 행성 반지름으로 제한한다. maxReachSeconds 가 0 이하면 처음부터 구 전체.</summary>
        public static double RadiusDouble(DropZoneConfig c, float planetRadius, double seconds)
        {
            double max = Math.PI * planetRadius;
            double start = Math.Max(0.0, c.startRadius);
            double u = c.maxReachSeconds > 0f ? Math.Min(1.0, Math.Max(0.0, seconds / c.maxReachSeconds)) : 1.0;
            double r = start + (max - start) * Shape(c.exponent, u);
            return Math.Min(r, max);
        }

        /// <summary><see cref="RadiusDouble"/>의 float 값</summary>
        public static float Radius(DropZoneConfig c, float planetRadius, double seconds) => (float)RadiusDouble(c, planetRadius, seconds);

        /// <summary>구역의 반각(rad) = 반경 / 행성 반지름. 구 전체면 정확히 π.</summary>
        public static double HalfAngleRad(DropZoneConfig c, float planetRadius, double seconds)
        {
            if (planetRadius <= 0f) return Math.PI;
            double half = RadiusDouble(c, planetRadius, seconds) / planetRadius;
            return half >= Math.PI - 1e-9 ? Math.PI : half;
        }

        /// <summary>두 방향 사이 각도(rad). double 로 계산하고 atan2 라서 작은 각도도 정확하다. 단위 벡터가 아니어도 된다.</summary>
        public static double AngleRad(Vector3 a, Vector3 b)
        {
            double ax = a.x, ay = a.y, az = a.z, bx = b.x, by = b.y, bz = b.z;
            double cx = ay * bz - az * by;
            double cy = az * bx - ax * bz;
            double cz = ax * by - ay * bx;
            return Math.Atan2(Math.Sqrt(cx * cx + cy * cy + cz * cz), ax * bx + ay * by + az * bz);
        }

        /// <summary>방향 dir 이 구역(중심 zoneCenter, 반각 halfAngleRad) 안(경계 포함)인가. 반각이 π 이상이면 항상 true.</summary>
        public static bool Contains(Vector3 zoneCenter, double halfAngleRad, Vector3 dir)
        {
            return halfAngleRad >= Math.PI || AngleRad(zoneCenter, dir) <= halfAngleRad;
        }

        /// <summary>
        /// 구역 안에서 면적이 균일한 무작위 방향 (웨이브의 운석대 중심을 뽑을 때 쓴다). MeteorBelt.SampleDirection 을 구역 중심/반각으로 부른다.
        /// float 오차로 경계 밖에 나오면 다시 뽑고, 끝내 안 되면 경계 안쪽으로 클램프한다.
        /// </summary>
        public static Vector3 SampleInZone(Vector3 zoneCenter, double halfAngleRad, System.Random rng, out int attempts, out bool clamped)
        {
            float halfDeg = (float)(halfAngleRad * (180.0 / Math.PI));
            Vector3 last = zoneCenter;
            for (attempts = 1; attempts <= MaxResampleAttempts; attempts++)
            {
                last = MeteorBelt.SampleDirection(zoneCenter, halfDeg, rng);
                if (Contains(zoneCenter, halfAngleRad, last))
                {
                    clamped = false;
                    return last;
                }
            }
            attempts = MaxResampleAttempts;
            clamped = true;
            return ClampIntoZone(zoneCenter, halfAngleRad, last);
        }

        /// <summary>
        /// 운석 하나의 충돌 목표 방향. 기존 운석대 방식(MeteorBelt.SampleDirection: 벨트 중심 둘레 반각 beltHalfAngleDeg 원뿔, 180 이면 구 전체)으로 뽑되
        /// 구역 밖이면 다시 뽑는다 (최대 <see cref="MaxResampleAttempts"/>회). 그래도 안 되면 마지막 표본을 구역 경계 안쪽으로 클램프한다.
        /// 결과는 '원뿔 ∩ 구역' 안에서 면적이 균일하다 (클램프가 없다면).
        /// 원뿔이 구역 전체를 덮는 경우(반각 180 이거나, 벨트 중심~구역 중심 각 + 구역 반각 &lt;= 벨트 반각)에는 '원뿔 ∩ 구역' 이 곧 구역이라서
        /// 다시 뽑기로는 효율이 너무 나쁘다(시작 구역 2.9° 대 원뿔 25° 에서 채택률 1.3%, 반각 180 에서 0.06%). 같은 분포를 구역에서 직접 뽑는다.
        /// </summary>
        public static Vector3 SampleImpactDirection(Vector3 zoneCenter, double zoneHalfAngleRad, Vector3 beltCenter, float beltHalfAngleDeg,
            System.Random rng, out int attempts, out bool clamped)
        {
            if (ConeCoversZone(zoneCenter, zoneHalfAngleRad, beltCenter, beltHalfAngleDeg))
            {
                return SampleInZone(zoneCenter, zoneHalfAngleRad, rng, out attempts, out clamped);
            }

            Vector3 last = beltCenter;
            for (attempts = 1; attempts <= MaxResampleAttempts; attempts++)
            {
                last = MeteorBelt.SampleDirection(beltCenter, beltHalfAngleDeg, rng);
                if (Contains(zoneCenter, zoneHalfAngleRad, last))
                {
                    clamped = false;
                    return last;
                }
            }
            attempts = MaxResampleAttempts;
            clamped = true;
            return ClampIntoZone(zoneCenter, zoneHalfAngleRad, last);
        }

        /// <summary>벨트 원뿔(중심 beltCenter, 반각 beltHalfAngleDeg)이 구역 전체를 덮는가. 반각이 구 전체(MeteorBelt.FullSphereAngle 이상)면 항상 true.</summary>
        public static bool ConeCoversZone(Vector3 zoneCenter, double zoneHalfAngleRad, Vector3 beltCenter, float beltHalfAngleDeg)
        {
            if (beltHalfAngleDeg >= MeteorBelt.FullSphereAngle) return true;
            if (zoneHalfAngleRad >= Math.PI) return false;
            return AngleRad(beltCenter, zoneCenter) + zoneHalfAngleRad <= beltHalfAngleDeg * (Math.PI / 180.0);
        }

        /// <summary>
        /// dir 이 구역 밖이면 구역 중심에서 dir 쪽으로 가는 대원 위의 경계 안쪽 점(경계에서 ClampInsetRad 만큼 안)으로 옮긴다. 이미 안이면 그대로.
        /// </summary>
        public static Vector3 ClampIntoZone(Vector3 zoneCenter, double halfAngleRad, Vector3 dir)
        {
            if (Contains(zoneCenter, halfAngleRad, dir)) return dir;

            double cx = zoneCenter.x, cy = zoneCenter.y, cz = zoneCenter.z;
            double cl = Math.Sqrt(cx * cx + cy * cy + cz * cz);
            if (cl < 1e-12) { cx = 0.0; cy = 1.0; cz = 0.0; cl = 1.0; }
            cx /= cl; cy /= cl; cz /= cl;

            // dir 에서 중심 성분을 뺀 접선 방향 t (중심 둘레 어느 쪽으로 벗어났는지)
            double dx = dir.x, dy = dir.y, dz = dir.z;
            double dot = dx * cx + dy * cy + dz * cz;
            double tx = dx - cx * dot, ty = dy - cy * dot, tz = dz - cz * dot;
            double tl = Math.Sqrt(tx * tx + ty * ty + tz * tz);
            if (tl < 1e-12)
            {
                // dir 이 중심의 정반대(또는 거의 같은 방향): 중심과 수직인 아무 방향을 고른다
                double ux = Math.Abs(cy) < 0.9 ? 0.0 : 1.0, uy = Math.Abs(cy) < 0.9 ? 1.0 : 0.0, uz = 0.0;
                tx = cy * uz - cz * uy; ty = cz * ux - cx * uz; tz = cx * uy - cy * ux;
                tl = Math.Sqrt(tx * tx + ty * ty + tz * tz);
            }
            tx /= tl; ty /= tl; tz /= tl;

            double a = Math.Max(0.0, halfAngleRad - ClampInsetRad);
            for (int i = 0; i < 8; i++)
            {
                double ca = Math.Cos(a), sa = Math.Sin(a);
                var r = new Vector3((float)(cx * ca + tx * sa), (float)(cy * ca + ty * sa), (float)(cz * ca + tz * sa));
                if (Contains(zoneCenter, halfAngleRad, r)) return r;
                a = Math.Max(0.0, a - ClampInsetRad);
            }
            return new Vector3((float)cx, (float)cy, (float)cz);
        }

        /// <summary>운석이 생성 고도에서 지표(운석 구체가 닿는 거리)까지 떨어지는 시간(초) = (생성 고도 - 운석 반경) / 낙하 속도</summary>
        public static float FallSeconds(float spawnAltitude, float meteorRadius, float fallSpeed)
        {
            return fallSpeed > 0f ? Mathf.Max(0f, spawnAltitude - meteorRadius) / fallSpeed : 0f;
        }

        /// <summary>
        /// 자전 보정: 행성 로컬 목표 방향 localTarget 에 떨어지는 운석의 '생성 순간 월드 방향'.
        /// 운석은 월드에서 곧게 떨어지므로 방향이 변하지 않는다. 낙하가 끝나는 순간 행성의 누적 자전 각도는 spinNowDeg + 자전 속도 x fallSeconds 이고,
        /// 그때 로컬 목표가 놓이는 월드 방향 = 그 각도의 자전 회전 x localTarget 이다. 자전 속도가 0 이면 보정은 없다 (현재 회전 x localTarget).
        /// </summary>
        /// <param name="spinAxis">행성 자전축 (월드)</param>
        /// <param name="spinNowDeg">생성 순간 행성의 누적 자전 각도 (도)</param>
        /// <param name="spinRateDegPerSec">행성 자전 속도 (도/초)</param>
        /// <param name="fallSeconds">이 운석의 낙하 시간 (초)</param>
        public static Vector3 SpawnDirection(Vector3 localTarget, Vector3 spinAxis, double spinNowDeg, float spinRateDegPerSec, float fallSeconds)
        {
            double spinAtImpact = spinNowDeg + (double)spinRateDegPerSec * fallSeconds;
            return SphereMath.SpinRotation(spinAxis, spinAtImpact) * localTarget;
        }
    }
}
