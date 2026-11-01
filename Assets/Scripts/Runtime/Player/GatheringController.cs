using UnityEngine;

namespace ProjectMeteor
{
    public enum HeldTool { Pistol = 0, Gather = 1 }

    /// <summary>게임 시간으로 진행하는 채집 도구. 지형 데이터의 판정과 지급은 ResourceField를 그대로 쓴다.</summary>
    [DefaultExecutionOrder(10)]
    public sealed class GatheringController : MonoBehaviour
    {
        public const string PistolHint = "[1] 권총  [2] 채집 도구";
        public const string GatherHint = "[1] 권총  [2] 채집 도구 · 좌클릭 길게: 채집";
        const string TreeName = "나무", OreName = "광석";

        PlayerController player;
        PlayerHealth health;
        PlayerCameraRig rig;
        BuildController build;
        PlayerInteractor interactor;
        PlayerAvatar avatar;
        Renderer[] pistolRenderers;
        bool[] pistolEnabled;
        GameObject toolVisual;
        ResourceHandle target;
        bool hasTarget, waitForRelease;
        double elapsed;

        public HeldTool Tool { get; private set; }
        public bool Holding { get; private set; }
        public float Progress { get; private set; }
        public string TargetName { get; private set; } = string.Empty;
        public GameObject ToolVisual => toolVisual;

        void Awake()
        {
            player = GetComponent<PlayerController>();
            health = GetComponent<PlayerHealth>();
            rig = GetComponent<PlayerCameraRig>();
            build = GetComponent<BuildController>();
            interactor = GetComponent<PlayerInteractor>();
            avatar = rig != null ? rig.Avatar : GetComponentInChildren<PlayerAvatar>(true);
        }

        void Update() => Step(DevTools.GameplayDeltaTime(Time.deltaTime));

        void OnDisable()
        {
            ResetProgress();
            waitForRelease = true;
            Tool = HeldTool.Pistol;
            if (toolVisual != null) toolVisual.SetActive(false);
            SetPistolVisible(true);
        }

        public void SelectTool(HeldTool tool)
        {
            tool = tool == HeldTool.Gather ? HeldTool.Gather : HeldTool.Pistol;
            if (Tool == tool) return;
            Tool = tool;
            ResetProgress();
            RefreshVisual();
        }

        public void CancelForDeath()
        {
            ResetProgress();
            waitForRelease = true;
            Tool = HeldTool.Pistol;
            RefreshVisual();
        }

        /// <summary>입력과 전달된 게임 초를 소비한다. 큰 한 틱에서도 한 번만 채집하고 새 목표에는 남은 시간을 넘기지 않는다.</summary>
        public void Step(float realDt)
        {
            GameManager gm = GameManager.Instance;
            bool riding = player != null && player.IsRiding;
            bool menu = build != null && build.MenuOpen;
            bool live = gm != null && gm.PlayerControlActive && !riding;
            if (live && !menu && !GameInput.BuildMenuPressed)
            {
                if (GameInput.NumberPressed == 1) SelectTool(HeldTool.Pistol);
                else if (GameInput.NumberPressed == 2) SelectTool(HeldTool.Gather);
            }

            bool held = GameInput.FireHeld;
            if (!held)
            {
                waitForRelease = false;
                ResetProgress();
                return;
            }
            bool allowed = live && !menu && !GameInput.BuildMenuPressed && Tool == HeldTool.Gather
                && gm.Resources != null && gm.Resources.isActiveAndEnabled && gm.Config.resources.enabled && rig != null
                && !GameInput.DemolishHeld && (interactor == null || !interactor.DemolishHolding);
            if (!allowed)
            {
                ResetProgress();
                return;
            }
            if (waitForRelease) return;
            if (hasTarget && !gm.Resources.IsAvailable(target))
            {
                waitForRelease = true;
                ResetProgress();
                return;
            }

            Ray ray = rig.AimRay;
            float range = gm.Config.resources.gatherRange;
            // TryPick가 자원 해석 판정과 더 가까운 천체/건물의 차폐를 함께 검사한다.
            if (!gm.Resources.TryPick(ray, range, out ResourceHit hit) || !gm.Resources.IsAvailable(hit.Handle))
            {
                ResetProgress();
                return;
            }
            if (!hasTarget || target != hit.Handle)
            {
                // 바뀐 목표는 이번 틱의 시간을 받지 않는다. 다른 목표에서 모은 시간도 남기지 않는다.
                ResetProgress();
                target = hit.Handle;
                hasTarget = true;
                Holding = true;
                TargetName = hit.Node.Kind == ResourceKind.Wood ? TreeName : OreName;
                return;
            }

            float seconds = hit.Node.Kind == ResourceKind.Wood ? gm.Config.resources.treeGatherSeconds : gm.Config.resources.oreGatherSeconds;
            if (!(seconds > 0f) || float.IsInfinity(seconds)) seconds = 0.0001f;
            if (realDt > 0f && !float.IsInfinity(realDt)) elapsed += realDt;
            Progress = Mathf.Clamp01((float)(elapsed / seconds));
            if (elapsed < seconds) return;
            elapsed = 0;
            Progress = 0;
            if (!gm.Resources.TryGather(target, out ResourceCost gained))
            {
                waitForRelease = true;
                ResetProgress();
                return;
            }
            gm.Toast("채집 +" + gained);
            if (!gm.Resources.IsAvailable(target))
            {
                // 고갈 뒤 재생 대기 중에는 시간을 모으지 않는다. 재생되어도 새 누름이 있어야 시작한다.
                waitForRelease = true;
                ResetProgress();
            }
        }

