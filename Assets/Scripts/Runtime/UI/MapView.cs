using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ProjectMeteor
{
    /// <summary>별도 layer의 작은 천체 모형을 그리는 지도. 실제 세계 오브젝트나 충돌체는 복제하지 않는다.</summary>
    public sealed class MapView : IDisposable
    {
        const string Help = "[M / Esc] 닫기 · 드래그: 회전 · 휠: 확대 · 좌클릭: 표식 · 우클릭: 표식 삭제";
        const string WarningHelp = "핵 발사 경보  /  " + Help;
        const string StrikeHelp = "핵 목표 지정  ·  드래그: 회전  ·  좌클릭: 목표 선택  ·  우클릭: 지정 취소";
        const string WarningStrikeHelp = "핵 발사 경보  /  " + StrikeHelp;
        const string RearMarkerSuffix = " (뒷면)";
        static readonly Color GlobeColor = new Color32(38, 91, 124, 255);
        static readonly Color RearMarkerColor = new Color32(162, 190, 230, 255);
        sealed class BodyRow { public CelestialBody Body; public Transform Visual; public LineRenderer Orbit; public Vector3[] Points; public Pin Badge; }
        sealed class Pin
        {
            public int Id; public Building Building; public Nest Nest; public Transform Anchor; public RectTransform Icon; public Text Label, ListLabel;
            public UnityEngine.UI.Image Glyph;
            public string Prefix; public int LastDistance = int.MinValue; public bool Seen;
            public int LastSeconds = int.MinValue;
            public bool Front = true;
        }
        readonly GameManager gm;
        readonly MapController owner;
        readonly MapConfig cfg;
        readonly List<BodyRow> bodies = new List<BodyRow>();
        readonly List<Pin> users = new List<Pin>(), buildings = new List<Pin>();
        readonly List<Pin> nests = new List<Pin>();
        readonly List<Pin> meteorPins = new List<Pin>();
        readonly List<Meteor> meteorWarnings = new List<Meteor>();
        readonly RectTransform veil, listContent;
        readonly RawImage image;
        readonly Text hint, zoomLabel;
        readonly GameObject world;
        readonly Mesh sphere;
        readonly Material planetMaterial, asteroidMaterial;
        readonly Material modelSource;   // 카탈로그가 직렬화로 든 지도 모형 재질 (PrefabCatalog.mapMaterial). 공유 에셋이므로 파괴하지 않는다
        readonly Pin player;
        readonly Graphic[] playerFacingGraphics;
        readonly MapStrikePanel strikePanel;
        readonly MapRadiationLayer radiation;
        readonly Pin targetPin;
        Image targetCenter;
        bool targetFront = true;
        const string TargetLabelFront = "핵 목표", TargetLabelBack = "핵 목표 (뒷면)";
        readonly Material radiationMaterial;
        Camera maskedCamera;
        bool originalMapBit, open, disposed, cameraOriented, warning;
        CelestialBody cameraFrameBody;
        Quaternion cameraFrameRotation = Quaternion.identity;
        // 드래그로 고른 방향을 현재 천체의 로컬 방향으로 보존한다.
        Vector3 viewDirection = Vector3.back, viewUp = Vector3.up;
        readonly float defaultZoom;
        float zoom, lastLabelZoom, radius = 1f;
        Vector2 pan;
        readonly List<Rect> occupiedPins = new List<Rect>();
        readonly int layer, layerBit;
        Vector2 lastCanvasSize;
        float lastStrikeHeight;
        bool lastExpanded;
        int normalVeilOrder;
        string notice;           // 7차 5단계: 안내 줄에 잠깐 보이는 문구 (표식 상한 등)
        float noticeUntil;
        bool noticeApplied, targeting;
        public Canvas Canvas { get; }
        public RectTransform Rect { get; }
        public RectTransform ViewportRect => image != null ? image.rectTransform : null;
        public Camera Camera { get; }
        public RenderTexture Texture { get; }
        public MapPointerSurface Surface { get; }
        public bool IsAlive => !disposed && Canvas != null && Rect != null && image != null && Camera != null && world != null;
        public float ZoomFactor => zoom;
        public int DistanceWriteCount { get; private set; }
        public string HeaderContent => hint != null ? hint.text : string.Empty;
        public int HeaderWriteCount { get; private set; } = 1;
        public RectTransform PlayerIcon => player.Icon;
        public RectTransform PlayerFacing { get; }
        /// <summary>핵 목표 마커 (UI 핀 아이콘, 시험과 안내가 읽는다). 항상 다른 핀 위에 그려진다</summary>
        public RectTransform TargetIcon => targetPin != null ? targetPin.Icon : null;
        public Transform TargetAnchor => targetPin != null ? targetPin.Anchor : null;
        public string TargetLabelText => targetPin != null && targetPin.Label != null ? targetPin.Label.text : string.Empty;
        /// <summary>목표가 지구 앞면에 있는가 (false 면 옅은 '(뒷면)' 표시)</summary>
        public bool TargetOnNearSide => targetFront;

        // ── 핵 조준 패널의 입력 (9차 3단계) ─────────────────────────
        public SandboxField LatitudeField => strikePanel.LatitudeField;
        public SandboxField LongitudeField => strikePanel.LongitudeField;
        public Button CoordinateButton => strikePanel.CoordinateButton;
        public Button GlobeButton => strikePanel.GlobeButton;
        public Button SatelliteButton(int index) => index >= 0 && index < strikePanel.SatelliteButtons.Length ? strikePanel.SatelliteButtons[index] : null;
        public RectTransform StrikeOrders => (RectTransform)strikePanel.StrikeRect;
        /// <summary>좌표 입력 칸에 포커스가 있는가 (첫 Esc 가 칸 포커스부터 푸는 데 쓴다)</summary>
        public bool CoordinateFieldFocused => strikePanel.FieldFocused;
        public void ClearCoordinateFocus() => strikePanel.ClearFocus();

        // ── 위성 시점 (지도 창의 하위 모드) ─────────────────────────
        SatelliteView satellite;
        bool satelliteApplied;
        const string SatelliteHelp = "위성 시점  ·  드래그: 시야 이동  ·  휠: 확대  ·  좌클릭: 핵 목표 선택(위성 아래 반경 안)  ·  우클릭: 지정 취소";
        const string WarningSatelliteHelp = "핵 발사 경보  /  " + SatelliteHelp;
        public bool SatelliteMode => satellite != null && satellite.Active;
        public int SatelliteIndex => SatelliteMode ? satellite.Current.Slot : -1;
        public Camera SatelliteCamera => satellite != null ? satellite.Camera : null;
        public RenderTexture SatelliteTexture => satellite != null ? satellite.Texture : null;
        public SatelliteRing SatelliteFootprint => satellite != null ? satellite.Ring : null;
        public RectTransform SatelliteTargetIcon => satellite != null ? satellite.Marker : null;
        public float SatelliteFov => satellite != null ? satellite.Fov : 0f;
        public Vector2 SatellitePan => satellite != null ? satellite.Pan : Vector2.zero;
        public RawImage ViewportImage => image;
        public Button StrikeModeButton => strikePanel.ActionButton;
        public Button StrikeConfirmButton => strikePanel.ConfirmButton;
        public Transform BodyVisual(CelestialBody body) { for (int i = 0; i < bodies.Count; i++) if (bodies[i].Body == body) return bodies[i].Visual; return null; }
        public Transform MarkerVisual(int id) { for (int i = 0; i < users.Count; i++) if (users[i].Id == id) return users[i].Anchor; return null; }
        public RectTransform MarkerIcon(int id) { for (int i = 0; i < users.Count; i++) if (users[i].Id == id) return users[i].Icon; return null; }
        public RectTransform NestIcon(Nest nest)
        {
            if (nest == null) return null;
            for (int i = 0; i < nests.Count; i++) if (nests[i].Nest == nest) return nests[i].Icon;
            return null;
        }
        public Transform BuildingVisual(Building building) { for (int i = 0; i < buildings.Count; i++) if (buildings[i].Building == building) return buildings[i].Anchor; return null; }
        public Text MarkerListLabel(int id) { for (int i = 0; i < users.Count; i++) if (users[i].Id == id) return users[i].ListLabel; return null; }

        public MapView(GameManager manager, MapController controller, Canvas canvas)
        {
            gm = manager; owner = controller; cfg = gm.Config.map; Canvas = canvas;
            // 천체 모형 재질은 셰이더를 이름으로 찾지 않고 카탈로그의 직렬화 참조에서 복사한다. 출시 플레이어에서 Shader.Find 는 포함되지 않은 셰이더에 null 을 줘서
            // 예전에는 여기서 예외가 나 HudView.BuildUi 가 통째로 멈췄다 (7차 1단계, H1). 객체를 만들기 전에 확인해 실패해도 남는 것이 없다.
            modelSource = gm.Catalog != null ? gm.Catalog.mapMaterial : null;
            if (modelSource == null) throw new InvalidOperationException("PrefabCatalog.mapMaterial 이 비어 있어 지도 모형을 만들 수 없습니다 (셰이더를 이름으로 찾지 않습니다: 출시 플레이어에서는 null). 'ProjectMeteor > Build Prototype' 으로 카탈로그를 다시 만드세요.");
            try
            {
                layer = Mathf.Clamp(cfg.mapLayer, 8, 31); layerBit = 1 << layer;
                defaultZoom = Mathf.Clamp(cfg.initialZoom, Mathf.Max(.001f, cfg.minZoom), Mathf.Max(.001f, cfg.maxZoom));
                zoom = defaultZoom;
                if (canvas.GetComponent<GraphicRaycaster>() == null) canvas.gameObject.AddComponent<GraphicRaycaster>();
                veil = UiKit.Panel(canvas.transform, "MapVeil", Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, UiKit.PanelColor);
                veil.anchorMax = Vector2.one; veil.offsetMin = veil.offsetMax = Vector2.zero;
                veil.GetComponent<Image>().raycastTarget = true;
                Rect = UiKit.Panel(veil, "Map", new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero,
                    new Vector2(cfg.panelWidth, cfg.panelHeight), new Color(UiKit.PanelColor.r, UiKit.PanelColor.g, UiKit.PanelColor.b, 1));
                Rect.GetComponent<Image>().raycastTarget = true;
                hint=UiKit.Label(Rect, "MapHint", cfg.compassFontSize, TextAnchor.MiddleLeft, UiKit.TextMain, cfg.padding, 0,
                    cfg.panelWidth - cfg.padding * 2, cfg.padding * 2); hint.text=Help;
                hint.horizontalOverflow = HorizontalWrapMode.Wrap;
                zoomLabel = UiKit.Label(Rect, "MapZoom", cfg.compassFontSize, TextAnchor.MiddleRight, UiKit.Accent,
                    0, 0, 1f, cfg.padding * 2);
                zoomLabel.rectTransform.anchorMin = zoomLabel.rectTransform.anchorMax = zoomLabel.rectTransform.pivot = Vector2.one;
                zoomLabel.rectTransform.anchoredPosition = new Vector2(-cfg.padding, 0f);
                var viewport = UiKit.Rect(Rect, "MapViewport", new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, Vector2.one);
                image = viewport.gameObject.AddComponent<RawImage>(); image.material = UiKit.Foreground; image.color = Color.white; image.raycastTarget = true;
                viewport.gameObject.AddComponent<RectMask2D>();
                Surface = viewport.gameObject.AddComponent<MapPointerSurface>(); Surface.Init(owner);
                var list = UiKit.Panel(Rect, "MarkerList", new Vector2(1, 1), new Vector2(1, 1), Vector2.zero, Vector2.one, UiKit.PanelColor);
                list.GetComponent<Image>().raycastTarget = true;
                list.gameObject.AddComponent<RectMask2D>();
                var scroll = list.gameObject.AddComponent<ScrollRect>(); scroll.horizontal = false; scroll.vertical = true;
                scroll.viewport = list; scroll.movementType = ScrollRect.MovementType.Clamped;
                listContent = UiKit.Rect(list, "Content", new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, Vector2.one);
                scroll.content = listContent;
                strikePanel = new MapStrikePanel(Rect, cfg, owner);
                world = new GameObject("Map models (isolated layer)"); world.layer = layer;
                int segments = Mathf.Max(3, cfg.orbitSegments);
                sphere = SphereMeshBuilder.Create(segments, Mathf.Max(3, segments / 2));
                planetMaterial = Material(GlobeColor); asteroidMaterial = Material(UiKit.Warn);
                radiationMaterial = Material(cfg.radiationColor);
                radiation = new MapRadiationLayer(cfg, world.transform, listContent, radiationMaterial);
                var cameraObject = new GameObject("Map camera", typeof(Camera)); cameraObject.layer = layer; cameraObject.transform.SetParent(world.transform, false);
                Camera = cameraObject.GetComponent<Camera>(); Camera.orthographic = true; Camera.cullingMask = layerBit;
                Camera.clearFlags = CameraClearFlags.SolidColor; Camera.backgroundColor = new Color(UiKit.PanelColor.r, UiKit.PanelColor.g, UiKit.PanelColor.b, 1);
                int size = Mathf.Max(1, cfg.renderTextureSize);
                Texture = new RenderTexture(size, size, 24) { name = "Map render target" }; Texture.Create();
                Camera.targetTexture = Texture; Camera.enabled = false; image.texture = Texture;
                targetPin = CreatePin("Nuclear target", UiKit.Warn, false); StyleTargetPin();
                ShowPin(targetPin, false);
                player = CreatePin("Player", UiKit.Good, false); player.Prefix = "현재 위치";
                player.Label.text = player.Prefix;
                PlayerFacing = UiKit.Rect(player.Icon,"Facing",new Vector2(.5f,.5f),new Vector2(.5f,.5f),Vector2.zero,Vector2.one*cfg.mapIconSize*2);
                UiKit.Panel(PlayerFacing,"Stem",new Vector2(.5f,.5f),new Vector2(.5f,0),Vector2.zero,new Vector2(cfg.iconSize/6,cfg.iconSize*2),UiKit.Good);
                RectTransform headLeft=UiKit.Panel(PlayerFacing,"HeadLeft",new Vector2(.5f,.5f),new Vector2(.5f,1),new Vector2(0,cfg.iconSize*2),new Vector2(cfg.iconSize/6,cfg.iconSize),UiKit.Good);
                RectTransform headRight=UiKit.Panel(PlayerFacing,"HeadRight",new Vector2(.5f,.5f),new Vector2(.5f,1),new Vector2(0,cfg.iconSize*2),new Vector2(cfg.iconSize/6,cfg.iconSize),UiKit.Good);
                headLeft.localRotation=Quaternion.Euler(0,0,-45); headRight.localRotation=Quaternion.Euler(0,0,45);
                playerFacingGraphics = PlayerFacing.GetComponentsInChildren<Graphic>();
                Layout();
            }
            catch
            {
                Dispose();   // 만들다 만 UI · 모형 · 렌더 텍스처를 정리하고 예외는 그대로 올린다: MapController 가 받아 지도만 끈다
                throw;
            }
        }
        Material Material(Color color)
        {
            var material = new Material(modelSource) { name = "Map material" };
            material.color = color; return material;
        }
        Transform Model(string name, Material material)
        {
            var model = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)); model.layer = layer;
            model.transform.SetParent(world.transform, false); model.GetComponent<MeshFilter>().sharedMesh = sphere;
            var renderer = model.GetComponent<MeshRenderer>(); renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false; return model.transform;
        }
        Pin CreatePin(string name, Color color, bool listed)
        {
            var anchor = new GameObject(name + " position"); anchor.layer = layer; anchor.transform.SetParent(world.transform, false);
            var icon = UiKit.Panel(image.transform, name, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero,
                Vector2.one * cfg.mapIconSize, color);
            var label = Outlined(UiKit.Label(icon, "Distance", cfg.mapMarkerFontSize, TextAnchor.MiddleLeft, color,
                cfg.mapIconSize, 0, cfg.listWidth, cfg.mapLabelHeight));
            var pin = new Pin { Anchor = anchor.transform, Icon = icon, Glyph = icon.GetComponent<UnityEngine.UI.Image>(), Label = label };
            if (listed) pin.ListLabel = UiKit.Label(listContent, name, cfg.compassMarkerFontSize, TextAnchor.MiddleLeft, color,
                0, 0, cfg.listWidth, cfg.padding * 2);
            RaiseTargetPin();
            return pin;
        }

        // ── 핵 목표 마커 (9차 3단계) ─────────────────────────────
        // 원인(화소로 확인): 목표 핀은 생성자에서 가장 먼저 만든 핀이라 UGUI 가 모든 핀 · 글자의 아래에 그렸다. 지도를 처음 열면 시야 가운데가 기지(플레이어 · 본부 · 건물 핀이 모인 곳)라서
        // 기지 쪽을 목표로 고르면 목표 핀이 그 핀들에 완전히 가려졌다(시험: 기지에서 벗어난 곳은 아이콘 화소 132~137, 기지 위는 0). 각도 의존 논리는 없었다.
        // 고침: 핀이 새로 생길 때마다 목표 핀을 맨 위로 올리고(RaiseTargetPin), 더 크고(22px) 테두리 · 가운데 점이 있는 모양으로 만들고, 지구 뒷면이면 숨기지 않고 옅게 '(뒷면)'으로 보인다.
        void StyleTargetPin()
        {
            float size = Mathf.Max(cfg.mapIconSize, cfg.targetMarkerSize);
            targetPin.Icon.sizeDelta = Vector2.one * size;
            var outline = targetPin.Icon.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, .95f); outline.effectDistance = new Vector2(2f, -2f); outline.useGraphicAlpha = true;
            targetCenter = UiKit.Panel(targetPin.Icon, "Center", new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, Vector2.one * Mathf.Max(2f, Mathf.Round(size * .36f)), Color.white).GetComponent<Image>();
            // 글자는 아이콘 오른쪽 위로 올려 놓는다: 같은 줄(아이콘 오른쪽)에 놓이는 플레이어 · 본부 핀의 글자와 겹쳐 뭉개지지 않게 한다 (기지 위를 목표로 고른 화면에서 확인)
            targetPin.Label.rectTransform.anchoredPosition = new Vector2(size, cfg.mapLabelHeight);
            targetPin.Label.text = TargetLabelFront;
            targetFront = true;
        }
        void RaiseTargetPin()
        {
            if (targetPin == null || targetPin.Icon == null) return;
            Transform parent = targetPin.Icon.parent;
            if (parent != null && targetPin.Icon.GetSiblingIndex() != parent.childCount - 1) targetPin.Icon.SetAsLastSibling();
        }
        /// <summary>뒷면 목표는 별도 색과 '(뒷면)'으로 표시한다. 바뀔 때만 글자와 색을 쓴다.</summary>
        void ApplyTargetFacing(bool front)
        {
            if (front == targetFront) return;
            targetFront = front;
            float alpha = front ? 1f : Mathf.Clamp01(cfg.targetGhostAlpha);
            Color color = front ? UiKit.Warn : RearMarkerColor;
            targetPin.Glyph.color = new Color(color.r, color.g, color.b, alpha);
            if (targetCenter != null) targetCenter.color = new Color(1f, 1f, 1f, alpha);
            targetPin.Label.color = color;
            targetPin.Label.text = front ? TargetLabelFront : TargetLabelBack;
        }
        void Layout()
        {
            if (!IsAlive) return;
            Vector2 canvasSize = ((RectTransform)Canvas.transform).rect.size;
            bool expanded = owner.IsPicking || owner.StrikeMode != MapStrikeMode.Off;
            if (canvasSize == lastCanvasSize && strikePanel.Height == lastStrikeHeight && expanded == lastExpanded) return;
            lastCanvasSize = canvasSize; lastStrikeHeight = strikePanel.Height;
            if (expanded != lastExpanded)
            {
                if (expanded) { normalVeilOrder = veil.GetSiblingIndex(); veil.SetAsLastSibling(); }
                else veil.SetSiblingIndex(normalVeilOrder);
            }
            lastExpanded = expanded;
            Vector2 desired = expanded ? canvasSize * cfg.coordinatePanelFraction : new Vector2(cfg.panelWidth, cfg.panelHeight);
            Vector2 size = Vector2.Max(Vector2.one, Vector2.Min(desired, canvasSize - Vector2.one * (cfg.padding * 2)));
            Rect.sizeDelta = size;
            float headerWidth = Mathf.Max(1f, size.x - cfg.padding * 2);
            float zoomWidth = Mathf.Min(cfg.compassFontSize * 8f, headerWidth * .35f);
            zoomLabel.rectTransform.sizeDelta = new Vector2(zoomWidth, cfg.padding * 2);
            hint.rectTransform.sizeDelta = new Vector2(Mathf.Max(1f, headerWidth - zoomWidth - cfg.padding), cfg.padding * 2);
            float availableWidth = Mathf.Max(1, size.x - cfg.listWidth - cfg.padding * 3);
            float availableHeight = Mathf.Max(1, size.y - cfg.padding * 4);
            float side = Mathf.Min(availableWidth, availableHeight);
            image.rectTransform.anchoredPosition = new Vector2(cfg.padding, -cfg.padding * 3);
            Vector2 viewportSize = expanded ? new Vector2(availableWidth, availableHeight) : Vector2.one * side;
            image.rectTransform.sizeDelta = viewportSize;
            Camera.aspect = viewportSize.x / viewportSize.y;
            var list = (RectTransform)listContent.parent;
            list.anchoredPosition = new Vector2(-cfg.padding, -cfg.padding * 3);
            list.sizeDelta = new Vector2(Mathf.Min(cfg.listWidth, size.x - cfg.padding * 2), Mathf.Max(1, size.y - cfg.padding * 5 - strikePanel.Height));
        }
        void MaskMainCamera()
        {
            Camera current = gm.MainCamera;
            if (maskedCamera != current) { RestoreMainCamera(); maskedCamera = current; if (current != null) originalMapBit = (current.cullingMask & layerBit) != 0; }
            if (maskedCamera != null) { maskedCamera.cullingMask &= ~layerBit; Camera.depth = maskedCamera.depth - 1; }
        }
        void RestoreMainCamera()
        {
            if (maskedCamera != null) maskedCamera.cullingMask = originalMapBit ? maskedCamera.cullingMask | layerBit : maskedCamera.cullingMask & ~layerBit;
            maskedCamera = null;
        }
        /// <summary>이 위성의 시점으로 바꾼다: 뷰포트(지구본 자리)에 위성 카메라 화면이 뜨고 지구본 핀은 숨는다. 지도가 열려 있을 때만.</summary>
        public bool EnterSatellite(Satellite target)
        {
            if (!IsAlive || !open || target == null) return false;
            if (satellite == null) satellite = new SatelliteView(gm, cfg, image.rectTransform, Canvas);
            if (!satellite.Enter(target)) return false;
            image.texture = satellite.Texture;
            Camera.enabled = false;   // 지구본 카메라는 쉰다
            HideGlobePins();
            Refresh();
            return true;
        }

        /// <summary>지구본으로 돌아간다 (위성 시점이 아니면 아무 일도 없다)</summary>
        public void ExitSatellite()
        {
            if (satellite == null || !satellite.Active) return;
            satellite.Exit();
            if (!disposed && image != null && Texture != null) image.texture = Texture;
            if (!disposed && Camera != null) Camera.enabled = open && IsAlive;
            if (!disposed && IsAlive && open) Refresh();
        }

        /// <summary>위성 시점에서 화면 점이 어느 지표 점인가 (위성 아래 반경 안인지 포함). 뷰포트 밖이면 지표가 아님으로 본다.</summary>
        public SatellitePick PickFromSatellite(Vector2 screen, out Vector3 local, out double distance)
        {
            local = Vector3.up; distance = double.NaN;
            if (!SatelliteMode || !ViewportPoint(screen, out Vector2 viewport)) return SatellitePick.NotSurface;
            return satellite.Pick(viewport, out local, out distance);
        }

        /// <summary>지구본의 보는 방향을 천체의 한 점(로컬 방향)이 정면에 오게 돌린다 (좌표 입력 · 위성 선택 뒤에 목표를 곧바로 보여 준다). 위성 시점이거나 닫혀 있으면 아무 일도 없다.</summary>
        public void CenterOn(CelestialBody body, Vector3 local)
        {
            if (!IsAlive || SatelliteMode || body == null || !(local.sqrMagnitude > 1e-12f)) return;
            Transform visual = BodyVisual(body); if (visual == null) return;
            Vector3 toward = visual.rotation * local.normalized;
            Vector3 point = visual.position + toward * (float)(body.Radius / gm.Planet.Radius);
            if (point.sqrMagnitude < 1e-8f) return;
            viewDirection = Quaternion.Inverse(cameraFrameRotation) * point.normalized;
            pan = Vector2.zero;
            if (open) Refresh();
        }

        void HideGlobePins()
        {
            ShowPin(player, false);
            ShowPin(targetPin, false);
            for (int i = 0; i < users.Count; i++) ShowPin(users[i], false);
            for (int i = 0; i < buildings.Count; i++) ShowPin(buildings[i], false);
            for (int i = 0; i < nests.Count; i++) if (nests[i].Icon != null && nests[i].Icon.gameObject.activeSelf) nests[i].Icon.gameObject.SetActive(false);
            for (int i = 0; i < meteorPins.Count; i++) meteorPins[i].Icon.gameObject.SetActive(false);
            for (int i = 0; i < bodies.Count; i++) if (bodies[i].Badge != null) bodies[i].Badge.Icon.gameObject.SetActive(false);
        }

        public void SetOpen(bool value)
        {
            if (disposed) return;
            if (!value) ExitSatellite();
            open = value;
            if (veil != null) veil.gameObject.SetActive(value);
            if (Camera != null) Camera.enabled = value && IsAlive;
            if (value && IsAlive) MaskMainCamera(); else RestoreMainCamera();
            if (world != null) world.SetActive(value);
        }
        public void Refresh()
        {
            if (!open || !IsAlive || gm.Planet == null) return;
            strikePanel.Refresh(owner); Layout(); MaskMainCamera();
            bool alarm=NukeEffects.Instance!=null&&NukeEffects.Instance.WarningActive;
            bool noticeShown=notice!=null&&Time.unscaledTime<noticeUntil;
            if(!noticeShown) notice=null;
            bool choosing = owner.StrikeMode != MapStrikeMode.Off;
            bool inSatellite = SatelliteMode;
            if(alarm!=warning||choosing!=targeting||inSatellite!=satelliteApplied||noticeShown!=noticeApplied||noticeShown&&hint.text!=notice)
            {
                warning=alarm; targeting=choosing; satelliteApplied=inSatellite; noticeApplied=noticeShown;
                zoomLabel.enabled = !inSatellite;
                hint.text=noticeShown?notice:inSatellite?(alarm?WarningSatelliteHelp:SatelliteHelp):choosing?(alarm?WarningStrikeHelp:StrikeHelp):(alarm?WarningHelp:Help);
                hint.color=noticeShown?UiKit.Accent:alarm?UiKit.Warn:UiKit.TextMain; HeaderWriteCount++;
            }
            if (inSatellite)
            {
                // 위성 시점: 지구본 모형 · 핀 갱신은 건너뛴다 (지구본 카메라는 쉰다). 위성 카메라 · 반경 고리 · 목표 마커만 갱신한다.
                HideGlobePins();
                satellite.Refresh(owner);
                return;
            }
            bool hasObserver = gm.TryGetMapObserver(out MapObserver observer);
            UpdateCameraFrame(observer.FrameBody != null ? observer.FrameBody : gm.Planet);
            DVec3 origin = gm.Planet.CenterExact; double unit = gm.Planet.Radius;
            radius = 1;
            var all = CelestialBody.All;
            for (int i = 0; i < all.Count; i++)
            {
                CelestialBody body = all[i]; if (body == null || !body.isActiveAndEnabled) continue;
                BodyRow row = null;
                for (int j = 0; j < bodies.Count; j++) if (bodies[j].Body == body) { row = bodies[j]; break; }
                if (row == null)
                {
                    row = new BodyRow { Body = body, Visual = Model(body.BodyName, body is Planet ? planetMaterial : asteroidMaterial) };
                    if (body is Asteroid)
                    {
                        row.Badge = CreatePin(body.BodyName + " icon", UiKit.Warn, false);
                        row.Badge.Label.text = body.BodyName;
                    }
                    if (body is Asteroid asteroid && asteroid.Orbit != null)
                    {
                        var line = new GameObject("Orbit", typeof(LineRenderer)); line.layer = layer; line.transform.SetParent(world.transform, false);
                        row.Orbit = line.GetComponent<LineRenderer>(); row.Orbit.sharedMaterial = asteroidMaterial;
                        row.Orbit.useWorldSpace = false; row.Orbit.loop = true; row.Orbit.shadowCastingMode = ShadowCastingMode.Off;
                        row.Points = new Vector3[Mathf.Max(3, cfg.orbitSegments)]; row.Orbit.positionCount = row.Points.Length;
                    }
                    bodies.Add(row);
                }
                row.Visual.gameObject.SetActive(true);
                row.Visual.position = MapMath.ToMap(body.CenterExact, origin, Quaternion.identity, unit);
                row.Visual.rotation = body.transform.rotation; row.Visual.localScale = Vector3.one * (float)(2 * body.Radius / unit);
                radius = Mathf.Max(radius, row.Visual.position.magnitude + body.Radius / (float)unit);
                if (row.Orbit != null && body is Asteroid a)
                {
                    for (int j = 0; j < row.Points.Length; j++) row.Points[j] = MapMath.ToMap(a.ExactCenterAt(gm.PlayTime + a.Orbit.periodSeconds * (double)j / row.Points.Length), origin, Quaternion.identity, unit);
                    row.Orbit.enabled = true; row.Orbit.SetPositions(row.Points);
                }
            }
            for (int i = 0; i < bodies.Count; i++) if (bodies[i].Body == null || !bodies[i].Body.isActiveAndEnabled)
            { if (bodies[i].Visual != null) bodies[i].Visual.gameObject.SetActive(false); if (bodies[i].Orbit != null) bodies[i].Orbit.enabled = false; if(bodies[i].Badge!=null) bodies[i].Badge.Icon.gameObject.SetActive(false); }
            if (hasObserver)
            {
                Vector3 observerPoint=MapMath.ToMap(observer.Position,origin,Quaternion.identity,unit);
                radius=Mathf.Max(radius,observerPoint.magnitude);
                if (!cameraOriented)
                {
                    Vector3 direction = (observer.Position - origin).ToVector3();
                    Quaternion toFrame = Quaternion.Inverse(cameraFrameRotation);
                    if (direction.sqrMagnitude > 0) viewDirection = toFrame * direction.normalized;
                    viewUp = toFrame * gm.Planet.Axis; cameraOriented = true;
                }
                PlaceCamera();
                player.Anchor.position = observerPoint;
                ShowPin(player, true);
                bool playerFront = Visible(observer.FrameBody, observerPoint);
                if (playerFront != player.Front)
                {
                    player.Front = playerFront;
                    Color color = playerFront ? UiKit.Good : RearMarkerColor;
                    player.Glyph.color = player.Label.color = color;
                    for (int i = 0; i < playerFacingGraphics.Length; i++) playerFacingGraphics[i].color = color;
                    player.Label.text = playerFront ? player.Prefix : player.Prefix + RearMarkerSuffix;
                }
                Vector3 facing=Camera.WorldToViewportPoint(player.Anchor.position+observer.Forward)-Camera.WorldToViewportPoint(player.Anchor.position);
                if(facing.x*facing.x+facing.y*facing.y>.000001f) PlayerFacing.localRotation=Quaternion.Euler(0,0,Mathf.Atan2(facing.y,facing.x)*Mathf.Rad2Deg-90);
                RefreshPins(observer, origin, unit);
                RefreshMeteorWarnings(observer, origin, unit);
            }
            else
            {
                PlaceCamera();
                ShowPin(player, false);
                meteorWarnings.Clear();
                for (int i = 0; i < meteorPins.Count; i++) ShowPin(meteorPins[i], false);
            }
            bool selected = owner.StrikeBody != null, nearSide = false;
            if (selected)
            {
                targetPin.Anchor.position = MapMath.ToMap(MapMath.SurfacePoint(owner.StrikeBody.CenterExact,
                    owner.StrikeBody.transform.rotation, owner.StrikeBody.Radius, owner.StrikeDirection), origin, Quaternion.identity, unit);
                nearSide = Visible(owner.StrikeBody, targetPin.Anchor.position);
            }
            ShowPin(targetPin, selected);   // 뒷면이어도 보인다(옅게): 모든 각도에서 목표가 어디인지 알 수 있다
            if (selected) ApplyTargetFacing(nearSide);
            for (int i = 0; i < bodies.Count; i++)
            {
                BodyRow row = bodies[i];
                if (row.Badge == null || row.Body == null || !row.Body.isActiveAndEnabled) continue;
                row.Badge.Anchor.position = row.Visual.position;
                ShowPin(row.Badge, true);
            }
            if (lastExpanded || meteorWarnings.Count > 0) ArrangePins();
            for (int i = 0; i < meteorWarnings.Count; i++)
                if (meteorPins[i].Icon.gameObject.activeSelf && gm.State == GameState.Playing) meteorWarnings[i].AnnounceRadarWarning();
            RaiseTargetPin();
            radiation.Refresh(gm, this, gm.MapMarkers.Entries.Count);
        }
        void UpdateCameraFrame(CelestialBody body)
        {
            Quaternion rotation = body.transform.rotation;
            if (body != cameraFrameBody)
            {
                // 기준 천체를 바꿀 때 화면의 기존 방향을 새 천체 기준으로 옮긴다.
                Quaternion toNewFrame = Quaternion.Inverse(rotation) * cameraFrameRotation;
                viewDirection = toNewFrame * viewDirection;
                viewUp = toNewFrame * viewUp;
                cameraFrameBody = body;
            }
            cameraFrameRotation = rotation;
        }
        void PlaceCamera()
        {
            Vector3 up = Vector3.ProjectOnPlane(viewUp, viewDirection);
            if (up.sqrMagnitude < .000001f) up = OrbitMath.ReferenceDirection(viewDirection).ToVector3();
            zoom = Mathf.Max(zoom, MinimumZoom());
            if (lastLabelZoom != zoom)
            {
                zoomLabel.text = "확대 " + (defaultZoom / zoom).ToString("F2", CultureInfo.InvariantCulture) + "×";
                lastLabelZoom = zoom;
            }
            Camera.orthographicSize = radius * zoom;
            Quaternion rotation = cameraFrameRotation * Quaternion.LookRotation(-viewDirection, up);
            Vector3 outward = cameraFrameRotation * viewDirection;
            Camera.transform.SetPositionAndRotation(outward * (radius * 2 + 1) + rotation * new Vector3(pan.x, pan.y), rotation);
            Camera.nearClipPlane = .001f; Camera.farClipPlane = radius * 4 + 2;
            float width = Camera.orthographicSize * 2 / Mathf.Max(1, cfg.renderTextureSize) * cfg.orbitLinePixels;
            for (int i = 0; i < bodies.Count; i++) if (bodies[i].Orbit != null) bodies[i].Orbit.widthMultiplier = width;
        }
        float MinimumZoom() => cfg.minZoom > 0f ? cfg.minZoom
            : Mathf.Max(1f, cfg.closestGlobeWidth) / (2f * gm.Planet.Radius * radius * Camera.aspect);

        void ArrangePins()
        {
            occupiedPins.Clear();
            PlacePin(targetPin);
            for (int i = 0; i < meteorWarnings.Count; i++) PlacePin(meteorPins[i]);
            PlacePin(player);
            for (int i = 0; i < buildings.Count; i++)
                if (buildings[i].Building.Kind == BuildingKind.Headquarters) PlacePin(buildings[i]);
            for (int i = 0; i < users.Count; i++) PlacePin(users[i]);
            for (int i = 0; i < nests.Count; i++) PlacePin(nests[i]);
            for (int i = 0; i < bodies.Count; i++)
                if (bodies[i].Badge != null) PlacePin(bodies[i].Badge);
            for (int i = 0; i < buildings.Count; i++)
                if (buildings[i].Building.Kind != BuildingKind.Headquarters) PlacePin(buildings[i]);
        }

        void PlacePin(Pin pin)
        {
            if (!pin.Icon.gameObject.activeSelf) return;
            Vector2 viewportSize = ViewportRect.rect.size;
            Rect bounds = new Rect(-viewportSize / 2f, viewportSize);
            Vector2 projected = pin.Icon.anchoredPosition;
            Vector2 size = pin.Icon.rect.size;
            float padding = pin == player ? Mathf.Max(PlayerFacing.rect.width, PlayerFacing.rect.height) * .71f - size.x / 2f : 2f;
            float labelWidth = pin.Label.preferredWidth + 4f;
            float height = Mathf.Max(size.y, pin.Label.rectTransform.rect.height) + 2f * padding;
            for (int offset = 0; offset < 9; offset++)
            {
                int row = (offset + 1) / 2 * (offset % 2 == 0 ? -1 : 1);
                Vector2 center = projected + Vector2.up * (row * (height + 3f));
                float left = center.x - size.x / 2f - padding;
                float bottom = center.y + size.y / 2f + padding - height;
                bool labelLeft = left + size.x + 2f * padding + labelWidth > bounds.xMax;
                Rect area = new Rect(left - (labelLeft ? labelWidth : 0f), bottom, size.x + 2f * padding + labelWidth, height);
                if (!bounds.Contains(area.min) || area.xMax > bounds.xMax || area.yMax > bounds.yMax) continue;
                bool overlaps = false;
                for (int i = 0; i < occupiedPins.Count && !overlaps; i++) overlaps = occupiedPins[i].Overlaps(area);
                if (overlaps) continue;
                pin.Icon.anchoredPosition = center;
                pin.Label.rectTransform.anchoredPosition = new Vector2(labelLeft ? -labelWidth - padding : size.x + padding, 0f);
                occupiedPins.Add(area);
                return;
            }
            pin.Icon.gameObject.SetActive(false);
        }
        void RefreshPins(MapObserver observer, DVec3 origin, double unit)
        {
            for (int i = 0; i < users.Count; i++) users[i].Seen = false;
            var entries = gm.MapMarkers.Entries;
            for (int i = 0; i < entries.Count; i++)
            {
                MapMarker entry = entries[i]; if (entry.Body == null || !entry.Body.isActiveAndEnabled) continue;
                Pin pin = null; for (int j = 0; j < users.Count; j++) if (users[j].Id == entry.Id) { pin = users[j]; break; }
                if (pin == null)
                {
                    for(int j=0;j<users.Count;j++)
                    {
                        bool exists=false;
                        for(int k=0;k<entries.Count;k++) if(entries[k].Id==users[j].Id) { exists=true; break; }
                        if(!exists) { pin=users[j]; break; }
                    }
                    if(pin==null) { pin=CreatePin("User marker",UiKit.Accent,true); users.Add(pin); }
                    pin.Id=entry.Id; pin.Prefix="#"+entry.Id+" "; pin.LastDistance=int.MinValue;
                }
                pin.Seen = true;
                pin.Anchor.position = MapMath.ToMap(MapMath.SurfacePoint(entry.Body.CenterExact, entry.Body.transform.rotation, entry.Body.Radius, entry.LocalDirection), origin, Quaternion.identity, unit);
                Distance(pin, MapController.DistanceTo(observer, entry.Body, entry.LocalDirection));
                ShowPin(pin, Visible(entry.Body, pin.Anchor.position));
                pin.ListLabel.gameObject.SetActive(true); pin.ListLabel.rectTransform.anchoredPosition = new Vector2(0, -i * cfg.padding * 2);
            }
            RefreshNests(observer, origin, unit);
            for (int i = 0; i < users.Count; i++) if (!users[i].Seen) { ShowPin(users[i], false); users[i].ListLabel.gameObject.SetActive(false); }
            for (int i = 0; i < buildings.Count; i++) buildings[i].Seen = false;
            for (int i = 0; i < Building.All.Count; i++)
            {
                Building b = Building.All[i]; if (b == null || !b.isActiveAndEnabled || b.Body == null) continue;
                Pin pin = null; for (int j = 0; j < buildings.Count; j++) if (buildings[j].Building == b) { pin = buildings[j]; break; }
                if (pin == null) { pin = CreatePin(b.Kind == BuildingKind.Headquarters ? "HQ" : "Building", b.Kind == BuildingKind.Headquarters ? UiKit.Good : UiKit.Dim, false); pin.Building = b; pin.Prefix = b.Kind == BuildingKind.Headquarters ? "HQ " : "건물 "; buildings.Add(pin); }
                pin.Seen = true; pin.Anchor.position = MapMath.ToMap(DVec3.From(b.transform.position), origin, Quaternion.identity, unit);
                Vector3 local = b.Body.transform.InverseTransformDirection(b.transform.position - b.Body.Center);
                Distance(pin, MapController.DistanceTo(observer, b.Body, local)); ShowPin(pin, Visible(b.Body, pin.Anchor.position));
            }
            for (int i = buildings.Count - 1; i >= 0; i--) if (!buildings[i].Seen)
            {
                Pin stale=buildings[i]; ShowPin(stale,false);
                if(stale.Anchor!=null) Object.Destroy(stale.Anchor.gameObject);
                if(stale.Icon!=null) Object.Destroy(stale.Icon.gameObject);
                buildings.RemoveAt(i);
            }
        }
        bool Visible(CelestialBody body, Vector3 point)
        {
            Transform model = BodyVisual(body); return model != null && Vector3.Dot(-Camera.transform.forward, point - model.position) >= 0;
        }
        void RefreshMeteorWarnings(MapObserver observer, DVec3 origin, double unit)
        {
            if (gm.Detection != null) gm.Detection.CopyRadarWarnings(meteorWarnings); else meteorWarnings.Clear();
            for (int i = 0; i < meteorWarnings.Count; i++)
            {
                if (i == meteorPins.Count)
                {
                    Pin created = CreatePin("Meteor warning", HudView.MeteorWarningColor, false);
                    created.Glyph.color = Color.clear;
                    RectTransform diamond = UiKit.Panel(created.Icon, "Diamond", Vector2.one * .5f, Vector2.one * .5f,
                        Vector2.zero, Vector2.one * (cfg.mapIconSize * .7071f), HudView.MeteorWarningColor);
                    diamond.localRotation = Quaternion.Euler(0f, 0f, 45f);
                    created.Glyph = diamond.GetComponent<UnityEngine.UI.Image>();
                    meteorPins.Add(created);
                }
                Meteor meteor = meteorWarnings[i];
                Pin pin = meteorPins[i];
                pin.Anchor.position = MapMath.ToMap(MapMath.SurfacePoint(gm.Planet.CenterExact, gm.Planet.transform.rotation,
                    gm.Planet.Radius, meteor.ImpactLocalDirection), origin, Quaternion.identity, unit);
                int meters = HudView.MeteorWarningDistance(meteor, observer.Position);
                int seconds = HudView.MeteorWarningSeconds(meteor);
                bool front = Visible(gm.Planet, pin.Anchor.position);
                if (front != pin.Front)
                {
                    Color color = front ? HudView.MeteorWarningColor : RearMarkerColor;
                    pin.Glyph.color = pin.Label.color = color;
                }
                if (meters != pin.LastDistance || seconds != pin.LastSeconds || front != pin.Front)
                {
                    pin.Front = front;
                    pin.LastDistance = meters;
                    pin.LastSeconds = seconds;
                    string label = HudView.MeteorWarningLabel(meters, seconds);
                    pin.Label.text = front ? label : label + RearMarkerSuffix;
                }
                ShowPin(pin, true);
            }
            for (int i = meteorWarnings.Count; i < meteorPins.Count; i++) ShowPin(meteorPins[i], false);
        }

        void RefreshNests(MapObserver observer, DVec3 origin, double unit)
        {
            int count = 0;
            var found = Nest.Discovered;
            for (int i = 0; i < found.Count; i++)
            {
                Nest nest = found[i];
                if (nest.Body != gm.Planet) continue;
                if (count == nests.Count)
                {
                    Pin created = CreatePin("Discovered nest", UiKit.Warn, false);
                    created.Prefix = "둥지 ";
                    nests.Add(created);
                }
                Pin pin = nests[count++];
                pin.Nest = nest;
                pin.Anchor.position = MapMath.ToMap(MapMath.SurfacePoint(nest.Body.CenterExact,
                    nest.Body.transform.rotation, nest.Body.Radius, nest.LocalDirection), origin, Quaternion.identity, unit);
                Distance(pin, MapController.DistanceTo(observer, nest.Body, nest.LocalDirection));
                ShowPin(pin, Visible(nest.Body, pin.Anchor.position));
            }
            for (int i = count; i < nests.Count; i++)
            {
                nests[i].Nest = null;
                if (nests[i].Icon.gameObject.activeSelf) nests[i].Icon.gameObject.SetActive(false);
            }
        }
        void Distance(Pin pin, double distance)
        {
            int value = !CompassMath.Finite(distance) || distance <= 0 ? 0 : distance >= int.MaxValue ? int.MaxValue : (int)Math.Round(distance);
            if (pin.LastDistance == value) return;
            pin.LastDistance = value; string text = pin.Prefix + value + " m";
            if (pin.Label != null) pin.Label.text = text; if (pin.ListLabel != null) pin.ListLabel.text = text; DistanceWriteCount++;
        }
        void ShowPin(Pin pin, bool visible)
        {
            if (pin.Icon == null || pin.Anchor == null) return;
            Vector3 viewport = Camera.WorldToViewportPoint(pin.Anchor.position);
            visible &= viewport.z > 0 && viewport.x >= 0 && viewport.x <= 1 && viewport.y >= 0 && viewport.y <= 1;
            pin.Icon.gameObject.SetActive(visible);
            pin.Icon.anchoredPosition = new Vector2((viewport.x - .5f) * ViewportRect.rect.width, (viewport.y - .5f) * ViewportRect.rect.height);
            pin.Label.rectTransform.anchoredPosition = new Vector2(pin.Icon.rect.width, 0f);
        }
        /// <summary>안내 줄(맨 위 도움말 자리)에 seconds 초 동안 문구를 보인다 (7차 5단계). 핵 경보 문구보다 우선하고, 끝나면 원래 줄로 돌아간다</summary>
        public void ShowNotice(string text, float seconds)
        {
            notice=text; noticeUntil=Time.unscaledTime+Mathf.Max(0f,seconds);
        }
        public string NoticeContent => notice!=null&&Time.unscaledTime<noticeUntil ? notice : null;
        /// <summary>지도 위 글자의 검은 외곽선 (7차 5단계, 6차 검사 M7): 연한 청회색 배경 위의 청록 · 주황 글자가 읽히게 한다</summary>
        static Text Outlined(Text text)
        {
            var outline=text.gameObject.AddComponent<Outline>();
            outline.effectColor=new Color(0f,0f,0f,.9f); outline.effectDistance=new Vector2(1f,-1f); outline.useGraphicAlpha=false;
            return text;
        }
        public void Rotate(Vector2 delta)
        {
            if (!IsAlive) return;
            if (SatelliteMode) { satellite.PanBy(delta); Refresh(); return; }   // 위성 시점: 끌기 = 보는 점 옮기기
            // 9차 3단계: 기본은 '잡고 끄는' 느낌 - 끄는 쪽으로 지구 표면이 따라온다(오른쪽으로 끌면 표면이 오른쪽, 위로 끌면 위). 예전 방향(카메라가 커서를 따라 도는 쪽)은 F10 '지도 회전 반전'이다.
            float direction = gm.Settings != null && gm.Settings.Preferences != null && gm.Settings.Preferences.MapRotationInverted ? -1f : 1f;
            // 화면에 보이는 범위가 좁아진 만큼 회전 각도를 줄여 같은 드래그의 화면 이동량을 맞춘다.
            float degreesPerPixel = cfg.dragDegreesPerPixel * Mathf.Min(1f, zoom / defaultZoom);
            Quaternion toFrame = Quaternion.Inverse(cameraFrameRotation);
            Vector3 up = toFrame * Camera.transform.up;
            Quaternion yaw = Quaternion.AngleAxis(direction * delta.x * degreesPerPixel, up);
            Quaternion pitch = Quaternion.AngleAxis(-direction * delta.y * degreesPerPixel, toFrame * Camera.transform.right);
            viewDirection = (pitch * yaw * viewDirection).normalized; viewUp = (pitch * yaw * up).normalized; Refresh();
        }
        public void Zoom(float wheel, Vector2? screen = null)
        {
            if (SatelliteMode) { satellite.ZoomBy(wheel); Refresh(); return; }   // 위성 시점: 휠 = 시야각(확대)
            float previous = zoom;
            zoom = Mathf.Clamp(zoom * Mathf.Exp(-wheel * cfg.zoomStep), MinimumZoom(), Mathf.Max(MinimumZoom(), cfg.maxZoom));
            if (screen.HasValue && ViewportPoint(screen.Value, out Vector2 uv))
                pan += Vector2.Scale(uv - Vector2.one * .5f, new Vector2(Camera.aspect, 1f)) * (2f * radius * (previous - zoom));
            Refresh();
        }
        bool ViewportPoint(Vector2 screen, out Vector2 viewport)
        {
            viewport = default;
            if (!IsAlive) return false;
            Vector2 local;
            Canvas root = Canvas.rootCanvas;
            if (root.renderMode == RenderMode.WorldSpace)
            {
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(ViewportRect, screen, root.worldCamera, out local)) return false;
            }
            else
            {
                // The HUD plane is only 1m from a camera 6000m from world origin. Converting
                // screen -> world -> UI local in floats loses enough pixels to move a map strike.
                // Keep the screen-space canvas conversion entirely in pixels and canvas units.
                Rect pixels = root.pixelRect;
                if (!(pixels.width > 0 && pixels.height > 0)) return false;
                var rootRect = (RectTransform)root.transform;
                Vector2 uv = new Vector2((screen.x - pixels.xMin)/pixels.width, (screen.y - pixels.yMin)/pixels.height);
                Vector2 canvasPoint = rootRect.rect.min + Vector2.Scale(rootRect.rect.size, uv);
                Matrix4x4 toRoot = Matrix4x4.identity;
                for (Transform t = ViewportRect; t != rootRect; t = t.parent)
                    toRoot = Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale) * toRoot;
                local = toRoot.inverse.MultiplyPoint3x4(canvasPoint);
            }
            Rect rect = ViewportRect.rect; viewport = new Vector2((local.x - rect.xMin) / rect.width, (local.y - rect.yMin) / rect.height);
            return viewport.x >= 0 && viewport.x <= 1 && viewport.y >= 0 && viewport.y <= 1;
        }
        public bool TryPick(Vector2 screen, out CelestialBody body, out Vector3 local)
        {
            body = null; local = default; if (!open || !ViewportPoint(screen, out Vector2 viewport)) return false;
            Ray ray = Camera.ViewportPointToRay(viewport); float closest = float.PositiveInfinity;
            for (int i = 0; i < bodies.Count; i++)
            {
                BodyRow row = bodies[i]; if (row.Body == null || !row.Body.isActiveAndEnabled || row.Visual == null) continue;
                if (MapMath.TryPickSurface(ray, row.Visual.position, row.Body.Radius / gm.Planet.Radius, row.Visual.rotation, out float distance, out Vector3 direction) && distance < closest)
                { closest = distance; body = row.Body; local = direction; }
            }
            return body != null;
        }
        public bool DeleteNearest(Vector2 screen)
        {
            if (!open || !ViewportPoint(screen, out Vector2 viewport)) return false;
            Vector2 point = Vector2.Scale(viewport - Vector2.one * .5f, ViewportRect.rect.size);
            float best = cfg.markerPickPixels * cfg.markerPickPixels; int id = 0;
            for (int i = 0; i < users.Count; i++)
            {
                Pin pin = users[i]; if (!pin.Seen || pin.Icon == null || !pin.Icon.gameObject.activeSelf) continue;
                float distance = (pin.Icon.anchoredPosition - point).sqrMagnitude;
                if (distance <= best) { best = distance; id = pin.Id; }
            }
            return id != 0 && gm.MapMarkers.Remove(id);
        }
        public void Dispose()
        {
            if (disposed) return; disposed = true; RestoreMainCamera();
            if (satellite != null) { satellite.Dispose(); satellite = null; }
            if (world != null) world.SetActive(false);
            if (Camera != null) { Camera.enabled = false; Camera.targetTexture = null; }
            if (image != null) image.texture = null;
            if (RenderTexture.active == Texture) RenderTexture.active = null;
            if (Texture != null) { Texture.Release(); Object.Destroy(Texture); }
            if (veil != null) Object.Destroy(veil.gameObject); if (world != null) Object.Destroy(world);
            if (sphere != null) Object.Destroy(sphere);
            if (planetMaterial != null) Object.Destroy(planetMaterial); if (asteroidMaterial != null) Object.Destroy(asteroidMaterial);
            if (radiationMaterial != null) Object.Destroy(radiationMaterial);
        }
    }
}
