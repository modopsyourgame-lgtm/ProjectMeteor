using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>기본 권총. 좌클릭을 누르고 있는 동안 연사 간격에 맞춰 십자선 방향으로 히트스캔을 쏜다.</summary>
    public sealed class PistolWeapon : MonoBehaviour
    {
        [SerializeField] Transform muzzle;

        PlayerCameraRig rig;
        BuildController build;
        PlayerController player;
        float cooldown;

        public int ShotsFired { get; private set; }

        void Awake()
        {
            rig = GetComponent<PlayerCameraRig>();
            build = GetComponent<BuildController>();
            player = GetComponent<PlayerController>();
        }

        void Update()
        {
            GameManager gm = GameManager.Instance;
            if (gm == null) return;

            cooldown -= Time.deltaTime;
            if (!gm.PlayerControlActive) return;
            if (player != null && player.IsRiding) return; // 로켓을 타고 날아가는 동안에는 사격하지 않는다 (2차 8단계)
            if (build != null && build.BlocksFire) return; // 건설 도구를 들고 있을 땐 클릭이 사격이 아니다.

            if (GameInput.FireHeld && cooldown <= 0f)
            {
                Fire(rig.AimRay);
                cooldown = 1f / gm.Config.pistol.fireRate;
            }
        }

        /// <summary>광선 방향으로 한 발. 맞은 대상이 IDamageable이면 피해를 준다. 무언가에 맞으면 true.</summary>
        public bool Fire(Ray ray)
        {
            GameManager gm = GameManager.Instance;
            if (gm == null) return false;

            PistolConfig cfg = gm.Config.pistol;
            ShotsFired++;

            bool hit = Hitscan.Cast(ray, cfg.range, transform, out RaycastHit h);
            Vector3 end = hit ? h.point : ray.origin + ray.direction * cfg.range;
            Fx.Tracer(TracerStart(ray), end);

            if (!hit) return false;
            Fx.Spark(h.point);
            IDamageable target = h.collider.GetComponentInParent<IDamageable>();
            if (target != null && target.IsAlive) target.TakeDamage(cfg.damage);
            return true;
        }

        /// <summary>1인칭에서는 화면 오른쪽 아래 근처, 3인칭에서는 총구에서 궤적이 시작한다.</summary>
        Vector3 TracerStart(Ray ray)
        {
            if (rig != null && rig.Cam != null && rig.Blend < 0.5f)
            {
                Transform ct = rig.Cam.transform;
                return ct.position + ct.forward * 0.6f + ct.right * 0.18f - ct.up * 0.15f;
            }
            return muzzle != null ? muzzle.position : ray.origin;
        }
    }
}
