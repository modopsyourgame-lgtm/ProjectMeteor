using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 탐지 마커의 마름모+라벨 전체를 화면 안, HUD 패널 밖의 가장 가까운 위치에 놓는다.
    /// 좌표는 캔버스 왼쪽 위 기준. 후보는 원래 위치·화면 경계·각 패널 경계이며, 목록을 재사용한다.
    /// 마커를 숨기지 않고 반환한 위치에서 실제 운석 투영점으로 연결선을 그리는 것은 HudView가 맡는다.
    /// </summary>
    public sealed class HudMarkerLayout
    {
        readonly List<float> xs = new List<float>();
        readonly List<float> ys = new List<float>();

        public static Rect BoundsAt(Vector2 anchor, Rect localBounds)
        {
            return new Rect(anchor.x + localBounds.x, anchor.y + localBounds.y, localBounds.width, localBounds.height);
        }

        public static bool ClearOfPanels(Rect bounds, IReadOnlyList<Rect> panels, float padding)
        {
            for (int i = 0; i < panels.Count; i++)
            {
                Rect p = panels[i];
                p.xMin -= padding;
                p.xMax += padding;
                p.yMin -= padding;
                p.yMax += padding;
                if (HudLayout.Overlaps(bounds, p)) return false;
            }
            return true;
        }

        public Vector2 Place(Vector2 projected, Rect localBounds, Vector2 canvas, IReadOnlyList<Rect> panels, float padding)
        {
            padding = Mathf.Max(0f, padding);
            float minX = padding - localBounds.xMin, maxX = Mathf.Max(minX, canvas.x - padding - localBounds.xMax);
            float minY = padding - localBounds.yMin, maxY = Mathf.Max(minY, canvas.y - padding - localBounds.yMax);
            Vector2 initial = new Vector2(Mathf.Clamp(projected.x, minX, maxX), Mathf.Clamp(projected.y, minY, maxY));
            if (ClearOfPanels(BoundsAt(initial, localBounds), panels, padding)) return initial;

            xs.Clear();
            ys.Clear();
            xs.Add(initial.x); xs.Add(minX); xs.Add(maxX);
            ys.Add(initial.y); ys.Add(minY); ys.Add(maxY);
            for (int i = 0; i < panels.Count; i++)
            {
                Rect panel = panels[i];
                xs.Add(Mathf.Clamp(panel.xMin - padding - localBounds.xMax, minX, maxX));
                xs.Add(Mathf.Clamp(panel.xMax + padding - localBounds.xMin, minX, maxX));
                ys.Add(Mathf.Clamp(panel.yMin - padding - localBounds.yMax, minY, maxY));
                ys.Add(Mathf.Clamp(panel.yMax + padding - localBounds.yMin, minY, maxY));
            }

            Vector2 best = initial;
            float bestDistance = float.PositiveInfinity;
            for (int x = 0; x < xs.Count; x++)
            {
                for (int y = 0; y < ys.Count; y++)
                {
                    Vector2 candidate = new Vector2(xs[x], ys[y]);
                    float distance = (candidate - projected).sqrMagnitude;
                    if (distance >= bestDistance) continue;
                    if (!ClearOfPanels(BoundsAt(candidate, localBounds), panels, padding)) continue;
                    best = candidate;
                    bestDistance = distance;
                }
            }
            // 사용자가 화면 전체를 덮는 패널 크기로 고친 경우에는 숨기지 않고 화면 안의 원래 위치를 유지한다.
            return best;
        }
    }
}