        void ResetProgress()
        {
            Holding = false;
            Progress = 0;
            elapsed = 0;
            hasTarget = false;
            TargetName = string.Empty;
        }

        void LateUpdate() => RefreshVisual(); // 카메라/아바타(LateUpdate 0)가 놓인 뒤 도구를 놓는다.

        void RefreshVisual()
        {
            GameManager gm = GameManager.Instance;
            bool gather = Tool == HeldTool.Gather;
            if (gather && toolVisual == null && gm != null && gm.Catalog != null && gm.Catalog.gatherToolPrefab != null)
            {
                // 아바타의 몸체 렌더러 수집 뒤에 생성해 1인칭 ShadowsOnly 목록에 들어가지 않게 한다.
                toolVisual = Instantiate(gm.Catalog.gatherToolPrefab, transform);
                toolVisual.name = "HeldGatherTool";
            }
            bool dead = health != null && health.IsDead;
            SetPistolVisible(!gather && !dead);
            if (toolVisual == null) return;
            bool shown = gather && !dead && (player == null || !player.IsRiding) && gm != null && gm.State == GameState.Playing;
            if (toolVisual.activeSelf != shown) toolVisual.SetActive(shown);
            if (!shown) return;
            if (avatar != null && avatar.IsThirdPerson && avatar.RightHand != null)
            {
                toolVisual.transform.SetPositionAndRotation(avatar.PalmPosition, transform.rotation);
            }
            else if (rig != null && rig.Cam != null)
            {
                Transform cameraTransform = rig.Cam.transform;
                AvatarConfig cfg = gm.Config.avatar;
                Vector3 position = cameraTransform.position + cameraTransform.forward * cfg.firstPersonPistolForward
                    + cameraTransform.right * cfg.firstPersonPistolRight - cameraTransform.up * cfg.firstPersonPistolDown;
                toolVisual.transform.SetPositionAndRotation(position, cameraTransform.rotation);
            }
        }

        void SetPistolVisible(bool visible)
        {
            if (avatar == null || avatar.Pistol == null) return;
            if (pistolRenderers == null)
            {
                pistolRenderers = avatar.Pistol.GetComponentsInChildren<Renderer>(true);
                pistolEnabled = new bool[pistolRenderers.Length];
                for (int i = 0; i < pistolRenderers.Length; i++) pistolEnabled[i] = pistolRenderers[i] != null && pistolRenderers[i].enabled;
            }
            for (int i = 0; i < pistolRenderers.Length; i++)
            {
                Renderer renderer = pistolRenderers[i];
                bool shown = visible && pistolEnabled[i];
                if (renderer != null && renderer.enabled != shown) renderer.enabled = shown;
            }
        }
    }
}
