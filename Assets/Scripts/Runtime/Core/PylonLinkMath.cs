using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 송전탑 연결 계산용 노드 하나 (순수 값, Unity 객체를 모른다). 건물 하나에 노드 하나.
    /// </summary>
    public struct PylonNode
    {
        /// <summary>전력망 노드 번호 (<c>Building.NodeId</c>)</summary>
        public int Id;
        /// <summary>월드 위치</summary>
        public Vector3 Position;
        /// <summary>건물이 세워진 천체의 식별 번호 (<c>CelestialBody.GetInstanceID()</c>). 같으면 같은 천체. 0 = 천체 없음(연결 대상이 아니다)</summary>
        public int BodyId;
        /// <summary>송전탑인가</summary>
        public bool IsPylon;

        public PylonNode(int id, Vector3 position, int bodyId, bool isPylon)
        {
            Id = id;
            Position = position;
            BodyId = bodyId;
            IsPylon = isPylon;
        }
    }

    /// <summary>송전탑 간선 하나: 입력 노드 목록의 인덱스 두 개 (항상 A &lt; B)</summary>
    public struct PylonEdge
    {
        public int A;
        public int B;

        public PylonEdge(int a, int b)
        {
            if (a <= b)
            {
                A = a;
                B = b;
            }
            else
            {
                A = b;
                B = a;
            }
        }
    }

    /// <summary>
    /// 송전탑 '무선 근접 간선'의 순수 계산 (2차 6단계). 규칙(가장 단순한 형태):
    /// 같은 천체 위의 두 노드 중 하나 이상이 송전탑이고 두 노드의 월드 위치 직선거리 &lt;= 반경(경계 포함)이면 간선이 있다.
    /// 건물-송전탑뿐 아니라 송전탑-송전탑도 같다. 송전탑이 아닌 건물끼리는 간선이 없다. 서로 다른 천체(또는 천체 없음)는 연결되지 않는다.
    /// 목록을 입력받아 간선 목록을 내놓는 함수이므로 EditMode 에서 그대로 시험한다. 반경 안에 있는지만 보고 전력/전선은 모른다 - 전력망 통합은
    /// <see cref="PylonLinkMath.ConnectInto"/> 가 간선을 <see cref="PowerGraph"/> 에 이어 주고, 연결 요소(전력망)는 PowerGraph 가 푼다.
    /// 비용: O(송전탑 수 x 노드 수). 건설/파괴 이벤트 때만 부른다 (PowerNetwork 가 매 프레임 부르지 않는다).
    /// </summary>
    public static class PylonLinkMath
    {
        /// <summary>
        /// 간선 목록을 만든다 (edges 를 비우고 채운다). 반환값은 간선 수. 반경 &lt;= 0 이면 간선이 없다.
        /// 송전탑 쌍은 한 번만 센다. 순서는 입력 순서로 정해진다(송전탑 인덱스 오름차순, 그 안에서 상대 인덱스 오름차순).
        /// 거리 비교는 double 로 한다 (6000m 좌표의 float 뺄셈 오차 없이 경계 포함 판정).
        /// </summary>
        public static int Compute(IReadOnlyList<PylonNode> nodes, float radius, List<PylonEdge> edges)
        {
            edges.Clear();
            if (nodes == null || !(radius > 0f)) return 0;

            double r2 = (double)radius * radius;
            int n = nodes.Count;
            for (int i = 0; i < n; i++)
            {
                PylonNode p = nodes[i];
                if (!p.IsPylon || p.BodyId == 0) continue;
                for (int j = 0; j < n; j++)
                {
                    if (j == i) continue;
                    PylonNode o = nodes[j];
                    if (o.IsPylon && j < i) continue;       // 송전탑 쌍은 한 번만
                    if (o.BodyId != p.BodyId) continue;     // 같은 천체일 때만 (BodyId 0 은 p 가 0 이 아니므로 여기서 걸러진다)
                    double dx = (double)p.Position.x - o.Position.x;
                    double dy = (double)p.Position.y - o.Position.y;
                    double dz = (double)p.Position.z - o.Position.z;
                    if (dx * dx + dy * dy + dz * dz <= r2) edges.Add(new PylonEdge(i, j));
                }
            }
            return edges.Count;
        }

        /// <summary>간선들을 전력망 그래프에 잇는다 (전선 간선과 같은 그래프에 더해 연결 요소를 구한다). 그래프에 없는 노드의 간선은 무시된다.</summary>
        public static void ConnectInto(PowerGraph graph, IReadOnlyList<PylonNode> nodes, IReadOnlyList<PylonEdge> edges)
        {
            for (int i = 0; i < edges.Count; i++)
            {
                graph.Connect(nodes[edges[i].A].Id, nodes[edges[i].B].Id);
            }
        }
    }
}
