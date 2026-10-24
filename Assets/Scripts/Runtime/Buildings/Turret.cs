using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 자동 기관총 포탑. 에너지를 소비하고, 사거리 안 운석을 자동으로 조준·사격한다.
    /// 전력 부족 시: 전력망 충족률(생산÷소비)만큼 발사 간격이 길어지고, 0이면 완전히 멈춘다.
    /// </summary>
    public sealed class Turret : Building
    {
        [SerializeField] Transform head;
        [SerializeField] Transform muzzle;

        Meteor target;
        float fireTimer;
        float aimError = 180f;
        float yaw;    // 포신의 로컬 좌우 각도(도)
        float pitch;  // 포신의 로컬 상하 각도(도, 위가 +)

        public override BuildingKind Kind => BuildingKind.Turret;

        public override string DisplayName => "기관총 포탑";

        public override float Consumption
        {
            get
            {
                GameManager gm = GameManager.Instance;
                return gm != null ? gm.Config.turret.energyConsumption : 0f;
            }
        }

        /// <summary>전력 효율 0~1 (전력망 충족률)</summary>
        public float Efficiency => PowerSatisfaction;

        public Meteor Target => target;

        public int ShotsFired { get; private set; }

        public Transform Head => head;

        Vector3 MuzzlePosition => muzzle != null ? muzzle.position : transform.position + transform.up * 1.2f;

        void Update()
        {
            Tick(Time.deltaTime);
        }

        /// <summary>한 틱 진행. Update가 매 프레임 부르고, 테스트는 고정 dt로 직접 부른다.</summary>
        public void Tick(float dt)
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || IsDestroyed) return;
            TurretConfig cfg = gm.Config.turret;
            Vector3 origin = MuzzlePosition;

            if (target == null || !target.IsAlive || (target.transform.position - origin).sqrMagnitude > cfg.range * cfg.range)
            {
                target = FindTarget(origin, cfg.range);
            }

            if (target == null)
            {
                fireTimer = Mathf.Max(0f, fireTimer - dt);
                return;
            }

            Vector3 aimPoint = target.transform.position;
            aimError = head != null ? Aim(aimPoint - head.position, cfg.turnSpeedDeg * dt) : 0f;

            float efficiency = Efficiency;
            // 전력이 모자라면 재장전이 그만큼 느려진다. 조준을 기다리는 동안엔 쿨다운이 음수로 쌓이지 않게 한다(정렬 직후 연발 방지).
            if (fireTimer > 0f) fireTimer -= dt * efficiency;
            if (efficiency > 0f && fireTimer <= 0f && aimError <= cfg.aimToleranceDeg)
            {
                Fire(cfg, origin, aimPoint);
                // 대입이 아니라 누적: 프레임 간격에 걸린 초과분을 다음 발에 이월해야 저프레임에서도 평균 발사율이 유지된다.
                fireTimer += 1f / Mathf.Max(0.01f, cfg.fireRate);
            }
        }

        /// <summary>
        /// 목표 방향으로 포신을 yaw(좌우)/pitch(상하) 각각 turnStep 도만큼 돌리고, 남은 조준 오차(도)를 돌려준다.
        /// LookRotation 대신 각도를 직접 다루는 이유: 운석은 행성 중심으로 곧게 떨어지므로 포탑 바로 위에 올 때가 많고,
        /// 그때 LookRotation(방향 = 위쪽 축)은 불안정해진다. 이 방식은 천정(바로 위)에서도 yaw를 유지한다.
        /// </summary>
        float Aim(Vector3 worldDirection, float turnStep)
        {
            Vector3 local = transform.InverseTransformDirection(worldDirection).normalized;
            float horizontal = Mathf.Sqrt(local.x * local.x + local.z * local.z);
            float targetYaw = horizontal > 1e-3f ? Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg : yaw;
            float targetPitch = Mathf.Atan2(local.y, horizontal) * Mathf.Rad2Deg;

            yaw = Mathf.MoveTowardsAngle(yaw, targetYaw, turnStep);
            pitch = Mathf.MoveTowards(pitch, targetPitch, turnStep);
            head.localRotation = Quaternion.Euler(-pitch, yaw, 0f);
            return Vector3.Angle(head.forward, worldDirection);
        }

        void Fire(TurretConfig cfg, Vector3 origin, Vector3 aimPoint)
        {
            ShotsFired++;
            Fx.Tracer(origin, aimPoint);
            Fx.Spark(aimPoint);
            target.TakeDamage(cfg.damage);
        }

        static Meteor FindTarget(Vector3 origin, float range)
        {
            Meteor best = null;
            float bestSqr = range * range;
            for (int i = 0; i < Meteor.Active.Count; i++)
            {
                Meteor m = Meteor.Active[i];
                if (m == null || !m.IsAlive) continue;
                float sqr = (m.transform.position - origin).sqrMagnitude;
                if (sqr <= bestSqr)
                {
                    bestSqr = sqr;
                    best = m;
                }
            }
            return best;
        }
    }
}
