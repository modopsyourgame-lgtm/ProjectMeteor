using System;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ProjectMeteor
{
    public enum SatellitePick { NotSurface, OutOfRange, Ground }

    /// <summary>
    /// 위성 시점 화면 (9차 3단계). 지도 창의 뷰포트(지구본 자리)에 위성 카메라가 그린 실제 세계를 보여 준다:
    /// 카메라는 위성 위치에서 지표를 내려다보고(기본은 바로 아래), 드래그로 보는 점을 옮기고(위성 상대 오프셋, 최대 <c>panLimit</c>), 휠로 시야각을 줄이고 늘린다.
    /// 위성 바로 아래 반경 <c>footprintRadius</c> 안에서만 핵 목표를 지정할 수 있다 - 그 반경은 화면에 고리로 그려진다.
    /// 지도(<see cref="MapView"/>)의 하위 모드라 모달 · 입력 중재 · 확인 절차는 지도의 것을 그대로 쓴다. 카메라는 처음 들어갈 때 만든다(지도 생성자는 어떤 경우에도 던지지 않아야 한다).
    /// </summary>
    internal sealed class SatelliteView : IDisposable
    {
        const int RingPoints = 96;
        static readonly Color RingColor = new Color(0.40f, 1.00f, 0.70f, 0.95f);   // UiKit.Good
        static readonly Color MarkerColor = UiKit.Warn;

        readonly GameManager gm;
        readonly SatelliteConfig cfg;
        readonly MapConfig mapConfig;
        readonly RectTransform viewport;
        readonly Canvas canvas;
        readonly Vector2[] ringBuffer = new Vector2[RingPoints];
        GameObject cameraObject;
        Camera camera;
        RenderTexture texture;
        SatelliteRing ring;
        RectTransform marker;
        Text markerLabel;
        Satellite satellite;
        float fov;
        Vector2 pan;
        bool disposed;

        public SatelliteView(GameManager manager, MapConfig map, RectTransform viewportRect, Canvas parentCanvas)
        {
            gm = manager; mapConfig = map; viewport = viewportRect; canvas = parentCanvas;
            cfg = manager.Config.satellite ?? new SatelliteConfig();
            fov = StartFov();
        }

        public bool Active => satellite != null && !disposed;
        public Satellite Current => satellite;
        public Camera Camera => camera;
        public RenderTexture Texture => texture;
        public float Fov => fov;
        public Vector2 Pan => pan;
        public SatelliteRing Ring => ring;
        public RectTransform Marker => marker;

        float StartFov() => Mathf.Clamp(cfg.viewFovDegrees, Mathf.Min(cfg.minFovDegrees, cfg.maxFovDegrees), Mathf.Max(cfg.minFovDegrees, cfg.maxFovDegrees));

        /// <summary>이 위성의 시점으로 들어간다 (시야는 위성 바로 아래 · 기본 시야각으로 처음부터).</summary>
        public bool Enter(Satellite target)
        {
            if (disposed || target == null) return false;
            if (!EnsureCamera()) return false;
            satellite = target; pan = Vector2.zero; fov = StartFov();
            camera.enabled = true;
            AttachSurfaceLod();
            if (ring != null) ring.gameObject.SetActive(true);
            PlaceCamera();
            return true;
        }

        public void Exit()
        {
            satellite = null; pan = Vector2.zero;
            DetachSurfaceLod();
            if (camera != null) camera.enabled = false;
            if (ring != null) { ring.Clear(); ring.gameObject.SetActive(false); }
            if (marker != null) marker.gameObject.SetActive(false);
        }

        // 지표 청크의 LOD 선택 기준 카메라를 위성 카메라로 바꾼다: 평소에는 플레이어(주 카메라) 기준이라 지평선 너머(약 140m 밖)는 만들지 않아 위성에서 지표가 비어 보인다.
        // 닫으면 원래대로 돌려 플레이어 주변을 다시 채운다 (구멍을 메우는 청크는 프레임 예산과 무관하게 만든다).
        Camera surfaceCameraBefore;
        bool surfaceAttached;
        void AttachSurfaceLod()
        {
            PlanetSurface surface = gm.Planet != null ? gm.Planet.Surface : null;
            if (surface == null || camera == null) return;
            if (!surfaceAttached) { surfaceCameraBefore = surface.ViewCamera; surfaceAttached = true; }
            surface.ViewCamera = camera;
        }
        void DetachSurfaceLod()
        {
            if (!surfaceAttached) return;
            surfaceAttached = false;
            PlanetSurface surface = gm != null && gm.Planet != null ? gm.Planet.Surface : null;
            if (surface != null && surface.ViewCamera == camera) surface.ViewCamera = surfaceCameraBefore;
            surfaceCameraBefore = null;
        }

        bool EnsureCamera()
        {
            if (camera != null) return true;
            try
            {
                cameraObject = new GameObject("Satellite camera", typeof(Camera));
                cameraObject.transform.SetParent(gm.transform, false);
                camera = cameraObject.GetComponent<Camera>();
                Camera main = gm.MainCamera;
                if (main != null) camera.CopyFrom(main);
                camera.cullingMask &= ~(1 << Mathf.Clamp(mapConfig.mapLayer, 8, 31));
                camera.allowHDR = main != null && main.allowHDR;
                camera.nearClipPlane = 50f; camera.farClipPlane = 40000f;
                camera.depth = (main != null ? main.depth : 0f) - 2f;
                camera.stereoTargetEye = StereoTargetEyeMask.None;
                var data = camera.GetUniversalAdditionalCameraData();
                data.renderShadows = false; data.renderPostProcessing = false;
                int size = Mathf.Max(256, mapConfig.renderTextureSize);
                texture = new RenderTexture(size, size, 24) { name = "Satellite render target" };
                texture.Create();
                camera.targetTexture = texture; camera.aspect = 1f; camera.enabled = false;

                var ringObject = new GameObject("Satellite footprint", typeof(RectTransform), typeof(CanvasRenderer));   // CanvasRenderer 를 먼저 둔다: 자손 Graphic 의 RequireComponent 가 AddComponent 직후에 안 잡혔다
                ringObject.transform.SetParent(viewport, false);
                var ringRect = (RectTransform)ringObject.transform;
                ringRect.anchorMin = ringRect.anchorMax = new Vector2(.5f, .5f); ringRect.pivot = new Vector2(.5f, .5f);
                ringRect.anchoredPosition = Vector2.zero; ringRect.sizeDelta = viewport.rect.size;
                ring = ringObject.AddComponent<SatelliteRing>();
                ring.material = UiKit.Foreground; ring.color = RingColor; ring.raycastTarget = false;
                ringObject.SetActive(false);

                marker = UiKit.Panel(viewport, "Satellite target", new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, Vector2.one * Mathf.Max(8f, mapConfig.iconSize + 6f), MarkerColor);
                var outline = marker.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(0f, 0f, 0f, .95f); outline.effectDistance = new Vector2(2f, -2f); outline.useGraphicAlpha = false;
                markerLabel = UiKit.Label(marker, "Label", mapConfig.compassMarkerFontSize, TextAnchor.MiddleLeft, MarkerColor, marker.sizeDelta.x + 2f, 0, mapConfig.listWidth, mapConfig.mapLabelHeight);
                markerLabel.text = "핵 목표";
                var labelOutline = markerLabel.gameObject.AddComponent<Outline>();
                labelOutline.effectColor = new Color(0f, 0f, 0f, .9f); labelOutline.effectDistance = new Vector2(1f, -1f); labelOutline.useGraphicAlpha = false;
                marker.gameObject.SetActive(false);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError("[Satellite] 위성 시점 카메라를 만들지 못했습니다: " + e);
                Dispose();
                return false;
            }
        }

        // ── 카메라 ───────────────────────────────────────────

        /// <summary>지표 접평면의 기저 (radial = 위, forward = 위성 진행 방향의 접선 = 화면 위쪽, right = 화면 오른쪽)</summary>
        bool Basis(out Vector3 position, out Vector3 radial, out Vector3 forward, out Vector3 right)
        {
            position = default; radial = Vector3.up; forward = Vector3.forward; right = Vector3.right;
            if (satellite == null || gm.Planet == null) return false;
            DVec3 world = satellite.Position;
            DVec3 relative = world - gm.Planet.CenterExact;
            if (!(relative.Length > 0.0)) return false;
            position = world.ToVector3();
            radial = relative.Normalized.ToVector3();
            Vector3 ahead = (satellite.PositionAt(gm.PlayTime + 1.0) - world).ToVector3();
            forward = Vector3.ProjectOnPlane(ahead, radial);
            if (forward.sqrMagnitude < 1e-6f) forward = Vector3.ProjectOnPlane(Vector3.forward, radial);
            if (forward.sqrMagnitude < 1e-6f) forward = Vector3.ProjectOnPlane(Vector3.right, radial);
            forward.Normalize();
            right = Vector3.Cross(radial, forward);
            return true;
        }

        /// <summary>카메라를 지금 위성 위치로 옮기고 보는 점(바로 아래 + 오프셋)을 향하게 한다. 클릭 판정 직전에도 부른다(같은 시각의 위성 위치와 맞추려고).</summary>
        public void PlaceCamera()
        {
            if (camera == null || !Basis(out Vector3 position, out Vector3 radial, out Vector3 forward, out Vector3 right)) return;
            float radius = (float)gm.Planet.Radius;
            Vector3 offset = right * pan.x + forward * pan.y;
            Vector3 aim = gm.Planet.Center + (radial * radius + offset).normalized * radius;
            camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(aim - position, forward));
            camera.fieldOfView = fov;
            camera.aspect = viewport.rect.width / Mathf.Max(1f, viewport.rect.height);
        }

        /// <summary>지표 위 미터 / 화면 픽셀 (위성 바로 아래, 현재 시야각). 드래그 거리를 지표 이동으로 바꾼다.</summary>
        float MetersPerPixel()
        {
            if (satellite == null) return 1f;
            double altitude = satellite.Orbit.altitude;
            double extent = SatelliteMath.GroundHalfExtent(altitude, fov);
            float pixels = Mathf.Max(1f, viewport.rect.height * (canvas != null ? canvas.scaleFactor : 1f));
            return (float)(2.0 * extent / pixels);
        }

        /// <summary>화면에서 delta 픽셀 끌었다: 끈 쪽으로 지표가 따라오게(손으로 잡고 끄는 느낌) 보는 점을 반대로 옮긴다.</summary>
        public void PanBy(Vector2 deltaPixels)
        {
            if (!Active) return;
            float meters = MetersPerPixel();
            pan -= deltaPixels * meters;
            pan = Vector2.ClampMagnitude(pan, Mathf.Max(0f, cfg.panLimit));
            PlaceCamera();
        }

        /// <summary>휠: sign &gt; 0 확대(시야각을 줄임), &lt; 0 축소. 한 칸마다 시야각에 <c>zoomRatioPerStep</c> 를 곱하거나 나눈다.</summary>
        public void ZoomBy(float sign)
        {
            if (!Active || sign == 0f) return;
            float ratio = Mathf.Clamp(cfg.zoomRatioPerStep, 0.5f, 0.99f);
            float lo = Mathf.Min(cfg.minFovDegrees, cfg.maxFovDegrees), hi = Mathf.Max(cfg.minFovDegrees, cfg.maxFovDegrees);
            fov = Mathf.Clamp(sign > 0f ? fov * ratio : fov / ratio, lo, hi);
            PlaceCamera();
        }

        // ── 매 프레임 ────────────────────────────────────────

        public void Refresh(MapController owner)
        {
            if (!Active || camera == null) return;
            PlaceCamera();
            RefreshRing();
            RefreshMarker(owner);
        }

        void RefreshRing()
        {
            if (ring == null) return;
            ((RectTransform)ring.transform).sizeDelta = viewport.rect.size;
            if (!Basis(out _, out Vector3 radial, out Vector3 forward, out Vector3 right)) { ring.Clear(); return; }
            Planet planet = gm.Planet;
            float radius = (float)planet.Radius;
            float angle = cfg.footprintRadius / radius;
            float sin = Mathf.Sin(angle), cos = Mathf.Cos(angle);
            int n = 0;
            for (int i = 0; i < RingPoints; i++)
            {
                float phi = i * (2f * Mathf.PI / RingPoints);
                Vector3 direction = radial * cos + (forward * Mathf.Cos(phi) + right * Mathf.Sin(phi)) * sin;
                Vector3 view = camera.WorldToViewportPoint(planet.Center + direction * radius);
                if (view.z <= 0f) continue;
                ringBuffer[n++] = new Vector2(view.x, view.y);
            }
            // 점이 한 바퀴 다 있어야 닫힌 선으로 그린다 (카메라 뒤로 간 점이 있으면 그리지 않는다)
            if (n == RingPoints) ring.SetPoints(ringBuffer, n, Mathf.Max(2f, mapConfig.radiationLinePixels));
            else ring.Clear();
        }

        void RefreshMarker(MapController owner)
        {
            if (marker == null) return;
            bool show = false;
            Vector2 anchored = default;
            if (owner != null && owner.StrikeBody != null && owner.StrikeBody == gm.Planet && satellite != null)
            {
                Planet planet = gm.Planet;
                Vector3 world = MapMath.SurfacePoint(planet.CenterExact, planet.transform.rotation, planet.Radius, owner.StrikeDirection).ToVector3();
                Vector3 view = camera.WorldToViewportPoint(world);
                // 위성에서 보이는 쪽(앞)에 있는 점만: 점에서 위성까지 방향이 지표 바깥쪽과 같은 쪽
                Vector3 outward = world - planet.Center;
                bool facing = Vector3.Dot(camera.transform.position - world, outward) > 0f;
                Rect rect = viewport.rect;
                show = facing && view.z > 0f && view.x >= 0f && view.x <= 1f && view.y >= 0f && view.y <= 1f;
                anchored = new Vector2((view.x - .5f) * rect.width, (view.y - .5f) * rect.height);
            }
            if (marker.gameObject.activeSelf != show) marker.gameObject.SetActive(show);
            if (show) marker.anchoredPosition = anchored;
        }

        // ── 지점 지정 ────────────────────────────────────────

        /// <summary>
        /// 뷰포트 0~1 좌표의 점이 어느 지표 점인가. 지표가 아니면 <see cref="SatellitePick.NotSurface"/>(하늘 · 가려진 곳),
        /// 위성 바로 아래 반경 안이 아니면 <see cref="SatellitePick.OutOfRange"/>(distance = 바로 아래 점까지 지표 거리), 안이면 <see cref="SatellitePick.Ground"/>.
        /// </summary>
        public SatellitePick Pick(Vector2 viewportPoint, out Vector3 local, out double distance)
        {
            local = Vector3.up; distance = double.NaN;
            if (!Active || camera == null) return SatellitePick.NotSurface;
            PlaceCamera();
            Planet planet = gm.Planet;
            Ray ray = camera.ViewportPointToRay(new Vector3(viewportPoint.x, viewportPoint.y, 0f));
            if (!MapMath.TryPickSurface(ray, planet.Center, (float)planet.Radius, planet.transform.rotation, out _, out local)) return SatellitePick.NotSurface;
            if (!satellite.TrySubPoint(out Vector3 sub)) return SatellitePick.NotSurface;
            return SatelliteMath.InFootprint(sub, local, planet.Radius, cfg.footprintRadius, out distance) ? SatellitePick.Ground : SatellitePick.OutOfRange;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            DetachSurfaceLod();
            satellite = null;
            if (camera != null) { camera.enabled = false; camera.targetTexture = null; }
            if (RenderTexture.active == texture) RenderTexture.active = null;
            if (texture != null) { texture.Release(); Object.Destroy(texture); texture = null; }
            if (cameraObject != null) Object.Destroy(cameraObject);
            if (ring != null) Object.Destroy(ring.gameObject);
            if (marker != null) Object.Destroy(marker.gameObject);
            camera = null; cameraObject = null; ring = null; marker = null;
        }
    }
}
