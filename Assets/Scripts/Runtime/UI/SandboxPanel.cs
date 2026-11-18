using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectMeteor
{
    /// <summary>
    /// F7 샌드박스(개발 도구) 모달. 개발 도구를 한곳에 모으고(비행 · 무한 자원 · 시간 배속 · 격자), 적 · 운석을 놓고, 자연 생성을 끄고, 플레이어를 무적으로 만든다.
    /// 설정 메뉴(<see cref="SettingsMenu"/>)와 같은 모달 규칙을 따른다: GM.Update 가 게임 입력보다 먼저 열고 닫아 클릭이 사격으로 새지 않게 하고,
    /// 별도 Overlay 캔버스에 둔다(HUD 배치 목록과 HUD 앞에 그리기 규칙에 걸리지 않게). 시간은 멈추지 않는다.
    /// 출시 빌드에서는 컴포넌트가 만들어지지 않고(GameManager), 열기 · 소환 · 스위치는 모두 <c>gm.Dev.Available</c> 에서 막힌다.
    /// </summary>
    public sealed class SandboxPanel : MonoBehaviour
    {
        static readonly Color WindowColor = new Color(.02f, .05f, .09f, 1f); // 불투명: 뒤의 HUD 글자가 비쳐 보이지 않게
        static readonly Color ButtonColor = new Color(.12f, .28f, .35f, 1f);
        static readonly Color SelectedColor = new Color(.18f, .55f, .62f, 1f);
        static readonly Color WarnButtonColor = new Color(.45f, .18f, .12f, 1f);
        const float WindowWidth = 860f, WindowHeight = 900f;

        GameManager gm;
        Canvas canvas;
        CursorLockMode savedLock;
        bool savedVisible, hasSavedCursor, releaseRequired, suspendedForMap;
        int tab;
        GameObject[] tabRoots = new GameObject[3];
        Button[] tabButtons = new Button[3];
        Image[] tabImages = new Image[3];
        Text status;

        // 일반 · 환경
        Text flightLabel, infiniteLabel, gridLabel, multiplierLabel, nativeLabel, invasionLabel, meteorLabel, invincibleLabel;
        // 적
        SandboxActor actor = SandboxActor.Spider;
        SandboxPlace enemyPlace = SandboxPlace.Aim;
        Image[] actorImages = new Image[8];
        Image[] enemyPlaceImages = new Image[3];
        SandboxField countField, enemyAheadField, enemyHpField, enemyDamageField;
        Text enemyNote;
        // 운석
        MeteorSize meteorSize = MeteorSize.Small;
        SandboxPlace meteorPlace = SandboxPlace.Aim;
        Image[] sizeImages = new Image[3];
        Image[] meteorPlaceImages = new Image[3];
        SandboxField diameterField, secondsField, meteorAheadField, meteorHpField, meteorRadiusField;

        public bool IsOpen { get; private set; }
        public bool IsSuspendedForMap => suspendedForMap;
        public int TabIndex => tab;
        public Canvas Canvas => canvas;
        /// <summary>패널 창의 사각형 (스크린샷 시험이 화소 영역과 글자 넘침을 본다). 처음 열기 전에는 null.</summary>
        public RectTransform WindowRect { get; private set; }
        public string StatusText => status != null ? status.text : string.Empty;

        /// <summary>시험용: 패널 캔버스를 카메라 공간으로 옮겨 렌더 대상(RenderTexture)에 그릴 수 있게 한다 (설정 메뉴와 같은 방식).</summary>
        public void AttachToCamera(Camera camera)
        {
            if (canvas == null) return;
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = .4f;
        }
        /// <summary>닫는 클릭이 사격 · 채집으로 새지 않게 막는다 (가방 · 지도와 같은 래치).</summary>
        public bool BlocksToolAction => IsOpen || releaseRequired;

        // 시험 훅
        public Button FlightButton { get; private set; }
        public Button InfiniteButton { get; private set; }
        public Button GridButton { get; private set; }
        public Button MultiplierDownButton { get; private set; }
        public Button MultiplierUpButton { get; private set; }
        public Button NativeButton { get; private set; }
        public Button InvasionButton { get; private set; }
        public Button MeteorEventButton { get; private set; }
        public Button InvincibleButton { get; private set; }
        public Button ClearButton { get; private set; }
        public Button SpawnEnemyButton { get; private set; }
        public Button DropMeteorButton { get; private set; }
        public Button CloseButton { get; private set; }
        public Button[] ActorButtons { get; } = new Button[8];
        public Button[] DefenseButtons { get; } = new Button[3];
        public Button[] EnemyPlaceButtons { get; } = new Button[3];
        public Button[] SizeButtons { get; } = new Button[3];
        public Button[] MeteorPlaceButtons { get; } = new Button[3];
        public SandboxField CountField => countField;
        public SandboxField EnemyAheadField => enemyAheadField;
        public SandboxField EnemyHpField => enemyHpField;
        public SandboxField EnemyDamageField => enemyDamageField;
        public SandboxField DiameterField => diameterField;
        public SandboxField SecondsField => secondsField;
        public SandboxField MeteorAheadField => meteorAheadField;
        public SandboxField MeteorHpField => meteorHpField;
        public SandboxField MeteorRadiusField => meteorRadiusField;

        public void Init(GameManager manager) { gm = manager; }

        bool Usable => gm != null && gm.Dev != null && gm.Dev.Available && gm.State == GameState.Playing;

        // ── 입력 ────────────────────────────────────────────────

        /// <summary>GameManager.Update 가 부른다 (우선순위 F10 > F7 > M > I). 이 프레임 입력을 썼으면 true.</summary>
        public bool HandleInput()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (suspendedForMap) return false; // 지도에서 위치를 고르는 중에는 지도가 입력을 맡는다
            if (GameInput.SandboxTogglePressed)
            {
                if (IsOpen) Close(); else Open();
                return true;
            }
            if (!IsOpen) return false;
            if (!Usable) { Close(); return false; }
            if (GameInput.UnlockCursorPressed) Close();
            return true;
#else
            return false;
#endif
        }

        void Update()
        {
            if (releaseRequired && !GameInput.FireHeld) releaseRequired = false;
        }

        void LateUpdate()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // 줄 선 운석은 모든 Update 뒤에 만든다 (행성 자전 보정이 정확해지는 순서, SandboxSpawner.QueueMeteor 참고)
            if (gm != null && gm.Sandbox != null) gm.Sandbox.FlushQueued();
            if (IsOpen) Refresh();
#endif
        }

        // ── 열기 · 닫기 ─────────────────────────────────────────

        public bool Open()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (IsOpen || suspendedForMap || !Usable) return false;
            gm.InventoryUi?.Close();
            if (gm.MapUi != null) gm.MapUi.Close();
            if (gm.ModalOpen) return false;
            if (canvas == null) BuildUi();
            Show(false);
            return true;
