using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// "운석대" 방향 샘플링. 웨이브마다 정한 중심 방향 주위의 원뿔(반각) 안에서 방향을 뽑는다.
    /// 반각이 180도면 원뿔이 구 전체가 되어 완전 무작위가 된다.
    /// </summary>
    public static class MeteorBelt
    {
        /// <summary>원뿔이 구 전체로 취급되는 반각(도)</summary>
        public const float FullSphereAngle = 179.999f;

        public static Vector3 SampleDirection(Vector3 beltCenter, float halfAngleDeg, System.Random rng)
        {
            float half = Mathf.Clamp(halfAngleDeg, 0f, 180f);
            if (half >= FullSphereAngle) return SphereMath.RandomUnitVector(rng);

            Vector3 axis = beltCenter.sqrMagnitude > 1e-8f ? beltCenter.normalized : Vector3.up;

            // 구면 위 원뿔 영역에서 면적이 균일하도록 cosθ를 균일하게 뽑는다.
            float cosHalf = Mathf.Cos(half * Mathf.Deg2Rad);
            float cosT = Mathf.Lerp(cosHalf, 1f, (float)rng.NextDouble());
            float sinT = Mathf.Sqrt(Mathf.Max(0f, 1f - cosT * cosT));
            float phi = (float)(rng.NextDouble() * 2.0 * System.Math.PI);

            Vector3 t1 = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.99f ? Vector3.up : Vector3.right).normalized;
            Vector3 t2 = Vector3.Cross(axis, t1);
            return axis * cosT + (t1 * Mathf.Cos(phi) + t2 * Mathf.Sin(phi)) * sinT;
        }
    }
}
