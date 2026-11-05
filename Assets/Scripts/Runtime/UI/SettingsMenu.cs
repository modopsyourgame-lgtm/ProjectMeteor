using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectMeteor
{
    /// <summary>F10 설정 모달. GM.Update가 게임 입력보다 먼저 열고 닫아 클릭이 사격/커서 잠금으로 새지 않게 한다.</summary>
    public sealed class SettingsMenu : MonoBehaviour
    {
        GameManager gm;
        Canvas canvas;
        Text flashLabel, shakeLabel, effectsLabel;
        Text planetGridLabel, mapRotationLabel, altitudeHoldLabel;
        float previousTimeScale;
        CursorLockMode previousLock;
        bool previousVisible;
        public EffectPreferences Preferences { get; private set; }
        public bool IsOpen { get; private set; }
        public Slider FlashSlider { get; private set; }
        public Slider ShakeSlider { get; private set; }
        /// <summary>9차 4단계: 효과음 음량 슬라이더 (0~100%). 전투 소리 · 권총 명중음 · 핵 사이렌과 폭발음에 곱해지고 저장된다</summary>
        public Slider EffectsSlider { get; private set; }
        public Canvas Canvas => canvas;
        public Button CloseButton { get; private set; }
        public Button PlanetGridButton { get; private set; }
        /// <summary>9차 3단계: 지도 끌기 회전 방향을 예전 쪽으로 되돌리는 토글 (출시 빌드에도 있고 PlayerPrefs 에 저장된다)</summary>
        public Button MapRotationButton { get; private set; }
        public const string MapRotationOffText = "지도 회전 반전   꺼짐", MapRotationOnText = "지도 회전 반전   켜짐";
        /// <summary>9차 6단계: 우주선 비행 옵션 (고도 자동 유지). [C] 키와 같은 값을 바꾸고 PlayerPrefs 에 저장된다 (출시 빌드에도 있다)</summary>
        public FlightPreferences Flight { get; private set; }
        public Button AltitudeHoldButton { get; private set; }
        public const string AltitudeHoldOffText = "우주선 고도 자동 유지   꺼짐", AltitudeHoldOnText = "우주선 고도 자동 유지   켜짐";
        public void Init(GameManager manager, string prefix = EffectPreferences.DefaultPrefix)
        {
            gm = manager; Preferences = new EffectPreferences(gm.Config.accessibility, prefix);
            Flight = new FlightPreferences(gm.Config.spaceship, prefix);
            Apply();
        }
        public bool HandleInput()
        {
            if (GameInput.SettingsPressed)
            {
                if (IsOpen) Close(); else Open();
                return true;
            }
            if (!IsOpen) return false;
            if (GameInput.UnlockCursorPressed) Close();
            return true;
        }
        public void Open()
        {
            gm.InventoryUi?.Close();
            if (gm.MapUi != null) gm.MapUi.Close();
            if (IsOpen || gm.ModalOpen) return;
            if (canvas == null) BuildUi();
            previousTimeScale = Time.timeScale; previousLock = gm.CursorControl.LockState; previousVisible = gm.CursorControl.Visible;
            IsOpen = gm.ModalOpen = true; Time.timeScale = 0; gm.UnlockCursor();
            gm.ConsumeUiInput();
            if (gm.Player != null) gm.Player.GetComponent<BuildController>()?.CloseMenu();
            canvas.gameObject.SetActive(true);
            Refresh();
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(FlashSlider.gameObject);
        }
        public void Close()
        {
            if (!IsOpen) return;
            Preferences.Save(); Flight?.Save(); IsOpen = false; Time.timeScale = previousTimeScale;
            if (gm != null) gm.ConsumeUiInput();
            if (gm != null) gm.ModalOpen = false;
            if (canvas != null) canvas.gameObject.SetActive(false);
            if (gm == null) return;
            if (previousLock == CursorLockMode.Locked && gm.State == GameState.Playing) gm.LockCursor();
            else { gm.CursorControl.LockState = previousLock; gm.CursorControl.Visible = previousVisible; }
        }
        public void SetStrengths(float flash, float shake)
        {
            Preferences.Set(flash, shake); Apply(); Refresh();
        }
        /// <summary>9차 4단계: 효과음 음량 (0~1). 바로 적용되고 닫을 때 저장된다.</summary>
        public void SetEffectsVolume(float volume)
        {
            Preferences.SetEffects(volume); Apply(); Refresh();
        }
        void Apply()
        {
            CombatAudio.SetUserVolume(Preferences.Effects);   // 정적 값이라 세계가 새로 만들어질 때마다 여기서 다시 넣는다 (전투 소리 재생기 · 권총 명중음 · 사이렌이 읽는다)
            var fx = NukeEffects.Instance;
            if (fx == null) return;
            fx.FlashStrength = Preferences.Flash; fx.ShakeStrength = Preferences.Shake;
            fx.Tick(0); // 0% 선택은 다음 프레임을 기다리지 않고 현재 섬광/진동도 즉시 끈다.
        }
        void Refresh()
        {
            if (canvas == null) return;
            FlashSlider.SetValueWithoutNotify(Preferences.Flash * 100);
            ShakeSlider.SetValueWithoutNotify(Preferences.Shake * 100);
            flashLabel.text = "섬광 세기  " + Mathf.RoundToInt(Preferences.Flash * 100) + "%";
            shakeLabel.text = "화면 진동 세기  " + Mathf.RoundToInt(Preferences.Shake * 100) + "%";
            EffectsSlider.SetValueWithoutNotify(Preferences.Effects * 100);
            effectsLabel.text = "효과음 음량  " + Mathf.RoundToInt(Preferences.Effects * 100) + "%";
            if (mapRotationLabel != null) mapRotationLabel.text = Preferences.MapRotationInverted ? MapRotationOnText : MapRotationOffText;
            if (altitudeHoldLabel != null) altitudeHoldLabel.text = Flight != null && Flight.AltitudeHold ? AltitudeHoldOnText : AltitudeHoldOffText;
            if (PlanetGridButton != null)
            {
                PlanetGridButton.gameObject.SetActive(DevTools.IsAvailable(gm.Config));
                planetGridLabel.text = gm.Dev.PlanetGridEnabled ? "개발 도구 · 행성 격자   켜짐" : "개발 도구 · 행성 격자   꺼짐";
            }
        }
        void BuildUi()
        {
            var go = new GameObject("Settings Canvas", typeof(RectTransform)); go.transform.SetParent(transform, false);
            canvas = go.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 200;
            go.AddComponent<GraphicRaycaster>();
            var scaler = go.AddComponent<HudCanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080); scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight; scaler.matchWidthOrHeight = .5f;
            var veil = UiKit.Panel(canvas.transform, "Veil", Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, new Color(0, 0, 0, .7f));
            veil.anchorMax = Vector2.one; veil.offsetMax = Vector2.zero; veil.GetComponent<Image>().raycastTarget = true;
            float height = DevTools.CompiledIn ? 574 : 510;   // 9차 4단계: 효과음 음량 줄 하나(66)만큼, 9차 6단계: 우주선 고도 유지 버튼 줄(54)만큼 늘었다
            var panel = UiKit.Panel(canvas.transform, "Settings", Vector2.one * .5f, Vector2.one * .5f, Vector2.zero, new Vector2(680, height), new Color(.02f, .05f, .09f, .98f));
            UiKit.Label(panel, "Title", 30, TextAnchor.MiddleLeft, UiKit.Accent, 30, 16, 620, 44).text = "설정";
            flashLabel = UiKit.Label(panel, "FlashLabel", 22, TextAnchor.MiddleLeft, UiKit.TextMain, 30, 78, 260, 40);
            shakeLabel = UiKit.Label(panel, "ShakeLabel", 22, TextAnchor.MiddleLeft, UiKit.TextMain, 30, 144, 260, 40);
            FlashSlider = MakeSlider(panel, "Flash", 86);
            ShakeSlider = MakeSlider(panel, "Shake", 152);
            FlashSlider.onValueChanged.AddListener(v => SetStrengths(v / 100, Preferences.Shake));
            ShakeSlider.onValueChanged.AddListener(v => SetStrengths(Preferences.Flash, v / 100));
            effectsLabel = UiKit.Label(panel, "EffectsLabel", 22, TextAnchor.MiddleLeft, UiKit.TextMain, 30, 210, 260, 40);
            EffectsSlider = MakeSlider(panel, "Effects", 218);
            EffectsSlider.onValueChanged.AddListener(v => SetEffectsVolume(v / 100));
            UiKit.Label(panel, "Hint", 18, TextAnchor.MiddleLeft, UiKit.Dim, 30, 276, 620, 32).text = "0%는 효과 끄기 · 변경 사항 자동 저장";
            // 9차 3단계: 지도 끌기 회전 방향 반전 (기본 꺼짐 = 잡고 끄는 방향). 출시 빌드에도 보이고 저장된다.
            var rotation = UiKit.Panel(panel, "MapRotationInverted", new Vector2(0, 1), new Vector2(0, 1),
                new Vector2(30, -320), new Vector2(620, 44), new Color(.12f, .28f, .35f, 1));
            var rotationBackground = rotation.GetComponent<Image>();
            rotationBackground.raycastTarget = true;
            MapRotationButton = rotation.gameObject.AddComponent<Button>();
            MapRotationButton.targetGraphic = rotationBackground;
            mapRotationLabel = UiKit.Label(rotation, "State", 22, TextAnchor.MiddleCenter, Color.white, 0, 0, 620, 44);
            MapRotationButton.onClick.AddListener(() => { Preferences.SetMapRotationInverted(!Preferences.MapRotationInverted); Refresh(); });
            // 9차 6단계: 우주선 고도 자동 유지 (기본 꺼짐). 우주선을 몰 때의 [C] 키와 같은 값이다. 출시 빌드에도 보이고 저장된다.
            var altitude = UiKit.Panel(panel, "AltitudeHold", new Vector2(0, 1), new Vector2(0, 1),
                new Vector2(30, -374), new Vector2(620, 44), new Color(.12f, .28f, .35f, 1));
            var altitudeBackground = altitude.GetComponent<Image>();
            altitudeBackground.raycastTarget = true;
            AltitudeHoldButton = altitude.gameObject.AddComponent<Button>();
            AltitudeHoldButton.targetGraphic = altitudeBackground;
            altitudeHoldLabel = UiKit.Label(altitude, "State", 22, TextAnchor.MiddleCenter, Color.white, 0, 0, 620, 44);
            AltitudeHoldButton.onClick.AddListener(() => { Flight.SetAltitudeHold(!Flight.AltitudeHold); Refresh(); });
            if (DevTools.CompiledIn)
            {
                var grid = UiKit.Panel(panel, "DevelopmentPlanetGrid", new Vector2(0, 1), new Vector2(0, 1),
                    new Vector2(30, -428), new Vector2(620, 44), new Color(.12f, .28f, .35f, 1));
                var background = grid.GetComponent<Image>();
                background.raycastTarget = true;
                PlanetGridButton = grid.gameObject.AddComponent<Button>();
                PlanetGridButton.targetGraphic = background;
                planetGridLabel = UiKit.Label(grid, "State", 22, TextAnchor.MiddleCenter, Color.white, 0, 0, 620, 44);
                PlanetGridButton.onClick.AddListener(() => { gm.Dev.SetPlanetGrid(!gm.Dev.PlanetGridEnabled); Refresh(); });
            }
            var close = UiKit.Panel(panel, "Close", new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 22), new Vector2(220, 48), new Color(.12f, .28f, .35f, 1));
            close.GetComponent<Image>().raycastTarget = true;
            CloseButton = close.gameObject.AddComponent<Button>(); CloseButton.targetGraphic = close.GetComponent<Image>();
            UiKit.Label(close, "Text", 22, TextAnchor.MiddleCenter, Color.white, 0, 0, 220, 48).text = "닫기  [Esc / F10]";
            CloseButton.onClick.AddListener(Close);
            gm.EnsureUiEventSystem();
        }
        static Slider MakeSlider(Transform parent, string name, float y)
        {
            var rt = UiKit.Rect(parent, name, new Vector2(0, 1), new Vector2(0, 1), new Vector2(304, -y), new Vector2(336, 32));
            var slider = rt.gameObject.AddComponent<Slider>(); slider.minValue = 0; slider.maxValue = 100; slider.wholeNumbers = true;
            var bg = UiKit.Panel(rt, "Track", Vector2.one * .5f, Vector2.one * .5f, Vector2.zero, new Vector2(320, 10), new Color(.15f, .22f, .28f, 1));
            bg.GetComponent<Image>().raycastTarget = true;
            var area = UiKit.Rect(rt, "HandleArea", Vector2.zero, Vector2.zero, new Vector2(8, 0), new Vector2(320, 32));
            var handle = UiKit.Panel(area, "Handle", Vector2.one * .5f, Vector2.one * .5f, Vector2.zero, new Vector2(20, 32), UiKit.Accent);
            handle.GetComponent<Image>().raycastTarget = true; slider.handleRect = handle; slider.targetGraphic = handle.GetComponent<Image>();
            return slider;
        }
        public void AttachToCamera(Camera camera)
        {
            if (canvas == null) return;
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = .4f;
        }
        void OnApplicationPause(bool paused) { if (paused) { Preferences?.Save(); Flight?.Save(); } }
        void OnApplicationQuit() { Preferences?.Save(); Flight?.Save(); }
        void OnDestroy() { if (IsOpen) Close(); Preferences?.Save(); Flight?.Save(); }
    }
}
