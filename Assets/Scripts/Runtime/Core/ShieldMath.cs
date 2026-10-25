using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 선분과 구의 교차 판정 (순수 함수, 2차 4단계). 보호막 돔의 접촉(운석이 이전 위치에서 새 위치로 움직인 선분과 돔 구)과
    /// 미사일의 명중(미사일이 움직인 선분과 표적 구)이 같이 쓴다. 한 프레임에 구의 지름보다 더 멀리 움직여도 뚫고 지나가지 않는다(터널링 방지).
    /// 둘 다 구도 움직이므로 호출하는 쪽이 '구 중심에 대한 상대 위치'로 시작점/끝점을 만들어 준다
    /// (시작점 = 시작 시각의 움직이는 점 - 시작 시각의 구 중심, 끝점 = 끝 시각의 점 - 끝 시각의 구 중심; 둘 다 프레임 안에서 직선으로 움직였다고 본다).
    /// 계산은 double 로 한다 (좌표가 6000m 쯤이라 float 로 이차식을 풀면 판정 경계에서 cm 오차가 난다).
    /// </summary>
    public static class ShieldMath
    {
        /// <summary>
        /// 상대 선분 start -> end 가 원점 중심 반지름 radius 인 구에 처음 닿는 비율 t (0 = start, 1 = end).
        /// start 가 이미 구 안(경계 포함)이면 t = 0 으로 닿은 것으로 본다. 구를 한 번도 못 건드리면 false.
        /// </summary>
        public static bool SegmentSphereEntry(Vector3 start, Vector3 end, float radius, out float t)
        {
            t = 0f;
            if (!(radius >= 0f)) return false;
            double ax = start.x, ay = start.y, az = start.z;
            double r2 = (double)radius * radius;
            double c = ax * ax + ay * ay + az * az - r2;
            if (c <= 0.0) return true; // 시작점이 이미 구 안

            double dx = (double)end.x - ax, dy = (double)end.y - ay, dz = (double)end.z - az;
            double a = dx * dx + dy * dy + dz * dz;
            if (a <= 0.0) return false; // 움직이지 않았고 구 밖
            double b = ax * dx + ay * dy + az * dz; // (이차식 a t^2 + 2 b t + c = 0)
            double disc = b * b - a * c;
            if (disc < 0.0) return false;

            double s = (-b - System.Math.Sqrt(disc)) / a; // 구 밖에서 시작하므로 작은 근이 들어가는 시각
            if (s < 0.0 || s > 1.0) return false;
            t = (float)s;
            return true;
        }

        /// <summary>상대 선분 start -> end 위의 점과 원점 사이의 최소 거리 (측정/보고용: 미사일이 표적에 얼마나 가까이 지나갔는가).</summary>
        public static float SegmentMinDistanceToOrigin(Vector3 start, Vector3 end)
        {
            double ax = start.x, ay = start.y, az = start.z;
            double dx = (double)end.x - ax, dy = (double)end.y - ay, dz = (double)end.z - az;
            double a = dx * dx + dy * dy + dz * dz;
            double s = a > 0.0 ? -(ax * dx + ay * dy + az * dz) / a : 0.0;
            if (s < 0.0) s = 0.0;
            else if (s > 1.0) s = 1.0;
            double px = ax + dx * s, py = ay + dy * s, pz = az + dz * s;
            return (float)System.Math.Sqrt(px * px + py * py + pz * pz);
        }
    }
}
