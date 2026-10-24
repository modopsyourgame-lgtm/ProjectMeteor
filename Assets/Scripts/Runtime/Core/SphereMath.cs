using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>구(행성) 위의 기하 계산 모음. 상태가 없는 순수 함수.</summary>
    public static class SphereMath
    {
        public static Vector3 DirectionFromCenter(Vector3 point, Vector3 center)
        {
            Vector3 d = point - center;
            float m = d.magnitude;
            return m > 1e-6f ? d / m : Vector3.up;
        }

        public static Vector3 SurfacePoint(Vector3 point, Vector3 center, float radius)
        {
            return center + DirectionFromCenter(point, center) * radius;
        }

        /// <summary>두 방향 사이 각도(도). acos 대신 atan2를 써서 작은 각도에서도 정확하다.</summary>
        public static float AngleBetween(Vector3 a, Vector3 b)
        {
            return Mathf.Atan2(Vector3.Cross(a, b).magnitude, Vector3.Dot(a, b)) * Mathf.Rad2Deg;
        }

        /// <summary>지표를 따라 잰 거리(m). 두 점의 높이는 무시하고 중심에서 본 방향만 쓴다.</summary>
        public static float SurfaceDistance(Vector3 a, Vector3 b, Vector3 center, float radius)
        {
            float deg = AngleBetween(DirectionFromCenter(a, center), DirectionFromCenter(b, center));
            return radius * deg * Mathf.Deg2Rad;
        }

        /// <summary>광선과 구의 가장 가까운 교점까지의 거리 t. 광선 방향은 정규화돼 있어야 한다.</summary>
        public static bool RaySphere(Ray ray, Vector3 center, float radius, out float t)
        {
            Vector3 oc = ray.origin - center;
            float b = Vector3.Dot(oc, ray.direction);
            float c = oc.sqrMagnitude - radius * radius;
            float disc = b * b - c;
            t = 0f;
            if (disc < 0f) return false;

            float s = Mathf.Sqrt(disc);
            float t0 = -b - s;
            float t1 = -b + s;
            if (t0 >= 0f) { t = t0; return true; }
            if (t1 >= 0f) { t = t1; return true; }
            return false;
        }

        /// <summary>표면 법선을 위쪽으로 세우고, 앞쪽은 forwardHint를 접평면에 투영해 정한다.</summary>
        public static Quaternion SurfaceRotation(Vector3 normal, Vector3 forwardHint)
        {
            Vector3 f = Vector3.ProjectOnPlane(forwardHint, normal);
            if (f.sqrMagnitude < 1e-6f) f = Vector3.ProjectOnPlane(Vector3.forward, normal);
            if (f.sqrMagnitude < 1e-6f) f = Vector3.ProjectOnPlane(Vector3.right, normal);
            return Quaternion.LookRotation(f.normalized, normal);
        }

        /// <summary>
        /// dir 이 축(axis)의 어느 극에서든 minAngleDeg 보다 가까우면, 같은 경도 방향으로 그 각도만큼 떨어진 위치로 밀어낸다.
        /// 극 근처는 위도/경도 격자선이 한 점으로 모여 걷기에도, 보기에도 어색하기 때문이다.
        /// </summary>
        public static Vector3 PushAwayFromPoles(Vector3 dir, Vector3 axis, float minAngleDeg)
        {
            Vector3 d = dir.normalized;
            Vector3 a = axis.normalized;
            float angle = AngleBetween(d, a);
            if (Mathf.Min(angle, 180f - angle) >= minAngleDeg) return d;

            Vector3 around = Vector3.ProjectOnPlane(d, a);
            if (around.sqrMagnitude < 1e-8f) around = Vector3.ProjectOnPlane(Vector3.forward, a);
            if (around.sqrMagnitude < 1e-8f) around = Vector3.ProjectOnPlane(Vector3.right, a);
            around.Normalize();

            float target = (angle < 90f ? minAngleDeg : 180f - minAngleDeg) * Mathf.Deg2Rad;
            return (a * Mathf.Cos(target) + around * Mathf.Sin(target)).normalized;
        }

        /// <summary>구 전체에서 균일한 무작위 방향.</summary>
        public static Vector3 RandomUnitVector(System.Random rng)
        {
            float z = (float)(rng.NextDouble() * 2.0 - 1.0);
            float phi = (float)(rng.NextDouble() * 2.0 * System.Math.PI);
            float r = Mathf.Sqrt(Mathf.Max(0f, 1f - z * z));
            return new Vector3(r * Mathf.Cos(phi), z, r * Mathf.Sin(phi));
        }
    }
}
