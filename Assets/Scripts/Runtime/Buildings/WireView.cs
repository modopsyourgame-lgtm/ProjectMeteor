using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 전선을 눈에 보이게 그린다. 지표를 따라 휘는 호(대원)로 그리고, 양 끝 건물이 속한 천체의 자식으로 둬서 천체와 함께 움직인다.
    /// PowerNetwork.Changed 가 올 때마다 전부 다시 만든다. (전선이 수십 개 이하라 충분히 가볍다)
    /// 2차 9단계: 전선은 같은 천체 위 건물끼리만 이을 수 있다(<see cref="PowerNetwork.Connect"/> 가 거부). 7단계에서 만든 '서로 다른 천체의 건물을 잇는 월드 좌표 직선 전선'과
    /// 그 끝점을 매 프레임 다시 쓰는 LateUpdate 는 더 만들어질 수 없어 없앴다 - 천체 사이는 송신기/수신기(<see cref="TransmissionLinkView"/>)가 잇는다.
    /// </summary>
    public sealed class WireView : MonoBehaviour
    {
        GameManager gm;
        readonly List<LineRenderer> lines = new List<LineRenderer>();
        LineRenderer previewLine;
        LineRenderer pairingLine;

        public int LineCount => lines.Count;

        /// <summary>index 번째 전선의 렌더러 (읽기 전용 관찰용, 연결 순서). 부모/좌표계/점을 확인하는 테스트가 쓴다.</summary>
        public LineRenderer LineAt(int index) => lines[index];

        /// <summary>전선 도구의 임시 미리보기 선. 한 번도 보인 적이 없으면 null.</summary>
        public LineRenderer PreviewLine => previewLine;

        /// <summary>송신기/수신기 짝짓기 미리보기 선 (2차 10단계). 한 번도 보인 적이 없으면 null.</summary>
        public LineRenderer PairingPreviewLine => pairingLine;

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

                // 전선은 같은 천체 위 건물끼리만 있다 (PowerNetwork.Connect 가 보장) -> 그 천체의 자식 로컬 좌표라 천체와 함께 움직이고 따로 갱신할 일이 없다
                CelestialBody body = a.Body;
                if (body == null || body != b.Body) continue;
                LineRenderer lr = NewLine("Wire", body.transform, false);
                Fill(lr, body, a.WireAnchorPosition, b.WireAnchorPosition, true);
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

        /// <summary>
        /// 송신기/수신기 짝짓기 미리보기 (2차 10단계): 첫 번째로 고른 송수신기의 안테나에서 짝으로 지을 반대 종류 송수신기의 안테나까지, 연결된 뒤의 모습과 같은 금빛 직선
        /// (<see cref="PrefabCatalog.transmissionLinkMaterial"/>, 굵기 <c>transmission.linkWidth</c>)을 보여 준다. 전선 도구의 청록 전선 미리보기와 다르다.
        /// </summary>
        public void ShowPairingPreview(Vector3 fromWorld, Vector3 toWorld)
        {
            if (pairingLine == null)
            {
                var go = new GameObject("PairingPreview");
                go.transform.SetParent(transform, false);
                pairingLine = go.AddComponent<LineRenderer>();
                pairingLine.useWorldSpace = true;
                if (gm.Catalog != null) pairingLine.sharedMaterial = gm.Catalog.transmissionLinkMaterial;
                pairingLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                pairingLine.receiveShadows = false;
                pairingLine.numCornerVertices = 0;
                pairingLine.alignment = LineAlignment.View;
                pairingLine.positionCount = 2;
            }
            pairingLine.widthMultiplier = gm.Config.transmission.linkWidth;
            pairingLine.gameObject.SetActive(true);
            pairingLine.SetPosition(0, fromWorld);
            pairingLine.SetPosition(1, toWorld);
        }

        public void HidePairingPreview()
        {
            if (pairingLine != null) pairingLine.gameObject.SetActive(false);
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
