using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    public sealed class Phase6InventoryUiPlayTests
    {
        TestWorld world;
        GameManager gm;
        HudView hud;
        Camera camera;
        FakeInput input;
        IInputSource oldInput;
        float oldCapture, oldScale;
        int oldVsync, oldFps;
        bool globalsSaved, actualScene;
        RenderTexture target, automaticTarget;
        GameObject rendererObject;
        GameObject ownedAudioContext;
        InventoryController Ui => gm.InventoryUi;
        InventoryState Data => gm.Inventory;
        static readonly Vector2Int[] Resolutions =
        {
            new Vector2Int(1280, 720), new Vector2Int(1920, 1080), new Vector2Int(2560, 1440),
            new Vector2Int(1024, 768), new Vector2Int(2560, 1080), new Vector2Int(3440, 1440)
        };

        void SaveGlobals()
        {
            oldInput = GameInput.Source; oldCapture = Time.captureDeltaTime; oldScale = Time.timeScale;
            oldVsync = QualitySettings.vSyncCount; oldFps = Application.targetFrameRate; globalsSaved = true;
            input = new FakeInput(); GameInput.Source = input;
            Time.timeScale = 1; Time.captureDeltaTime = 1f / 60f;
        }
        IEnumerator Setup(Action<GameConfig> configure = null)
        {
            SaveGlobals();
            bool hasListener = false;
            foreach (AudioListener listener in Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
                if (listener.isActiveAndEnabled) { hasListener = true; break; }
            if (!hasListener)
            {
                // Provide real audio context before constructing any GameManager audio sources.
                ownedAudioContext = new GameObject("Inventory UI test audio context");
                ownedAudioContext.AddComponent<AudioListener>();
            }
            world = TestWorld.Create(configure, withPlayer: true);
            GameInput.Source = input; // TestWorld.ResetStatics restores the device source while constructing the world.
            gm = world.Gm; gm.Planet.RotationSpeedDeg = 0;
            camera = world.CreateCamera();
            if (ownedAudioContext != null) ownedAudioContext.transform.SetParent(camera.transform, false);
            var go = new GameObject("Inventory UI test HUD"); world.Track(go); hud = go.AddComponent<HudView>();
            yield return null; yield return null;
            gm.enabled = false; Ui.RefreshNow();
            Assert.IsNotNull(Ui.Canvas); Assert.AreSame(hud.Canvas, Ui.Canvas);
        }
        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if (input != null) { input.FireHeld = false; input.FirePressed = false; input.InventoryPressed = false; input.Move = Vector2.zero; }
            if (gm != null) { gm.Settings?.Close(); gm.InventoryUi?.Close(); }
            if (rendererObject != null) Object.DestroyImmediate(rendererObject);
            if (camera != null) camera.targetTexture = null;
            Release(target); Release(automaticTarget);
            world?.Dispose(); world = null;
            if (ownedAudioContext != null) Object.DestroyImmediate(ownedAudioContext);
            if (actualScene) yield return GameSceneDecor.UnloadGameScene();
            if (globalsSaved)
            {
                GameInput.Source = oldInput; Time.captureDeltaTime = oldCapture; Time.timeScale = oldScale;
                QualitySettings.vSyncCount = oldVsync; Application.targetFrameRate = oldFps;
            }
        }

        [UnityTest]
        public IEnumerator ActualIKey_WorksWithAnAlreadyUnlockedCursor_TimeContinues_AndSettingsReuseOneEventSystem()
        {
            yield return Setup();
            var cursor = new FakeCursor { LockState = CursorLockMode.None, Visible = true };
            gm.CursorControl = cursor; gm.CursorLockEnabled = true; gm.enabled = true;
            double start = gm.PlayTime;
            input.InventoryPressed = true; yield return null; input.InventoryPressed = false;
            Assert.IsTrue(Ui.IsOpen); Assert.IsTrue(gm.ModalOpen); Assert.AreEqual(CursorLockMode.None, cursor.LockState);
            Assert.AreEqual(1f, Time.timeScale); Assert.IsFalse(gm.PlayerControlActive);
            EventSystem events = EventSystem.current; Assert.IsNotNull(events);
            for (int frame = 0; frame < 4; frame++) yield return null;
            Assert.Greater(gm.PlayTime, start + .04, "the bag is a modal input surface, while game time continues");
            input.SettingsPressed = true; yield return null; input.SettingsPressed = false;
            Assert.IsFalse(Ui.IsOpen); Assert.IsTrue(gm.Settings.IsOpen); Assert.AreEqual(0f, Time.timeScale);
            Assert.AreSame(events, EventSystem.current);
            yield return null;
            input.SettingsPressed = true; yield return null; input.SettingsPressed = false;
            Assert.IsFalse(gm.Settings.IsOpen); Assert.AreEqual(1f, Time.timeScale);
            Assert.AreSame(events, EventSystem.current); Assert.IsTrue(events.isActiveAndEnabled);
            yield return null;
            input.InventoryPressed = true; yield return null; input.InventoryPressed = false;
            Assert.IsTrue(Ui.IsOpen); yield return null;
            input.UnlockCursorPressed = true; yield return null; input.UnlockCursorPressed = false;
            Assert.IsFalse(Ui.IsOpen); Assert.IsFalse(gm.ModalOpen);
            Assert.AreEqual(CursorLockMode.None, cursor.LockState); Assert.IsTrue(cursor.Visible);
            Assert.AreEqual(1, Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Length);
        }

        [UnityTest]
        public IEnumerator PointerDrag_MovesActualItems_ShiftMovesThemBack_AndAChangedVersionCancelsTheGhost()
        {
            yield return Setup(); Drain(); Assert.IsTrue(Data.TryAdd(ItemId.Wood, 499));
            Ui.Open(); Ui.RefreshNow();
            SlotRef source = Find(ItemId.Wood), destination = new SlotRef(InventoryArea.Hotbar, 2);
            InventorySlot from = Ui.View.SlotAt(source), to = Ui.View.SlotAt(destination);
            var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            Assert.AreNotEqual(GraphicsDeviceType.Null, SystemInfo.graphicsDeviceType);
            target = MakeTarget(Screen.width, Screen.height);
            camera.targetTexture = target; camera.enabled = true; hud.AttachToCamera(camera);
            hud.RefreshNow(); Canvas.ForceUpdateCanvases();
            int openingVersion = Data.Version;
            yield return null; yield return null; // Native graphic depth is assigned by a real camera render, not ForceUpdateCanvases alone in batch.
            Assert.AreEqual(openingVersion, Data.Version);
            Assert.GreaterOrEqual(from.GetComponent<Image>().depth, 0);
            Assert.GreaterOrEqual(to.GetComponent<Image>().depth, 0);
            AssertTopSlot(from, pointer); AssertTopSlot(to, pointer);
            int version = Data.Version;
            ExecuteEvents.Execute(from.gameObject, pointer, ExecuteEvents.beginDragHandler);
            Assert.IsTrue(Ui.IsDragging); Assert.IsTrue(Ui.View.GhostVisible); Assert.AreEqual(version, Data.Version);
            Assert.AreEqual(new ItemStack(ItemId.Wood, 499), Data.GetSlot(source), "drag start never removes authoritative contents");
            yield return null; yield return null;
            Assert.AreEqual(version, Data.Version, "rendering the live drag ghost never changes authoritative contents");
            Assert.AreEqual(new ItemStack(ItemId.Wood, 499), Data.GetSlot(source));
            Assert.IsTrue(Ui.View.GhostVisible);
            Image ghostGraphic = hud.Canvas.transform.Find("InventoryDragGhost").GetComponent<Image>();
            Assert.GreaterOrEqual(ghostGraphic.depth, 0, "the ghost itself has actually rendered before proving it does not block the target");
            AssertTopSlot(to, pointer); // The live ghost does not intercept the drop destination.
            ExecuteEvents.Execute(to.gameObject, pointer, ExecuteEvents.dropHandler);
            ExecuteEvents.Execute(from.gameObject, pointer, ExecuteEvents.endDragHandler);
            Assert.IsFalse(Ui.IsDragging); Assert.IsFalse(Ui.View.GhostVisible);
            Assert.IsTrue(Data.GetSlot(source).IsEmpty); Assert.AreEqual(new ItemStack(ItemId.Wood, 499), Data.GetSlot(destination));
            Assert.AreEqual("499", to.CountText.text);
            input.ShiftHeld = true; ExecuteEvents.Execute(to.gameObject, pointer, ExecuteEvents.pointerClickHandler); input.ShiftHeld = false;
            Assert.IsTrue(Data.GetSlot(destination).IsEmpty); Assert.AreEqual(499, Data.Count(ItemId.Wood));
            source = Find(ItemId.Wood); from = Ui.View.SlotAt(source);
            ExecuteEvents.Execute(from.gameObject, pointer, ExecuteEvents.beginDragHandler);
            Assert.IsTrue(Ui.IsDragging);
            Assert.IsTrue(gm.Wallet.TrySpendNormally(new ResourceCost(1, 0)));
            Ui.RefreshNow(); Assert.IsFalse(Ui.IsDragging); Assert.IsFalse(Ui.View.GhostVisible);
            Assert.IsFalse(Ui.DropOn(destination)); Assert.AreEqual(498, Data.Count(ItemId.Wood));
            Assert.IsTrue(Data.GetSlot(destination).IsEmpty, "an old drag cannot commit after automatic payment changes contents");
        }

        [UnityTest]
        public IEnumerator DestroyingTheHudFirst_IsSafeDuringDrag_AndANewHudCanAttachBeforeControllerCleanup()
        {
            yield return Setup();
            Ui.Open();
            Assert.IsTrue(Ui.BeginDrag(new SlotRef(InventoryArea.Hotbar, 0)));
            InventoryView first = Ui.View; InventoryState inventory = Data;
            Assert.IsTrue(first.GhostVisible);
            int version = inventory.Version;
            Object.DestroyImmediate(hud.gameObject); hud = null;
            Assert.IsFalse(first.IsAlive);
            Assert.DoesNotThrow(() =>
            {
                first.HideGhost(); first.SetOpen(false); first.Refresh(inventory, false, true);
                first.Destroy(); first.Destroy(); Ui.CancelDrag(); Ui.Close(); Ui.RefreshNow();
            });
            Assert.IsFalse(Ui.IsDragging); Assert.IsFalse(Ui.IsOpen); Assert.IsNull(Ui.Canvas);
            Assert.AreEqual(version, inventory.Version);
            Assert.AreEqual(new ItemStack(ItemId.Pistol, 1), inventory.GetSlot(new SlotRef(InventoryArea.Hotbar, 0)));
            var replacement = new GameObject("Replacement inventory HUD"); world.Track(replacement);
            hud = replacement.AddComponent<HudView>();
            yield return null; yield return null;
            Assert.IsNotNull(Ui.Canvas); Assert.AreSame(hud.Canvas, Ui.Canvas);
            Assert.AreNotSame(first, Ui.View); Assert.IsTrue(Ui.View.IsAlive);
            Ui.Open(); Assert.IsTrue(Ui.BeginDrag(new SlotRef(InventoryArea.Hotbar, 1)));
            Object.DestroyImmediate(hud.gameObject); hud = null;
            Assert.DoesNotThrow(() => { Ui.enabled = false; Ui.enabled = true; Ui.Close(); Ui.RefreshNow(); });
            Assert.IsFalse(Ui.IsOpen); Assert.IsFalse(Ui.IsDragging); Assert.AreEqual(version, inventory.Version);
            yield return null;
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator RealSelectionUsesTheMovedTool_BuildMenuOwnsNumbersAndWheel_AndResourcesMeanNoTool()
        {
            yield return Setup();
            var gather = gm.Player.GetComponent<GatheringController>();
            Assert.AreEqual(HeldTool.Pistol, gather.Tool);
            Assert.IsTrue(Data.TryMoveOrMergeOrSwap(new SlotRef(InventoryArea.Hotbar, 1), new SlotRef(InventoryArea.Hotbar, 5)));
            input.NumberPressed = 6; Ui.HandleInput(); input.NumberPressed = 0;
            Assert.AreEqual(5, Data.SelectedIndex); Assert.AreEqual(HeldTool.Gather, gather.Tool);
            var build = gm.Player.GetComponent<BuildController>(); build.OpenMenu();
            input.NumberPressed = 2; input.Scroll = -1; Ui.HandleInput();
            Assert.AreEqual(5, Data.SelectedIndex, "the existing construction menu owns both input channels");
            build.CloseMenu(); input.BuildMenuPressed = true; Ui.HandleInput();
            Assert.AreEqual(5, Data.SelectedIndex, "the B edge itself has construction priority before BuildController.Update");
            input.BuildMenuPressed = false; input.NumberPressed = 0; input.Scroll = 0;
            Ui.SelectHotbar(2); Assert.AreEqual(HeldTool.None, gather.Tool);
            Assert.IsTrue(Data.TryAdd(ItemId.Ore, 1));
            Assert.IsTrue(Data.TryMoveOrMergeOrSwap(Find(ItemId.Ore), new SlotRef(InventoryArea.Hotbar, 2)));
            Assert.AreEqual(HeldTool.None, gather.Tool);
            gather.SelectTool(HeldTool.Gather); Assert.AreEqual(5, Data.SelectedIndex);
            Assert.AreEqual(HeldTool.Gather, gather.Tool);
            yield return null;
            Assert.IsTrue(gather.ToolVisual.activeSelf);
            Ui.SelectHotbar(2); yield return null;
            Assert.IsFalse(gather.ToolVisual.activeSelf, "a selected resource never renders the gathering tool");
        }

        [UnityTest]
        public IEnumerator ClosingWhileMouseHeld_BlocksToolUntilRelease_WithoutDelayingWalking()
        {
            yield return Setup();
            gm.CursorLockEnabled = false;
            PistolWeapon pistol = gm.Player.GetComponent<PistolWeapon>();
            Ui.Open(); input.FireHeld = true; Ui.Close();
            Assert.IsTrue(Ui.BlocksToolAction); Assert.IsFalse(gm.PlayerControlActive, "the explicit frame latch also covers unlocked-cursor fixtures");
            int shots = pistol.ShotsFired; Vector3 before = gm.Player.transform.position;
            input.Move = Vector2.up; yield return null; yield return null; input.Move = Vector2.zero;
            Assert.IsTrue(gm.PlayerControlActive); Assert.Greater(Vector3.Distance(before, gm.Player.transform.position), .01f);
            Assert.AreEqual(shots, pistol.ShotsFired); Assert.IsTrue(Ui.BlocksToolAction);
            input.FireHeld = false; Ui.HandleInput(); yield return null;
            Assert.IsFalse(Ui.BlocksToolAction);
            input.FireHeld = true; yield return null; input.FireHeld = false;
            Assert.Greater(pistol.ShotsFired, shots, "a real new press after release can fire normally");
        }

        [UnityTest]
        public IEnumerator CustomSlotCountsUseWindows_AndFixtureCapacityDoesNotCreateThousandsOfViews()
        {
            yield return Setup(c => { c.inventory.storageSlots = 35; c.inventory.hotbarSlots = 12; });
            Assert.AreEqual(39, Ui.View.SlotViewCount);
            Drain(); Assert.IsTrue(Data.TryAdd(ItemId.Wood, 10));
            Assert.IsTrue(Data.TryMoveOrMergeOrSwap(Find(ItemId.Wood), new SlotRef(InventoryArea.Storage, 34)));
            Ui.Open(); Ui.View.SetStoragePage(1);
            InventorySlot last = Ui.View.SlotAt(new SlotRef(InventoryArea.Storage, 34));
            Assert.IsNotNull(last); Assert.AreEqual("10", last.CountText.text);
            Ui.SelectHotbar(10); Ui.RefreshNow();
            Assert.IsNotNull(Ui.View.SlotAt(new SlotRef(InventoryArea.Hotbar, 10)));
            Assert.AreEqual("2", Ui.View.SlotAt(new SlotRef(InventoryArea.Hotbar, 10)).KeyText.text);
            Data.EnsureStorageCapacityForFixture(new ResourceCost(1000000, 0)); Ui.RefreshNow();
            Assert.Greater(Data.StorageCount, 1000); Assert.AreEqual(39, Ui.View.SlotViewCount);
            Assert.AreEqual(new ItemStack(ItemId.Wood, 10), Data.GetSlot(new SlotRef(InventoryArea.Storage, 34)));
        }

        [UnityTest]
        public IEnumerator WarmOpenAndClosedViews_HaveNoAllocationOrSlotTextRewrites_AfterPositiveControl()
        {
            yield return Setup();
            object[] retained = new object[200];
            long positive = HudAllocationPlayTests.MeasureMinBytes(1, () => { for (int i = 0; i < retained.Length; i++) retained[i] = new byte[1024]; });
            Assert.Greater(positive, 150 * 1024); GC.KeepAlive(retained);
            Action refresh = () => { Ui.RefreshNow(); hud.RefreshNow(); hud.RefreshMarkersNow(); };
            foreach (bool open in new[] { false, true })
            {
                if (open) Ui.Open(); else Ui.Close();
                for (int i = 0; i < 20; i++) refresh();
                int writes = Ui.View.TextWriteCount;
                Assert.AreEqual(0L, HudAllocationPlayTests.MeasureMinBytes(1000, refresh));
                Assert.AreEqual(writes, Ui.View.TextWriteCount);
                Metric.Log("P6 Inventory stable open=" + open + ": positive=" + positive + "B, 1000 updates=0B, slot rewrites0");
            }
        }

        [UnityTest]
        public IEnumerator ActualOpenModalAndAllSlots_FitSixResolutions_WithoutOverlappingRetainedHud()
        {
            yield return Setup(); Ui.Open();
            foreach (Vector2Int resolution in Resolutions)
            {
                camera.targetTexture = null;
                Release(target); target = new RenderTexture(resolution.x, resolution.y, 24); target.Create();
                camera.targetTexture = target; hud.AttachToCamera(camera);
                yield return null; yield return null; yield return null;
                Ui.RefreshNow(); hud.RefreshNow(); Canvas.ForceUpdateCanvases();
                Vector2 size = ((RectTransform)hud.Canvas.transform).rect.size;
                Vector2 expected = HudLayout.CanvasSize(resolution.x, resolution.y);
                Assert.AreEqual(expected.x, size.x, .6); Assert.AreEqual(expected.y, size.y, .6);
                var panels = new List<NamedRect>();
                foreach (string name in new[] { "TopLeft", "TopCenter", "TopRight", "Status", "BottomLeft", "Vitals", "Hotbar", "Inventory", "Toast" })
                {
                    RectTransform panel = (RectTransform)hud.Canvas.transform.Find(name);
                    Assert.IsTrue(panel.gameObject.activeInHierarchy);
                    Rect rect = CanvasRect(panel); Assert.IsTrue(HudLayout.Inside(rect, size), resolution + " " + name);
                    panels.Add(new NamedRect(name, rect));
                }
                foreach (string name in new[] { "Target", "Crosshair", "BuildMenu" }) Assert.IsFalse(hud.Canvas.transform.Find(name).gameObject.activeSelf);
                Assert.AreEqual(string.Empty, hud.PromptContent);
                for (int i = 0; i < panels.Count; i++) for (int j = i + 1; j < panels.Count; j++)
                    Assert.IsFalse(HudLayout.Overlaps(panels[i].Rect, panels[j].Rect), resolution + " " + panels[i].Name + "/" + panels[j].Name);
                foreach (InventoryArea area in new[] { InventoryArea.Storage, InventoryArea.Hotbar })
                for (int i = 0; i < (area == InventoryArea.Storage ? 30 : 9); i++)
                {
                    InventorySlot slot = Ui.View.SlotAt(new SlotRef(area, i)); Assert.IsNotNull(slot);
                    Assert.IsTrue(HudLayout.Inside(CanvasRect(slot.Rect), size));
                    Assert.LessOrEqual(slot.CountText.preferredWidth, slot.CountText.rectTransform.rect.width + .1);
                    Assert.LessOrEqual(slot.NameText.preferredWidth, slot.NameText.rectTransform.rect.width + .1);
                    Assert.IsFalse(slot.Icon.raycastTarget); Assert.IsFalse(slot.CountText.raycastTarget); Assert.IsFalse(slot.NameText.raycastTarget);
                }
            }
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator CaptureActualGameInventory_WithRealSpritesDragAndCanvasPixelControls()
        {
#if UNITY_EDITOR
            SaveGlobals(); QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            Assert.AreNotEqual(GraphicsDeviceType.Null, SystemInfo.graphicsDeviceType);
            actualScene = true;
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(GameSceneDecor.GameScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null; yield return null;
            gm = GameManager.Instance; hud = Object.FindFirstObjectByType<HudView>(); camera = gm.MainCamera;
            GameInput.Source = input;
            Assert.IsNotNull(hud); Assert.IsNotNull(gm.Headquarters); Assert.IsTrue(gm.Resources.isActiveAndEnabled);
            gm.Dev.LockForAutomation(); GameSceneDecor.StopCombat(gm);
            gm.CursorLockEnabled = false; gm.Planet.RotationSpeedDeg = 0;
            double beforeOpen = gm.PlayTime;
            input.InventoryPressed = true; yield return null; input.InventoryPressed = false;
            for (int frame = 0; frame < 4; frame++) yield return null;
            Assert.IsTrue(Ui.IsOpen); Assert.Greater(gm.PlayTime, beforeOpen);
            foreach (ItemId id in new[] { ItemId.Pistol, ItemId.GatherTool, ItemId.Wood, ItemId.Ore }) Assert.IsNotNull(Data.GetDefinition(id).icon);
            SlotRef wood = Find(ItemId.Wood), destination = new SlotRef(InventoryArea.Hotbar, 3);
            var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            ExecuteEvents.Execute(Ui.View.SlotAt(wood).gameObject, pointer, ExecuteEvents.beginDragHandler);
            ExecuteEvents.Execute(Ui.View.SlotAt(destination).gameObject, pointer, ExecuteEvents.dropHandler);
            ExecuteEvents.Execute(Ui.View.SlotAt(destination).gameObject, pointer, ExecuteEvents.pointerClickHandler);
            Assert.AreEqual(ItemId.Wood, Data.GetSlot(destination).Id); Assert.AreEqual(3, Data.SelectedIndex);
            Assert.AreEqual(HeldTool.None, gm.Player.GetComponent<GatheringController>().Tool);
            gm.Sim.ForceDriver = true; Time.timeScale = 0; gm.Sim.BeginFrame();
            target = MakeTarget(1920, 1080); automaticTarget = MakeTarget(1920, 1080);
            camera.targetTexture = automaticTarget; camera.enabled = true; hud.AttachToCamera(camera);
            rendererObject = new GameObject("Inventory actual-scene capture renderer");
            var probe = rendererObject.AddComponent<IndependentShowcaseRenderProbe>(); probe.Camera = camera; probe.Destination = target;
            for (int frame = 0; frame < 200; frame++) yield return null;
            Assert.Greater(gm.Resources.DrawCallsLastFrame, 0); Assert.AreEqual(39, Ui.View.SlotViewCount);
            foreach (Vector2Int resolution in new[] { new Vector2Int(1920, 1080), new Vector2Int(3440, 1440) })
            {
                camera.targetTexture = null; probe.Destination = null;
                Release(target); Release(automaticTarget); target = MakeTarget(resolution.x, resolution.y); automaticTarget = MakeTarget(resolution.x, resolution.y);
                camera.targetTexture = automaticTarget; probe.Destination = target;
                yield return null; yield return null; Ui.RefreshNow(); hud.RefreshNow(); Canvas.ForceUpdateCanvases();
                string name = "p6s3_inventory_" + resolution.x + "x" + resolution.y;
                Color32[] on = SavePng(name);
                hud.Canvas.enabled = false; yield return null; yield return null;
                Color32[] off = SavePng(name + "_canvas_off"); hud.Canvas.enabled = true;
                int changed = 0;
                for (int i = 0; i < on.Length; i++) if (Math.Abs(on[i].r - off[i].r) + Math.Abs(on[i].g - off[i].g) + Math.Abs(on[i].b - off[i].b) > 35) changed++;
                Assert.Greater(changed, 10000, "the saved real Canvas/slots contribute actual raster pixels");
                int bagPixels = ChangedPanel(on, off, Ui.StorageRect), hotbarPixels = ChangedPanel(on, off, Ui.HotbarRect);
                Assert.Greater(bagPixels, 5000, "the actual bag panel/slots appear inside their projected PNG bounds");
                Assert.Greater(hotbarPixels, 1000, "the actual nine-slot bar appears inside its projected PNG bounds");
                Metric.Log(name + " actual Game/Sprite/drag proof: Canvas pixels=" + changed + ", bag/hotbar=" + bagPixels + "/" + hotbarPixels + ", selectedWood=" + Data.GetSlot(destination).Count
                    + ", view39; time-continued input was checked before freezing this controlled screenshot");
            }
#else
            Assert.Fail("Actual Game inventory capture requires Editor PlayMode."); yield break;
#endif
        }

        void Drain() => Assert.IsTrue(gm.Wallet.TrySpendNormally(gm.Wallet.Balance));
        void AssertTopSlot(InventorySlot slot, PointerEventData pointer)
        {
            Assert.IsNotNull(slot); Assert.IsNotNull(EventSystem.current);
            Camera eventCamera = Ui.Canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : Ui.Canvas.worldCamera;
            pointer.position = RectTransformUtility.WorldToScreenPoint(eventCamera, slot.Rect.TransformPoint(slot.Rect.rect.center));
            var hits = new List<RaycastResult>(); EventSystem.current.RaycastAll(pointer, hits);
            LogRaycastPreconditions(slot, pointer, hits, eventCamera);
            Assert.Greater(hits.Count, 0, slot.Address.Area + " slot is reachable through the actual GraphicRaycaster");
            Assert.AreSame(slot, hits[0].gameObject.GetComponentInParent<InventorySlot>(),
                "the top raycast hit is the actual slot, rather than a blocking veil, icon, or drag ghost");
        }
        void LogRaycastPreconditions(InventorySlot slot, PointerEventData pointer, List<RaycastResult> hits, Camera eventCamera)
        {
            Canvas canvas = Ui.Canvas;
            Image background = slot.GetComponent<Image>();
            GraphicRaycaster raycaster = canvas.GetComponent<GraphicRaycaster>();
            IList<Graphic> graphics = GraphicRegistry.GetGraphicsForCanvas(canvas);
            IList<Graphic> raycastGraphics = GraphicRegistry.GetRaycastableGraphicsForCanvas(canvas);
            var corners = new Vector3[4]; slot.Rect.GetWorldCorners(corners);
            string hitNames = string.Empty;
            for (int i = 0; i < hits.Count; i++)
                hitNames += (i == 0 ? "" : ";") + hits[i].gameObject.name + "/depth=" + hits[i].depth + "/module=" + hits[i].module.GetType().Name;
            Debug.Log("[P6INV_RAYCAST_DIAG] frame=" + Time.frameCount + " area/index=" + slot.Address.Area + "/" + slot.Address.Index
                + " slotActive=" + slot.isActiveAndEnabled + " slotRect=" + slot.Rect.rect + " worldBL=" + corners[0] + " worldTR=" + corners[2]
                + " screenPoint=" + pointer.position + " pointerDisplay=" + pointer.displayIndex + " Screen=" + Screen.width + "x" + Screen.height
                + " canvasEnabled=" + canvas.enabled + " canvasActive=" + canvas.isActiveAndEnabled + " renderMode=" + canvas.renderMode
                + " scale=" + canvas.scaleFactor + " pixelRect=" + canvas.pixelRect + " displaySize=" + canvas.renderingDisplaySize
                + " canvasRect=" + ((RectTransform)canvas.transform).rect + " targetDisplay=" + canvas.targetDisplay
                + " bgEnabled=" + background.isActiveAndEnabled + " bgCanvasSame=" + (background.canvas == canvas)
                + " bgDepth=" + background.depth + " bgCull=" + background.canvasRenderer.cull + " bgRaycastTarget=" + background.raycastTarget
                + " graphicsCount/contains=" + graphics.Count + "/" + graphics.Contains(background)
                + " raycastRegistryCount/contains=" + raycastGraphics.Count + "/" + raycastGraphics.Contains(background)
                + " rectangleContains=" + RectTransformUtility.RectangleContainsScreenPoint(slot.Rect, pointer.position, eventCamera)
                + " graphicRaycast=" + background.Raycast(pointer.position, eventCamera)
                + " raycasterActive=" + (raycaster != null && raycaster.isActiveAndEnabled)
                + " raycasterRegistered=" + (raycaster != null && RaycasterManager.GetRaycasters().Contains(raycaster))
                + " eventCamera=" + (eventCamera != null ? eventCamera.name : "null")
                + " raycasterEventCamera=" + (raycaster != null && raycaster.eventCamera != null ? raycaster.eventCamera.name : "null")
                + " eventSystemActive=" + EventSystem.current.isActiveAndEnabled + " hits=" + hits.Count + " hitNames=" + hitNames);
        }
        SlotRef Find(ItemId id)
        {
            for (int i = 0; i < Data.StorageCount; i++) if (Data.GetSlot(new SlotRef(InventoryArea.Storage, i)).Id == id) return new SlotRef(InventoryArea.Storage, i);
            Assert.Fail("Expected actual storage item " + id); return default;
        }
        Rect CanvasRect(RectTransform panel)
        {
            RectTransform canvas = (RectTransform)hud.Canvas.transform; var corners = new Vector3[4]; panel.GetWorldCorners(corners);
            Vector3 min = canvas.InverseTransformPoint(corners[0]), max = canvas.InverseTransformPoint(corners[2]);
            return Rect.MinMaxRect(min.x - canvas.rect.xMin, canvas.rect.yMax - max.y, max.x - canvas.rect.xMin, canvas.rect.yMax - min.y);
        }
        static RenderTexture MakeTarget(int width, int height)
        { var result = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); result.Create(); return result; }
        static void Release(RenderTexture texture)
        { if (texture != null) { if (RenderTexture.active == texture) RenderTexture.active = null; texture.Release(); Object.DestroyImmediate(texture); } }
        Color32[] SavePng(string name)
        {
            string directory = Environment.GetEnvironmentVariable("METEOR_SHOT_DIR");
            if (string.IsNullOrEmpty(directory)) directory = Path.Combine(Application.dataPath, "..", "TestResults", "shots_p6s3_inventory");
            Directory.CreateDirectory(directory); string path = Path.Combine(directory, name + ".png");
            RenderTexture previous = RenderTexture.active;
            var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false, false);
            try
            {
                RenderTexture.active = target; image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); image.Apply();
                File.WriteAllBytes(path, image.EncodeToPNG()); Assert.IsTrue(image.LoadImage(File.ReadAllBytes(path)));
                Assert.AreEqual(target.width, image.width); Assert.AreEqual(target.height, image.height);
                Color32[] pixels = image.GetPixels32(); int nonblank = 0;
                foreach (Color32 p in pixels) if (Math.Max(p.r, Math.Max(p.g, p.b)) > 60) nonblank++;
                Assert.Greater(nonblank, 1000); Debug.Log("[SHOT] " + name + ": " + path); return pixels;
            }
            finally { RenderTexture.active = previous; Object.DestroyImmediate(image); }
        }
        int ChangedPanel(Color32[] on, Color32[] off, RectTransform panel)
        {
            Rect rect = CanvasRect(panel); Vector2 size = ((RectTransform)hud.Canvas.transform).rect.size;
            int left = Mathf.Clamp(Mathf.FloorToInt(rect.xMin / size.x * target.width), 0, target.width);
            int right = Mathf.Clamp(Mathf.CeilToInt(rect.xMax / size.x * target.width), 0, target.width);
            int bottom = Mathf.Clamp(Mathf.FloorToInt((size.y - rect.yMax) / size.y * target.height), 0, target.height);
            int top = Mathf.Clamp(Mathf.CeilToInt((size.y - rect.yMin) / size.y * target.height), 0, target.height);
            int changed = 0;
            for (int y = bottom; y < top; y++) for (int x = left; x < right; x++)
            {
                int i = y * target.width + x;
                if (Math.Abs(on[i].r - off[i].r) + Math.Abs(on[i].g - off[i].g) + Math.Abs(on[i].b - off[i].b) > 35) changed++;
            }
            return changed;
        }
    }
}
