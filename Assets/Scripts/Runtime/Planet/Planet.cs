using System;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 구체 행성. 천천히 자전하고, 생명력을 가지며, 모든 중력의 중심이다.
    /// 구조: Planet(루트, 스케일 1, 자전) → Surface(구체 메시+콜라이더, 스케일 = 지름)
    /// 건물/파편/전선은 루트의 자식으로 두어 행성과 함께 돈다. (Surface의 스케일을 물려받지 않는다.)
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class Planet : MonoBehaviour
    {
        public static Planet Current { get; private set; }

        [SerializeField] Transform surface;

        Vector3 axis = Vector3.up;

        public float Radius { get; private set; } = 150f;
        public float Life { get; private set; } = 1000f;
        public float MaxLife { get; private set; } = 1000f;
        public float Gravity { get; private set; } = 22f;
        public float RotationSpeedDeg { get; set; }

        public Vector3 Center => transform.position;
        public Vector3 Axis => axis;
        public float LifeRatio => EnergyMath.LifeRatio(Life, MaxLife);
        public bool IsDead => Life <= 0f;

        /// <summary>(현재 생명력, 최대 생명력)</summary>
        public event Action<float, float> LifeChanged;
        public event Action Died;
        /// <summary>자전할 때마다 그 프레임의 회전량을 알린다. 행성 위에 얹혀 움직이는 객체(플레이어, 낙하 중인 파편)가 따라 돌기 위해 쓴다.</summary>
        public event Action<Quaternion> Rotated;

        /// <param name="surfaceMesh">지름 1짜리 구체 메시. 없으면 촘촘한 공용 구체를 쓴다.</param>
        public static Planet Create(PlanetConfig settings, Material surfaceMaterial, Mesh surfaceMesh = null)
        {
            var root = new GameObject("Planet");
            var planet = root.AddComponent<Planet>();
            GameObject surf = Prims.Create("Surface", surfaceMesh != null ? surfaceMesh : SphereMeshBuilder.Shared,
                surfaceMaterial, root.transform, Vector3.zero, Vector3.one);
            surf.AddComponent<SphereCollider>();
            planet.surface = surf.transform;
            planet.Configure(settings);
            return planet;
        }

        public void Configure(PlanetConfig s)
        {
            Radius = s.radius;
            Gravity = s.gravity;
            MaxLife = s.maxLife;
            Life = s.maxLife;
            RotationSpeedDeg = s.rotationSpeedDeg;
            axis = (Quaternion.AngleAxis(s.axisTiltDeg, Vector3.forward) * Vector3.up).normalized;
            // 표면 메시의 극(격자선이 모이는 곳)을 자전축에 맞춘다. 지구본처럼 극을 중심으로 도는 모양이 되고,
            // 월드 +Y(보통 플레이어 시작점 부근)에 격자 극이 오지 않는다.
            transform.rotation = Quaternion.FromToRotation(Vector3.up, axis);
            if (surface != null) surface.localScale = Vector3.one * (Radius * 2f);
            Physics.SyncTransforms(); // 충돌 구체가 새 반지름/자세로 바로 반영되게 (다음 물리 갱신까지 낡은 크기로 남지 않도록)
            LifeChanged?.Invoke(Life, MaxLife);
        }

        void OnEnable()
        {
            Current = this;
        }

        void OnDisable()
        {
            if (Current == this) Current = null;
        }

        void Update()
        {
            if (RotationSpeedDeg != 0f && !IsDead) Rotate(RotationSpeedDeg * Time.deltaTime);
        }

        public void Rotate(float degrees)
        {
            Quaternion q = Quaternion.AngleAxis(degrees, axis);
            transform.rotation = q * transform.rotation;
            Rotated?.Invoke(q);
            Physics.SyncTransforms(); // 자식 콜라이더가 한 프레임 늦게 따라오지 않도록
        }

        public void ApplyDamage(float amount)
        {
            if (amount <= 0f || IsDead) return;
            Life = Mathf.Max(0f, Life - amount);
            LifeChanged?.Invoke(Life, MaxLife);
            if (Life <= 0f) Died?.Invoke();
        }

        /// <summary>생명력을 직접 지정한다. (디버그/테스트용)</summary>
        public void SetLife(float life)
        {
            Life = Mathf.Clamp(life, 0f, MaxLife);
            LifeChanged?.Invoke(Life, MaxLife);
            if (Life <= 0f) Died?.Invoke();
        }

        /// <summary>해당 위치에서의 '위'(중심에서 바깥쪽)</summary>
        public Vector3 UpAt(Vector3 position) => SphereMath.DirectionFromCenter(position, Center);

        /// <summary>해당 위치에서의 중력 가속도 벡터(중심 방향)</summary>
        public Vector3 GravityAt(Vector3 position) => -UpAt(position) * Gravity;

        /// <summary>해당 위치 바로 아래(중심 방향)의 지표 점</summary>
        public Vector3 SurfacePointBelow(Vector3 position) => SphereMath.SurfacePoint(position, Center, Radius);

        /// <summary>지표 점으로부터 거리(지표를 따라)</summary>
        public float SurfaceDistance(Vector3 a, Vector3 b) => SphereMath.SurfaceDistance(a, b, Center, Radius);
    }
}
