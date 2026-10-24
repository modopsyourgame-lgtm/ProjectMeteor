using System;
using System.Collections.Generic;

namespace ProjectMeteor
{
    /// <summary>전선으로 이어진 시설 묶음(전력망) 하나의 계산 결과.</summary>
    public sealed class PowerGrid
    {
        public int Index;
        public readonly List<int> NodeIds = new List<int>();
        public float Production;
        public float Consumption;

        /// <summary>공급 충족률 0~1 (생산 ÷ 소비). 소비가 없으면 1.</summary>
        public float Satisfaction => Consumption <= 0f ? 1f : Math.Min(1f, Production / Consumption);

        public bool InShortage => Consumption > Production + 1e-4f;
    }

    /// <summary>
    /// 전력망 계산용 순수 그래프. 노드(시설)와 간선(전선)만 알고 Unity 객체는 모른다.
    /// 연결 요소(connected component)가 곧 하나의 전력망이다.
    /// </summary>
    public sealed class PowerGraph
    {
        sealed class Node
        {
            public float Production;
            public float Consumption;
            public readonly HashSet<int> Links = new HashSet<int>();
        }

        readonly Dictionary<int, Node> nodes = new Dictionary<int, Node>();

        public int NodeCount => nodes.Count;

        public bool HasNode(int id) => nodes.ContainsKey(id);

        public void Clear() => nodes.Clear();

        public void SetNode(int id, float production, float consumption)
        {
            if (!nodes.TryGetValue(id, out Node n))
            {
                n = new Node();
                nodes.Add(id, n);
            }
            n.Production = production;
            n.Consumption = consumption;
        }

        public void RemoveNode(int id)
        {
            if (!nodes.TryGetValue(id, out Node n)) return;
            foreach (int other in n.Links) nodes[other].Links.Remove(id);
            nodes.Remove(id);
        }

        /// <summary>두 노드를 잇는다. 이미 이어졌거나 잘못된 입력이면 false.</summary>
        public bool Connect(int a, int b)
        {
            if (a == b || !nodes.TryGetValue(a, out Node na) || !nodes.TryGetValue(b, out Node nb)) return false;
            if (!na.Links.Add(b)) return false;
            nb.Links.Add(a);
            return true;
        }

        /// <summary>전선을 끊는다. 연결돼 있지 않았으면 false.</summary>
        public bool Disconnect(int a, int b)
        {
            if (!nodes.TryGetValue(a, out Node na) || !nodes.TryGetValue(b, out Node nb)) return false;
            if (!na.Links.Remove(b)) return false;
            nb.Links.Remove(a);
            return true;
        }

        public bool AreLinked(int a, int b) => nodes.TryGetValue(a, out Node na) && na.Links.Contains(b);

        /// <summary>모든 연결 요소를 찾아 생산/소비 합계를 낸다. 결과 순서는 가장 작은 노드 id 기준으로 고정.</summary>
        public List<PowerGrid> Solve()
        {
            var result = new List<PowerGrid>();
            var visited = new HashSet<int>();
            var ids = new List<int>(nodes.Keys);
            ids.Sort();
            var stack = new Stack<int>();

            foreach (int start in ids)
            {
                if (!visited.Add(start)) continue;

                var grid = new PowerGrid { Index = result.Count };
                stack.Push(start);
                while (stack.Count > 0)
                {
                    int id = stack.Pop();
                    Node n = nodes[id];
                    grid.NodeIds.Add(id);
                    grid.Production += n.Production;
                    grid.Consumption += n.Consumption;
                    foreach (int next in n.Links)
                    {
                        if (visited.Add(next)) stack.Push(next);
                    }
                }
                grid.NodeIds.Sort();
                result.Add(grid);
            }
            return result;
        }
    }
}
