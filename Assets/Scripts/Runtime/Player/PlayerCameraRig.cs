using UnityEngine;

namespace ProjectMeteor
{
    public enum CameraMode { FirstPerson, ThirdPerson }

    /// <summary>
    /// 1인칭 / 3인칭(V키) 카메라. 상하 시점(pitch)을 직접 관리하고, 구면 위의 '위쪽'을 기준으로 카메라를 배치한다.
    /// 전환은 거리를 보간해서 부드럽게 줌아웃/줌인된다.
    /// </summary>
    public sealed class PlayerCameraRig : MonoBehaviour
    {
        [SerializeField, Tooltip("몸체 보이기(1인칭에서는 메시를 숨기고 그림자는 유지) · 권총 위치(3인칭 오른손 / 1인칭 카메라 앞)를 맡는 플레이어 모델 컴포넌트")] PlayerAvatar avatar;

        GameManager gm;
        PlayerConfig s;
        PlayerController player;
        Camera cam;
        float pitch;   // 위를 볼수록 +
        float blend;   // 0 = 1인칭, 1 = 3인칭
        RaycastHit[] hits = new RaycastHit[16];
        bool posePlaced;
        Vector3 placedPlayerPosition, placedCameraPosition;
        Quaternion placedPlayerRotation, placedCameraRotation;
        float placedPitch, placedBlend;
        CameraMode placedMode;

        public CameraMode Mode { get; private set; } = CameraMode.FirstPerson;
        public float Pitch => pitch;
        public float Blend => blend;
        public Camera Cam => cam;
        public bool IsThirdPerson => Mode == CameraMode.ThirdPerson;
        public PlayerAvatar Avatar => avatar;

        void Awake()
        {
            player = GetComponent<PlayerController>();
        }

        bool EnsureInit()
        {
            if (cam != null) return true;
            gm = GameManager.Instance;
            if (gm == null) return false;
            s = gm.Config.player;
            cam = gm.MainCamera;
            return cam != null;
        }

        public void Toggle()
        {
            Mode = Mode == CameraMode.FirstPerson ? CameraMode.ThirdPerson : CameraMode.FirstPerson;
        }

        public void SetMode(CameraMode mode)
        {
            Mode = mode;
        }

        /// <summary>상하 시점을 직접 지정한다. 위를 볼수록 +, 한계(pitchLimit)로 잘린다. (디버그/테스트용)</summary>
        public void SetPitch(float degrees)
        {
            float limit = GameManager.Instance != null ? GameManager.Instance.Config.player.pitchLimit : 85f;
            pitch = Mathf.Clamp(degrees, -limit, limit);
        }

        void Update()
        {
            if (!EnsureInit()) return;
            if (!gm.PlayerControlActive) return;

            pitch = Mathf.Clamp(pitch + GameInput.Look.y * s.mouseSensitivity, -s.pitchLimit, s.pitchLimit);
            if (GameInput.CameraTogglePressed) Toggle();
        }

        void LateUpdate()
        {
            Place(Time.deltaTime);
        }

        /// <summary>플레이어 자세로부터 카메라 위치/회전/FOV를 정한다.</summary>
        public void Place(float dt)
        {
            if (!EnsureInit() || player == null) return;

            float target = Mode == CameraMode.ThirdPerson ? 1f : 0f;
            blend = s.cameraBlendSeconds > 0.0001f ? Mathf.MoveTowards(blend, target, dt / s.cameraBlendSeconds) : target;
            float eased = blend * blend * (3f - 2f * blend);

            Transform pt = player.transform;
            Quaternion look = pt.rotation * Quaternion.Euler(-pitch, 0f, 0f);
            Vector3 head = pt.position + pt.up * s.eyeHeight;
            Vector3 offset = new Vector3(s.thirdPersonShoulder, s.thirdPersonHeight, -s.thirdPersonDistance) * eased;
            Vector3 position = ClampToWorld(head, head + look * offset);

            cam.transform.SetPositionAndRotation(position, look);
            cam.fieldOfView = Mathf.Lerp(s.firstPersonFov, s.thirdPersonFov, eased);
            if (avatar != null) avatar.Apply(blend > 0.15f, cam.transform);
            NukeEffects.ApplyCamera(cam);
            posePlaced = true;
            placedPlayerPosition = pt.position; placedPlayerRotation = pt.rotation;
            placedPitch = pitch; placedBlend = blend; placedMode = Mode;
            placedCameraPosition = cam.transform.position; placedCameraRotation = cam.transform.rotation;
        }

        // Input consumers run in Update, before the usual LateUpdate camera placement.
        // A rotating 6000m body can move the player's head by over a metre in that gap.
        // Refresh the shared camera pose without advancing the view blend when its owner moved.
        // A disabled rig, cockpit camera or explicit external camera pose keeps its existing ray.
        void RefreshAimPose()
        {
            if (!isActiveAndEnabled || player == null || player.IsRiding || !EnsureInit()) return;
            Transform pt = player.transform, ct = cam.transform;
            if (posePlaced && (!ct.position.Equals(placedCameraPosition) || !ct.rotation.Equals(placedCameraRotation))) return;
            if (!posePlaced || !pt.position.Equals(placedPlayerPosition) || !pt.rotation.Equals(placedPlayerRotation)
                || pitch != placedPitch || blend != placedBlend || Mode != placedMode)
                Place(0f);
        }

        /// <summary>머리에서 카메라까지의 선분이 천체/건물에 막히면 그 앞에서 멈춘다.</summary>
        Vector3 ClampToWorld(Vector3 head, Vector3 wanted)
        {
            Vector3 delta = wanted - head;
            float length = delta.magnitude;
            if (length < 0.01f) return wanted;

            Vector3 dir = delta / length;
            Physics.SyncTransforms();
            int n;
            while (true)
            {
                n = Physics.SphereCastNonAlloc(head, s.cameraCollisionRadius, dir, hits, length, ~0, QueryTriggerInteraction.Ignore);
                if (n < hits.Length) break;
                // 무시할 적이 결과를 채워 실제 건물/지표를 누락하지 않게 한다. 확장한 배열은 다음 프레임에도 쓴다.
                hits = new RaycastHit[checked(hits.Length * 2)];
            }
            float best = length;
            bool blocked = false;
            for (int i = 0; i < n; i++)
            {
                Collider c = hits[i].collider;
                if (c.transform.IsChildOf(transform)) continue;
                if (c.GetComponentInParent<Building>() == null)
                {
                    CelestialBody body = c.GetComponentInParent<CelestialBody>();
                    if (body == null || c != body.SurfaceCollider) continue;
                }
                if (hits[i].distance < best)
                {
                    best = hits[i].distance;
                    blocked = true;
                }
            }
            // 막혔을 때만 벽에서 살짝 띄운다. (막히지 않았는데 당기면 3인칭 거리가 설정값보다 짧아진다)
            return blocked ? head + dir * Mathf.Max(0f, best - 0.05f) : wanted;
        }

        /// <summary>화면 중앙(십자선)을 지나는 조준 광선. 3인칭에서 카메라 뒤쪽 물체에 맞지 않도록 머리 근처에서 시작한다.</summary>
        public Ray AimRay
        {
            get
            {
                RefreshAimPose();
                if (cam == null || player == null)
                {
                    return new Ray(transform.position + transform.up * 1.6f, transform.forward);
                }
                Transform ct = cam.transform;
                Vector3 head = player.transform.position + player.transform.up * s.eyeHeight;
                float along = Mathf.Max(0f, Vector3.Dot(head - ct.position, ct.forward));
                return new Ray(ct.position + ct.forward * along, ct.forward);
            }
        }
    }
}
