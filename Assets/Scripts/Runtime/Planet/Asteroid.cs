using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 소행성 (2차 7단계). 행성 둘레 원 궤도를 도는 반지름 150m 의 구형 천체로, <see cref="CelestialBody"/> 를 그대로 구현한다 -
    /// 걷기 · 중력 · 건물 부착 · 파편 낙하는 행성과 같은 코드다 (중력은 그 소행성의 중심 방향, 크기는 <c>asteroid.surfaceGravity</c>).
    /// 생명력은 없다. 소행성은 스스로 자전하지 않는다(회전은 항등으로 고정): 움직임은 공전(평행 이동)뿐이다.
    ///
    /// 구조: Asteroid(루트, 스케일 1) ─ Surface(시각 구 메시, 스케일 = 지름, 정점은 반지름 R 의 구 위) + Collision(반지름 R 의 SphereCollider 하나).
    /// 건물/전선/착지한 파편은 루트의 자식이라 같이 움직이고, 플레이어와 낙하 중인 파편은 <see cref="CelestialBody.Moved"/> 로 따라 움직인다.
    /// 루트 스케일이 1 인 이유: 건물이 이 오브젝트의 자식으로 세워지므로 스케일이 건물에 곱해지면 안 된다.
    ///
    /// 위치: 매 프레임 게임 진행 시간(<c>gm.PlayTime</c>)의 해석식(<see cref="OrbitMath"/>)으로 구해 <c>MoveTo</c> 한다 (적분 금지 -> 누적 오차 없음).
    /// 게임 오버로 PlayTime 이 멈추면 같이 멈춘다. 실행 순서 -50: 행성(-100) 다음, 운석(0) 앞 - 운석이 이번 프레임 위치의 소행성과 충돌 판정을 한다.
    /// 위치는 double(<see cref="CenterD"/>)로 들고 있다가 transform(float)에 쓴다 - 원점에서 최대 12150m 떨어져 float 한 칸이 1mm 이므로
    /// 충돌 판정은 float transform 이 아니라 이 double 값을 쓴다.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class Asteroid : CelestialBody
    {
        static readonly List<Asteroid> ActiveList = new List<Asteroid>();

        /// <summary>활성화된 소행성 (운석 충돌 판정이 이 목록을 돈다). <see cref="CelestialBody.All"/> 에는 행성도 들어 있어 따로 둔다.</summary>
        public static IReadOnlyList<Asteroid> Active => ActiveList;

        [SerializeField, Tooltip("시각 구 메시 (스케일 = 지름)")] Transform surface;
        [SerializeField, Tooltip("반지름 R 의 구 콜라이더 (히트스캔 · 카메라 충돌)")] SphereCollider collision;

        GameManager gm;
        AsteroidOrbitConfig orbit;
        string displayName = "소행성";
        float radius = 150f;
        float gravity = 22f;
        float phaseDeg;
        int orbitIndex;
        bool configured;
        DVec3 centerD;
        DVec3 previousCenterD;

        public override string BodyName => displayName;
        public override float Radius => radius;
        public override Collider SurfaceCollider => collision;
        public override float Gravity => gravity;

        /// <summary>소속 궤도 번호 (<c>asteroid.orbits</c> 의 인덱스)</summary>
        public int OrbitIndex => orbitIndex;

        /// <summary>게임 진행 시간 0 일 때의 궤도 각도 (도)</summary>
        public float PhaseDeg => phaseDeg;

        /// <summary>소속 궤도 설정</summary>
        public AsteroidOrbitConfig Orbit => orbit;

        /// <summary>궤도 반지름 (m) = 행성 반지름 + 고도 (소행성 중심까지의 거리)</summary>
        public double OrbitRadius => orbit == null || gm == null ? 0.0 : OrbitMath.OrbitRadius(gm.Planet.Radius, orbit.altitude);

        /// <summary>소행성 중심의 해석 위치 (월드, double). 마지막 <see cref="UpdateOrbit"/> 기준이다. transform.position 은 이 값을 float 로 내린 것(1mm 단위)이다.</summary>
        public DVec3 CenterD => centerD;

        /// <summary>정확한 중심 (월드, double) = <see cref="CenterD"/> (우주선 등 먼 거리를 움직이는 것이 거리를 잴 때 쓴다)</summary>
        public override DVec3 CenterExact => centerD;

        /// <summary>
        /// 소행성에 고정된 점의 월드 속도: 소행성은 자전하지 않으므로 공전 속도(해석식 중심의 시간 변화)가 전부다 - 짧은 시간(0.05초) 앞의 해석 위치와의 차이.
        /// 게임 오버로 게임 진행 시간이 멈추면 소행성도 멈추므로 0 이다 (게임이 없으면 0).
        /// </summary>
        public override Vector3 VelocityAt(DVec3 worldPoint)
        {
            if (!configured || gm == null || gm.State != GameState.Playing) return Vector3.zero;
            const double h = 0.05;
            DVec3 now = ExactCenterAt(gm.PlayTime);
            DVec3 later = ExactCenterAt(gm.PlayTime + h);
            return ((later - now) * (1.0 / h)).ToVector3();
        }

        /// <summary>직전 <see cref="UpdateOrbit"/> 호출 때의 해석 위치. (PreviousCenterD -> CenterD) 가 이번 프레임에 소행성이 움직인 구간이다 (운석 충돌의 상대 선분).</summary>
        public DVec3 PreviousCenterD => previousCenterD;

        /// <summary>이번 프레임에 소행성 중심이 움직인 이동량 (월드, float). 켜진 보호막 돔이 소행성과 함께 움직인 구간을 잡는 데 쓴다.</summary>
        public Vector3 FrameDelta => (centerD - previousCenterD).ToVector3();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => ActiveList.Clear();

        protected override void OnEnable()
        {
            base.OnEnable();
            if (!ActiveList.Contains(this)) ActiveList.Add(this);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            ActiveList.Remove(this);
        }

        /// <summary>
        /// 게임 설정(<c>asteroid</c> 그룹)대로 이 소행성을 정한다: 반지름 · 중력 · 궤도 · 위상 · 이름. 현재 게임 진행 시간의 궤도 위치로 즉시 옮긴다(알림 없음).
        /// </summary>
        public void Configure(GameManager manager, int orbitNumber, float phase, string name)
        {
            gm = manager;
            AsteroidConfig cfg = manager.Config.asteroid;
            radius = cfg.radius;
            gravity = cfg.surfaceGravity;
            orbitIndex = orbitNumber;
            phaseDeg = phase;
            orbit = cfg.orbits[orbitNumber];
            displayName = name;
            gameObject.name = name;

            if (surface != null) surface.localScale = Vector3.one * (radius * 2f);
            if (collision != null)
            {
                collision.center = Vector3.zero;
                collision.radius = radius;
            }

            configured = true;
            centerD = ExactCenterAt(gm.PlayTime);
            previousCenterD = centerD;
            transform.SetPositionAndRotation(centerD.ToVector3(), Quaternion.identity);
            Physics.SyncTransforms();
        }

        /// <summary>게임 진행 시간 playTime(초)일 때의 소행성 중심 (월드, double). 순수 해석식이라 같은 시간이면 항상 같은 값이다.</summary>
        public DVec3 ExactCenterAt(double playTime)
        {
            Planet planet = gm.Planet;
            DVec3 relative = OrbitMath.Position(planet.Axis, OrbitMath.OrbitRadius(planet.Radius, orbit.altitude),
                orbit.inclinationDeg, orbit.ascendingNodeDeg, phaseDeg, playTime, orbit.periodSeconds);
            return DVec3.From(planet.Center) + relative;
        }

        void Update()
        {
            if (SimulationLoop.IsDriving) return; // 5차 1단계: 시간 배속 중에는 SimulationLoop 가 하위 스텝마다 UpdateOrbit 을 부른다 (FrameDelta 가 한 하위 스텝의 이동이 되도록)
            UpdateOrbit();
        }

        /// <summary>
        /// 게임 진행 시간에 맞는 궤도 위치로 옮긴다 (<see cref="CelestialBody.MoveTo"/>: 위에 얹힌 플레이어 · 파편에 Moved 가 간다). Update 가 프레임마다 한 번 부르고,
        /// 프레임이 없는 테스트는 PlayTime 을 조작한 뒤 직접 부른다. 직전 위치를 <see cref="PreviousCenterD"/> 로 남기므로 호출 한 번이 '한 프레임'이다.
        /// PlayTime 이 그대로면 위치도 그대로이고 MoveTo 를 부르지 않는다.
        /// </summary>
        public void UpdateOrbit()
        {
            if (!configured || gm == null) return;
            previousCenterD = centerD;
            centerD = ExactCenterAt(gm.PlayTime);
            Vector3 position = centerD.ToVector3();
            Vector3 current = transform.position;
            if (position.x == current.x && position.y == current.y && position.z == current.z) return;
            MoveTo(position, transform.rotation);
        }

        /// <summary>
        /// 운석이 이번 프레임에 meteorFrom -> meteorTo(월드, double)로 움직인 선분이 닿는 소행성 중 가장 먼저 닿는 것.
        /// 판정은 소행성 기준 상대 선분이다 (<see cref="AsteroidCollisionMath"/>). t = 닿는 비율(0 프레임 시작 ~ 1 끝), direction = 접촉 순간 소행성 중심에서 운석 쪽 단위 방향(월드).
        /// </summary>
        public static bool TryIntercept(DVec3 meteorFrom, DVec3 meteorTo, double meteorRadius, out Asteroid hit, out double t, out DVec3 direction)
        {
            hit = null;
            t = 0.0;
            direction = default;
            double best = double.MaxValue;
            for (int i = 0; i < ActiveList.Count; i++)
            {
                Asteroid a = ActiveList[i];
                if (a == null || !a.configured) continue;
                if (AsteroidCollisionMath.SegmentHit(meteorFrom, meteorTo, a.previousCenterD, a.centerD, a.radius + meteorRadius, out double ti) && ti < best)
                {
                    best = ti;
                    hit = a;
                }
            }
            if (hit == null) return false;
            t = best;
            direction = AsteroidCollisionMath.ContactDirection(meteorFrom, meteorTo, hit.previousCenterD, hit.centerD, t);
            return true;
        }
    }
}
