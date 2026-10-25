using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>건설 도구. 값은 뒤에 추가한다 (2차 4단계: 미사일 발사대 / 레이저 / 보호막 발생기, 5단계: 레이더, 6단계: 송전탑, 8단계: 로켓 발사대, 9단계: 송신기 / 수신기). 휠 순환은 이 번호 순서다.</summary>
    public enum BuildTool { None, Extractor, Turret, Wire, MissileLauncher, Laser, ShieldGenerator, Radar, Pylon, LaunchPad, Transmitter, Receiver }

    /// <summary>
    /// 건설 메뉴(B)와 도구 상태 머신.
    ///  B: 메뉴 열기/닫기   1·2·3·4·5·6·7·8·9·0·-(또는 휠): 추출기 / 포탑 / 전선 / 미사일 발사대 / 레이저 / 보호막 발생기 / 레이더 / 송전탑 / 로켓 발사대 / 송신기 / 수신기   좌클릭: 설치·연결(송신기와 수신기를 차례로 클릭하면 짝지음)   우클릭: 취소   U: 바라본 추출기 업그레이드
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

            // 조작이 막혔거나(커서 해제 · 목적지 선택 패널이 열림 · 게임 오버) 로켓을 타고 날아가는 중에는 건설하지 않는다 (2차 8단계)
            if (!gm.PlayerControlActive || (player != null && player.IsRiding))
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
                case 4: SelectTool(BuildTool.MissileLauncher); break;
                case 5: SelectTool(BuildTool.Laser); break;
                case 6: SelectTool(BuildTool.ShieldGenerator); break;
                case 7: SelectTool(BuildTool.Radar); break;
                case 8: SelectTool(BuildTool.Pylon); break;
                case 9: SelectTool(BuildTool.LaunchPad); break;
                case 10: SelectTool(BuildTool.Transmitter); break;   // 0 키 (10번째 도구)
                case 11: SelectTool(BuildTool.Receiver); break;      // 마이너스(-) 키 (11번째 도구)
            }
            float wheel = GameInput.Scroll;
            if (wheel > 0f) CycleTool(-1);
            else if (wheel < 0f) CycleTool(1);

            if (GameInput.CancelPressed)
            {
                if (Tool != BuildTool.None) SelectTool(BuildTool.None);
                else CloseMenu();
            }

            if (TryKindOf(Tool, out BuildingKind placementKind))
            {
                UpdatePlacement(placementKind);
            }
            else if (Tool == BuildTool.Wire)
            {
                UpdateWire();
            }
            else
            {
                preview.Hide();
                ClearHover();
            }
        }

        /// <summary>설치 도구가 세우는 건물 종류. 설치 도구가 아니면(None / Wire) false.</summary>
        public static bool TryKindOf(BuildTool tool, out BuildingKind kind)
        {
            switch (tool)
            {
                case BuildTool.Extractor: kind = BuildingKind.Extractor; return true;
                case BuildTool.Turret: kind = BuildingKind.Turret; return true;
                case BuildTool.MissileLauncher: kind = BuildingKind.MissileLauncher; return true;
                case BuildTool.Laser: kind = BuildingKind.Laser; return true;
                case BuildTool.ShieldGenerator: kind = BuildingKind.ShieldGenerator; return true;
                case BuildTool.Radar: kind = BuildingKind.Radar; return true;
                case BuildTool.Pylon: kind = BuildingKind.Pylon; return true;
                case BuildTool.LaunchPad: kind = BuildingKind.LaunchPad; return true;
                case BuildTool.Transmitter: kind = BuildingKind.Transmitter; return true;
                case BuildTool.Receiver: kind = BuildingKind.Receiver; return true;
                default: kind = BuildingKind.Extractor; return false;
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
            int count = System.Enum.GetValues(typeof(BuildTool)).Length;
            int next = ((int)Tool + step + count) % count;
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
            if (!TryKindOf(Tool, out BuildingKind kind)) return false;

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
                case PlaceResult.NotAllowedOnBody: return BuildingRules.NotAllowedMessage;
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

        /// <summary>
        /// 전선 도구로 건물을 클릭했을 때. 첫 클릭은 선택, 두 번째 클릭은 연결(이미 이어져 있으면 끊기).
        /// 2차 9단계: 송신기와 수신기를 차례로 클릭하면(순서 무관) 짝지음(이미 짝이면 해제)이고, 송신기-송신기 · 수신기-수신기 · 송수신기-일반 건물은 거부하고 알린다
        /// (<see cref="TransmissionSystem.ClickPair"/>). 천체가 다른 일반 건물 둘은 전선으로 이을 수 없다(거부하고 알린다).
        /// </summary>
        public void HandleWireClick(Building target)
        {
            if (target == null) return;

            if (WireFirst == null)
            {
                WireFirst = target;
                target.SetHighlight(SelectColor);
                gm.Toast(RelayRules.IsRelay(target.Kind) ? RelayRules.FirstClickHint(target.Kind) : "연결할 두 번째 건물을 클릭하세요");
                return;
            }

            if (target == WireFirst)
            {
                ClearSelection();
                return;
            }

            Building first = WireFirst;
            ClearSelection();

            if (gm.Transmission != null)
            {
                PairResult pair = gm.Transmission.ClickPair(first, target, out string pairMessage);
                if (pair != PairResult.NotRelay)
                {
                    if (pairMessage.Length > 0) gm.Toast(pairMessage);
                    return;
                }
            }

            if (!PowerNetwork.CanWire(first, target))
            {
                gm.Toast(PowerNetwork.WireRefusal(first, target));
                return;
            }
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

            // 송신기/수신기를 첫 클릭했으면 전선이 아니라 짝짓기 중이다 (2차 10단계, 9단계 리뷰 지적): 청록 전선 미리보기는 숨기고,
            // 반대 종류 송수신기를 가리킬 때만 연결된 뒤의 모습(금빛 직선)을 보여 준다. 일반 건물을 첫 클릭했으면 기존 전선 미리보기 그대로.
            var firstRelay = WireFirst as RelayNode;
            if (firstRelay != null)
            {
                wires.HidePreview();
                var other = hoverTarget as RelayNode;
                if (other != null && other != firstRelay && other.Kind != firstRelay.Kind) wires.ShowPairingPreview(firstRelay.AntennaPosition, other.AntennaPosition);
                else wires.HidePairingPreview();
                return;
            }
            wires.HidePairingPreview();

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
            if (gm != null && gm.Wires != null)
            {
                gm.Wires.HidePreview();
                gm.Wires.HidePairingPreview();
            }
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
