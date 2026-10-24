using UnityEngine;

namespace ProjectMeteor
{
    public enum BuildTool { None, Extractor, Turret, Wire }

    /// <summary>
    /// 건설 메뉴(B)와 도구 상태 머신.
    ///  B: 메뉴 열기/닫기   1·2·3(또는 휠): 추출기 / 포탑 / 전선   좌클릭: 설치·연결   우클릭: 취소   U: 바라본 추출기 업그레이드
    /// 규칙 자체(배치 판정, 지불, 교체)는 BuildingService가 맡고 여기서는 입력→호출만 한다.
    /// </summary>
    public sealed class BuildController : MonoBehaviour
    {
        static readonly Color HoverColor = new Color(1.6f, 1.3f, 0.2f);
        static readonly Color SelectColor = new Color(0.2f, 1.7f, 1.9f);

        PlayerController player;
        PlayerCameraRig rig;
        PlayerInteractor interactor;
        readonly BuildPreview preview = new BuildPreview();
        Building hovered;

        GameManager gm => GameManager.Instance;

        public bool MenuOpen { get; private set; }
        public BuildTool Tool { get; private set; }
        public Building WireFirst { get; private set; }
        public Placement LastPlacement { get; private set; }
        public BuildPreview Preview => preview;

        /// <summary>건설 도구를 든 동안에는 좌클릭이 사격이 아니다.</summary>
        public bool BlocksFire => MenuOpen && Tool != BuildTool.None;

        void Awake()
        {
            player = GetComponent<PlayerController>();
            rig = GetComponent<PlayerCameraRig>();
            interactor = GetComponent<PlayerInteractor>();
        }

        void OnDestroy()
        {
            preview.Dispose();
        }

        void Update()
        {
            if (gm == null || rig == null) return;

            if (!gm.PlayerControlActive)
            {
                preview.Hide();
                ClearHover();
                return;
            }

            if (GameInput.BuildMenuPressed)
            {
                if (MenuOpen) CloseMenu();
                else OpenMenu();
            }
            if (GameInput.UpgradePressed) TryUpgradeAimed();
            if (!MenuOpen) return;

            switch (GameInput.NumberPressed)
            {
                case 1: SelectTool(BuildTool.Extractor); break;
                case 2: SelectTool(BuildTool.Turret); break;
                case 3: SelectTool(BuildTool.Wire); break;
            }
            float wheel = GameInput.Scroll;
            if (wheel > 0f) CycleTool(-1);
            else if (wheel < 0f) CycleTool(1);

            if (GameInput.CancelPressed)
            {
                if (Tool != BuildTool.None) SelectTool(BuildTool.None);
                else CloseMenu();
            }

            switch (Tool)
            {
                case BuildTool.Extractor: UpdatePlacement(BuildingKind.Extractor); break;
                case BuildTool.Turret: UpdatePlacement(BuildingKind.Turret); break;
                case BuildTool.Wire: UpdateWire(); break;
                default:
                    preview.Hide();
                    ClearHover();
                    break;
            }
        }

        public void OpenMenu()
        {
            MenuOpen = true;
        }

        public void CloseMenu()
        {
            MenuOpen = false;
            SelectTool(BuildTool.None);
        }

        public void SelectTool(BuildTool tool)
        {
            if (tool != BuildTool.Wire) ClearSelection();
            Tool = tool;
            if (tool == BuildTool.None || tool == BuildTool.Wire) preview.Hide();
            if (tool != BuildTool.Wire) HideWirePreview();
            if (tool != BuildTool.None) MenuOpen = true;
        }

        void CycleTool(int step)
        {
            int next = ((int)Tool + step + 4) % 4;
            SelectTool((BuildTool)next);
        }

        // ── 설치 ────────────────────────────────────────────────

        void UpdatePlacement(BuildingKind kind)
        {
            ClearHover();
            Placement p = gm.Buildings.Evaluate(rig.AimRay, player.transform.position, player.transform.forward, kind);
            LastPlacement = p;

            if (p.Result == PlaceResult.NoSurface) preview.Hide();
            else preview.Show(gm.Buildings.PrefabOf(kind), p, gm.Catalog);

            if (GameInput.FirePressed) TryPlaceCurrent();
        }

