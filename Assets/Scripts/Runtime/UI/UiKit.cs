using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace ProjectMeteor
{
    /// <summary>코드로 HUD를 만들 때 쓰는 작은 헬퍼. 한글이 나오도록 OS 폰트(맑은 고딕)를 우선 쓴다.</summary>
    public static class UiKit
    {
        public static readonly Color PanelColor = new Color(0.02f, 0.05f, 0.09f, 0.55f);
        public static readonly Color Accent = new Color(0.35f, 0.90f, 1.00f, 1f);
        public static readonly Color TextMain = new Color(0.88f, 0.96f, 1.00f, 1f);
        public static readonly Color Warn = new Color(1.00f, 0.45f, 0.25f, 1f);
        public static readonly Color Good = new Color(0.40f, 1.00f, 0.70f, 1f);
        /// <summary>흐린 글자 (건설 메뉴의 '우클릭: 취소' 와 같은 #8aa4b3). 지금은 뜻이 없는 줄(착륙할 만큼 가깝지 않을 때의 착륙 줄 등)에 쓴다</summary>
        public static readonly Color Dim = new Color32(0x8a, 0xa4, 0xb3, 0xff);

        static Font font;
        static Material foreground;

        /// <summary>
        /// HUD 공용 재질 (6차 7단계). 기본 UI 재질의 복사본이고 깊이 검사만 Always다 (혼합 · 스텐실 · 잘라내기 · 글꼴은 그대로).
        /// Overlay HUD는 원래 Always라 같고, 카메라 공간 HUD도 카메라 앞 0.6m 권총 같은 월드 물체에 가려지지 않는다
        /// </summary>
        public static Material Foreground
        {
            get
            {
                if (foreground != null) return foreground;
                foreground = new Material(Canvas.GetDefaultCanvasMaterial()) { name = "HUD Foreground (UI/Default, ZTest Always)", hideFlags = HideFlags.HideAndDontSave };
                foreground.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);
                return foreground;
            }
        }

        public static Font GetFont()
        {
            if (font != null) return font;
            font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Segoe UI", "Arial" }, 20);
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return font;
        }

        /// <summary>앵커 고정형 사각형. anchor/pivot은 0~1, pos는 앵커 기준 픽셀 오프셋.</summary>
        public static RectTransform Rect(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        public static RectTransform Panel(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, Color color)
        {
            RectTransform rt = Rect(parent, name, anchor, pivot, pos, size);
            var img = rt.gameObject.AddComponent<Image>();
            img.material = Foreground;
            img.color = color;
            img.raycastTarget = false;
            return rt;
        }

        /// <summary>배치 명세(<see cref="UiBox"/>)대로 만드는 패널 (2차 10단계: 화면에 놓이는 숫자와 레이아웃 테스트가 검사하는 숫자를 같은 한 벌로 둔다).</summary>
        public static RectTransform Panel(Transform parent, string name, UiBox box, Color color)
        {
            return Panel(parent, name, box.Anchor, box.Pivot, box.Position, box.Size, color);
        }

        /// <summary>부모의 좌상단을 (0,0)으로 본 픽셀 좌표로 배치하는 텍스트.</summary>
        public static Text Label(Transform parent, string name, int fontSize, TextAnchor align, Color color,
            float x, float y, float w, float h)
        {
            RectTransform rt = Rect(parent, name, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, -y), new Vector2(w, h));
            var t = rt.gameObject.AddComponent<Text>();
            t.material = Foreground;
            t.font = GetFont();
            t.fontSize = fontSize;
            t.alignment = align;
            t.color = color;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.supportRichText = true;
            t.raycastTarget = false;
            return t;
        }

        public static string Hex(Color c)
        {
            return ColorUtility.ToHtmlStringRGB(c);
        }
    }
}
