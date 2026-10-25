using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectMeteor
{
    /// <summary>
    /// HUD. 자원량 / 전력망 생산·소비 / 행성 생명력 바 / 다음 웨이브까지 시간 / 카메라 모드 + 건설 메뉴, 조준 정보, 게임오버 화면.
    /// 캔버스를 코드로 만들어서 씬 파일이 단순하다.
    /// 2차 5단계: 탐지된 운석에 화면 마커(운석 위치의 작은 마름모 + 고도 · 낙하까지 남은 시간 라벨)를 그린다.
    /// 실행 순서 30: 탐지 시스템(5)이 이번 프레임에 만든 탐지 목록과 운석의 이동이 끝난 뒤에 읽는다.
    /// 탐지 마커만 <c>LateUpdate</c> 에서 그린다: 카메라는 <see cref="PlayerCameraRig"/> 의 LateUpdate(순서 0)에서 놓이므로, 그 뒤(30)에 투영해야
    /// 이번 프레임에 렌더되는 자세로 운석 위치를 화면 좌표로 바꾼다 (Update 에서 투영하면 지난 프레임의 카메라 자세라 시점을 돌리거나 행성이 자전하면 한 프레임 뒤처진다).
    /// 나머지 갱신(Refresh*)은 카메라와 무관해서 Update 에 둔다.
    /// </summary>
    [DefaultExecutionOrder(30)]
    public sealed class HudView : MonoBehaviour
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // 조준 건물 정보 패널 크기(참조 해상도 1920x1080 기준 픽셀). 포탑은 줄이 하나 더 있고(조준 기준) 문구가 길어서 더 크다.
        static readonly Vector2 TargetPanelSize = new Vector2(470f, 132f);
        static readonly Vector2 TurretPanelSize = new Vector2(540f, 160f);
        // 건설 메뉴 패널: 도구 11개 (2차 4단계에서 480x346 = 6개, 5단계에서 한 줄 더 378, 6단계에서 한 줄 더 410, 8단계에서 한 줄 더 442, 9단계에서 두 줄 더 506: 한 줄에 32px)
        static readonly Vector2 MenuPanelSize = new Vector2(480f, 506f);

        // 로켓 목적지 선택 패널 (2차 8단계): 화면 가운데. 가로 920, 세로는 목적지 줄 수에 따라 달라진다. 열(번호 + 천체 이름 / 발사대 / 비행 시간 / 비용)마다 글자 상자를 따로 두어 세로로 맞춘다.
        const float RocketPanelWidth = 920f;
        const float RocketRowsTop = 168f;      // 첫 목적지 줄의 위쪽 y (패널 위쪽 기준)
        const float RocketRowPitch = 40f;      // 목적지 줄 간격 (글자 크기 26 x 줄 간격 1.15 에 맞춘 값)
        static readonly float[] RocketColumnX = { 44f, 392f, 598f, 760f };
        static readonly float[] RocketColumnWidth = { 340f, 200f, 150f, 130f };

        GameManager gm;
        BuildController build;
        PlayerInteractor interactor;
        PlayerCameraRig rig;

        Canvas canvas;
        Text resourceText, powerText, waveText, lifeText, cameraText, targetText, promptText, toastText, menuText;
        Text gameOverTitle, gameOverBody;
        RectTransform lifeFill;
        Image lifeFillImage;
        GameObject gameOverPanel, menuPanel, targetPanel;
        RectTransform targetPanelRect;

        // 로켓 목적지 선택 패널 (2차 8단계)
        GameObject rocketPanel;
        RectTransform rocketPanelRect;
        Text rocketTitleText, rocketCurrentText, rocketFooterText, rocketWarningText;
        readonly List<int> rocketRiskRows = new List<int>();
        readonly Text[] rocketColumnTexts = new Text[4];
        readonly Text[] rocketHeaderTexts = new Text[4];
        string rocketPanelContent = string.Empty;

        // 탐지된 운석 마커 (2차 5단계): 운석 위치에 작은 마름모 + 짧은 라벨. 풀링한다.
        sealed class MeteorMarker
        {
            public RectTransform Root;
            public Text Label;
            public Meteor Meteor;
            public bool Shown;
            public int LastAltitude = int.MinValue;
            public int LastSeconds = int.MinValue;
        }

        static readonly Color MarkerColor = new Color(1f, 0.82f, 0.30f, 0.95f);
        RectTransform markerRoot;
        readonly List<MeteorMarker> meteorMarkers = new List<MeteorMarker>();
        readonly List<Meteor> markerScratch = new List<Meteor>();

        /// <summary>이번 프레임에 마커를 배정한 탐지 운석 수 (탐지 운석 수와 같다. 최대 개수 <c>detection.hudMarkerMax</c> 까지, 넘으면 낙하가 임박한 순)</summary>
        public int DetectionMarkerCount { get; private set; }

        /// <summary>그중 화면 안에 보이는 마커 수 (카메라 앞이고 화면 안. 화면 밖 운석은 마커를 생략한다 - 화면 가장자리 표시는 하지 않는다)</summary>
        public int VisibleDetectionMarkerCount { get; private set; }

        /// <summary>마커 i (0 ~ DetectionMarkerCount-1)가 가리키는 운석</summary>
        public Meteor DetectionMarkerMeteor(int index) => meteorMarkers[index].Meteor;

        /// <summary>마커 i 가 화면에 보이는가</summary>
        public bool DetectionMarkerShown(int index) => meteorMarkers[index].Shown;

        /// <summary>마커 i 의 라벨 문구</summary>
        public string DetectionMarkerLabel(int index) => meteorMarkers[index].Label.text;

        /// <summary>마커 i 가 놓인 뷰포트 좌표 (0~1, 카메라 화면 비율. 보이는 마커만 의미가 있다)</summary>
        public Vector2 DetectionMarkerViewport(int index) => meteorMarkers[index].Root.anchorMin;

        public Canvas Canvas => canvas;

        /// <summary>로켓 목적지 선택 패널이 지금 화면에 켜져 있는가 (2차 8단계)</summary>
        public bool RocketPanelShown => rocketPanel != null && rocketPanel.activeSelf;

        /// <summary>패널에 보이는 글자 전체 (현재 천체 줄 + 목적지 줄들(열을 공백으로 이은 것) + 안내). 켜져 있지 않으면 빈 문자열</summary>
        public string RocketPanelContent => RocketPanelShown ? rocketPanelContent : string.Empty;

        /// <summary>하단 중앙 안내 줄의 현재 문구 (E 탑승 안내 · 파편 줍기 안내 · 비행 중 한 줄 ...)</summary>
        public string PromptContent => promptText != null ? promptText.text : string.Empty;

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
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            Transform root = go.transform;

            // 탐지 운석 마커 층: 화면 전체를 덮는 빈 사각형. 다른 패널보다 먼저 만들어 패널 뒤에 그려진다. 마커는 뷰포트 비율 앵커로 놓는다.
            markerRoot = UiKit.Rect(root, "DetectionMarkers", Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            markerRoot.anchorMin = Vector2.zero;
            markerRoot.anchorMax = Vector2.one;
            markerRoot.offsetMin = Vector2.zero;
            markerRoot.offsetMax = Vector2.zero;

            // 좌상단: 자원 / 전력
            RectTransform tl = UiKit.Panel(root, "TopLeft", new Vector2(0, 1), new Vector2(0, 1), new Vector2(24, -24), new Vector2(460, 124), UiKit.PanelColor);
            resourceText = UiKit.Label(tl, "Resources", 32, TextAnchor.UpperLeft, UiKit.Accent, 18, 8, 420, 44);
            powerText = UiKit.Label(tl, "Power", 22, TextAnchor.UpperLeft, UiKit.TextMain, 18, 58, 430, 60);

            // 상단 중앙: 행성 생명력
            RectTransform tc = UiKit.Panel(root, "TopCenter", new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -24), new Vector2(640, 92), UiKit.PanelColor);
            lifeText = UiKit.Label(tc, "LifeText", 24, TextAnchor.UpperCenter, UiKit.TextMain, 0, 8, 640, 34);
            RectTransform barBg = UiKit.Panel(tc, "LifeBarBg", new Vector2(0, 1), new Vector2(0, 1), new Vector2(24, -52), new Vector2(592, 24), new Color(0f, 0f, 0f, 0.55f));
            RectTransform fill = UiKit.Panel(barBg, "LifeBarFill", new Vector2(0, 0), new Vector2(0, 0), Vector2.zero, Vector2.zero, UiKit.Good);
            fill.anchorMin = new Vector2(0, 0);
            fill.anchorMax = new Vector2(1, 1);
            fill.offsetMin = new Vector2(2, 2);
            fill.offsetMax = new Vector2(-2, -2);
            lifeFill = fill;
            lifeFillImage = fill.GetComponent<Image>();

            // 우상단: 웨이브
            RectTransform tr = UiKit.Panel(root, "TopRight", new Vector2(1, 1), new Vector2(1, 1), new Vector2(-24, -24), new Vector2(430, 92), UiKit.PanelColor);
            waveText = UiKit.Label(tr, "Wave", 26, TextAnchor.UpperRight, UiKit.TextMain, 10, 8, 404, 80);

            // 좌하단: 카메라 모드
            RectTransform bl = UiKit.Panel(root, "BottomLeft", new Vector2(0, 0), new Vector2(0, 0), new Vector2(24, 24), new Vector2(330, 52), UiKit.PanelColor);
            cameraText = UiKit.Label(bl, "Camera", 22, TextAnchor.MiddleLeft, UiKit.TextMain, 16, 0, 300, 52);

            // 십자선
            Color cross = new Color(0.9f, 1f, 1f, 0.85f);
            UiKit.Panel(root, "CrossL", new Vector2(0.5f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-6, 0), new Vector2(10, 2), cross);
            UiKit.Panel(root, "CrossR", new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f), new Vector2(6, 0), new Vector2(10, 2), cross);
            UiKit.Panel(root, "CrossU", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0f), new Vector2(0, 6), new Vector2(2, 10), cross);
            UiKit.Panel(root, "CrossD", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 1f), new Vector2(0, -6), new Vector2(2, 10), cross);

            // 조준한 건물 정보 (십자선 오른쪽)
            RectTransform tp = UiKit.Panel(root, "Target", new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f), new Vector2(46, 0), TargetPanelSize, UiKit.PanelColor);
            targetPanel = tp.gameObject;
            targetPanelRect = tp;
            targetText = UiKit.Label(tp, "TargetText", 21, TextAnchor.UpperLeft, UiKit.TextMain, 16, 10, 440, 118);

            // 하단 중앙: 상호작용 안내 / 알림
            promptText = UiKit.Label(
                UiKit.Rect(root, "Prompt", new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 150), new Vector2(900, 40)),
                "PromptText", 26, TextAnchor.MiddleCenter, UiKit.Accent, 0, 0, 900, 40);
            toastText = UiKit.Label(
                UiKit.Rect(root, "Toast", new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 200), new Vector2(900, 44)),
                "ToastText", 28, TextAnchor.MiddleCenter, UiKit.Good, 0, 0, 900, 44);

            // 좌측 중앙: 건설 메뉴
            RectTransform mp = UiKit.Panel(root, "BuildMenu", new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(24, 0), MenuPanelSize, UiKit.PanelColor); // 도구 11개 (2차 4단계에서 3개 -> 6개, 5단계에서 7개, 6단계에서 8개, 8단계에서 9개, 9단계에서 11개)
            menuPanel = mp.gameObject;
            menuText = UiKit.Label(mp, "MenuText", 22, TextAnchor.UpperLeft, UiKit.TextMain, 18, 14, 450, MenuPanelSize.y - 24f);

            // 로켓 목적지 선택 패널 (모달, 화면 가운데). 처음에는 꺼 둔다. 위치 · 크기는 열 때마다 목적지 줄 수에 맞춘다.
            RectTransform rp = UiKit.Panel(root, "RocketPanel", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(RocketPanelWidth, 520f), new Color(0.02f, 0.05f, 0.09f, 0.9f));
            rocketPanel = rp.gameObject;
            rocketPanelRect = rp;
            rocketTitleText = UiKit.Label(rp, "RocketTitle", 36, TextAnchor.UpperCenter, UiKit.Accent, 0f, 22f, RocketPanelWidth, 48f);
            rocketCurrentText = UiKit.Label(rp, "RocketCurrent", 26, TextAnchor.UpperCenter, UiKit.TextMain, 0f, 78f, RocketPanelWidth, 36f);
            string[] headers = { "목적지", "발사대", "비행 시간", "비용" };
            for (int c = 0; c < 4; c++)
            {
                rocketHeaderTexts[c] = UiKit.Label(rp, "RocketHeader" + c, 20, TextAnchor.UpperLeft, new Color(0.54f, 0.64f, 0.70f, 1f), RocketColumnX[c], 128f, RocketColumnWidth[c], 28f);
                rocketHeaderTexts[c].text = headers[c];
                rocketColumnTexts[c] = UiKit.Label(rp, "RocketColumn" + c, 26, TextAnchor.UpperLeft, UiKit.TextMain, RocketColumnX[c], RocketRowsTop, RocketColumnWidth[c], 400f);
                rocketColumnTexts[c].lineSpacing = 1.15f;
            }
            rocketFooterText = UiKit.Label(rp, "RocketFooter", 22, TextAnchor.UpperCenter, new Color(0.54f, 0.78f, 0.88f, 1f), 0f, 470f, RocketPanelWidth, 30f);
            rocketWarningText = UiKit.Label(rp, "RocketWarning", 22, TextAnchor.UpperCenter, UiKit.Warn, 0f, 430f, RocketPanelWidth, 30f);
            rocketPanel.SetActive(false);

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
        }

        // ── 갱신 ────────────────────────────────────────────────

        void Update()
        {
            if (gm == null || canvas == null) return;
            if (build == null && gm.Player != null)
            {
                build = gm.Player.GetComponent<BuildController>();
                interactor = gm.Player.GetComponent<PlayerInteractor>();
                rig = gm.Player.GetComponent<PlayerCameraRig>();
            }

            RefreshTopBars();
            RefreshTarget();
            RefreshPrompts();
            RefreshMenu();
            RefreshRocketPanel();
            RefreshGameOver();
        }

        /// <summary>
        /// 탐지 마커는 카메라가 이번 프레임 자세로 놓인 뒤에 투영한다 (<see cref="PlayerCameraRig"/> LateUpdate 순서 0 -> 이 컴포넌트 30).
        /// </summary>
        void LateUpdate()
        {
            if (gm == null || canvas == null) return;
            RefreshDetectionMarkers();
        }

        void RefreshTopBars()
        {
            PowerNetwork net = gm.Power;
            net.Refresh();
            float prod = net.TotalProduction;
            float cons = net.TotalConsumption;
            bool shortage = cons > prod + 1e-4f;

            resourceText.text = "자원  <b>" + gm.Wallet.Amount + "</b>";
            powerText.text = "전력  생산 " + F(prod) + " / 소비 " + F(cons)
                + (shortage ? "  <color=#" + UiKit.Hex(UiKit.Warn) + ">부족</color>" : "")
                + "\n전력망 " + net.Grids.Count + "개";

            Planet planet = gm.Planet;
            float ratio = planet.LifeRatio;
            lifeText.text = "행성 생명력  " + planet.Life.ToString("0", Inv) + " / " + planet.MaxLife.ToString("0", Inv)
                + "  (" + (ratio * 100f).ToString("0", Inv) + "%)";
            lifeFill.anchorMax = new Vector2(Mathf.Max(0.0001f, ratio), 1f);
            lifeFillImage.color = Color.Lerp(UiKit.Warn, UiKit.Good, ratio);

            WaveManager waves = gm.Waves;
            waveText.text = gm.State == GameState.GameOver
                ? "웨이브 " + waves.WaveNumber + "\n종료"
                : "웨이브 " + waves.WaveNumber + "\n다음 웨이브까지 <b>" + Mathf.Max(0f, waves.TimeToNextWave).ToString("0.0", Inv) + "</b>초";

            cameraText.text = rig == null || rig.Mode == CameraMode.FirstPerson
                ? "카메라  <b>1인칭</b>   [V] 전환"
                : "카메라  <b>3인칭</b>   [V] 전환";
        }

        void RefreshTarget()
        {
            Building b = interactor != null ? interactor.AimedBuilding : null;
            bool rocketPanelOpen = gm.Rockets != null && gm.Rockets.PanelOpen; // 목적지 선택 패널이 열려 있는 동안은 조준 정보를 가린다 (패널 뒤로 비쳐 글자가 겹친다)
            targetPanel.SetActive(b != null && !rocketPanelOpen);
            if (b == null || rocketPanelOpen) return;

            bool defense = b is Turret || b is MissileLauncher || b is Laser || b is ShieldGenerator || b is Radar || b is Pylon || b is RelayNode; // 줄이 하나 더 있는 시설 패널 (레이더 · 송전탑 · 송수신기 포함)
            targetPanelRect.sizeDelta = defense ? TurretPanelSize : TargetPanelSize;
            PowerGrid g = b.Grid;
            string grid = g != null ? "전력망  생산 " + F(g.Production) + " / 소비 " + F(g.Consumption) : "전력망 없음";

            var extractor = b as Extractor;
            if (extractor != null)
            {
                EnergyConfig e = gm.Config.energy;
                targetText.text = "<b>" + extractor.DisplayName + "</b>  /  최대 Lv." + e.maxLevel
                    + "\n" + ExtractorOutputText(extractor.OnAsteroid, extractor.Production, extractor.BaseOutput, gm.Planet.LifeRatio, extractor.AsteroidMultiplier)
                    + "\n" + grid
                    + "\n" + (extractor.IsMaxLevel ? "최대 레벨" : "[U] 업그레이드  비용 <b>" + extractor.NextUpgradeCost + "</b>");
                return;
            }

            var turret = b as Turret;
            if (turret != null)
            {
                targetText.text = "<b>" + turret.DisplayName + "</b>"
                    + "\n소비  " + F(turret.Consumption) + "   효율  " + (turret.Efficiency * 100f).ToString("0", Inv) + "%"
                    + "\n" + grid
                    + "\n" + TurretTargetModeText(turret.TargetMode)
                    + "\n표적  " + (turret.Target != null ? "조준 중" : "없음");
                return;
            }

            var missile = b as MissileLauncher;
            if (missile != null)
            {
                targetText.text = "<b>" + missile.DisplayName + "</b>"
                    + "\n소비  " + F(missile.Consumption) + "   효율  " + (missile.Efficiency * 100f).ToString("0", Inv) + "%"
                    + "\n" + grid
                    + "\n" + MissileReloadText(missile.ReloadRemaining, missile.Efficiency)
                    + "\n표적  " + (missile.Target != null ? "조준 중" : "없음");
                return;
            }

            var laser = b as Laser;
            if (laser != null)
            {
                targetText.text = "<b>" + laser.DisplayName + "</b>"
                    + "\n소비  " + F(laser.Consumption) + "   효율  " + (laser.Efficiency * 100f).ToString("0", Inv) + "%"
                    + "\n" + grid
                    + "\n" + LaserBeamText(laser.IsEngaging, laser.BeamActive, gm.Config.laser.damagePerSecond, laser.Efficiency)
                    + "\n표적  " + (laser.Target != null ? "조준 중" : "없음");
                return;
            }

            var shield = b as ShieldGenerator;
            if (shield != null)
            {
                ShieldConfig sc = gm.Config.shield;
                targetText.text = "<b>" + shield.DisplayName + "</b>"
                    + "\n소비  " + F(sc.energyConsumption) + "   효율  " + (shield.Efficiency * 100f).ToString("0", Inv) + "%"
                    + "\n" + grid
                    + "\n" + ShieldHealthText(shield.Health, shield.MaxHealth, shield.IsOffline, shield.RestartRemaining, shield.Efficiency)
                    + "\n" + ShieldStateText(shield.State, Mathf.Max(0f, sc.regenDelaySeconds - shield.SecondsSinceLastHit), sc.regenPerSecond * shield.Efficiency);
                return;
            }

            var radar = b as Radar;
            if (radar != null)
            {
                float here = (float)DetectionAltitudeAtRadar(radar);
                targetText.text = "<b>" + radar.DisplayName + "</b>"
                    + "\n소비  " + F(radar.Consumption) + "   효율  " + (radar.Efficiency * 100f).ToString("0", Inv) + "%"
                    + "\n" + grid
                    + "\n" + RadarZoneText(radar.ZoneRadius, radar.CurrentContribution)
                    + "\n" + RadarAltitudeText(here, gm.Config.detection.maxAltitude);
                return;
            }

            var pylon = b as Pylon;
            if (pylon != null)
            {
                pylon.CountLinks(out int linkedBuildings, out int linkedPylons);
                targetText.text = "<b>" + pylon.DisplayName + "</b>  /  중계 전용 (발전 · 소비 없음)"
                    + "\n" + PylonLinkText(pylon.Radius, linkedBuildings, linkedPylons)
                    + "\n" + grid
                    + "\n" + PylonGridText(g != null ? g.Satisfaction : 0f, g != null ? g.NodeIds.Count : 0);
                return;
            }
            var relay = b as RelayNode;
            if (relay != null)
            {
                RelayNode partner = relay.Partner;
                targetText.text = "<b>" + relay.DisplayName + "</b>  /  중계 전용 (발전 · 소비 없음)"
                    + "\n" + RelayPartnerText(partner != null ? partner.DisplayName : null, partner != null && partner.Body != null ? partner.Body.DisplayName : null,
                        relay.PartnerDistance, gm.Config.transmission.maxDistance)
                    + "\n" + RelayStateText(relay.State)
                    + "\n" + grid
                    + "\n" + PylonGridText(g != null ? g.Satisfaction : 0f, g != null ? g.NodeIds.Count : 0);
                return;
            }
            var launchPad = b as LaunchPad;
            if (launchPad != null)
            {
                RocketConfig rc = gm.Config.rocket;
                targetText.text = "<b>" + launchPad.DisplayName + "</b>  /  소비전력 없음"
                    + "\n" + LaunchPadBoardText(gm.Rockets != null && gm.Rockets.IsFlying)
                    + "\n" + LaunchPadCostText(rc.launchCost, rc.flightSeconds);
                return;
            }
            targetText.text = b.DisplayName;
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

        // ── 탐지된 운석 마커 ────────────────────────────────────

        MeteorMarker AcquireMarker(int index)
        {
            while (meteorMarkers.Count <= index)
            {
                int n = meteorMarkers.Count;
                RectTransform r = UiKit.Rect(markerRoot, "MeteorMarker" + n, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(14f, 14f));
                RectTransform diamond = UiKit.Panel(r, "Diamond", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(11f, 11f), MarkerColor);
                diamond.localRotation = Quaternion.Euler(0f, 0f, 45f);
                Text label = UiKit.Label(r, "Label", 19, TextAnchor.MiddleLeft, MarkerColor, 16f, -5f, 240f, 24f);
                var outline = label.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
                outline.effectDistance = new Vector2(1.2f, -1.2f);
                r.gameObject.SetActive(false);
                meteorMarkers.Add(new MeteorMarker { Root = r, Label = label });
            }
            return meteorMarkers[index];
        }

        /// <summary>
        /// 탐지된 운석마다 운석 위치에 마커를 놓는다 (카메라 앞이고 화면 안일 때만 보인다 - 화면 밖 운석은 생략한다).
        /// 마커 수 = 탐지 운석 수(최대 hudMarkerMax). 라벨은 정수로 반올림한 값이 바뀔 때만 다시 만든다.
        /// </summary>
        void RefreshDetectionMarkers()
        {
            int tracked = 0, visible = 0;
            DetectionSystem detection = gm.Detection;
            Camera cam = gm.MainCamera;
            if (detection != null && markerRoot != null)
            {
                detection.CopySoonest(markerScratch, gm.Config.detection.hudMarkerMax);
                for (int i = 0; i < markerScratch.Count; i++)
                {
                    MeteorMarker marker = AcquireMarker(i);
                    Meteor m = markerScratch[i];
                    marker.Meteor = m;
                    tracked++;

                    bool shown = false;
                    if (cam != null)
                    {
                        Vector3 vp = cam.WorldToViewportPoint(m.TargetPosition);
                        shown = vp.z > 0f && vp.x >= 0f && vp.x <= 1f && vp.y >= 0f && vp.y <= 1f;
                        if (shown)
                        {
                            marker.Root.anchorMin = marker.Root.anchorMax = new Vector2(vp.x, vp.y);
                            marker.Root.anchoredPosition = Vector2.zero;
                            float altitude = (float)m.AltitudeMeters;
                            float seconds = m.SecondsToImpact;
                            int a = Mathf.RoundToInt(altitude);
                            int s = float.IsInfinity(seconds) || float.IsNaN(seconds) ? -1 : Mathf.RoundToInt(seconds);
                            if (a != marker.LastAltitude || s != marker.LastSeconds)
                            {
                                marker.LastAltitude = a;
                                marker.LastSeconds = s;
                                marker.Label.text = DetectedMeteorLabel(altitude, seconds);
                            }
                        }
                    }
                    marker.Shown = shown;
                    if (marker.Root.gameObject.activeSelf != shown) marker.Root.gameObject.SetActive(shown);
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
        }

        // ── 신규 방어시설 정보 패널 문구 (2차 4단계, 순수 함수) ──────────

        /// <summary>미사일 발사대 재장전 줄. remaining = 효율 100% 기준 남은 재장전 시간(초), 실제 남은 시간 = remaining / 효율</summary>
        public static string MissileReloadText(float remaining, float efficiency)
        {
            if (remaining <= 0f) return "재장전  장전 완료";
            if (efficiency <= 0f) return "재장전  정지 (전력 없음)  " + F(remaining) + "초 남음";
            return "재장전  " + (remaining / efficiency).ToString("0.0", Inv) + "초 남음";
        }

        /// <summary>레이저 빔 줄. 교전 중 = 사거리 안 표적이 있어 전력을 요구하는 중, 빔 = 실제로 나가는 중</summary>
        public static string LaserBeamText(bool engaging, bool beamActive, float damagePerSecond, float efficiency)
        {
            if (!engaging) return "빔  대기 (표적 없음)";
            if (!beamActive) return "빔  꺼짐 (전력 없음)";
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

        // ── 로켓 문구 (2차 8단계, 순수 함수) ─────────────────────────

        /// <summary>발사대를 바라볼 때의 탑승 안내. 예: "[E] 로켓 탑승" (이미 비행 중이면 "비행 중에는 탑승할 수 없습니다")</summary>
        public static string LaunchPadBoardText(bool flying)
        {
            return flying ? "비행 중에는 탑승할 수 없습니다" : "[E] 로켓 탑승 (목적지 선택)";
        }

        /// <summary>발사대 정보 패널의 비용 줄. 예: "발사 비용  150   비행 시간  20초"</summary>
        public static string LaunchPadCostText(int launchCost, float flightSeconds)
        {
            return "발사 비용  " + launchCost.ToString(Inv) + "   비행 시간  " + F(flightSeconds) + "초";
        }

        /// <summary>비행 중 한 줄. 예: "비행 중: 소행성 L1  12.3s"</summary>
        public static string RocketFlightText(string destinationName, float remainingSeconds)
        {
            return "비행 중: " + destinationName + "  " + Mathf.Max(0f, remainingSeconds).ToString("0.0", Inv) + "s";
        }

        /// <summary>목적지 선택 패널의 제목</summary>
        public const string RocketPanelTitleText = "로켓 목적지 선택";

        /// <summary>패널의 현재 천체 줄. 예: "현재 천체  행성"</summary>
        public static string RocketCurrentText(string currentBodyName)
        {
            return "현재 천체  " + currentBodyName;
        }

        /// <summary>
        /// 목적지 한 줄의 네 칸: [번호 + 천체 이름, 발사대 유무, 비행 시간, 비용]. 자원이 모자라면 줄 전체를 회색으로 하고 마지막 칸에 '자원 부족'을 덧붙인다 (선택할 수 없다).
        /// 예: ["[1]  행성", "발사대 있음", "20초", "비용 150"]
        /// </summary>
        public static string[] RocketRowCells(int number, string bodyName, bool hasPad, float flightSeconds, int cost, bool affordable)
        {
            string[] cells =
            {
                "[" + number.ToString(Inv) + "]  " + bodyName,
                hasPad ? "발사대 있음" : "발사대 없음",
                F(flightSeconds) + "초",
                "비용 " + cost.ToString(Inv) + (affordable ? "" : "  부족"),
            };
            if (!affordable)
            {
                for (int i = 0; i < cells.Length; i++) cells[i] = "<color=#6f7a83>" + cells[i] + "</color>";
            }
            return cells;
        }

        /// <summary>목적지 한 줄을 한 줄 글자로 이은 것 (칸 사이 세 칸 공백). 로그 · 테스트용이고 화면은 칸마다 글자 상자를 따로 쓴다.</summary>
        public static string RocketRowText(int number, string bodyName, bool hasPad, float flightSeconds, int cost, bool affordable)
        {
            return string.Join("   ", RocketRowCells(number, bodyName, hasPad, flightSeconds, cost, affordable));
        }

        /// <summary>패널 아래 안내 줄. 목적지가 있으면 "[1]~[N] 목적지 선택   Esc / 우클릭: 취소", 없으면 이유</summary>
        public static string RocketFooterText(int destinationCount, bool requireDestinationPad)
        {
            if (destinationCount <= 0)
            {
                return (requireDestinationPad ? "발사대가 있는 다른 천체가 없습니다" : "갈 수 있는 천체가 없습니다") + "   Esc / 우클릭: 취소";
            }
            return "숫자 키 1~" + destinationCount.ToString(Inv) + ": 목적지 선택   Esc / 우클릭: 취소";
        }

        /// <summary>
        /// 귀환 주의 줄 (순수 함수, 2차 8단계 수정 라운드 11): 발사하고 내리면 돌아올 자원이 모자랄 위험이 있는 줄 번호들(1부터)을 모아 한 줄로. 없으면 빈 문자열.
        /// 예: "주의 [2][3]: 남는 자원 50 으로는 귀환 불가 (귀환 발사 150, 발사대 없으면 +100)". 발사를 막지는 않는다.
        /// </summary>
        public static string RocketStrandWarningText(IReadOnlyList<int> rowNumbers, int remainingAfterLaunch, int launchCost, int launchPadCost)
        {
            if (rowNumbers == null || rowNumbers.Count == 0) return string.Empty;
            var sb = new System.Text.StringBuilder("주의 ");
            for (int i = 0; i < rowNumbers.Count; i++) sb.Append('[').Append(rowNumbers[i].ToString(Inv)).Append(']');
            sb.Append(": 남는 자원 ").Append(Mathf.Max(0, remainingAfterLaunch).ToString(Inv))
              .Append(" 으로는 귀환 불가 (귀환 발사 ").Append(launchCost.ToString(Inv))
              .Append(", 발사대 없으면 +").Append(launchPadCost.ToString(Inv)).Append(')');
            return sb.ToString();
        }

        void RefreshRocketPanel()
        {
            RocketSystem rockets = gm.Rockets;
            bool open = rockets != null && rockets.PanelOpen;
            if (rocketPanel.activeSelf != open) rocketPanel.SetActive(open);
            if (!open)
            {
                rocketPanelContent = string.Empty;
                return;
            }

            IReadOnlyList<RocketDestination> rows = rockets.RefreshDestinations();
            CelestialBody from = rockets.PanelFromBody;
            rocketTitleText.text = RocketPanelTitleText;
            rocketCurrentText.text = RocketCurrentText(from != null ? from.DisplayName : "-");

            var columns = new System.Text.StringBuilder[4];
            for (int c = 0; c < 4; c++) columns[c] = new System.Text.StringBuilder();
            var content = new System.Text.StringBuilder();
            content.Append(rocketTitleText.text).Append('\n').Append(rocketCurrentText.text);
            rocketRiskRows.Clear();
            for (int i = 0; i < rows.Count; i++)
            {
                RocketDestination d = rows[i];
                if (d.StrandRisk) rocketRiskRows.Add(i + 1);
                string[] cells = RocketRowCells(i + 1, d.Body.DisplayName, d.HasPad, d.FlightSeconds, d.Cost, d.Affordable);
                for (int c = 0; c < 4; c++)
                {
                    if (i > 0) columns[c].Append('\n');
                    columns[c].Append(cells[c]);
                }
                content.Append('\n').Append(string.Join("   ", cells));
            }
            for (int c = 0; c < 4; c++) rocketColumnTexts[c].text = columns[c].ToString();

            // 귀환 주의 줄 (있을 때만): 줄 아래, 안내 줄 위. 없으면 안내 줄 위치는 이전과 같다
            RocketConfig rc = gm.Config.rocket;
            string warning = RocketStrandWarningText(rocketRiskRows, gm.Wallet.Amount - rc.launchCost, rc.launchCost, gm.Config.build.launchPadCost);
            rocketWarningText.text = warning;
            bool hasWarning = warning.Length > 0;
            if (hasWarning) content.Append('\n').Append(warning);

            string footer = RocketFooterText(rows.Count, rc.requireDestinationPad);
            rocketFooterText.text = footer;
            content.Append('\n').Append(footer);
            rocketPanelContent = content.ToString();

            int shownRows = Mathf.Max(rows.Count, 1);
            float warningY = RocketRowsTop + shownRows * RocketRowPitch + 10f;
            ((RectTransform)rocketWarningText.transform).anchoredPosition = new Vector2(0f, -warningY);
            float footerY = RocketRowsTop + shownRows * RocketRowPitch + 14f + (hasWarning ? 36f : 0f);
            ((RectTransform)rocketFooterText.transform).anchoredPosition = new Vector2(0f, -footerY);
            rocketPanelRect.sizeDelta = new Vector2(RocketPanelWidth, footerY + 58f);
        }

        void RefreshPrompts()
        {
            string prompt = string.Empty;
            RocketSystem rockets = gm.Rockets;
            var aimedPad = interactor != null ? interactor.AimedBuilding as LaunchPad : null;
            if (gm.State == GameState.Playing && !gm.InputLive)
            {
                prompt = "화면을 클릭하면 조작이 재개됩니다";
            }
            else if (rockets != null && rockets.IsFlying)
            {
                // 2차 8단계: 비행 중 한 줄 (전역 HUD 개편은 10단계)
                prompt = RocketFlightText(rockets.ToBody != null ? rockets.ToBody.DisplayName : string.Empty, rockets.RemainingSeconds);
            }
            else if (rockets != null && rockets.PanelOpen)
            {
                prompt = string.Empty; // 목적지 선택 패널이 안내를 대신한다
            }
            else if (aimedPad != null && !aimedPad.IsDestroyed)
            {
                // E 키는 발사대를 바라보고 있을 때 탑승이 우선이다 (파편 줍기보다)
                prompt = LaunchPadBoardText(false) + "  (발사 비용 " + gm.Config.rocket.launchCost + ")";
            }
            else if (interactor != null && interactor.NearbyDebrisCount > 0)
            {
                prompt = "[E] 파편 줍기  (+" + interactor.NearbyDebrisAmount + ")";
            }
            promptText.text = prompt;
            toastText.text = gm.ToastVisible ? gm.ToastText : string.Empty;
        }

        void RefreshMenu()
        {
            bool open = build != null && build.MenuOpen;
            menuPanel.SetActive(open);
            if (!open) return;

            BuildConfig b = gm.Config.build;

            string hint;
            if (BuildController.TryKindOf(build.Tool, out _))
            {
                hint = build.LastPlacement.IsValid ? "좌클릭: 설치" : BuildController.Describe(build.LastPlacement.Result);
            }
            else if (build.Tool == BuildTool.Wire)
            {
                hint = build.WireFirst == null ? "좌클릭: 첫 번째 건물 선택" : "좌클릭: 두 번째 건물 선택 (이미 연결돼 있으면 끊김)";
            }
            else
            {
                hint = MenuSelectHint;
            }

            menuText.text = "<b><color=#" + UiKit.Hex(UiKit.Accent) + ">건설 메뉴</color></b>   [B] 닫기"
                + "\n" + MenuLine(build.Tool == BuildTool.Extractor, "1", "추출기      ", b.extractorCost)
                + "\n" + MenuLine(build.Tool == BuildTool.Turret, "2", "기관총 포탑  ", b.turretCost)
                + "\n" + Mark(build.Tool == BuildTool.Wire) + " [3]  전선 연결 / 끊기"
                + "\n" + MenuLine(build.Tool == BuildTool.MissileLauncher, "4", "미사일 발사대", b.missileLauncherCost)
                + "\n" + MenuLine(build.Tool == BuildTool.Laser, "5", "레이저      ", b.laserCost)
                + "\n" + MenuLine(build.Tool == BuildTool.ShieldGenerator, "6", "보호막 발생기", b.shieldGeneratorCost)
                + "\n" + MenuLine(build.Tool == BuildTool.Radar, "7", "레이더      ", b.radarCost)
                + "\n" + MenuLine(build.Tool == BuildTool.Pylon, "8", "송전탑      ", b.pylonCost)
                + "\n" + MenuLine(build.Tool == BuildTool.LaunchPad, "9", "로켓 발사대  ", b.launchPadCost)
                + "\n" + MenuLine(build.Tool == BuildTool.Transmitter, "0", "송신기      ", b.transmitterCost)
                + "\n" + MenuLine(build.Tool == BuildTool.Receiver, "-", "수신기      ", b.receiverCost)
                + "\n\n" + hint
                + "\n<color=#8aa4b3>우클릭: 취소</color>";
        }

        /// <summary>도구를 아무것도 들지 않았을 때의 건설 메뉴 안내 (숫자 키 1~9, 0, 마이너스)</summary>
        public const string MenuSelectHint = "1 ~ 9, 0, - 키로 도구 선택";

        /// <summary>건설 메뉴 한 줄: 선택 표시 + 번호 키 + 이름 + 비용 (자원이 모자라면 비용을 경고색으로). 10번째 도구의 키는 0, 11번째는 마이너스(-)</summary>
        string MenuLine(bool selected, string key, string paddedName, int cost)
        {
            bool affordable = gm.Wallet.CanAfford(cost);
            string open = affordable ? "" : "<color=#" + UiKit.Hex(UiKit.Warn) + ">";
            string close = affordable ? "" : "</color>";
            return Mark(selected) + " [" + key + "]  " + paddedName + "  비용 " + open + cost + close;
        }

        void RefreshGameOver()
        {
            bool over = gm.State == GameState.GameOver;
            gameOverPanel.SetActive(over);
            if (!over) return;

            GameStats s = gm.Stats;
            gameOverTitle.text = "GAME OVER";
            gameOverBody.text = "행성이 파괴되었습니다\n\n"
                + "웨이브 " + gm.Waves.WaveNumber + " 까지 버텼습니다\n"
                + "격추 " + s.MeteorsShotDown + "  ·  지표 충돌 " + s.MeteorImpacts + "  ·  파괴된 시설 " + s.BuildingsDestroyed
                + "\n\n<color=#" + UiKit.Hex(UiKit.Accent) + ">[R] 다시 시작</color>";
        }

        static string Mark(bool selected) => selected ? ">" : " ";

        static string F(float v) => v.ToString("0.#", Inv);
    }
}