        /// <summary>현재 도구로 마지막 판정 위치에 설치를 시도한다.</summary>
        public bool TryPlaceCurrent()
        {
            BuildingKind kind;
            if (Tool == BuildTool.Extractor) kind = BuildingKind.Extractor;
            else if (Tool == BuildTool.Turret) kind = BuildingKind.Turret;
            else return false;

            Placement p = LastPlacement;
            if (!p.IsValid)
            {
                gm.Toast(Describe(p.Result));
                return false;
            }

            Building b = gm.Buildings.Place(kind, p);
            if (b == null)
            {
                gm.Toast("건설에 실패했습니다");
                return false;
            }
            gm.Toast(b.DisplayName + " 건설 (-" + gm.Buildings.CostOf(kind) + ")");
            return true;
        }

        public static string Describe(PlaceResult result)
        {
            switch (result)
            {
                case PlaceResult.NoSurface: return "지표를 바라보세요";
                case PlaceResult.NoPrefab: return "건물 프리팹이 없습니다";
                case PlaceResult.TooFar: return "너무 멀어서 지을 수 없습니다";
                case PlaceResult.TooClose: return "다른 건물과 너무 가깝습니다";
                case PlaceResult.NotEnoughResources: return "자원이 부족합니다";
                default: return string.Empty;
            }
        }

        // ── 전선 ────────────────────────────────────────────────

        void UpdateWire()
        {
            preview.Hide();
            Building target = interactor != null ? interactor.AimedBuilding : null;

            if (target != hovered)
            {
                ClearHover();
                hovered = target;
                if (hovered != null && hovered != WireFirst) hovered.SetHighlight(HoverColor);
            }

            if (WireFirst != null) ShowWirePreview(target);
            else HideWirePreview();

            if (GameInput.FirePressed && target != null) HandleWireClick(target);
        }

        /// <summary>전선 도구로 건물을 클릭했을 때. 첫 클릭은 선택, 두 번째 클릭은 연결(이미 이어져 있으면 끊기).</summary>
        public void HandleWireClick(Building target)
        {
            if (target == null) return;

            if (WireFirst == null)
            {
                WireFirst = target;
                target.SetHighlight(SelectColor);
                gm.Toast("연결할 두 번째 건물을 클릭하세요");
                return;
            }

            if (target == WireFirst)
            {
                ClearSelection();
                return;
            }

            Building first = WireFirst;
            ClearSelection();
            if (gm.Power.IsLinked(first, target))
            {
                gm.Power.Disconnect(first, target);
                gm.Toast("전선을 끊었습니다");
            }
            else if (gm.Power.Connect(first, target))
            {
                gm.Toast("전선을 연결했습니다");
            }
        }

        void ClearSelection()
        {
            if (WireFirst != null) WireFirst.SetHighlight(null);
            WireFirst = null;
        }

        void ClearHover()
        {
            if (hovered != null && hovered != WireFirst) hovered.SetHighlight(null);
            hovered = null;
        }

        void ShowWirePreview(Building hoverTarget)
        {
            WireView wires = gm.Wires;
            if (wires == null) return;
            Vector3 end;
            if (hoverTarget != null && hoverTarget != WireFirst)
            {
                end = hoverTarget.WireAnchorPosition;
            }
            else
            {
                Ray ray = rig.AimRay;
                end = CelestialBody.RaycastNearest(ray, out CelestialBody aimedBody, out float t)
                    ? ray.GetPoint(t) + aimedBody.UpAt(ray.GetPoint(t)) * gm.Config.fx.wireHeight
                    : ray.GetPoint(20f);
            }
            wires.ShowPreview(WireFirst.WireAnchorPosition, end);
        }

        void HideWirePreview()
        {
            if (gm != null && gm.Wires != null) gm.Wires.HidePreview();
        }

        // ── 업그레이드 ──────────────────────────────────────────

        /// <summary>십자선이 가리키는 추출기를 업그레이드한다.</summary>
        public bool TryUpgradeAimed()
        {
            var extractor = interactor != null ? interactor.AimedBuilding as Extractor : null;
            if (extractor == null) return false;
            bool ok = gm.Buildings.TryUpgrade(extractor, out string message);
            gm.Toast(message);
            return ok;
        }
    }
}