#else
            return false;
#endif
        }

        void Show(bool resume)
        {
            if (!resume)
            {
                savedLock = gm.CursorControl.LockState; savedVisible = gm.CursorControl.Visible; hasSavedCursor = true;
                if (gm.Player != null)
                {
                    gm.Player.GetComponent<BuildController>()?.CloseMenu();
                    gm.Player.GetComponent<GatheringController>()?.CancelForUi();
                }
            }
            IsOpen = gm.ModalOpen = true;
            suspendedForMap = false;
            gm.UnlockCursor();
            gm.ConsumeUiInput();
            canvas.gameObject.SetActive(true);
            Refresh();
        }

        public void Close()
        {
            if (!IsOpen && !suspendedForMap) return;
            bool wasOpen = IsOpen;
            IsOpen = false; suspendedForMap = false;
            releaseRequired = GameInput.FireHeld;
            if (canvas != null) canvas.gameObject.SetActive(false);
            if (gm == null) return;
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            if (wasOpen) gm.ModalOpen = false;
            gm.ConsumeUiInput();
            if (!hasSavedCursor) return;
            hasSavedCursor = false;
            if (savedLock == CursorLockMode.Locked && gm.State == GameState.Playing) gm.LockCursor();
            else { gm.CursorControl.LockState = savedLock; gm.CursorControl.Visible = savedVisible; }
        }

        void OnDisable() => Close();

        // 지도에서 위치를 고르는 동안 패널을 내려 둔다 (지도는 ModalOpen 이면 못 연다). 커서 복원 정보는 그대로 들고 있는다.
        void Suspend()
        {
            IsOpen = false; suspendedForMap = true;
            gm.ModalOpen = false;
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            canvas.gameObject.SetActive(false);
        }

        void Resume()
        {
            if (!suspendedForMap) return;
            if (!Usable) { Close(); return; }
            Show(true);
        }

        // ── 소환 ────────────────────────────────────────────────

        void SetStatus(string message)
        {
            if (status != null) status.text = message ?? string.Empty;
        }

        // 위치를 구한 뒤 then 을 부른다. 지도 모드는 지도를 열어 한 점을 고르게 하고 그 결과로 then 을 부른다 (취소하면 패널만 돌아온다).
        void Place(SandboxPlace place, SandboxField aheadField, Action<SandboxSpot> then)
        {
            if (!Usable) { SetStatus("개발 도구를 쓸 수 없습니다"); return; }
            if (place == SandboxPlace.Map)
            {
                if (gm.MapUi == null) { SetStatus("지도를 열 수 없습니다"); return; }
                Suspend();
                bool started = gm.MapUi.BeginPick(
                    (body, local) => { Resume(); if (IsOpen) then(gm.Sandbox.SpotFromMap(body, local)); },
                    () => { Resume(); if (IsOpen) SetStatus("지도 선택을 취소했습니다"); });
                if (!started) { Resume(); SetStatus("지도를 열 수 없습니다"); }
                return;
            }
            float meters = 10f;
            if (place == SandboxPlace.Ahead && !SandboxMath.TryParseRequired(aheadField.Value.Length == 0 ? "10" : aheadField.Value, 0f, SandboxMath.MaxAheadMeters, out meters))
            {
                SetStatus("내 앞 거리는 0~" + SandboxMath.MaxAheadMeters.ToString("0", CultureInfo.InvariantCulture) + " 사이의 숫자로 입력하세요");
                return;
            }
            if (!gm.Sandbox.TryResolveSpot(place, meters, out SandboxSpot spot, out string message)) { SetStatus(message); return; }
            then(spot);
        }

        void OnSpawnActors()
        {
            if (!SandboxMath.TryParseRequired(countField.Value.Length == 0 ? "1" : countField.Value, 1f, SandboxMath.MaxSpawnCount, out float countValue))
            { SetStatus("수량은 1~" + SandboxMath.MaxSpawnCount + " 사이의 숫자로 입력하세요"); return; }
            if (!SandboxMath.TryParseOptional(enemyHpField.Value, 0.01f, 1e7f, out float? hitPoints)) { SetStatus("체력은 0.01 이상의 숫자로 입력하거나 비워 두세요"); return; }
            if (!SandboxMath.TryParseOptional(enemyDamageField.Value, 0f, 1e7f, out float? damage)) { SetStatus("공격력은 0 이상의 숫자로 입력하거나 비워 두세요"); return; }
            int count = Mathf.RoundToInt(countValue);
            SandboxActor kind = actor;
            Place(enemyPlace, enemyAheadField, spot => SetStatus(gm.Sandbox.SpawnActors(kind, count, spot, hitPoints, damage).Message));
        }

        void OnDropMeteor()
        {
            if (!SandboxMath.TryParseOptional(diameterField.Value, SandboxMath.MinMeteorDiameter, SandboxMath.MaxMeteorDiameter, out float? diameter))
            { SetStatus("지름은 " + SandboxMath.MinMeteorDiameter.ToString("0.#", CultureInfo.InvariantCulture) + "~" + SandboxMath.MaxMeteorDiameter.ToString("0", CultureInfo.InvariantCulture) + "m 사이의 숫자로 입력하거나 비워 두세요"); return; }
            if (!SandboxMath.TryParseOptional(secondsField.Value, SandboxMath.MinMeteorSeconds, SandboxMath.MaxMeteorSeconds, out float? seconds))
            { SetStatus("착탄까지 시간은 " + SandboxMath.MinMeteorSeconds.ToString("0.#", CultureInfo.InvariantCulture) + "~" + SandboxMath.MaxMeteorSeconds.ToString("0", CultureInfo.InvariantCulture) + "초 사이의 숫자로 입력하거나 비워 두세요"); return; }
            if (!SandboxMath.TryParseOptional(meteorHpField.Value, 0.01f, 1e7f, out float? hitPoints)) { SetStatus("체력은 0.01 이상의 숫자로 입력하거나 비워 두세요"); return; }
            if (!SandboxMath.TryParseOptional(meteorRadiusField.Value, 0f, 1e5f, out float? damageRadius)) { SetStatus("피해 반경은 0 이상의 숫자로 입력하거나 비워 두세요"); return; }
            MeteorSize size = meteorSize;
            Place(meteorPlace, meteorAheadField, spot =>
            {
                SandboxResult queued = gm.Sandbox.QueueMeteor(size, diameter, seconds, spot, hitPoints, damageRadius);
                SetStatus(queued.Message);
            });
        }

        // ── 화면 갱신 ───────────────────────────────────────────

        static string OnOff(bool on) => on ? "켜짐" : "꺼짐";

        void Refresh()
        {
            if (canvas == null || gm == null || gm.Dev == null) return;
            flightLabel.text = "비행 [F5]   " + OnOff(gm.Dev.FlightEnabled);
            infiniteLabel.text = "무한 자원 [F6]   " + OnOff(gm.Dev.InfiniteResourcesEnabled);
            gridLabel.text = "행성 격자   " + OnOff(gm.Dev.PlanetGridEnabled);
            multiplierLabel.text = "시간 배속  x" + (gm.Sim != null ? gm.Sim.Multiplier : 1);
            nativeLabel.text = "토착 생물 자연 생성   " + OnOff(gm.Dev.NaturalSpawnEnabled(SandboxSwitch.NativeSpawns));
            invasionLabel.text = "우주 침공 자연 생성   " + OnOff(gm.Dev.NaturalSpawnEnabled(SandboxSwitch.InvasionSpawns));
            meteorLabel.text = "운석 이벤트 자연 생성   " + OnOff(gm.Dev.NaturalSpawnEnabled(SandboxSwitch.MeteorEvents));
            invincibleLabel.text = "플레이어 무적   " + OnOff(gm.Dev.PlayerInvincible);
            for (int i = 0; i < 3; i++) tabImages[i].color = i == tab ? SelectedColor : ButtonColor;
            for (int i = 0; i < actorImages.Length; i++) actorImages[i].color = i == (int)actor ? SelectedColor : ButtonColor;
            for (int i = 0; i < 3; i++)
            {
                enemyPlaceImages[i].color = i == (int)enemyPlace ? SelectedColor : ButtonColor;
                meteorPlaceImages[i].color = i == (int)meteorPlace ? SelectedColor : ButtonColor;
                sizeImages[i].color = i == (int)meteorSize ? SelectedColor : ButtonColor;
            }
        }

        public void ShowTab(int index)
        {
            tab = Mathf.Clamp(index, 0, 2);
            for (int i = 0; i < 3; i++) tabRoots[i].SetActive(i == tab);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            Refresh();
        }

        void SelectActor(SandboxActor value)
        {
            actor = value;
            EnemyConfig enemy = gm.Config.enemy;
            string hp, dmg, note;
            switch (value)
            {
                case SandboxActor.InvasionShip:
                    hp = Num(gm.Config.invasion.hitPoints); dmg = "기본";
                    note = "체력 = 선체(하강 중에만 피해를 받음), 공격력 = 내려오는 병력의 피해. 수량 1척당 로봇 + 드론이 내립니다.";
                    break;
                case SandboxActor.Nest:
                    hp = Num(gm.Config.nest.hitPoints); dmg = "없음";
                    note = "둥지는 공격하지 않고 번식도 하지 않는 표적입니다 (공격력 칸은 쓰이지 않음).";
                    break;
                default:
                    EnemyArchetypeConfig settings = gm.Sandbox.ActorSettings(value);
                    hp = Num(settings.hitPoints); dmg = Num(settings.damage);
                    note = "비워 두면 기본값을 씁니다. 활성 적 한도는 " + enemy.maxActive + "마리입니다.";
                    break;
            }
            enemyHpField.SetHint("기본 " + hp); enemyDamageField.SetHint("기본 " + dmg);
            enemyNote.text = note;
            Refresh();
        }

        void SelectSize(MeteorSize value)
        {
            meteorSize = value;
            MeteorConfig settings = gm.Config.GetMeteor(value);
            diameterField.SetHint("기본 " + Num(settings.visualRadius * 2f));
            meteorHpField.SetHint("기본 " + Num(settings.health));
            meteorRadiusField.SetHint("기본 " + Num(settings.damageRadius));
            secondsField.SetHint("기본 " + Mathf.RoundToInt((gm.Config.wave.spawnAltitude - settings.visualRadius) / Mathf.Max(0.01f, settings.fallSpeed))); // 기본 낙하 시간(초)
            Refresh();
        }

        static string Num(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);

        // ── 화면 만들기 ─────────────────────────────────────────

        void BuildUi()
        {
            var go = new GameObject("Sandbox Canvas", typeof(RectTransform)); go.transform.SetParent(transform, false);
            canvas = go.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 150;
            go.AddComponent<GraphicRaycaster>();
            var scaler = go.AddComponent<HudCanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080); scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight; scaler.matchWidthOrHeight = .5f;
            // 창은 오른쪽에 붙여 왼쪽 · 가운데의 십자선과 월드가 보이게 한다 (조준점 소환).
            // 화면 오른쪽, 위 HUD 상태 패널 아래(위에서 120 ~ 1020)에 둔다. 왼쪽 · 가운데의 십자선과 월드가 보인다 (조준점 소환).
            RectTransform window = UiKit.Panel(canvas.transform, "Window", new Vector2(1f, .5f), new Vector2(1f, .5f), new Vector2(-30f, -30f), new Vector2(WindowWidth, WindowHeight), WindowColor);
            window.GetComponent<Image>().raycastTarget = true;
            WindowRect = window;
            UiKit.Label(window, "Title", 30, TextAnchor.MiddleLeft, UiKit.Accent, 30, 14, 560, 48).text = "샌드박스  (개발 도구)";
            CloseButton = MakeButton(window, "Close", "닫기 [F7 / Esc]", 590, 14, 240, 48, Close, out _);
            string[] tabNames = { "일반 · 환경", "적 소환", "운석 소환" };
            for (int i = 0; i < 3; i++)
            {
                int index = i;
                tabButtons[i] = MakeButton(window, "Tab" + i, tabNames[i], 30 + i * 270, 74, 260, 48, () => ShowTab(index), out _);
                tabImages[i] = tabButtons[i].GetComponent<Image>();
            }
            for (int i = 0; i < 3; i++)
            {
                RectTransform root = UiKit.Rect(window, "TabContent" + i, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, -136), new Vector2(WindowWidth, WindowHeight - 220));
                tabRoots[i] = root.gameObject;
            }
            BuildGeneral(tabRoots[0].transform);
            BuildEnemy(tabRoots[1].transform);
            BuildMeteor(tabRoots[2].transform);
            status = UiKit.Label(window, "Status", 20, TextAnchor.MiddleLeft, UiKit.Good, 30, WindowHeight - 76, WindowWidth - 60, 56);
            status.supportRichText = false;
            status.horizontalOverflow = HorizontalWrapMode.Wrap;
            gm.EnsureUiEventSystem();
            SelectActor(actor);
            SelectSize(meteorSize);
            ShowTab(0);
        }

        Button MakeButton(Transform parent, string name, string text, float x, float y, float w, float h, Action onClick, out Text label)
        {
            RectTransform rt = UiKit.Panel(parent, name, new Vector2(0, 1), new Vector2(0, 1), new Vector2(x, -y), new Vector2(w, h), ButtonColor);
            Image image = rt.GetComponent<Image>(); image.raycastTarget = true;
            var button = rt.gameObject.AddComponent<Button>(); button.targetGraphic = image;
            ColorBlock colors = button.colors; colors.normalColor = Color.white; colors.highlightedColor = new Color(1.2f, 1.2f, 1.2f, 1f); colors.pressedColor = new Color(.8f, .8f, .8f, 1f); colors.selectedColor = Color.white;
            button.colors = colors;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            label = UiKit.Label(rt, "Text", 22, TextAnchor.MiddleCenter, Color.white, 0, 0, w, h);
            label.supportRichText = false; label.text = text;
            button.onClick.AddListener(() => onClick());
            return button;
        }

        Text Section(Transform parent, string text, float y)
        {
            Text t = UiKit.Label(parent, "Section", 22, TextAnchor.MiddleLeft, UiKit.Accent, 30, y, WindowWidth - 60, 36);
            t.text = text;
            return t;
        }

        void BuildGeneral(Transform root)
        {
            Section(root, "개발 도구  (키 F5 · F6 · [ ] 는 그대로 쓸 수 있습니다)", 0);
            FlightButton = MakeButton(root, "Flight", "", 30, 40, 400, 52, () => { gm.Dev.TrySetFlight(!gm.Dev.FlightEnabled); Refresh(); }, out flightLabel);
            InfiniteButton = MakeButton(root, "Infinite", "", 430, 40, 400, 52, () => { gm.Dev.TrySetInfiniteResources(!gm.Dev.InfiniteResourcesEnabled); Refresh(); }, out infiniteLabel);
            GridButton = MakeButton(root, "Grid", "", 30, 100, 400, 52, () => { if (gm.Dev.Available) gm.Dev.SetPlanetGrid(!gm.Dev.PlanetGridEnabled); Refresh(); }, out gridLabel);
            MultiplierDownButton = MakeButton(root, "MultDown", "◀", 430, 100, 60, 52, () => { if (gm.Dev.Available && gm.Sim != null) gm.Sim.StepMultiplier(-1); Refresh(); }, out _);
            UiKit.Panel(root, "MultBack", new Vector2(0, 1), new Vector2(0, 1), new Vector2(494, -100), new Vector2(276, 52), new Color(.06f, .12f, .17f, 1f));
            multiplierLabel = UiKit.Label(root, "MultLabel", 22, TextAnchor.MiddleCenter, Color.white, 494, 100, 276, 52);
            MultiplierUpButton = MakeButton(root, "MultUp", "▶", 774, 100, 56, 52, () => { if (gm.Dev.Available && gm.Sim != null) gm.Sim.StepMultiplier(1); Refresh(); }, out _);

            Section(root, "환경", 176);
            NativeButton = MakeButton(root, "Native", "", 30, 216, 400, 52, () => { gm.Dev.TrySetNaturalSpawn(SandboxSwitch.NativeSpawns, !gm.Dev.NaturalSpawnEnabled(SandboxSwitch.NativeSpawns)); Refresh(); }, out nativeLabel);
            InvasionButton = MakeButton(root, "Invasion", "", 430, 216, 400, 52, () => { gm.Dev.TrySetNaturalSpawn(SandboxSwitch.InvasionSpawns, !gm.Dev.NaturalSpawnEnabled(SandboxSwitch.InvasionSpawns)); Refresh(); }, out invasionLabel);
            MeteorEventButton = MakeButton(root, "MeteorEvents", "", 30, 276, 400, 52, () => { gm.Dev.TrySetNaturalSpawn(SandboxSwitch.MeteorEvents, !gm.Dev.NaturalSpawnEnabled(SandboxSwitch.MeteorEvents)); Refresh(); }, out meteorLabel);
            InvincibleButton = MakeButton(root, "Invincible", "", 430, 276, 400, 52, () => { gm.Dev.TrySetPlayerInvincible(!gm.Dev.PlayerInvincible); Refresh(); }, out invincibleLabel);
            ClearButton = MakeButton(root, "Clear", "소환물 모두 지우기  (이 패널이 만든 적 · 운석 · 우주선 · 둥지)", 30, 352, 800, 56, () => { gm.Sandbox.ClearSpawned(); SetStatus(gm.Sandbox.LastMessage); }, out Text clearLabel);
            clearLabel.color = Color.white;
            ClearButton.GetComponent<Image>().color = WarnButtonColor;
            Text note = UiKit.Label(root, "Note", 18, TextAnchor.UpperLeft, UiKit.Dim, 30, 428, WindowWidth - 60, 130);
            note.supportRichText = false; note.horizontalOverflow = HorizontalWrapMode.Wrap;
            note.text = "· 자연 생성을 끄면 새로 생기는 것만 멈춥니다. 이미 떠 있는 우주선은 계속 내려옵니다.\n· 플레이어 무적은 적 · 방사능 · 우주선 파괴로 받는 피해를 막습니다 (본부 · 행성 체력은 그대로).\n· 이 창은 개발 빌드와 에디터에서만 열리며, 자동 측정 · 밸런스 시험에서는 잠깁니다.";
            Section(root, "본부 방어 배치", 566);
            string[] defenses = { "방어 없음", "포탑 1기", "기본 방어" };
            for (int i = 0; i < defenses.Length; i++)
            {
                SandboxDefensePreset preset = (SandboxDefensePreset)i;
                DefenseButtons[i] = MakeButton(root, "Defense" + i, defenses[i], 30 + i * 270, 604, 260, 48,
                    () => SetStatus(gm.Sandbox.ApplyDefensePreset(preset).Message), out _);
            }
        }

        void BuildEnemy(Transform root)
        {
            Section(root, "종류", 0);
            for (int i = 0; i < ActorButtons.Length; i++)
            {
                int index = i;
                SandboxActor value = (SandboxActor)i;
                ActorButtons[i] = MakeButton(root, "Actor" + i, SandboxSpawner.Name(value), 30 + (i % 4) * 202, 40 + (i / 4) * 58, 194, 50, () => SelectActor((SandboxActor)index), out _);
                actorImages[i] = ActorButtons[i].GetComponent<Image>();
            }
            UiKit.Label(root, "CountLabel", 22, TextAnchor.MiddleLeft, UiKit.TextMain, 30, 166, 150, 44).text = "수량";
            countField = SandboxField.Create(root, "Count", 180, 166, 150, 44, "1");
            countField.MaxLength = 4;
            BuildPlaceRow(root, 226, enemyPlaceImages, EnemyPlaceButtons, p => { enemyPlace = p; Refresh(); }, out enemyAheadField);
            UiKit.Label(root, "HpLabel", 22, TextAnchor.MiddleLeft, UiKit.TextMain, 30, 386, 240, 44).text = "체력 (비우면 기본)";
            enemyHpField = SandboxField.Create(root, "Hp", 270, 386, 190, 44, "기본");
            UiKit.Label(root, "DmgLabel", 22, TextAnchor.MiddleLeft, UiKit.TextMain, 480, 386, 150, 44).text = "공격력";
            enemyDamageField = SandboxField.Create(root, "Damage", 630, 386, 200, 44, "기본");
            enemyNote = UiKit.Label(root, "Note", 18, TextAnchor.UpperLeft, UiKit.Dim, 30, 444, WindowWidth - 60, 90);
            enemyNote.supportRichText = false; enemyNote.horizontalOverflow = HorizontalWrapMode.Wrap;
            SpawnEnemyButton = MakeButton(root, "Spawn", "소환", 30, 556, 800, 60, OnSpawnActors, out Text spawnLabel);
            spawnLabel.fontSize = 26;
        }

        void BuildMeteor(Transform root)
        {
            Section(root, "크기 (기본값 묶음과 모델을 고릅니다)", 0);
            string[] names = { "소형", "중형", "대형" };
            for (int i = 0; i < 3; i++)
            {
                int index = i;
                SizeButtons[i] = MakeButton(root, "Size" + i, names[i], 30 + i * 270, 40, 260, 50, () => SelectSize((MeteorSize)index), out _);
                sizeImages[i] = SizeButtons[i].GetComponent<Image>();
            }
            UiKit.Label(root, "DiameterLabel", 22, TextAnchor.MiddleLeft, UiKit.TextMain, 30, 108, 250, 44).text = "지름 m (비우면 기본)";
            diameterField = SandboxField.Create(root, "Diameter", 280, 108, 170, 44, "기본");
            UiKit.Label(root, "SecondsLabel", 22, TextAnchor.MiddleLeft, UiKit.TextMain, 470, 108, 200, 44).text = "착탄까지 초";
            secondsField = SandboxField.Create(root, "Seconds", 670, 108, 160, 44, "기본");
            BuildPlaceRow(root, 176, meteorPlaceImages, MeteorPlaceButtons, p => { meteorPlace = p; Refresh(); }, out meteorAheadField);
            UiKit.Label(root, "HpLabel", 22, TextAnchor.MiddleLeft, UiKit.TextMain, 30, 336, 240, 44).text = "체력 (비우면 기본)";
            meteorHpField = SandboxField.Create(root, "Hp", 270, 336, 190, 44, "기본");
            UiKit.Label(root, "RadiusLabel", 22, TextAnchor.MiddleLeft, UiKit.TextMain, 480, 336, 150, 44).text = "피해 반경 m";
            meteorRadiusField = SandboxField.Create(root, "Radius", 630, 336, 200, 44, "기본");
            Text note = UiKit.Label(root, "Note", 18, TextAnchor.UpperLeft, UiKit.Dim, 30, 394, WindowWidth - 60, 150);
            note.supportRichText = false; note.horizontalOverflow = HorizontalWrapMode.Wrap;
            note.text = "· 착탄까지 시간을 넣으면 그 시간에 땅에 닿도록 생성 높이와 낙하 속도를 정합니다 (기본 속도로 맞으면 높이만, 높이 상한 8000m를 넘으면 속도를 낮춤).\n· 지름은 보이는 크기와 충돌 크기를 함께 정합니다. 시간은 게임 시간이라 배속 중에는 실제 시간보다 짧습니다.\n· 운석은 행성에만 떨어집니다. 지도 모드는 소행성을 고르면 거부합니다.";
            DropMeteorButton = MakeButton(root, "Drop", "운석 떨어뜨리기", 30, 560, 800, 60, OnDropMeteor, out Text dropLabel);
            dropLabel.fontSize = 26;
        }

        void BuildPlaceRow(Transform root, float y, Image[] images, Button[] buttons, Action<SandboxPlace> select, out SandboxField aheadField)
        {
            UiKit.Label(root, "PlaceLabel", 22, TextAnchor.MiddleLeft, UiKit.Accent, 30, y, 760, 36).text = "위치";
            string[] names = { "조준점", "내 앞", "지도에서 클릭" };
            for (int i = 0; i < 3; i++)
            {
                int index = i;
                buttons[i] = MakeButton(root, "Place" + i, names[i], 30 + i * 270, y + 40, 260, 50, () => select((SandboxPlace)index), out _);
                images[i] = buttons[i].GetComponent<Image>();
            }
            UiKit.Label(root, "AheadLabel", 22, TextAnchor.MiddleLeft, UiKit.TextMain, 30, y + 100, 300, 44).text = "내 앞 거리 m (기본 10)";
            aheadField = SandboxField.Create(root, "Ahead", 330, y + 100, 150, 44, "10");
        }
    }
}
