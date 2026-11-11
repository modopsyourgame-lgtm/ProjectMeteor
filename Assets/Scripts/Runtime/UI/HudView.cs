using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectMeteor
{
    /// <summary>
    /// HUD. 자원량 / 전력망 생산·소비 / 행성 생명력 바 / 웨이브 번호와 운석 착탄까지 시간 / 카메라 모드 + 건설 메뉴, 조준 정보, 게임오버 화면.
    /// 캔버스를 코드로 만들어서 씬 파일이 단순하다.
    /// 2차 5단계: 탐지된 운석에 화면 마커(운석 위치의 작은 마름모 + 고도 · 낙하까지 남은 시간 라벨)를 그린다.
    /// 2차 10단계: 전역 HUD 정리. 우상단(웨이브 패널 아래)에 <b>상태 패널</b>(<see cref="HudStatusPanel"/>: 현재 있는 천체 · 낙하 허용 구역 반경 · 탐지 운석 수 · 보호막 상태 / 재가동 시간)을 모았다.
    /// 화면 배치는 <see cref="HudLayout"/> 의 숫자 한 벌이다 (배치 표는 DevNotes 3장).
    /// 3차 2단계: 로켓 목적지 선택 화면(모달)이 없어지고 직접 모는 우주선의 <b>계기 패널</b>(<see cref="HudShipPanel"/>, 우하단)이 생겼다. 조종 중에는 십자선 · 조준 건물 정보 · 건설 메뉴 · 상호작용 안내가 숨고
    /// 상태 패널의 현재 천체 줄은 우주선에서 가장 가까운 천체를 보여 준다. 하단 안내 줄은 우주선 탑승 · 건조 · 호출을 안내한다.
    /// 3차 3단계 (전선 개편): 건설 메뉴가 도구 14개가 됐다 (전선 기둥 Mk1 · Mk2 · Mk3 = <c>[=]</c> <c>[[]</c> <c>[]]</c> 키). 전선 도구는 안내 문구가 새 규칙(좌클릭 연결 · 우클릭 철거 / 선택 취소)을 말하고,
    /// 첫 건물을 고르면 메뉴 맨 아래에 미리보기 정보 한 줄(길이 · 최대 · 비용, 못 이으면 이유를 경고색으로)을 보여 준다 - 값은 <see cref="BuildController"/> 의 <c>WirePreview*</c> 를 읽는다.
    /// 조준 건물 정보 패널에는 모든 건물에 '전선 연결 n/m' 줄이 생겼다.
    /// 3차 4단계: 21:9는 세로 기준 배율, 탐지 마커는 패널 밖에 라벨을 놓고 실제 운석 투영점에 연결선을 남긴다.
    /// 모든 글자는 <b>내용이 바뀔 때만</b> 새로 만든다 (정수로 보이는 값의 키 비교) - 정상 상태의 프레임에는 문자열 할당이 없다.
    /// 건설 메뉴도 같다(수정 라운드 11: 도구 · 안내 문구를 정하는 값 · 도구별 비용 · 살 수 있는지가 키). 3차 5단계: 조준 패널도 실제 표시 포맷의 키가 바뀔 때만 문자열을 만든다.
    /// 실행 순서 30: 탐지 시스템(5)이 이번 프레임에 만든 탐지 목록과 운석의 이동이 끝난 뒤에 읽는다.
    /// 탐지 마커만 <c>LateUpdate</c> 에서 그린다: 카메라는 <see cref="PlayerCameraRig"/> 의 LateUpdate(순서 0)에서 놓이므로, 그 뒤(30)에 투영해야
    /// 이번 프레임에 렌더되는 자세로 운석을 화면 좌표로 바꾼다 (Update 에서 투영하면 지난 프레임의 카메라 자세라 시점을 돌리거나 행성이 자전하면 한 프레임 뒤처진다).
    /// 나머지 갱신(Refresh*)은 카메라와 무관해서 Update 에 둔다.
    /// 5차 1단계: 우상단 웨이브 패널의 2줄이 "다음 웨이브까지" 에서 <b>"운석 착탄까지 N초"</b> 로 바뀌었고(<see cref="ImpactEta"/>: 떨어지는 운석 · 생성 대기 중인 운석 중 가장 먼저 지표에 닿을 것, 없으면 다음 웨이브 첫 운석의 예상 '약 N초'),
    /// 1줄에는 시간 배속이 1 이 아닐 때 굵은 배속 태그(<c>x16</c>, 구동이 잘리면 <c>x16 (실제 x9.8)</c>)가 붙는다. 패널 크기는 그대로다. 십자선 아래에는 철거(X 길게 누르기) 진행 막대(<see cref="HudHoldBar"/>)가 생겼고
    /// 그 라벨("철거 62%  기관총 포탑")은 하단 안내 줄에 뜬다. 철거할 수 있는 건물을 바라보면(조종 중이 아닐 때) 같은 안내 줄에 "[X] 길게 눌러 철거" 안내가 가장 낮은 우선순위로 뜬다.
    /// </summary>
    [DefaultExecutionOrder(30)]
    public sealed class HudView : MonoBehaviour
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // 조준 건물 정보 패널 · 건설 메뉴 크기는 HudLayout 으로 옮겼다 (2차 10단계). 3차 3단계: 전선 줄이 더해져 보통 470x160, 포탑 등 줄이 많은 시설 540x188, 건설 메뉴 도구 14개 480x602
        static readonly Vector2 TargetPanelSize = HudLayout.TargetSize;
        static readonly Vector2 TurretPanelSize = HudLayout.TargetSizeLarge;

        /// <summary>하단 안내 줄: 조작이 막혀 있을 때(커서가 풀렸을 때)의 문구</summary>
        public const string PausedPromptText = "화면을 클릭하면 조작이 재개됩니다";

        /// <summary>
        /// 하단 안내 줄: 건물을 바라보고 있을 때(우주선을 몰고 있지 않고 조작이 살아 있을 때)의 철거 안내 (5차 1단계). 우선순위가 가장 낮다 -
        /// 조작 재개 · 길게 누르는 중 진행 라벨 · 우주선 탑승 / 건조 / 호출 · 파편 줍기 안내가 있으면 그것이 먼저 보인다.
        /// 철거할 수 없는 건물(<see cref="BuildingService.CanDemolish"/> 가 사유를 돌려주는 경보 · 발사 중인 핵 사일로 등)을 바라볼 때는 뜨지 않는다.
        /// </summary>
        public const string DemolishHintText = "[X] 길게 눌러 철거";

        /// <summary>실제 배속이 선택한 배속보다 이 비율 아래로 내려가면(= 5% 넘게 모자라면) 웨이브 패널 태그에 실제 배속을 괄호로 붙인다</summary>
        const float EffectiveShownBelow = 0.95f;

        GameManager gm;
        BuildController build;
        PlayerInteractor interactor;
        PlayerCameraRig rig;
        GatheringController gathering;
        PistolWeapon pistol;
        HudShotMarker shotMarker;

        Canvas canvas;
        HudCanvasScaler hudScaler;
        Text resourceText, powerText, waveText, lifeText, cameraText, targetText, promptText, toastText, menuText, satelliteHint;
        int satelliteHintCount = -1, satelliteHintMax = -1, satelliteHintAffordable = -1;
        ResourceCost satelliteHintCost;
        Text gameOverTitle, gameOverBody;
        RectTransform lifeFill;
        RectTransform lifePanel, lifeBarBackground;
        string measuredLifeText;
        float measuredLifeWidth, measuredLifeScale;
        Image lifeFillImage;
        GameObject gameOverPanel, menuPanel, targetPanel, crosshair;
        RectTransform targetPanelRect;

        // 전역 상태 패널 (2차 10단계) / 우주선 계기 패널 (3차 2단계, 조종 중에만 켜진다)
        HudStatusPanel status;
        HudShipPanel shipPanel;

        // 길게 누르기 진행 막대 (5차 1단계): 십자선 아래, 철거(X)가 쓰고 4단계 채집이 재사용한다
        HudHoldBar holdBar;
        HudCompass compass;
        HudVitalsPanel vitals;

        // 위 막대 · 안내 줄의 값 캐시 (같은 값이면 문자열을 다시 만들지 않는다)
        int lastWood = int.MinValue, lastOre = int.MinValue;
        float lastProduction = float.NaN, lastConsumption = float.NaN;
        int lastGridCount = -1;
        int lastDevToolFlags = -1;
        string devToolStatus = string.Empty;
        float lastLife = float.NaN, lastMaxLife = float.NaN;
        // 우상단 웨이브 패널의 키 (5차 1단계): 글자를 정하는 정수만 - 웨이브 번호 · 게임오버 · 배속(배율 값) · 실제 배속의 10분의 1(0 = 태그에 안 붙임) ·
        // 착탄 줄(종류 · 값 · 10분의 1초 모드). 하나라도 바뀔 때만 문자열을 새로 만든다 (정상 상태 프레임은 할당 0).
        int lastWaveNumber = -1;
        bool lastWaveOver;
        int lastWaveMultiplier = int.MinValue, lastWaveEffectiveTenths = -1;
        int lastWaveEta = -1, lastWaveEtaValue = int.MinValue;
        int lastInvasionSeconds = -1, lastInvasionCount = -1;
        readonly List<InvasionShip> waveShips = new List<InvasionShip>();
        bool lastWaveEtaTenths;
        string warnHex = string.Empty;
        int lastCameraMode = -1;
        string shipyardPrompt = string.Empty, debrisPrompt = string.Empty;
        ResourceCost shipyardPromptCost = new ResourceCost(-1, -1);
        int shipyardPromptAffordable = -1;
        int lastGameOverWave = -1, lastGameOverShot = -1, lastGameOverImpacts = -1, lastGameOverDestroyed = -1;
        int lastGameOverReason = -1;
        bool lastGameOverCanRestart;
        UnityEngine.Object repairPromptTarget;
        ResourceCost repairPromptCost = new ResourceCost(-1, -1);
        bool repairPromptAffordable, repairPromptDemolishable;
        string repairPrompt = string.Empty;

        // 건설 메뉴의 값 캐시 (2차 10단계 수정 라운드 11): 메뉴를 열어 두고 짓는 것이 가장 흔한 상태다.
        // 키 = [도구, 설치 판정 결과(설치 도구일 때, 아니면 -1), 전선 도구의 첫 건물 종류(없으면 -1), 도구별 나무/광석 비용 x 17, 살 수 없는 도구의 비트 마스크,
        //       (3차 3단계) 짝짓기 안내 중인가 0/1, 전선 미리보기 정보 줄: 판정(정보 줄이 없으면 -1) · 빈 땅이면 1 · 정수 미터 길이 · 정수 미터 최대 · 비용]
        // 글자를 정하는 값이 하나도 안 바뀌면 문자열을 새로 만들지 않는다. 전선 미리보기는 조준점이 움직여도 정수 미터와 판정이 그대로이면 같은 키다.
        const int MenuToolCount = HudLayout.BuildMenuToolCount;
        const int MenuKeyTool = 0, MenuKeyPlacement = 1, MenuKeyWireFirst = 2, MenuKeyCosts = 3;
        const int MenuKeyAfford = MenuKeyCosts + MenuToolCount * 2;
        const int MenuKeyPairing = MenuKeyAfford + 1;
        const int MenuKeyInfo = MenuKeyPairing + 1, MenuKeyGround = MenuKeyInfo + 1, MenuKeyMeters = MenuKeyGround + 1, MenuKeyMax = MenuKeyMeters + 1, MenuKeyWireCost = MenuKeyMax + 1;
        const int MenuKeyLength = MenuKeyWireCost + 2;
        int[] menuKey = new int[MenuKeyLength], menuLastKey = new int[MenuKeyLength];
        bool menuKeyValid;

        // 조준 건물 정보 패널의 '전선 연결 n/m' 줄 캐시: 두 정수가 그대로이면 같은 문자열을 다시 쓴다
        int wireUsedKey = -1, wireCapacityKey = -1;
        string wireUsageText = string.Empty;
        readonly HudTargetKey targetKey = new HudTargetKey();
        Building targetKeyBuilding;
        bool legacyTargetRefresh;

        /// <summary>성능 검증 대조군: true면 캐시를 건너뛰고 4단계의 매 프레임 문자열 생성 본문을 그대로 실행한다. 게임에서는 기본 false.</summary>
        public bool LegacyTargetRefresh
        {
            get => legacyTargetRefresh;
            set
            {
                if (legacyTargetRefresh == value) return;
                legacyTargetRefresh = value;
                targetKey.Invalidate();
            }
        }

        /// <summary>조준 건물 정보 문구를 실제로 새로 만든 횟수. 내용이 그대로인 캐시 적중에는 증가하지 않는다.</summary>
        public int TargetRebuildCount { get; private set; }

        // 탐지된 운석 마커 (2차 5단계): 운석 위치에 작은 마름모 + 짧은 라벨. 풀링한다.
        sealed class MeteorMarker
        {
            public RectTransform Root;
            public RectTransform Leader;
            public Text Label;
            public Image Diamond, LeaderImage;
            public Text EdgeArrow;
            public Meteor Meteor;
            public InvasionShip Ship;
            public bool Shown;
            public Vector2 ProjectedViewport;
            public Rect DisplayBounds;
            public int LastAltitude = int.MinValue;
            public int LastSeconds = int.MinValue;
            public bool RadarWarning;
        }

        static readonly Color MarkerColor = new Color(1f, 0.82f, 0.30f, 0.95f);
        internal static readonly Color MeteorWarningColor = new Color(1f, .14f, .20f, 1f);
        const float MarkerRootSize = 14f, MarkerDiamondSize = 11f;
        const float MarkerLabelX = 16f, MarkerLabelY = -5f, MarkerLabelWidth = 240f, MarkerLabelHeight = 24f, MarkerOutline = 1.2f;
        static readonly Rect MarkerLocalBounds = MakeMarkerBounds();
        static readonly Rect ArrowLocalBounds = Rect.MinMaxRect(-15f, -15f, MarkerLocalBounds.xMax, 15f);
        RectTransform markerRoot;
        readonly List<MeteorMarker> meteorMarkers = new List<MeteorMarker>();
        readonly List<MeteorMarker> shipMarkers = new List<MeteorMarker>();
        readonly List<InvasionShip> shipMarkerScratch = new List<InvasionShip>();
        static readonly Color ShipMarkerColor = new Color(1f, .38f, .24f, .95f);
        public int InvasionMarkerCount { get; private set; }
        public int VisibleInvasionMarkerCount { get; private set; }
        public int InvasionMarkerPoolSize => shipMarkers.Count;
        public int InvasionMarkerLabelWrites { get; private set; }
        public InvasionShip InvasionMarkerShip(int index) => shipMarkers[index].Ship;
        public bool InvasionMarkerShown(int index) => shipMarkers[index].Shown;
        public string InvasionMarkerLabel(int index) => shipMarkers[index].Label.text;
        public Rect InvasionMarkerBounds(int index) => shipMarkers[index].DisplayBounds;
        public Vector2 InvasionMarkerProjectedViewport(int index) => shipMarkers[index].ProjectedViewport;
        readonly List<Meteor> markerScratch = new List<Meteor>();
        readonly List<Meteor> radarWarningScratch = new List<Meteor>();
        readonly List<RectTransform> markerPanels = new List<RectTransform>();
        RectTransform inventoryHotbarPanel, inventoryStoragePanel;
        bool inventoryLayoutOpen;
        ResourceCost debrisPromptResources = new ResourceCost(-1, -1);
        readonly List<Rect> markerPanelRects = new List<Rect>();
        readonly List<Rect> radarMarkerRects = new List<Rect>();
        readonly Vector3[] markerCorners = new Vector3[4];
        readonly HudMarkerLayout markerLayout = new HudMarkerLayout();

        static Rect MakeMarkerBounds()
        {
            float halfDiamond = MarkerDiamondSize * Mathf.Sqrt(2f) * 0.5f;
            float labelLeft = MarkerLabelX - MarkerRootSize * 0.5f;
            float labelTop = MarkerLabelY - MarkerRootSize * 0.5f;
            return Rect.MinMaxRect(Mathf.Min(-halfDiamond, labelLeft) - MarkerOutline,
                Mathf.Min(-halfDiamond, labelTop) - MarkerOutline,
                Mathf.Max(halfDiamond, labelLeft + MarkerLabelWidth) + MarkerOutline,
                Mathf.Max(halfDiamond, labelTop + MarkerLabelHeight) + MarkerOutline);
        }

        /// <summary>이번 프레임에 마커를 배정한 탐지 운석 수. 일반 탐지는 <c>detection.hudMarkerMax</c>까지이고 레이더 경보는 상한 밖에도 표시한다.</summary>
        public int DetectionMarkerCount { get; private set; }

        /// <summary>그중 화면에 보이는 마커 수. 화면 밖 레이더 경보 화살표를 포함한다.</summary>
        public int VisibleDetectionMarkerCount { get; private set; }

        /// <summary>마커 i (0 ~ DetectionMarkerCount-1)가 가리키는 운석</summary>
        public Meteor DetectionMarkerMeteor(int index) => meteorMarkers[index].Meteor;

        /// <summary>마커 i 가 화면에 보이는가</summary>
        public bool DetectionMarkerShown(int index) => meteorMarkers[index].Shown;

        /// <summary>마커 i 의 라벨 문구</summary>
        public string DetectionMarkerLabel(int index) => meteorMarkers[index].Label.text;

        /// <summary>마커 i 가 놓인 뷰포트 좌표 (0~1, 카메라 화면 비율. 보이는 마커만 의미가 있다)</summary>
        public Vector2 DetectionMarkerViewport(int index) => meteorMarkers[index].Root.anchorMin;

        /// <summary>패널 회피 전 실제 운석 투영점. 마커를 옮겼으면 연결선 끝이 이 위치를 가리킨다.</summary>
        public Vector2 DetectionMarkerProjectedViewport(int index) => meteorMarkers[index].ProjectedViewport;
        public Rect DetectionMarkerBounds(int index) => meteorMarkers[index].DisplayBounds;
        public bool DetectionMarkerLeaderShown(int index) => meteorMarkers[index].Leader.gameObject.activeInHierarchy;

        /// <summary>실제 연결선 RectTransform의 끝을 뷰포트로 환산한다 (저장한 투영값을 대신 반환하지 않는다).</summary>
        public Vector2 DetectionMarkerLeaderEndViewport(int index)
        {
            RectTransform leader = meteorMarkers[index].Leader;
            RectTransform root = (RectTransform)canvas.transform;
            Vector3 local = root.InverseTransformPoint(leader.TransformPoint(new Vector3(leader.rect.xMax, 0f, 0f)));
            return new Vector2((local.x - root.rect.xMin) / root.rect.width, (local.y - root.rect.yMin) / root.rect.height);
        }

        public Canvas Canvas => canvas;
        public string DevToolStatusContent => devToolStatus;
        public int PowerWriteCount { get; private set; }

        /// <summary>우주선 계기 패널이 지금 화면에 켜져 있는가 (조종 중, 3차 2단계)</summary>
        public bool ShipPanelShown => shipPanel != null && shipPanel.Shown;

        /// <summary>계기 패널에 보이는 글자 전체 (보이는 줄을 줄바꿈으로 이은 것). 켜져 있지 않으면 빈 문자열</summary>
        public string ShipPanelContent => shipPanel != null ? shipPanel.Content : string.Empty;

        /// <summary>우주선 계기 패널 (테스트가 줄 글자 · 색 · 크기를 읽는다)</summary>
        public HudShipPanel ShipPanel => shipPanel;

        /// <summary>우상단 상태 패널 (현재 천체 · 낙하 구역 · 탐지 운석 · 보호막, 2차 10단계)</summary>
        public HudStatusPanel Status => status;

        /// <summary>
        /// 하단 중앙 안내 줄의 현재 문구 (우주선 탑승 · 건조 · 호출 안내 · 파편 줍기 안내 · 조작 재개 안내, 5차 1단계: 철거 진행 라벨 · 철거 안내). 조종 중에는 비어 있다 (조종 안내는 계기 패널이 한다).
        /// 우선순위: 조작 재개 &gt; (조종 중이면 비움) &gt; 길게 누르는 중 진행 라벨 &gt; 우주선 탑승 &gt; 건조소 건조 / 호출 &gt; 파편 줍기 &gt; 철거 안내 (철거할 수 있는 건물을 바라볼 때만).
        /// </summary>
        public string PromptContent => promptText != null ? promptText.text : string.Empty;

        /// <summary>건설 메뉴 패널의 글자 (테스트용: 메뉴가 닫혀 있으면 마지막 내용)</summary>
        public string MenuContent => menuText != null ? menuText.text : string.Empty;

        /// <summary>건설 메뉴 글자를 새로 만든 횟수 (관찰용: 키가 그대로인 프레임에는 올라가지 않는다)</summary>
        public int MenuWriteCount { get; private set; }

        /// <summary>우상단 웨이브 패널의 글자 전체 (2줄: "웨이브 N  [배속 태그]" 줄바꿈 "운석 착탄까지 ..." 또는 "종료", 5차 1단계)</summary>
        public string WaveContent => waveText != null ? waveText.text : string.Empty;

        /// <summary>웨이브 패널 글자를 새로 만든 횟수 (관찰용: 키가 그대로인 프레임에는 올라가지 않는다)</summary>
        public int WaveWriteCount { get; private set; }

        /// <summary>길게 누르기 진행 막대 (십자선 아래, 5차 1단계). 테스트가 보임 · 채움 · 라벨을 읽는다</summary>
        public HudHoldBar HoldBar => holdBar;
        public HudVitalsPanel Vitals => vitals;
        public HudCompass Compass => compass;

        void Start()
        {
            gm = GameManager.Instance;
            BuildUi();
        }

        /// <summary>스크린샷 촬영 등에서 오버레이 대신 카메라에 붙여 렌더하고 싶을 때</summary>
        public void AttachToCamera(Camera cam)
        {
            if (canvas == null || cam == null) return;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 1f;
        }

        // ── 구성 ────────────────────────────────────────────────

        void BuildUi()
        {
            var go = new GameObject("HUD Canvas", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            hudScaler = go.AddComponent<HudCanvasScaler>();
            hudScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            hudScaler.referenceResolution = HudLayout.ReferenceResolution;
            hudScaler.matchWidthOrHeight = HudLayout.MatchWidthOrHeight;
            Transform root = go.transform;

            // 탐지 운석 마커 층: 화면 전체를 덮는 빈 사각형. 다른 패널보다 먼저 만들어 패널 뒤에 그려진다. 마커는 뷰포트 비율 앵커로 놓는다.
            markerRoot = UiKit.Rect(root, "DetectionMarkers", Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            markerRoot.anchorMin = Vector2.zero;
            markerRoot.anchorMax = Vector2.one;
            markerRoot.offsetMin = Vector2.zero;
            markerRoot.offsetMax = Vector2.zero;

            // 좌상단: 자원 / 전력
            RectTransform tl = UiKit.Panel(root, "TopLeft", HudLayout.TopLeft, UiKit.PanelColor);
            resourceText = UiKit.Label(tl, "Resources", 32, TextAnchor.UpperLeft, UiKit.Accent, 18, 8, 420, 44);
            powerText = UiKit.Label(tl, "Power", 22, TextAnchor.UpperLeft, UiKit.TextMain, 18, 58, 430, 60);

            // 상단 중앙: 행성 생명력
            MapConfig mapLayout=gm.Config.map;
            RectTransform tc = UiKit.Panel(root, "TopCenter", HudLayout.PlanetHealth(mapLayout), UiKit.PanelColor);
            lifePanel=tc;
            lifeText = UiKit.Label(tc, "LifeText", 24, TextAnchor.MiddleLeft, UiKit.TextMain, mapLayout.planetHealthPadding, mapLayout.planetHealthPadding, tc.rect.width, mapLayout.planetHealthTextHeight);
            RectTransform barBg = UiKit.Panel(tc, "LifeBarBg", new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, Vector2.zero, new Color(0f, 0f, 0f, 0.55f));
            lifeBarBackground=barBg;
            RectTransform fill = UiKit.Panel(barBg, "LifeBarFill", new Vector2(0, 0), new Vector2(0, 0), Vector2.zero, Vector2.zero, UiKit.Good);
            fill.anchorMin = new Vector2(0, 0);
            fill.anchorMax = new Vector2(1, 1);
            fill.offsetMin = new Vector2(2, 2);
            fill.offsetMax = new Vector2(-2, -2);
            lifeFill = fill;
            lifeFillImage = fill.GetComponent<Image>();

            // 우상단: 웨이브
            RectTransform tr = UiKit.Panel(root, "TopRight", HudLayout.TopRight, UiKit.PanelColor);
            waveText = UiKit.Label(tr, "Wave", Mathf.Clamp(gm.Config.hud.waveFontSize, 10, 40), TextAnchor.UpperRight, UiKit.TextMain, 10, 8, 404, 80);

            // 우상단 그 아래: 상태 패널 (현재 천체 · 낙하 구역 · 탐지 운석 · 보호막) - 2차 10단계
            status = new HudStatusPanel(gm, root);

            // 좌하단: 카메라 모드
            RectTransform bl = UiKit.Panel(root, "BottomLeft", HudLayout.BottomLeft, UiKit.PanelColor);
            cameraText = UiKit.Label(bl, "Camera", 22, TextAnchor.MiddleLeft, UiKit.TextMain, 16, 0, 300, 32);
            UiKit.Label(bl, "SettingsHint", 13, TextAnchor.MiddleLeft, UiKit.Dim, 16, 31, 300, 18).text = DevTools.CompiledIn ? "[I] 가방  [F10] 설정  [F7] 개발" : "[I] 가방  [F10] 설정";
            vitals = new HudVitalsPanel(gm, root);

            // 십자선 (우주선을 조종하는 동안은 숨는다)
            UiBox crossBox = HudLayout.Crosshair;
            RectTransform cross = UiKit.Rect(root, "Crosshair", crossBox.Anchor, crossBox.Pivot, crossBox.Position, crossBox.Size);
            crosshair = cross.gameObject;
            Color crossColor = new Color(0.9f, 1f, 1f, 0.85f);
            UiKit.Panel(cross, "CrossL", new Vector2(0.5f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-6, 0), new Vector2(10, 2), crossColor);
            UiKit.Panel(cross, "CrossR", new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f), new Vector2(6, 0), new Vector2(10, 2), crossColor);
            UiKit.Panel(cross, "CrossU", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0f), new Vector2(0, 6), new Vector2(2, 10), crossColor);
            UiKit.Panel(cross, "CrossD", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 1f), new Vector2(0, -6), new Vector2(2, 10), crossColor);
            shotMarker = new HudShotMarker(cross, gm.Config.shotFeedback);

            // 길게 누르기 진행 막대 (십자선 아래, 철거 X 길게 누르기 - 5차 1단계). 평소에는 꺼져 있고 라벨은 하단 안내 줄에 뜬다
            holdBar = new HudHoldBar(root);
            warnHex = UiKit.Hex(UiKit.Warn);

            // 조준한 건물 정보 (십자선 오른쪽)
            RectTransform tp = UiKit.Panel(root, "Target", HudLayout.Target(TargetPanelSize), UiKit.PanelColor);
            targetPanel = tp.gameObject;
            targetPanelRect = tp;
            targetText = UiKit.Label(tp, "TargetText", 21, TextAnchor.UpperLeft, UiKit.TextMain, 16, 10, 440, 118);
            // 9차 3단계: 우주선 건조소를 바라볼 때만 켜지는 위성 발사 안내 줄 (건조소 패널의 기존 글자 TargetText 는 그대로 두고 따로 둔다)
            satelliteHint = UiKit.Label(tp, "SatelliteHint", 19, TextAnchor.UpperLeft, UiKit.Accent, 16, 92, 440, 56);
            satelliteHint.gameObject.SetActive(false);

            // 하단 중앙: 상호작용 안내 / 알림
            UiBox promptBox = HudLayout.Prompt, toastBox = HudLayout.Toast;
            promptText = UiKit.Label(
                UiKit.Rect(root, "Prompt", promptBox.Anchor, promptBox.Pivot, promptBox.Position, promptBox.Size),
                "PromptText", 26, TextAnchor.MiddleCenter, UiKit.Accent, 0, 0, promptBox.Size.x, promptBox.Size.y);
            toastText = UiKit.Label(
                UiKit.Rect(root, "Toast", toastBox.Anchor, toastBox.Pivot, toastBox.Position, toastBox.Size),
                "ToastText", 28, TextAnchor.MiddleCenter, UiKit.Good, 0, 0, toastBox.Size.x, toastBox.Size.y);

            // 좌측 중앙: 건설 메뉴
            RectTransform mp = UiKit.Panel(root, "BuildMenu", HudLayout.BuildMenu, UiKit.PanelColor); // 도구 14개 (2차 4단계에서 3개 -> 6개, 5단계에서 7개, 6단계에서 8개, 8단계에서 9개, 9단계에서 11개, 3차 3단계에서 14개)
            menuPanel = mp.gameObject;
            menuText = UiKit.Label(mp, "MenuText", 22, TextAnchor.UpperLeft, UiKit.TextMain, 18, 14, 450, HudLayout.BuildMenu.Size.y - 24f);

            // 우주선 계기 패널 (우하단, 조종 중에만 켜진다) - 3차 2단계
            shipPanel = new HudShipPanel(gm, root);
            compass = new HudCompass(gm, root);
            gm.MapUi?.AttachToHud(canvas);
            compass.Rect.SetAsLastSibling();

            markerPanels.Add(tl); markerPanels.Add(tc); markerPanels.Add(tr); markerPanels.Add(bl);
            markerPanels.Add(cross); markerPanels.Add(tp); markerPanels.Add(mp);
            markerPanels.Add(status.Rect); markerPanels.Add(shipPanel.Rect);
            markerPanels.Add(holdBar.Rect);   // 5차 1단계: 길게 누르는 동안에만 켜진다 (꺼져 있으면 마커 회피에서 빠진다)
            markerPanels.Add(vitals.Rect);
            markerPanels.Add((RectTransform)promptText.transform.parent);
            markerPanels.Add((RectTransform)toastText.transform.parent);
            markerPanels.Add(compass.Rect);
            if (gm.MapUi != null && gm.MapUi.MapRect != null) markerPanels.Add(gm.MapUi.MapRect);

            // 게임오버
            RectTransform gop = UiKit.Panel(root, "GameOver", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(4000, 4000), new Color(0.01f, 0.02f, 0.04f, 0.82f));
            gameOverPanel = gop.gameObject;
            gameOverTitle = UiKit.Label(
                UiKit.Rect(gop, "TitleRect", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 90), new Vector2(1200, 120)),
                "Title", 84, TextAnchor.MiddleCenter, UiKit.Warn, 0, 0, 1200, 120);
            gameOverBody = UiKit.Label(
                UiKit.Rect(gop, "BodyRect", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -50), new Vector2(1200, 220)),
                "Body", 32, TextAnchor.UpperCenter, UiKit.TextMain, 0, 0, 1200, 220);
            gameOverPanel.SetActive(false);
            gm.InventoryUi?.AttachToHud(canvas);
            RegisterInventoryPanels();
            gameOverPanel.transform.SetAsLastSibling();
            RefreshPlanetLife();
            hudScaler.BindRenderMetrics(OnCanvasMetricsChanged);
            // 플레이어 스모크 시험(Tools/unity-smoke.ps1)이 읽는 한 줄: 지도 · 가방 · 게임오버 패널까지 모두 만들어졌는가.
            // 플레이어 로그 전용이다: 에디터 시험 중에는 'LogAssert.NoUnexpectedReceived' 로 예상 못 한 로그를 막아 둔 것이 있어 에디터에서는 남기지 않는다.
            if (!Application.isEditor)
                Debug.Log("[HUD] built map=" + (gm.MapUi != null && gm.MapUi.View != null ? "ok" : "off")
                    + " inventory=" + (gm.InventoryUi != null && gm.InventoryUi.HotbarRect != null ? "ok" : "off")
                    + " gameOver=" + (gameOverPanel != null ? "ok" : "off"));
        }

        // ── 갱신 ────────────────────────────────────────────────

        void Update()
        {
            RefreshNow();
        }

        /// <summary>
        /// 카메라와 무관한 화면 갱신 한 번 (Update 가 프레임마다 부른다. 테스트가 같은 프레임에 직접 불러 상태를 바로 읽을 수도 있다).
        /// 모든 줄은 보이는 값이 바뀐 때만 문자열을 새로 만든다.
        /// </summary>
        public void RefreshNow()
        {
            if (gm == null || canvas == null) return;
            if (build == null && gm.Player != null)
            {
                build = gm.Player.GetComponent<BuildController>();
                interactor = gm.Player.GetComponent<PlayerInteractor>();
                rig = gm.Player.GetComponent<PlayerCameraRig>();
                gathering = gm.Player.GetComponent<GatheringController>();
                pistol = gm.Player.GetComponent<PistolWeapon>();
            }

            // 우주선을 조종하는 동안(3차 2단계)에는 십자선 · 조준 건물 정보 · 건설 메뉴 · 상호작용 안내가 숨고 우주선 계기 패널이 켜진다
            Spaceship ship = PilotedShip();
            bool piloting = ship != null;
            bool dead = gm.PlayerHealth != null && gm.PlayerHealth.IsDead;
            bool inventoryOpen = gm.InventoryUi != null && gm.InventoryUi.IsOpen;
            bool mapOpen = gm.MapUi != null && gm.MapUi.IsOpen;
            bool hideAim = piloting || dead || inventoryOpen || mapOpen;
            if (crosshair.activeSelf == hideAim) crosshair.SetActive(!hideAim);
            shotMarker.Refresh(pistol, gm.Config.shotFeedback);

            RefreshTopBars();
            status.Refresh(ship);
            vitals.Refresh();
            RefreshTarget(hideAim);
            // 한 경로에서 우선순위를 정해 채집 중 막대를 매 프레임 숨겼다 다시 만들지 않는다.
            holdBar.Refresh(interactor, hideAim, gm.PlayerControlActive && (build == null || !build.MenuOpen) ? gathering : null);
            RefreshPrompts(piloting);
            if (inventoryLayoutOpen != inventoryOpen)
            {
                RectTransform toastPanel = (RectTransform)toastText.transform.parent;
                toastPanel.anchoredPosition = inventoryOpen ? HudLayout.InventoryToast.Position : HudLayout.Toast.Position;
                inventoryLayoutOpen = inventoryOpen;
            }
            RefreshMenu(hideAim);
            shipPanel.Refresh(ship);
            status.Rect.gameObject.SetActive(!mapOpen);
            shipPanel.Rect.gameObject.SetActive(!mapOpen && shipPanel.Shown);
            promptText.transform.parent.gameObject.SetActive(!mapOpen);
            toastText.transform.parent.gameObject.SetActive(!mapOpen);
            RefreshGameOver();
            RegisterInventoryPanels();
        }

        void RegisterInventoryPanels()
        {
            InventoryController inventory = gm.InventoryUi;
            if (inventory == null) return;
            RectTransform hotbar = inventory.HotbarRect, storage = inventory.StorageRect;
            if (!ReferenceEquals(inventoryHotbarPanel, hotbar))
            {
                if (!ReferenceEquals(inventoryHotbarPanel, null)) markerPanels.Remove(inventoryHotbarPanel);
                inventoryHotbarPanel = hotbar; if (hotbar != null) markerPanels.Add(hotbar);
            }
            if (!ReferenceEquals(inventoryStoragePanel, storage))
            {
                if (!ReferenceEquals(inventoryStoragePanel, null)) markerPanels.Remove(inventoryStoragePanel);
                inventoryStoragePanel = storage; if (storage != null) markerPanels.Add(storage);
            }
        }

        /// <summary>지금 조종 중인 우주선 (조종 중이 아니면 null)</summary>
        Spaceship PilotedShip()
        {
            SpaceshipSystem ships = gm.Ships;
            if (ships == null || !ships.IsPiloting) return null;
            Spaceship ship = ships.Ship;
            return ship != null ? ship : null;   // 파괴된 객체의 가짜 null 은 진짜 null 로 돌려준다
        }

        /// <summary>
        /// 탐지 마커는 카메라가 이번 프레임 자세로 놓인 뒤에 투영한다 (<see cref="PlayerCameraRig"/> LateUpdate 순서 0 -> 이 컴포넌트 30).
        /// </summary>
        void LateUpdate()
        {
            compass?.Refresh();
            RefreshHealthLayout();
            RefreshMarkersNow();
        }

        void RefreshHealthLayout()
        {
            if(gm==null||lifePanel==null||lifeBarBackground==null||lifeText==null) return;
            MapConfig c=gm.Config.map;
            float compassHeight=compass!=null&&compass.Rect!=null?compass.Rect.rect.height:HudLayout.CompassHeight(c);
            UiBox box=HudLayout.PlanetHealth(c);
            FitHealthRect(lifePanel,new Vector2(0,-(c.compassTop+compassHeight+c.compassHealthGap)),box.Size);
            float innerWidth = Mathf.Max(2, box.Size.x - 2 * c.planetHealthPadding - c.planetHealthRowGap);
            if (measuredLifeText != lifeText.text || measuredLifeScale != lifeText.pixelsPerUnit || !(measuredLifeWidth > 0))
            {
                measuredLifeWidth = Mathf.Ceil(lifeText.preferredWidth);
                if (measuredLifeWidth > 0)
                {
                    measuredLifeText = lifeText.text;
                    measuredLifeScale = lifeText.pixelsPerUnit;
                }
            }
            // Before the dynamic font provides metrics, reserve one em per glyph and retry next time.
            float width = measuredLifeWidth > 0 ? measuredLifeWidth : lifeText.text.Length * lifeText.fontSize;
            float textWidth = Mathf.Clamp(width, 1, innerWidth - 1);
            FitHealthRect(lifeText.rectTransform,new Vector2(c.planetHealthPadding,-(box.Size.y-c.planetHealthTextHeight)*.5f),
                new Vector2(textWidth,c.planetHealthTextHeight));
            FitHealthRect(lifeBarBackground,new Vector2(c.planetHealthPadding+textWidth+c.planetHealthRowGap,-(box.Size.y-c.planetHealthBarHeight)*.5f),
                new Vector2(innerWidth-textWidth,c.planetHealthBarHeight));
        }

        static void FitHealthRect(RectTransform rect,Vector2 position,Vector2 size)
        {
            if (rect.anchoredPosition != position) rect.anchoredPosition = position;
            if (rect.sizeDelta != size) rect.sizeDelta = size;
        }

        void OnCanvasMetricsChanged()
        {
            if (lifeText == null) return;
            // A new target can keep the same canvas-unit rect while changing native-font PPU.
            // UGUI caches measurement and visible vertices in two independent text generators.
            lifeText.cachedTextGeneratorForLayout.Invalidate();
            lifeText.cachedTextGenerator.Invalidate();
            lifeText.SetVerticesDirty();
            measuredLifeWidth = 0;
            RefreshHealthLayout();
        }

        void RefreshPlanetLife()
        {
            Planet planet = gm.Planet;
            if (planet == null || (planet.Life == lastLife && planet.MaxLife == lastMaxLife)) return;
            lastLife = planet.Life; lastMaxLife = planet.MaxLife;
            float ratio = planet.LifeRatio;
            lifeText.text = "행성 생명력  " + lastLife.ToString("0", Inv) + " / " + lastMaxLife.ToString("0", Inv)
                + "  (" + (ratio * 100f).ToString("0", Inv) + "%)";
            lifeFill.anchorMax = new Vector2(Mathf.Max(0.0001f, ratio), 1f);
            lifeFillImage.color = Color.Lerp(UiKit.Warn, UiKit.Good, ratio);
            RefreshHealthLayout();
        }

        /// <summary>탐지 마커 갱신 한 번 (LateUpdate 가 프레임마다 부른다. 테스트가 같은 프레임에 직접 불러 마커 상태나 할당을 잴 수도 있다).</summary>
        public void RefreshMarkersNow()
        {
            if (gm == null || canvas == null) return;
            bool mapOpen = gm.MapUi != null && gm.MapUi.IsOpen;
            if (markerRoot != null) markerRoot.gameObject.SetActive(!mapOpen);
            if (mapOpen) return;
            RefreshDetectionMarkers();
        }

        void OnEnable() { if (hudScaler != null) hudScaler.BindRenderMetrics(OnCanvasMetricsChanged); }
        void OnDisable() { if (hudScaler != null) hudScaler.BindRenderMetrics(null); }
        void OnDestroy()
        {
            if (hudScaler != null) hudScaler.BindRenderMetrics(null);
            compass?.Dispose();
        }

        void RefreshTopBars()
        {
            PowerNetwork net = gm.Power;
            net.Refresh();
            float prod = net.TotalProduction;
            float cons = net.TotalConsumption;
            int gridCount = net.Grids.Count;
            int wood = gm.Wallet.Wood, ore = gm.Wallet.Ore;
            DevToolState dev = gm.Dev;
            int devFlags = dev != null && dev.Available
                ? (dev.FlightEnabled ? 1 : 0) | (dev.InfiniteResourcesEnabled ? 2 : 0) : 0;

            if (wood != lastWood || ore != lastOre)
            {
                lastWood = wood;
                lastOre = ore;
                resourceText.text = "나무 <b>" + wood + "</b>  광석 <b>" + ore + "</b>";
            }

            if (prod != lastProduction || cons != lastConsumption || gridCount != lastGridCount || devFlags != lastDevToolFlags)
            {
                lastProduction = prod;
                lastConsumption = cons;
                lastGridCount = gridCount;
                lastDevToolFlags = devFlags;
                devToolStatus = HudText.DevToolStatus((devFlags & 1) != 0, (devFlags & 2) != 0);
                bool shortage = cons > prod + 1e-4f;
                powerText.text = "전력  생산 " + F(prod) + " / 소비 " + F(cons)
                    + (shortage ? "  <color=#" + UiKit.Hex(UiKit.Warn) + ">부족</color>" : "")
                    + "\n전력망 " + gridCount + "개" + (devToolStatus.Length > 0 ? " · " + devToolStatus : string.Empty);
                PowerWriteCount++;
            }

            RefreshPlanetLife();

            RefreshWavePanel();

            // 조종 중에는 카메라를 우주선 시스템이 맡는다: V 로 바뀌는 조종석(1인칭) / 추적(3인칭) 시점을 보여 준다
            SpaceshipSystem ships = gm.Ships;
            int mode = ships != null && ships.IsPiloting
                ? (ships.CockpitView ? (int)CameraMode.FirstPerson : (int)CameraMode.ThirdPerson)
                : (rig == null ? (int)CameraMode.FirstPerson : (int)rig.Mode);
            if (mode != lastCameraMode)
            {
                lastCameraMode = mode;
                cameraText.text = mode == (int)CameraMode.FirstPerson
                    ? "카메라  <b>1인칭</b>   [V] 전환"
                    : "카메라  <b>3인칭</b>   [V] 전환";
            }
        }

        /// <summary>
        /// 우상단 웨이브 패널 (5차 1단계). 1줄 "웨이브 N" + 시간 배속 태그, 2줄 "운석 착탄까지 N초" (게임오버면 "종료").
        /// 배속 태그: <c>gm.Sim.Multiplier</c> 가 1 이 아닐 때만 굵게 <c>x16</c>. 구동이 <c>maxStepsPerFrame</c> 에 잘려 <c>EffectiveMultiplier</c> 가 선택한 배율보다 5% 넘게 낮으면 <c>x16 (실제 x9.8)</c>.
        /// 착탄 줄: 떨어지는 운석 중 가장 먼저 닿을 것과 생성 대기 중인 운석 중 가장 먼저 닿을 것의 최솟값이 정확한 시간이고(탐지되지 않은 먼 운석도 센다), 둘 다 없으면 다음 웨이브 첫 운석의 예상('약'), 그것도 없으면 '-'.
        /// 10초 미만은 소수 첫째 자리까지, 이상은 정수 초 - 규칙은 <see cref="ImpactEta"/>. 글자를 정하는 정수가 하나라도 바뀔 때만 문자열을 새로 만든다 (정수 초라 1초에 한 번, 10초 미만에서만 0.1초에 한 번).
        /// </summary>
        void RefreshWavePanel()
        {
            WaveManager waves = gm.Waves;
            int waveNumber = waves.WaveNumber;
            bool over = gm.State == GameState.GameOver;

            SimulationLoop sim = gm.Sim;
            int multiplier = sim != null ? sim.Multiplier : 1;
            int effectiveTenths = 0;
            if (multiplier != 1)
            {
                float effective = sim.EffectiveMultiplier;
                if (effective < multiplier * EffectiveShownBelow) effectiveTenths = Mathf.Max(1, HudText.Tenths(effective));   // 탑승 중에도 같은 구동 배속을 표시한다. NaN · 무한대는 비교가 거짓이다.
            }

            EtaKind eta = EtaKind.None;
            int etaValue = 0;
            bool etaTenths = false;
            if (!over)
            {
                eta = ImpactEta.Compute(ImpactEta.LiveMin(Meteor.Active), waves.EarliestPendingImpactSeconds, waves.NextWaveImpactEstimateSeconds, out float etaSeconds);
                if (eta != EtaKind.None) etaValue = ImpactEta.DisplayValue(etaSeconds, out etaTenths);
            }
            int invasionCount = gm.Detection != null && !over ? gm.Detection.CopySoonestShips(waveShips, int.MaxValue) : 0;
            int invasionSeconds = invasionCount > 0 ? Mathf.Max(0, Mathf.CeilToInt(waveShips[0].SecondsToImpact)) : -1;

            if (waveNumber == lastWaveNumber && over == lastWaveOver && multiplier == lastWaveMultiplier && effectiveTenths == lastWaveEffectiveTenths
                && (int)eta == lastWaveEta && etaValue == lastWaveEtaValue && etaTenths == lastWaveEtaTenths
                && invasionSeconds == lastInvasionSeconds && invasionCount == lastInvasionCount) return;

            lastWaveNumber = waveNumber;
            lastWaveOver = over;
            lastWaveMultiplier = multiplier;
            lastWaveEffectiveTenths = effectiveTenths;
            lastWaveEta = (int)eta;
            lastWaveEtaValue = etaValue;
            lastWaveEtaTenths = etaTenths;
            lastInvasionSeconds = invasionSeconds; lastInvasionCount = invasionCount;
            waveText.text = HudText.WavePanel(waveNumber, multiplier, effectiveTenths, warnHex, over, eta, etaValue, etaTenths, invasionSeconds, invasionCount);
            WaveWriteCount++;
        }

        void RefreshTarget(bool piloting)
        {
            Building b = interactor != null && !piloting ? interactor.AimedBuilding : null; // 조종 중에는 조준 건물 정보를 가린다 (십자선도 숨는다)
            if (targetPanel.activeSelf != (b != null)) targetPanel.SetActive(b != null);
            if (b == null) return;
            RefreshSatelliteHint(b);

            PowerGrid g = b.Grid;
            if (!legacyTargetRefresh)
            {
                if (targetKeyBuilding != b) targetKey.Invalidate();
                targetKey.Begin();
                CaptureTargetKey(b, g);
                if (!targetKey.Changed()) return;
            }
            targetKeyBuilding = b;
            TargetRebuildCount++;
            bool defense = b is NukeSilo || b is Turret || b is MissileLauncher || b is Laser || b is ShieldGenerator || b is Radar || b is Pylon || b is RelayNode; // 줄이 많고 긴 시설 패널 (레이더 · 송전탑 · 송수신기 포함, 전선 줄까지 최대 6줄)
            targetPanelRect.sizeDelta = defense ? TurretPanelSize : TargetPanelSize;
            targetText.rectTransform.sizeDelta = defense ? new Vector2(508, 168) : new Vector2(440, 118);
            string grid = g != null ? "전력망  생산 " + F(g.Production) + " / 소비 " + F(g.Consumption) : "전력망 없음";
            string wires = WireUsageLine(b);   // 3차 3단계: 모든 건물에 '전선 연결 n/m' 줄 (전선만 센다). 정수 둘이 그대로이면 같은 문자열
            string title = "<b>" + b.DisplayName + "</b>";
            string hp = HudText.HealthSuffix(Mathf.CeilToInt(b.HitPoints), Mathf.CeilToInt(b.MaxHitPoints));

            var extractor = b as Extractor;
            if (extractor != null)
            {
                targetText.text = title + "  /  최대 Lv." + extractor.MaxLevel + hp
                    + "\n" + ExtractorOutputText(extractor.OnAsteroid, extractor.Production, extractor.BaseOutput, gm.Planet.LifeRatio, extractor.AsteroidMultiplier)
                    + "\n" + grid
                    + "\n" + wires
                    + "\n" + ExtractorUpgradeLine(extractor.IsMaxLevel, extractor.NextUpgradeCost);
                return;
            }

            var turret = b as Turret;
            if (turret != null)
            {
                targetText.text = title + hp
                    + "\n소비  " + F(turret.Consumption) + "   효율  " + (turret.Efficiency * 100f).ToString("0", Inv) + "%"
                    + "\n" + grid
                    + "\n" + wires
                    + "\n" + TurretTargetModeText(turret.TargetMode)
                    + "\n표적  " + CombatTargetText(turret.CurrentTarget);
                return;
            }

            if (b is NukeSilo nuke)
            {
                float efficiency = nuke.PowerSatisfaction;
                string remaining = efficiency > 0 ? (nuke.ReloadRemaining / efficiency).ToString("0.0", Inv) + "초" : "정지";
                targetText.text = "<size=18>" + title + hp + "</size>"
                    + "\n소비  " + F(nuke.Consumption) + "   효율  " + (efficiency * 100f).ToString("0", Inv) + "%"
                    + "\n" + grid + "\n" + wires
                    + "\n상태  " + NukeStateText(nuke.State) + " / 재장전 " + remaining
                    + "\n[M] 지도에서 핵 목표 지정  ·  탄두 " + gm.Config.nuke.warheadCost + " 광석";
                return;
            }

            var missile = b as MissileLauncher;
            if (missile != null)
            {
                // 9차 5단계: 발사관 수는 소비 줄 끝에(재장전 줄은 이미 길다), 쏘지 않는 이유는 표적 대신 표적 줄에 보인다 (패널은 여전히 6줄)
                string reason = FireBlockText(ShownFireBlock(missile));
                targetText.text = title + hp
                    + "\n소비  " + F(missile.Consumption) + "   효율  " + (missile.Efficiency * 100f).ToString("0", Inv) + "%   발사관 " + missile.LoadedTubes + "/" + missile.TubeCount
                    + "\n" + grid
                    + "\n" + wires
                    + "\n" + MissileReloadText(missile.ReloadRemaining, missile.Efficiency)
                    + "\n<size=18>" + TurretTargetModeText(missile.TargetMode) + " · " + (reason.Length > 0 ? reason : "표적 " + CombatTargetText(missile.CurrentTarget)) + "</size>";
                return;
            }

            var laser = b as Laser;
            if (laser != null)
            {
                targetText.text = title + hp
                    + "\n소비  " + F(laser.Consumption) + "   효율  " + (laser.Efficiency * 100f).ToString("0", Inv) + "%"
                    + "\n" + grid
                    + "\n" + wires
                    + "\n" + LaserBeamText(laser.IsEngaging, laser.BeamActive, gm.Config.laser.damagePerSecond, laser.Efficiency)
                    + "\n<size=18>" + TurretTargetModeText(laser.TargetMode) + " · 표적 " + CombatTargetText(laser.CurrentTarget) + "</size>";
                return;
            }

            var shield = b as ShieldGenerator;
            if (shield != null)
            {
                ShieldConfig sc = gm.Config.shield;
                targetText.text = title + hp
                    + "\n소비  " + F(sc.energyConsumption) + "   효율  " + (shield.Efficiency * 100f).ToString("0", Inv) + "%"
                    + "\n" + grid
                    + "\n" + wires
                    + "\n" + ShieldHealthText(shield.Health, shield.MaxHealth, shield.IsOffline, shield.RestartRemaining, shield.Efficiency)
                    + "\n" + ShieldStateText(shield.State, Mathf.Max(0f, sc.regenDelaySeconds - shield.SecondsSinceLastHit), sc.regenPerSecond * shield.Efficiency);
                return;
            }

            var radar = b as Radar;
            if (radar != null)
            {
                float here = (float)DetectionAltitudeAtRadar(radar);
                targetText.text = title + hp
                    + "\n소비  " + F(radar.Consumption) + "   효율  " + (radar.Efficiency * 100f).ToString("0", Inv) + "%"
                    + "\n" + grid
                    + "\n" + wires
                    + "\n" + RadarZoneText(radar.ZoneRadius, radar.CurrentContribution)
                    + "\n" + RadarAltitudeText(here, gm.Config.detection.maxAltitude);
                return;
            }

            var pylon = b as Pylon;
            if (pylon != null)
            {
                pylon.CountLinks(out int linkedBuildings, out int linkedPylons);
                targetText.text = "<size=17>" + title + "  /  중계 전용 (발전 · 소비 없음)" + hp + "</size>"
                    + "\n" + PylonLinkText(pylon.Radius, linkedBuildings, linkedPylons)
                    + "\n" + wires
                    + "\n" + grid
                    + "\n" + PylonGridText(g != null ? g.Satisfaction : 0f, g != null ? g.NodeIds.Count : 0);
                return;
            }
            var relay = b as RelayNode;
            if (relay != null)
            {
                RelayNode partner = relay.Partner;
                targetText.text = "<size=17>" + title + "  /  중계 전용 (발전 · 소비 없음)" + hp + "</size>"
                    + "\n" + RelayPartnerText(partner != null ? partner.DisplayName : null, partner != null && partner.Body != null ? partner.Body.DisplayName : null,
                        relay.PartnerDistance, gm.Config.transmission.maxDistance)
                    + "\n" + RelayStateText(relay.State)
                    + "\n" + wires
                    + "\n" + grid
                    + "\n" + PylonGridText(g != null ? g.Satisfaction : 0f, g != null ? g.NodeIds.Count : 0);
                return;
            }
            var pole = b as WirePole;
            if (pole != null)
            {
                // 전선 기둥 Mk1~Mk3 (3차 3단계): 이름에 등급이 들어 있다. 연결 수 한도가 등급마다 다르다 (4 / 7 / 10)
                targetText.text = title + "  /  중계 전용" + hp
                    + "\n" + wires
                    + "\n" + grid
                    + "\n" + PylonGridText(g != null ? g.Satisfaction : 0f, g != null ? g.NodeIds.Count : 0);
                return;
            }
            var launchPad = b as LaunchPad;
            if (launchPad != null)
            {
                targetText.text = "<size=18>" + title + "  /  소비전력 없음" + hp + "</size>" + "\n" + wires;
                return;
            }
            targetText.text = title + hp + "\n" + grid + "\n" + wires;
        }

        /// <summary>건조소 조준 패널의 위성 발사 안내 글자 (보이지 않으면 빈 문자열)</summary>
        public string SatelliteHintContent => satelliteHint != null && satelliteHint.gameObject.activeInHierarchy ? satelliteHint.text : string.Empty;

        /// <summary>
        /// 위성 발사 안내 (9차 3단계, 순수 함수): 최대 전에는 "[G] 위성 발사 (n/3)  비용 ..." (자원이 모자라면 비용이 경고색), 최대면 "위성 3/3기 발사됨 (최대)".
        /// </summary>
        public static string SatelliteHintText(int count, int max, ResourceCost cost, bool affordable, string warningHex)
        {
            if (count >= max) return "위성 " + count + "/" + max + "기 발사됨 (최대)";
            string price = affordable ? cost.ToString() : "<color=#" + warningHex + ">" + cost + "</color>";
            return "[G] 위성 발사 (" + count + "/" + max + ")  비용 " + price;
        }

        /// <summary>건조소를 바라볼 때만 안내 줄을 켠다. 개수 · 한도 · 비용 · 살 수 있는지가 바뀔 때만 글자를 다시 만든다.</summary>
        void RefreshSatelliteHint(Building b)
        {
            SatelliteSystem satellites = gm.Satellites;
            bool show = b is LaunchPad && !b.IsDestroyed && satellites != null && satellites.MaxCount > 0;
            if (satelliteHint.gameObject.activeSelf != show) satelliteHint.gameObject.SetActive(show);
            if (!show) return;
            int count = satellites.Count, max = satellites.MaxCount, affordable = gm.Wallet.CanAfford(satellites.LaunchCost) ? 1 : 0;
            ResourceCost cost = satellites.LaunchCost;
            if (count == satelliteHintCount && max == satelliteHintMax && affordable == satelliteHintAffordable && cost == satelliteHintCost) return;
            satelliteHintCount = count; satelliteHintMax = max; satelliteHintAffordable = affordable; satelliteHintCost = cost;
            satelliteHint.text = SatelliteHintText(count, max, cost, affordable == 1, warnHex);
        }

        // 표시하지 않는 값은 키에 넣지 않는다. 이름이 문자열을 생성하는 추출기(DisplayName)도 여기서는 종류 · 레벨만 읽는다.
        public static string NukeStateText(NukeState state) => state == NukeState.Warning ? "경보" : state == NukeState.Launching ? "발사" : state == NukeState.Reloading ? "재장전" : "대기";

        void CaptureTargetKey(Building b, PowerGrid grid)
        {
            targetKey.Add((int)b.Kind);
            targetKey.Add(Mathf.CeilToInt(b.HitPoints));
            targetKey.Add(Mathf.CeilToInt(b.MaxHitPoints));
            targetKey.Add(gm.Power.WireCountOf(b));
            targetKey.Add(b.WireCapacity);
            if (b is LaunchPad) return; // 건조소 패널에는 전력망 줄이 없다.
            targetKey.Add(grid != null);
            if (grid != null)
            {
                targetKey.Add(grid.Production);
                targetKey.Add(grid.Consumption);
            }

            if (b is Extractor extractor)
            {
                targetKey.Add(extractor.Tier);
                targetKey.Add(extractor.Level);
                targetKey.Add(extractor.MaxLevel);
                targetKey.Add(extractor.OnAsteroid);
                targetKey.Add(extractor.Production);
                targetKey.Add(extractor.BaseOutput);
                if (extractor.OnAsteroid) targetKey.Add(extractor.AsteroidMultiplier);
                else targetKey.Add(gm.Planet.LifeRatio * 100f, "0");
                targetKey.Add(extractor.IsMaxLevel);
                if (!extractor.IsMaxLevel)
                {
                    ResourceCost cost = extractor.NextUpgradeCost;
                    targetKey.Add(cost.Wood);
                    targetKey.Add(cost.Ore);
                }
                return;
            }

            float efficiency = grid != null ? grid.Satisfaction : 0f;
            if (b is Radar) efficiency = DetectionMath.Efficiency(b.Consumption, efficiency);
            if (b is NukeSilo || b is Turret || b is MissileLauncher || b is Laser || b is ShieldGenerator || b is Radar)
            {
                targetKey.Add(b.Consumption);
                targetKey.Add(efficiency * 100f, "0");
            }
            if (b is Turret turret)
            {
                targetKey.Add((int)turret.TargetMode);
                targetKey.Add(CombatTargetKey(turret.CurrentTarget));
            }
            else if (b is NukeSilo nuke)
            {
                targetKey.Add((int)nuke.State);
                targetKey.Add(efficiency <= 0);
                if (efficiency > 0) targetKey.Add(nuke.ReloadRemaining / efficiency, "0.0");
                targetKey.Add(gm.Config.nuke.warheadCost);
            }
            else if (b is MissileLauncher missile)
            {
                targetKey.Add((int)missile.TargetMode);
                targetKey.Add(CombatTargetKey(missile.CurrentTarget));
                targetKey.Add(missile.LoadedTubes);
                targetKey.Add(missile.TubeCount);
                FireBlock shownBlock = ShownFireBlock(missile);
                targetKey.Add(FireBlockText(shownBlock).Length > 0 ? (int)shownBlock : 0);   // 화면에 보이지 않는 이유(재장전 · 표적 없음 · 쏘는 중)의 변화는 키를 바꾸지 않는다
                float remaining = missile.ReloadRemaining;
                int state = remaining <= 0f ? 0 : efficiency <= 0f ? 1 : 2;
                targetKey.Add(state);
                if (state == 1) targetKey.Add(remaining);
                else if (state == 2) targetKey.Add(remaining / efficiency, "0.0");
            }
            else if (b is Laser laser)
            {
                targetKey.Add((int)laser.TargetMode);
                targetKey.Add(CombatTargetKey(laser.CurrentTarget));
                targetKey.Add(laser.IsEngaging);
                if (laser.IsEngaging)
                {
                    targetKey.Add(laser.BeamActive);
                    if (laser.BeamActive) targetKey.Add(gm.Config.laser.damagePerSecond * efficiency);
                    else targetKey.Add(efficiency <= 0f); // 표시0%여도 양의 전력 예약과 완전 무전력은 다른 문구.
                }
            }
            else if (b is ShieldGenerator shield)
            {
                targetKey.Add(shield.IsOffline);
                if (shield.IsOffline)
                {
                    targetKey.Add(efficiency <= 0f);
                    targetKey.Add(efficiency > 0f && efficiency < 1f);
                    float seconds = efficiency > 0f ? shield.RestartRemaining / efficiency : shield.RestartRemaining;
                    targetKey.Add(Mathf.Max(0, Mathf.CeilToInt(seconds - 1e-4f)));
                }
                else
                {
                    targetKey.Add(shield.Health, "0");
                    targetKey.Add(shield.MaxHealth, "0");
                    targetKey.Add((shield.MaxHealth > 0f ? shield.Health / shield.MaxHealth : 0f) * 100f, "0");
                }
                ShieldState state = shield.State;
                targetKey.Add((int)state);
                if (state == ShieldState.Holding) targetKey.Add(Mathf.Max(0f, gm.Config.shield.regenDelaySeconds - shield.SecondsSinceLastHit), "0.0");
                else if (state == ShieldState.Regenerating) targetKey.Add(gm.Config.shield.regenPerSecond * efficiency);
            }
            else if (b is Radar radar)
            {
                targetKey.Add(radar.ZoneRadius);
                targetKey.Add(radar.CurrentContribution);
                targetKey.Add((float)DetectionAltitudeAtRadar(radar));
                targetKey.Add(gm.Config.detection.maxAltitude);
            }
            else if (b is Pylon pylon)
            {
                pylon.CountLinks(out int buildings, out int pylons);
                targetKey.Add(pylon.Radius);
                targetKey.Add(buildings);
                targetKey.Add(pylons);
                CaptureRelayGridKey(grid);
            }
            else if (b is RelayNode relay)
            {
                RelayNode partner = relay.Partner;
                targetKey.Add(partner != null);
                if (partner != null)
                {
                    targetKey.Add((int)partner.Kind); // 송신기/수신기 이름은 종류별 고정 문자열.
                    targetKey.Add(partner.Body != null ? partner.Body.DisplayName : null); // 천체 이름은 저장된 문자열.
                    targetKey.Add(relay.PartnerDistance, "0");
                    targetKey.Add(gm.Config.transmission.maxDistance);
                }
                targetKey.Add((int)relay.State);
                CaptureRelayGridKey(grid);
            }
            else if (b is WirePole) CaptureRelayGridKey(grid);
        }

        void CaptureRelayGridKey(PowerGrid grid)
        {
            targetKey.Add(Mathf.Clamp01(grid != null ? grid.Satisfaction : 0f) * 100f, "0");
            targetKey.Add(grid != null ? grid.NodeIds.Count : 0);
        }

        /// <summary>
        /// 조준 건물의 '전선 연결 n/m' 줄 (3차 3단계): n = 이어진 전선 수 (<see cref="PowerNetwork.WireCountOf"/>, 송전탑의 근접 자동 연결과 송수신기 짝은 세지 않는다), m = 이을 수 있는 수 (<see cref="Building.WireCapacity"/>).
        /// 두 정수가 지난번과 같으면 같은 문자열을 돌려준다 (대조군의 기존 문자열 생성 경로에서도 이 줄은 캐시를 쓴다).
        /// </summary>
        string WireUsageLine(Building b)
        {
            int used = gm.Power.WireCountOf(b);
            int capacity = b.WireCapacity;
            if (used != wireUsedKey || capacity != wireCapacityKey)
            {
                wireUsedKey = used;
                wireCapacityKey = capacity;
                wireUsageText = HudText.WireUsage(used, capacity);
            }
            return wireUsageText;
        }

        /// <summary>레이더 위치(담당 구역 중심)의 지금 탐지 고도 (m)</summary>
        double DetectionAltitudeAtRadar(Radar radar)
        {
            if (gm.Detection != null && radar.TryGetPlanetDirection(gm.Planet, out Vector3 direction))
            {
                return gm.Detection.DetectionAltitudeAt(direction);
            }
            return gm.Config.detection.baseAltitude;
        }

        // ── 탐지 / 레이더 문구 (2차 5단계, 순수 함수) ───────────────────

        /// <summary>레이더 정보 패널의 담당 반경 · 기여 줄. 예: "담당 반경  1500m   기여  +1000m"</summary>
        public static string RadarZoneText(float zoneRadius, float contribution)
        {
            return "담당 반경  " + F(zoneRadius) + "m   기여  +" + F(contribution) + "m";
        }

        /// <summary>레이더 정보 패널의 탐지 고도 줄 (이 레이더 위치의 지금 탐지 고도와 최대). 예: "탐지 고도  1500m  (최대 7500m)"</summary>
        public static string RadarAltitudeText(float detectionAltitudeHere, float maxAltitude)
        {
            return "탐지 고도  " + F(detectionAltitudeHere) + "m  (최대 " + F(maxAltitude) + "m)";
        }

        // ── 소행성 추출기 / 송신기 · 수신기 문구 (2차 9단계, 순수 함수) ──────────

        /// <summary>
        /// 추출기 정보 패널의 출력 줄. 행성 위: "출력  8.5  (기본 10 × 생명력 85%)", 소행성 위: "출력  5  (기본 10 × 소행성 ×0.5)" (행성 생명력과 무관하다는 뜻).
        /// </summary>
        public static string ExtractorOutputText(bool onAsteroid, float production, float baseOutput, float lifeRatio, float asteroidMultiplier)
        {
            if (onAsteroid) return "출력  " + F(production) + "  (기본 " + F(baseOutput) + " × 소행성 ×" + F(asteroidMultiplier) + ")";
            return "출력  " + F(production) + "  (기본 " + F(baseOutput) + " × 생명력 " + (lifeRatio * 100f).ToString("0", Inv) + "%)";
        }

        /// <summary>
        /// 송신기/수신기 정보 패널의 짝 줄: 짝 이름 · 종류와 안테나 사이 거리(m). 예: "짝  수신기 · 소행성 L1   거리 8421m (최대 9000m)". 짝이 없으면 "짝  없음".
        /// </summary>
        public static string RelayPartnerText(string partnerName, string partnerBodyName, double distanceMeters, float maxDistance)
        {
            if (string.IsNullOrEmpty(partnerName)) return "짝  없음";
            string where = string.IsNullOrEmpty(partnerBodyName) ? string.Empty : " · " + partnerBodyName;
            return "짝  " + partnerName + where + "   거리 " + distanceMeters.ToString("0", Inv) + "m (최대 " + F(maxDistance) + "m)";
        }

        /// <summary>송신기/수신기 정보 패널의 상태 줄: 연결됨 / 끊김: 거리 초과 / 끊김: 행성에 가림 / 짝 없음. 예: "상태  연결됨"</summary>
        public static string RelayStateText(TransmissionState state)
        {
            return "상태  " + TransmissionMath.Label(state);
        }

        // ── 송전탑 문구 (2차 6단계, 순수 함수) ───────────────────────

        /// <summary>송전탑 정보 패널의 연결 줄: 연결 반경과 근접 연결로 이어진 건물 수 · 송전탑 수. 예: "반경 60m   연결 건물 5개 · 송전탑 1개"</summary>
        public static string PylonLinkText(float radius, int linkedBuildings, int linkedPylons)
        {
            return "반경 " + F(radius) + "m   연결 건물 " + linkedBuildings.ToString(Inv) + "개 · 송전탑 " + linkedPylons.ToString(Inv) + "개";
        }

        /// <summary>송전탑 정보 패널의 전력망 줄: 속한 전력망의 충족률과 노드(시설) 수. 예: "충족률 100%   망 안의 시설 6개"</summary>
        public static string PylonGridText(float satisfaction, int gridNodeCount)
        {
            return "충족률 " + (Mathf.Clamp01(satisfaction) * 100f).ToString("0", Inv) + "%   망 안의 시설 " + gridNodeCount.ToString(Inv) + "개";
        }

        /// <summary>탐지된 운석 마커의 라벨: 지표 위 고도와 지표에 닿기까지 남은 시간. 예: "3200m · 71초" (낙하 속도 0 이라 닿지 않으면 "3200m · -")</summary>
        public static string DetectedMeteorLabel(float altitudeMeters, float secondsToImpact)
        {
            string seconds = float.IsInfinity(secondsToImpact) || float.IsNaN(secondsToImpact)
                ? "-"
                : Mathf.Max(0, Mathf.RoundToInt(secondsToImpact)).ToString(Inv) + "초";
            return Mathf.Max(0, Mathf.RoundToInt(altitudeMeters)).ToString(Inv) + "m · " + seconds;
        }

        internal static int MeteorWarningSeconds(Meteor meteor)
        {
            float seconds = meteor.SecondsToImpact;
            return float.IsInfinity(seconds) || float.IsNaN(seconds) ? -1 : Mathf.CeilToInt(seconds);
        }

        internal static int MeteorWarningDistance(Meteor meteor, DVec3 observer)
            => Mathf.RoundToInt((float)(DVec3.From(meteor.TargetPosition) - observer).Length);

        internal static string MeteorWarningLabel(int meters, int seconds)
            => "운석 " + DetectedMeteorLabel(meters, seconds < 0 ? float.PositiveInfinity : seconds);

        // ── 탐지된 운석 마커 ────────────────────────────────────

        MeteorMarker AcquireMarker(int index)
            => AcquireMarker(meteorMarkers, index, false);

        MeteorMarker AcquireMarker(List<MeteorMarker> items, int index, bool ship)
        {
            while (items.Count <= index)
            {
                int n = items.Count;
                Color color = ship ? ShipMarkerColor : MarkerColor;
                RectTransform r = UiKit.Rect(markerRoot, (ship ? "InvasionMarker" : "MeteorMarker") + n, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(MarkerRootSize, MarkerRootSize));
                RectTransform leader = UiKit.Panel(r, "Leader", new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero, color);
                leader.gameObject.SetActive(false);
                RectTransform diamond = UiKit.Panel(r, "Diamond", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(MarkerDiamondSize, MarkerDiamondSize), color);
                diamond.localRotation = Quaternion.Euler(0f, 0f, 45f);
                Text label = UiKit.Label(r, "Label", 19, TextAnchor.MiddleLeft, color, MarkerLabelX, MarkerLabelY, MarkerLabelWidth, MarkerLabelHeight);
                var outline = label.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
                outline.effectDistance = new Vector2(MarkerOutline, -MarkerOutline);
                Text arrow = ship ? null : UiKit.Label(r, "EdgeArrow", 20, TextAnchor.MiddleCenter, MeteorWarningColor, 0, 0, 20, 20);
                if (arrow != null)
                {
                    arrow.text = "▲";
                    arrow.rectTransform.anchorMin = arrow.rectTransform.anchorMax = arrow.rectTransform.pivot = Vector2.one * .5f;
                    arrow.rectTransform.anchoredPosition = Vector2.zero;
                    arrow.enabled = false;
                }
                r.gameObject.SetActive(false);
                items.Add(new MeteorMarker { Root = r, Leader = leader, Label = label, Diamond = diamond.GetComponent<Image>(),
                    LeaderImage = leader.GetComponent<Image>(), EdgeArrow = arrow });
            }
            return items[index];
        }

        /// <summary>
        /// 탐지된 운석마다 마커를 놓는다. HUD 패널에 가리면 패널 밖으로 옮기고 실제 투영점까지 연결선을 그린다.
        /// 일반 탐지는 화면 안에만, 전원이 공급된 레이더 경보는 화면 밖에서도 가장자리 화살표로 보인다.
        /// 기존 탐지 마커의 착탄 순서를 유지하고 상한 밖의 레이더 경보를 추가한다.
        /// </summary>
        void RefreshDetectionMarkers()
        {
            int tracked = 0, visible = 0;
            radarMarkerRects.Clear();
            DetectionSystem detection = gm.Detection;
            Camera cam = gm.MainCamera;
            if (detection != null && markerRoot != null)
            {
                detection.CopySoonest(markerScratch, gm.Config.detection.hudMarkerMax);
                detection.CopyRadarWarnings(radarWarningScratch);
                for (int i = 0; i < radarWarningScratch.Count; i++)
                {
                    Meteor meteor = radarWarningScratch[i];
                    if (!markerScratch.Contains(meteor)) markerScratch.Add(meteor);
                }
                RectTransform canvasRoot = (RectTransform)canvas.transform;
                Vector2 canvasSize = canvasRoot.rect.size;
                DVec3 observerPosition = default;
                if (radarWarningScratch.Count > 0)
                    observerPosition = gm.TryGetMapObserver(out MapObserver observer) ? observer.Position
                        : cam != null ? DVec3.From(cam.transform.position) : default;
                if (markerScratch.Count > 0) ReadMarkerPanels(canvasRoot);
                for (int i = 0; i < markerScratch.Count; i++)
                {
                    Meteor m = markerScratch[i];
                    if (!m.IsPresent || !m.IsDetected) continue;
                    MeteorMarker marker = AcquireMarker(tracked);
                    bool radarWarning = detection.IsRadarWarning(m);
                    if (marker.RadarWarning != radarWarning)
                    {
                        marker.RadarWarning = radarWarning;
                        marker.LastAltitude = marker.LastSeconds = int.MinValue;
                        marker.Label.color = marker.Diamond.color = marker.LeaderImage.color = radarWarning ? MeteorWarningColor : MarkerColor;
                    }
                    marker.Meteor = m;
                    tracked++;

                    bool shown = false;
                    if (cam != null)
                    {
                        Vector3 vp = cam.WorldToViewportPoint(m.TargetPosition);
                        bool onScreen = vp.z > 0f && vp.x >= 0f && vp.x <= 1f && vp.y >= 0f && vp.y <= 1f;
                        shown = onScreen || radarWarning;
                        if (shown)
                        {
                            marker.ProjectedViewport = new Vector2(vp.x, vp.y);
                            Vector2 point = marker.ProjectedViewport;
                            bool arrow = !onScreen && radarWarning;
                            marker.EdgeArrow.enabled = radarWarning;
                            marker.Diamond.enabled = !radarWarning;
                            if (radarWarning) marker.EdgeArrow.text = arrow ? "▲" : "▼";
                            if (arrow)
                            {
                                Vector2 direction = point - Vector2.one * .5f;
                                if (vp.z <= 0f) direction = -direction;
                                if (!CompassMath.Finite(direction.x) || !CompassMath.Finite(direction.y) || direction.sqrMagnitude < 1e-10f)
                                    direction = Vector2.down;
                                point = Vector2.one * .5f + direction * (.5f / Mathf.Max(Mathf.Abs(direction.x), Mathf.Abs(direction.y)));
                                marker.EdgeArrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f,
                                    Mathf.Atan2(direction.y * canvasSize.y, direction.x * canvasSize.x) * Mathf.Rad2Deg - 90f);
                            }
                            else if (radarWarning) marker.EdgeArrow.rectTransform.localRotation = Quaternion.identity;
                            Vector2 source = new Vector2(point.x * canvasSize.x, (1f - point.y) * canvasSize.y);
                            Rect localBounds = radarWarning ? ArrowLocalBounds : MarkerLocalBounds;
                            float padding = gm.Config.hud.markerAvoidancePadding;
                            Vector2 displayed = markerLayout.Place(source, localBounds, canvasSize, markerPanelRects, padding);
                            if (radarWarning) displayed = SeparateRadarMarkers(displayed, localBounds, canvasSize, padding);
                            marker.DisplayBounds = HudMarkerLayout.BoundsAt(displayed, localBounds);
                            if (radarWarning) radarMarkerRects.Add(marker.DisplayBounds);
                            marker.Root.anchorMin = marker.Root.anchorMax = new Vector2(displayed.x / canvasSize.x, 1f - displayed.y / canvasSize.y);
                            marker.Root.anchoredPosition = Vector2.zero;
                            Vector2 delta = new Vector2(source.x - displayed.x, displayed.y - source.y);
                            bool leaderShown = !arrow && delta.sqrMagnitude > 0.000001f && gm.Config.hud.markerLeaderWidth > 0f;
                            if (marker.Leader.gameObject.activeSelf != leaderShown) marker.Leader.gameObject.SetActive(leaderShown);
                            if (leaderShown)
                            {
                                marker.Leader.sizeDelta = new Vector2(delta.magnitude, gm.Config.hud.markerLeaderWidth);
                                marker.Leader.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
                            }
                            float altitude = (float)m.AltitudeMeters;
                            float seconds = m.SecondsToImpact;
                            int a = radarWarning ? MeteorWarningDistance(m, observerPosition) : Mathf.RoundToInt(altitude);
                            int s = radarWarning ? MeteorWarningSeconds(m)
                                : float.IsInfinity(seconds) || float.IsNaN(seconds) ? -1 : Mathf.RoundToInt(seconds);
                            if (a != marker.LastAltitude || s != marker.LastSeconds)
                            {
                                marker.LastAltitude = a;
                                marker.LastSeconds = s;
                                marker.Label.text = radarWarning ? MeteorWarningLabel(a, s) : DetectedMeteorLabel(altitude, seconds);
                            }
                        }
                    }
                    marker.Shown = shown;
                    if (marker.Root.gameObject.activeSelf != shown) marker.Root.gameObject.SetActive(shown);
                    if (shown && radarWarning && gm.State == GameState.Playing) m.AnnounceRadarWarning();
                    if (shown) visible++;
                }
            }
            for (int i = tracked; i < meteorMarkers.Count; i++)
            {
                MeteorMarker marker = meteorMarkers[i];
                marker.Meteor = null;
                marker.Shown = false;
                if (marker.Root.gameObject.activeSelf) marker.Root.gameObject.SetActive(false);
            }
            DetectionMarkerCount = tracked;
            VisibleDetectionMarkerCount = visible;
            RefreshInvasionMarkers();
        }

        Vector2 SeparateRadarMarkers(Vector2 anchor, Rect localBounds, Vector2 canvasSize, float padding)
        {
            padding = Mathf.Max(0f, padding);
            if (HudMarkerLayout.ClearOfPanels(HudMarkerLayout.BoundsAt(anchor, localBounds), radarMarkerRects, padding)) return anchor;

            // Keep the HUD panel search bounded by the number of panels. Check adjacent rows for other alerts.
            float rowHeight = localBounds.height + padding;
            for (int i = 1; i <= 16; i++)
            {
                int row = (i + 1) / 2 * (i % 2 == 0 ? -1 : 1);
                Vector2 candidate = anchor + Vector2.up * (row * rowHeight);
                Rect bounds = HudMarkerLayout.BoundsAt(candidate, localBounds);
                if (bounds.yMin < padding || bounds.yMax > canvasSize.y - padding) continue;
                if (HudMarkerLayout.ClearOfPanels(bounds, markerPanelRects, padding) && HudMarkerLayout.ClearOfPanels(bounds, radarMarkerRects, padding))
                    return candidate;
            }
            return anchor;
        }

        void RefreshInvasionMarkers()
        {
            int tracked = 0, visible = 0;
            DetectionSystem detection = gm.Detection;
            Camera cam = gm.MainCamera;
            if (detection != null && markerRoot != null)
            {
                detection.CopySoonestShips(shipMarkerScratch, gm.Config.invasion.markerLimit);
                RectTransform root = (RectTransform)canvas.transform;
                Vector2 size = root.rect.size;
                if (shipMarkerScratch.Count > 0)
                {
                    ReadMarkerPanels(root);
                    for (int i = 0; i < DetectionMarkerCount; i++)
                        if (meteorMarkers[i].Shown && !meteorMarkers[i].RadarWarning) markerPanelRects.Add(meteorMarkers[i].DisplayBounds);
                }
                for (int i = 0; i < shipMarkerScratch.Count; i++)
                {
                    MeteorMarker marker = AcquireMarker(shipMarkers, i, true);
                    InvasionShip ship = shipMarkerScratch[i];
                    marker.Ship = ship; tracked++;
                    Vector3 vp = cam != null ? cam.WorldToViewportPoint(ship.TargetPosition) : new Vector3(0, 0, -1);
                    bool shown = vp.z > 0 && vp.x >= 0 && vp.x <= 1 && vp.y >= 0 && vp.y <= 1;
                    if (shown)
                    {
                        marker.ProjectedViewport = new Vector2(vp.x, vp.y);
                        Vector2 source = new Vector2(vp.x * size.x, (1 - vp.y) * size.y);
                        float padding = gm.Config.hud.markerAvoidancePadding;
                        Vector2 displayed = markerLayout.Place(source, MarkerLocalBounds, size, markerPanelRects, padding);
                        displayed = SeparateRadarMarkers(displayed, MarkerLocalBounds, size, padding);
                        marker.DisplayBounds = HudMarkerLayout.BoundsAt(displayed, MarkerLocalBounds);
                        markerPanelRects.Add(marker.DisplayBounds);
                        marker.Root.anchorMin = marker.Root.anchorMax = new Vector2(displayed.x / size.x, 1 - displayed.y / size.y);
                        marker.Root.anchoredPosition = Vector2.zero;
                        Vector2 delta = new Vector2(source.x - displayed.x, displayed.y - source.y);
                        bool leader = delta.sqrMagnitude > .000001f && gm.Config.hud.markerLeaderWidth > 0;
                        if (marker.Leader.gameObject.activeSelf != leader) marker.Leader.gameObject.SetActive(leader);
                        if (leader)
                        {
                            marker.Leader.sizeDelta = new Vector2(delta.magnitude, gm.Config.hud.markerLeaderWidth);
                            marker.Leader.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
                        }
                        int altitude = Mathf.RoundToInt(ship.AltitudeMeters);
                        int seconds = Mathf.RoundToInt(ship.SecondsToImpact);
                        if (altitude != marker.LastAltitude || seconds != marker.LastSeconds)
                        {
                            marker.LastAltitude = altitude; marker.LastSeconds = seconds;
                            marker.Label.text = "침공 " + DetectedMeteorLabel(ship.AltitudeMeters, ship.SecondsToImpact);
                            InvasionMarkerLabelWrites++;
                        }
                        visible++;
                    }
                    marker.Shown = shown;
                    if (marker.Root.gameObject.activeSelf != shown) marker.Root.gameObject.SetActive(shown);
                }
            }
            for (int i = tracked; i < shipMarkers.Count; i++)
            {
                MeteorMarker marker = shipMarkers[i]; marker.Ship = null; marker.Shown = false;
                if (marker.Root.gameObject.activeSelf) marker.Root.gameObject.SetActive(false);
            }
            InvasionMarkerCount = tracked; VisibleInvasionMarkerCount = visible;
        }

        void ReadMarkerPanels(RectTransform canvasRoot)
        {
            markerPanelRects.Clear();
            for (int i = 0; i < markerPanels.Count; i++)
            {
                RectTransform panel = markerPanels[i];
                if (panel == null || !panel.gameObject.activeInHierarchy) continue;
                if (panel == promptText.transform.parent && string.IsNullOrEmpty(promptText.text)) continue;
                if (panel == toastText.transform.parent && string.IsNullOrEmpty(toastText.text)) continue;
                panel.GetWorldCorners(markerCorners);
                Vector3 bottomLeft = canvasRoot.InverseTransformPoint(markerCorners[0]);
                Vector3 topRight = canvasRoot.InverseTransformPoint(markerCorners[2]);
                markerPanelRects.Add(Rect.MinMaxRect(bottomLeft.x - canvasRoot.rect.xMin,
                    canvasRoot.rect.yMax - topRight.y, topRight.x - canvasRoot.rect.xMin,
                    canvasRoot.rect.yMax - bottomLeft.y));
            }
        }

        // ── 신규 방어시설 정보 패널 문구 (2차 4단계, 순수 함수) ──────────

        /// <summary>미사일 발사대 재장전 줄. remaining = 효율 100% 기준 남은 재장전 시간(초), 실제 남은 시간 = remaining / 효율</summary>
        public static string MissileReloadText(float remaining, float efficiency)
        {
            if (remaining <= 0f) return "재장전  장전 완료";
            if (efficiency <= 0f) return "재장전  정지 (전력 없음)  " + F(remaining) + "초 남음";
            return "재장전  " + (remaining / efficiency).ToString("0.0", Inv) + "초 남음";
        }

        /// <summary>
        /// 미사일 발사대가 쏘지 않는 이유 (9차 5단계, 표적 줄에 표적 대신 보인다). 쏘고 있거나, 재장전(재장전 줄이 이미 말한다)이거나, 후보가 아예 없으면(표적 줄이 '표적 없음'이라고 한다) 빈 문자열.
        /// 가장 가까운 걸린 지상 후보의 이유다: 레이더 구역 밖 · 레이더 전력 없음 · 시야 가림(나무 · 건물 · 지형 · 행성 곡률 · 다른 적).
        /// </summary>
        public static string FireBlockText(FireBlock reason)
        {
            switch (reason)
            {
                case FireBlock.NoPower: return "전력 부족";
                case FireBlock.OutsideRadarZone: return "레이더 구역 밖";
                case FireBlock.RadarUnpowered: return "레이더 전력 없음";
                case FireBlock.LineBlocked: return "시야 가림";
                default: return "";
            }
        }

        /// <summary>화면에 보이는 이유: 전력 효율이 0 이면 마지막 틱 이후에 전력이 끊겼어도 바로 전력 부족이다 (효율 줄 · 재장전 줄과 같은 시각)</summary>
        static FireBlock ShownFireBlock(MissileLauncher missile) => missile.Efficiency <= 0f ? FireBlock.NoPower : missile.FireBlock;

        /// <summary>레이저 빔 줄. 교전 중 = 사거리 안 표적이 있어 전력을 요구하는 중, 빔 = 실제로 나가는 중</summary>
        public static string LaserBeamText(bool engaging, bool beamActive, float damagePerSecond, float efficiency)
        {
            if (!engaging) return "빔  대기 (표적 없음)";
            if (!beamActive) return efficiency <= 0f ? "빔  꺼짐 (전력 없음)" : "빔  대기 (미탐지 · 전력 예약)";
            return "빔  발사 중  초당 피해 " + F(damagePerSecond * efficiency);
        }

        /// <summary>보호막 체력 줄. 오프라인이면 재가동까지 남은 시간(분:초)을 보여 준다. restartRemaining = 효율 100% 기준 남은 초</summary>
        public static string ShieldHealthText(float health, float maxHealth, bool offline, float restartRemaining, float efficiency)
        {
            if (offline)
            {
                string speed = efficiency > 0f && efficiency < 1f ? " (전력 " + (efficiency * 100f).ToString("0", Inv) + "% 라 느려짐)" : "";
                return efficiency <= 0f
                    ? "보호막  꺼짐  재가동 정지 (전력 없음)  남은 " + MinutesSeconds(restartRemaining)
                    : "보호막  꺼짐  재가동까지 " + MinutesSeconds(restartRemaining / efficiency) + speed;
            }
            float ratio = maxHealth > 0f ? health / maxHealth : 0f;
            return "보호막  " + health.ToString("0", Inv) + " / " + maxHealth.ToString("0", Inv) + "  (" + (ratio * 100f).ToString("0", Inv) + "%)";
        }

        /// <summary>보호막 상태 줄</summary>
        public static string ShieldStateText(ShieldState state, float secondsUntilRegen, float regenPerSecond)
        {
            switch (state)
            {
                case ShieldState.Ready: return "상태  가동 중";
                case ShieldState.Holding: return "상태  회복 대기  " + secondsUntilRegen.ToString("0.0", Inv) + "초 후 회복";
                case ShieldState.Regenerating: return "상태  회복 중  +" + F(regenPerSecond) + "/초";
                case ShieldState.NoPower: return "상태  전력 없음 - 돔 꺼짐";
                default: return "상태  오프라인";
            }
        }

        /// <summary>초를 분:초 로 (올림: 0.2초 남아도 0:01). 예: 600 -> "10:00"</summary>
        public static string MinutesSeconds(float seconds)
        {
            int total = Mathf.Max(0, Mathf.CeilToInt(seconds - 1e-4f));
            return (total / 60).ToString(Inv) + ":" + (total % 60).ToString("00", Inv);
        }

        /// <summary>조준 건물 정보 패널의 포탑 조준 기준 줄 (순수 함수). 예: "조준 기준  가장 가까운 운석  [T]"</summary>
        public static string TurretTargetModeText(TurretTargetMode mode)
        {
            return "조준 기준  " + TargetSelector.Label(mode) + "  [T]";
        }

        static int CombatTargetKey(ICombatTarget target) => CombatTargets.Present(target) ? (int)target.Kind + 1 : 0;
        static string CombatTargetText(ICombatTarget target)
        {
            if (!CombatTargets.Present(target)) return "없음";
            switch (target.Kind)
            {
                case CombatTargetKind.GroundEnemy: return "지상 적 조준 중";
                case CombatTargetKind.AirEnemy: return "비행 적 조준 중";
                case CombatTargetKind.InvasionShip: return "침공선 조준 중";
                case CombatTargetKind.Nest: return "둥지 조준 중";
                default: return "조준 중";
            }
        }

        // ── 우주선 안내 문구 (3차 2단계, 순수 함수) ───────────────────

        /// <summary>우주선의 탑승 소켓 가까이(spaceship.boardRange 안)에 있을 때의 하단 안내. 건조소를 바라보고 있어도 탑승이 우선이다</summary>
        public const string ShipBoardPromptText = "[E] 우주선 탑승";

        /// <summary>우주선이 이미 이 건조소 위에 앉아 있을 때 그 건조소를 바라본 안내 (E 를 눌러도 알림만 뜬다)</summary>
        public const string ShipHerePromptText = "우주선이 이미 이 건조소 위에 있습니다";

        /// <summary>우주선이 다른 곳에 있을 때 건조소를 바라본 안내: E 로 이 건조소 갑판 위로 부른다 (비용 없음)</summary>
        public const string ShipCallPromptText = "[E] 우주선 호출";

        /// <summary>
        /// 우주선이 아직 없을 때 건조소를 바라본 안내. 나무/광석 두 가격 중 하나라도 부족하면 가격을 경고색으로 한다.
        /// </summary>
        public static string ShipBuildPromptText(ResourceCost cost, bool affordable)
        {
            string number = cost.ToString();
            if (affordable) return "[E] 우주선 건조 (비용 " + number + ")";
            return "[E] 우주선 건조 (비용 <color=#" + UiKit.Hex(UiKit.Warn) + ">" + number + "</color>)";
        }

        /// <summary>
        /// 추출기 조준 패널의 업그레이드 줄 (순수 함수). 같은 종류의 레벨은 제자리에서 오르므로 공간 판정은 없다.
        /// </summary>
        public static string ExtractorUpgradeLine(bool isMaxLevel, ResourceCost nextCost)
        {
            if (isMaxLevel) return "최대 레벨";
            return "[U] 업그레이드  비용 <b>" + nextCost + "</b>";
        }

        void RefreshPrompts(bool piloting)
        {
            string prompt = string.Empty;
            SpaceshipSystem ships = gm.Ships;
            PlayerController player = gm.Player;
            var aimedPad = interactor != null ? interactor.AimedBuilding as LaunchPad : null;
            Building aimed = interactor != null ? interactor.AimedBuilding : null;
            if (gm.InventoryUi != null && gm.InventoryUi.IsOpen || gm.SandboxUi != null && (gm.SandboxUi.IsOpen || gm.SandboxUi.IsSuspendedForMap))
            {
                prompt = string.Empty; // 가방 · 샌드박스(9차)가 열려 있으면 '클릭하면 재개' 안내를 띄우지 않는다
            }
            else if (gm.PlayerHealth != null && gm.PlayerHealth.IsDead)
            {
                prompt = string.Empty;
            }
            else if (gm.State == GameState.Playing && !gm.InputLive)
            {
                prompt = PausedPromptText;
            }
            else if (piloting)
            {
                prompt = string.Empty; // 조종 중에는 하차 안내 등을 우주선 계기 패널이 대신한다
            }
            else if (holdBar.Visible)
            {
                // 5차 1단계: X 를 길게 누르는 중(철거)이면 진행 라벨이 다른 안내보다 먼저다 - 지금 하고 있는 동작이라 탑승 · 건조 · 줍기 안내보다 중요하다
                prompt = holdBar.Label;
            }
            else if (gm.PlayerControlActive && interactor != null && interactor.AimedShipForRepair != null && interactor.AimedShipForRepair.IsDamaged)
            {
                Spaceship ship = interactor.AimedShipForRepair;
                ResourceCost cost = ships.RepairCost;
                bool affordable = gm.Wallet.CanAfford(cost);
                if (ship != repairPromptTarget || cost != repairPromptCost || affordable != repairPromptAffordable)
                {
                    repairPromptTarget = ship; repairPromptCost = cost; repairPromptAffordable = affordable;
                    repairPrompt = "우주선  " + HudText.RepairHint(cost, affordable, false, warnHex);
                }
                prompt = repairPrompt;
            }
            else if (gm.PlayerControlActive && aimed != null && (interactor == null || interactor.AimedShipForRepair == null) && aimed.IsAlive && aimed.IsDamaged)
            {
                ResourceCost cost = gm.Buildings.RepairCostOf(aimed);
                bool affordable = gm.Wallet.CanAfford(cost);
                bool demolishable = gm.Buildings.CanDemolish(aimed) == null;
                if (aimed != repairPromptTarget || cost != repairPromptCost || affordable != repairPromptAffordable || demolishable != repairPromptDemolishable)
                {
                    repairPromptTarget = aimed; repairPromptCost = cost;
                    repairPromptAffordable = affordable; repairPromptDemolishable = demolishable;
                    repairPrompt = HudText.RepairHint(cost, affordable, demolishable, warnHex);
                }
                prompt = repairPrompt;
            }
            else if (ships != null && player != null && ships.CanBoard(player, out _))
            {
                // 우주선 탑승 소켓 가까이: E = 탑승 (건조소를 바라보고 있어도 탑승이 우선이고, 파편 줍기보다도 먼저다)
                prompt = ShipBoardPromptText;
            }
            else if (ships != null && aimedPad != null && !aimedPad.IsDestroyed)
            {
                // E 키는 건조소를 바라보고 있을 때 건조 / 호출이 우선이다 (파편 줍기보다)
                if (!ships.Exists)
                {
                    ResourceCost cost = ships.BuildPrice;
                    int affordable = gm.Wallet.CanAfford(cost) ? 1 : 0;
                    if (cost != shipyardPromptCost || affordable != shipyardPromptAffordable)
                    {
                        shipyardPromptCost = cost;
                        shipyardPromptAffordable = affordable;
                        shipyardPrompt = ShipBuildPromptText(cost, affordable == 1);
                    }
                    prompt = shipyardPrompt;
                }
                else
                {
                    prompt = ships.IsShipOn(aimedPad) ? ShipHerePromptText : ShipCallPromptText;
                }
            }
            else if (interactor != null && interactor.NearbyDebrisCount > 0)
            {
                ResourceCost resources = interactor.NearbyDebrisResources;
                if (resources != debrisPromptResources)
                {
                    debrisPromptResources = resources;
                    debrisPrompt = resources.Wood <= 0 ? "[E] 파편 줍기  (광석 +" + resources.Ore + ")"
                        : resources.Ore <= 0 ? "[E] 자원 줍기  (나무 +" + resources.Wood + ")"
                        : "[E] 자원 줍기  (나무 +" + resources.Wood + " · 광석 +" + resources.Ore + ")";
                }
                prompt = debrisPrompt;
            }
            else if (interactor != null && gm.PlayerControlActive && gm.Buildings.CanDemolish(interactor.AimedBuilding) == null)
            {
                // 5차 1단계: 건물을 바라보면 철거 안내 - 가장 낮은 우선순위 (위의 어떤 안내도 없을 때만). 조작이 죽어 있으면(모달 · 게임오버) X 가 듣지 않으므로 안내도 없다.
                // X 를 눌렀을 때 시작할 수 있는 건물에만 안내한다: 같은 판정(CanDemolish)이라 경보 · 발사 중인 핵 사일로(와 5단계의 본부)처럼 철거할 수 없는 건물에는 헛된 안내가 뜨지 않는다 (사유는 상수 문자열이라 할당 0)
                prompt = DemolishHintText;
            }
            else if (gathering != null && gm.Resources != null && gm.Resources.isActiveAndEnabled && gm.Config.resources.enabled && gm.PlayerControlActive && (build == null || !build.MenuOpen))
            {
                prompt = gathering.Tool == HeldTool.Gather ? GatheringController.GatherHint
                    : gathering.Tool == HeldTool.Pistol ? GatheringController.PistolHint : GatheringController.EmptyHint;
            }
            promptText.text = prompt;
            bool nukeWarning = NukeEffects.Instance != null && NukeEffects.Instance.WarningActive;
            toastText.text = nukeWarning ? "핵 발사 경보" : gm.ToastVisible ? gm.ToastText : string.Empty;
            toastText.color = nukeWarning ? UiKit.Warn : UiKit.Good;
        }

        void RefreshMenu(bool piloting)
        {
            bool open = !piloting && build != null && build.MenuOpen; // 조종 중에는 열려 있던 메뉴도 가린다
            menuPanel.SetActive(open);
            if (!open) return;

            BuildTool tool = build.Tool;
            bool placementTool = BuildController.TryKindOf(tool, out _);
            Building wireFirst = tool == BuildTool.Wire ? build.WireFirst : null;

            // 송신기/수신기를 첫 클릭하고 반대 종류 송수신기를 조준하고 있으면(금빛 짝짓기 미리보기가 떠 있으면) 전선 안내 대신 짝짓기 안내다.
            // 그 밖에는 송수신기도 일반 건물처럼 전선으로 잇는 중이다 (3차 3단계: 송수신기 연결 수 1 - 일반 건물 · 기둥 · 송전탑과 전선으로 이을 수 있다)
            bool pairing = wireFirst != null && wireFirst is RelayNode && PairingPreviewShown();

            // 전선 미리보기 정보 줄: 첫 건물을 골랐고 짝짓기 중이 아니며 BuildController 가 미리보기를 그리는 동안만 (조준한 건물 또는 빈 땅까지의 길이 · 비용 · 이을 수 있는가)
            bool info = wireFirst != null && !pairing && build.WirePreviewActive;
            WireCheck check = info ? build.WirePreviewCheck : WireCheck.Ok;
            bool toGround = info && build.WirePreviewToGround;
            int lengthShown = 0, maxShown = 0;
            ResourceCost wireCost = ResourceCost.Zero;
            if (info)
            {
                HudText.WireMeters(build.WirePreviewLength, WirePreviewMax(wireFirst, toGround), check == WireCheck.TooLong, out lengthShown, out maxShown);
                wireCost = build.WirePreviewCost;
            }

            // 글자를 정하는 값이 모두 그대로이면 문자열을 새로 만들지 않는다 (할당 0)
            menuKey[MenuKeyTool] = (int)tool;
            menuKey[MenuKeyPlacement] = placementTool ? (int)build.LastPlacement.Result : -1;
            menuKey[MenuKeyWireFirst] = wireFirst != null ? (int)wireFirst.Kind : -1;
            int cannotAfford = 0;
            for (int i = 0; i < MenuToolCount; i++)
            {
                ResourceCost cost = MenuCost(i);
                menuKey[MenuKeyCosts + i * 2] = cost.Wood;
                menuKey[MenuKeyCosts + i * 2 + 1] = cost.Ore;
                if (!gm.Wallet.CanAfford(cost)) cannotAfford |= 1 << i;
            }
            menuKey[MenuKeyAfford] = cannotAfford;
            menuKey[MenuKeyPairing] = pairing ? 1 : 0;
            menuKey[MenuKeyInfo] = info ? (int)check : -1;
            menuKey[MenuKeyGround] = toGround ? 1 : 0;
            menuKey[MenuKeyMeters] = lengthShown;
            menuKey[MenuKeyMax] = maxShown;
            menuKey[MenuKeyWireCost] = wireCost.Wood;
            menuKey[MenuKeyWireCost + 1] = wireCost.Ore;
            if (menuKeyValid && SameKey(menuKey, menuLastKey)) return;
            int[] swap = menuLastKey;
            menuLastKey = menuKey;
            menuKey = swap;
            menuKeyValid = true;
            MenuWriteCount++;

            // 안내(hint)와 마지막 줄(last): 설치 도구와 도구 없음은 우클릭 안내가 마지막 줄이다. 전선 도구의 안내 문구는 우클릭이 하는 일을 이미 말하므로 (철거 · 선택 취소)
            // 우클릭 안내 줄 대신 전선 미리보기 정보를 마지막 줄에 둔다 - 짝짓기 안내만 예전처럼 우클릭 안내가 붙는다.
            string hint;
            string last = MenuFooter;
            if (placementTool)
            {
                hint = build.LastPlacement.IsValid ? "좌클릭: 설치" : BuildController.Describe(build.LastPlacement.Result);
            }
            else if (tool == BuildTool.Wire)
            {
                hint = HudText.WireHint(wireFirst != null, wireFirst != null ? wireFirst.Kind : BuildingKind.Extractor, true, pairing);
                if (!pairing) last = info ? WirePreviewInfoText(check, lengthShown, maxShown, wireCost, toGround) : string.Empty;
            }
            else
            {
                hint = MenuSelectHint;
            }

            menuText.text = "<b><color=#" + UiKit.Hex(UiKit.Accent) + ">건설 메뉴</color></b>   [B] 닫기"
                + "\n" + MenuLine(tool == BuildTool.Extractor, "1", "추출기 1단  ", BuildingKind.Extractor)
                + "\n" + MenuLine(tool == BuildTool.Turret, "2", "기관총 포탑  ", BuildingKind.Turret)
                + "\n" + Mark(tool == BuildTool.Wire) + " [3]  전선 연결 / 철거 (우클릭)"
                + "\n" + MenuLine(tool == BuildTool.MissileLauncher, "4", "미사일 발사대", BuildingKind.MissileLauncher)
                + "\n" + MenuLine(tool == BuildTool.Laser, "5", "레이저      ", BuildingKind.Laser)
                + "\n" + MenuLine(tool == BuildTool.ShieldGenerator, "6", "보호막 발생기", BuildingKind.ShieldGenerator)
                + "\n" + MenuLine(tool == BuildTool.Radar, "7", "레이더      ", BuildingKind.Radar)
                + "\n" + MenuLine(tool == BuildTool.Pylon, "8", "송전탑      ", BuildingKind.Pylon)
                + "\n" + MenuLine(tool == BuildTool.LaunchPad, "9", "우주선 건조소", BuildingKind.LaunchPad)
                + "\n" + MenuLine(tool == BuildTool.Transmitter, "0", "송신기      ", BuildingKind.Transmitter)
                + "\n" + MenuLine(tool == BuildTool.Receiver, "-", "수신기      ", BuildingKind.Receiver)
                + "\n" + MenuLine(tool == BuildTool.WirePoleMk1, "=", "전선 기둥 Mk1", BuildingKind.WirePoleMk1)
                + "\n" + MenuLine(tool == BuildTool.WirePoleMk2, "[", "전선 기둥 Mk2", BuildingKind.WirePoleMk2)
                + "\n" + MenuLine(tool == BuildTool.WirePoleMk3, "]", "전선 기둥 Mk3", BuildingKind.WirePoleMk3)
                + "\n" + MenuLine(tool == BuildTool.NukeSilo, "N", "핵 사일로", BuildingKind.NukeSilo)
                + "\n" + MenuLine(tool == BuildTool.ExtractorTier2, ";", "추출기 2단  ", BuildingKind.ExtractorTier2)
                + "\n" + MenuLine(tool == BuildTool.ExtractorTier3, "'", "추출기 3단  ", BuildingKind.ExtractorTier3)
                + "\n\n" + hint
                + (last.Length > 0 ? "\n" + last : string.Empty);
        }

        /// <summary>건설 메뉴의 마지막 줄 (우클릭 안내): 설치 도구 · 짝짓기 안내 · 도구를 안 든 상태. 전선 도구는 안내 문구가 우클릭을 말하므로 쓰지 않는다.</summary>
        public const string MenuFooter = "<color=#8aa4b3>우클릭: 취소</color>";

        /// <summary>
        /// 건설 메뉴 i 번째 줄(0 부터)의 비용. 추출기 2단 · 3단은 마지막 두 줄이다.
        /// 건설 비용은 한 곳, <see cref="BuildingService.CostOf"/> 가 정한다.
        /// </summary>
        ResourceCost MenuCost(int index)
        {
            BuildingService service = gm.Buildings;
            switch (index)
            {
                case 0: return service.CostOf(BuildingKind.Extractor);
                case 1: return service.CostOf(BuildingKind.Turret);
                case 2: return ResourceCost.Zero;   // 전선 도구: 고정 비용이 없다 (길이마다 다르다)
                case 3: return service.CostOf(BuildingKind.MissileLauncher);
                case 4: return service.CostOf(BuildingKind.Laser);
                case 5: return service.CostOf(BuildingKind.ShieldGenerator);
                case 6: return service.CostOf(BuildingKind.Radar);
                case 7: return service.CostOf(BuildingKind.Pylon);
                case 8: return service.CostOf(BuildingKind.LaunchPad);
                case 9: return service.CostOf(BuildingKind.Transmitter);
                case 10: return service.CostOf(BuildingKind.Receiver);
                case 11: return service.CostOf(BuildingKind.WirePoleMk1);
                case 12: return service.CostOf(BuildingKind.WirePoleMk2);
                case 13: return service.CostOf(BuildingKind.WirePoleMk3);
                case 14: return service.CostOf(BuildingKind.NukeSilo);
                case 15: return service.CostOf(BuildingKind.ExtractorTier2);
                default: return service.CostOf(BuildingKind.ExtractorTier3);
            }
        }

        static bool SameKey(int[] a, int[] b)
        {
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i]) return false;
            }
            return true;
        }

        /// <summary>도구를 아무것도 들지 않았을 때의 건설 메뉴 안내 (숫자 키 1~9, 0, 마이너스. 전선 기둥 도구의 = [ ] 키는 각 줄에 보인다)</summary>
        public const string MenuSelectHint = "1 ~ 9, 0, - 키로 도구 선택";

        /// <summary>건설 메뉴 한 줄: 선택 표시 + 키 + 이름 + 나무/광석 가격 (하나라도 부족하면 가격을 경고색으로). 두 가격은 18px로 써서 기존 메뉴 폭 안에 둔다.</summary>
        string MenuLine(bool selected, string key, string paddedName, BuildingKind kind)
        {
            ResourceCost cost = gm.Buildings.CostOf(kind);
            bool affordable = gm.Wallet.CanAfford(cost);
            string open = affordable ? "" : "<color=#" + UiKit.Hex(UiKit.Warn) + ">";
            string close = affordable ? "" : "</color>";
            return Mark(selected) + " [" + key + "]  " + paddedName + "  <size=18>" + open + cost + close + "</size>";
        }

        // ── 전선 도구 미리보기 정보 (3차 3단계) ─────────────────────

        /// <summary>
        /// 건설 메뉴 마지막 줄의 전선 미리보기 정보 (순수 함수, 문구는 <see cref="HudText.WirePreviewLine"/>): 이을 수 있으면 보통 글자, 이을 수 없으면 이유를 경고색으로.
        /// 글자 크기 20 (메뉴 글자 22 보다 작다). 길이와 두 자원 가격을 두 줄로 써서 메뉴 글자 폭(450px) 안에 둔다. 보여 줄 정보가 없으면 빈 문자열.
        /// </summary>
        public static string WirePreviewInfoText(WireCheck check, int lengthMeters, int maxMeters, ResourceCost cost, bool toGround)
        {
            string line = HudText.WirePreviewLine(check, lengthMeters, maxMeters, cost, toGround);
            if (line.Length == 0) return string.Empty;
            if (check != WireCheck.Ok) line = "<color=#" + UiKit.Hex(UiKit.Warn) + ">" + line + "</color>";
            return "<size=20>" + line + "</size>";
        }

        /// <summary>Shift 를 누르며 반대 종류 송수신기를 조준해 금빛 짝짓기 미리보기가 떠 있는가 (일반 클릭은 송수신기끼리도 전선이다).</summary>
        bool PairingPreviewShown()
        {
            WireView wires = gm.Wires;
            LineRenderer line = wires != null ? wires.PairingPreviewLine : null;
            return GameInput.BoostHeld && line != null && line.gameObject.activeSelf;
        }

        /// <summary>
        /// 지금 미리보기 전선의 최대 길이 (m): 양 끝이 모두 송전탑이면 wire.pylonMaxLength, 아니면 wire.maxLength (<see cref="WireService.MaxLengthOf"/>). 빈 땅에 자동으로 세우는 기둥 Mk1 은 송전탑이 아니므로 항상 maxLength 다.
        /// 시작 건물이 송전탑일 때만 둘째 건물이 필요하다: 그때만 BuildController 와 같은 광선(십자선, 사거리 wire.aimRange)으로 둘째 건물을 찾는다 (물리 질의 1번, 할당 없음).
        /// </summary>
        float WirePreviewMax(Building first, bool toGround)
        {
            WireConfig wire = gm.Config.wire;
            if (toGround || first == null || first.Kind != BuildingKind.Pylon || rig == null || gm.Player == null) return wire.maxLength;
            Building second = null;
            if (Hitscan.Cast(rig.AimRay, wire.aimRange, gm.Player.transform, out RaycastHit hit)) second = hit.collider.GetComponentInParent<Building>();
            return gm.Wiring.MaxLengthOf(first, second);
        }

        void RefreshGameOver()
        {
            bool over = gm.State == GameState.GameOver;
            if (gameOverPanel.activeSelf != over) gameOverPanel.SetActive(over);
            if (!over)
            {
                lastGameOverWave = -1;
                return;
            }

            GameStats s = gm.Stats;
            int wave = gm.Waves.WaveNumber;
            int reason = (int)gm.EndReason;
            bool canRestart = gm.CanRestart;
            if (wave == lastGameOverWave && s.MeteorsShotDown == lastGameOverShot && s.MeteorImpacts == lastGameOverImpacts && s.BuildingsDestroyed == lastGameOverDestroyed
                && reason == lastGameOverReason && canRestart == lastGameOverCanRestart) return;
            lastGameOverWave = wave;
            lastGameOverShot = s.MeteorsShotDown;
            lastGameOverImpacts = s.MeteorImpacts;
            lastGameOverDestroyed = s.BuildingsDestroyed;
            lastGameOverReason = reason;
            lastGameOverCanRestart = canRestart;
            gameOverTitle.text = "GAME OVER";
            gameOverBody.text = (gm.EndReason == GameOverReason.HeadquartersDestroyed ? "본부가 파괴되었습니다\n\n" : "행성이 파괴되었습니다\n\n")
                + "운석 이벤트 " + wave + " 까지 버텼습니다\n"
                + "격추 " + s.MeteorsShotDown + "  ·  지표 충돌 " + s.MeteorImpacts + "  ·  파괴된 시설 " + s.BuildingsDestroyed
                + (canRestart ? "\n\n<color=#" + UiKit.Hex(UiKit.Accent) + ">[R] 다시 시작</color>" : "\n\n잠시 후 다시 시작할 수 있습니다");
        }

        static string Mark(bool selected) => selected ? ">" : " ";

        static string F(float v) => v.ToString("0.#", Inv);
    }
}
