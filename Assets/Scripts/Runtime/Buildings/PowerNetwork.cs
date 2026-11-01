using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 전선(간선)과 시설(노드)을 관리하고 전력망별 생산/소비를 계산한다.
    /// 전선으로 이어진 시설 묶음 하나가 곧 전력망 하나이며, 전선을 끊으면 망이 분리된다.
    /// 계산 자체는 순수 클래스 PowerGraph가 맡는다.
    /// 2차 6단계: 송전탑의 '무선 근접 간선'(같은 천체에서 거리 &lt;= 반경인 건물/송전탑, 순수 계산 <see cref="PylonLinkMath"/>)을 전선 간선에 더해 같은 그래프에서 푼다.
    /// 근접 간선은 건물이 생기거나 사라질 때(<see cref="MarkLinksDirty"/>)와 반경 설정이 바뀔 때만 다시 계산한다.
    /// 2차 9단계: 전선은 같은 천체 위 건물끼리만 이을 수 있고(<see cref="Connect"/> 가 거부), 송신기-수신기가 '연결됨'인 쌍(<see cref="TransmissionSystem"/> 이 매 프레임 평가)도
    /// 간선으로 더해 같은 그래프에서 푼다. 연결된 쌍의 집합이 바뀔 때만(<see cref="SetTransmissionPairs"/>) 전력망을 다시 풀게 표시한다.
    /// </summary>
    public sealed class PowerNetwork
    {
        public sealed class Link
        {
            public Building A;
            public Building B;

            /// <summary>
            /// 이 전선에 지불한 자원 (3차 3단계: 25m 당 1, 올림). 전선 도구(<see cref="WireService"/>)가 이을 때 저장해 두므로 나중에 설정이 바뀌어도 철거 환불이 정확하다.
            /// 규칙 없이 직접 <see cref="PowerNetwork.Connect"/> 로 이은 전선(시험 · 근접 간선 · 송수신기 쌍)은 0 이라 환불도 0.
            /// </summary>
            public int Cost;

            public Link(Building a, Building b, int cost = 0)
            {
                A = a;
                B = b;
                Cost = cost;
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

        // 공개 GameConfig 필드는 이벤트 없이도 직접 바뀔 수 있다. 값 스냅샷은 재사용하고 배열 용량이 늘 때만 할당한다.
        readonly Func<GameConfig> configSource;
        static readonly float DefaultPylonRadius = new PylonConfig().radius;
        float[] seenOutputs = Array.Empty<float>();
        int seenOutputCount;
        float[] seenUpgradeRatios = Array.Empty<float>();
        int seenUpgradeRatioCount, seenTierMaxLevel;
        bool settingsSeen;
        float seenAsteroidMultiplier, seenTurretUse, seenLauncherUse, seenLaserUse, seenShieldUse, seenRadarUse, seenPylonRadius;

        // 송전탑 근접 간선 (2차 6단계). pylonNodes 는 마지막 재계산 때의 건물 목록(위치 · 천체 · 종류), pylonBuildings 는 같은 순서의 건물, pylonEdges 는 그 인덱스 간선.
        readonly Func<float> pylonRadius;
        readonly List<PylonNode> pylonNodes = new List<PylonNode>();
        readonly List<Building> pylonBuildings = new List<Building>();
        readonly List<PylonEdge> pylonEdges = new List<PylonEdge>();
        readonly List<Link> pylonLinks = new List<Link>();
        bool pylonLinksDirty;   // 처음에는 건물이 없어 계산할 것이 없다. 건물이 생기거나 사라질 때 표시된다
        int pylonRecomputeCount;
        int pylonLinkVersion;

        // 송신기-수신기 '연결됨' 쌍 (2차 9단계). TransmissionSystem 이 평가한 결과의 집합이 바뀔 때만 갈아 끼운다.
        readonly List<Link> transmissionLinks = new List<Link>();
        int transmissionRecomputeCount;

        // 전선 환불 (3차 3단계): 지불한 전선(Link.Cost > 0)이 철거 · 건물 파괴로 사라질 때 그 합계를 이 통로로 돌려준다 (게임에서는 지갑에 더하고 알린다).
        readonly Action<int> refundSink;
        readonly Action<int, CelestialBody, Vector3> locatedRefundSink;

        /// <param name="pylonRadiusSource">송전탑 연결 반경(m)을 돌려주는 함수. 있으면 settingsSource보다 우선하며, 둘 다 null이면 코드 기본값</param>
        /// <param name="refund">지불한 전선이 사라질 때 환불 자원을 받는 통로 (게임에서는 GameManager 가 지갑에 더한다). null 이면 환불하지 않는다</param>
        /// <param name="settingsSource">전력 생산/소비 설정의 직접 변경을 감지하는 통로. 게임에서는 현재 GameConfig를 돌려준다.</param>
        public PowerNetwork(Func<float> pylonRadiusSource = null, Action<int> refund = null, Func<GameConfig> settingsSource = null,
            Action<int, CelestialBody, Vector3> refundAt = null)
        {
            pylonRadius = pylonRadiusSource;
            refundSink = refund;
            locatedRefundSink = refundAt;
            configSource = settingsSource;
        }

        /// <summary>성능 비교 전용: true이면 변경이 없어도 기존처럼 프레임마다 한 번 다시 푼다. 실제 게임 기본값은 false.</summary>
        public bool LegacyRefreshPerFrame { get; set; }

        /// <summary>관찰용: 그래프를 실제로 푼 횟수. 캐시된 결과를 읽을 때는 증가하지 않는다.</summary>
        public int SolveCount { get; private set; }

        /// <summary>전선 구조가 바뀔 때(연결/해제/건물 제거/교체)</summary>
        public event Action Changed;

        /// <summary>송전탑 근접 간선의 구성이 실제로 바뀌었을 때(재계산 결과가 이전과 다를 때만) 한 번 불린다. 표시(<see cref="PylonLinkView"/>)가 이때만 선을 다시 놓는다.</summary>
        public event Action PylonLinksChanged;

        public IReadOnlyList<Link> Links => links;

        /// <summary>연결된 송신기-수신기 쌍이 바뀔 때(연결됨 &lt;-&gt; 끊김, 짝짓기 · 해제, 파괴)마다 한 번 불린다. 표시(<see cref="TransmissionLinkView"/>)가 선을 다시 배정한다.</summary>
        public event Action TransmissionLinksChanged;

        /// <summary>지금 '연결됨'인 송신기-수신기 쌍 (전선 <see cref="Links"/> · 송전탑 간선 <see cref="PylonLinks"/> 와 따로, 전력망 계산은 셋을 합쳐서 푼다)</summary>
        public IReadOnlyList<Link> TransmissionLinks => transmissionLinks;

        /// <summary>
        /// 관찰용(테스트): 연결된 송수신기 쌍의 집합이 바뀌어 전력망을 다시 풀게 표시한 횟수. 연결 상태가 바뀔 때(와 짝짓기 · 파괴로 집합이 바뀔 때)만 올라가야 한다 -
        /// 프레임이 지나도, 연결 상태가 그대로면 안 올라간다.
        /// </summary>
        public int TransmissionRecomputeCount => transmissionRecomputeCount;

        /// <summary>
        /// 송전탑 근접 간선 (건물-송전탑, 송전탑-송전탑). 전선 <see cref="Links"/> 와 따로 들고, 전력망 계산은 둘을 합쳐서 푼다.
        /// 읽을 때 재계산 표시가 있으면 먼저 한 번 다시 계산한다.
        /// </summary>
        public IReadOnlyList<Link> PylonLinks
        {
            get
            {
                SyncPylonLinks();
                return pylonLinks;
            }
        }

        /// <summary>관찰용(테스트): 근접 간선을 실제로 다시 계산한 횟수. 건물 구성/반경 변경 때만 증가한다 (프레임 경과/소비 변경에는 증가하지 않는다).</summary>
        public int PylonRecomputeCount => pylonRecomputeCount;

        /// <summary>근접 간선 구성이 바뀔 때마다 올라가는 번호 (재계산했어도 결과가 같으면 그대로)</summary>
        public int PylonLinkVersion => pylonLinkVersion;

        /// <summary>근접 간선 재계산이 예약돼 있는가 (다음 질의 때 한 번 계산한다)</summary>
        public bool PylonLinksDirty => pylonLinksDirty;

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
        public int Version
        {
            get
            {
                ObserveSettings(); // 탐지는 GetGrid보다 Version을 먼저 읽으므로 설정 변경도 여기서 즉시 드러내야 한다.
                return version;
            }
        }

        float seenNukeUse, seenHeadquartersProduction;
        void ObserveSettings()
        {
            GameConfig settings = configSource != null ? configSource() : null;
            bool hasSettings = settings != null;
            float[] outputs = hasSettings ? settings.energy.outputByTier : null;
            int count = outputs != null ? outputs.Length : 0;
            bool powerChanged = count != seenOutputCount;
            if (seenOutputs.Length < count) seenOutputs = new float[Mathf.NextPowerOfTwo(Mathf.Max(count, 4))];
            for (int i = 0; i < count; i++) powerChanged |= Observe(ref seenOutputs[i], outputs[i]);
            seenOutputCount = count;

            float[] ratios = hasSettings ? settings.energy.upgradeCostRatios : null;
            int ratioCount = ratios != null ? ratios.Length : 0;
            powerChanged |= ratioCount != seenUpgradeRatioCount;
            if (seenUpgradeRatios.Length < ratioCount) seenUpgradeRatios = new float[Mathf.NextPowerOfTwo(Mathf.Max(ratioCount, 4))];
            for (int i = 0; i < ratioCount; i++) powerChanged |= Observe(ref seenUpgradeRatios[i], ratios[i]);
            seenUpgradeRatioCount = ratioCount;
            int maxLevel = hasSettings ? settings.energy.tierMaxLevel : 0;
            powerChanged |= maxLevel != seenTierMaxLevel;
            seenTierMaxLevel = maxLevel;

            powerChanged |= Observe(ref seenAsteroidMultiplier, hasSettings ? settings.asteroid.extractorOutputMultiplier : 0f);
            powerChanged |= Observe(ref seenTurretUse, hasSettings ? settings.turret.energyConsumption : 0f);
            powerChanged |= Observe(ref seenLauncherUse, hasSettings ? settings.missileLauncher.energyConsumption : 0f);
            powerChanged |= Observe(ref seenNukeUse, hasSettings ? settings.nuke.energyConsumption : 0f);
            powerChanged |= Observe(ref seenHeadquartersProduction, hasSettings && settings.headquarters != null ? settings.headquarters.production : 0f);
            powerChanged |= Observe(ref seenLaserUse, hasSettings ? settings.laser.energyConsumption : 0f);
            powerChanged |= Observe(ref seenShieldUse, hasSettings ? settings.shield.energyConsumption : 0f);
            powerChanged |= Observe(ref seenRadarUse, hasSettings ? settings.radar.energyConsumption : 0f);
            float radius = pylonRadius != null ? pylonRadius() : hasSettings ? settings.pylon.radius : DefaultPylonRadius;
            bool radiusChanged = Observe(ref seenPylonRadius, radius);
            if (!settingsSeen)
            {
                settingsSeen = true;
                return; // 생성 당시 dirty=true인 첫 풀이에 반영한다.
            }
            if (radiusChanged) MarkLinksDirty();
            else if (powerChanged) MarkDirty();
        }

        static bool Observe(ref float previous, float current)
        {
            bool changed = !previous.Equals(current); // NaN도 같은 값이면 매 질의마다 무효화하지 않는다.
            previous = current;
            return changed;
        }

        public void MarkDirty()
        {
            dirty = true;
            version++;
        }

        /// <summary>
        /// 건물이 생기거나 사라졌다(또는 위치/반경 설정을 코드가 바꿨다): 송전탑 근접 간선을 다음 질의 때 다시 계산하도록 표시하고 전력망도 다시 풀게 한다.
        /// 계산을 여기서 바로 하지 않는 이유: 방금 생성한 건물의 위치가 정해진 뒤에 읽고, 한 프레임에 건물 여럿이 생겨도 한 번만 계산하려는 것이다.
        /// </summary>
        public void MarkLinksDirty()
        {
            pylonLinksDirty = true;
            MarkDirty();
        }

        public bool IsLinked(Building a, Building b) => FindLink(a, b) != null;

        /// <summary>두 건물이 '연결됨'인 송신기-수신기 쌍인가 (전선은 <see cref="IsLinked"/>)</summary>
        public bool IsTransmissionLinked(Building a, Building b)
        {
            for (int i = 0; i < transmissionLinks.Count; i++)
            {
                Link l = transmissionLinks[i];
                if ((l.A == a && l.B == b) || (l.A == b && l.B == a)) return true;
            }
            return false;
        }

        /// <summary>
        /// 연결된 송신기-수신기 쌍의 집합을 갱신한다 (<see cref="TransmissionSystem.Evaluate"/> 가 매 프레임 부른다). 이전 집합과 같으면 아무것도 하지 않고 false -
        /// 프레임마다 전력망을 다시 풀게 표시하지 않는다. 달라졌을 때만 간선을 갈아 끼우고 전력망을 다시 풀게 표시한 뒤(<see cref="MarkDirty"/>)
        /// <see cref="TransmissionLinksChanged"/> 를 부르고 true.
        /// </summary>
        public bool SetTransmissionPairs(IReadOnlyList<BuildingPair> pairs)
        {
            bool same = pairs.Count == transmissionLinks.Count;
            for (int i = 0; same && i < pairs.Count; i++)
            {
                same = transmissionLinks[i].A == pairs[i].A && transmissionLinks[i].B == pairs[i].B;
            }
            if (same) return false;

            transmissionLinks.Clear();
            for (int i = 0; i < pairs.Count; i++) transmissionLinks.Add(new Link(pairs[i].A, pairs[i].B));
            transmissionRecomputeCount++;
            MarkDirty();
            TransmissionLinksChanged?.Invoke();
            return true;
        }

        /// <summary>
        /// 두 건물을 전선으로 이을 수 있는가: 송수신기를 포함해 같은 천체 위의 건물끼리만 가능하다.
        /// 3차 3단계: 송수신기도 일반 건물 · 전선 기둥 · 송전탑과 전선으로 이을 수 있다 (연결 수 1). 길이 · 연결 수 · 비용은 <see cref="WireService"/> 가 본다.
        /// 천체가 다른 건물 사이에는 전선이 없다(송신기/수신기가 그 일을 한다).
        /// </summary>
        public static bool CanWire(Building a, Building b)
        {
            if (a == null || b == null) return false;
            return a.Body == b.Body;
        }

        /// <summary>전선을 이을 수 없는 이유 문구 (<see cref="CanWire"/> 가 false 일 때). 이을 수 있으면 빈 문자열</summary>
        public static string WireRefusal(Building a, Building b)
        {
            if (a == null || b == null) return string.Empty;
            return a.Body == b.Body ? string.Empty : DifferentBodyMessage;
        }

        /// <summary>그 건물에 이어진 <b>전선</b> 수 (3차 3단계: 연결 수 한도 판정. 송전탑 근접 자동 연결과 송수신기 짝은 세지 않는다)</summary>
        public int WireCountOf(Building b)
        {
            int count = 0;
            for (int i = 0; i < links.Count; i++)
            {
                if (links[i].Involves(b)) count++;
            }
            return count;
        }

        /// <summary>두 건물을 잇는 전선 (없으면 null)</summary>
        public Link LinkBetween(Building a, Building b) => FindLink(a, b);

        /// <summary>천체가 다른 건물 사이에 전선을 이으려 할 때의 알림 문구</summary>
        public const string DifferentBodyMessage = "다른 천체의 건물과는 전선으로 이을 수 없습니다 (송신기/수신기를 쓰세요)";

        /// <summary>두 건물이 송전탑 근접 간선으로 이어져 있는가 (전선은 <see cref="IsLinked"/>)</summary>
        public bool IsPylonLinked(Building a, Building b)
        {
            IReadOnlyList<Link> list = PylonLinks;
            for (int i = 0; i < list.Count; i++)
            {
                Link l = list[i];
                if ((l.A == a && l.B == b) || (l.A == b && l.B == a)) return true;
            }
            return false;
        }

        /// <summary>건물에 근접 간선으로 이어진 건물 수와 송전탑 수 (송전탑 정보 패널용). 간선이 없으면 0, 0.</summary>
        public void CountPylonLinks(Building b, out int buildings, out int pylons)
        {
            buildings = 0;
            pylons = 0;
            if (b == null) return;
            IReadOnlyList<Link> list = PylonLinks;
            for (int i = 0; i < list.Count; i++)
            {
                Link l = list[i];
                Building other = l.A == b ? l.B : (l.B == b ? l.A : null);
                if (other == null) continue;
                if (other.Kind == BuildingKind.Pylon) pylons++;
                else buildings++;
            }
        }

        /// <summary>
        /// 두 시설을 전선으로 잇는다 (<b>규칙 없는 원시 연산</b>: 길이 · 연결 수 · 비용을 보지 않는다 - 테스트 픽스처가 수 km 떨어진 건물과 허브형 다중 연결을 이 함수로 만든다.
        /// 플레이어의 전선 도구는 규칙을 지키는 <see cref="WireService.TryConnect"/> 를 쓴다). 이미 이어졌거나 잘못된 입력이면 false. 천체가 다른 건물 사이와 송수신기끼리는 이을 수 없다(<see cref="CanWire"/>).
        /// <paramref name="cost"/> 는 이 전선에 지불한 자원이다 (철거 · 파괴 때 돌려준다). 기본 0.
        /// </summary>
        public bool Connect(Building a, Building b, int cost = 0)
        {
            if (a == null || b == null || a == b || a.IsDestroyed || b.IsDestroyed) return false;
            if (!CanWire(a, b)) return false;
            if (FindLink(a, b) != null) return false;
            links.Add(new Link(a, b, Mathf.Max(0, cost)));
            MarkDirty();
            Changed?.Invoke();
            return true;
        }

        /// <summary>전선을 끊는다. 이어져 있지 않았으면 false. 지불한 전선이면 그 자원을 환불한다 (<see cref="Disconnect(Building, Building, out int)"/>).</summary>
        public bool Disconnect(Building a, Building b)
        {
            return Disconnect(a, b, out _);
        }

        /// <summary>전선을 끊는다 (3차 3단계: 우클릭 철거). 이어져 있지 않았으면 false. 지불한 자원(<see cref="Link.Cost"/>)은 <paramref name="refund"/> 로 돌려주고 환불 통로로 지갑에 더한다.</summary>
        public bool Disconnect(Building a, Building b, out int refund)
        {
            refund = 0;
            Link link = FindLink(a, b);
            if (link == null) return false;
            links.Remove(link);
            refund = link.Cost;
            MarkDirty();
            Changed?.Invoke();
            Refund(refund, a != null ? a : b);
            return true;
        }

        /// <summary>
        /// 시설이 사라질 때 그 시설에 붙은 전선을 모두 제거한다 (송전탑 근접 간선도 다시 계산하게 표시한다). 지불한 전선(<see cref="Link.Cost"/> > 0)은 합계를 한 번에 환불한다 (3차 3단계:
        /// 기둥이나 건물이 파괴 · 철거되면 붙은 전선도 제거되고 지불액을 돌려준다. 시설 자체의 건설 비용은 돌려주지 않는다). 제거한 전선 수를 반환.
        /// </summary>
        public int RemoveBuilding(Building b)
        {
            int refund = 0;
            int removed = 0;
            for (int i = links.Count - 1; i >= 0; i--)
            {
                if (!links[i].Involves(b)) continue;
                refund += links[i].Cost;
                links.RemoveAt(i);
                removed++;
            }
            MarkLinksDirty();
            if (removed > 0) Changed?.Invoke();
            Refund(refund, b);
            return removed;
        }

        void Refund(int amount, Building endpoint)
        {
            if (amount <= 0) return;
            if (locatedRefundSink != null)
                locatedRefundSink(amount, endpoint != null ? endpoint.Body : null, endpoint != null ? endpoint.transform.position : Vector3.zero);
            else refundSink?.Invoke(amount);
        }

        /// <summary>시설을 새 프리팹으로 교체(업그레이드)할 때 전선을 새 시설로 옮긴다.</summary>
        public void Replace(Building oldBuilding, Building newBuilding)
        {
            for (int i = 0; i < links.Count; i++)
            {
                if (links[i].A == oldBuilding) links[i].A = newBuilding;
                if (links[i].B == oldBuilding) links[i].B = newBuilding;
            }
            MarkLinksDirty();
            Changed?.Invoke();
        }

        public PowerGrid GetGrid(Building b)
        {
            Refresh();
            return b != null && gridOfNode.TryGetValue(b.NodeId, out PowerGrid g) ? g : null;
        }

        /// <summary>구조·생산·소비 또는 설정이 바뀔 때만 다시 계산한다. force와 성능 비교용 LegacyRefreshPerFrame은 명시적으로 재계산한다.</summary>
        public void Refresh(bool force = false)
        {
            ObserveSettings();
            int frame = Time.frameCount;
            if (!force && !dirty && (!LegacyRefreshPerFrame || frame == lastFrame)) return;
            dirty = false;
            lastFrame = frame;

            SyncPylonLinks(); // 건물이 생기거나 사라진 이벤트가 있었을 때만 실제로 계산한다 (그 밖에는 지난번 간선을 그대로 쓴다)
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
            PylonLinkMath.ConnectInto(graph, pylonNodes, pylonEdges); // 전선 간선 + 송전탑 근접 간선이 한 그래프에서 연결 요소(전력망)가 된다
            for (int i = 0; i < transmissionLinks.Count; i++)
            {
                // 연결된 송신기-수신기 쌍도 간선이다 (양방향: 이름은 표시용). 쌍 집합이 바뀌었을 때만 transmissionLinks 가 바뀐다 - 여기서는 그래프에 잇기만 한다
                Link l = transmissionLinks[i];
                if (l.A == null || l.B == null || l.A.IsDestroyed || l.B.IsDestroyed) continue;
                graph.Connect(l.A.NodeId, l.B.NodeId);
            }

            grids = graph.Solve();
            SolveCount++;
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

        /// <summary>
        /// 근접 간선 재계산이 예약돼 있으면 지금 한 번 다시 계산한다 (예약이 없으면 아무것도 안 한다). 결과 구성이 이전과 다를 때만
        /// <see cref="PylonLinkVersion"/> 을 올리고 <see cref="PylonLinksChanged"/> 를 부른다.
        /// </summary>
        public void SyncPylonLinks()
        {
            ObserveSettings();
            if (!pylonLinksDirty) return;
            pylonLinksDirty = false;
            pylonRecomputeCount++;

            pylonNodes.Clear();
            pylonBuildings.Clear();
            List<Building> all = Building.All;
            bool anyPylon = false;
            for (int i = 0; i < all.Count; i++)
            {
                Building b = all[i];
                if (b == null || b.IsDestroyed) continue;
                CelestialBody body = b.Body;
                bool isPylon = b.Kind == BuildingKind.Pylon;
                anyPylon |= isPylon;
                pylonNodes.Add(new PylonNode(b.NodeId, b.transform.position, body != null ? body.GetInstanceID() : 0, isPylon));
                pylonBuildings.Add(b);
            }

            if (anyPylon) PylonLinkMath.Compute(pylonNodes, seenPylonRadius, pylonEdges);
            else pylonEdges.Clear();

            bool changed = pylonEdges.Count != pylonLinks.Count;
            for (int i = 0; !changed && i < pylonEdges.Count; i++)
            {
                Building a = pylonBuildings[pylonEdges[i].A];
                Building b = pylonBuildings[pylonEdges[i].B];
                if (pylonLinks[i].A != a || pylonLinks[i].B != b) changed = true;
            }
            if (!changed) return;

            pylonLinks.Clear();
            for (int i = 0; i < pylonEdges.Count; i++)
            {
                pylonLinks.Add(new Link(pylonBuildings[pylonEdges[i].A], pylonBuildings[pylonEdges[i].B]));
            }
            pylonLinkVersion++;
            PylonLinksChanged?.Invoke();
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
