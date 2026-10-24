using System;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 구체 행성. 천천히 자전하고, 생명력을 가지며, 모든 중력의 중심이다. (CelestialBody 의 하나. 반지름/중력/구면 기하는 기반 클래스)
    /// 구조: Planet(루트, 스케일 1, 자전) → Surface(구체 메시+콜라이더, 스케일 = 지름)
    /// 건물/파편/전선은 루트의 자식으로 두어 행성과 함께 돈다. (Surface의 스케일을 물려받지 않는다.)
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class Planet : CelestialBody
    {
        public static Planet Current { get; private set; }

        [SerializeField] Transform surface;

        Vector3 axis = Vector3.up;
        float radius = 150f;
        float gravity = 22f;

        public override string BodyName => "행성";
        public override float Radius => radius;
        public override float Gravity => gravity;
        public float Life { get; private set; } = 1000f;
        public float MaxLife { get; private set; } = 1000f;
        public float RotationSpeedDeg { get; set; }

        public Vector3 Axis => axis;
        public float LifeRatio => EnergyMath.LifeRatio(Life, MaxLife);
        public bool IsDead => Life <= 0f;

        /// <summary>(현재 생명력, 최대 생명력)</summary>
        public event Action<float, float> LifeChanged;
        public event Action Died;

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
            radius = s.radius;
            gravity = s.gravity;
            MaxLife = s.maxLife;
            Life = s.maxLife;
            RotationSpeedDeg = s.rotationSpeedDeg;
            axis = (Quaternion.AngleAxis(s.axisTiltDeg, Vector3.forward) * Vector3.up).normalized;
            // 표면 메시의 극(격자선이 모이는 곳)을 자전축에 맞춘다. 지구본처럼 극을 중심으로 도는 모양이 되고,
            // 월드 +Y(보통 플레이어 시작점 부근)에 격자 극이 오지 않는다.
            transform.rotation = Quaternion.FromToRotation(Vector3.up, axis);
            if (surface != null) surface.localScale = Vector3.one * (radius * 2f);
            Physics.SyncTransforms(); // 충돌 구체가 새 반지름/자세로 바로 반영되게 (다음 물리 갱신까지 낡은 크기로 남지 않도록)
            LifeChanged?.Invoke(Life, MaxLife);
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            Current = this;
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            if (Current == this) Current = null;
        }

        void Update()
        {
            if (RotationSpeedDeg != 0f && !IsDead) Rotate(RotationSpeedDeg * Time.deltaTime);
        }

        /// <summary>자전축을 중심으로 degrees 만큼 돈다. 행성 위에 얹힌 객체는 Moved 이벤트(delta)로 따라 돈다.</summary>
        public void Rotate(float degrees)
        {
            Quaternion q = Quaternion.AngleAxis(degrees, axis);
            MoveTo(transform.position, q * transform.rotation);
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
    }
}
