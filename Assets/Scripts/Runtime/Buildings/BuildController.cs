using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>건설 도구. 값은 뒤에 추가한다 (5차 2단계: 추출기 2단 / 3단 = 16 / 17). 휠 순환은 이 번호 순서다.</summary>
    public enum BuildTool { None, Extractor, Turret, Wire, MissileLauncher, Laser, ShieldGenerator, Radar, Pylon, LaunchPad, Transmitter, Receiver, WirePoleMk1, WirePoleMk2, WirePoleMk3, NukeSilo, ExtractorTier2, ExtractorTier3 }

    /// <summary>
    /// 건설 메뉴(B)와 도구 상태 머신.
    ///  B: 메뉴 열기/닫기   1·2·3·4·5·6·7·8·9·0·-·=·[·](또는 휠): 추출기 / 포탑 / 전선 / 미사일 발사대 / 레이저 / 보호막 발생기 / 레이더 / 송전탑 / 우주선 건조소 / 송신기 / 수신기 / 전선 기둥 Mk1 / Mk2 / Mk3
    ///  (숫자 키 11개가 다 차서 기둥 도구는 = [ ] 키다)   좌클릭: 설치·연결(송신기와 수신기를 차례로 클릭하면 짝지음)   우클릭: 취소 (전선 도구에서는 선택 취소 -> 가리키는 전선 철거 -> 도구 취소 순서)   U: 바라본 추출기 업그레이드
    /// 5차 2단계: ; 키 추출기 2단, ' 키 추출기 3단. U는 모델과 위치를 유지하며 그 종류의 레벨을 올린다.
    /// 규칙 자체(배치 판정, 지불, 업그레이드, 전선 판정 · 지불 · 환불)는 BuildingService / WireService 가 맡고 여기서는 입력→호출만 한다.
    /// 3차 3단계 전선 도구: 건물을 차례로 클릭해 잇고(길이 100m 이하 · 연결 수 · 비용 25m 당 1), 첫 건물을 고른 뒤 빈 땅을 클릭하면 Mk1 기둥을 세워 잇고 선택이 그 기둥으로 옮겨 간다.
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

        // ── 전선 미리보기 (3차 3단계): HUD 가 읽는 값. 전선 도구로 첫 건물을 고른 뒤 건물이나 빈 땅을 조준하는 동안 매 프레임 숫자만 갱신한다 (문자열은 만들지 않는다) ──

        /// <summary>전선 미리보기의 판정이 유효한가: 첫 건물을 고르고 다른 건물이나 빈 땅을 조준하는 동안 true. 선택이 없거나 허공 · 선택한 건물 자신 · 송수신기 짝짓기를 조준하면 false (아래 값은 비운다)</summary>
        public bool WirePreviewActive { get; private set; }

        /// <summary>조준한 대상에 전선을 이을 수 있는가 (<see cref="WireCheck.Ok"/> 면 청록, 아니면 빨강 미리보기). <see cref="WirePreviewActive"/> 일 때만 뜻이 있다.</summary>
        public WireCheck WirePreviewCheck { get; private set; }

        /// <summary>두 전선 고정점 사이 직선거리 (m). 빈 땅이면 첫 건물에서 새 기둥의 고정점까지. 기둥 자리가 막혔거나 다른 천체이면 0</summary>
        public double WirePreviewLength { get; private set; }

        /// <summary>전선 비용 (자원). 빈 땅이면 새 Mk1 기둥 비용 + 전선 비용의 합계</summary>
        public ResourceCost WirePreviewCost { get; private set; }

        /// <summary>빈 땅을 조준하고 있는가 (클릭하면 Mk1 기둥을 세워 잇는다). 건물을 조준하면 false</summary>
        public bool WirePreviewToGround { get; private set; }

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
                case 12: SelectTool(BuildTool.WirePoleMk1); break;   // = 키 (12번째 도구, 3차 3단계)
                case 13: SelectTool(BuildTool.WirePoleMk2); break;   // [ 키 (13번째 도구)
                case 15: SelectTool(BuildTool.NukeSilo); break; // N 키
                case 14: SelectTool(BuildTool.WirePoleMk3); break;   // ] 키 (14번째 도구)
                case 16: SelectTool(BuildTool.ExtractorTier2); break; // ; 키
                case 17: SelectTool(BuildTool.ExtractorTier3); break; // ' 키
            }
            float wheel = GameInput.Scroll;
            if (wheel > 0f) CycleTool(-1);
            else if (wheel < 0f) CycleTool(1);

            if (GameInput.CancelPressed)
            {
                // 우클릭 (3차 3단계): 전선 도구에서는 (1) 첫 건물을 고르는 중이면 선택만 취소 (2) 아니면 시선이 가리키는 전선 철거 + 환불 - 둘 다 아니면 기존 동작 (도구 취소 -> 메뉴 닫기).
                // UpdateWire 보다 먼저 소비한다 (같은 프레임의 좌클릭 처리보다 앞선다).
                bool wireHandled = Tool == BuildTool.Wire && HandleWireCancel(rig.AimRay);
                if (!wireHandled)
                {
                    if (Tool != BuildTool.None) SelectTool(BuildTool.None);
                    else CloseMenu();
                }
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
                case BuildTool.ExtractorTier2: kind = BuildingKind.ExtractorTier2; return true;
                case BuildTool.ExtractorTier3: kind = BuildingKind.ExtractorTier3; return true;
                case BuildTool.Turret: kind = BuildingKind.Turret; return true;
                case BuildTool.MissileLauncher: kind = BuildingKind.MissileLauncher; return true;
                case BuildTool.Laser: kind = BuildingKind.Laser; return true;
                case BuildTool.ShieldGenerator: kind = BuildingKind.ShieldGenerator; return true;
                case BuildTool.Radar: kind = BuildingKind.Radar; return true;
                case BuildTool.Pylon: kind = BuildingKind.Pylon; return true;
                case BuildTool.LaunchPad: kind = BuildingKind.LaunchPad; return true;
                case BuildTool.Transmitter: kind = BuildingKind.Transmitter; return true;
                case BuildTool.Receiver: kind = BuildingKind.Receiver; return true;
                case BuildTool.WirePoleMk1: kind = BuildingKind.WirePoleMk1; return true;
                case BuildTool.WirePoleMk2: kind = BuildingKind.WirePoleMk2; return true;
                case BuildTool.WirePoleMk3: kind = BuildingKind.WirePoleMk3; return true;
                case BuildTool.NukeSilo: kind = BuildingKind.NukeSilo; return true;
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
            if (tool != BuildTool.Wire)
            {
                ClearSelection();
                ClearHover();
            }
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
                gm.ToastDenied(Describe(p.Result));   // 소리-2단계: 자원 부족 · 너무 멂 · 겹침 등 건설 거절
                return false;
            }

            Building b = gm.Buildings.Place(kind, p);
            if (b == null)
            {
                gm.ToastDenied("건설에 실패했습니다");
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
            WireConfig wire = gm.Config.wire;
            Ray ray = rig.AimRay;
            // 조준 건물은 PlayerInteractor.AimedBuilding(상호작용 거리 14m)이 아니라 전선 도구 전용 사거리(wire.aimRange)로 직접 찾는다
            Building target = FindBuilding(ray, wire.aimRange);

            if (target != hovered)
            {
                ClearHover();
                hovered = target;
                if (hovered != null && hovered != WireFirst) hovered.SetHighlight(HoverColor);
            }

            if (WireFirst == null)
            {
                preview.Hide();
                HideWirePreview();
                if (GameInput.FirePressed)
                {
                    if (target != null) HandleWireClick(target, GameInput.BoostHeld);
                    else gm.Toast("먼저 전선을 이을 건물을 클릭하세요");
                }
                return;
            }

            // 첫 건물을 고른 상태: 건물이 아닌 곳을 가리키면 Mk1 기둥을 세울 자리를 판정한다 (유령 · 미리보기 · 클릭이 같은 판정을 쓴다)
            Placement ground = default;
            if (target == null)
            {
                ground = gm.Buildings.Evaluate(ray, player.transform.position, player.transform.forward, BuildingKind.WirePoleMk1);
            }
            ShowWirePreview(target, ground, ray);

            if (GameInput.FirePressed)
            {
                if (target != null) HandleWireClick(target, GameInput.BoostHeld);
                else HandleWireGroundClick(ground);
            }
        }

        /// <summary>조준 광선이 사거리 안에서 처음 맞는 것이 건물이면 그 건물. 지표나 다른 물체가 먼저 맞으면(또는 아무것도 없으면) null.</summary>
        Building FindBuilding(Ray ray, float range)
        {
            if (!Hitscan.Cast(ray, range, transform, out RaycastHit hit)) return null;
            return hit.collider.GetComponentInParent<Building>();
        }

        /// <summary>
        /// 전선 도구로 건물을 클릭했을 때. 첫 클릭은 선택, 같은 건물을 다시 클릭하면 선택 취소, 다른 건물을 클릭하면 연결을 시도한다:
        /// 연결하면 비용을 내고 알린 뒤 선택을 해제하고, 못 이으면(너무 김 · 연결 수 가득 · 다른 천체 · 자원 부족 · 이미 이어짐) 이유를 알리고 <b>선택은 그대로 둔다</b> (다른 건물을 다시 조준해 시도).
        /// 이미 이어진 쌍을 다시 클릭해도 끊기지 않는다 (철거는 우클릭이다).
        /// 3차 3단계: 송수신기끼리도 일반 클릭은 전선(연결 수 1). Shift+두 번째 클릭은 기존 무선 짝짓기/해제다.
        /// </summary>
        public void HandleWireClick(Building target, bool pairRelays = false)
        {
            if (target == null || target.IsDestroyed) return;

            if (WireFirst == null)
            {
                WireFirst = target;
                target.SetHighlight(SelectColor);
                gm.Toast(RelayRules.IsRelay(target.Kind) ? RelayRules.FirstClickHint(target.Kind) : "연결할 건물이나 빈 땅을 클릭하세요");
                return;
            }

            if (target == WireFirst)
            {
                ClearSelection();
                return;
            }

            Building first = WireFirst;

            if (pairRelays && gm.Transmission != null)
            {
                PairResult pair = gm.Transmission.ClickPair(first, target, out string pairMessage);
                if (pair != PairResult.NotRelay)
                {
                    ClearSelection();
                    if (pairMessage.Length > 0) gm.Toast(pairMessage);
                    return;
                }
            }

            WireCheck check = gm.Wiring.Check(first, target, out double length, out int cost);
            if (check == WireCheck.Ok && gm.Wiring.TryConnect(first, target, out check))
            {
                ClearSelection();
                gm.Toast("전선을 연결했습니다 (-나무 " + cost + ")");
                return;
            }
            gm.Toast(gm.Wiring.Describe(check, first, target, length, cost));
        }

        /// <summary>
        /// 전선 도구로 빈 땅을 클릭했을 때 (3차 3단계, <paramref name="placement"/> 는 그 자리의 Mk1 기둥 배치 판정): 첫 건물을 고른 상태면 Mk1 기둥을 세우고 (기둥 비용) 첫 건물과 전선으로 잇는다 (전선 비용).
        /// 먼저 합계로 판정하므로 못 이으면 기둥도 세우지 않고 아무것도 지불하지 않으며 이유를 알리고 선택은 그대로 둔다.
        /// 성공하면 true, 선택이 새 기둥으로 옮겨 가서 이어서 땅을 클릭해 전선을 늘려 갈 수 있다. 선택이 없으면 안내 문구만 띄운다.
        /// </summary>
        public bool HandleWireGroundClick(Placement placement)
        {
            Building first = WireFirst;
            if (first == null)
            {
                gm.Toast("먼저 전선을 이을 건물을 클릭하세요");
                return false;
            }
            if (placement.Result == PlaceResult.NoSurface)
            {
                gm.Toast(Describe(PlaceResult.NoSurface));
                return false;
            }

            Building pole = null;
            WireCheck check = gm.Wiring.CheckNewPole(first, placement, out double length, out _, out ResourceCost total);
            if (check == WireCheck.Ok && gm.Wiring.TryConnectNewPole(first, placement, out check, out pole))
            {
                ClearSelection();
                WireFirst = pole;
                pole.SetHighlight(SelectColor);
                gm.Toast("전선 기둥을 세우고 연결했습니다 (-" + total + ")");
                return true;
            }

            // 자리가 막힌 이유(너무 멀다 · 다른 건물과 가깝다 ...)는 건설 도구와 같은 문구로 알린다
            string placementReason = check == WireCheck.NoPlacement ? Describe(placement.Result) : string.Empty;
            gm.Toast(placementReason.Length > 0 ? placementReason : gm.Wiring.Describe(check, first, null, length, total));
            return false;
        }

        /// <summary>
        /// 전선 도구의 우클릭 (3차 3단계): (1) 첫 건물을 고르는 중이면 선택만 취소한다 (도구는 그대로) (2) 아니면 조준 광선이 가리키는 전선(사거리 wire.aimRange, 선택 반경 wire.pickRadius)을 철거하고 지불액을 환불한다.
        /// 환불이 있으면 환불 통로가 "전선 환불 +N" 을 알리고, 환불이 0 인 전선이면 "전선을 철거했습니다" 만 알린다. 둘 중 하나를 했으면 true, 아무 일도 없으면 false (호출한 쪽이 도구 취소 / 메뉴 닫기를 한다).
        /// </summary>
        public bool HandleWireCancel(Ray aim)
        {
            if (WireFirst != null)
            {
                ClearSelection();
                return true;
            }

            WireConfig wire = gm.Config.wire;
            if (!gm.Wiring.PickWire(aim, wire.aimRange, wire.pickRadius, out PowerNetwork.Link link)) return false;
            if (!gm.Wiring.TryRemove(link.A, link.B, out int refund)) return false;
            if (refund <= 0) gm.Toast("전선을 철거했습니다");
            return true;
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

        /// <summary>
        /// 전선 도구 미리보기: 첫 건물에서 조준한 곳까지 처진 곡선과 (빈 땅이면) Mk1 기둥 유령. 이을 수 있으면 청록, 아니면 빨강 (유령도 같이).
        /// Shift를 누르고 송수신기를 가리킬 때만 금빛 무선 짝짓기 미리보기다. 나머지는 전선 규칙을 표시한다.
        /// 판정은 숫자 속성(WirePreview...)으로 남긴다 - 프레임마다 문자열을 만들지 않는다.
        /// </summary>
        void ShowWirePreview(Building hoverTarget, Placement ground, Ray ray)
        {
            WireView wires = gm.Wires;
            if (wires == null) return;

            Building first = WireFirst;
            ClearWirePreviewState();

            var firstRelay = first as RelayNode;
            var otherRelay = hoverTarget as RelayNode;
            if (GameInput.BoostHeld && firstRelay != null && otherRelay != null)
            {
                // 송신기-수신기는 전선이 아니라 짝짓기: 반대 종류를 가리킬 때만 연결된 뒤의 모습(금빛 직선), 같은 종류나 자기 자신이면 보여 줄 것이 없다
                preview.Hide();
                wires.HidePreview();
                if (otherRelay != firstRelay && otherRelay.Kind != firstRelay.Kind) wires.ShowPairingPreview(firstRelay.AntennaPosition, otherRelay.AntennaPosition);
                else wires.HidePairingPreview();
                return;
            }
            wires.HidePairingPreview();

            if (hoverTarget == first)
            {
                // 선택한 건물 자신을 가리키는 중 (클릭하면 선택 취소)
                preview.Hide();
                wires.HidePreview();
                return;
            }

            if (hoverTarget != null)
            {
                preview.Hide();
                WireCheck check = gm.Wiring.Check(first, hoverTarget, out double length, out int cost);
                SetWirePreviewState(check, length, new ResourceCost(cost, 0), false);
                wires.ShowPreview(first.WireAnchorPosition, hoverTarget.WireAnchorPosition, check == WireCheck.Ok);
                return;
            }

            if (ground.Result != PlaceResult.NoSurface)
            {
                // 빈 땅: 클릭하면 Mk1 기둥을 세우고 잇는다 -> 유령 + 첫 앵커에서 새 기둥 앵커까지의 곡선. 판정(기둥 자리 + 길이 + 연결 수 + 기둥 비용 합계)이 실패하면 둘 다 빨강
                WireCheck check = gm.Wiring.CheckNewPole(first, ground, out double length, out _, out ResourceCost total);
                SetWirePreviewState(check, length, total, true);
                Placement ghost = ground;
                if (check != WireCheck.Ok && ghost.IsValid) ghost.Result = PlaceResult.TooFar;   // 자리는 비었지만 전선을 이을 수 없다: 유령도 빨강
                preview.Show(gm.Buildings.PrefabOf(BuildingKind.WirePoleMk1), ghost, gm.Catalog);
                wires.ShowPreview(first.WireAnchorPosition, gm.Wiring.PoleAnchorAt(ground, BuildingKind.WirePoleMk1), check == WireCheck.Ok);
                return;
            }

            // 허공을 가리킨다 (지표도 건물도 아님): 조준 방향 20m 앞까지 청록 선
            preview.Hide();
            wires.ShowPreview(first.WireAnchorPosition, ray.GetPoint(20f), true);
        }

        void SetWirePreviewState(WireCheck check, double length, ResourceCost cost, bool toGround)
        {
            WirePreviewActive = true;
            WirePreviewCheck = check;
            WirePreviewLength = length;
            WirePreviewCost = cost;
            WirePreviewToGround = toGround;
        }

        void ClearWirePreviewState()
        {
            WirePreviewActive = false;
            WirePreviewCheck = WireCheck.Ok;
            WirePreviewLength = 0.0;
            WirePreviewCost = ResourceCost.Zero;
            WirePreviewToGround = false;
        }

        void HideWirePreview()
        {
            ClearWirePreviewState();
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
