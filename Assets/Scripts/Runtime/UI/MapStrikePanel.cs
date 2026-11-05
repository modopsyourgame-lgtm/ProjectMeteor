using UnityEngine;
using UnityEngine.UI;

namespace ProjectMeteor
{
    /// <summary>
    /// Separate controls from the draggable globe so a click can never both pick and launch.
    /// 9차 3단계: 목표를 고르는 세 방식 - 지구본 클릭(기존) · 좌표 입력(위도 · 경도 칸 + 미리보기 버튼) · 위성 시점(위성 버튼 + 지구본 복귀) - 의 입력을 한 패널에 둔다.
    /// 세 방식 모두 같은 미리보기 · 확인 절차로 합류한다(<see cref="MapController.TrySelectStrikeTarget"/>). 좌표 칸과 위성 줄은 목표 지정 중에만 보이고,
    /// 정보 글자 · 발사 확인 버튼은 그만큼 아래로 밀린다(패널 높이도 그만큼 커진다).
    /// </summary>
    internal sealed class MapStrikePanel
    {
        /// <summary>패널 한 줄 위젯의 위아래 간격 (px)</summary>
        const float Gap = 4f;
        /// <summary>위성 버튼 최대 개수 (한 줄 3개 x 2줄)</summary>
        public const int MaxSatelliteButtons = 6;

        readonly MapConfig config;
        readonly RectTransform root, coordinateRect, satelliteRect, globeRect, confirmRect;
        readonly Text actionLabel, confirmLabel, info;
        readonly Text[] satelliteLabels = new Text[MaxSatelliteButtons];
        public readonly Button ActionButton, ConfirmButton, CoordinateButton, GlobeButton;
        public readonly Button[] SatelliteButtons = new Button[MaxSatelliteButtons];
        public readonly SandboxField LatitudeField, LongitudeField;
        float lastExtra = -1f;
        int lastSatellites = -1, lastSelected = -2;
        public float Height { get; private set; }
        public RectTransform StrikeRect => root;

