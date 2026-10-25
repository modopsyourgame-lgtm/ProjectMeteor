using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 송신기-수신기 연결선 표시 (2차 9단계): '연결됨'인 쌍마다 두 안테나 지점 사이에 가는 발광 선(전선의 청록 · 송전탑 연결선의 마젠타와 다른 금빛)을 긋는다. 끊긴 쌍과 짝 없는 송수신기에는 선이 없다.
    /// 선은 풀링한 월드 좌표 LineRenderer 다 - 양 끝이 서로 다른 천체 위(또는 같은 행성 위 먼 곳)에 있고 행성이 자전하고 소행성이 공전하므로
    /// 선을 어느 천체의 자식으로 둘 수 없다. 그래서 <b>연결된 쌍의 집합이 바뀔 때</b>(<see cref="PowerNetwork.TransmissionLinksChanged"/>) 선을 쌍에 배정하고,
    /// <b>매 프레임 LateUpdate</b>(행성 -100 · 소행성 -50 의 Update 가 모두 끝난 뒤)에 양 끝점을 두 안테나 지점의 지금 위치로 다시 쓴다.
    /// 7단계의 천체 간 전선(WireView)이 하던 끝점 재계산과 같은 방식이다.
    /// </summary>
    public sealed class TransmissionLinkView : MonoBehaviour
    {
        GameManager gm;
        readonly List<LineRenderer> pool = new List<LineRenderer>();
        readonly List<RelayNode> endsA = new List<RelayNode>();
        readonly List<RelayNode> endsB = new List<RelayNode>();
        int active;

        /// <summary>지금 보이는 연결선 수 (= 연결된 송수신기 쌍 수)</summary>
        public int ActiveCount => active;

        /// <summary>지금까지 만든 선 객체 수 (풀 크기)</summary>
        public int PoolSize => pool.Count;

        /// <summary>관찰용(테스트): 선을 쌍에 다시 배정한 횟수. 연결된 쌍의 집합이 바뀔 때만 올라간다</summary>
        public int RebuildCount { get; private set; }

        /// <summary>관찰용(테스트): 양 끝점을 다시 쓴 횟수 (LateUpdate 마다 선이 있으면 선 하나당 1)</summary>
        public long EndpointWriteCount { get; private set; }

        /// <summary>보이는 선 i (0 ~ ActiveCount-1) - 연결된 쌍 i 와 같은 순서</summary>
        public LineRenderer LineAt(int index) => pool[index];

        public void Init(GameManager manager)
        {
            gm = manager;
            gm.Power.TransmissionLinksChanged += Rebuild;
        }

        void OnDestroy()
        {
            if (gm != null && gm.Power != null) gm.Power.TransmissionLinksChanged -= Rebuild;
            for (int i = 0; i < pool.Count; i++)
            {
                if (pool[i] != null) Destroy(pool[i].gameObject);
            }
            pool.Clear();
        }

        void LateUpdate()
        {
            RefreshEndpoints();
        }

        /// <summary>연결된 쌍을 선에 배정한다 (선을 켜고 끄고 재질 · 굵기를 정한다). 끝점은 <see cref="RefreshEndpoints"/> 가 쓴다.</summary>
        void Rebuild()
        {
            RebuildCount++;
            IReadOnlyList<PowerNetwork.Link> links = gm.Power.TransmissionLinks;
            endsA.Clear();
            endsB.Clear();
            int count = 0;
            for (int i = 0; i < links.Count; i++)
            {
                var a = links[i].A as RelayNode;
                var b = links[i].B as RelayNode;
                if (a == null || b == null) continue;

                LineRenderer lr = Acquire(count);
                lr.positionCount = 2;
                lr.widthMultiplier = gm.Config.transmission.linkWidth;
                lr.gameObject.SetActive(true);
                endsA.Add(a);
                endsB.Add(b);
                count++;
            }
            for (int i = count; i < pool.Count; i++)
            {
                if (pool[i] != null && pool[i].gameObject.activeSelf) pool[i].gameObject.SetActive(false);
            }
            active = count;
            RefreshEndpoints();
        }

        /// <summary>
        /// 보이는 선의 양 끝을 두 안테나 지점의 지금 월드 위치로 다시 쓴다. LateUpdate 가 매 프레임 부른다 (선이 없으면 아무 일도 하지 않는다).
        /// Update 가 안 도는 테스트는 천체를 움직인 뒤 직접 부른다.
        /// </summary>
        public void RefreshEndpoints()
        {
            for (int i = 0; i < active; i++)
            {
                RelayNode a = endsA[i], b = endsB[i];
                LineRenderer lr = pool[i];
                // 쌍 중 하나가 파괴되면 집합이 바뀌어 Rebuild 가 오지만, 그 전에 한 번 불릴 수 있어 건너뛴다
                if (lr == null || a == null || b == null) continue;
                lr.SetPosition(0, a.AntennaPosition);
                lr.SetPosition(1, b.AntennaPosition);
                EndpointWriteCount++;
            }
        }

        LineRenderer Acquire(int index)
        {
            if (index < pool.Count && pool[index] == null) pool.RemoveRange(index, pool.Count - index);
            while (pool.Count <= index)
            {
                var go = new GameObject("TransmissionLink");
                go.transform.SetParent(transform, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                if (gm.Catalog != null) lr.sharedMaterial = gm.Catalog.transmissionLinkMaterial;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.numCornerVertices = 0;
                lr.alignment = LineAlignment.View;
                go.SetActive(false);
                pool.Add(lr);
            }
            return pool[index];
        }
    }
}
