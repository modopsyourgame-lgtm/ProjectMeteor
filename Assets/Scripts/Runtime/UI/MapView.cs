using System;
using System.Collections.Generic;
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
        sealed class BodyRow { public CelestialBody Body; public Transform Visual; public LineRenderer Orbit; public Vector3[] Points; public RectTransform Badge; }
        sealed class Pin
        {
            public int Id; public Building Building; public Nest Nest; public Transform Anchor; public RectTransform Icon; public Text Label, ListLabel;
            public string Prefix; public int LastDistance = int.MinValue; public bool Seen;
        }
        readonly GameManager gm;
        readonly MapController owner;
        readonly MapConfig cfg;
        readonly List<BodyRow> bodies = new List<BodyRow>();
        readonly List<Pin> users = new List<Pin>(), buildings = new List<Pin>();
        readonly List<Pin> nests = new List<Pin>();
        readonly RectTransform veil, listContent;
        readonly RawImage image;
        readonly Text hint;
        readonly GameObject world;
        readonly Mesh sphere;
        readonly Material planetMaterial, asteroidMaterial;
        readonly Material modelSource;   // 카탈로그가 직렬화로 든 지도 모형 재질 (PrefabCatalog.mapMaterial). 공유 에셋이므로 파괴하지 않는다
        readonly Pin player;
        readonly MapStrikePanel strikePanel;
        readonly MapRadiationLayer radiation;
        readonly Pin targetPin;
        readonly Material radiationMaterial;
        Camera maskedCamera;
        bool originalMapBit, open, disposed, cameraOriented, warning;
        Vector3 viewDirection = Vector3.back, viewUp = Vector3.up;
        float zoom, radius = 1f;
        readonly int layer, layerBit;
        Vector2 lastCanvasSize;
        float lastStrikeHeight;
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
                zoom = Mathf.Clamp(cfg.initialZoom, Mathf.Max(.001f, cfg.minZoom), Mathf.Max(.001f, cfg.maxZoom));
                if (canvas.GetComponent<GraphicRaycaster>() == null) canvas.gameObject.AddComponent<GraphicRaycaster>();
                veil = UiKit.Panel(canvas.transform, "MapVeil", Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, UiKit.PanelColor);
                veil.anchorMax = Vector2.one; veil.offsetMin = veil.offsetMax = Vector2.zero;
                veil.GetComponent<Image>().raycastTarget = true;
                Rect = UiKit.Panel(veil, "Map", new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero,
                    new Vector2(cfg.panelWidth, cfg.panelHeight), new Color(UiKit.PanelColor.r, UiKit.PanelColor.g, UiKit.PanelColor.b, 1));
                Rect.GetComponent<Image>().raycastTarget = true;
                hint=UiKit.Label(Rect, "MapHint", cfg.compassFontSize, TextAnchor.MiddleLeft, UiKit.TextMain, cfg.padding, 0,
                    cfg.panelWidth - cfg.padding * 2, cfg.padding * 2); hint.text=Help;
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
                planetMaterial = Material(UiKit.Dim); asteroidMaterial = Material(UiKit.Warn);
                radiationMaterial = Material(cfg.radiationColor);
                radiation = new MapRadiationLayer(cfg, world.transform, listContent, radiationMaterial);
                var cameraObject = new GameObject("Map camera", typeof(Camera)); cameraObject.layer = layer; cameraObject.transform.SetParent(world.transform, false);
                Camera = cameraObject.GetComponent<Camera>(); Camera.orthographic = true; Camera.cullingMask = layerBit;
                Camera.clearFlags = CameraClearFlags.SolidColor; Camera.backgroundColor = new Color(UiKit.PanelColor.r, UiKit.PanelColor.g, UiKit.PanelColor.b, 1);
                int size = Mathf.Max(1, cfg.renderTextureSize);
                Texture = new RenderTexture(size, size, 24) { name = "Map render target" }; Texture.Create();
                Camera.targetTexture = Texture; Camera.enabled = false; image.texture = Texture;
                targetPin = CreatePin("Nuclear target", UiKit.Warn, false); targetPin.Label.text = "핵 목표";
                ShowPin(targetPin, false);
                player = CreatePin("Player", UiKit.Good, false); player.Prefix = "현재 위치";
                PlayerFacing = UiKit.Rect(player.Icon,"Facing",new Vector2(.5f,.5f),new Vector2(.5f,.5f),Vector2.zero,Vector2.one*cfg.iconSize*2);
                UiKit.Panel(PlayerFacing,"Stem",new Vector2(.5f,.5f),new Vector2(.5f,0),Vector2.zero,new Vector2(cfg.iconSize/6,cfg.iconSize*2),UiKit.Good);
                RectTransform headLeft=UiKit.Panel(PlayerFacing,"HeadLeft",new Vector2(.5f,.5f),new Vector2(.5f,1),new Vector2(0,cfg.iconSize*2),new Vector2(cfg.iconSize/6,cfg.iconSize),UiKit.Good);
                RectTransform headRight=UiKit.Panel(PlayerFacing,"HeadRight",new Vector2(.5f,.5f),new Vector2(.5f,1),new Vector2(0,cfg.iconSize*2),new Vector2(cfg.iconSize/6,cfg.iconSize),UiKit.Good);
                headLeft.localRotation=Quaternion.Euler(0,0,-45); headRight.localRotation=Quaternion.Euler(0,0,45);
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
                Vector2.one * cfg.iconSize, color);
            var label = Outlined(UiKit.Label(icon, "Distance", cfg.compassMarkerFontSize, TextAnchor.MiddleLeft, color,
                cfg.iconSize, 0, cfg.listWidth, cfg.mapLabelHeight));
            var pin = new Pin { Anchor = anchor.transform, Icon = icon, Label = label };
            if (listed) pin.ListLabel = UiKit.Label(listContent, name, cfg.compassMarkerFontSize, TextAnchor.MiddleLeft, color,
                0, 0, cfg.listWidth, cfg.padding * 2);
            return pin;
        }
        void Layout()
        {
            if (!IsAlive) return;
            Vector2 canvasSize = ((RectTransform)Canvas.transform).rect.size;
            if (canvasSize == lastCanvasSize && strikePanel.Height == lastStrikeHeight) return;
            lastCanvasSize = canvasSize; lastStrikeHeight = strikePanel.Height;
            Vector2 size = new Vector2(Mathf.Min(cfg.panelWidth, Mathf.Max(1, canvasSize.x - cfg.padding * 2)),
                Mathf.Min(cfg.panelHeight, Mathf.Max(1, canvasSize.y - cfg.padding * 2)));
            Rect.sizeDelta = size;
            hint.rectTransform.sizeDelta=new Vector2(Mathf.Max(1,size.x-cfg.padding*2),cfg.padding*2);
            float availableWidth = Mathf.Max(1, size.x - cfg.listWidth - cfg.padding * 3);
            float side = Mathf.Max(1, Mathf.Min(availableWidth, size.y - cfg.padding * 4));
            image.rectTransform.anchoredPosition = new Vector2(cfg.padding, -cfg.padding * 3);
            image.rectTransform.sizeDelta = Vector2.one * side;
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
        public void SetOpen(bool value)
        {
            if (disposed) return;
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
            if(alarm!=warning||choosing!=targeting||noticeShown!=noticeApplied||noticeShown&&hint.text!=notice)
            {
                warning=alarm; targeting=choosing; noticeApplied=noticeShown;
                hint.text=noticeShown?notice:choosing?(alarm?WarningStrikeHelp:StrikeHelp):(alarm?WarningHelp:Help);
                hint.color=noticeShown?UiKit.Accent:alarm?UiKit.Warn:UiKit.TextMain; HeaderWriteCount++;
            }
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
                        row.Badge=UiKit.Panel(image.transform,body.BodyName+" icon",new Vector2(.5f,.5f),new Vector2(.5f,.5f),Vector2.zero,Vector2.one*cfg.iconSize,UiKit.Warn);
                        Outlined(UiKit.Label(row.Badge,"Name",cfg.compassMarkerFontSize,TextAnchor.MiddleLeft,UiKit.Warn,cfg.iconSize,0,cfg.listWidth,cfg.mapLabelHeight)).text=body.BodyName;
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
            { if (bodies[i].Visual != null) bodies[i].Visual.gameObject.SetActive(false); if (bodies[i].Orbit != null) bodies[i].Orbit.enabled = false; if(bodies[i].Badge!=null) bodies[i].Badge.gameObject.SetActive(false); }
            if (gm.TryGetMapObserver(out MapObserver observer))
            {
                Vector3 observerPoint=MapMath.ToMap(observer.Position,origin,Quaternion.identity,unit);
                radius=Mathf.Max(radius,observerPoint.magnitude);
                if (!cameraOriented)
                {
                    Vector3 direction = (observer.Position - origin).ToVector3();
                    if (direction.sqrMagnitude > 0) viewDirection = direction.normalized;
                    viewUp = gm.Planet.Axis; cameraOriented = true;
                }
                PlaceCamera();
                player.Anchor.position = observerPoint;
                ShowPin(player, true); player.Label.text = player.Prefix;
                Vector3 facing=Camera.WorldToViewportPoint(player.Anchor.position+observer.Forward)-Camera.WorldToViewportPoint(player.Anchor.position);
                if(facing.x*facing.x+facing.y*facing.y>.000001f) PlayerFacing.localRotation=Quaternion.Euler(0,0,Mathf.Atan2(facing.y,facing.x)*Mathf.Rad2Deg-90);
                RefreshPins(observer, origin, unit);
            }
            else { PlaceCamera(); ShowPin(player, false); }
            bool selected = owner.StrikeBody != null;
            if (selected) targetPin.Anchor.position = MapMath.ToMap(MapMath.SurfacePoint(owner.StrikeBody.CenterExact,
                owner.StrikeBody.transform.rotation, owner.StrikeBody.Radius, owner.StrikeDirection), origin, Quaternion.identity, unit);
            ShowPin(targetPin, selected && Visible(owner.StrikeBody, targetPin.Anchor.position));
            radiation.Refresh(gm, this, gm.MapMarkers.Entries.Count);
            for(int i=0;i<bodies.Count;i++) if(bodies[i].Badge!=null&&bodies[i].Body!=null&&bodies[i].Body.isActiveAndEnabled)
            {
                Vector3 p=Camera.WorldToViewportPoint(bodies[i].Visual.position);
                bodies[i].Badge.gameObject.SetActive(p.z>0&&p.x>=0&&p.x<=1&&p.y>=0&&p.y<=1);
                bodies[i].Badge.anchoredPosition=new Vector2((p.x-.5f)*ViewportRect.rect.width,(p.y-.5f)*ViewportRect.rect.height);
            }
        }
        void PlaceCamera()
        {
            Vector3 up = Vector3.ProjectOnPlane(viewUp, viewDirection);
            if (up.sqrMagnitude < .000001f) up = OrbitMath.ReferenceDirection(viewDirection).ToVector3();
            Camera.orthographicSize = Mathf.Max(.001f, radius * zoom);
            Camera.transform.SetPositionAndRotation(viewDirection * (radius * 2 + 1), Quaternion.LookRotation(-viewDirection, up));
            Camera.nearClipPlane = .001f; Camera.farClipPlane = radius * 4 + 2;
            float width = Camera.orthographicSize * 2 / Mathf.Max(1, cfg.renderTextureSize) * cfg.orbitLinePixels;
            for (int i = 0; i < bodies.Count; i++) if (bodies[i].Orbit != null) bodies[i].Orbit.widthMultiplier = width;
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
            Quaternion yaw = Quaternion.AngleAxis(-delta.x * cfg.dragDegreesPerPixel, Camera.transform.up);
            Quaternion pitch = Quaternion.AngleAxis(delta.y * cfg.dragDegreesPerPixel, Camera.transform.right);
            viewDirection = (pitch * yaw * viewDirection).normalized; viewUp = (pitch * yaw * Camera.transform.up).normalized; Refresh();
        }
        public void Zoom(float wheel)
        {
            zoom = Mathf.Clamp(zoom - wheel * cfg.zoomStep, Mathf.Max(.001f, cfg.minZoom), Mathf.Max(.001f, cfg.maxZoom)); Refresh();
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
            Vector2 point = new Vector2(viewport.x * ViewportRect.rect.width, viewport.y * ViewportRect.rect.height);
            float best = cfg.markerPickPixels * cfg.markerPickPixels; int id = 0;
            for (int i = 0; i < users.Count; i++)
            {
                Pin pin = users[i]; if (!pin.Seen || pin.Icon == null || !pin.Icon.gameObject.activeSelf) continue;
                Vector3 p = Camera.WorldToViewportPoint(pin.Anchor.position);
                float distance = (new Vector2(p.x * ViewportRect.rect.width, p.y * ViewportRect.rect.height) - point).sqrMagnitude;
                if (distance <= best) { best = distance; id = pin.Id; }
            }
            return id != 0 && gm.MapMarkers.Remove(id);
        }
        public void Dispose()
        {
            if (disposed) return; disposed = true; RestoreMainCamera();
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
