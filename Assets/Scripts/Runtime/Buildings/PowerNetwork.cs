using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 전선(간선)과 시설(노드)을 관리하고 전력망별 생산/소비를 계산한다.
    /// 전선으로 이어진 시설 묶음 하나가 곧 전력망 하나이며, 전선을 끊으면 망이 분리된다.
    /// 계산 자체는 순수 클래스 PowerGraph가 맡는다.
    /// </summary>
    public sealed class PowerNetwork
    {
        public sealed class Link
        {
            public Building A;
            public Building B;

            public Link(Building a, Building b)
            {
                A = a;
                B = b;
            }

            public bool Involves(Building b) => A == b || B == b;
        }

        readonly List<Link> links = new List<Link>();
        readonly PowerGraph graph = new PowerGraph();
        readonly Dictionary<int, PowerGrid> gridOfNode = new Dictionary<int, PowerGrid>();
        List<PowerGrid> grids = new List<PowerGrid>();
        bool dirty = true;
        int lastFrame = -1;
        int version;

        /// <summary>전선 구조가 바뀔 때(연결/해제/건물 제거/교체)</summary>
        public event Action Changed;

        public IReadOnlyList<Link> Links => links;

        public IReadOnlyList<PowerGrid> Grids
        {
            get
            {
                Refresh();
                return grids;
            }
        }

        public float TotalProduction { get; private set; }
        public float TotalConsumption { get; private set; }

        /// <summary>
        /// 전력 구조/상태가 바뀔 때마다(MarkDirty · 연결 · 해제 · 건물 제거 · 교체) 올라가는 번호. 전력망 결과에 의존하는 캐시(레이더 효율 -> 탐지 고도)가
        /// 프레임을 기다리지 않고 같은 프레임 안의 변화를 알아채는 데 쓴다 (값 비교만 하므로 매우 싸다).
        /// </summary>
        public int Version => version;

        public void MarkDirty()
        {
            dirty = true;
            version++;
        }

        public bool IsLinked(Building a, Building b) => FindLink(a, b) != null;

        /// <summary>두 시설을 전선으로 잇는다. 이미 이어졌거나 잘못된 입력이면 false.</summary>
        public bool Connect(Building a, Building b)
        {
            if (a == null || b == null || a == b || a.IsDestroyed || b.IsDestroyed) return false;
            if (FindLink(a, b) != null) return false;
            links.Add(new Link(a, b));
            MarkDirty();
            Changed?.Invoke();
            return true;
        }

        /// <summary>전선을 끊는다. 이어져 있지 않았으면 false.</summary>
        public bool Disconnect(Building a, Building b)
        {
            Link link = FindLink(a, b);
            if (link == null) return false;
            links.Remove(link);
            MarkDirty();
            Changed?.Invoke();
            return true;
        }

        /// <summary>시설이 사라질 때 그 시설에 붙은 전선을 모두 제거한다. 제거한 전선 수를 반환.</summary>
        public int RemoveBuilding(Building b)
        {
            int removed = links.RemoveAll(l => l.Involves(b));
            MarkDirty();
            if (removed > 0) Changed?.Invoke();
            return removed;
        }

        /// <summary>시설을 새 프리팹으로 교체(업그레이드)할 때 전선을 새 시설로 옮긴다.</summary>
        public void Replace(Building oldBuilding, Building newBuilding)
        {
            for (int i = 0; i < links.Count; i++)
            {
                if (links[i].A == oldBuilding) links[i].A = newBuilding;
                if (links[i].B == oldBuilding) links[i].B = newBuilding;
            }
            MarkDirty();
            Changed?.Invoke();
        }

        public PowerGrid GetGrid(Building b)
        {
            Refresh();
            return b != null && gridOfNode.TryGetValue(b.NodeId, out PowerGrid g) ? g : null;
        }

        /// <summary>구조가 바뀌었거나 프레임이 넘어갔으면 다시 계산한다. (시설이 수십 개라 매 프레임 계산해도 가볍다)</summary>
        public void Refresh(bool force = false)
        {
            int frame = Time.frameCount;
            if (!force && !dirty && frame == lastFrame) return;
            dirty = false;
            lastFrame = frame;

            links.RemoveAll(l => l.A == null || l.B == null || l.A.IsDestroyed || l.B.IsDestroyed);

            graph.Clear();
            List<Building> all = Building.All;
            for (int i = 0; i < all.Count; i++)
            {
                graph.SetNode(all[i].NodeId, all[i].Production, all[i].Consumption);
            }
            for (int i = 0; i < links.Count; i++)
            {
                graph.Connect(links[i].A.NodeId, links[i].B.NodeId);
            }

            grids = graph.Solve();
            gridOfNode.Clear();
            TotalProduction = 0f;
            TotalConsumption = 0f;
            for (int i = 0; i < grids.Count; i++)
            {
                PowerGrid g = grids[i];
                for (int j = 0; j < g.NodeIds.Count; j++) gridOfNode[g.NodeIds[j]] = g;
                TotalProduction += g.Production;
                TotalConsumption += g.Consumption;
            }
        }

        Link FindLink(Building a, Building b)
        {
            if (a == null || b == null) return null;
            for (int i = 0; i < links.Count; i++)
            {
                Link l = links[i];
                if ((l.A == a && l.B == b) || (l.A == b && l.B == a)) return l;
            }
            return null;
        }
    }
}
