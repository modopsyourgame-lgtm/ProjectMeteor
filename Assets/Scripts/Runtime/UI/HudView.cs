using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectMeteor
{
    /// <summary>
    /// HUD. 자원량 / 전력망 생산·소비 / 행성 생명력 바 / 다음 웨이브까지 시간 / 카메라 모드 + 건설 메뉴, 조준 정보, 게임오버 화면.
    /// 캔버스를 코드로 만들어서 씬 파일이 단순하다.
    /// </summary>
    public sealed class HudView : MonoBehaviour
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // 조준 건물 정보 패널 크기(참조 해상도 1920x1080 기준 픽셀). 포탑은 줄이 하나 더 있고(조준 기준) 문구가 길어서 더 크다.
        static readonly Vector2 TargetPanelSize = new Vector2(470f, 132f);
        static readonly Vector2 TurretPanelSize = new Vector2(540f, 160f);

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

        public Canvas Canvas => canvas;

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
            RectTransform mp = UiKit.Panel(root, "BuildMenu", new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(24, 0), new Vector2(480, 346), UiKit.PanelColor); // 도구 6개 (2차 4단계에서 3개 -> 6개)
            menuPanel = mp.gameObject;
            menuText = UiKit.Label(mp, "MenuText", 22, TextAnchor.UpperLeft, UiKit.TextMain, 18, 14, 450, 322);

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
            RefreshGameOver();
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
            targetPanel.SetActive(b != null);
            if (b == null) return;

            bool defense = b is Turret || b is MissileLauncher || b is Laser || b is ShieldGenerator; // 줄이 하나 더 있는 방어시설 패널
            targetPanelRect.sizeDelta = defense ? TurretPanelSize : TargetPanelSize;
            PowerGrid g = b.Grid;
            string grid = g != null ? "전력망  생산 " + F(g.Production) + " / 소비 " + F(g.Consumption) : "전력망 없음";

            var extractor = b as Extractor;
            if (extractor != null)
            {
                EnergyConfig e = gm.Config.energy;
                targetText.text = "<b>" + extractor.DisplayName + "</b>  /  최대 Lv." + e.maxLevel
                    + "\n출력  " + F(extractor.Production) + "  (기본 " + F(extractor.BaseOutput) + " × 생명력 " + (gm.Planet.LifeRatio * 100f).ToString("0", Inv) + "%)"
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
            targetText.text = b.DisplayName;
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

        void RefreshPrompts()
        {
            string prompt = string.Empty;
            if (gm.State == GameState.Playing && !gm.PlayerControlActive)
            {
                prompt = "화면을 클릭하면 조작이 재개됩니다";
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
                hint = "1 ~ 6 으로 도구 선택";
            }

            menuText.text = "<b><color=#" + UiKit.Hex(UiKit.Accent) + ">건설 메뉴</color></b>   [B] 닫기"
                + "\n" + MenuLine(build.Tool == BuildTool.Extractor, 1, "추출기      ", b.extractorCost)
                + "\n" + MenuLine(build.Tool == BuildTool.Turret, 2, "기관총 포탑  ", b.turretCost)
                + "\n" + Mark(build.Tool == BuildTool.Wire) + " [3]  전선 연결 / 끊기"
                + "\n" + MenuLine(build.Tool == BuildTool.MissileLauncher, 4, "미사일 발사대", b.missileLauncherCost)
                + "\n" + MenuLine(build.Tool == BuildTool.Laser, 5, "레이저      ", b.laserCost)
                + "\n" + MenuLine(build.Tool == BuildTool.ShieldGenerator, 6, "보호막 발생기", b.shieldGeneratorCost)
                + "\n\n" + hint
                + "\n<color=#8aa4b3>우클릭: 취소</color>";
        }

        /// <summary>건설 메뉴 한 줄: 선택 표시 + 번호 + 이름 + 비용 (자원이 모자라면 비용을 경고색으로)</summary>
        string MenuLine(bool selected, int key, string paddedName, int cost)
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
