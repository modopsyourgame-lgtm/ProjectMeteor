using UnityEngine;
using UnityEngine.UI;

namespace ProjectMeteor
{
    /// <summary>
    /// 기존 화면 비율의 HUD 크기는 보존하고, 16:9보다 넓은 화면에서는 세로 기준으로 배율을 정한다.
    /// CanvasScaler가 화면/렌더 텍스처 크기를 읽는 같은 시점에 적용하므로 창 크기 변경도 한 프레임 늦지 않는다.
    /// </summary>
    public sealed class HudCanvasScaler : CanvasScaler
    {
        Canvas owner;

        protected override void OnEnable()
        {
            owner = GetComponent<Canvas>();
            base.OnEnable();
        }

        protected override void HandleScaleWithScreenSize()
        {
            Vector2 size = owner.renderingDisplaySize;
            int displayIndex = owner.targetDisplay;
            if (displayIndex > 0 && displayIndex < Display.displays.Length)
            {
                Display display = Display.displays[displayIndex];
                size = new Vector2(display.renderingWidth, display.renderingHeight);
            }
            matchWidthOrHeight = HudLayout.MatchForScreen(size.x, size.y);
            base.HandleScaleWithScreenSize();
        }
    }
}
