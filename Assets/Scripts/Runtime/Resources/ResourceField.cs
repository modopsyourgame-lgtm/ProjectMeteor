using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectMeteor
{
    /// <summary>결정적인 자원 배치와 영속 변이 상태. 렌더 링과 장애물 조회 캐시는 서로 독립이다.</summary>
    [DefaultExecutionOrder(110)]
    public sealed class ResourceField : MonoBehaviour, ISimStep
    {
        public static readonly ChunkId AsteroidCellId = new ChunkId(-1,0,0,0);
        public static ChunkId AsteroidCell => AsteroidCellId;
        const int BatchSize = 500;
        static readonly ResourceConfig PrefabDefaults = new ResourceConfig();

        sealed class NodeState { public int Remaining; public double RegrowAt; public ResourceKind Kind; public ResourceNode Node; }
        readonly struct Disc
        {
            public readonly Vector3 Direction;
            public readonly float Radius;
            public Disc(Vector3 direction,float radius) { Direction=direction; Radius=radius; }
        }
        sealed class BodyData
        {
            public CelestialBody Body;
            public int Salt;
            public readonly Dictionary<ResourceNodeId,NodeState> States = new Dictionary<ResourceNodeId,NodeState>();
            public readonly Dictionary<ChunkId,List<NodeState>> StatesByCell = new Dictionary<ChunkId,List<NodeState>>();
            public readonly Dictionary<ChunkId,int> ObstacleVersions = new Dictionary<ChunkId,int>();
            public readonly List<Disc> Cleared = new List<Disc>();
            // 7차 3단계: 지워진 원판을 겹치는 셀마다 색인한다. 노드 하나가 지워졌는지는 자기 셀의 원판만 보면 되므로 비용이 둥지(원판) 수에 비례하지 않는다.
            public readonly Dictionary<ChunkId,List<Disc>> DiscsByCell = new Dictionary<ChunkId,List<Disc>>();
            public ResourceNode[] Fixed;
        }
        readonly struct CellKey : IEquatable<CellKey>
        {
            public readonly BodyData Body;
            public readonly ChunkId Cell;
            public CellKey(BodyData body,ChunkId cell) { Body=body; Cell=cell; }
            public bool Equals(CellKey other) => ReferenceEquals(Body,other.Body)&&Cell.Equals(other.Cell);
            public override bool Equals(object obj) => obj is CellKey other&&Equals(other);
            public override int GetHashCode() => unchecked(Body.GetHashCode()*397^Cell.GetHashCode());
        }
        sealed class Geometry
        {
            public ResourceNode[] Nodes;
            public LinkedListNode<CellKey> Order;
            public TreeIndex Trees;
        }
        // 9차 1단계: 직사 무기의 나무 가림 검사용 색인. 셀의 나무(Wood) 노드마다 상자 경계구의 중심과 제곱 반지름(ResourceMath.RayMayHitNode 와 같은 식)을
        // 미리 구해 두고, 셀 전체를 감싸는 구도 하나 둔다. 선분이 구를 못 만나면 셀을 통째로 건너뛴다 (건너뛴 노드는 RayHitsNode 도 false 였다).
        sealed class TreeIndex
        {
            public int[] Slots;
            public Vector3[] Centers;
            public float[] BoundSqr;
            public Vector3 SphereCenter;
            public float SphereRadius;
        }
        // 선분 이웃 셀 목록의 캐시 칸. 8차의 한 칸짜리 캐시는 방어 시설마다 선분의 중심이 달라 자주 깨졌다(고정 부하 시험장에서 호출 58.99번 중 23.99번, 약 41%).
        // 칸은 셀 지오메트리를 obstacleCacheCells(LRU) 상한과 별개로 붙잡는다: 칸 하나는 MaxCachedRequiredAngle 안의 선분만 받아 약 120셀(약 0.3MB)이 최대이고 칸은 64개다.
        sealed class TreeSlot
        {
            public CelestialBody Body;
            public int Depth, Epoch, Count;
            public Vector3 Center;
            public double Cap, CosCap, SinCap;
            public Geometry[] Cells = new Geometry[0];
            public long Used;
        }
        sealed class LoadedCell
        {
            public CellKey Key;
            public ResourceNode[] Nodes;
        }
        sealed class Template
        {
            public ResourceKind Kind;
            public Mesh Mesh;
            public Material Material;
            public int Submesh;
            public Matrix4x4 Local;
            public readonly Matrix4x4[] Matrices = new Matrix4x4[BatchSize];
        }
        readonly struct VisibleNode
        {
            public readonly ResourceKind Kind;
            public readonly Matrix4x4 Matrix;
            public readonly bool Shadow;
            public VisibleNode(ResourceKind kind,Matrix4x4 matrix,bool shadow) { Kind=kind; Matrix=matrix; Shadow=shadow; }
        }

        GameManager gm;
        ResourceConfig cfg;
        bool registered;
        readonly Dictionary<CelestialBody,BodyData> bodies = new Dictionary<CelestialBody,BodyData>();
        readonly Dictionary<CellKey,Geometry> geometry = new Dictionary<CellKey,Geometry>();
        readonly LinkedList<CellKey> lru = new LinkedList<CellKey>();
        readonly Dictionary<CellKey,LoadedCell> loaded = new Dictionary<CellKey,LoadedCell>();
        readonly List<CellKey> retire = new List<CellKey>();
        readonly List<CellKey> wanted = new List<CellKey>();
        readonly HashSet<CellKey> wantedSet = new HashSet<CellKey>();
        readonly List<ChunkId> cellScratch = new List<ChunkId>();
        readonly List<ResourceNode> generationScratch = new List<ResourceNode>();
        readonly List<ResourceNode> queryScratch = new List<ResourceNode>();
        readonly List<Template> templates = new List<Template>();
        readonly List<VisibleNode> visible = new List<VisibleNode>();
        readonly Plane[] planes = new Plane[6];
        BodyData viewBody;
        Vector3 lastViewerLocal,sortDirection;
        Comparison<CellKey> byDistance;
        bool hasSelection,lastTooHigh,countsDirty;
        int loadedGeometryCount, loadedNodeCount;

        public int LoadedCellCount => loaded.Count;
        public int LoadedNodeCount
        {
            get { if (countsDirty) CountLoaded(); return loadedNodeCount; }
        }
        public int BuiltLastFrame { get; private set; }
        public int RetiredLastFrame { get; private set; }
        public int TotalBuilt { get; private set; }
        public int TotalRetired { get; private set; }
        public double LastStreamingMs { get; private set; }
        public int DrawCallsLastFrame { get; private set; }
        public int VisibleInstanceCount { get; private set; }
        public int CachedCellCount => geometry.Count;
        /// <summary>지금까지 '노드가 지워졌는가' 검사가 원판 하나와 견준 횟수의 누계 (진단 · 시험용: 셀 색인이 원판 수에 비례하지 않는지 본다)</summary>
        public long ClearedDiscChecks { get; private set; }
        /// <summary>나무 가림 검사를 한 횟수 (진단 · 시험용)</summary>
        public long TreeSegmentChecks { get; private set; }
        /// <summary>선분 이웃 셀 목록을 새로 만든 횟수 (진단 · 시험용: 방어 시설 여럿이 번갈아 물어도 칸을 다시 쓰는지 본다)</summary>
        public int TreeSlotBuilds { get; private set; }
        /// <summary>나무 가림 검사 중 캐시를 거치지 않고 색인 없는 판으로 간 횟수 (진단 · 시험용: 아주 긴 선분 · 끝점이 대척인 선분)</summary>
        public long TreeUncachedChecks { get; private set; }
        /// <summary>선분 이웃 캐시 칸들이 지금 쓰고 있는 셀 수의 합 (진단 · 시험용). 꼬리를 제대로 비우면 <see cref="TreeSlotCellsHeld"/> 와 같다.</summary>
        public int TreeSlotCellsUsed
        {
            get
            {
                int used = 0;
                for (int i = 0; i < treeSlots.Length; i++) if (treeSlots[i] != null) used += treeSlots[i].Count;
                return used;
            }
        }
        /// <summary>선분 이웃 캐시 칸들이 붙잡고 있는 셀 지오메트리 참조 수 (진단 · 시험용: 칸 꼬리를 비우는지, Configure 가 놓는지 본다)</summary>
        public int TreeSlotCellsHeld
        {
            get
            {
                int held = 0;
                for (int i = 0; i < treeSlots.Length; i++)
                {
                    TreeSlot slot = treeSlots[i];
                    if (slot == null) continue;
                    for (int c = 0; c < slot.Cells.Length; c++) if (slot.Cells[c] != null) held++;
                }
                return held;
            }
        }
        /// <summary>이 천체에 등록된 지워진 원판 수 (둥지 · 건물 · 낙하 구역)</summary>
        public int ClearedDiscCount(CelestialBody body) => body != null && bodies.TryGetValue(body,out BodyData data) ? data.Cleared.Count : 0;

        public void Configure(GameManager manager)
        {
            if (manager==null) return;
            if (gm==manager&&cfg==manager.Config.resources) { Register(); return; }
            Unregister();
            gm=manager; cfg=gm.Config.resources;
            if (byDistance==null) byDistance=CompareWanted;
            bodies.Clear(); geometry.Clear(); lru.Clear(); loaded.Clear();
            unchecked { treeEpoch++; }
            Array.Clear(treeSlots, 0, treeSlots.Length); // 낡은 칸이 옛 숲의 지오메트리를 계속 붙잡지 않게 한다 (세대 번호는 거기에 더한 안전장치)
            wanted.Clear(); wantedSet.Clear(); hasSelection=false; viewBody=null;
            loadedGeometryCount=0; loadedNodeCount=0; countsDirty=false;
            BuiltLastFrame=0; RetiredLastFrame=0; TotalBuilt=0; TotalRetired=0;
            if (cfg==null) return;
            if (gm.Planet!=null)
            {
                BodyData planet=Data(gm.Planet);
                if (gm.DropZone!=null && cfg.spawnClearRadius>0f)
                    AddDisc(planet,gm.DropZone.CenterLocal,cfg.spawnClearRadius);
            }
            for (int i=0;i<Building.All.Count;i++)
            {
                Building building=Building.All[i];
                if (building!=null&&!building.IsDestroyed&&building.Body!=null) ClearDisc(building.Body,building.transform.position,building.FootprintRadius);
            }
            ExtractTemplates();
            Register();
        }

        void OnEnable() => Register();
        void OnDisable()
        {
            Unregister();
            DrawCallsLastFrame=0; VisibleInstanceCount=0;
        }
        void Register()
        {
            if (registered||!isActiveAndEnabled||gm==null||gm.Sim==null||cfg==null||!cfg.enabled) return;
            gm.Sim.Register(this,SimPhase.World); registered=true;
        }
        void Unregister()
        {
            if (registered&&gm!=null&&gm.Sim!=null) gm.Sim.Unregister(this);
            registered=false;
        }
        void Update()
        {
            if (SimulationLoop.IsDriving) return;
            SimStep(Time.deltaTime);
        }
        public void SimStep(float h)
        {
            if (!Operational) return;
            bool changed=false;
            foreach (BodyData body in bodies.Values)
                foreach (NodeState state in body.States.Values) changed|=Regrow(body,state);
            if (changed||countsDirty) CountLoaded();
        }
        bool Operational => isActiveAndEnabled&&gm!=null&&cfg!=null&&cfg.enabled&&gm.State==GameState.Playing;

        void LateUpdate()
        {
            DrawCallsLastFrame=0; VisibleInstanceCount=0;
            if (!Operational) return;
            Camera camera=gm.MainCamera;
            Vector3 position=gm.Player!=null ? gm.Player.transform.position : camera!=null ? camera.transform.position : Vector3.zero;
            CelestialBody body=CelestialBody.Nearest(position);
            if (body==null) return;
            UpdateStreaming(body,position);
            if (camera!=null) Draw(camera);
        }

        BodyData Data(CelestialBody body)
        {
            if (bodies.TryGetValue(body,out BodyData data)) return data;
            data=new BodyData { Body=body };
            for (int i=0;i<gm.Asteroids.Count;i++) if (gm.Asteroids[i]==body) { data.Salt=i+1; break; }
            bodies.Add(body,data);
            return data;
        }

        public void UpdateStreaming(CelestialBody body,Vector3 worldPosition)
        {
            BuiltLastFrame=0; RetiredLastFrame=0;
            if (!Operational||body==null) return;
            long start=Stopwatch.GetTimestamp();
            BodyData data=Data(body);
            Vector3 local=body.transform.InverseTransformPoint(worldPosition);
            bool tooHigh=local.magnitude-body.Radius>NonNegative(cfg.maxViewerAltitude);
            float refresh=Mathf.Max(1f,Finite(cfg.refreshMeters));
            if (!hasSelection||viewBody!=data||(local-lastViewerLocal).sqrMagnitude>=refresh*refresh||tooHigh!=lastTooHigh)
            {
                wanted.Clear(); wantedSet.Clear();
                if (!tooHigh)
                {
                    if (body is Asteroid) wanted.Add(new CellKey(data,AsteroidCellId));
                    else
                    {
                        ResourceMath.CellsInCap(local,Mathf.Max(1f,Finite(cfg.viewRadius))/body.Radius,cfg.cellDepth,cellScratch);
                        for (int i=0;i<cellScratch.Count;i++) wanted.Add(new CellKey(data,cellScratch[i]));
                    }
                }
                sortDirection=local.sqrMagnitude>0f ? local.normalized : Vector3.up;
                wanted.Sort(byDistance);
                for (int i=0;i<wanted.Count;i++) wantedSet.Add(wanted[i]);
                viewBody=data; lastViewerLocal=local; hasSelection=true;
                lastTooHigh=tooHigh;
            }
            int budget=Mathf.Max(1,cfg.cellsPerFrame);
            retire.Clear();
            foreach (KeyValuePair<CellKey,LoadedCell> entry in loaded) if (!wantedSet.Contains(entry.Key)) retire.Add(entry.Key);
            for (int i=0;i<retire.Count&&budget>0;i++,budget--)
            {
                LoadedCell old=loaded[retire[i]]; loadedGeometryCount-=old.Nodes.Length;
                loaded.Remove(retire[i]); RetiredLastFrame++; TotalRetired++;
            }
            for (int i=0;i<wanted.Count&&budget>0;i++)
            {
                CellKey key=wanted[i];
                if (loaded.ContainsKey(key)) continue;
                ResourceNode[] nodes=ReadGeometry(key);
                if (loadedGeometryCount+nodes.Length>Mathf.Max(1,cfg.maxLoadedNodes)) continue;
                loaded.Add(key,new LoadedCell { Key=key,Nodes=nodes });
                loadedGeometryCount+=nodes.Length; BuiltLastFrame++; TotalBuilt++; budget--;
            }
            if (BuiltLastFrame>0||RetiredLastFrame>0||countsDirty) CountLoaded();
            LastStreamingMs=(Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency;
        }

        int CompareWanted(CellKey a,CellKey b)
        {
            if (a.Cell.Face<0||b.Cell.Face<0) return a.Cell.Face.CompareTo(b.Cell.Face);
            CubeSphere.CenterDirection(a.Cell,out double ax,out double ay,out double az);
            CubeSphere.CenterDirection(b.Cell,out double bx,out double by,out double bz);
            double first=ax*sortDirection.x+ay*sortDirection.y+az*sortDirection.z;
            double second=bx*sortDirection.x+by*sortDirection.y+bz*sortDirection.z;
            int order=second.CompareTo(first);
            if (order!=0) return order;
            order=a.Cell.Face.CompareTo(b.Cell.Face);
            if (order!=0) return order;
            order=a.Cell.X.CompareTo(b.Cell.X);
            return order!=0 ? order : a.Cell.Y.CompareTo(b.Cell.Y);
        }

        void CountLoaded()
        {
            loadedNodeCount=0;
            foreach (LoadedCell cell in loaded.Values)
                for (int i=0;i<cell.Nodes.Length;i++) if (Available(cell.Key.Body,cell.Nodes[i])) loadedNodeCount++;
            countsDirty=false;
        }

        ResourceNode[] ReadGeometry(CellKey key)
        {
            if (key.Body.Body is Asteroid)
            {
                if (!key.Cell.Equals(AsteroidCellId)) return Array.Empty<ResourceNode>();
                if (key.Body.Fixed==null) key.Body.Fixed=GenerateAsteroid(key.Body);
                return key.Body.Fixed;
            }
            return ReadGeometryEntry(key).Nodes;
        }

        /// <summary>행성(소행성이 아닌 천체)의 셀 지오메트리 항목. 오래된 순서(LRU)와 용량 규칙은 ReadGeometry 와 같다.</summary>
        Geometry ReadGeometryEntry(CellKey key)
        {
            if (geometry.TryGetValue(key,out Geometry entry))
            {
                lru.Remove(entry.Order); lru.AddLast(entry.Order); return entry;
            }
            ResourceMath.GenerateCell(cfg,key.Body.Body.Radius,key.Cell,generationScratch);
            ResourceNode[] nodes=generationScratch.ToArray();
            entry=new Geometry { Nodes=nodes,Order=lru.AddLast(key) };
            geometry.Add(key,entry);
            int cap=Mathf.Max(1,cfg.obstacleCacheCells);
            while (geometry.Count>cap)
            {
                CellKey oldest=lru.First.Value; lru.RemoveFirst(); geometry.Remove(oldest);
            }
            return entry;
        }

        ResourceNode[] GenerateAsteroid(BodyData body)
        {
            generationScratch.Clear();
            int count=Mathf.Clamp(cfg.asteroidOreCount,0,Mathf.Max(1,cfg.maxLoadedNodes));
            double chord=2.0*Math.Sin(Math.Min(Math.PI,Mathf.Max(.1f,Finite(cfg.minSpacing))/body.Body.Radius)*.5);
            double minSqr=chord*chord;
            long attempts=Math.Max(count,(long)count*count);
            for (int slot=0;slot<attempts&&generationScratch.Count<count;slot++)
            {
                ulong hash=WorldHash.Hash(cfg.seed,body.Salt,slot,-1);
                double y=WorldHash.To01(hash)*2.0-1.0, phi=WorldHash.To01(WorldHash.Mix(hash+1))*Math.PI*2.0;
                double horizontal=Math.Sqrt(Math.Max(0.0,1.0-y*y));
                Vector3 dir=new Vector3((float)(horizontal*Math.Cos(phi)),(float)y,(float)(horizontal*Math.Sin(phi)));
                bool close=false;
                for (int i=0;i<generationScratch.Count;i++) if ((generationScratch[i].LocalDirection-dir).sqrMagnitude<minSqr) { close=true; break; }
                if (close) continue;
                generationScratch.Add(new ResourceNode(new ResourceNodeId(AsteroidCellId,slot),ResourceKind.Ore,dir,Mathf.Max(.1f,Finite(cfg.oreRadius)),Mathf.Max(.1f,Finite(cfg.oreHeight)),WorldHash.To01(WorldHash.Mix(hash+2))*360f));
            }
            return generationScratch.ToArray();
        }

        public void GetNodes(CelestialBody body,ChunkId cell,List<ResourceNode> output)
        {
            output.Clear();
            if (gm==null||cfg==null||body==null) return;
            BodyData data=Data(body);
            ResourceNode[] nodes=ReadGeometry(new CellKey(data,cell));
            for (int i=0;i<nodes.Length;i++) if (Available(data,nodes[i])) output.Add(nodes[i]);
        }

        bool Find(ResourceHandle handle,out BodyData body,out ResourceNode node)
        {
            body=null; node=default;
            if (handle.Body==null||gm==null||cfg==null) return false;
            body=Data(handle.Body);
            ResourceNode[] nodes=ReadGeometry(new CellKey(body,handle.Id.Cell));
            for (int i=0;i<nodes.Length;i++) if (nodes[i].Id==handle.Id) { node=nodes[i]; return true; }
            return false;
        }
        int Initial(ResourceKind kind) => Mathf.Max(1,kind==ResourceKind.Wood ? cfg.treeYield : cfg.oreReserve);
        bool Regrow(BodyData body,NodeState state)
        {
            if (state.Remaining>0||gm.State!=GameState.Playing||gm.PlayTime<state.RegrowAt) return false;
            double blockedUntil = gm.Radiation != null ? gm.Radiation.BlockedUntil(body.Body, state.Node.LocalDirection) : 0;
            if (blockedUntil > gm.PlayTime) { state.RegrowAt = blockedUntil; return false; }
            state.Remaining=Initial(state.Kind); countsDirty=true;
            if (!Cleared(body,state.Node)) BumpObstacleVersion(body,state.Node.Id.Cell);
            return true;
        }
        int Reserve(BodyData body,ResourceNode node)
        {
            if (!body.States.TryGetValue(node.Id,out NodeState state)) return Initial(node.Kind);
            Regrow(body,state); return state.Remaining;
        }
        bool Available(BodyData body,ResourceNode node) => !Cleared(body,node)&&Reserve(body,node)>0;
        public bool IsAvailable(ResourceHandle handle) => Find(handle,out BodyData body,out ResourceNode node)&&Available(body,node);
        public int Remaining(ResourceHandle handle) => Find(handle,out BodyData body,out ResourceNode node)&&!Cleared(body,node) ? Reserve(body,node) : 0;

        public bool TryGather(ResourceHandle handle,out ResourceCost gained)
            => TryGather(handle,out gained,out _);

        public bool TryGather(ResourceHandle handle,out ResourceCost gained,out GatherFailure failure)
        {
            gained=ResourceCost.Zero; failure=GatherFailure.Unavailable;
            if (!Operational||!Find(handle,out BodyData body,out ResourceNode node)||!Available(body,node)) return false;
            int amount=Math.Min(Reserve(body,node),Mathf.Max(1,node.Kind==ResourceKind.Wood ? cfg.treeYield : cfg.oreYield));
            ResourceCost payout=node.Kind==ResourceKind.Wood ? new ResourceCost(amount,0) : new ResourceCost(0,amount);
            if (!gm.Wallet.CanAdd(payout)) { failure=GatherFailure.InventoryFull; return false; }
            NodeState state = MutableState(body, node);
            state.Remaining-=amount;
            if (state.Remaining==0)
            {
                state.RegrowAt=gm.PlayTime+NonNegative(node.Kind==ResourceKind.Wood ? cfg.treeRegrowSeconds : cfg.oreRegrowSeconds);
                BumpObstacleVersion(body,node.Id.Cell);
            }
            gm.Stats.ResourcesCollected+=amount;
            if (!gm.Wallet.TryAdd(payout)) throw new InvalidOperationException("채집 지급 계획이 바뀌었습니다");
            gained=payout; failure=GatherFailure.None; CountLoaded();
            return true;
        }

        public void ClearDisc(CelestialBody body,Vector3 worldPosition,float radius)
        {
            if (gm==null||cfg==null||body==null) return;
            AddDisc(Data(body),body.transform.InverseTransformPoint(worldPosition).normalized,NonNegative(radius));
            CountLoaded();
        }

        NodeState MutableState(BodyData body, ResourceNode node)
        {
            if (body.States.TryGetValue(node.Id, out NodeState state)) return state;
            state = new NodeState { Remaining = Initial(node.Kind), Kind = node.Kind, Node = node };
            body.States.Add(node.Id, state);
            if (!body.StatesByCell.TryGetValue(node.Id.Cell, out var states))
            {
                states = new List<NodeState>();
                body.StatesByCell.Add(node.Id.Cell, states);
            }
            states.Add(state);
            return state;
        }

        // Use the same depleted-node records and navigation invalidation as harvesting.
        // Blast destruction pays no harvest receipt and leaves the permanent building discs alone.
        public int DepleteInBlast(CelestialBody body, Vector3 localDirection, float radius)
        {
            if (body == null || cfg == null || gm == null || !(body.Radius > 0) || !(radius >= 0) ||
                !CompassMath.TryUnit(localDirection, out DVec3 center)) return 0;
            localDirection = center.ToVector3();
            BodyData data = Data(body);
            if (body is Asteroid) { cellScratch.Clear(); cellScratch.Add(AsteroidCellId); }
            else ResourceMath.CellsInCap(localDirection, radius / body.Radius, cfg.cellDepth, cellScratch);
            int removed = 0;
            for (int i = 0; i < cellScratch.Count; i++)
            {
                ChunkId cell = cellScratch[i];
                ResourceNode[] nodes = ReadGeometry(new CellKey(data, cell));
                bool changed = false;
                foreach (ResourceNode node in nodes)
                {
                    if (!NuclearImpact.InSurfaceCap(body, localDirection, node.LocalDirection, radius) || !Available(data, node)) continue;
                    NodeState state = MutableState(data, node);
                    state.Remaining = 0;
                    state.RegrowAt = gm.PlayTime + NonNegative(node.Kind == ResourceKind.Wood ? cfg.treeRegrowSeconds : cfg.oreRegrowSeconds);
                    changed = true;
                    removed++;
                }
                if (changed) BumpObstacleVersion(data, cell);
            }
            if (removed > 0) CountLoaded();
            return removed;
        }
        void AddDisc(BodyData body,Vector3 direction,float radius)
        {
            if (direction.sqrMagnitude<=0f) return;
            direction.Normalize();
            for (int i=0;i<body.Cleared.Count;i++)
                if ((body.Cleared[i].Direction-direction).sqrMagnitude<1e-12f&&body.Cleared[i].Radius>=radius) return;
            var disc=new Disc(direction,radius);
            body.Cleared.Add(disc);
            if (body.Body is Asteroid) { IndexDisc(body,AsteroidCellId,disc); BumpObstacleVersion(body,AsteroidCellId); }
            else
            {
                // 노드는 자기 셀 안에 있고(GenerateCell 의 경계 여백) 노드 반지름은 MaxNodeRadius 이하이므로, 원판이 지울 수 있는 노드의 셀은 모두 이 호에 걸린다
                ResourceMath.CellsInCap(direction,(radius+MaxNodeRadius)/body.Body.Radius,cfg.cellDepth,versionCells);
                for (int i=0;i<versionCells.Count;i++) { IndexDisc(body,versionCells[i],disc); BumpObstacleVersion(body,versionCells[i]); }
            }
        }
        /// <summary>노드 반지름의 상한 (ResourceMath 의 SafeSize 와 같은 하한 0.1m)</summary>
        float MaxNodeRadius => Mathf.Max(.1f,Mathf.Max(NonNegative(cfg.treeRadius),NonNegative(cfg.oreRadius)));
        static void IndexDisc(BodyData body,ChunkId cell,Disc disc)
        {
            if (!body.DiscsByCell.TryGetValue(cell,out List<Disc> list)) { list=new List<Disc>(); body.DiscsByCell.Add(cell,list); }
            list.Add(disc);
        }
        readonly List<ChunkId> versionCells = new List<ChunkId>();
        static void BumpObstacleVersion(BodyData body,ChunkId cell)
        {
            body.ObstacleVersions.TryGetValue(cell,out int previous);
            body.ObstacleVersions[cell]=unchecked(previous+1);
        }
        /// <summary>렌더·기하 LRU와 무관한 셀 가용성 버전. 마감시각만 폴링해도 재생을 먼저 반영한다.</summary>
        public int GetObstacleVersion(CelestialBody body,ChunkId cell)
        {
            if (gm==null||cfg==null||body==null) return 0;
            BodyData data=Data(body);
            if (data.StatesByCell.TryGetValue(cell,out List<NodeState> states))
                for (int i=0;i<states.Count;i++) Regrow(data,states[i]);
            return data.ObstacleVersions.TryGetValue(cell,out int version) ? version : 0;
        }
        bool Cleared(BodyData body,ResourceNode node)
        {
            // 자기 셀에 걸린 원판만 본다 (전체 원판을 훑으면 채집 홀드 중 매 프레임 노드 약 4.5천 x 원판 수만큼 sin 을 불렀다 - 6차 독립 검사 H2)
            if (!body.DiscsByCell.TryGetValue(node.Id.Cell,out List<Disc> discs)) return false;
            for (int i=0;i<discs.Count;i++)
            {
                ClearedDiscChecks++;
                Disc disc=discs[i];
                double chord=2.0*Math.Sin(Math.Min(Math.PI,(disc.Radius+node.Radius)/body.Body.Radius)*.5);
                if ((disc.Direction-node.LocalDirection).sqrMagnitude<=chord*chord) return true;
            }
            return false;
        }

        public void QueryObstacles(CelestialBody body,Vector3 worldPosition,float radius,List<ResourceObstacle> output)
        {
            output.Clear();
            if (gm==null||cfg==null||body==null) return;
            Vector3 direction=body.transform.InverseTransformPoint(worldPosition).normalized;
            float search=NonNegative(radius);
            if (body is Asteroid) { cellScratch.Clear(); cellScratch.Add(AsteroidCellId); }
            else ResourceMath.CellsInCap(direction,(search+Mathf.Max(cfg.treeRadius,cfg.oreRadius))/body.Radius,cfg.cellDepth,cellScratch);
            for (int c=0;c<cellScratch.Count;c++)
            {
                GetNodes(body,cellScratch[c],queryScratch);
                for (int i=0;i<queryScratch.Count;i++)
                {
                    ResourceNode node=queryScratch[i];
                    double chord=2.0*Math.Sin(Math.Min(Math.PI,(search+node.Radius)/body.Radius)*.5);
                    if ((direction-node.LocalDirection).sqrMagnitude<=chord*chord) output.Add(new ResourceObstacle(node.LocalDirection,node.Radius));
                }
            }
        }

        /// <summary>직사 무기의 천체 로컬 선분을 가용한 나무의 실제 채집 상자와 비교한다. 렌더링 중인 셀에 의존하지 않는다.</summary>
        public bool TreeBlocksSegment(CelestialBody body, Vector3 from, Vector3 to)
        {
            if (!Operational || body != gm.Planet || body == null) return false;
            Vector3 a = body.transform.InverseTransformPoint(from), b = body.transform.InverseTransformPoint(to);
            Vector3 delta = b - a;
            float distance = delta.magnitude;
            if (!(distance > 0)) return false;
            Vector3 direction = delta / distance;
            Vector3 start = a.normalized, end = b.normalized;
            // The radial directions swept out by the segment fall on this great-circle arc.
            // A square trunk footprint can extend sqrt(2)*radius beyond its node center.
            double arc = SurfaceNav.ArcDistance(start, end, body.Radius);
            double extra = Math.Sqrt(2) * Math.Max(.1f, cfg.treeRadius);
            Vector3 center = (start + end).normalized;
            double required = (arc * .5 + extra) / body.Radius;
            TreeSegmentChecks++;
            // 실제 사거리(약 300m 이하)의 수십 배인 선분과 끝점이 대척에 가까운 선분(이때 center 는 영벡터로 퇴화한다: CellsInCap 은 위쪽으로 바꿔 쓰지만
            // 칸의 내적 판정은 영벡터를 쓴다)은 캐시에 넣지 않는다. 이웃 셀 수에 상한을 두고, 같은 판정은 색인 없는 판이 한다. NaN 도 여기로 온다.
            if (!(required <= MaxCachedRequiredAngle)) { TreeUncachedChecks++; return TreeBlocksSegmentReference(body, from, to); }
            BodyData data = Data(body);
            TreeSlot slot = FindTreeSlot(body, center, required) ?? BuildTreeSlot(body, data, center, required);
            float radius = body.Radius;
            for (int c = 0; c < slot.Count; c++)
            {
                Geometry entry = slot.Cells[c];
                TreeIndex trees = entry.Trees ?? BuildTreeIndex(entry, radius);
                int[] slots = trees.Slots;
                if (slots.Length == 0) continue;
                // 셀 전체를 감싸는 구와 선분이 만나지 않으면 이 셀의 노드는 하나도 맞지 않는다.
                if (SegmentSphereSqr(a, direction, distance, trees.SphereCenter) > trees.SphereRadius * trees.SphereRadius) continue;
                Vector3[] centers = trees.Centers; float[] bounds = trees.BoundSqr;
                ResourceNode[] nodes = entry.Nodes;
                for (int k = 0; k < slots.Length; k++)
                {
                    // ResourceMath.RayMayHitNode 와 같은 보수적 거름. 여유를 조금 더 둬서 이 거름이 먼저 버린 노드는 RayHitsNode 도 반드시 false 다.
                    if (SegmentSphereSqr(a, direction, distance, centers[k]) > bounds[k] * 1.001f + .01f) continue;
                    ResourceNode node = nodes[slots[k]];
                    if (RayHitsNode(a, direction, distance, body, node, out _) && Available(data, node)) return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 색인 · 캐시 없이 큰 이웃(필요 반경 + 4 / 2^셀깊이)의 모든 셀 · 모든 노드를 훑는 전수 검사. 8차 구현(<see cref="TreeBlocksSegmentLegacy"/>)과 같은 판정을 내지만
        /// 이웃 여유가 더 넓고 캐시가 없다(그래서 8차 코드의 글자 그대로는 아니다). 아주 긴 선분은 <see cref="TreeBlocksSegment"/> 도 이 판으로 간다. 시험이 색인판과 견준다.
        /// </summary>
        public bool TreeBlocksSegmentReference(CelestialBody body, Vector3 from, Vector3 to)
        {
            if (!Operational || body != gm.Planet || body == null) return false;
            Vector3 a = body.transform.InverseTransformPoint(from), b = body.transform.InverseTransformPoint(to);
            Vector3 delta = b - a;
            float distance = delta.magnitude;
            if (!(distance > 0)) return false;
            Vector3 direction = delta / distance;
            Vector3 start = a.normalized, end = b.normalized;
            double arc = SurfaceNav.ArcDistance(start, end, body.Radius);
            double extra = Math.Sqrt(2) * Math.Max(.1f, cfg.treeRadius);
            Vector3 center = (start + end).normalized;
            double required = (arc * .5 + extra) / body.Radius;
            var cells = new List<ChunkId>();
            ResourceMath.CellsInCap(center, Math.Min(Math.PI, required + 4.0 / (1 << Mathf.Clamp(cfg.cellDepth, 0, 10))), cfg.cellDepth, cells);
            BodyData data = Data(body);
            for (int c = 0; c < cells.Count; c++)
            {
                ResourceNode[] nodes = ReadGeometry(new CellKey(data, cells[c]));
                for (int i = 0; i < nodes.Length; i++)
                {
                    ResourceNode node = nodes[i];
                    if (node.Kind == ResourceKind.Wood && RayHitsNode(a, direction, distance, body, node, out _) && Available(data, node)) return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 8차(9c343aa) 구현 그대로(한 칸짜리 이웃 캐시와 이웃 여유 1 / 2^셀깊이 포함). 게임 코드는 부르지 않고, 색인판이 8차와 같은 답을 내는지 시험이 견주는 기준판이다.
        /// </summary>
        public bool TreeBlocksSegmentLegacy(CelestialBody body, Vector3 from, Vector3 to)
        {
            if (!Operational || body != gm.Planet || body == null) return false;
            Vector3 a = body.transform.InverseTransformPoint(from), b = body.transform.InverseTransformPoint(to);
            Vector3 delta = b - a;
            float distance = delta.magnitude;
            if (!(distance > 0)) return false;
            Vector3 direction = delta / distance;
            Vector3 start = a.normalized, end = b.normalized;
            double arc = SurfaceNav.ArcDistance(start, end, body.Radius);
            double extra = Math.Sqrt(2) * Math.Max(.1f, cfg.treeRadius);
            Vector3 center = (start + end).normalized;
            double required = (arc * .5 + extra) / body.Radius;
            double spare = legacyRayCap - required;
            if (legacyRayBody != body || legacyRayDepth != cfg.cellDepth || spare < 0 ||
                SurfaceNav.ArcDistance(center, legacyRayCenter, 1f) >= spare)
            {
                legacyRayBody = body; legacyRayDepth = cfg.cellDepth; legacyRayCenter = center;
                legacyRayCap = Math.Min(Math.PI, required + 1.0 / (1 << Mathf.Clamp(cfg.cellDepth, 0, 10)));
                ResourceMath.CellsInCap(center, legacyRayCap, cfg.cellDepth, legacyRayCells);
            }
            BodyData data = Data(body);
            for (int c = 0; c < legacyRayCells.Count; c++)
            {
                ResourceNode[] nodes = ReadGeometry(new CellKey(data, legacyRayCells[c]));
                for (int i = 0; i < nodes.Length; i++)
                {
                    ResourceNode node = nodes[i];
                    if (node.Kind == ResourceKind.Wood && RayHitsNode(a, direction, distance, body, node, out _) && Available(data, node)) return true;
                }
            }
            return false;
        }
        readonly List<ChunkId> legacyRayCells = new List<ChunkId>();
        CelestialBody legacyRayBody;
        Vector3 legacyRayCenter;
        double legacyRayCap;
        int legacyRayDepth;

        // 선분(a에서 direction 방향으로 limit 만큼)과 점 center 의 거리 제곱. ResourceMath.RayMayHitNode 와 같은 식이다.
        static float SegmentSphereSqr(Vector3 a, Vector3 direction, float limit, Vector3 center)
        {
            float tx = center.x - a.x, ty = center.y - a.y, tz = center.z - a.z;
            float along = tx * direction.x + ty * direction.y + tz * direction.z;
            if (along < 0f) along = 0f; else if (along > limit) along = limit;
            float rx = tx - direction.x * along, ry = ty - direction.y * along, rz = tz - direction.z * along;
            return rx * rx + ry * ry + rz * rz;
        }

        const int TreeSlotCount = 64;
        // 필요 반경(선분 호 길이의 절반 + 나무 상자 여유, 라디안)이 이보다 크면 캐시를 거치지 않는다. 0.04 rad 는 반지름 6000m 에서 지표 호 약 240m(선분 길이 약 470m)다.
        const double MaxCachedRequiredAngle = 0.04;
        // 선분 이웃은 필요한 반경에 이만큼(m, 지표 호 길이)을 더해 캐시한다. 같은 시설이 다른 표적을 볼 때 같은 칸을 다시 쓴다.
        const double TreeSlotMarginMeters = 120.0;
        readonly TreeSlot[] treeSlots = new TreeSlot[TreeSlotCount];
        int treeEpoch;
        long treeUse;
        readonly List<ChunkId> treeRayCells = new List<ChunkId>();

        // 선분 이웃을 이미 담고 있는 칸: 캐시한 원(중심 C, 반경 cap)이 필요한 원(중심 center, 반경 required)을 통째로 감싸면 된다.
        TreeSlot FindTreeSlot(CelestialBody body, Vector3 center, double required)
        {
            int depth = cfg.cellDepth;
            // 각도 판정을 내적으로 한다(삼각 함수는 호출당 두 번). 부동소수점 오차만큼 required 를 조금 키워 보수적으로 쓴다.
            double r = required + 1e-4;
            double cosR = Math.Cos(r), sinR = Math.Sin(r);
            for (int i = 0; i < treeSlots.Length; i++)
            {
                TreeSlot s = treeSlots[i];
                if (s == null || s.Count == 0 || s.Body != body || s.Depth != depth || s.Epoch != treeEpoch || s.Cap <= r) continue;
                double dot = center.x * s.Center.x + center.y * s.Center.y + center.z * s.Center.z;
                if (dot > s.CosCap * cosR + s.SinCap * sinR) { s.Used = ++treeUse; return s; }
            }
            return null;
        }

        TreeSlot BuildTreeSlot(CelestialBody body, BodyData data, Vector3 center, double required)
        {
            int depth = cfg.cellDepth;
            double cap = Math.Min(Math.PI, required + TreeSlotMarginMeters / body.Radius);
            TreeSlotBuilds++;
            ResourceMath.CellsInCap(center, cap, depth, treeRayCells);
            TreeSlot slot = null;
            for (int i = 0; i < treeSlots.Length; i++)
            {
                if (treeSlots[i] == null) { slot = treeSlots[i] = new TreeSlot(); break; }
                if (slot == null || treeSlots[i].Used < slot.Used) slot = treeSlots[i];
            }
            if (slot.Cells.Length < treeRayCells.Count) slot.Cells = new Geometry[Mathf.Max(treeRayCells.Count, slot.Cells.Length * 2)];
            slot.Count = 0; // 채우는 도중 지오메트리 생성이 예외를 내도 반쯤 찬 칸을 쓰지 않는다
            for (int c = 0; c < treeRayCells.Count; c++) slot.Cells[c] = ReadGeometryEntry(new CellKey(data, treeRayCells[c]));
            if (slot.Cells.Length > treeRayCells.Count) Array.Clear(slot.Cells, treeRayCells.Count, slot.Cells.Length - treeRayCells.Count); // 큰 이웃이 남긴 꼬리가 옛 지오메트리를 붙잡지 않게
            slot.Count = treeRayCells.Count;
            slot.Body = body; slot.Depth = depth; slot.Epoch = treeEpoch;
            slot.Center = center; slot.Cap = cap; slot.CosCap = Math.Cos(cap); slot.SinCap = Math.Sin(cap);
            slot.Used = ++treeUse;
            return slot;
        }

        static TreeIndex BuildTreeIndex(Geometry entry, float bodyRadius)
        {
            ResourceNode[] nodes = entry.Nodes;
            int count = 0;
            for (int i = 0; i < nodes.Length; i++) if (nodes[i].Kind == ResourceKind.Wood) count++;
            var trees = new TreeIndex { Slots = new int[count], Centers = new Vector3[count], BoundSqr = new float[count] };
            Vector3 sum = Vector3.zero; int k = 0;
            for (int i = 0; i < nodes.Length; i++)
            {
                ResourceNode node = nodes[i];
                if (node.Kind != ResourceKind.Wood) continue;
                Vector3 c = node.LocalDirection * (bodyRadius + node.Height * .5f);
                trees.Slots[k] = i; trees.Centers[k] = c;
                trees.BoundSqr[k] = (2f * node.Radius * node.Radius + node.Height * node.Height * .25f) * 1.02f + 1e-4f;
                sum += c; k++;
            }
            if (count > 0)
            {
                trees.SphereCenter = sum / count;
                float reach = 0f;
                for (int j = 0; j < count; j++) reach = Mathf.Max(reach, (trees.Centers[j] - trees.SphereCenter).magnitude + Mathf.Sqrt(trees.BoundSqr[j] * 1.001f + .01f));
                trees.SphereRadius = reach + .05f;
            }
            entry.Trees = trees;
            return trees;
        }

        static bool RayHitsNode(Vector3 origin, Vector3 direction, float limit, CelestialBody body, ResourceNode node, out float distance)
        {
            distance = 0;
            Vector3 center = node.LocalDirection * (body.Radius + node.Height * .5f);
            if (!ResourceMath.RayMayHitNode(origin,direction,limit,center,node.Radius,node.Height)) return false;
            Quaternion inverse = Quaternion.Inverse(SphereMath.SurfaceRotation(node.LocalDirection,Vector3.forward));
            return RayBox(inverse * (origin-center), inverse * direction,new Vector3(node.Radius,node.Height*.5f,node.Radius), out distance)
                && distance <= limit;
        }

        public bool TryPick(Ray ray,float maxDistance,out ResourceHit hit)
        {
            hit=default;
            if (!Operational||!(maxDistance>0f)) return false;
            if (ray.direction.sqrMagnitude<=0f) return false;
            ray=new Ray(ray.origin,ray.direction.normalized);
            float best=maxDistance;
            Transform ignored=gm.Player!=null ? gm.Player.transform : null;
            if (Hitscan.Cast(ray,maxDistance,ignored,out RaycastHit obstruction)) best=Mathf.Min(best,obstruction.distance);
            bool found=false;
            foreach (LoadedCell cell in loaded.Values)
            {
                CelestialBody body=cell.Key.Body.Body;
                Vector3 origin=body.transform.InverseTransformPoint(ray.origin);
                Vector3 direction=body.transform.InverseTransformDirection(ray.direction).normalized;
                for (int i=0;i<cell.Nodes.Length;i++)
                {
                    ResourceNode node=cell.Nodes[i];
                    if (!RayHitsNode(origin,direction,best,body,node,out float distance)) continue;
                    if (!Available(cell.Key.Body,node)) continue;
                    best=distance; found=true;
                    hit=new ResourceHit(new ResourceHandle(body,node.Id),node,distance,ray.GetPoint(distance));
                }
            }
            return found;
        }
        static bool RayBox(Vector3 origin,Vector3 direction,Vector3 extent,out float distance)
        {
            float near=0f,far=float.PositiveInfinity;
            for (int axis=0;axis<3;axis++)
            {
                float d=direction[axis],o=origin[axis],e=extent[axis];
                if (Mathf.Abs(d)<1e-7f) { if (o < -e||o>e) { distance=0f; return false; } continue; }
                float a=(-e-o)/d,b=(e-o)/d;
                if (a>b) { float swap=a; a=b; b=swap; }
                near=Mathf.Max(near,a); far=Mathf.Min(far,b);
                if (near>far) { distance=0f; return false; }
            }
            distance=near; return true;
        }

        void ExtractTemplates()
        {
            templates.Clear();
            if (gm.Catalog==null) return;
            AddTemplate(gm.Catalog.treePrefab,ResourceKind.Wood);
            AddTemplate(gm.Catalog.orePrefab,ResourceKind.Ore);
        }
        void AddTemplate(GameObject prefab,ResourceKind kind)
        {
            if (prefab==null) return;
            MeshFilter[] filters=prefab.GetComponentsInChildren<MeshFilter>(true);
            for (int i=0;i<filters.Length;i++)
            {
                MeshFilter filter=filters[i];
                Renderer renderer=filter.GetComponent<Renderer>();
                if (renderer==null||!renderer.enabled||filter.sharedMesh==null) continue;
                Material[] materials=renderer.sharedMaterials;
                for (int sub=0;sub<filter.sharedMesh.subMeshCount&&sub<materials.Length;sub++)
                    if (materials[sub]!=null) templates.Add(new Template { Kind=kind,Mesh=filter.sharedMesh,Material=materials[sub],Submesh=sub,Local=prefab.transform.worldToLocalMatrix*filter.transform.localToWorldMatrix });
            }
        }
        void Draw(Camera camera)
        {
            if (!SystemInfo.supportsInstancing||SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null) return;
            GeometryUtility.CalculateFrustumPlanes(camera,planes);
            visible.Clear();
            foreach (LoadedCell cell in loaded.Values)
            {
                CelestialBody body=cell.Key.Body.Body;
                if (cell.Key.Body!=viewBody) continue;
                Matrix4x4 bodyMatrix=body.transform.localToWorldMatrix;
                for (int i=0;i<cell.Nodes.Length;i++)
                {
                    ResourceNode node=cell.Nodes[i];
                    if (!Available(cell.Key.Body,node)) continue;
                    Vector3 position=bodyMatrix.MultiplyPoint3x4(node.LocalDirection*body.Radius);
                    Vector3 up=body.transform.TransformDirection(node.LocalDirection);
                    float boundsRadius=Mathf.Sqrt(node.Radius*node.Radius+node.Height*node.Height*.25f);
                    if (!GeometryUtility.TestPlanesAABB(planes,new Bounds(position+up*(node.Height*.5f),Vector3.one*(boundsRadius*2f)))) continue;
                    float baseRadius=node.Kind==ResourceKind.Wood ? PrefabDefaults.treeRadius : PrefabDefaults.oreRadius;
                    float baseHeight=node.Kind==ResourceKind.Wood ? PrefabDefaults.treeHeight : PrefabDefaults.oreHeight;
                    Quaternion rotation=SphereMath.SurfaceRotation(node.LocalDirection,Vector3.forward)*Quaternion.Euler(0f,node.Yaw,0f);
                    Matrix4x4 matrix=bodyMatrix*Matrix4x4.TRS(node.LocalDirection*body.Radius,rotation,new Vector3(node.Radius/baseRadius,node.Height/baseHeight,node.Radius/baseRadius)*node.Scale);
                    visible.Add(new VisibleNode(node.Kind,matrix,(position-camera.transform.position).sqrMagnitude<=cfg.shadowDistance*cfg.shadowDistance));
                }
            }
            VisibleInstanceCount=visible.Count;
            for (int p=0;p<templates.Count;p++)
            {
                Template part=templates[p];
                if (!part.Material.enableInstancing) continue;
                for (int shadows=0;shadows<2;shadows++)
                {
                    int count=0;
                    for (int n=0;n<visible.Count;n++)
                    {
                        VisibleNode node=visible[n];
                        if (node.Kind!=part.Kind||node.Shadow!=(shadows==1)) continue;
                        part.Matrices[count++]=node.Matrix*part.Local;
                        if (count==BatchSize) { Flush(part,camera,count,shadows==1); count=0; }
                    }
                    if (count>0) Flush(part,camera,count,shadows==1);
                }
            }
        }
        void Flush(Template template,Camera camera,int count,bool shadows)
        {
            var parameters=new RenderParams(template.Material) { camera=camera,shadowCastingMode=shadows ? ShadowCastingMode.On : ShadowCastingMode.Off,receiveShadows=true,lightProbeUsage=LightProbeUsage.Off };
            Graphics.RenderMeshInstanced(parameters,template.Mesh,template.Submesh,template.Matrices,count);
            DrawCallsLastFrame++;
        }
        static float Finite(float value) => float.IsNaN(value)||float.IsInfinity(value) ? 0f : value;
        static float NonNegative(float value) => Mathf.Max(0f,Finite(value));
    }
}
