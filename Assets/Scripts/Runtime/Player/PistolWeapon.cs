using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>기본 권총. 좌클릭을 누르고 있는 동안 연사 간격에 맞춰 십자선 방향으로 히트스캔을 쏜다.</summary>
    [DefaultExecutionOrder(20)]
    public sealed class PistolWeapon : MonoBehaviour
    {
        [SerializeField, Tooltip("권총 모델의 Socket_Muzzle: 사격 궤적이 여기서 시작한다 (1인칭에서는 카메라 앞에 고정된 권총, 3인칭에서는 오른손에 든 권총)")] Transform muzzle;

        PlayerCameraRig rig;
        BuildController build;
        PlayerController player;
        GatheringController gathering;
        float cooldown;
        AudioSource feedbackAudio;
        double markerUntil;

        public int ShotsFired { get; private set; }
        public bool MarkerVisible => Time.unscaledTimeAsDouble < markerUntil;
        public bool LastHitKilled { get; private set; }

        void Awake()
        {
            rig = GetComponent<PlayerCameraRig>();
            build = GetComponent<BuildController>();
            player = GetComponent<PlayerController>();
            gathering = GetComponent<GatheringController>();
        }

        void Update()
        {
            GameManager gm = GameManager.Instance;
            if (gm == null) return;

            cooldown -= Time.deltaTime;
            if (!gm.PlayerControlActive) return;
            if (gm.ToolActionBlocked) return;
            if (player != null && player.IsRiding) return; // 우주선에 타고 있는 동안에는 사격하지 않는다 (3차 2단계: 2차 8단계에는 로켓이었다)
            if (build != null && build.BlocksFire) return; // 건설 도구를 들고 있을 땐 클릭이 사격이 아니다.
            if (gathering != null && gathering.Tool != HeldTool.Pistol) return;
            if (gathering == null && (gm.Inventory == null || gm.Inventory.SelectedUse != ItemUseKind.Pistol)) return;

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
            Transform bodyFrame = player != null && player.CurrentBody != null ? player.CurrentBody.transform : null;
            Fx.Tracer(TracerStart(ray), end, bodyFrame);
            CombatAudio.PistolShot(TracerStart(ray));   // 9차 4단계: 발사음은 재생기의 풀 보이스에서 난다 (플레이어 오브젝트에 AudioSource 를 더 붙이지 않는다)

            if (!hit) return false;
            Fx.Spark(h.point, bodyFrame);
            IDamageable target = h.collider.GetComponentInParent<IDamageable>();
            if (target != null && target.IsAlive)
            {
                ICombatTarget combat = target as ICombatTarget;
                float before = combat != null ? combat.Health : 0f;
                target.TakeDamage(cfg.damage);
                if (combat != null && combat.Health < before)
                    ShowHit(gm, combat, !combat.IsAlive);
            }
            return true;
        }

        void ShowHit(GameManager gm, ICombatTarget target, bool killed)
        {
            ShotFeedbackConfig feedback = gm.Config.shotFeedback;
            LastHitKilled = killed;
            markerUntil = Time.unscaledTimeAsDouble + Mathf.Max(0f, killed ? feedback.killSeconds : feedback.hitSeconds);
            AudioClip clip = gm.Catalog != null ? (killed ? gm.Catalog.pistolKill : gm.Catalog.pistolHit) : null;
            if (clip != null)
            {
                if (feedbackAudio == null)
                {
                    feedbackAudio = gameObject.AddComponent<AudioSource>();
                    feedbackAudio.playOnAwake = false;
                    feedbackAudio.spatialBlend = 0f;
                }
                feedbackAudio.clip = clip;
                feedbackAudio.pitch = killed ? CombatAudio.JitteredPitch(.05f) : 1f;   // 소리-1단계: 연달아 잡는 처치음이 같은 음으로 겹치지 않게 +-5% (명중음은 그대로)
                feedbackAudio.volume = Mathf.Clamp01(feedback.soundVolume) * CombatAudio.UserVolume;   // 9차 4단계: 사용자 효과음 음량
                feedbackAudio.Play();
            }
            if (!killed && target is Component actor && actor != null)
                ShotTargetFlash.Show(actor.gameObject, feedback);
        }

        /// <summary>궤적은 권총의 Socket_Muzzle 에서 시작한다 (에셋 연결 5단계). 1인칭에서는 그 권총이 화면 오른쪽 아래(카메라 앞)에 고정돼 있어 예전의 화면 기준 위치와 같다.</summary>
        public Vector3 TracerStart(Ray ray)
        {
            return muzzle != null ? muzzle.position : ray.origin;
        }
    }
}
