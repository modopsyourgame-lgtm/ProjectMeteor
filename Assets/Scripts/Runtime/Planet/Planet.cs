using System;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 구체 행성. 천천히 자전하고, 생명력을 가지며, 모든 중력의 중심이다. (CelestialBody 의 하나. 반지름/중력/구면 기하는 기반 클래스)
    /// 구조: Planet(루트, 스케일 1, 자전)
    ///        ├ Surface (PlanetSurface: 큐브스피어 청크 + LOD, 청크는 이 아래 런타임 생성)
    ///        └ Collision (반지름 R 의 SphereCollider 하나. 청크에는 콜라이더가 없다)
    /// 건물/파편/전선은 루트의 자식으로 두어 행성과 함께 돈다.
    /// 지면 높이의 기준은 언제나 분석 구체(반지름 R)이고, 보이는 청크 메시는 그것을 근사하는 시각 요소다.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class Planet : CelestialBody
    {
        public static Planet Current { get; private set; }

        [SerializeField] PlanetSurface surface;
        [SerializeField] SphereCollider collision;

        Vector3 axis = Vector3.up;
        float radius = 6000f;
        float gravity = 22f;
        double spinDegrees;
        PlanetSurfaceConfig surfaceSettings;

        public override string BodyName => "행성";
        public override float Radius => radius;
        public override Collider SurfaceCollider => collision;
        public override float Gravity => gravity;
        public float Life { get; private set; } = 1000f;
        public float MaxLife { get; private set; } = 1000f;
        public float RotationSpeedDeg { get; set; }

        public Vector3 Axis => axis;
        public float LifeRatio => EnergyMath.LifeRatio(Life, MaxLife);
        public bool IsDead => Life <= 0f;

        /// <summary>표면 청크 컴포넌트 (지표 렌더링)</summary>
        public PlanetSurface Surface => surface;

        /// <summary>지금까지 누적한 자전 각도(도). double 로 쌓고 매번 이 값에서 회전을 다시 만든다 (쿼터니언 곱 누적 오차 없음)</summary>
        public double SpinDegrees => spinDegrees;

        /// <summary>(현재 생명력, 최대 생명력)</summary>
        public event Action<float, float> LifeChanged;
        public event Action Died;

        /// <param name="surfaceSettings">표면 청크 설정. null 이면 기본값</param>
        /// <param name="surfaceMaterial">지표 재질 (청크가 공유). null 이면 컴포넌트에 연결된 재질</param>
        public static Planet Create(PlanetConfig settings, PlanetSurfaceConfig surfaceSettings, Material surfaceMaterial)
        {
            var root = new GameObject("Planet");
            var planet = root.AddComponent<Planet>();
            planet.Configure(settings, surfaceSettings, surfaceMaterial);
            return planet;
        }

        void EnsureParts()
        {
            if (surface == null)
            {
                var go = new GameObject("Surface");
                go.transform.SetParent(transform, false);
                surface = go.AddComponent<PlanetSurface>();
            }
            if (collision == null)
            {
                var go = new GameObject("Collision");
                go.transform.SetParent(transform, false);
                collision = go.AddComponent<SphereCollider>();
            }
        }

        public void Configure(PlanetConfig s, PlanetSurfaceConfig surfaceConfig = null, Material surfaceMaterial = null)
        {
            EnsureParts();
            radius = s.radius;
            gravity = s.gravity;
            MaxLife = s.maxLife;
            Life = s.maxLife;
            RotationSpeedDeg = s.rotationSpeedDeg;
            axis = (Quaternion.AngleAxis(s.axisTiltDeg, Vector3.forward) * Vector3.up).normalized;

            // 큐브스피어 표면에는 UV 극점이 없어 메시를 자전축에 맞출 필요가 없다 -> 루트 회전은 항등에서 시작하고
            // 자전축은 월드에서 기울어진 채로 도는 회전으로만 쓴다. (1차의 '루트를 자전축에 정렬' 코드 제거)
            spinDegrees = 0.0;
            transform.rotation = Quaternion.identity;

            collision.center = Vector3.zero;
            collision.radius = radius;

            if (surfaceConfig != null) surfaceSettings = surfaceConfig;
            if (surfaceSettings == null) surfaceSettings = new PlanetSurfaceConfig();
            surface.Configure(radius, surfaceSettings, surfaceMaterial);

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
            if (SimulationLoop.IsDriving) return; // 5차 1단계: 시간 배속 중에는 SimulationLoop 가 하위 스텝마다 Step 을 부른다
            Step(Time.deltaTime);
        }

        /// <summary>자전을 dt(초) 만큼 진행한다. 자전 속도가 0 이거나 행성이 파괴됐으면 아무것도 하지 않는다. Update 와 시간 배속 구동기, 테스트가 같은 경로를 쓴다.</summary>
        public void Step(float dt)
        {
            if (RotationSpeedDeg != 0f && !IsDead) Rotate(RotationSpeedDeg * dt);
        }

        /// <summary>행성 지표에 고정된 점의 월드 속도: 자전 각속도(자전축 둘레, 도/초 -> 라디안/초) x 중심에서 그 점까지의 벡터. 자전이 멈췄거나(RotationSpeedDeg 0 · 행성 파괴) 0 이다.</summary>
        public override Vector3 VelocityAt(DVec3 worldPoint)
        {
            if (RotationSpeedDeg == 0f || IsDead) return Vector3.zero;
            Vector3 fromCenter = (worldPoint - CenterExact).ToVector3();
            return Vector3.Cross(axis * (RotationSpeedDeg * Mathf.Deg2Rad), fromCenter);
        }

        /// <summary>자전축을 중심으로 degrees 만큼 돈다. 행성 위에 얹힌 객체는 Moved 이벤트로 따라 돈다.</summary>
        public void Rotate(float degrees)
        {
            spinDegrees += degrees;
            MoveTo(transform.position, SpinRotation(spinDegrees));
        }

        /// <summary>누적 자전 각도가 degrees 일 때의 행성 회전 (월드). 지금 각도가 아니어도 된다 - 앞으로의 자전을 미리 계산하는 데 쓴다 (운석 생성 방향의 자전 보정).</summary>
        public Quaternion RotationAtSpin(double degrees) => SpinRotation(degrees);

        /// <summary>누적 각도(double)에서 자전 회전을 직접 만든다. float 쿼터니언을 매 프레임 곱해 가지 않으므로 오차가 쌓이지 않는다.</summary>
        Quaternion SpinRotation(double degrees) => SphereMath.SpinRotation(axis, degrees);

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
