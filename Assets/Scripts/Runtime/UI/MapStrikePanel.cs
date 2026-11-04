using UnityEngine;
using UnityEngine.UI;

namespace ProjectMeteor
{
    /// <summary>Separate controls from the draggable globe so a click can never both pick and launch.</summary>
    internal sealed class MapStrikePanel
    {
        readonly MapConfig config;
        readonly RectTransform root;
        readonly Text actionLabel, confirmLabel, info;
        public readonly Button ActionButton, ConfirmButton;
        public float Height { get; private set; }
        public MapStrikePanel(RectTransform parent, MapConfig settings, MapController owner)
        {
            config = settings;
            root = UiKit.Panel(parent, "StrikeOrders", new Vector2(1, 0), new Vector2(1, 0),
                new Vector2(-config.padding, config.padding), Vector2.one, UiKit.PanelColor);
            ActionButton = MakeButton("TargetMode", 0, out actionLabel);
            info = UiKit.Label(root, "Coordinates", config.compassFontSize, TextAnchor.UpperLeft, UiKit.TextMain,
                0, config.strikeButtonHeight + config.padding / 2, config.listWidth, Mathf.Max(1, config.strikePreviewHeight - config.padding));
            info.horizontalOverflow = HorizontalWrapMode.Wrap;
            info.verticalOverflow = VerticalWrapMode.Truncate;
            ConfirmButton = MakeButton("Confirm", config.strikeButtonHeight + config.strikePreviewHeight, out confirmLabel);
            ActionButton.onClick.AddListener(owner.ToggleStrike);
            ConfirmButton.onClick.AddListener(() => owner.ConfirmStrike());
            Refresh(owner);
        }
        Button MakeButton(string name, float y, out Text label)
        {
            Vector2 size = new Vector2(config.listWidth, config.strikeButtonHeight);
            var rect = UiKit.Panel(root, name, Vector2.up, Vector2.up, Vector2.down * y, size, UiKit.PanelColor);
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
            float desired = config.strikeButtonHeight + (active ? config.strikePreviewHeight : 0) + (confirm ? config.strikeButtonHeight : 0);
            if (Height != desired) { Height = desired; root.sizeDelta = new Vector2(config.listWidth, desired); }
            if (actionLabel.text != (active ? "목표 지정 취소" : "핵 목표 지정"))
                actionLabel.text = active ? "목표 지정 취소" : "핵 목표 지정";
            if (info.gameObject.activeSelf != active) info.gameObject.SetActive(active);
            if (active && info.text != owner.StrikeInfo) info.text = owner.StrikeInfo;
            if (ConfirmButton.gameObject.activeSelf != confirm) ConfirmButton.gameObject.SetActive(confirm);
            string caption = mode == MapStrikeMode.FriendlyWarning ? "아군 피해 확인 · 발사" : "발사 확인";
            if (confirm && confirmLabel.text != caption) confirmLabel.text = caption;
            info.color = mode == MapStrikeMode.FriendlyWarning ? UiKit.Warn : UiKit.TextMain;
        }
    }
}
