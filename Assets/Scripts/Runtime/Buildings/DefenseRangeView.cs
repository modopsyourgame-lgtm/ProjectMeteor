using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>방어시설 중심의 직선 사거리 구와 천체 지표의 교선. 작은 천체 전체가 사거리 안이면 세 대원으로 전체 범위를 표시한다.</summary>
    public sealed class DefenseRangeView : MonoBehaviour
    {
        GameManager gm;
        BuildController build;
        PlayerInteractor interactor;
        readonly LineRenderer[] lines = new LineRenderer[3];
        MaterialPropertyBlock colorBlock;
        CelestialBody shownBody;
        Vector3 shownLocal;
        float shownRadius, shownOffset;
        int shownSegments;
        public bool Visible { get; private set; }
        public bool WholeBody { get; private set; }
        public float ShownRange { get; private set; }
        public LineRenderer LineAt(int index) => lines[index];

        public void Init(GameManager manager) => gm = manager;

        public static float RangeFor(GameConfig config, BuildingKind kind)
        {
            switch (kind)
            {
                case BuildingKind.Turret: return config.turret.range;
                case BuildingKind.MissileLauncher: return config.missileLauncher.range;
                case BuildingKind.Laser: return config.laser.range;
                case BuildingKind.NukeSilo: return config.nuke.range;
                default: return 0f;
            }
        }

        void LateUpdate() => RefreshNow();

        public void RefreshNow()
        {
            if (gm == null || gm.Player == null || gm.Player.IsRiding || gm.State != GameState.Playing) { Hide(); return; }
            if (build == null) build = gm.Player.GetComponent<BuildController>();
            if (interactor == null) interactor = gm.Player.GetComponent<PlayerInteractor>();
            if (build != null && build.MenuOpen && build.Preview.IsVisible &&
                BuildController.TryKindOf(build.Tool, out BuildingKind kind))
            {
                Show(build.LastPlacement.Body, build.LastPlacement.Point, RangeFor(gm.Config, kind));
                return;
            }
            Building target = interactor != null ? interactor.AimedBuilding : null;
            if (target == null || target.IsDestroyed) { Hide(); return; }
            Show(target.Body, target.transform.position, RangeFor(gm.Config, target.Kind));
        }

        public void Show(CelestialBody body, Vector3 worldCenter, float range)
        {
            if (body == null || range <= 0f) { Hide(); return; }
            DefenseRangeConfig c = gm.Config.defenseRange;
            Vector3 local = body.transform.InverseTransformPoint(worldCenter).normalized;
            int segments = Mathf.Max(8, c.segments);
            bool whole = range >= body.Radius * 2f;
            bool rebuild = !Visible || shownBody != body || (shownLocal - local).sqrMagnitude > 1e-12f ||
                ShownRange != range || shownRadius != body.Radius || shownOffset != c.surfaceOffset || shownSegments != segments;
            Visible = true;
            WholeBody = whole;
            ShownRange = range;
            if (colorBlock == null) colorBlock = new MaterialPropertyBlock();
            colorBlock.SetColor("_BaseColor", c.color);
            for (int n = 0; n < lines.Length; n++)
            {
                bool active = whole || n == 0;
                LineRenderer line = lines[n];
                if (!active) { if (line != null) line.gameObject.SetActive(false); continue; }
                if (line == null)
                {
                    line = new GameObject("Defense range " + n).AddComponent<LineRenderer>();
                    lines[n] = line;
                    line.useWorldSpace = false;
                    line.loop = true;
                    line.sharedMaterial = gm.Catalog.defenseRangeMaterial;
                    line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    line.receiveShadows = false;
                }
                line.gameObject.SetActive(true);
                line.widthMultiplier = c.width;
                // HDR 색/알파는 블록에서 한 번만 적용한다. LineRenderer 정점 색은 흰색으로 둔다.
                line.startColor = line.endColor = Color.white;
                line.SetPropertyBlock(colorBlock);
                if (!rebuild) continue;
                line.transform.SetParent(body.transform, false);
                line.transform.localPosition = Vector3.zero;
                line.transform.localRotation = Quaternion.identity;
                line.positionCount = segments;
                Vector3 normal = whole ? (n == 0 ? Vector3.up : n == 1 ? Vector3.right : Vector3.forward) : local;
                float angle = whole ? Mathf.PI * 0.5f : 2f * Mathf.Asin(Mathf.Clamp01(range / (2f * body.Radius)));
                Vector3 tangent = Vector3.Cross(normal, Mathf.Abs(normal.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                Vector3 bitangent = Vector3.Cross(normal, tangent);
                for (int i = 0; i < segments; i++)
                {
                    float a = i * (Mathf.PI * 2f / segments);
                    Vector3 dir = normal * Mathf.Cos(angle) + (tangent * Mathf.Cos(a) + bitangent * Mathf.Sin(a)) * Mathf.Sin(angle);
                    line.SetPosition(i, dir * (body.Radius + c.surfaceOffset));
                }
            }
            shownBody = body; shownLocal = local; shownRadius = body.Radius;
            shownOffset = c.surfaceOffset; shownSegments = segments;
        }

        public void Hide()
        {
            Visible = false;
            for (int i = 0; i < lines.Length; i++) if (lines[i] != null) lines[i].gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            for (int i = 0; i < lines.Length; i++) if (lines[i] != null) Destroy(lines[i].gameObject);
        }
    }
}
