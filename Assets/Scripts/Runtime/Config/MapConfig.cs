using System;
using UnityEngine;

namespace ProjectMeteor
{
    [Serializable]
    public sealed class MapConfig
    {
        public const float MaxCompassRearSeamDegrees = 1f;
        [Min(1)] public float panelWidth = 1100f, panelHeight = 760f, listWidth = 200f;
        [Min(0)] public float padding = 16f;
        [Min(1)] public int renderTextureSize = 1024;
        [Range(8, 31)] public int mapLayer = 30;
        [Min(0)] public float initialZoom = 1.1f, minZoom = 0f, maxZoom = 4f, zoomStep = .15f;
        [Range(.1f, 1f)] public float coordinatePanelFraction = .9f;
        [Min(1)] public float closestGlobeWidth = 200f, mapIconSize = 16f;
        [Min(1)] public int mapMarkerFontSize = 16;
        [Min(0)] public float dragDegreesPerPixel = .25f, dragThresholdPixels = 5f, markerPickPixels = 12f;
        [Min(1)] public float iconSize = 12f;
        [Tooltip("사용자 표식 개수 상한 (7차 5단계). 넘으면 가장 오래된 표식부터 지우고 안내한다")] [Min(1)] public int maxUserMarkers = 50;
        [Min(1)] public float mapLabelHeight = 20f;
        [Min(3)] public int orbitSegments = 96;
        [Min(0)] public float orbitLinePixels = 1f;
        [Min(1)] public float strikeButtonHeight = 40f, strikePreviewHeight = 148f, radiationLinePixels = 3f;
        public Color radiationColor = new Color(.64f, 1f, .12f);
        [Tooltip("핵 목표 마커 한 변 (px, 9차 3단계). 다른 핀(iconSize 12)보다 크게 둬서 겹쳐도 읽힌다")] [Min(1)] public float targetMarkerSize = 22f;
        [Tooltip("목표가 지구 뒷면일 때 마커의 투명도 (0~1)")] [Range(0f, 1f)] public float targetGhostAlpha = .45f;
        [Tooltip("핵 조준 패널의 좌표 입력 칸 높이 (px)")] [Min(1)] public float strikeInputHeight = 28f;
        [Tooltip("핵 조준 패널의 작은 버튼(좌표 미리보기 · 위성 · 지구본) 높이 (px)")] [Min(1)] public float strikeSmallButtonHeight = 32f;
        [Min(1)] public float compassWidth = 640f, compassHeight = 20f;
        [Min(0)] public float compassTop = 12f;
        [Min(1)] public int compassFontSize = 16, compassMarkerFontSize = 13;
        [Range(1, 360)] public float compassFovDegrees = 180f;
        [Range(0, MaxCompassRearSeamDegrees)] public float compassRearSeamDegrees = .001f;
        [Min(1)] public int compassTickDegrees = 30;
        [Min(1)] public float compassTickRowHeight = 20f, compassIconRowHeight = 12f, compassDistanceRowHeight = 16f;
        [Min(0)] public float compassRowGap = 2f, compassHeadingWidth = 56f, compassHqBorderPixels = 2f;
        [Min(0)] public float compassHealthGap = 8f, planetHealthPadding = 4f, planetHealthRowGap = 2f;
        [Min(1)] public float planetHealthTextHeight = 30f, planetHealthBarHeight = 20f;
    }
}
