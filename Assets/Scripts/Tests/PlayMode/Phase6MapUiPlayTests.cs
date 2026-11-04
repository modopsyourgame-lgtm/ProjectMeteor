using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    // The sceneLoaded callback installs this before Start. Capture the first native main-camera
    // frame with the real Game HUD, before the test coroutine can refresh or rearrange it.
    [DefaultExecutionOrder(130)]
    public sealed class Phase8FirstHealthFrameProbe : MonoBehaviour
    {
        public HudView Hud;
        public Camera Main;
        public RenderTexture Destination;
        public int StartedFrame { get; private set; } = -1;
        public int FirstFrame { get; private set; } = -1;
        public bool ReadyAtStart { get; private set; }

        public static void LogGeometry(string when, HudView hud, Camera cam)
        {
            Canvas canvas = hud.Canvas;
            Text life = canvas.transform.Find("TopCenter/LifeText").GetComponent<Text>();
            var bar = (RectTransform)canvas.transform.Find("TopCenter/LifeBarBg");
            Mesh mesh = life.canvasRenderer.GetMesh();
            string bounds = mesh != null ? mesh.bounds.min.ToString("F3") + ".." + mesh.bounds.max.ToString("F3") + "/v" + mesh.vertexCount : "none";
            Metric.Log($"[P8DIAG] Game {when} frame={Time.frameCount} mode={canvas.renderMode} camera={cam.pixelWidth}x{cam.pixelHeight} rt={(cam.targetTexture != null ? cam.targetTexture.name : "screen")} display={canvas.renderingDisplaySize:F3} canvas={canvas.pixelRect:F3} scale={canvas.scaleFactor:G9} ppu={life.pixelsPerUnit:G9} preferred={life.preferredWidth:G9} textX={life.rectTransform.anchoredPosition.x:G9} textW={life.rectTransform.rect.width:G9} barX={bar.anchoredPosition.x:G9} barW={bar.rect.width:G9} mesh={bounds}");
        }

        void Start()
        {
            StartedFrame = Time.frameCount;
            Text life = Hud.Canvas.transform.Find("TopCenter/LifeText").GetComponent<Text>();
            var bar = (RectTransform)Hud.Canvas.transform.Find("TopCenter/LifeBarBg");
            ReadyAtStart = life.text.Length > 0 && life.preferredWidth > 0 &&
                bar.anchoredPosition.x > life.rectTransform.anchoredPosition.x + life.preferredWidth;
            LogGeometry("Start/preAttach", Hud, Main);
            Hud.AttachToCamera(Main);
            LogGeometry("Start/postAttach", Hud, Main);
            Canvas.preWillRenderCanvases += AfterScaler;
            RenderPipelineManager.endCameraRendering += OnRendered;
        }
        void AfterScaler()
        {
            if (FirstFrame < 0) LogGeometry("preWill/afterScaler", Hud, Main);
        }
        void OnRendered(ScriptableRenderContext context, Camera rendered)
        {
            if (rendered != Main || FirstFrame >= 0) return;
            LogGeometry("endCameraRendering", Hud, Main);
            Graphics.Blit(Main.targetTexture, Destination);
            FirstFrame = Time.frameCount;
        }
        void OnDisable()
        {
            Canvas.preWillRenderCanvases -= AfterScaler;
            RenderPipelineManager.endCameraRendering -= OnRendered;
        }
    }

    // The controller refreshes orbit.enabled at Late25. Apply this test-only visibility control after
    // that refresh and before both native camera rendering and the existing explicit main-camera probe.
    [DefaultExecutionOrder(100)]
    public sealed class MapShowcaseModelControl : MonoBehaviour
    {
        public Renderer[] Models;
        public bool Hidden;
        public Camera ObservedCamera;
        public int NativeRenderCount { get; private set; }
        void OnEnable() => RenderPipelineManager.endCameraRendering += CountRender;
        void OnDisable() => RenderPipelineManager.endCameraRendering -= CountRender;
        void CountRender(ScriptableRenderContext context, Camera rendered) { if(rendered==ObservedCamera) NativeRenderCount++; }
        void LateUpdate()
        {
            if(!Hidden || Models==null) return;
            for(int i=0;i<Models.Length;i++) if(Models[i]!=null) Models[i].enabled=false;
        }
    }

    /// <summary>실제 Canvas/지도 RT/UGUI 포인터와 파괴 순서를 검사한다. 제어된 촬영은 자연 플레이 증거와 구분한다.</summary>
    public sealed class Phase6MapUiPlayTests
    {
        static readonly Vector2Int[] Resolutions = { new Vector2Int(1280,720), new Vector2Int(1920,1080), new Vector2Int(2560,1440),
            new Vector2Int(1024,768), new Vector2Int(2560,1080), new Vector2Int(3440,1440) };
        TestWorld world;
        GatherTestRig gatherRig;
        GameManager gm;
        HudView hud;
        Camera camera;
        FakeInput input;
        RenderTexture automaticTarget, target;
        IndependentShowcaseRenderProbe probe;
        MapShowcaseModelControl modelControl;
        GameObject probeObject, listenerObject, externalEvents;
        float oldScale, oldCapture;
        int oldVsync, oldFps;
        IInputSource oldInput;
        RenderTexture oldActive;
        Mouse ownedMouse;
        Mouse previousNativeMouse;
        InputSettings previousNativeSettings, nativeFixtureSettings;
        [SetUp]
        public void SaveGlobals()
        {
            oldScale = Time.timeScale; oldCapture = Time.captureDeltaTime; oldVsync = QualitySettings.vSyncCount;
            oldFps = Application.targetFrameRate; oldInput = GameInput.Source; oldActive = RenderTexture.active;
            Time.timeScale = 0; Time.captureDeltaTime = 1f / 60; QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            bool found = false;
            foreach (AudioListener listener in Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None)) if (listener.isActiveAndEnabled) found = true;
            if (!found) listenerObject = new GameObject("Map fixture audio listener", typeof(AudioListener));
        }
        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            try
            {
                ReleaseTargets();
                if (probeObject != null) Object.DestroyImmediate(probeObject);
                if (gatherRig != null) { gatherRig.Dispose(); gatherRig = null; world = null; }
                world?.Dispose(); world = null;
                if (externalEvents != null) Object.DestroyImmediate(externalEvents);
                if (listenerObject != null) Object.DestroyImmediate(listenerObject);
                yield return GameSceneDecor.UnloadGameScene();
            }
            finally
            {
                try
                {
                    if (ownedMouse != null && ownedMouse.added) InputSystem.RemoveDevice(ownedMouse);
                    ownedMouse = null;
                    if(previousNativeSettings!=null)
                    {
                        InputSystem.settings=previousNativeSettings;
                        if(nativeFixtureSettings!=null) Object.DestroyImmediate(nativeFixtureSettings);
                        nativeFixtureSettings=null;
                        if(previousNativeMouse!=null&&previousNativeMouse.added) previousNativeMouse.MakeCurrent();
                        Assert.AreSame(previousNativeSettings,InputSystem.settings,"restore the original settings object");
                        Assert.AreSame(previousNativeMouse,Mouse.current,"restore the original current mouse without removing existing devices");
                        previousNativeSettings=null; previousNativeMouse=null;
                    }
                }
                finally
                {
                    RenderTexture.active = oldActive; Time.timeScale = oldScale; Time.captureDeltaTime = oldCapture;
                    QualitySettings.vSyncCount = oldVsync; Application.targetFrameRate = oldFps; GameInput.Source = oldInput;
                }
            }
        }
        IEnumerator Setup(bool bareEvents = false)
        {
            if (bareEvents)
            {
                Assert.IsNull(EventSystem.current, "fixture begins without an unrelated EventSystem");
                externalEvents = new GameObject("External bare EventSystem", typeof(EventSystem));
                Assert.IsNull(externalEvents.GetComponent<BaseInputModule>());
            }
            // 7차 5단계: 사용자 표식 개수 상한(기본 50)이 생겼다. 이 클래스의 밀집 표식 시험은 표식을 100개 이상 일부러 놓고 모두 남는지 보므로 상한을 올린 세계에서 돈다(시험이 보려는 것은 그대로).
            world = TestWorld.Create(c => c.map.maxUserMarkers = 200, withPlayer: true, asteroids: true, withHeadquarters: true);
            gm = world.Gm; gm.Planet.RotationSpeedDeg = 0;
            if (listenerObject != null) listenerObject.transform.SetParent(gm.transform, false);
            input = new FakeInput(); GameInput.Source = input; gm.CursorLockEnabled = false; gm.CursorControl = new FakeCursor();
            camera = world.CreateCamera();
            var go = new GameObject("Map actual HUD fixture"); world.Track(go); hud = go.AddComponent<HudView>();
            yield return null; yield return null;
            Assert.IsNotNull(hud.Compass); Assert.IsNotNull(gm.MapUi.View);
            SetTargets(Mathf.Max(1, Screen.width), Mathf.Max(1, Screen.height));
            gm.MapUi.Open();
            yield return null; yield return null;
            Assert.IsTrue(gm.MapUi.IsOpen); Assert.IsTrue(gm.MapUi.View.Camera.enabled);
            Assert.GreaterOrEqual(gm.MapUi.View.ViewportRect.GetComponent<RawImage>().depth, 0, "native Canvas has actually rendered");
        }
        void SetTargets(int width, int height)
        {
            ReleaseTargets();
            automaticTarget = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            automaticTarget.Create(); target.Create(); camera.targetTexture = automaticTarget; camera.enabled = true; hud.AttachToCamera(camera);
            if (probeObject == null) { probeObject = new GameObject("Map Canvas capture probe"); probe = probeObject.AddComponent<IndependentShowcaseRenderProbe>(); }
            probe.Camera = camera; probe.Destination = target;
        }
        void ReleaseTargets()
        {
            if (probe != null) { probe.Destination = null; probe.Camera = null; }
            if (camera != null) camera.targetTexture = null;
            if (RenderTexture.active == target || RenderTexture.active == automaticTarget) RenderTexture.active = null;
            if (target != null) { target.Release(); Object.DestroyImmediate(target); target = null; }
            if (automaticTarget != null) { automaticTarget.Release(); Object.DestroyImmediate(automaticTarget); automaticTarget = null; }
        }
        static Rect WorldCanvasRectDiagnostic(RectTransform rect, RectTransform canvas)
        {
            var corners = new Vector3[4]; rect.GetWorldCorners(corners);
            Vector2 min = new Vector2(float.PositiveInfinity,float.PositiveInfinity), max = new Vector2(float.NegativeInfinity,float.NegativeInfinity);
            for (int i = 0; i < 4; i++) { Vector3 p = canvas.InverseTransformPoint(corners[i]); Vector2 q = new Vector2(p.x - canvas.rect.xMin, canvas.rect.yMax - p.y); min = Vector2.Min(min,q); max = Vector2.Max(max,q); }
            return Rect.MinMaxRect(min.x,min.y,max.x,max.y);
        }
        // Read the actual RectTransform hierarchy in canvas units. Going through absolute world floats
        // at a planet radius of 6000m loses roughly .3 canvas pixels; this is not a native-pixel oracle.
        static Rect CanvasRect(RectTransform rect,RectTransform canvas)
        {
            Matrix4x4 matrix=Matrix4x4.identity; Transform current=rect;
            while(current!=null&&current!=canvas)
            {
                matrix=Matrix4x4.TRS(current.localPosition,current.localRotation,current.localScale)*matrix;
                current=current.parent;
            }
            var corners=new Vector3[4]; rect.GetLocalCorners(corners);
            Vector2 min=new Vector2(float.PositiveInfinity,float.PositiveInfinity),max=new Vector2(float.NegativeInfinity,float.NegativeInfinity);
            for(int i=0;i<corners.Length;i++)
            {
                Vector3 p=matrix.MultiplyPoint3x4(corners[i]); Vector2 q=new Vector2(p.x-canvas.rect.xMin,canvas.rect.yMax-p.y);
                min=Vector2.Min(min,q); max=Vector2.Max(max,q);
            }
            return Rect.MinMaxRect(min.x,min.y,max.x,max.y);
        }
        static void LogNativeMouse(string phase,InputSystemUIInputModule module,Mouse mouse,Vector2 expected)
        {
            RaycastResult hit=module.GetLastRaycastResult(mouse.deviceId);
            Debug.Log("[P6MAP_MOUSE_DIAG] "+phase+" expected="+expected+" mouseEnabled="+mouse.enabled+" current="+(Mouse.current==mouse)
                +" updated="+mouse.wasUpdatedThisFrame+" pos="+mouse.position.ReadValue()+" left="+mouse.leftButton.isPressed
                +" pointEnabled="+module.point.action.enabled+" point="+module.point.action.ReadValue<Vector2>()+" pointPhase="+module.point.action.phase
                +" pointControl="+module.point.action.activeControl?.path+" clickEnabled="+module.leftClick.action.enabled
                +" click="+module.leftClick.action.ReadValue<float>()+" clickPhase="+module.leftClick.action.phase
                +" update="+InputState.currentUpdateType+" esFocus="+EventSystem.current.isFocused+" appFocus="+Application.isFocused
                +" background="+Application.runInBackground+" updateMode="+InputSystem.settings.updateMode
                +" backgroundPolicy="+InputSystem.settings.backgroundBehavior+" editorPolicy="+InputSystem.settings.editorInputBehaviorInPlayMode
                +" actualCursor="+Cursor.lockState+" lastHit="+(hit.gameObject!=null?hit.gameObject.name:"null")+" lastHitScreen="+hit.screenPosition);
        }
        RectTransform Panel(string name) => (RectTransform)hud.Canvas.transform.Find(name);
        static Vector2 ScreenPoint(RectTransform rect, Canvas canvas, Vector2 local)
            => RectTransformUtility.WorldToScreenPoint(canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera, rect.TransformPoint(local));
        Vector2 ViewCenter => ScreenPoint(gm.MapUi.View.ViewportRect, hud.Canvas, gm.MapUi.View.ViewportRect.rect.center);
        PointerEventData Pointer(Vector2 point, PointerEventData.InputButton button = PointerEventData.InputButton.Left)
            => new PointerEventData(EventSystem.current) { position = point, pressPosition = point, button = button };
        void AssertNativeTop(Vector2 point)
        {
            var hits = new List<RaycastResult>(); EventSystem.current.RaycastAll(Pointer(point), hits);
            Assert.Greater(hits.Count, 0, "actual GraphicRaycaster reaches the map surface");
            Assert.AreSame(gm.MapUi.View.Surface.gameObject, hits[0].gameObject, "map viewport is the native top hit");
        }

        [UnityTest]
        public IEnumerator ActualMapAndCompass_FitSixResolutions_AndModalKeepsOnlyItsDocumentedHudPanels()
        {
            yield return Setup();
            foreach (Vector2Int resolution in Resolutions)
            {
                SetTargets(resolution.x, resolution.y); yield return null; yield return null;
                gm.MapUi.RefreshNow(); hud.RefreshNow(); hud.RefreshMarkersNow();
                RectTransform canvas = (RectTransform)hud.Canvas.transform; Vector2 expected = HudLayout.CanvasSize(resolution.x,resolution.y);
                Assert.AreEqual(expected.x,canvas.rect.width,.6f); Assert.AreEqual(expected.y,canvas.rect.height,.6f);
                Rect map = CanvasRect(gm.MapUi.MapRect,canvas);
                Assert.IsTrue(HudLayout.Inside(map,canvas.rect.size), resolution + " map is inside");
                Assert.AreEqual(Mathf.Min(gm.Config.map.panelWidth,canvas.rect.width-gm.Config.map.padding*2),map.width,.6f);
                Assert.AreEqual(Mathf.Min(gm.Config.map.panelHeight,canvas.rect.height-gm.Config.map.padding*2),map.height,.6f);
                Rect compass = CanvasRect(hud.Compass.Rect,canvas);
                Debug.Log("[P6MAP_LAYOUT_DIAG] res="+resolution+" FOV="+camera.fieldOfView+" plane="+hud.Canvas.planeDistance
                    +" canvasPosition="+canvas.position.ToString("R")+" canvasRotation="+canvas.rotation+" canvasScale="+canvas.lossyScale.ToString("R")
                    +" canvasRect="+canvas.rect+" compassRect="+hud.Compass.Rect.rect+" compassLocalPosition="+hud.Compass.Rect.localPosition.ToString("R")
                    +" compassAnchored="+hud.Compass.Rect.anchoredPosition+" compassLocalScale="+hud.Compass.Rect.localScale
                    +" worldRoundTrip="+WorldCanvasRectDiagnostic(hud.Compass.Rect,canvas).ToString("F7")+" actualLocalTRS="+compass.ToString("F7"));
                Assert.AreEqual(canvas.rect.width*.5f,compass.center.x,.1f); Assert.AreEqual(12,compass.yMin,.1f); Assert.AreEqual(52,compass.height,.1f);
                Rect health=CanvasRect(Panel("TopCenter"),canvas);
                Assert.AreEqual(72,health.yMin,.1f); Assert.AreEqual(38,health.height,.1f);
                Vector2 originalCompassPosition=hud.Compass.Rect.anchoredPosition;
                try
                {
                    hud.Compass.Rect.anchoredPosition=originalCompassPosition+Vector2.down*.25f;
                    Rect displaced=CanvasRect(hud.Compass.Rect,canvas);
                    Assert.AreEqual(.25f,displaced.yMin-compass.yMin,.001f,"positive control: read the real moved RectTransform");
                    Assert.Greater(Math.Abs(displaced.yMin-12f),.1f,"a quarter canvas pixel displacement violates the unchanged .1 criterion");
                }
                finally { hud.Compass.Rect.anchoredPosition=originalCompassPosition; }
                Assert.AreEqual(12,CanvasRect(hud.Compass.Rect,canvas).yMin,.1f,"the real compass position is restored");
                foreach (string name in new[] { "TopLeft","TopCenter","TopRight","Vitals","Compass","Hotbar" }) Assert.IsTrue(Panel(name).gameObject.activeInHierarchy,name);
                foreach (string name in new[] { "Status","ShipPanel","Crosshair","Target","BuildMenu","Prompt","Toast","DetectionMarkers" }) Assert.IsFalse(Panel(name).gameObject.activeInHierarchy,name);
                Rect viewport = CanvasRect(gm.MapUi.View.ViewportRect,canvas);
                Assert.AreEqual(viewport.width,viewport.height,.1f); Assert.IsTrue(map.Contains(viewport.min)&&map.Contains(viewport.max));
                Assert.AreEqual(1 << gm.Config.map.mapLayer,gm.MapUi.View.Camera.cullingMask);
                Assert.AreEqual(0,gm.MapUi.View.Camera.transform.parent.GetComponentsInChildren<Collider>(true).Length,"map models never have colliders");
                List<NamedRect> panels = HudLayout.Panels(canvas.rect.size,gm.Config.hud,gm.Config.map);
                Assert.AreEqual(14,panels.Count);
                for(int i=0;i<panels.Count;i++) { Assert.IsTrue(HudLayout.Inside(panels[i].Rect,canvas.rect.size),panels[i].Name); for(int j=i+1;j<panels.Count;j++) Assert.IsFalse(HudLayout.Overlaps(panels[i].Rect,panels[j].Rect),panels[i].Name+"/"+panels[j].Name); }
            }
        }

        int AddDenseCompassMarkers(int count,out int coincidentHeadquarters)
        {
            gm.MapMarkers.Clear(); Assert.IsTrue(gm.TryGetMapObserver(out MapObserver observer));
            Vector3 radial=(observer.Position-gm.Planet.CenterExact).ToVector3().normalized;
            Vector3 north=Vector3.ProjectOnPlane(gm.Planet.Axis,radial).normalized;
            Assert.Greater(north.sqrMagnitude,.9f,"fixture is away from the polar singularity");
            Vector3 east=Vector3.Cross(radial,north).normalized;
            Vector3 forward=Vector3.ProjectOnPlane(observer.Forward,radial).normalized;
            double heading=Math.Atan2(Vector3.Dot(forward,east),Vector3.Dot(forward,north));
            coincidentHeadquarters=0;
            for(int i=0;i<count;i++)
            {
                Vector3 local;
                if(i==0) local=gm.Planet.transform.InverseTransformDirection((gm.Headquarters.transform.position-gm.Planet.Center).normalized);
                else
                {
                    double bearing=heading+(i<count/2?-170:170)*Math.PI/180;
                    Vector3 tangent=north*(float)Math.Cos(bearing)+east*(float)Math.Sin(bearing);
                    double arc=(50+i)/gm.Planet.Radius;
                    local=gm.Planet.transform.InverseTransformDirection(radial*(float)Math.Cos(arc)+tangent*(float)Math.Sin(arc));
                }
                Assert.IsTrue(gm.MapMarkers.TryAdd(gm.Planet,local,out int id));
                if(i==0) coincidentHeadquarters=id;
            }
            return count;
        }
        int IconTextIntersections(out string first)
        {
            first=null; int intersections=0; RectTransform canvas=(RectTransform)hud.Canvas.transform;
            Image[] images=hud.Compass.Rect.GetComponentsInChildren<Image>(true);
            Text[] labels=hud.Compass.Rect.GetComponentsInChildren<Text>(true);
            foreach(Image image in images)
            {
                // The compass panel is a background; every actual tick, HQ border and user dot is included.
                if(image.rectTransform==hud.Compass.Rect||!image.isActiveAndEnabled) continue;
                Rect icon=CanvasRect(image.rectTransform,canvas);
                foreach(Text label in labels)
                {
                    if(!label.isActiveAndEnabled) continue;
                    Rect text=CanvasRect(label.rectTransform,canvas);
                    if(icon.xMin<text.xMax&&icon.xMax>text.xMin&&icon.yMin<text.yMax&&icon.yMax>text.yMin)
                    { intersections++; if(first==null) first=image.name+" / "+label.name+" "+icon+" / "+text; }
                }
            }
            return intersections;
        }
        void AssertCompassInternals()
        {
            Assert.AreEqual(0,IconTextIntersections(out string overlap),overlap);
            RectTransform canvas=(RectTransform)hud.Canvas.transform; Rect root=CanvasRect(hud.Compass.Rect,canvas);
            Text[] labels=hud.Compass.Rect.GetComponentsInChildren<Text>(true); int ticks=0;
            foreach(Text label in labels)
            {
                if(!label.isActiveAndEnabled) continue;
                Rect rect=CanvasRect(label.rectTransform,canvas);
                Assert.IsTrue(rect.xMin>=root.xMin&&rect.xMax<=root.xMax&&rect.yMin>=root.yMin&&rect.yMax<=root.yMax,
                    label.name+" stays in the real compass rect, including its boundary");
                Assert.LessOrEqual(label.preferredWidth,rect.width+.1f,label.name+" retains all its digits");
                Assert.LessOrEqual(label.preferredHeight,rect.height+.1f,label.name+" retains its font height");
                if(label.transform.parent==hud.Compass.TickRow&&label!=hud.Compass.HeadingLabel)
                {
                    ticks++;
                    float degrees=float.Parse(label.text,System.Globalization.CultureInfo.InvariantCulture);
                    float delta=Mathf.DeltaAngle(hud.Compass.HeadingDegrees,degrees);
                    float halfWidth=label.rectTransform.rect.width*.5f;
                    float expected=Mathf.Clamp(delta/gm.Config.map.compassFovDegrees*root.width,-root.width*.5f+halfWidth,root.width*.5f-halfWidth);
                    Assert.AreEqual(expected,label.rectTransform.anchoredPosition.x,.1f,"bearing numbers stay aligned to their actual tick; only endpoint clipping is clamped");
                }
            }
            for(int i=0;i<labels.Length;i++) if(labels[i].isActiveAndEnabled)
                for(int j=i+1;j<labels.Length;j++) if(labels[j].isActiveAndEnabled)
                {
                    Rect a=CanvasRect(labels[i].rectTransform,canvas),b=CanvasRect(labels[j].rectTransform,canvas);
                    Assert.IsFalse(a.xMin<b.xMax&&a.xMax>b.xMin&&a.yMin<b.yMax&&a.yMax>b.yMin,
                        labels[i].name+" / "+labels[j].name+" keep their complete numeric text rectangles separate");
                }
            Assert.GreaterOrEqual(ticks,4,"bearing numbers remain visible independently of dense icons");
            Assert.IsTrue(hud.Compass.HeadquartersLabel.isActiveAndEnabled,"HQ distance always remains visible");
            StringAssert.StartsWith("HQ ",hud.Compass.HeadquartersLabel.text);
            Assert.AreEqual(4,hud.Compass.HeadquartersIcon.GetComponentsInChildren<Image>().Length,"HQ uses a hollow four-sided frame");
            Assert.IsNull(hud.Compass.HeadquartersIcon.GetComponent<Image>(),"the HQ frame cannot fill over the coincident user dot");
        }
        void AssertActualInventoryPanels()
        {
            Assert.IsTrue(gm.InventoryUi.IsOpen); Assert.IsFalse(gm.MapUi.IsOpen);
            RectTransform canvas=(RectTransform)hud.Canvas.transform; var panels=new List<NamedRect>();
            foreach(string name in new[] {"TopLeft","TopCenter","TopRight","Status","BottomLeft","Vitals","Compass","Toast"})
            {
                RectTransform panel=Panel(name);
                if(panel.gameObject.activeInHierarchy) panels.Add(new NamedRect(name,CanvasRect(panel,canvas)));
            }
            Assert.IsTrue(gm.InventoryUi.StorageRect.gameObject.activeInHierarchy); Assert.IsTrue(gm.InventoryUi.HotbarRect.gameObject.activeInHierarchy);
            panels.Add(new NamedRect("Inventory",CanvasRect(gm.InventoryUi.StorageRect,canvas)));
            panels.Add(new NamedRect("Hotbar",CanvasRect(gm.InventoryUi.HotbarRect,canvas)));
            Assert.IsTrue(panels.Exists(p=>p.Name=="Compass"),"the actual open-inventory layout includes the new compass");
            for(int i=0;i<panels.Count;i++)
            {
                Assert.IsTrue(HudLayout.Inside(panels[i].Rect,canvas.rect.size),panels[i].Name);
                for(int j=i+1;j<panels.Count;j++) Assert.IsFalse(HudLayout.Overlaps(panels[i].Rect,panels[j].Rect),panels[i].Name+" / "+panels[j].Name);
            }
        }
        string VisibleBearingNumbers()
        {
            var values=new List<string>();
            foreach(Text label in hud.Compass.TickRow.GetComponentsInChildren<Text>(true))
                if(label!=hud.Compass.HeadingLabel&&label.isActiveAndEnabled) values.Add(label.text);
            return string.Join(",",values);
        }
        [UnityTest]
        public IEnumerator ThreeCompassRows_KeepAllActualIconsAwayFromEveryText_WithOneHundredDenseMarkersAndBothEdgeClamps()
        {
            yield return Setup(); string numbersWithoutUserIcons=VisibleBearingNumbers();
            AddDenseCompassMarkers(100,out int coincident); hud.Compass.Refresh();
            Assert.AreEqual(numbersWithoutUserIcons,VisibleBearingNumbers(),"user icon density never hides or displaces bearing numbers");
            foreach(Vector2Int resolution in Resolutions)
            {
                SetTargets(resolution.x,resolution.y); yield return null; yield return null;
                for(int mode=0;mode<3;mode++)
                {
                    if(mode==0) gm.MapUi.Open(); else if(mode==1) gm.MapUi.Close(); else gm.InventoryUi.Open();
                    yield return null; yield return null;
                    hud.Compass.Refresh(); AssertCompassInternals();
                    int represented=0; bool left=false,right=false,badge=false;
                    foreach(MapMarker marker in gm.MapMarkers.Entries)
                    {
                        RectTransform icon=hud.Compass.MarkerIcon(marker.Id); Assert.IsTrue(icon.gameObject.activeInHierarchy);
                        float x=icon.anchoredPosition.x;
                        left|=Math.Abs(x+314)<.1f; right|=Math.Abs(x-314)<.1f;
                        represented+=hud.Compass.MarkerRepresentedCount(marker.Id);
                        Text group=hud.Compass.MarkerBadge(marker.Id); badge|=group.isActiveAndEnabled&&group.text.Contains("×");
                    }
                    Assert.AreEqual(100,represented,"grouped nearest-distance/count labels retain every user marker");
                    Assert.IsTrue(left); Assert.IsTrue(right); Assert.IsTrue(badge);
                    Assert.AreEqual(hud.Compass.HeadquartersIcon.anchoredPosition.x,hud.Compass.MarkerIcon(coincident).anchoredPosition.x,.1f);
                    Assert.Less(hud.Compass.MarkerIcon(coincident).rect.width,hud.Compass.HeadquartersIcon.rect.width,"user dot fits inside the HQ frame");
                    if(mode==2) { AssertActualInventoryPanels(); gm.InventoryUi.Close(); }
                }
                Quaternion originalView=camera.transform.rotation;
                try
                {
                    Vector3 up=(gm.Player.transform.position-gm.Planet.Center).normalized;
                    Vector3 towardHeadquarters=Vector3.ProjectOnPlane((gm.Headquarters.transform.position-gm.Planet.Center).normalized,up).normalized;
                    Assert.Greater(towardHeadquarters.sqrMagnitude,.9f,"HQ and observer are distinct surface points");
                    foreach(float yaw in new[] {-170f,170f})
                    {
                        camera.transform.rotation=Quaternion.LookRotation(Quaternion.AngleAxis(yaw,up)*towardHeadquarters,up);
                        hud.Compass.Refresh(); AssertCompassInternals();
                        Assert.AreEqual(yaw<0?314f:-314f,hud.Compass.HeadquartersIcon.anchoredPosition.x,.1f,
                            "the actual HQ icon clamps to each edge while its full distance and heading remain readable");
                    }
                    Vector3 north=Vector3.ProjectOnPlane(gm.Planet.Axis,up).normalized,east=Vector3.Cross(up,north);
                    foreach(float heading in new[] {0f,65f,359f})
                    {
                        float angle=heading*Mathf.Deg2Rad;
                        camera.transform.rotation=Quaternion.LookRotation(north*Mathf.Cos(angle)+east*Mathf.Sin(angle),up);
                        hud.Compass.Refresh(); AssertCompassInternals();
                        float difference=Mathf.DeltaAngle(heading,hud.Compass.HeadingDegrees);
                        Assert.AreEqual(0,difference,.1f,"north wrap and the formerly obscured 065 heading use the actual camera");
                    }
                }
                finally { camera.transform.rotation=originalView; hud.Compass.Refresh(); }
            }
            RectTransform moved=hud.Compass.MarkerIcon(coincident); Vector2 original=moved.anchoredPosition;
            try
            {
                RectTransform canvas=(RectTransform)hud.Canvas.transform;
                Vector2 delta=CanvasRect(hud.Compass.HeadingLabel.rectTransform,canvas).center-CanvasRect(moved,canvas).center;
                moved.anchoredPosition+=new Vector2(delta.x,-delta.y);
                Assert.Greater(IconTextIntersections(out _),0,"positive control: a real visible user image moved over the heading is detected");
            }
            finally { moved.anchoredPosition=original; }
            AssertCompassInternals();
            foreach(float savedHeight in new[] {0f,20f})
            {
                gm.Config.map.compassHeight=savedHeight; hud.Compass.Refresh();
                Assert.AreEqual(savedHeight,gm.Config.map.compassHeight,"the stored custom height is preserved");
                Assert.AreEqual(52,hud.Compass.Rect.rect.height,.1f,"actual three-row height expands without changing saved config");
            }
        }

        [UnityTest]
        public IEnumerator BareExternalEventSystem_ProcessesRealMouseClicksThroughItsAssignedInputActions()
        {
            previousNativeSettings=InputSystem.settings; previousNativeMouse=Mouse.current;
            nativeFixtureSettings=Object.Instantiate(previousNativeSettings);
            nativeFixtureSettings.updateMode=InputSettings.UpdateMode.ProcessEventsInDynamicUpdate;
            nativeFixtureSettings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
            nativeFixtureSettings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings=nativeFixtureSettings;
            yield return Setup(true);
            EventSystem events=EventSystem.current;
            var module=events.GetComponent<InputSystemUIInputModule>();
            Assert.IsNotNull(module); Assert.IsTrue(module.isActiveAndEnabled); Assert.IsNotNull(module.point); Assert.IsNotNull(module.leftClick);
            Assert.AreSame(module,events.currentInputModule);
            Vector2 point=ViewCenter; AssertNativeTop(point);
            ownedMouse=InputSystem.AddDevice<Mouse>();
            Assert.IsTrue(ownedMouse.enabled,"a real virtual mouse is enabled despite the batch runner having no application focus");
            InputSystem.QueueStateEvent(ownedMouse,new MouseState {position=point}); yield return null; yield return null;
            LogNativeMouse("afterMove",module,ownedMouse,point);
            Assert.Less(Vector2.Distance(point,ownedMouse.position.ReadValue()),.01f);
            Assert.Less(Vector2.Distance(point,module.point.action.ReadValue<Vector2>()),.01f);
            Assert.AreSame(gm.MapUi.View.Surface.gameObject,module.GetLastRaycastResult(ownedMouse.deviceId).gameObject,"normal module processing reaches the actual map surface");
            int before=gm.MapMarkers.Entries.Count;
            InputSystem.QueueStateEvent(ownedMouse,new MouseState {position=point}.WithButton(MouseButton.Left)); yield return null; yield return null;
            LogNativeMouse("afterPress",module,ownedMouse,point);
            Assert.IsTrue(ownedMouse.leftButton.isPressed); Assert.AreEqual(1f,module.leftClick.action.ReadValue<float>());
            InputSystem.QueueStateEvent(ownedMouse,new MouseState {position=point}); yield return null; yield return null;
            LogNativeMouse("afterRelease",module,ownedMouse,point);
            Assert.IsFalse(ownedMouse.leftButton.isPressed); Assert.AreEqual(0f,module.leftClick.action.ReadValue<float>());
            Assert.AreEqual(before+1,gm.MapMarkers.Entries.Count,"normal EventSystem.Update processes the actual device click; no ExecuteEvents or GameInput injection");
            Assert.AreSame(events,gm.EnsureUiEventSystem()); Assert.AreSame(module,events.GetComponent<BaseInputModule>());
            gm.MapUi.Close(); gm.Settings.Open(); gm.Settings.Close();
            Assert.IsTrue(events.isActiveAndEnabled); Assert.IsTrue(module.isActiveAndEnabled); Assert.AreSame(module,events.currentInputModule);
        }

        [UnityTest]
        public IEnumerator NativeRaycastsAndPointerHandlers_AddRotateZoomAndDeleteOnlyUserMarkers()
        {
            yield return Setup(true);
            EventSystem events = EventSystem.current;
            Assert.AreSame(externalEvents.GetComponent<EventSystem>(),events,"reuse the external EventSystem");
            Assert.IsNotNull(events.GetComponent<BaseInputModule>(),"the bare external system receives its real input module");
            Vector2 point = ViewCenter; AssertNativeTop(point);
            Assert.IsTrue(gm.MapUi.View.TryPick(point,out CelestialBody body,out Vector3 local)); Assert.AreSame(gm.Planet,body);
            var data = Pointer(point); var surface = gm.MapUi.View.Surface.gameObject;
            ExecuteEvents.Execute(surface,data,ExecuteEvents.pointerDownHandler); ExecuteEvents.Execute(surface,data,ExecuteEvents.pointerClickHandler);
            Assert.AreEqual(1,gm.MapMarkers.Entries.Count); MapMarker marker=gm.MapMarkers.Entries[0];
            Assert.Less(SphereMath.AngleBetween(local,marker.LocalDirection),.001f);
            Assert.IsNotNull(gm.MapUi.View.MarkerVisual(marker.Id));
            Quaternion before = gm.MapUi.View.Camera.transform.rotation;
            data = Pointer(point); ExecuteEvents.Execute(surface,data,ExecuteEvents.pointerDownHandler); ExecuteEvents.Execute(surface,data,ExecuteEvents.beginDragHandler);
            data.position += new Vector2(gm.Config.map.dragThresholdPixels+10,0); data.delta=data.position-point;
            ExecuteEvents.Execute(surface,data,ExecuteEvents.dragHandler); ExecuteEvents.Execute(surface,data,ExecuteEvents.endDragHandler); ExecuteEvents.Execute(surface,data,ExecuteEvents.pointerClickHandler);
            Assert.AreEqual(1,gm.MapMarkers.Entries.Count,"a drag does not also add a marker"); Assert.Greater(Quaternion.Angle(before,gm.MapUi.View.Camera.transform.rotation),.1f);
            float zoom=gm.MapUi.View.ZoomFactor; data.scrollDelta=Vector2.up; ExecuteEvents.Execute(surface,data,ExecuteEvents.scrollHandler);
            Assert.Less(gm.MapUi.View.ZoomFactor,zoom);
            ScrollRect list = gm.MapUi.MapRect.GetComponentInChildren<ScrollRect>(true); float afterZoom=gm.MapUi.View.ZoomFactor;
            ExecuteEvents.Execute(list.gameObject,data,ExecuteEvents.scrollHandler); Assert.AreEqual(afterZoom,gm.MapUi.View.ZoomFactor,"list wheel never zooms the map");
            Vector3 projected=gm.MapUi.View.Camera.WorldToViewportPoint(gm.MapUi.View.MarkerVisual(marker.Id).position);
            RectTransform viewport=gm.MapUi.View.ViewportRect;
            Vector2 markerPoint=ScreenPoint(viewport,hud.Canvas,new Vector2(viewport.rect.xMin+projected.x*viewport.rect.width,viewport.rect.yMin+projected.y*viewport.rect.height));
            data=Pointer(markerPoint,PointerEventData.InputButton.Right); ExecuteEvents.Execute(surface,data,ExecuteEvents.pointerDownHandler); ExecuteEvents.Execute(surface,data,ExecuteEvents.pointerClickHandler);
            Assert.AreEqual(0,gm.MapMarkers.Entries.Count); Assert.IsNotNull(gm.Headquarters); Assert.IsTrue(gm.Headquarters.IsAlive);
            int iconCount=gm.MapUi.View.ViewportRect.childCount, modelCount=gm.MapUi.View.Camera.transform.parent.childCount;
            for(int i=0;i<20;i++) { Assert.IsTrue(gm.MapUi.AddAt(ViewCenter)); Assert.IsTrue(gm.MapUi.DeleteAt(ViewCenter)); }
            Assert.AreEqual(0,gm.MapMarkers.Entries.Count);
            Assert.AreEqual(iconCount,gm.MapUi.View.ViewportRect.childCount,"deleted user pin UI is reused across IDs");
            Assert.AreEqual(modelCount,gm.MapUi.View.Camera.transform.parent.childCount,"deleted user anchors never grow with click history");
            for(int i=0;i<5;i++)
            {
                Building temporary=world.SpawnWirePole(world.Offset(Vector3.up,100+i*10,Vector3.right)); gm.MapUi.RefreshNow();
                Assert.IsNotNull(gm.MapUi.View.BuildingVisual(temporary)); Object.DestroyImmediate(temporary.gameObject); gm.MapUi.RefreshNow();
                yield return null; // owned pin destruction completes normally, without altering world cleanup order.
            }
            Assert.AreEqual(iconCount,gm.MapUi.View.ViewportRect.childCount,"destroyed building UI rows do not accumulate");
            Assert.AreEqual(modelCount,gm.MapUi.View.Camera.transform.parent.childCount,"destroyed building anchors do not accumulate");
            gm.MapUi.Close(); gm.Settings.Open(); gm.Settings.Close();
            Assert.IsTrue(events.isActiveAndEnabled); Assert.IsTrue(events.GetComponent<BaseInputModule>().isActiveAndEnabled,"settings never disables the shared UI module");
        }

        [UnityTest]
        public IEnumerator MapFacingUsesTheLatestObserverForward_AndNuclearWarningRemainsVisibleInTheMapHeader()
        {
            yield return Setup();
            gm.Player.GetComponent<PlayerCameraRig>().enabled=false;
            MapView view=gm.MapUi.View;
            Vector3 toward=-view.Camera.transform.forward, tangent=view.Camera.transform.right;
            Vector3 front=toward*.1f+tangent*Mathf.Sqrt(.99f), back=-toward*.1f+tangent*Mathf.Sqrt(.99f);
            Assert.IsTrue(gm.MapMarkers.TryAdd(gm.Planet,gm.Planet.transform.InverseTransformDirection(front),out int frontId));
            Assert.IsTrue(gm.MapMarkers.TryAdd(gm.Planet,gm.Planet.transform.InverseTransformDirection(back),out int backId));
            gm.MapUi.RefreshNow();
            Assert.Greater(Vector3.Dot(toward,front),0); Assert.Less(Vector3.Dot(toward,back),0);
            Assert.IsTrue(view.MarkerIcon(frontId).gameObject.activeInHierarchy,"the whole front hemisphere remains visible with an orthographic camera, including its silhouette");
            Assert.IsFalse(view.MarkerIcon(backId).gameObject.activeInHierarchy,"the back hemisphere remains hidden");
            Vector3 first=view.Camera.transform.up, second=view.Camera.transform.right;
            foreach(Vector3 forward in new[] {first,second})
            {
                camera.transform.rotation=Quaternion.LookRotation(forward,view.Camera.transform.forward);
                gm.MapUi.RefreshNow();
                Vector3 start=(gm.Player.transform.position-gm.Planet.Center)/gm.Planet.Radius;
                Vector3 projected=view.Camera.WorldToViewportPoint(start+camera.transform.forward)-view.Camera.WorldToViewportPoint(start);
                Vector3 shown=view.PlayerFacing.localRotation*Vector3.up;
                Assert.Greater(Vector2.Dot(new Vector2(projected.x,projected.y).normalized,new Vector2(shown.x,shown.y).normalized),.999f,"actual map arrow follows the latest observer camera");
            }
            var silo=(NukeSilo)world.SpawnBuilding(BuildingKind.NukeSilo,Vector3.up);
            var generator=world.SpawnExtractor(world.Offset(Vector3.up,25,Vector3.right),2,1);
            TestWorld.Fund(gm.Wallet,20,gm.Config.nuke.warheadCost); Assert.IsTrue(gm.Wiring.TryConnect(generator,silo,out _));
            for(int i=0;i<3;i++) world.SpawnMeteor(MeteorSize.Small,silo.LaunchSocket.position+Vector3.up*300+Vector3.right*((i-1)*20));
            silo.Tick(0); Assert.AreEqual(NukeState.Warning,silo.State); NukeEffects.Instance.Tick(0);
            Assert.IsTrue(NukeEffects.Instance.WarningActive); string normal=view.HeaderContent;
            gm.MapUi.RefreshNow(); hud.RefreshNow();
            StringAssert.Contains("핵 발사 경보",view.HeaderContent); Assert.IsFalse(Panel("Toast").gameObject.activeInHierarchy);
            int writes=view.HeaderWriteCount; for(int i=0;i<20;i++) gm.MapUi.RefreshNow(); Assert.AreEqual(writes,view.HeaderWriteCount);
            silo.ToggleAutomatic(); NukeEffects.Instance.Tick(0); gm.MapUi.RefreshNow(); Assert.AreEqual(normal,view.HeaderContent);
        }

        [UnityTest]
        public IEnumerator MainCameraMaskAndBothDestructionOrders_RestoreOnlyTheMapBit_AndCanAttachANewHud()
        {
            yield return Setup();
            int mapBit=1<<gm.Config.map.mapLayer, unrelated=1<<29;
            gm.MapUi.Close(); int original=camera.cullingMask; camera.cullingMask |= mapBit|unrelated;
            gm.MapUi.Open(); MapView first=gm.MapUi.View; RenderTexture firstTexture=first.Texture;
            Assert.AreEqual(0,camera.cullingMask&mapBit); camera.cullingMask &= ~unrelated;
            gm.MapUi.Close(); Assert.AreNotEqual(0,camera.cullingMask&mapBit); Assert.AreEqual(0,camera.cullingMask&unrelated,"preserve other mask edits"); Assert.IsFalse(first.Camera.enabled);
            gm.MapUi.Open(); Object.DestroyImmediate(hud.gameObject); gm.MapUi.RefreshNow();
            Assert.IsFalse(gm.MapUi.IsOpen); Assert.IsFalse(gm.ModalOpen); Assert.IsFalse(first.IsAlive); first.Dispose(); first.SetOpen(false); first.Refresh();
            yield return null; Assert.IsTrue(firstTexture==null,"owned RT is destroyed after HUD-first disposal");
            var go=new GameObject("Reattached map HUD"); world.Track(go); hud=go.AddComponent<HudView>(); yield return null; yield return null;
            Assert.IsNotNull(gm.MapUi.View); Assert.AreNotSame(first,gm.MapUi.View); gm.MapUi.Open();
            ReleaseTargets(); Object.DestroyImmediate(camera.gameObject); gm.MapUi.Close(); gm.MapUi.RefreshNow();
            Assert.IsFalse(gm.MapUi.IsOpen); Assert.IsFalse(gm.MapUi.View.Camera.enabled); LogAssert.NoUnexpectedReceived();
            GC.KeepAlive(original);
        }

        [UnityTest]
        public IEnumerator CachedCompassAndOpenMap_ReuseLabelsAndAllocateNoManagedMemoryAfterWarmup()
        {
            yield return Setup();
            Vector3 direction=gm.Planet.transform.InverseTransformDirection(gm.Player.transform.position-gm.Planet.Center).normalized;
            for(int i=0;i<12;i++) Assert.IsTrue(gm.MapMarkers.TryAdd(gm.Planet,Quaternion.AngleAxis(i*3,Vector3.up)*direction,out _));
            Action refresh=()=> { gm.MapUi.RefreshNow(); hud.Compass.Refresh(); };
            for(int i=0;i<20;i++) refresh();
            int headingWrites=hud.Compass.HeadingWriteCount, distanceWrites=gm.MapUi.View.DistanceWriteCount;
            // PrimeHeap covers small size classes. Prime the 1KB class separately, as in the
            // grid/DevHUD probes, and keep both sets live outside the unchanged measured window.
            HudAllocationPlayTests.MeasureBytes(1,()=> { });
            byte[][] priming=HudAllocationPlayTests.PrimeKnownArrayClass(out int prefillGc,out long prefillBytes);
            var retained=new byte[200][];
            int beforeGc=GC.CollectionCount(0);
            long positive=HudAllocationPlayTests.MeasureBytes(1,()=>
            {
                for(int i=0;i<retained.Length;i++) retained[i]=new byte[1024];
            },prime:false);
            int positiveGc=GC.CollectionCount(0)-beforeGc;
            Metric.Log($"[P8MAP_ALLOC] prefill={priming.Length}x1024 growth={prefillBytes}B gc={prefillGc}, sample=200x1024 growth={positive}B gc={positiveGc}");
            Assert.GreaterOrEqual(positive,150L*1024,"the exact same heap probe detects known allocations");
            GC.KeepAlive(priming); GC.KeepAlive(retained);
            long steadyBytes=HudAllocationPlayTests.MeasureMinBytes(5000,refresh);
            Assert.AreEqual(0L,steadyBytes,"stable open map and compass cache");
            Metric.Log($"[P8MAP_ALLOC] 5000 warmed map and compass refreshes: {steadyBytes}B");
            Assert.AreEqual(headingWrites,hud.Compass.HeadingWriteCount); Assert.AreEqual(distanceWrites,gm.MapUi.View.DistanceWriteCount);
        }

        [UnityTest]
        public IEnumerator MapOpeningCancelsActualGatherProgress_AndHeldCloseRequiresReleaseBeforeANewYield()
        {
            gatherRig=new GatherTestRig(ResourceKind.Ore); world=gatherRig.World; gm=world.Gm;
            if(listenerObject!=null) listenerObject.transform.SetParent(gm.transform,false);
            gm.CursorControl=new FakeCursor();
            ResourceCost before=gm.Wallet.Balance; gatherRig.StartHold(); gatherRig.Gather.Step(.5f);
            Assert.Greater(gatherRig.Gather.Progress,0); gm.MapUi.Open(); gatherRig.Gather.Step(100);
            Assert.IsFalse(gatherRig.Gather.Holding); Assert.AreEqual(0,gatherRig.Gather.Progress); Assert.AreEqual(before,gm.Wallet.Balance);
            gm.MapUi.Close(); gatherRig.Gather.Step(100); Assert.AreEqual(before,gm.Wallet.Balance);
            gatherRig.Input.FireHeld=false; gatherRig.Gather.Step(0); gm.MapUi.HandleInput();
            yield return null; // Close consumes its frame; the new press belongs to a subsequent actor frame.
            gatherRig.Input.FireHeld=true; gatherRig.Gather.Step(0); Assert.IsTrue(gatherRig.Gather.Holding);
            gatherRig.Gather.Step(gm.Config.resources.oreGatherSeconds); Assert.AreEqual(before+new ResourceCost(0,gm.Config.resources.oreYield),gm.Wallet.Balance);
        }

        [UnityTest,Timeout(180000)]
        public IEnumerator CaptureActualGameMapAndCompass_AtAllFiveRequiredResolutions_WithIndependentCanvasAndViewportPixelControls()
        {
#if UNITY_EDITOR
            Assert.AreNotEqual(GraphicsDeviceType.Null,SystemInfo.graphicsDeviceType);
            input=new FakeInput(); GameInput.Source=input;
            GameSceneDecor.UseConfig(c => c.map.maxUserMarkers = 200);   // 7차 5단계: 사용자 표식 상한(기본 50)이 생겼다. 이 시험은 표식 100개를 일부러 놓으므로 이 씬만 상한을 올린다(에셋은 그대로, 시험 끝에 UnloadGameScene 이 복사본을 치운다).
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(GameSceneDecor.GameScenePath,new LoadSceneParameters(LoadSceneMode.Single));
            yield return null; yield return null;
            gm=GameManager.Instance; Assert.IsNotNull(gm.Headquarters); GameSceneDecor.StopCombat(gm);
            GameInput.Source=input; gm.CursorLockEnabled=false; gm.Planet.RotationSpeedDeg=0;
            camera=gm.MainCamera; hud=Object.FindFirstObjectByType<HudView>();
            gm.Player.enabled=false; gm.Player.GetComponent<PlayerCameraRig>().enabled=false;
            Assert.IsFalse(gm.Dev.FlightEnabled); Assert.IsFalse(gm.Dev.InfiniteResourcesEnabled);
            for(int i=0;i<100;i++) yield return null;
            AddDenseCompassMarkers(100,out int coincidentHeadquarters);
            GatheringController gathering=gm.Player.GetComponent<GatheringController>();
            Renderer[] pistolRenderers=gm.Player.GetComponent<PlayerCameraRig>().Avatar.Pistol.GetComponentsInChildren<Renderer>(true);
            var originalPistolStates=new bool[pistolRenderers.Length]; bool pistolInitiallyVisible=false;
            for(int i=0;i<pistolRenderers.Length;i++) { originalPistolStates[i]=pistolRenderers[i].enabled; pistolInitiallyVisible|=originalPistolStates[i]; }
            Assert.Greater(pistolRenderers.Length,0); Assert.IsTrue(pistolInitiallyVisible,"positive control: the actual held pistol renders before opening the map");
            Assert.AreEqual(HeldTool.Pistol,gathering.Tool);
            foreach(Vector2Int resolution in new[] {new Vector2Int(1280,720),new Vector2Int(1920,1080),new Vector2Int(2560,1440),new Vector2Int(2560,1080),new Vector2Int(3440,1440)})
            {
                SetTargets(resolution.x,resolution.y); gm.MapUi.Open(); yield return null; yield return null;
                Assert.IsTrue(gm.MapUi.IsOpen); Assert.Greater(gm.MapUi.View.Texture.width,0); Assert.Greater(probe.RenderCount,0);
                AssertCompassInternals();
                for(int i=0;i<pistolRenderers.Length;i++) Assert.IsFalse(pistolRenderers[i].enabled,"the actual held pistol cannot occlude the map Canvas");
                Assert.IsTrue(gathering.ToolVisual==null||!gathering.ToolVisual.activeInHierarchy);
                string name="p6s4_map_"+resolution.x+"x"+resolution.y;
                Color32[] shown=ReadAndSave(name); hud.Canvas.enabled=false; yield return null; yield return null;
                Color32[] hidden=ReadPixels(); hud.Canvas.enabled=true; yield return null; yield return null;
                Rect viewport=PixelRect(gm.MapUi.View.ViewportRect,resolution); Rect compass=PixelRect(hud.Compass.Rect,resolution);
                int viewportChanges=Different(shown,hidden,viewport,resolution.x,resolution.y), compassChanges=Different(shown,hidden,compass,resolution.x,resolution.y);
                Assert.Greater(viewportChanges,10000,"actual 3D map RawImage participates in the main camera Canvas"); Assert.Greater(compassChanges,100,"actual compass participates in the main camera Canvas");
                Rect hqIcon=PixelRect(hud.Compass.HeadquartersIcon,resolution);
                Image[] frame=hud.Compass.HeadquartersIcon.GetComponentsInChildren<Image>();
                foreach(Image border in frame) border.enabled=false;
                yield return null; yield return null; Color32[] noHqFrame=ReadPixels();
                foreach(Image border in frame) border.enabled=true;
                yield return null; yield return null;
                Assert.Greater(Different(shown,noHqFrame,hqIcon,resolution.x,resolution.y),2,"the actual HQ outline is visible around a coincident user dot");
                RectTransform coincidentDot=hud.Compass.MarkerIcon(coincidentHeadquarters);
                Assert.AreEqual(hud.Compass.HeadquartersIcon.anchoredPosition.x,coincidentDot.anchoredPosition.x,.1f);
                var userDots=new List<Image>();
                foreach(MapMarker marker in gm.MapMarkers.Entries)
                {
                    Image dot=hud.Compass.MarkerIcon(marker.Id).GetComponent<Image>(); Assert.IsTrue(dot.enabled);
                    userDots.Add(dot); dot.enabled=false;
                }
                yield return null; yield return null; Color32[] noUserDot=ReadPixels();
                foreach(Image dot in userDots) dot.enabled=true;
                yield return null; yield return null;
                Assert.Greater(Different(shown,noUserDot,hqIcon,resolution.x,resolution.y),1,
                    "coincident user dots remain visible inside the actual HQ frame; all overlapping dots are disabled together for this control");
                RawImage image=gm.MapUi.View.ViewportRect.GetComponent<RawImage>(); image.enabled=false; yield return null; yield return null;
                Color32[] noMap=ReadPixels(); image.enabled=true; yield return null; yield return null;
                Assert.Greater(Different(shown,noMap,viewport,resolution.x,resolution.y),1000,"the RawImage contributes pixels to the actual Canvas");
                Renderer[] renderers=gm.MapUi.View.Camera.transform.parent.GetComponentsInChildren<Renderer>(true);
                var states=new bool[renderers.Length]; int meshes=0,lines=0;
                for(int i=0;i<renderers.Length;i++)
                {
                    states[i]=renderers[i].enabled;
                    if(renderers[i] is MeshRenderer) meshes++; else if(renderers[i] is LineRenderer) lines++; else Assert.Fail("unexpected map renderer type");
                }
                Assert.Greater(meshes,0,"positive control: actual body meshes exist"); Assert.Greater(lines,0,"positive control: actual orbit lines exist");
                if(modelControl==null) modelControl=probeObject.AddComponent<MapShowcaseModelControl>();
                modelControl.Models=renderers; modelControl.ObservedCamera=gm.MapUi.View.Camera;
                Color32[] modelsOn=ReadPixels(); int nativeBefore=modelControl.NativeRenderCount, modelChanges;
                try
                {
                    modelControl.Hidden=true; yield return null; yield return null;
                    Assert.IsTrue(image.enabled,"the map RawImage remains ON during the geometry-only control");
                    for(int i=0;i<renderers.Length;i++) Assert.IsFalse(renderers[i].enabled,"the real mesh/line renderer is disabled after the controller refresh");
                    Color32[] modelsOff=ReadAndSave(name+"_models_off");
                    modelChanges=Different(modelsOn,modelsOff,viewport,resolution.x,resolution.y);
                    Assert.Greater(modelChanges,1000,"actual spheres/orbits change the viewport; a blank or stale map RT cannot pass this control");
                    Assert.Greater(modelControl.NativeRenderCount,nativeBefore,"the native map camera rendered during the control");
                }
                finally
                {
                    modelControl.Hidden=false;
                    for(int i=0;i<renderers.Length;i++) if(renderers[i]!=null) renderers[i].enabled=states[i];
                }
                yield return null; yield return null;
                Color32[] restored=ReadPixels(); int restorationChanges=Different(modelsOn,restored,viewport,resolution.x,resolution.y);
                Assert.AreEqual(0,restorationChanges,"the frozen pose restores identical model pixels");
                modelControl.ObservedCamera=null; modelControl.Models=null;
                Debug.Log("[METRIC] Map actual-scene pixel proof "+resolution+": viewport="+viewportChanges+", compass="+compassChanges+", geometry="+modelChanges+", geometryRestore="+restorationChanges+", nativeMapRenders="+(modelControl.NativeRenderCount-nativeBefore)+", mapRT="+gm.MapUi.View.Texture.width);
                gm.MapUi.Close(); yield return null; yield return null;
                Assert.AreEqual(HeldTool.Pistol,gathering.Tool,"the modal preserves the selected tool");
                for(int i=0;i<pistolRenderers.Length;i++) Assert.AreEqual(originalPistolStates[i],pistolRenderers[i].enabled,"the original pistol renderer state returns after closing the map");
                ReadAndSave("p6s4_compass_"+resolution.x+"x"+resolution.y);
                AssertCompassInternals(); gm.InventoryUi.Open(); yield return null; yield return null;
                Assert.IsFalse(gm.MapUi.IsOpen); Assert.IsTrue(gm.InventoryUi.IsOpen);
                Assert.IsTrue(gm.InventoryUi.StorageRect.gameObject.activeInHierarchy); Assert.IsTrue(gm.InventoryUi.HotbarRect.gameObject.activeInHierarchy);
                AssertCompassInternals(); AssertActualInventoryPanels(); ReadAndSave("p6s4_inventory_compass_"+resolution.x+"x"+resolution.y);
                gm.InventoryUi.Close(); yield return null; yield return null;
            }
            gathering.SelectTool(HeldTool.Gather); yield return null; yield return null;
            Assert.IsNotNull(gathering.ToolVisual); Assert.IsTrue(gathering.ToolVisual.activeInHierarchy,"positive control: the actual gathering prefab is held before opening the map");
            gm.MapUi.Open(); yield return null; yield return null;
            Assert.IsFalse(gathering.ToolVisual.activeInHierarchy);
            for(int i=0;i<pistolRenderers.Length;i++) Assert.IsFalse(pistolRenderers[i].enabled);
            ReadAndSave("p6s4_map_gather_hidden_3440x1440");
            gm.MapUi.Close(); yield return null; yield return null;
            Assert.AreEqual(HeldTool.Gather,gathering.Tool); Assert.IsTrue(gathering.ToolVisual.activeInHierarchy,"the same gathering model returns on close");
            gathering.SelectTool(HeldTool.Pistol); yield return null; yield return null;
            for(int i=0;i<pistolRenderers.Length;i++) Assert.AreEqual(originalPistolStates[i],pistolRenderers[i].enabled);
#else
            Assert.Fail("Actual scene capture requires the Unity Editor test runner."); yield break;
#endif
        }
        [UnityTest]
        public IEnumerator Phase8_PlanetLifeTextAndBar_FirstGameFrameAndSynchronousDamageRender()
        {
#if UNITY_EDITOR
            Assert.AreNotEqual(GraphicsDeviceType.Null,SystemInfo.graphicsDeviceType);
            var size=new Vector2Int(1280,720);
            Phase8FirstHealthFrameProbe first=null;
            void PrepareFirstFrame(Scene scene,LoadSceneMode mode)
            {
                if (scene.path!=GameSceneDecor.GameScenePath) return;
                gm=GameManager.Instance; hud=Object.FindFirstObjectByType<HudView>(); camera=gm.MainCamera;
                automaticTarget=new RenderTexture(size.x,size.y,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
                target=new RenderTexture(size.x,size.y,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
                automaticTarget.Create(); target.Create(); camera.targetTexture=automaticTarget;
                probeObject=new GameObject("First Game health frame");
                first=probeObject.AddComponent<Phase8FirstHealthFrameProbe>();
                first.Hud=hud; first.Main=camera; first.Destination=target;
            }
            SceneManager.sceneLoaded+=PrepareFirstFrame;
            try
            {
                yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(GameSceneDecor.GameScenePath,new LoadSceneParameters(LoadSceneMode.Single));
                Assert.IsNotNull(first);
                for (int i=0; i<10 && first.FirstFrame<0; i++) yield return null;
                Assert.GreaterOrEqual(first.StartedFrame,0);
                Assert.GreaterOrEqual(first.FirstFrame,first.StartedFrame,"native endCameraRendering copied the first real Game HUD frame");
                Assert.IsTrue(first.ReadyAtStart,"the nonempty life string and bar already fit after HudView.Start, before its first Update");
                Text life=Panel("TopCenter").Find("LifeText").GetComponent<Text>();
                var bar=(RectTransform)Panel("TopCenter").Find("LifeBarBg");
                float before=bar.anchoredPosition.x;
                CheckHealthPixels(life,bar,size,ReadAndSave("p8s2_planet_life_first_frame_1280x720"));
                gm.Planet.ApplyDamage(800); hud.RefreshNow();
                StringAssert.Contains("200 / 1000",life.text);
                Assert.Less(bar.anchoredPosition.x,before,"the shorter value repositions the bar in this call, before another LateUpdate");
                Canvas.ForceUpdateCanvases();
                RenderPipeline.SubmitRenderRequest(camera,new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest {destination=target});
                CheckHealthPixels(life,bar,size,ReadPixels());
                RenderHealthAfterTargetChange(life,bar,new Vector2Int(1920,1080));
                // Restore 720p within this same game frame; neither transition gets another LateUpdate.
                Canvas.ForceUpdateCanvases();
                RenderPipeline.SubmitRenderRequest(camera,new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest {destination=target});
                CheckHealthPixels(life,bar,size,ReadPixels());
            }
            finally { SceneManager.sceneLoaded-=PrepareFirstFrame; }
#else
            Assert.Fail("Actual scene capture requires the Unity Editor test runner."); yield break;
#endif
        }

        void RenderHealthAfterTargetChange(Text life,RectTransform bar,Vector2Int size)
        {
            RenderTexture previousCamera=camera.targetTexture, previousRead=target;
            var mainTarget=new RenderTexture(size.x,size.y,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var capture=new RenderTexture(size.x,size.y,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            try
            {
                mainTarget.Create(); capture.Create(); camera.targetTexture=mainTarget; target=capture;
                Canvas.ForceUpdateCanvases();
                RenderPipeline.SubmitRenderRequest(camera,new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest {destination=capture});
                Assert.AreEqual(1f,hud.Canvas.scaleFactor,.001f,"1920x1080 is the reference resolution");
                CheckHealthPixels(life,bar,size,ReadPixels());
            }
            finally
            {
                camera.targetTexture=previousCamera; target=previousRead;
                if(RenderTexture.active==mainTarget || RenderTexture.active==capture) RenderTexture.active=null;
                Object.DestroyImmediate(mainTarget); Object.DestroyImmediate(capture);
            }
        }

        void CheckHealthPixels(Text life,RectTransform bar,Vector2Int size,Color32[] pixels)
        {
            Rect text=PixelRect(life.rectTransform,size),barPixels=PixelRect(bar,size);
            // Use the font's independent preferred width, not the assigned rectangle (which was
            // only one unit wide in the old synchronous render although the text overflowed it).
            text.width=life.preferredWidth*size.x/((RectTransform)hud.Canvas.transform).rect.width;
            Phase8FirstHealthFrameProbe.LogGeometry("preAssert",hud,camera);
            Assert.Greater(text.width,100); Assert.Less(text.xMax,barPixels.xMin);
            int textInk=0,fillOverText=0,barFill=0;
            for (int y=Mathf.CeilToInt(text.yMin); y<Mathf.FloorToInt(text.yMax); y++)
                for (int x=Mathf.CeilToInt(text.xMin); x<Mathf.FloorToInt(text.xMax); x++)
                {
                    Color32 p=pixels[y*size.x+x];
                    if (p.r>125 && p.g>125 && p.b>125 && Mathf.Max(p.r,p.g,p.b)-Mathf.Min(p.r,p.g,p.b)<45) textInk++;
                    if (IsHealthColor(p)) fillOverText++;
                }
            for (int y=Mathf.CeilToInt(barPixels.yMin); y<Mathf.FloorToInt(barPixels.yMax); y++)
                for (int x=Mathf.CeilToInt(barPixels.xMin); x<Mathf.FloorToInt(barPixels.xMax); x++)
                    if (IsHealthColor(pixels[y*size.x+x])) barFill++;
            Assert.Greater(textInk,20,"positive control: real life text ink"); Assert.Greater(barFill,20,"positive control: real colored bar");
            Assert.AreEqual(0,fillOverText,"colored HP fill must not cover a glyph");
            Metric.Log("[P8LIFE] textInk="+textInk+" fill="+barFill+" fillInText="+fillOverText+" gapPx="+(barPixels.xMin-text.xMax));
        }

        static bool IsHealthColor(Color32 p) => (p.g>145 && p.g-p.r>50 && p.g-p.b>24)
            || (p.r>145 && p.r-p.b>65 && p.g-p.b>30);

        [UnityTest]
        public IEnumerator Phase8_DiscoveredNestsAndNumericGlyphs_DoNotClipOrOverlap_AtFiveScreenSizes()
        {
#if UNITY_EDITOR
            Assert.AreNotEqual(GraphicsDeviceType.Null,SystemInfo.graphicsDeviceType);
            GameSceneDecor.UseConfig(c => c.planet.maxLife = 10000000f);
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(GameSceneDecor.GameScenePath,new LoadSceneParameters(LoadSceneMode.Single));
            yield return null; yield return null;
            gm=GameManager.Instance; GameSceneDecor.StopCombat(gm); gm.Planet.RotationSpeedDeg=0;
            input=new FakeInput(); GameInput.Source=input; gm.CursorLockEnabled=false;
            camera=gm.MainCamera; hud=Object.FindFirstObjectByType<HudView>();
            gm.Player.enabled=false; gm.Player.GetComponent<PlayerCameraRig>().enabled=false;
            AddDenseCompassMarkers(9,out _);
            List<Nest> nests=new List<Nest>();
            for(int i=1;i<gm.MapMarkers.Entries.Count;i++)
            {
                MapMarker pin=gm.MapMarkers.Entries[i];
                nests.Add(Nest.Spawn(gm,gm.Planet,pin.LocalDirection,i));
            }
            Nest remote=Nest.Spawn(gm,gm.Planet,-gm.MapMarkers.Entries[0].LocalDirection,89);
            gm.Detection.Refresh(); Assert.AreEqual(8,Nest.Discovered.Count); Assert.IsFalse(remote.IsDiscovered);
            gm.MapUi.Open(); gm.MapUi.RefreshNow();
            Assert.IsNull(gm.MapUi.View.NestIcon(remote));
            foreach(Nest nest in nests) Assert.IsNotNull(gm.MapUi.View.NestIcon(nest));
            Assert.AreEqual(9,gm.MapMarkers.Entries.Count,"discovery does not consume a user pin");
            foreach(Vector2Int size in new[] {new Vector2Int(1280,720),new Vector2Int(1920,1080),new Vector2Int(2560,1440),new Vector2Int(2560,1080),new Vector2Int(3440,1440)})
            {
                SetTargets(size.x,size.y); gm.MapUi.Close(); yield return null; yield return null;
                AssertCompassInternals();
                RectTransform canvas=(RectTransform)hud.Canvas.transform;
                Rect compass=CanvasRect(hud.Compass.Rect,canvas);
                Rect hp=CanvasRect(Panel("TopCenter"),canvas);
                Assert.AreEqual(12,compass.yMin,.1f);
                Assert.AreEqual(gm.Config.map.compassHealthGap,hp.yMin-compass.yMax,.1f);
                Assert.Less(hp.yMax,CanvasRect(Panel("Status"),canvas).yMin);
                Text life=Panel("TopCenter").Find("LifeText").GetComponent<Text>();
                Rect lifeText=CanvasRect(life.rectTransform,canvas),bar=CanvasRect((RectTransform)Panel("TopCenter").Find("LifeBarBg"),canvas);
                StringAssert.Contains("10000000",life.text); Assert.AreEqual(24,life.fontSize);
                Assert.LessOrEqual(life.preferredWidth,lifeText.width+.1f); Assert.Less(lifeText.xMax,bar.xMin);
                Assert.LessOrEqual(bar.xMax,hp.xMax); Assert.AreEqual(gm.Config.map.planetHealthBarHeight,bar.height,.1f);
                Image[] dots=hud.Compass.NestRow.GetComponentsInChildren<Image>();
                Assert.AreEqual(2,dots.Length,"eight coincident left/right directions collapse to two visible nest icons");
                float left=Mathf.Min(dots[0].rectTransform.anchoredPosition.x,dots[1].rectTransform.anchoredPosition.x);
                float right=Mathf.Max(dots[0].rectTransform.anchoredPosition.x,dots[1].rectTransform.anchoredPosition.x);
                float limit=(gm.Config.map.compassWidth-gm.Config.map.iconSize)*.5f;
                Assert.AreEqual(-limit,left,.1f); Assert.AreEqual(limit,right,.1f);
                foreach(Image dot in dots) foreach(Image mark in hud.Compass.IconRow.GetComponentsInChildren<Image>())
                    Assert.IsFalse(HudLayout.Overlaps(CanvasRect(dot.rectTransform,canvas),CanvasRect(mark.rectTransform,canvas)));
                string suffix=size.x+"x"+size.y;
                Color32[] masked=ReadAndSave("p8s2_compass_nests_"+suffix);
                RectMask2D mask=hud.Compass.Rect.GetComponent<RectMask2D>(); mask.enabled=false;
                yield return null; yield return null;
                Color32[] exposed=ReadPixels();
                Text[] numbers=hud.Compass.TickRow.GetComponentsInChildren<Text>();
                foreach(Text t in numbers) t.enabled=false;
                yield return null; yield return null; Color32[] hidden=ReadPixels();
                int ink=0,clipped=0,topClearance=size.y;
                Rect band=PixelRect(hud.Compass.TickRow,size);
                for(int y=Mathf.Max(0,Mathf.FloorToInt(band.yMin));y<size.y;y++)
                for(int x=Mathf.Max(0,Mathf.FloorToInt(band.xMin));x<Mathf.Min(size.x,Mathf.CeilToInt(band.xMax));x++)
                {
                    int p=y*size.x+x;
                    if(PixelDifference(exposed[p],hidden[p])<=35) continue;
                    ink++; topClearance=Math.Min(topClearance,size.y-1-y);
                    if(PixelDifference(masked[p],exposed[p])>35) clipped++;
                }
                foreach(Text t in numbers) t.enabled=true;
                mask.enabled=true;
                Assert.Greater(ink,0,"positive control: actual rendered numeric glyphs disappear when hidden");
                Assert.GreaterOrEqual(topClearance,Mathf.FloorToInt(gm.Config.map.compassTop*size.y/canvas.rect.height));
                Assert.AreEqual(0,clipped,"restoring the compass mask must retain every reference glyph pixel");
                Metric.Log("[P8COMPASS] "+suffix+" ink="+ink+" clipped="+clipped+" topPx="+topClearance+" nestDots="+dots.Length);
                if(size.x==1920)
                {
                    gm.MapUi.Open(); yield return null; yield return null;
                    Assert.IsTrue(gm.MapUi.View.NestIcon(nests[0]).gameObject.activeInHierarchy);
                    ReadAndSave("p8s2_map_discovered_nests_"+suffix);
                }
            }
            gm.MapUi.Open(); nests[0].TakeDamage(nests[0].Health); gm.MapUi.RefreshNow();
            Assert.IsNull(gm.MapUi.View.NestIcon(nests[0])); Assert.AreEqual(9,gm.MapMarkers.Entries.Count);
#else
            Assert.Fail("Actual game capture requires the Editor runner."); yield break;
#endif
        }
        static int PixelDifference(Color32 a,Color32 b) => Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b);

        Rect PixelRect(RectTransform rect,Vector2Int resolution)
        {
            RectTransform canvas=(RectTransform)hud.Canvas.transform; Rect result=CanvasRect(rect,canvas);
            return new Rect(result.x*resolution.x/canvas.rect.width,(canvas.rect.height-result.yMax)*resolution.y/canvas.rect.height,
                result.width*resolution.x/canvas.rect.width,result.height*resolution.y/canvas.rect.height);
        }
        Color32[] ReadPixels()
        {
            RenderTexture prior=RenderTexture.active; var texture=new Texture2D(target.width,target.height,TextureFormat.RGB24,false,false);
            try { RenderTexture.active=target; texture.ReadPixels(new Rect(0,0,target.width,target.height),0,0); texture.Apply(); return texture.GetPixels32(); }
            finally { RenderTexture.active=prior; Object.DestroyImmediate(texture); }
        }
        Color32[] ReadAndSave(string name)
        {
            string directory=Environment.GetEnvironmentVariable("METEOR_SHOT_DIR"); if(string.IsNullOrEmpty(directory)) directory=Path.Combine(Application.dataPath,"../TestResults/shots_p6s4");
            Directory.CreateDirectory(directory); string path=Path.Combine(directory,name+".png");
            RenderTexture prior=RenderTexture.active; var texture=new Texture2D(target.width,target.height,TextureFormat.RGB24,false,false);
            try
            {
                RenderTexture.active=target; texture.ReadPixels(new Rect(0,0,target.width,target.height),0,0); texture.Apply(); File.WriteAllBytes(path,texture.EncodeToPNG());
                Assert.IsTrue(texture.LoadImage(File.ReadAllBytes(path))); Assert.AreEqual(target.width,texture.width); Assert.AreEqual(target.height,texture.height);
                Color32[] pixels=texture.GetPixels32(); int visible=0; long sum=0;
                foreach(Color32 p in pixels) { if(Math.Max(p.r,Math.Max(p.g,p.b))>60) visible++; sum+=p.r+p.g+p.b; }
                Assert.Greater(visible,1000,"saved PNG is not blank"); Assert.Less(sum/(double)(pixels.Length*3),245,"not a white render failure");
                Debug.Log("[SHOT] "+name+": "+path); return pixels;
            }
            finally { RenderTexture.active=prior; Object.DestroyImmediate(texture); }
        }
        static int Different(Color32[] a,Color32[] b,Rect rect,int width,int height)
        {
            int count=0; for(int y=Mathf.Max(0,(int)rect.yMin);y<Mathf.Min(height,(int)rect.yMax);y++) for(int x=Mathf.Max(0,(int)rect.xMin);x<Mathf.Min(width,(int)rect.xMax);x++)
            { int i=y*width+x; if(Math.Abs(a[i].r-b[i].r)+Math.Abs(a[i].g-b[i].g)+Math.Abs(a[i].b-b[i].b)>35) count++; } return count;
        }
    }
}
