using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectMeteor
{
    /// <summary>한 번의 갱신(UpdateSurface)이 남긴 통계</summary>
    public struct SurfaceStats
    {
        public int ActiveChunks;
        public int ActiveTriangles;
        public int DesiredChunks;
        public int MissingChunks;
        public int BuiltThisUpdate;
        public int UrgentThisUpdate;
        public int RetiredThisUpdate;
        public bool Reselected;
        /// <summary>쿼드트리 선택(ChunkLod.Select)에 쓴 시간(ms). 이번 갱신에서 선택을 다시 했을 때만 0 이 아니다.</summary>
        public double SelectMs;
        /// <summary>이번 갱신에서 청크 지오메트리 생성 + 메시 업로드에 쓴 시간(ms) 합</summary>
        public double BuildMs;
        /// <summary>이번 갱신 전체(선택 + 계획 + 생성 + 내림)에 쓴 시간(ms)</summary>
        public double UpdateMs;
    }

    /// <summary>생성 이후 누적 통계</summary>
    public sealed class SurfaceMetrics
    {
        public int Updates;
        public int Selections;
        public int ChunksBuilt;
        public int PoolReuses;
        public double TotalSelectMs;
        public double MaxSelectMs;
        public double TotalBuildMs;
        public double MaxChunkBuildMs;
        public double TotalUpdateMs;
        public double MaxUpdateMs;
        public int MaxBuiltInOneUpdate;
        public int MaxNonUrgentBuiltInOneUpdate;
    }

    /// <summary>
    /// 행성 표면을 큐브스피어 청크(쿼드트리 + 거리별 LOD)로 그린다. 순수 로직(ChunkLod/ChunkStreamer/CubeSphere)이 무엇을 만들지 정하고,
    /// 이 컴포넌트는 카메라 거리로 갱신하고, 청크 GameObject/메시를 풀링하고, 프레임당 생성 예산을 지키는 일만 한다.
    /// 청크는 이 오브젝트(행성 루트의 자식, 스케일 1)의 자식이라 행성과 함께 돈다. 충돌은 Planet 의 구 콜라이더 하나가 맡는다.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class PlanetSurface : MonoBehaviour
    {
        sealed class Chunk
        {
            public ChunkId Id;
            public GameObject Go;
            public Transform Tr;
            public MeshRenderer Renderer;
            public Mesh Mesh;
        }

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        static readonly int EmissionMapId = Shader.PropertyToID("_EmissionMap");
        static readonly int DetailMapId = Shader.PropertyToID("_DetailAlbedoMap");
        const string DetailKeyword = "_DETAIL_MULX2";

        [SerializeField, Tooltip("지표 재질 (PrefabCatalog.planetMaterial). 런타임에는 복사본을 쓰고 큐브 면 크기에 맞춰 타일링을 정한다")]
        Material material;

        PlanetSurfaceConfig cfg;
        float radius = 6000f;
        LodSettings lod;
        ChunkMeshData meshData;
        Material runtimeMaterial;
        bool missingMaterialLogged;
        Texture2D gridMask;
        Color gridSourceEmission;
        int gridAnisoLevel;
        bool gridManaged, gridKeysValid;
        bool detailManaged;
        bool? lastGridVisibility;
        float gridRadius, gridSpacing, gridWidth, gridMultiplier;
        ChunkStreamer streamer = new ChunkStreamer();
        readonly Dictionary<ChunkId, Chunk> chunks = new Dictionary<ChunkId, Chunk>();
        readonly Stack<Chunk> pool = new Stack<Chunk>();
        readonly List<ChunkId> selection = new List<ChunkId>();
        readonly List<ChunkId> buildList = new List<ChunkId>();
        readonly List<ChunkId> retireList = new List<ChunkId>();
        MaterialPropertyBlock block;

        bool hasSelection;
        bool forceSelect;
        bool planDirty;
        Vector3 lastSelectCamera;
        bool debugTint;

        public SurfaceStats Stats { get; private set; }
        public SurfaceMetrics Metrics { get; private set; } = new SurfaceMetrics();

        /// <summary>LOD 기준 카메라. 비워 두면 GameManager.MainCamera / Camera.main</summary>
        public Camera ViewCamera { get; set; }

        public float Radius => radius;
        public PlanetSurfaceConfig Config => cfg;
        public int ActiveCount => chunks.Count;
        public IReadOnlyCollection<ChunkId> ActiveIds => streamer.Active;
        public int PooledCount => pool.Count;

        /// <summary>청크를 만들고 갱신하는가: 설정에서 켜져 있고(enabled) 컴포넌트가 활성일 때</summary>
        public bool Streaming => cfg != null && cfg.enabled && isActiveAndEnabled;

        /// <summary>깊이마다 다른 색을 입혀 LOD 경계를 눈으로 확인한다 (디버그/스크린샷용)</summary>
        public bool DebugTintByDepth
        {
            get => debugTint;
            set
            {
                if (debugTint == value) return;
                debugTint = value;
                foreach (Chunk c in chunks.Values) ApplyTint(c);
            }
        }

        /// <summary>지표 재질. 이미 청크가 있으면 새 재질로 다시 만든다.</summary>
        public Material SourceMaterial => material;
        /// <summary>모든 청크가 공유하는 런타임 복사본. 원본 재질은 변경하지 않는다.</summary>
        public Material RuntimeMaterial => runtimeMaterial;
        /// <summary>이 Surface가 소유하는 생성 마스크. 사용자 지정 발광 맵이면 null이다.</summary>
        public Texture2D GridMask => gridMask;
        public bool ManagesGridVisuals => gridManaged;
        /// <summary>이 컴포넌트 수명 중 마스크 생성 횟수. 밝기만 바꾸거나 재적용하면 증가하지 않는다.</summary>
        public int GridMaskBuildCount { get; private set; }

        public void Configure(float planetRadius, PlanetSurfaceConfig config, Material sourceMaterial)
        {
            ClearChunks();
            DestroyRuntimeMaterial();
            radius = planetRadius;
            cfg = config;
            if (sourceMaterial != null) material = sourceMaterial;
            lod = LodSettings.From(radius, cfg);
            meshData = new ChunkMeshData(cfg.gridResolution);
            streamer = new ChunkStreamer();
            hasSelection = false;
            forceSelect = true;
            planDirty = true;
            Stats = default;
        }

        void LateUpdate()
        {
            if (!Streaming) return;
            Camera cam = ViewCamera;
            if (cam == null)
            {
                GameManager gm = GameManager.Instance;
                cam = gm != null ? gm.MainCamera : Camera.main;
            }
            if (cam == null) return;
            UpdateSurface(cam.transform.position, false);
        }

        /// <summary>청크를 전부 새로 채운다 (예산 무시). 시작/순간이동/테스트에서 한 번에 완성된 지표가 필요할 때.</summary>
        public void Rebuild(Vector3 cameraWorld)
        {
            forceSelect = true;
            UpdateSurface(cameraWorld, true);
        }

        /// <summary>
        /// 카메라 위치(월드)에 맞춰 한 번 갱신한다. unlimited 가 false 면 프레임당 예산(chunksPerFrame)만큼만 새로 만든다.
        /// (구멍을 메우는 청크는 예산과 무관하게 만든다)
        /// </summary>
        public void UpdateSurface(Vector3 cameraWorld, bool unlimited)
        {
            if (cfg == null || !cfg.enabled) return;

            long t0 = Stopwatch.GetTimestamp();
            if (runtimeMaterial != null) ApplyConfiguredGrid(false);
            var stats = new SurfaceStats();
            Vector3 cam = transform.InverseTransformPoint(cameraWorld);

            float refresh = cfg.selectionRefreshMeters;
            if (!hasSelection || forceSelect || (cam - lastSelectCamera).sqrMagnitude >= refresh * refresh)
            {
                long s0 = Stopwatch.GetTimestamp();
                ChunkLod.Select(cam, lod, selection);
                streamer.SetDesired(selection);
                stats.SelectMs = ToMs(Stopwatch.GetTimestamp() - s0);
                stats.Reselected = true;
                lastSelectCamera = cam;
                hasSelection = true;
                forceSelect = false;
                planDirty = true;
                Metrics.Selections++;
                Metrics.TotalSelectMs += stats.SelectMs;
                if (stats.SelectMs > Metrics.MaxSelectMs) Metrics.MaxSelectMs = stats.SelectMs;
            }

            if (planDirty)
            {
                int budget = unlimited ? int.MaxValue : Mathf.Max(1, cfg.chunksPerFrame);
                streamer.PlanBuilds(cam, radius, budget, buildList, out int urgent);
                for (int i = 0; i < buildList.Count; i++)
                {
                    long b0 = Stopwatch.GetTimestamp();
                    BuildChunk(buildList[i]);
                    double ms = ToMs(Stopwatch.GetTimestamp() - b0);
                    stats.BuildMs += ms;
                    Metrics.ChunksBuilt++;
                    Metrics.TotalBuildMs += ms;
                    if (ms > Metrics.MaxChunkBuildMs) Metrics.MaxChunkBuildMs = ms;
                }
                stats.BuiltThisUpdate = buildList.Count;
                stats.UrgentThisUpdate = urgent;
                if (buildList.Count > Metrics.MaxBuiltInOneUpdate) Metrics.MaxBuiltInOneUpdate = buildList.Count;
                if (buildList.Count - urgent > Metrics.MaxNonUrgentBuiltInOneUpdate) Metrics.MaxNonUrgentBuiltInOneUpdate = buildList.Count - urgent;

                streamer.CollectRetirable(retireList);
                for (int i = 0; i < retireList.Count; i++) RetireChunk(retireList[i]);
                stats.RetiredThisUpdate = retireList.Count;

                planDirty = streamer.MissingCount > buildList.Count || retireList.Count > 0;
            }

            stats.ActiveChunks = chunks.Count;
            stats.ActiveTriangles = chunks.Count * (meshData != null ? meshData.TriangleCount : 0);
            stats.DesiredChunks = streamer.DesiredCount;
            stats.MissingChunks = Mathf.Max(0, streamer.MissingCount - stats.BuiltThisUpdate);
            stats.UpdateMs = ToMs(Stopwatch.GetTimestamp() - t0);
            Stats = stats;

            Metrics.Updates++;
            Metrics.TotalUpdateMs += stats.UpdateMs;
            if (stats.UpdateMs > Metrics.MaxUpdateMs) Metrics.MaxUpdateMs = stats.UpdateMs;
        }

        static double ToMs(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

        // ── 청크 생성 / 풀링 ────────────────────────────────────

        void BuildChunk(ChunkId id)
        {
            if (chunks.ContainsKey(id)) return;

            double skirt = ChunkLod.NominalSize(id.Depth, radius) * cfg.skirtDepthRatio;
            CubeSphere.BuildMesh(id, radius, skirt, meshData);

            Chunk c;
            if (pool.Count > 0)
            {
                c = pool.Pop();
                Metrics.PoolReuses++;
            }
            else
            {
                c = CreateChunk();
            }

            c.Id = id;
            Mesh m = c.Mesh;
            m.Clear();
            m.SetVertices(meshData.Vertices);
            m.SetNormals(meshData.Normals);
            m.SetUVs(0, meshData.Uvs);
            m.SetTriangles(meshData.Triangles, 0, false);
            m.bounds = meshData.Bounds;

            c.Tr.localPosition = meshData.Origin;
            // 그림자는 지표 가까이(잎 청크와 그 부모)만 드리운다: 그림자 거리(약 120m) 밖의 큰 청크까지 그림자 패스에 보낼 이유가 없다.
            c.Renderer.shadowCastingMode = id.Depth >= cfg.maxDepth - 1
                ? UnityEngine.Rendering.ShadowCastingMode.On
                : UnityEngine.Rendering.ShadowCastingMode.Off;
            ApplyTint(c);
            c.Go.SetActive(true);

            chunks[id] = c;
            streamer.MarkBuilt(id);
        }

        Chunk CreateChunk()
        {
            EnsureMaterial();
            var go = new GameObject("Chunk");
            go.transform.SetParent(transform, false);
            go.SetActive(false);
            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = runtimeMaterial;
            mr.receiveShadows = true;
            var mesh = new Mesh { name = "PlanetChunk" };
            mesh.MarkDynamic();
            mf.sharedMesh = mesh;
            return new Chunk { Go = go, Tr = go.transform, Renderer = mr, Mesh = mesh };
        }

        void RetireChunk(ChunkId id)
        {
            if (!chunks.TryGetValue(id, out Chunk c)) return;
            chunks.Remove(id);
            c.Go.SetActive(false);
            pool.Push(c);
            streamer.MarkRetired(id);
        }

        void ApplyTint(Chunk c)
        {
            if (!debugTint)
            {
                c.Renderer.SetPropertyBlock(null);
                return;
            }
            if (block == null) block = new MaterialPropertyBlock();
            float hue = Mathf.Repeat(c.Id.Depth * 0.19f, 1f); // 이웃한 깊이끼리 색이 확 다르게
            block.SetColor(BaseColorId, Color.HSVToRGB(hue, 0.7f, 0.9f));
            c.Renderer.SetPropertyBlock(block);
        }

        void EnsureMaterial()
        {
            if (runtimeMaterial != null) return;
            Material source = material;
            if (source == null)
            {
                // 지표 재질은 카탈로그의 직렬화 참조(PrefabCatalog.planetMaterial)에서만 온다. 예전에는 여기서 셰이더를 이름으로 찾았는데(Shader.Find)
                // 출시 플레이어에서는 null 이라 'new Material(null)' 예외가 됐다 (7차 1단계). 재질이 없으면 오류를 한 번만 남기고 청크는 재질 없이 그린다.
                if (!missingMaterialLogged)
                {
                    missingMaterialLogged = true;
                    UnityEngine.Debug.LogError("[PlanetSurface] 지표 재질이 없습니다 (PrefabCatalog.planetMaterial). 셰이더를 이름으로 찾아 대신하지 않습니다.");
                }
                return;
            }
            runtimeMaterial = new Material(source) { name = source.name + " (Surface)" };
            ApplyTiling(runtimeMaterial, radius, cfg);
            Texture sourceMap = source != null && source.HasProperty(EmissionMapId) ? source.GetTexture(EmissionMapId) : null;
            gridManaged = sourceMap != null && sourceMap.name == "PlanetFaceGrid" && source.HasProperty(EmissionColorId);
            Texture detailMap = source.HasProperty(DetailMapId) ? source.GetTexture(DetailMapId) : null;
            detailManaged = detailMap != null && detailMap.name == "PlanetDetail" && source.IsKeywordEnabled(DetailKeyword);
            if (gridManaged)
            {
                gridSourceEmission = source.GetColor(EmissionColorId);
                gridAnisoLevel = sourceMap.anisoLevel;
            }
            ApplyConfiguredGrid(false);
        }

        /// <summary>설정된 마스크/원본 발광색×배율을 명시적으로 다시 바인드한다. 같은 키에서는 텍스처를 다시 만들지 않는다.</summary>
        public void RefreshGridVisuals()
        {
            if (cfg == null) return;
            EnsureMaterial();
            ApplyConfiguredGrid(true);
        }

        void ApplyConfiguredGrid(bool reapply)
        {
            if ((!gridManaged && !detailManaged) || runtimeMaterial == null || cfg == null) return;
            GameManager gm = GameManager.Instance;
            bool visible = gm != null && gm.Dev != null && gm.Dev.PlanetGridEnabled;
            bool visibilityChanged = lastGridVisibility != visible;
            lastGridVisibility = visible;
            if (detailManaged && visibilityChanged)
            {
                if (visible) runtimeMaterial.EnableKeyword(DetailKeyword);
                else runtimeMaterial.DisableKeyword(DetailKeyword);
            }
            if (!gridManaged) return;
            if (!visible)
            {
                if (visibilityChanged || reapply) runtimeMaterial.SetColor(EmissionColorId, Color.black);
                return;
            }
            bool maskChanged = !gridKeysValid || !gridRadius.Equals(radius) || !gridSpacing.Equals(cfg.gridSpacingMeters)
                || !gridWidth.Equals(cfg.gridLineWidthMeters) || gridMask == null;
            bool strengthChanged = !gridKeysValid || !gridMultiplier.Equals(cfg.gridEmissionMultiplier);
            if (!maskChanged && !strengthChanged && !visibilityChanged && !reapply) return;
            if (maskChanged)
            {
                Texture2D previous = gridMask;
                int size = PlanetGridMath.TextureSize;
                double halfWidth = PlanetGridMath.HalfWidthPixels(radius, cfg.gridSpacingMeters, cfg.gridLineWidthMeters);
                var pixels = new Color32[size * size];
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float line = .9f * PlanetGridMath.PixelIntensity(x, y, halfWidth);
                    pixels[y * size + x] = new Color32(ToByte(.25f * line), ToByte(.85f * line), ToByte(line), 255);
                }
                gridMask = new Texture2D(size, size, TextureFormat.RGBA32, true, false)
                {
                    name = "PlanetFaceGrid (Runtime)", hideFlags = HideFlags.DontSave,
                    wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, anisoLevel = gridAnisoLevel
                };
                gridMask.SetPixels32(pixels);
                gridMask.Apply(true, false);
                GridMaskBuildCount++;
                if (previous != null) DestroyUnityObject(previous);
                int repeats = PlanetGridMath.RepeatCount(radius, cfg.gridSpacingMeters);
                runtimeMaterial.SetTextureScale(BaseMapId, new Vector2(repeats, repeats));
            }
            float factor = cfg.gridEmissionMultiplier;
            if (!(factor > 0f) || float.IsInfinity(factor)) factor = 0f;
            runtimeMaterial.SetTexture(EmissionMapId, gridMask);
            runtimeMaterial.SetColor(EmissionColorId, new Color(ScaleFinite(gridSourceEmission.r, factor),
                ScaleFinite(gridSourceEmission.g, factor), ScaleFinite(gridSourceEmission.b, factor), ScaleFinite(gridSourceEmission.a, factor)));
            gridRadius = radius; gridSpacing = cfg.gridSpacingMeters; gridWidth = cfg.gridLineWidthMeters;
            gridMultiplier = cfg.gridEmissionMultiplier; gridKeysValid = true;
        }

        static byte ToByte(float value) => (byte)Mathf.Clamp(Mathf.RoundToInt(value * 255f), 0, 255);
        static float ScaleFinite(float value, float factor)
        {
            double result = value * (double)factor;
            if (double.IsNaN(result)) return 0f;
            return (float)System.Math.Max(-float.MaxValue, System.Math.Min(float.MaxValue, result));
        }

        /// <summary>
        /// 큐브 면 한 변(호 길이 π/2 x 반지름)에 맞춰 재질의 타일링을 정한다. 칸 수는 정수로 반올림해 면 경계가 칸 경계와 맞게 한다.
        ///  - 디테일 타일(_DetailAlbedoMap): 한 칸 약 detailTileMeters
        ///  - 기본/발광 맵(_BaseMap, _EmissionMap 이 같은 ST 를 쓴다): 한 칸 약 gridSpacingMeters. 발광 맵은 칸 테두리에 청록 선이 있다.
        /// </summary>
        public static void ApplyTiling(Material m, float planetRadius, PlanetSurfaceConfig c)
        {
            double face = System.Math.PI * 0.5 * planetRadius;
            float detail = Mathf.Max(1f, Mathf.Round((float)(face / c.detailTileMeters)));
            float grid = PlanetGridMath.RepeatCount(planetRadius, c.gridSpacingMeters);
            m.SetTextureScale("_DetailAlbedoMap", new Vector2(detail, detail));
            m.SetTextureScale("_BaseMap", new Vector2(grid, grid));
        }

        // ── 조회 (테스트/디버그) ────────────────────────────────

        public bool TryGetChunk(ChunkId id, out Mesh mesh, out Transform chunkTransform)
        {
            if (chunks.TryGetValue(id, out Chunk c))
            {
                mesh = c.Mesh;
                chunkTransform = c.Tr;
                return true;
            }
            mesh = null;
            chunkTransform = null;
            return false;
        }

        public bool IsActive(ChunkId id) => chunks.ContainsKey(id);

        /// <summary>방향(행성 로컬)을 덮는 활성 청크. 없으면 false (구멍)</summary>
        public bool TryFindCovering(Vector3 localDirection, out ChunkId id)
        {
            for (int depth = cfg != null ? cfg.maxDepth : 0; depth >= 0; depth--)
            {
                ChunkId candidate = CubeSphere.FromDirection(localDirection, depth);
                if (chunks.ContainsKey(candidate))
                {
                    id = candidate;
                    return true;
                }
            }
            id = default;
            return false;
        }

        /// <summary>깊이별 활성 청크 수</summary>
        public int[] CountPerDepth()
        {
            int max = cfg != null ? cfg.maxDepth : 0;
            var counts = new int[max + 1];
            foreach (ChunkId id in chunks.Keys)
            {
                if (id.Depth < counts.Length) counts[id.Depth]++;
            }
            return counts;
        }

        public int ActiveTriangleCount => meshData != null ? chunks.Count * meshData.TriangleCount : 0;

        // ── 정리 ────────────────────────────────────────────────

        void ClearChunks()
        {
            foreach (Chunk c in chunks.Values) DestroyChunk(c);
            chunks.Clear();
            while (pool.Count > 0) DestroyChunk(pool.Pop());
        }

        static void DestroyChunk(Chunk c)
        {
            if (c == null) return;
            if (c.Mesh != null) DestroyUnityObject(c.Mesh);
            if (c.Go != null) DestroyUnityObject(c.Go);
        }

        void DestroyRuntimeMaterial()
        {
            if (runtimeMaterial != null) DestroyUnityObject(runtimeMaterial);
            runtimeMaterial = null;
            if (gridMask != null) DestroyUnityObject(gridMask);
            gridMask = null;
            gridManaged = gridKeysValid = false;
            detailManaged = false;
            lastGridVisibility = null;
        }

        static void DestroyUnityObject(Object o)
        {
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }

        void OnDestroy()
        {
            ClearChunks();
            DestroyRuntimeMaterial();
        }
    }
}
