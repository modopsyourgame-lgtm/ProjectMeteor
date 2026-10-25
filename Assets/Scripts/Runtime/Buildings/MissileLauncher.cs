using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 미사일 발사대 (2차 4단계). 사거리 안에서 표적(공용 TargetSelector, 가장 가까운 운석 고정)을 잡으면 유도 미사일(<see cref="Missile"/>)을 쏜다.
    /// 재장전 시간이 있다: 전력 효율 e 에서 재장전 타이머는 dt x e 만큼 줄어든다 (효율 0 이면 멈추고, 장전이 끝나 있어도 효율 0 이면 쏘지 않는다).
    /// 동시에 날 수 있는 미사일 수에는 제한이 없다. 표적 선정은 매 틱 다시 하고 표적을 붙들지 않는다.
    /// 실행 순서 10: 운석(<see cref="Meteor"/>, 기본 순서 0)이 이번 프레임 위치로 옮겨 간 뒤에 미사일을 만들어야 미사일이 첫 Step 에서 쓰는 '지난 표적 위치'가 같은 시점의 값이다.
    /// </summary>
    [DefaultExecutionOrder(10)]
    public sealed class MissileLauncher : Building
    {
        [SerializeField] Transform head;
        [SerializeField] Transform muzzle;

        Meteor target;
        float reloadRemaining;
        float yaw;

        public override BuildingKind Kind => BuildingKind.MissileLauncher;

        public override string DisplayName => "미사일 발사대";

        public override float Consumption
        {
            get
            {
                GameManager gm = GameManager.Instance;
                return gm != null ? gm.Config.missileLauncher.energyConsumption : 0f;
            }
        }

        /// <summary>전력 효율 0~1 (전력망 충족률)</summary>
        public float Efficiency => PowerSatisfaction;

        public Meteor Target => target;

        /// <summary>지금까지 쏜 미사일 수</summary>
        public int MissilesLaunched { get; private set; }

        /// <summary>재장전이 끝나기까지 남은 시간 (효율 100% 기준 초, 0 이면 장전 완료)</summary>
        public float ReloadRemaining => Mathf.Max(0f, reloadRemaining);

        public bool IsLoaded => reloadRemaining <= 0f;

        public Transform Head => head;

        /// <summary>발사 위치이자 표적 선정의 기준점 (월드 좌표)</summary>
        public Vector3 MuzzleWorldPosition => muzzle != null ? muzzle.position : transform.position + transform.up * 1.5f;

        void Update()
        {
            Tick(Time.deltaTime);
        }

        /// <summary>한 틱 진행. Update 가 매 프레임 부르고, 테스트는 고정 dt 로 직접 부른다.</summary>
        public void Tick(float dt)
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || IsDestroyed) return;
            MissileLauncherConfig cfg = gm.Config.missileLauncher;

            float efficiency = Efficiency;
            if (reloadRemaining > 0f) reloadRemaining -= dt * efficiency;

            target = TargetSelector.Select(Meteor.Active, MuzzleWorldPosition, cfg.range, TurretTargetMode.Nearest);
            if (target == null)
            {
                if (reloadRemaining < 0f) reloadRemaining = 0f; // 쏠 곳이 없는 동안 타이머가 음수로 쌓이지 않게
                return;
            }

            PointHeadAt(target.TargetPosition);
            if (efficiency > 0f && reloadRemaining <= 0f && Launch(gm, cfg))
            {
                // 대입이 아니라 누적: 프레임 간격에 걸린 초과분(음수)을 다음 장전에 이월해야 저프레임에서도 평균 발사 간격이 유지된다.
                reloadRemaining += Mathf.Max(0.05f, cfg.reloadSeconds);
            }
            else if (reloadRemaining < 0f)
            {
                reloadRemaining = 0f;
            }
        }

        bool Launch(GameManager gm, MissileLauncherConfig cfg)
        {
            GameObject prefab = gm.Catalog != null ? gm.Catalog.missilePrefab : null;
            if (prefab == null) return false;

            Vector3 origin = MuzzleWorldPosition;
            Vector3 direction = target.TargetPosition - origin;
            direction = direction.sqrMagnitude > 1e-6f ? direction.normalized : transform.up;

            GameObject go = Instantiate(prefab, origin, Quaternion.LookRotation(direction, transform.up));
            go.name = prefab.name;
            var missile = go.GetComponent<Missile>();
            if (missile == null)
            {
                Destroy(go);
                return false;
            }
            missile.Init(target, direction, cfg);
            MissilesLaunched++;
            Fx.Spark(origin);
            return true;
        }

        /// <summary>
        /// 발사 장치를 표적 쪽으로 즉시 돌린다 (회전 시간 없음 - 미사일이 유도되므로 정밀 조준이 필요 없다).
        /// 포탑과 같은 yaw/pitch 분해라서 표적이 바로 위에 있어도 안정적이다.
        /// </summary>
        void PointHeadAt(Vector3 worldPoint)
        {
            if (head == null) return;
            Vector3 local = transform.InverseTransformDirection(worldPoint - head.position).normalized;
            float horizontal = Mathf.Sqrt(local.x * local.x + local.z * local.z);
            if (horizontal > 1e-3f) yaw = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
            float pitch = Mathf.Atan2(local.y, horizontal) * Mathf.Rad2Deg;
            head.localRotation = Quaternion.Euler(-pitch, yaw, 0f);
        }
    }
}
