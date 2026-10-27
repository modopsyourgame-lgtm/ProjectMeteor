using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 레이더 (2차 5단계). 지표에 세우는 시설로, 담당 구역(레이더 위치 중심 지표 반경 <see cref="ZoneRadius"/>, 호 길이)으로 떨어질 운석의 탐지 고도를
    /// 레이더 하나당 <see cref="RadarConfig.altitudeBonus"/> x 전력 효율 만큼 올린다. 같은 구역에 여러 개면 누적되고 최대 탐지 고도에서 멈춘다.
    /// 탐지 고도를 계산하는 쪽은 <see cref="DetectionSystem"/> 이고, 레이더는 자기 위치(행성 로컬 방향)와 전력 효율만 내놓는다.
    /// 2차 9단계: 소행성 위 레이더도 행성의 탐지 계산에 쓰인다 - 담당 구역 중심은 레이더 바로 아래 행성 지표 점이다(<see cref="TryGetPlanetDirection"/>).
    /// 전력: 다른 방어시설과 같은 규칙 - 소비전력이 있고, 기여는 전력망 충족률에 비례한다. 소비전력 설정이 0 이면 전력 연결 없이도 효율 100%.
    /// 정적 목록 <see cref="Radars"/> 는 파괴/철거 즉시 빠진다 (탐지 고도가 같은 프레임에 내려가게). 목록이 바뀔 때마다 <see cref="Version"/> 이 올라간다.
    /// </summary>
    public sealed class Radar : Building
    {
        static readonly List<Radar> RadarList = new List<Radar>();

        /// <summary>살아 있는 모든 레이더 (읽기 전용). 파괴/철거 즉시 빠진다.</summary>
        public static IReadOnlyList<Radar> Radars => RadarList;

        /// <summary>레이더 목록이 바뀔 때(생김 · 사라짐)마다 올라가는 번호. 탐지 시스템이 캐시를 다시 계산할 때를 안다.</summary>
        public static int Version { get; private set; }

        public override BuildingKind Kind => BuildingKind.Radar;

        public override string DisplayName => "레이더";

        [SerializeField, Tooltip("천천히 도는 모델 노드 (Radar_Dish, 로컬 Z 둘레)")] Transform dish;

        float dishAngle;

        public Transform Dish => dish;

        /// <summary>접시가 지금까지 돈 각도 합계 (도, 관찰용)</summary>
        public float DishAngle => dishAngle;

        /// <summary>
        /// 접시가 도는 속도 (도/초) = 설정 motion.radarDishDegPerSecond x 전력 효율 (에셋 연결 4단계). 전력이 없으면(효율 0) 멈춘다.
        /// </summary>
        public float DishSpeed
        {
            get
            {
                GameManager gm = GameManager.Instance;
                float speed = gm != null ? gm.Config.motion.radarDishDegPerSecond : new MotionConfig().radarDishDegPerSecond;
                return speed * Efficiency;
            }
        }

        void Update()
        {
            SpinDish(Time.deltaTime);
        }

        /// <summary>접시를 노드의 로컬 Z 축(모델의 위쪽) 둘레로 dt 동안 돌린다. Update 가 매 프레임 부르고, 테스트는 고정 dt 로 직접 부른다.</summary>
        public void SpinDish(float dt)
        {
            if (dish == null) return;
            float degrees = DishSpeed * dt;
            if (degrees == 0f) return;
            dish.Rotate(0f, 0f, degrees, Space.Self);
            dishAngle += degrees;
        }

        public override float Consumption
        {
            get
            {
                GameManager gm = GameManager.Instance;
                return gm != null ? gm.Config.radar.energyConsumption : 0f;
            }
        }

        /// <summary>전력 효율 0~1 = 전력망 충족률. 소비전력 설정이 0 이면 전력 연결 없이도 1 (<see cref="DetectionMath.Efficiency"/>)</summary>
        public float Efficiency => DetectionMath.Efficiency(Consumption, PowerSatisfaction);

        /// <summary>담당 구역 반지름 (m, 지표 호 길이)</summary>
        public float ZoneRadius
        {
            get
            {
                GameManager gm = GameManager.Instance;
                return gm != null ? gm.Config.radar.zoneRadius : new RadarConfig().zoneRadius;
            }
        }

        /// <summary>지금 이 레이더가 담당 구역의 탐지 고도에 더하는 양 (m) = 레이더당 증가량 x 전력 효율 (최대 탐지 고도로 잘리기 전의 값)</summary>
        public float CurrentContribution
        {
            get
            {
                GameManager gm = GameManager.Instance;
                float bonus = gm != null ? gm.Config.radar.altitudeBonus : new RadarConfig().altitudeBonus;
                return bonus * Efficiency;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            RadarList.Clear();
            Version = 0;
        }

        /// <summary>
        /// 이 레이더의 담당 구역 중심을 행성 로컬 단위 방향으로 돌려준다.
        ///  - 행성 위 레이더: 레이더의 위치 방향. 행성의 자식이라 로컬 좌표가 자전과 무관하게 일정하다.
        ///  - 소행성 위 레이더 (2차 9단계): 레이더의 월드 위치를 행성 중심 방향으로 투영한 행성 지표 점(= 레이더 바로 아래 지표)의 행성 로컬 방향.
        ///    소행성이 공전하므로 이 방향은 호출할 때마다(탐지 시스템의 갱신마다) 달라진다. 담당 구역 반지름은 행성 위 레이더와 같다.
        /// 그 밖의 천체(테스트용 천체)와 파괴된 레이더는 false (행성의 탐지 고도에 기여하지 않는다).
        /// </summary>
        public bool TryGetPlanetDirection(Planet planet, out Vector3 direction)
        {
            direction = Vector3.up;
            if (planet == null || IsDestroyed) return false;
            Vector3 local;
            if (Body == planet)
            {
                local = transform.parent == planet.transform
                    ? transform.localPosition
                    : planet.transform.InverseTransformPoint(transform.position);
            }
            else if (Body is Asteroid)
            {
                local = planet.transform.InverseTransformPoint(transform.position);
            }
            else
            {
                return false;
            }
            if (local.sqrMagnitude < 1e-12f) return false;
            direction = local.normalized;
            return true;
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            if (!RadarList.Contains(this)) RadarList.Add(this);
            Version++;
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            RadarList.Remove(this);
            Version++;
        }

        protected override void OnRemoved()
        {
            RadarList.Remove(this);
            Version++;
        }
    }
}
