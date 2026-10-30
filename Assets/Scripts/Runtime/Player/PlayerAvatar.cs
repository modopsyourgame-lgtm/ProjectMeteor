using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectMeteor
{
    /// <summary>
    /// 플레이어 모델(Humanoid)의 자세 · 권총 · 1인칭/3인칭 보이기 (에셋 연결 5단계).
    /// - 자세: 모델은 T 자세로 가져와지므로 시작할 때(Awake) 양팔을 내린 '차렷' 자세로 **뼈 회전만** 적용한다 (걷기 같은 애니메이션은 없다. 컨트롤러가 없는 Animator 는 뼈를 건드리지 않는다).
    ///   팔 뼈의 로컬 축을 가정하지 않고 월드 방향(팔이 가리키는 방향 -> 아래 + 몸 바깥으로 살짝 벌림)으로 풀어서 회전한다. 몇 번 불러도 결과가 같다.
    /// - 3인칭: 몸체가 보이고 권총은 오른손 뼈에 붙는다 (권총의 Socket_Grip 이 손바닥 위치, 총구는 캐릭터 앞쪽을 향한다).
    /// - 1인칭: 몸체 메시는 보이지 않지만(<see cref="ShadowCastingMode.ShadowsOnly"/>) 그림자는 그대로 드리운다. 권총은 카메라 앞에 고정되어 총구(Socket_Muzzle)가 화면 오른쪽 아래 근처에 온다.
    /// 사격 위치(궤적 시작)는 어느 쪽이든 권총의 Socket_Muzzle 이다.
    /// 카메라 장치(<see cref="PlayerCameraRig"/>)가 카메라를 놓은 직후 <see cref="Apply"/> 를 부른다.
    /// </summary>
    public sealed class PlayerAvatar : MonoBehaviour
    {
        [SerializeField, Tooltip("모델의 Humanoid Animator (Avatar 확인용. 컨트롤러는 없다)")] Animator animator;
        [SerializeField, Tooltip("몸체 모델 루트 (권총은 이 아래에 없다 - 시작할 때 오른손 뼈로 옮긴다)")] Transform bodyRoot;
        [SerializeField] Transform hips;
        [SerializeField] Transform leftUpperArm;
        [SerializeField] Transform leftLowerArm;
        [SerializeField] Transform rightUpperArm;
        [SerializeField] Transform rightLowerArm;
        [SerializeField] Transform rightHand;
        [SerializeField, Tooltip("손바닥 방향을 정하는 가운뎃손가락 첫 마디 뼈")] Transform rightMiddleProximal;
        [SerializeField] Transform pistol;
        [SerializeField, Tooltip("권총의 Socket_Grip: 손바닥에 맞춘다")] Transform pistolGrip;
        [SerializeField, Tooltip("권총의 Socket_Muzzle: 사격 위치")] Transform pistolMuzzle;

        Renderer[] bodyRenderers = new Renderer[0];
        readonly List<string> changedBones = new List<string>();
        Vector3 handLocalPosition;
        Quaternion handLocalRotation = Quaternion.identity;
        bool initialized;
        bool thirdPerson = true;
        bool modeApplied;
        bool dead, bodyInitiallyActive, pistolInitiallyActive;

        /// <summary>3인칭 모습인가 (몸체가 보이고 권총이 손에 있다)</summary>
        public bool IsThirdPerson => thirdPerson;

        /// <summary>몸체 메시가 보이는가: 렌더러가 켜져 있고 그림자만 드리우는 모드가 아니다</summary>
        public bool BodyVisible
        {
            get
            {
                for (int i = 0; i < bodyRenderers.Length; i++)
                {
                    if (bodyRenderers[i] == null) continue;
                    if (!bodyRenderers[i].gameObject.activeInHierarchy || !bodyRenderers[i].enabled || bodyRenderers[i].shadowCastingMode == ShadowCastingMode.ShadowsOnly) return false;
                }
                return bodyRenderers.Length > 0;
            }
        }

        /// <summary>몸체 렌더러들 (권총 제외, 읽기 전용)</summary>
        public IReadOnlyList<Renderer> BodyRenderers => bodyRenderers;

        public Animator Animator => animator;

        /// <summary>모델의 Humanoid Avatar (없으면 null)</summary>
        public Avatar Avatar => animator != null ? animator.avatar : null;

        public Transform Pistol => pistol;

        public Transform PistolGrip => pistolGrip;

        public Transform PistolMuzzle => pistolMuzzle;

        public Transform RightHand => rightHand;

        public Transform LeftUpperArm => leftUpperArm;

        public Transform LeftLowerArm => leftLowerArm;

        public Transform RightUpperArm => rightUpperArm;

        public Transform RightLowerArm => rightLowerArm;

        /// <summary>차렷 자세로 회전이 바뀐 뼈의 이름 (지금까지 적용한 전부. 이 자세는 팔 뼈만 돌린다)</summary>
        public IReadOnlyList<string> BonesChangedByPose => changedBones;

        /// <summary>손바닥 위치 (월드): 손목(오른손 뼈)과 가운뎃손가락 첫 마디의 가운데</summary>
        public Vector3 PalmPosition => Vector3.Lerp(rightHand.position, rightMiddleProximal.position, 0.5f);

        static AvatarConfig Config
        {
            get
            {
                GameManager gm = GameManager.Instance;
                return gm != null ? gm.Config.avatar : new AvatarConfig();
            }
        }

        void Awake()
        {
            Initialize();
        }

        /// <summary>자세를 잡고 권총을 오른손에 붙인다 (한 번만 한다)</summary>
        void Initialize()
        {
            if (initialized) return;
            initialized = true;
            if (bodyRoot == null || hips == null || leftUpperArm == null || rightUpperArm == null) return;

            bodyInitiallyActive = bodyRoot.gameObject.activeSelf;
            pistolInitiallyActive = pistol != null && pistol.gameObject.activeSelf;

            CollectBodyRenderers();
            ApplyAttentionPose();
            AttachPistolToHand();
            SetBodyMode(true);
        }

        void CollectBodyRenderers()
        {
            var list = new List<Renderer>();
            foreach (Renderer r in bodyRoot.GetComponentsInChildren<Renderer>(true))
            {
                if (pistol != null && r.transform.IsChildOf(pistol)) continue;
                list.Add(r);
            }
            bodyRenderers = list.ToArray();
        }

        /// <summary>
        /// 양팔을 내린 차렷 자세: 팔 뼈를 월드 방향으로 돌려 (어깨 -> 팔꿈치) 방향이 아래쪽에서 몸 바깥으로 armSpreadDegrees 만큼 벌어지게 한다.
        /// 아래 팔 · 손 · 손가락은 위팔의 자식이라 따라온다. 이미 그 자세면 아무것도 바꾸지 않는다.
        /// </summary>
        public void ApplyAttentionPose()
        {
            var before = new Dictionary<Transform, Quaternion>();
            foreach (Transform t in bodyRoot.GetComponentsInChildren<Transform>(true)) before[t] = t.localRotation;

            float spread = Config.armSpreadDegrees;
            PointArmDown(leftUpperArm, leftLowerArm, spread);
            PointArmDown(rightUpperArm, rightLowerArm, spread);

            foreach (KeyValuePair<Transform, Quaternion> kv in before)
            {
                if (Quaternion.Angle(kv.Value, kv.Key.localRotation) > 0.01f && !changedBones.Contains(kv.Key.name)) changedBones.Add(kv.Key.name);
            }
        }

        void PointArmDown(Transform upperArm, Transform lowerArm, float spreadDegrees)
        {
            if (upperArm == null || lowerArm == null) return;
            Vector3 up = transform.up;
            Vector3 current = (lowerArm.position - upperArm.position).normalized;
            Vector3 outward = Vector3.ProjectOnPlane(upperArm.position - hips.position, up);
            outward = outward.sqrMagnitude > 1e-8f ? outward.normalized : transform.right;
            Vector3 desired = (-up * Mathf.Cos(spreadDegrees * Mathf.Deg2Rad) + outward * Mathf.Sin(spreadDegrees * Mathf.Deg2Rad)).normalized;
            upperArm.rotation = Quaternion.FromToRotation(current, desired) * upperArm.rotation;
        }

        /// <summary>
        /// 권총을 오른손 뼈에 붙인다: 권총을 캐릭터 앞쪽을 향하게 두고 Socket_Grip 이 손바닥 위치에 오도록 옮긴 뒤 손 뼈의 자식으로 한다
        /// (이후 손이 움직이면 따라가고, 손 기준의 위치 · 회전은 3인칭으로 돌아올 때 되돌리려고 기억해 둔다).
        /// </summary>
        void AttachPistolToHand()
        {
            if (pistol == null || pistolGrip == null || rightHand == null || rightMiddleProximal == null) return;
            pistol.rotation = transform.rotation;
            pistol.position += PalmPosition - pistolGrip.position;
            pistol.SetParent(rightHand, true);
            handLocalPosition = pistol.localPosition;
            handLocalRotation = pistol.localRotation;
        }

        /// <summary>
        /// 카메라 장치가 카메라를 놓은 직후 부른다. 3인칭이면 몸체를 보이고 권총을 손에, 1인칭이면 몸체 메시를 숨기고(그림자는 유지) 권총을 카메라 앞에 고정한다.
        /// </summary>
        public void Apply(bool thirdPersonView, Transform cameraTransform)
        {
            Initialize();
            if (dead) return;
            if (!modeApplied || thirdPerson != thirdPersonView) SetBodyMode(thirdPersonView);
            if (!thirdPerson && cameraTransform != null) PlacePistolForCamera(cameraTransform);
        }

        /// <summary>사망 중에는 1인칭 그림자와 손의 권총까지 숨긴다. 카메라의 Apply가 다시 켜지 못하게 상태를 유지한다.</summary>
        public void SetDead(bool value)
        {
            Initialize();
            dead = value;
            if (bodyRoot != null) bodyRoot.gameObject.SetActive(!dead && bodyInitiallyActive);
            if (pistol != null) pistol.gameObject.SetActive(!dead && pistolInitiallyActive);
        }

        void SetBodyMode(bool third)
        {
            thirdPerson = third;
            modeApplied = true;
            ShadowCastingMode shadows = third ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;
            for (int i = 0; i < bodyRenderers.Length; i++)
            {
                if (bodyRenderers[i] != null) bodyRenderers[i].shadowCastingMode = shadows;
            }
            if (third && pistol != null && pistol.parent == rightHand)
            {
                pistol.localPosition = handLocalPosition;
                pistol.localRotation = handLocalRotation;
            }
        }

        /// <summary>1인칭: 권총을 카메라와 같은 방향으로 두고 총구가 카메라 기준 (오른쪽, 아래, 앞) 설정 위치에 오게 한다</summary>
        void PlacePistolForCamera(Transform cam)
        {
            if (pistol == null || pistolMuzzle == null) return;
            AvatarConfig cfg = Config;
            pistol.rotation = cam.rotation;
            Vector3 wanted = cam.position + cam.forward * cfg.firstPersonPistolForward + cam.right * cfg.firstPersonPistolRight - cam.up * cfg.firstPersonPistolDown;
            pistol.position += wanted - pistolMuzzle.position;
        }
    }
}
