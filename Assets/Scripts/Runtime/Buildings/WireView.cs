using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 전선을 눈에 보이게 그린다. 지표를 따라 휘는 호(대원)로 그리고, 양 끝 건물이 속한 천체의 자식으로 둬서 천체와 함께 움직인다.
    /// PowerNetwork.Changed 가 올 때마다 전부 다시 만든다. (전선이 수십 개 이하라 충분히 가볍다)
    /// </summary>
    public sealed class WireView : MonoBehaviour
    {
        GameManager gm;
        readonly List<LineRenderer> lines = new List<LineRenderer>();
        LineRenderer previewLine;

        public int LineCount => lines.Count;

        /// <summary>index 번째 전선의 렌더러 (읽기 전용 관찰용, 연결 순서). 부모/좌표계/점을 확인하는 테스트가 쓴다.</summary>
        public LineRenderer LineAt(int index) => lines[index];

        /// <summary>전선 도구의 임시 미리보기 선. 한 번도 보인 적이 없으면 null.</summary>
        public LineRenderer PreviewLine => previewLine;

        public void Init(GameManager manager)
        {
            gm = manager;
            gm.Power.Changed += Rebuild;
            Rebuild();
        }

        void OnDestroy()
        {
            if (gm != null) gm.Power.Changed -= Rebuild;
        }

        void Rebuild()
        {
            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i] != null) Destroy(lines[i].gameObject);
            }
            lines.Clear();

            IReadOnlyList<PowerNetwork.Link> links = gm.Power.Links;
            for (int i = 0; i < links.Count; i++)
            {
                Building a = links[i].A;
                Building b = links[i].B;
                if (a == null || b == null) continue;

                CelestialBody body = a.Body;
                LineRenderer lr;
                if (body != null && body == b.Body)
                {
                    lr = NewLine("Wire", body.transform, false);
                    Fill(lr, body, a.WireAnchorPosition, b.WireAnchorPosition, true);
                }
                else
                {
                    // 서로 다른 천체 사이의 선은 이 단계에서는 월드 좌표의 직선으로만 그린다.
                    lr = NewLine("Wire", transform, true);
                    lr.positionCount = 2;
                    lr.SetPosition(0, a.WireAnchorPosition);
                    lr.SetPosition(1, b.WireAnchorPosition);
                }
                lines.Add(lr);
            }
        }

        /// <summary>전선 도구로 첫 건물을 고른 뒤, 건물에서 조준점까지 임시 선을 보여 준다.</summary>
        public void ShowPreview(Vector3 fromWorld, Vector3 toWorld)
        {
            CelestialBody body = CelestialBody.Nearest(fromWorld);
            if (body == null) return;
            if (previewLine == null) previewLine = NewLine("WirePreview", transform, true);
            previewLine.gameObject.SetActive(true);
            Fill(previewLine, body, fromWorld, toWorld, false);
        }

        public void HidePreview()
        {
            if (previewLine != null) previewLine.gameObject.SetActive(false);
        }

        LineRenderer NewLine(string lineName, Transform parent, bool worldSpace)
        {
            var go = new GameObject(lineName);
            go.transform.SetParent(parent, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = worldSpace;
            if (gm.Catalog != null) lr.sharedMaterial = gm.Catalog.wireMaterial;
            lr.widthMultiplier = gm.Config.fx.wireWidth;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.numCornerVertices = 2;
            return lr;
        }

        /// <summary>두 점 사이를 지표를 따라 휘는 호로 채운다. (천체 중심 기준 구면 보간)</summary>
        void Fill(LineRenderer lr, CelestialBody body, Vector3 a, Vector3 b, bool bodyLocal)
        {
            Transform bt = body.transform;
            Vector3 center = bodyLocal ? Vector3.zero : body.Center;
            Vector3 pa = bodyLocal ? bt.InverseTransformPoint(a) : a;
            Vector3 pb = bodyLocal ? bt.InverseTransformPoint(b) : b;

            Vector3 da = (pa - center).normalized;
            Vector3 db = (pb - center).normalized;
            float ra = (pa - center).magnitude;
            float rb = (pb - center).magnitude;

            float radius = body.Radius;
            float arc = radius * Mathf.Deg2Rad * SphereMath.AngleBetween(da, db);
            int segments = Mathf.Clamp(Mathf.CeilToInt(arc / Mathf.Max(0.5f, gm.Config.fx.wireSegmentLength)), 1, 200);

            lr.positionCount = segments + 1;
            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                Vector3 dir = Vector3.Slerp(da, db, t);
                lr.SetPosition(i, center + dir * Mathf.Lerp(ra, rb, t));
            }
        }
    }
}
