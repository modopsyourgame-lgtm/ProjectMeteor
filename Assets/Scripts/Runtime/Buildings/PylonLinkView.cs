using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 송전탑 근접 연결선 표시 (2차 6단계): 송전탑과 그에 연결된 건물/다른 송전탑 사이에 가는 발광 선(전선과 구분되는 마젠타)을 그어
    /// 어떤 건물이 연결됐는지 보이게 한다. 선은 풀링한 LineRenderer 이고 양 끝 건물이 속한 천체의 자식(로컬 좌표)이라 천체와 함께 움직인다.
    /// <see cref="PowerNetwork.PylonLinksChanged"/> (근접 간선 구성이 실제로 바뀐 때)에만 선을 다시 놓는다 - 매 프레임 갱신하지 않는다.
    /// 프레임마다 하는 일은 재계산 예약이 있는지 보고(있으면 그 한 번만 계산) 끝이다. 실행 순서 30: 이번 프레임의 건설/파괴 뒤에 읽는다.
    /// </summary>
    [DefaultExecutionOrder(30)]
    public sealed class PylonLinkView : MonoBehaviour
    {
        GameManager gm;
        readonly List<LineRenderer> pool = new List<LineRenderer>();
        int active;

        /// <summary>지금 보이는 연결선 수 (= 근접 간선 수)</summary>
        public int ActiveCount => active;

        /// <summary>지금까지 만든 선 객체 수 (풀 크기)</summary>
        public int PoolSize => pool.Count;

        /// <summary>관찰용(테스트): 선을 다시 놓은 횟수. 근접 간선 구성이 바뀔 때만 올라간다</summary>
        public int RebuildCount { get; private set; }

        /// <summary>보이는 선 i (0 ~ ActiveCount-1) - 근접 간선 i 와 같은 순서</summary>
        public LineRenderer LineAt(int index) => pool[index];

        public void Init(GameManager manager)
        {
            gm = manager;
            gm.Power.PylonLinksChanged += Rebuild; // 처음에는 건물이 없어 선도 없다. 간선 구성이 바뀔 때마다 이 알림이 온다
        }

        void OnDestroy()
        {
            if (gm != null) gm.Power.PylonLinksChanged -= Rebuild;
            for (int i = 0; i < pool.Count; i++)
            {
                if (pool[i] != null) Destroy(pool[i].gameObject);
            }
            pool.Clear();
        }

        void Update()
        {
            // 건설/파괴 이벤트로 재계산이 예약돼 있을 때만 계산이 일어난다 (예약이 없으면 플래그 확인뿐)
            if (gm != null) gm.Power.SyncPylonLinks();
        }

        void Rebuild()
        {
            RebuildCount++;
            IReadOnlyList<PowerNetwork.Link> links = gm.Power.PylonLinks;
            int count = 0;
            for (int i = 0; i < links.Count; i++)
            {
                Building a = links[i].A;
                Building b = links[i].B;
                if (a == null || b == null) continue;
                CelestialBody body = a.Body;
                if (body == null || body != b.Body) continue; // 근접 간선은 같은 천체에서만 생긴다

                LineRenderer lr = Acquire(count);
                Transform bt = body.transform;
                if (lr.transform.parent != bt) lr.transform.SetParent(bt, false);
                lr.positionCount = 2;
                lr.SetPosition(0, bt.InverseTransformPoint(a.WireAnchorPosition));
                lr.SetPosition(1, bt.InverseTransformPoint(b.WireAnchorPosition));
                lr.widthMultiplier = gm.Config.pylon.linkWidth;
                lr.gameObject.SetActive(true);
                count++;
            }
            for (int i = count; i < pool.Count; i++)
            {
                if (pool[i] != null && pool[i].gameObject.activeSelf) pool[i].gameObject.SetActive(false);
            }
            active = count;
        }

        LineRenderer Acquire(int index)
        {
            if (index < pool.Count && pool[index] == null) pool.RemoveRange(index, pool.Count - index); // 천체와 함께 지워진 선(씬 정리 중)은 풀에서 버리고 다시 만든다
            while (pool.Count <= index)
            {
                var go = new GameObject("PylonLink");
                go.transform.SetParent(transform, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = false;
                if (gm.Catalog != null) lr.sharedMaterial = gm.Catalog.pylonLinkMaterial;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.numCornerVertices = 0;
                go.SetActive(false);
                pool.Add(lr);
            }
            return pool[index];
        }
    }
}
