using UnityEngine;
using UnityEngine.UI;

namespace ProjectMeteor
{
    /// <summary>
    /// 위성 화면 위에 그리는 닫힌 선 (9차 3단계: 핵 목표를 지정할 수 있는 반경 고리). 점은 뷰포트 0~1 좌표로 받고 이 사각형 크기로 바꿔 두꺼운 선분 사각형들로 그린다.
    /// 3D 선(LineRenderer)을 쓰지 않는 까닭: 위성 카메라는 실제 세계를 그리므로 지도 전용 층에 둔 선은 보이지 않고, 세계에 두면 게임 화면에도 보인다. UI 위 그림은 지도 안에서만 보인다.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class SatelliteRing : MaskableGraphic
    {
        Vector2[] points = new Vector2[0];
        int count;
        float thickness = 3f;

        public override Texture mainTexture => s_WhiteTexture;
        public int PointCount => count;
        public float Thickness => thickness;

        /// <summary>점 n 개를 (뷰포트 0~1 좌표) 새로 넣는다. 선 굵기는 화면 픽셀 단위(캔버스 단위)다.</summary>
        public void SetPoints(Vector2[] viewportPoints, int n, float lineThickness)
        {
            if (points.Length < n) points = new Vector2[n];
            for (int i = 0; i < n; i++) points[i] = viewportPoints[i];
            count = n; thickness = Mathf.Max(0.5f, lineThickness);
            SetVerticesDirty();
        }

        public void Clear()
        {
            if (count == 0) return;
            count = 0; SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (count < 2) return;
            Rect rect = rectTransform.rect;
            float half = thickness * 0.5f;
            int quad = 0;
            for (int i = 0; i < count; i++)
            {
                Vector2 a = ToLocal(points[i], rect), b = ToLocal(points[(i + 1) % count], rect);
                Vector2 direction = b - a;
                if (direction.sqrMagnitude < 1e-6f) continue;
                direction.Normalize();
                Vector2 normal = new Vector2(-direction.y, direction.x) * half;
                // 선분 끝을 조금 늘려 꼭짓점에서 틈이 보이지 않게 한다
                Vector2 extend = direction * half;
                int baseIndex = quad * 4;
                vh.AddVert(a - extend + normal, color, Vector2.zero);
                vh.AddVert(a - extend - normal, color, Vector2.zero);
                vh.AddVert(b + extend - normal, color, Vector2.zero);
                vh.AddVert(b + extend + normal, color, Vector2.zero);
                vh.AddTriangle(baseIndex, baseIndex + 1, baseIndex + 2);
                vh.AddTriangle(baseIndex, baseIndex + 2, baseIndex + 3);
                quad++;
            }
        }

        static Vector2 ToLocal(Vector2 viewport, Rect rect) => new Vector2(rect.xMin + viewport.x * rect.width, rect.yMin + viewport.y * rect.height);
    }
}
