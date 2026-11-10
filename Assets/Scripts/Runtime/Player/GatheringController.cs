using UnityEngine;

namespace ProjectMeteor
{
    public enum HeldTool { Pistol = 0, Gather = 1, None = 2 }

    /// <summary>게임 시간으로 진행하는 채집 도구. 지형 데이터의 판정과 지급은 ResourceField를 그대로 쓴다.</summary>
    [DefaultExecutionOrder(10)]
    public sealed class GatheringController : MonoBehaviour
    {
        public const string PistolHint = "권총 · 좌클릭: 발사  [1~9 / 휠] 핫바  [I] 가방";
        public const string GatherHint = "채집 도구 · 좌클릭 길게: 채집  [1~9 / 휠] 핫바  [I] 가방";
        public const string EmptyHint = "[1~9 / 휠] 핫바  [I] 가방";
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

        public HeldTool Tool
        {
            get
            {
                GameManager gm = GameManager.Instance;
                ItemUseKind use = gm != null && gm.Inventory != null ? gm.Inventory.SelectedUse : ItemUseKind.None;
                return use == ItemUseKind.Pistol ? HeldTool.Pistol : use == ItemUseKind.Gather ? HeldTool.Gather : HeldTool.None;
            }
        }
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
            if (toolVisual != null) toolVisual.SetActive(false);
            SetPistolVisible(Tool == HeldTool.Pistol);
        }

        public void SelectTool(HeldTool tool)
        {
            if (Tool == tool) return;
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.InventoryUi == null || !gm.InventoryUi.TrySelectTool(tool)) return;
            ResetProgress();
            RefreshVisual();
        }

        public void CancelForDeath()
        {
            ResetProgress();
            waitForRelease = true;
            GameManager gm = GameManager.Instance;
            if (gm != null && gm.Inventory != null) gm.Inventory.SelectHotbar(0);
            RefreshVisual();
        }

        public void CancelForUi() { ResetProgress(); waitForRelease = true; }

        /// <summary>입력과 전달된 게임 초를 소비한다. 큰 한 틱에서도 한 번만 채집하고 새 목표에는 남은 시간을 넘기지 않는다.</summary>
        public void Step(float realDt)
        {
            GameManager gm = GameManager.Instance;
            bool riding = player != null && player.IsRiding;
            bool menu = build != null && build.MenuOpen;
            bool live = gm != null && gm.PlayerControlActive && !riding;
            bool held = GameInput.FireHeld;
            if (!held)
            {
                waitForRelease = false;
                ResetProgress();
                return;
            }
            bool allowed = live && !menu && !GameInput.BuildMenuPressed && Tool == HeldTool.Gather
                && !gm.ToolActionBlocked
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
            if (!gm.Resources.TryGather(target, out ResourceCost gained, out GatherFailure failure))
            {
                if (failure == GatherFailure.InventoryFull) gm.ToastDenied("가방이 가득 찼습니다");   // 소리-2단계
                waitForRelease = true;
                ResetProgress();
                return;
            }
            gm.Toast("채집 +" + gained);
            CombatAudio.Pickup();   // 소리-2단계: 채집이 끝나 자원을 실제로 얻었을 때 한 번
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
            bool usable = !dead && isActiveAndEnabled && (player == null || !player.IsRiding)
                && gm != null && gm.State == GameState.Playing && (gm.InventoryUi == null || !gm.InventoryUi.IsOpen)
                && (gm.MapUi == null || !gm.MapUi.IsOpen);
            SetPistolVisible(Tool == HeldTool.Pistol && usable);
            if (toolVisual == null) return;
            bool shown = gather && usable;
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
