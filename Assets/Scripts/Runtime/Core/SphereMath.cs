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

        /// <summary>
        /// 광선과 구의 가장 가까운 교점까지의 거리 t. 광선 방향은 정규화돼 있어야 한다.
        /// 반지름 6000m 에서는 float 로 |oc|² - r² 를 빼면 자릿수가 날아가(지평선 근처 광선에서 cm 단위 오차) double 로 계산한다.
        /// </summary>
        public static bool RaySphere(Ray ray, Vector3 center, float radius, out float t)
        {
            double ocx = (double)ray.origin.x - center.x;
            double ocy = (double)ray.origin.y - center.y;
            double ocz = (double)ray.origin.z - center.z;
            double b = ocx * ray.direction.x + ocy * ray.direction.y + ocz * ray.direction.z;
            double c = ocx * ocx + ocy * ocy + ocz * ocz - (double)radius * radius;
            double disc = b * b - c;
            t = 0f;
            if (disc < 0.0) return false;

            double s = System.Math.Sqrt(disc);
            double t0 = -b - s;
            double t1 = -b + s;
            if (t0 >= 0.0) { t = (float)t0; return true; }
            if (t1 >= 0.0) { t = (float)t1; return true; }
            return false;
        }

        /// <summary>
        /// 단위 벡터 from 을 to 로 보내는 최단 호 회전. 반각 공식 (a x b, 1 + a·b)이라 두 벡터가 거의 같을 때(걸을 때 매 프레임 수 마이크로 라디안)
        /// Quaternion.FromToRotation 보다 정확하다.
        /// </summary>
        public static Quaternion AlignRotation(Vector3 from, Vector3 to)
        {
            float dot = Vector3.Dot(from, to);
            if (dot < -0.9999f) return Quaternion.FromToRotation(from, to);
            Vector3 c = Vector3.Cross(from, to);
            return Quaternion.Normalize(new Quaternion(c.x, c.y, c.z, 1f + dot));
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

        /// <summary>
        /// 축(axis) 둘레로 누적 각도(도) 만큼 돈 자전 회전. 각도를 double 로 받아 double 로 계산한 뒤 쿼터니언으로 내린다
        /// (float 쿼터니언을 매 프레임 곱해 가지 않으므로 오차가 쌓이지 않는다). Planet 의 자전과 운석 생성 방향의 자전 보정이 같은 함수를 쓴다.
        /// </summary>
        public static Quaternion SpinRotation(Vector3 axis, double degrees)
        {
            double ax = axis.x, ay = axis.y, az = axis.z;
            double inv = 1.0 / System.Math.Sqrt(ax * ax + ay * ay + az * az);
            double half = degrees * (System.Math.PI / 360.0);
            double s = System.Math.Sin(half) * inv;
            return new Quaternion((float)(ax * s), (float)(ay * s), (float)(az * s), (float)System.Math.Cos(half));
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
