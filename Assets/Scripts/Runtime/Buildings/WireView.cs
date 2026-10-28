using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 전선을 눈에 보이게 그린다 (3차 3단계: 풀링 + 처진 곡선). 전선마다 LineRenderer 하나를 풀에서 꺼내 쓰고, 선은 양 끝 건물이 속한 천체의 자식(천체 로컬 좌표)이라
    /// 천체의 자전 · 공전을 따라가며 따로 갱신할 일이 없다. 모양은 <see cref="WireCurve"/>: 지표를 따라 휘는 호에서 가운데를 처짐만큼 낮춘 곡선이고 끝점은 두 건물의 전선 고정점 그대로다.
    /// <see cref="PowerNetwork.Changed"/> (연결 · 철거 · 건물 제거 · 교체) 때만 선을 다시 놓는다 - 오브젝트는 파괴하지 않고 풀에서 다시 쓰며, 남는 선은 꺼 둔다 (<see cref="PylonLinkView"/> 와 같은 방식).
    /// 2차 9단계: 전선은 같은 천체 위 건물끼리만 이을 수 있다(<see cref="PowerNetwork.Connect"/> 가 거부). 천체 사이는 송신기/수신기(<see cref="TransmissionLinkView"/>)가 잇는다.
    /// 전선 도구의 미리보기 선(월드 좌표, 유효하면 청록 <see cref="PrefabCatalog.wireMaterial"/> / 무효하면 빨강 <see cref="PrefabCatalog.wireInvalidMaterial"/>)과
    /// 송수신기 짝짓기 미리보기 선(금빛)도 여기서 그린다.
    /// </summary>
    public sealed class WireView : MonoBehaviour
    {
        GameManager gm;
        readonly List<LineRenderer> pool = new List<LineRenderer>();
        int active;
        LineRenderer previewLine;
        LineRenderer pairingLine;

        /// <summary>지금 보이는 전선 수 (= 그릴 수 있는 전선 링크 수)</summary>
        public int LineCount => active;

        /// <summary>지금까지 만든 선 객체 수 (풀 크기). 전선이 줄어도 줄지 않는다</summary>
        public int PoolSize => pool.Count;

        /// <summary>관찰용(테스트): 선을 다시 놓은 횟수. 전선 구조가 바뀔 때(<see cref="PowerNetwork.Changed"/>)만 올라가고 천체가 움직여도 올라가지 않는다</summary>
        public int RebuildCount { get; private set; }

        /// <summary>index(0 ~ LineCount-1) 번째 전선의 렌더러 (읽기 전용 관찰용, 연결 순서). 부모/좌표계/점을 확인하는 테스트가 쓴다.</summary>
        public LineRenderer LineAt(int index)
        {
            if (index < 0 || index >= active) throw new ArgumentOutOfRangeException(nameof(index), index, "보이는 전선은 " + active + "개입니다");
            return pool[index];
        }

        /// <summary>전선 도구의 임시 미리보기 선. 한 번도 보인 적이 없으면 null.</summary>
        public LineRenderer PreviewLine => previewLine;

        /// <summary>송신기/수신기 짝짓기 미리보기 선 (2차 10단계). 한 번도 보인 적이 없으면 null.</summary>
        public LineRenderer PairingPreviewLine => pairingLine;

        /// <summary>마지막 <see cref="ShowPreview"/> 가 유효(청록)로 그렸는가</summary>
        public bool PreviewIsValid { get; private set; } = true;

        public void Init(GameManager manager)
        {
            gm = manager;
            gm.Power.Changed += Rebuild;
            Rebuild();
        }

        void OnDestroy()
        {
            if (gm != null) gm.Power.Changed -= Rebuild;
            for (int i = 0; i < pool.Count; i++)
            {
                if (pool[i] != null) Destroy(pool[i].gameObject);
            }
            pool.Clear();
            active = 0;
        }

        void Rebuild()
        {
            RebuildCount++;
            for (int i = pool.Count - 1; i >= 0; i--)
            {
                if (pool[i] == null) pool.RemoveAt(i);   // 천체와 함께 지워진 선(씬 정리 중)은 풀에서 버린다
            }

            IReadOnlyList<PowerNetwork.Link> links = gm.Power.Links;
            int count = 0;
            for (int i = 0; i < links.Count; i++)
            {
                Building a = links[i].A;
                Building b = links[i].B;
                if (a == null || b == null) continue;

                // 전선은 같은 천체 위 건물끼리만 있다 (PowerNetwork.Connect 가 보장) -> 그 천체의 자식 로컬 좌표라 천체와 함께 움직이고 따로 갱신할 일이 없다
                CelestialBody body = a.Body;
                if (body == null || body != b.Body) continue;

                LineRenderer lr = Acquire(count);
                Transform bt = body.transform;
                if (lr.transform.parent != bt) lr.transform.SetParent(bt, false);
                lr.widthMultiplier = gm.Config.fx.wireWidth;
                Fill(lr, body, a.WireAnchorPosition, b.WireAnchorPosition, true);
                lr.gameObject.SetActive(true);
                count++;
            }
            for (int i = count; i < pool.Count; i++)
            {
                if (pool[i].gameObject.activeSelf) pool[i].gameObject.SetActive(false);
            }
            active = count;
        }

        /// <summary>풀의 index 번째 선 (모자라면 만든다). 새 선은 이 컴포넌트의 자식으로 만들어 두었다가 쓸 때 해당 천체의 자식으로 옮긴다.</summary>
        LineRenderer Acquire(int index)
        {
            while (pool.Count <= index)
            {
                LineRenderer lr = NewLine("Wire", transform, false);
                lr.gameObject.SetActive(false);
                pool.Add(lr);
            }
            return pool[index];
        }

        /// <summary>
        /// 전선 도구로 첫 건물을 고른 뒤, 그 전선 고정점에서 조준한 곳까지 임시 선을 보여 준다 (월드 좌표, 처진 곡선).
        /// valid 이면 청록(<see cref="PrefabCatalog.wireMaterial"/>), 아니면(길이 초과 · 연결 수 초과 · 다른 천체 · 자원 부족) 빨강(<see cref="PrefabCatalog.wireInvalidMaterial"/>).
        /// </summary>
        public void ShowPreview(Vector3 fromWorld, Vector3 toWorld, bool valid = true)
        {
            CelestialBody body = CelestialBody.Nearest(fromWorld);
            if (body == null) return;
            if (previewLine == null) previewLine = NewLine("WirePreview", transform, true);
            previewLine.gameObject.SetActive(true);

            PrefabCatalog catalog = gm.Catalog;
            if (catalog != null)
            {
                // 정점 색은 발광에 곱해지지 않으므로 재질을 갈아 끼워 색을 바꾼다 (빨강 재질이 아직 없으면 청록 그대로)
                Material wanted = valid || catalog.wireInvalidMaterial == null ? catalog.wireMaterial : catalog.wireInvalidMaterial;
                if (previewLine.sharedMaterial != wanted) previewLine.sharedMaterial = wanted;
            }
            PreviewIsValid = valid;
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

        /// <summary>두 점 사이를 처진 곡선(<see cref="WireCurve"/>: 지표를 따라 휘는 호에서 가운데를 낮춘 것)으로 채운다. bodyLocal 이면 점을 천체 로컬 좌표로 넣는다 (천체의 자식인 선).</summary>
        void Fill(LineRenderer lr, CelestialBody body, Vector3 a, Vector3 b, bool bodyLocal)
        {
            var curve = new WireCurve(body, a, b, bodyLocal, gm.Config.wire, gm.Config.fx.wireSegmentLength);
            lr.positionCount = curve.Segments + 1;
            for (int i = 0; i <= curve.Segments; i++) lr.SetPosition(i, curve.Point(i));
        }
    }
}