        public MapStrikePanel(RectTransform parent, MapConfig settings, MapController owner)
        {
            config = settings;
            root = UiKit.Panel(parent, "StrikeOrders", new Vector2(1, 0), new Vector2(1, 0),
                new Vector2(-config.padding, config.padding), Vector2.one, UiKit.PanelColor);
            ActionButton = MakeButton(root, "TargetMode", 0, 0, config.listWidth, config.strikeButtonHeight, out actionLabel);
            float afterAction = config.strikeButtonHeight + config.padding / 2;

            // 좌표 입력: 위도 칸 · 경도 칸 · [좌표 미리보기]. 칸의 힌트가 단위와 범위를 알려 준다.
            coordinateRect = UiKit.Rect(root, "CoordinateInput", Vector2.up, Vector2.up, new Vector2(0, -afterAction), new Vector2(config.listWidth, CoordinateHeight));
            LatitudeField = SandboxField.Create(coordinateRect, "Latitude", 0, 0, config.listWidth, config.strikeInputHeight, "위도 -90 ~ 90", config.compassFontSize);
            LongitudeField = SandboxField.Create(coordinateRect, "Longitude", 0, config.strikeInputHeight + Gap, config.listWidth, config.strikeInputHeight, "경도 -180 ~ 180", config.compassFontSize);
            LatitudeField.MaxLength = LongitudeField.MaxLength = CoordinateMath.MaxTextLength;
            LatitudeField.AllowSign = LongitudeField.AllowSign = true;
            CoordinateButton = MakeButton(coordinateRect, "CoordinatePreview", 0, 2 * (config.strikeInputHeight + Gap), config.listWidth, config.strikeSmallButtonHeight, out Text coordinateLabel);
            coordinateLabel.text = "좌표 미리보기";
            coordinateRect.gameObject.SetActive(false);

            // 위성 시점 줄: [위성 1][위성 2][위성 3]... (발사한 수만큼) + 시점 중에는 [지구본으로]
            satelliteRect = UiKit.Rect(root, "SatelliteRow", Vector2.up, Vector2.up, Vector2.zero, new Vector2(config.listWidth, SatelliteRowHeight));
            float buttonWidth = (config.listWidth - 2 * Gap) / 3f;
            for (int i = 0; i < MaxSatelliteButtons; i++)
            {
                int column = i % 3, row = i / 3;
                SatelliteButtons[i] = MakeButton(satelliteRect, "Satellite" + (i + 1), column * (buttonWidth + Gap), row * (config.strikeSmallButtonHeight + Gap), buttonWidth, config.strikeSmallButtonHeight, out satelliteLabels[i]);
                satelliteLabels[i].text = "위성 " + (i + 1);
                int index = i;
                SatelliteButtons[i].onClick.AddListener(() => owner.EnterSatelliteView(index));
                SatelliteButtons[i].gameObject.SetActive(false);
            }
            satelliteRect.gameObject.SetActive(false);
            globeRect = UiKit.Rect(root, "GlobeRow", Vector2.up, Vector2.up, Vector2.zero, new Vector2(config.listWidth, config.strikeSmallButtonHeight));
            GlobeButton = MakeButton(globeRect, "Globe", 0, 0, config.listWidth, config.strikeSmallButtonHeight, out Text globeLabel);
            globeLabel.text = "지구본으로";
            globeRect.gameObject.SetActive(false);

            // 정보 글자는 8차부터 시험이 찾는 경로(StrikeOrders/Coordinates)를 그대로 지킨다: 루트의 직계 자식이고 위치만 위젯 수에 따라 내려간다
            info = UiKit.Label(root, "Coordinates", config.compassFontSize, TextAnchor.UpperLeft, UiKit.TextMain,
                0, afterAction, config.listWidth, Mathf.Max(1, config.strikePreviewHeight - config.padding));
            info.horizontalOverflow = HorizontalWrapMode.Wrap;
            info.verticalOverflow = VerticalWrapMode.Truncate;
            confirmRect = UiKit.Rect(root, "ConfirmRow", Vector2.up, Vector2.up, new Vector2(0, -(config.strikeButtonHeight + config.strikePreviewHeight)), new Vector2(config.listWidth, config.strikeButtonHeight));
            ConfirmButton = MakeButton(confirmRect, "Confirm", 0, 0, config.listWidth, config.strikeButtonHeight, out confirmLabel);
            ActionButton.onClick.AddListener(owner.ToggleStrike);
            ConfirmButton.onClick.AddListener(() => owner.ConfirmStrike());
            CoordinateButton.onClick.AddListener(() => owner.SubmitCoordinates(LatitudeField.Value, LongitudeField.Value));
            GlobeButton.onClick.AddListener(owner.ExitSatelliteView);
            LatitudeField.Submitted += () => owner.SubmitCoordinates(LatitudeField.Value, LongitudeField.Value);
            LongitudeField.Submitted += () => owner.SubmitCoordinates(LatitudeField.Value, LongitudeField.Value);
            Refresh(owner);
        }

        float CoordinateHeight => 2 * (config.strikeInputHeight + Gap) + config.strikeSmallButtonHeight;
        float SatelliteRowHeight => 2 * config.strikeSmallButtonHeight + Gap;

        /// <summary>좌표 칸에 포커스가 있는가 (Esc 가 칸 포커스부터 푸는 데 쓴다)</summary>
        public bool FieldFocused => LatitudeField.Focused || LongitudeField.Focused;

        /// <summary>두 좌표 칸의 포커스를 푼다</summary>
        public void ClearFocus()
        {
            if (LatitudeField.Focused) LatitudeField.Unfocus();
            if (LongitudeField.Focused) LongitudeField.Unfocus();
        }

        Button MakeButton(RectTransform parent, string name, float x, float y, float width, float height, out Text label)
        {
            Vector2 size = new Vector2(width, height);
            var rect = UiKit.Panel(parent, name, Vector2.up, Vector2.up, new Vector2(x, -y), size, UiKit.PanelColor);
            var image = rect.GetComponent<Image>(); image.raycastTarget = true;
            label = UiKit.Label(rect, "Label", config.compassFontSize, TextAnchor.MiddleCenter, UiKit.Accent, 0, 0, size.x, size.y);
            var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = image;
            return button;
        }

