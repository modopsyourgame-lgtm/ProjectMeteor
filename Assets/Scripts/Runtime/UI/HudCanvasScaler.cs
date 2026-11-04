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
        System.Action afterMetricsChange;
        bool hasMetrics;
        float lastScale;
        Rect lastPixelRect;
        Vector2 lastDisplaySize;
        Camera lastCamera;
        RenderMode lastMode;

        // A single owner, local to this HUD. The base class owns the global pre-render subscription.
        internal void BindRenderMetrics(System.Action listener)
        {
            afterMetricsChange = listener;
            hasMetrics = false;
            lastCamera = null;
        }

        protected override void OnEnable()
        {
            owner = GetComponent<Canvas>();
            base.OnEnable();
        }

        protected override void OnDisable()
        {
            hasMetrics = false;
            lastCamera = null;
            base.OnDisable();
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

            // At this point preWillRenderCanvases has selected the real target's scale. UGUI
            // builds its text meshes later, during willRenderCanvases. Update both text metrics
            // and geometry in that interval, including a camera/target switch within one frame.
            if (afterMetricsChange == null || !owner.isActiveAndEnabled) return;
            float scale = owner.scaleFactor;
            Rect pixelRect = owner.pixelRect;
            RenderMode mode = owner.renderMode;
            Camera camera = mode == RenderMode.ScreenSpaceCamera ? owner.worldCamera : null;
            if (hasMetrics && scale == lastScale && pixelRect == lastPixelRect && size == lastDisplaySize &&
                mode == lastMode && camera == lastCamera) return;
            hasMetrics = true;
            lastScale = scale; lastPixelRect = pixelRect; lastDisplaySize = size; lastMode = mode; lastCamera = camera;
            afterMetricsChange();
        }
    }
}
