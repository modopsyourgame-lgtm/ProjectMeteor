using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 추출기 모델의 움직이는 부품 (에셋 연결 4단계). 드릴(Drill) · 기어(Gear) · Lv5 보조 드릴(AuxDrill_01/02)은 노드의 로컬 Z 축으로 돌고,
    /// 피스톤 슬라이더(Piston_0N_Slider)는 로컬 Z 축으로 행정 거리(아트 manifest 의 linear_actuators stroke)만큼 왕복한다.
    /// 속도는 전력망 충족률에 비례한다 (설정 <see cref="MotionConfig"/>): 충족률 0 이면 멈추고 1 이면 설정 속도다. 걷기 같은 애니메이션이 아니라 Transform 을 직접 돌린다 (Rig = None 모델).
    /// 방향: 드릴은 + 방향, 기어와 보조 드릴은 반대 방향으로 돌아 맞물려 보인다. 피스톤은 정지 위치를 가운데로 +-행정/2 를 오가고 피스톤마다 반 주기씩 어긋난다.
    /// </summary>
    public sealed class ExtractorMotion : MonoBehaviour
    {
        static readonly MotionConfig FallbackConfig = new MotionConfig();

        [SerializeField, Tooltip("주 드릴 (Extractor_LvN_Drill): 로컬 Z 둘레로 돈다")] Transform drill;
        [SerializeField, Tooltip("기어 (Extractor_LvN_Gear): 로컬 Z 둘레로 돈다")] Transform gear;
        [SerializeField, Tooltip("Lv5 보조 드릴 (AuxDrill_01, 02): 로컬 Z 둘레로 돈다")] Transform[] auxDrills;
        [SerializeField, Tooltip("피스톤 슬라이더 (Piston_0N_Slider): 로컬 Z 로 왕복한다")] Transform[] sliders;
        [SerializeField, Min(0f), Tooltip("피스톤 행정 거리 (m, manifest 의 linear_actuators stroke_m)")] float strokeMeters;

        Building building;
        Vector3[] sliderRest;
        float drillAngle, gearAngle, auxDrillAngle, pistonCycles;

        /// <summary>주 드릴이 지금까지 돈 각도 합계 (도, 관찰용)</summary>
        public float DrillAngle => drillAngle;

        /// <summary>기어가 지금까지 돈 각도 합계 (도, 반대 방향이라 음수)</summary>
        public float GearAngle => gearAngle;

        /// <summary>보조 드릴이 지금까지 돈 각도 합계 (도, 반대 방향이라 음수)</summary>
        public float AuxDrillAngle => auxDrillAngle;

        /// <summary>피스톤이 지금까지 왕복한 횟수 (주기)</summary>
        public float PistonCycles => pistonCycles;

        public float StrokeMeters => strokeMeters;

        public Transform Drill => drill;

        public Transform Gear => gear;

        public Transform[] AuxDrills => auxDrills;

        public Transform[] Sliders => sliders;

        public int SliderCount => sliders != null ? sliders.Length : 0;

        void Awake()
        {
            building = GetComponent<Building>();
            CacheRest();
        }

        void CacheRest()
        {
            int count = SliderCount;
            sliderRest = new Vector3[count];
            for (int i = 0; i < count; i++) sliderRest[i] = sliders[i] != null ? sliders[i].localPosition : Vector3.zero;
        }

        void Update()
        {
            Tick(Time.deltaTime, building != null ? building.PowerSatisfaction : 0f);
        }

        /// <summary>피스톤 i 의 정지 위치에서 지금까지 로컬 Z 로 움직인 거리 (m): +-행정/2 사이</summary>
        public float SliderOffset(int index)
        {
            return Mathf.Sin(2f * Mathf.PI * (pistonCycles + index * 0.5f)) * 0.5f * strokeMeters;
        }

        /// <summary>
        /// 한 틱 진행: 설정 속도 x 충족률(0~1) x dt 만큼 돌리고 피스톤을 움직인다. Update 가 건물의 전력망 충족률로 부르고,
        /// 테스트는 충족률을 직접 정해서 부른다.
        /// </summary>
        public void Tick(float dt, float satisfaction)
        {
            if (sliderRest == null) CacheRest();
            GameManager gm = GameManager.Instance;
            MotionConfig motion = gm != null ? gm.Config.motion : FallbackConfig;
            float k = Mathf.Clamp01(satisfaction) * dt;
            if (k <= 0f) return;   // 멈춘다: 지금 자세 그대로

            float drillDelta = motion.drillDegPerSecond * k;
            if (drill != null) drill.Rotate(0f, 0f, drillDelta, Space.Self);
            drillAngle += drillDelta;

            float gearDelta = -motion.gearDegPerSecond * k;
            if (gear != null) gear.Rotate(0f, 0f, gearDelta, Space.Self);
            gearAngle += gearDelta;

            float auxDelta = -motion.auxDrillDegPerSecond * k;
            if (auxDrills != null)
            {
                for (int i = 0; i < auxDrills.Length; i++)
                {
                    if (auxDrills[i] != null) auxDrills[i].Rotate(0f, 0f, auxDelta, Space.Self);
                }
                if (auxDrills.Length > 0) auxDrillAngle += auxDelta;
            }

            pistonCycles += motion.pistonCyclesPerSecond * k;
            for (int i = 0; i < SliderCount; i++)
            {
                if (sliders[i] != null) sliders[i].localPosition = sliderRest[i] + Vector3.forward * SliderOffset(i);
            }
        }
    }
}