        public void Refresh(MapController owner)
        {
            MapStrikeMode mode = owner.StrikeMode;
            bool active = mode != MapStrikeMode.Off;
            bool confirm = mode == MapStrikeMode.Preview || mode == MapStrikeMode.FriendlyWarning;
            int satellites = Mathf.Clamp(owner.SatelliteCount, 0, MaxSatelliteButtons);
            bool satelliteMode = owner.SatelliteMode;
            int selected = satelliteMode ? owner.SatelliteIndex : -1;

            // 위젯 배치: 행동 버튼 아래에 [좌표 입력] [위성 줄] [지구본으로] 가 차례로 놓이고, 정보 글자와 확인 버튼은 그만큼 밀린다
            float y = config.strikeButtonHeight + config.padding / 2;
            float extra = 0f;
            bool showCoordinates = active, showSatellites = active && satellites > 0, showGlobe = active && satelliteMode;
            if (showCoordinates) { SetY(coordinateRect, y + extra); extra += CoordinateHeight + Gap; }
            int rows = (satellites + 2) / 3;
            float satelliteHeight = rows > 0 ? rows * config.strikeSmallButtonHeight + (rows - 1) * Gap : 0f;
            if (showSatellites) { SetY(satelliteRect, y + extra); satelliteRect.sizeDelta = new Vector2(config.listWidth, satelliteHeight); extra += satelliteHeight + Gap; }
            if (showGlobe) { SetY(globeRect, y + extra); extra += config.strikeSmallButtonHeight + Gap; }
            if (extra != lastExtra) { lastExtra = extra; SetY(info.rectTransform, y + extra); SetY(confirmRect, config.strikeButtonHeight + config.strikePreviewHeight + extra); }

            float desired = config.strikeButtonHeight + (active ? config.strikePreviewHeight + extra : 0) + (confirm ? config.strikeButtonHeight : 0);
            if (Height != desired) { Height = desired; root.sizeDelta = new Vector2(config.listWidth, desired); }
            if (actionLabel.text != (active ? "목표 지정 취소" : "핵 목표 지정"))
                actionLabel.text = active ? "목표 지정 취소" : "핵 목표 지정";
            if (coordinateRect.gameObject.activeSelf != showCoordinates) coordinateRect.gameObject.SetActive(showCoordinates);
            if (satelliteRect.gameObject.activeSelf != showSatellites) satelliteRect.gameObject.SetActive(showSatellites);
            if (satellites != lastSatellites || selected != lastSelected)
            {
                lastSatellites = satellites; lastSelected = selected;
                for (int i = 0; i < MaxSatelliteButtons; i++)
                {
                    bool on = i < satellites;
                    if (SatelliteButtons[i].gameObject.activeSelf != on) SatelliteButtons[i].gameObject.SetActive(on);
                    satelliteLabels[i].color = i == selected ? UiKit.Good : UiKit.Accent;
                }
            }
            if (globeRect.gameObject.activeSelf != showGlobe) globeRect.gameObject.SetActive(showGlobe);
            if (info.gameObject.activeSelf != active) info.gameObject.SetActive(active);
            if (active && info.text != owner.StrikeInfo) info.text = owner.StrikeInfo;
            if (ConfirmButton.gameObject.activeSelf != confirm) ConfirmButton.gameObject.SetActive(confirm);
            string caption = mode == MapStrikeMode.FriendlyWarning ? "아군 피해 확인 · 발사" : "발사 확인";
            if (confirm && confirmLabel.text != caption) confirmLabel.text = caption;
            info.color = mode == MapStrikeMode.FriendlyWarning ? UiKit.Warn : UiKit.TextMain;
        }

        static void SetY(RectTransform rect, float y)
        {
            Vector2 position = rect.anchoredPosition;
            if (position.y != -y) rect.anchoredPosition = new Vector2(position.x, -y);
        }
    }
}
