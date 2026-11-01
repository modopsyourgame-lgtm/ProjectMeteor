using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    public sealed class Phase6MapInputPlayTests
    {
        TestWorld world;
        FakeInput input;
        FakeCursor cursor;
        GameObject ownedAudio;
        IInputSource oldInput;
        float oldCapture, oldScale;
        GameManager Gm => world.Gm;

        [UnitySetUp]
        public IEnumerator Create()
        {
            oldInput = GameInput.Source; oldCapture = Time.captureDeltaTime; oldScale = Time.timeScale;
            Time.timeScale = 1; Time.captureDeltaTime = 1f / 128;
            bool hasListener = false;
            foreach (AudioListener listener in Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
                if (listener.isActiveAndEnabled) { hasListener = true; break; }
            if (!hasListener) ownedAudio = new GameObject("Map input audio context", typeof(AudioListener));
            world = TestWorld.Create(withPlayer: true);
            world.Planet.RotationSpeedDeg = 0;
            Gm.Dev.LockForAutomation();
            input = new FakeInput(); GameInput.Source = input;
            cursor = new FakeCursor { LockState = CursorLockMode.Locked, Visible = false };
            Gm.CursorControl = cursor; Gm.CursorLockEnabled = true;
            Camera camera = world.CreateCamera();
            if (ownedAudio != null) ownedAudio.transform.SetParent(camera.transform, false);
            var go = new GameObject("Map input HUD"); world.Track(go); go.AddComponent<HudView>();
            yield return null; yield return null;
            Assert.IsNotNull(Gm.MapUi.View);
            Assert.IsTrue(Gm.PlayerControlActive);
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            GameInput.Source = new FakeInput();
            world?.Dispose(); world = null;
            if (ownedAudio != null) Object.DestroyImmediate(ownedAudio);
            ownedAudio = null;
            GameInput.Source = oldInput; Time.captureDeltaTime = oldCapture; Time.timeScale = oldScale;
            yield return null;
        }

        [UnityTest]
        public IEnumerator MAndEscUseActualInput_PreserveCursor_AndKeepGameTimeRunning()
        {
            var rig = Gm.Player.GetComponent<PlayerCameraRig>();
            float pitch = rig.Pitch;
            Quaternion orientation = Gm.Player.transform.rotation;
            double before = Gm.PlayTime;
            input.MapPressed = true; yield return null; input.MapPressed = false;
            Assert.IsTrue(Gm.MapUi.IsOpen); Assert.IsTrue(Gm.ModalOpen);
            Assert.AreEqual(1f, Time.timeScale);
            Assert.AreEqual(CursorLockMode.None, cursor.LockState); Assert.IsTrue(cursor.Visible);
            input.Look = new Vector2(50, 70);
            for (int i = 0; i < 6; i++) yield return null;
            input.Look = Vector2.zero;
            Assert.Greater(Gm.PlayTime, before);
            Assert.AreEqual(pitch, rig.Pitch); Assert.Less(Quaternion.Angle(orientation, Gm.Player.transform.rotation), .001f);
            Assert.IsFalse(Gm.PlayerControlActive);
            input.UnlockCursorPressed = true; yield return null; input.UnlockCursorPressed = false;
            Assert.IsFalse(Gm.MapUi.IsOpen); Assert.IsFalse(Gm.ModalOpen);
            Assert.AreEqual(CursorLockMode.Locked, cursor.LockState); Assert.IsFalse(cursor.Visible);
            Assert.IsFalse(Gm.InputLive, "closing UI frame is consumed even with a locked cursor");
            yield return null;
            Assert.IsTrue(Gm.PlayerControlActive);

            Gm.UnlockCursor();
            input.MapPressed = true; yield return null; input.MapPressed = false;
            Assert.IsTrue(Gm.MapUi.IsOpen, "M also works from an already unlocked cursor");
            yield return null;
            input.MapPressed = true; yield return null; input.MapPressed = false;
            Assert.IsFalse(Gm.MapUi.IsOpen);
            Assert.AreEqual(CursorLockMode.None, cursor.LockState); Assert.IsTrue(cursor.Visible);
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator F10WinsOverM_SettingsPause_AndTheSharedEventSystemSurvivesClose()
        {
            input.MapPressed = true; yield return null; input.MapPressed = false;
            EventSystem shared = EventSystem.current;
            Assert.IsNotNull(shared); Assert.IsTrue(shared.isActiveAndEnabled);
            input.MapPressed = input.InventoryPressed = input.SettingsPressed = true;
            yield return null; input.MapPressed = input.InventoryPressed = input.SettingsPressed = false;
            Assert.IsTrue(Gm.Settings.IsOpen); Assert.IsFalse(Gm.MapUi.IsOpen); Assert.IsFalse(Gm.InventoryUi.IsOpen);
            Assert.IsTrue(Gm.ModalOpen); Assert.AreEqual(0, Time.timeScale);
            double paused = Gm.PlayTime;
            yield return null; yield return null;
            Assert.AreEqual(paused, Gm.PlayTime);
            input.UnlockCursorPressed = true; yield return null; input.UnlockCursorPressed = false;
            Assert.IsFalse(Gm.Settings.IsOpen); Assert.IsFalse(Gm.ModalOpen); Assert.AreEqual(1, Time.timeScale);
            Assert.AreSame(shared, EventSystem.current); Assert.IsTrue(shared.isActiveAndEnabled);
            input.MapPressed = true; yield return null; input.MapPressed = false;
            Assert.IsTrue(Gm.MapUi.IsOpen);
            Assert.AreSame(shared, EventSystem.current);
            Assert.AreEqual(1, Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Length);
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator MHasPriorityOverI_AndSuccessfulTransitionsCancelInventoryDragWithoutMovingItsItem()
        {
            SlotRef source = new SlotRef(InventoryArea.Hotbar, 1);
            ItemStack original = Gm.Inventory.GetSlot(source);
            Assert.AreEqual(new ItemStack(ItemId.GatherTool, 1), original);
            input.MapPressed = input.InventoryPressed = true;
            yield return null; input.MapPressed = input.InventoryPressed = false;
            Assert.IsTrue(Gm.MapUi.IsOpen); Assert.IsFalse(Gm.InventoryUi.IsOpen);
            Assert.IsTrue(Gm.ModalOpen); Assert.IsFalse(Gm.InputLive);

            input.InventoryPressed = true; yield return null; input.InventoryPressed = false;
            Assert.IsTrue(Gm.InventoryUi.IsOpen); Assert.IsFalse(Gm.MapUi.IsOpen);
            Assert.IsTrue(Gm.InventoryUi.BeginDrag(source)); Assert.IsTrue(Gm.InventoryUi.IsDragging);
            input.MapPressed = true; yield return null; input.MapPressed = false;
            Assert.IsTrue(Gm.MapUi.IsOpen); Assert.IsFalse(Gm.InventoryUi.IsOpen);
            Assert.IsFalse(Gm.InventoryUi.IsDragging);
            Assert.AreEqual(original, Gm.Inventory.GetSlot(source), "switching a modal cancels the ghost rather than committing a move");

            input.MapPressed = input.InventoryPressed = true;
            yield return null; input.MapPressed = input.InventoryPressed = false;
            Assert.IsFalse(Gm.MapUi.IsOpen); Assert.IsFalse(Gm.InventoryUi.IsOpen, "the lower-priority I cannot reopen a modal on the M closing edge");
            Assert.IsFalse(Gm.ModalOpen); Assert.IsFalse(Gm.InputLive);
            yield return null; Assert.IsTrue(Gm.PlayerControlActive);
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator DirectOpenUsesTheSameExclusiveTransitions_AndAnUnavailableDestinationKeepsTheOtherModal()
        {
            SlotRef source = new SlotRef(InventoryArea.Hotbar, 1);
            ItemStack original = Gm.Inventory.GetSlot(source);
            Gm.InventoryUi.Open(); Assert.IsTrue(Gm.InventoryUi.IsOpen);
            Assert.IsTrue(Gm.InventoryUi.BeginDrag(source));
            Gm.MapUi.Open();
            Assert.IsTrue(Gm.MapUi.IsOpen); Assert.IsFalse(Gm.InventoryUi.IsOpen); Assert.IsFalse(Gm.InventoryUi.IsDragging);
            Gm.InventoryUi.Open();
            Assert.IsTrue(Gm.InventoryUi.IsOpen); Assert.IsFalse(Gm.MapUi.IsOpen);
            Assert.IsTrue(Gm.InventoryUi.BeginDrag(source));
            Gm.Settings.Open();
            Assert.IsTrue(Gm.Settings.IsOpen); Assert.IsFalse(Gm.MapUi.IsOpen); Assert.IsFalse(Gm.InventoryUi.IsOpen);
            Assert.IsFalse(Gm.InventoryUi.IsDragging); Assert.AreEqual(0, Time.timeScale);
            Gm.MapUi.Open(); Gm.InventoryUi.Open();
            Assert.IsTrue(Gm.Settings.IsOpen); Assert.IsFalse(Gm.MapUi.IsOpen); Assert.IsFalse(Gm.InventoryUi.IsOpen);
            Gm.Settings.Close(); Assert.AreEqual(1, Time.timeScale);

            Gm.InventoryUi.Open(); Assert.IsTrue(Gm.InventoryUi.BeginDrag(source));
            Gm.MapUi.enabled = false; Gm.MapUi.Open();
            Assert.IsTrue(Gm.InventoryUi.IsOpen); Assert.IsTrue(Gm.InventoryUi.IsDragging);
            Assert.IsFalse(Gm.MapUi.IsOpen); Assert.IsTrue(Gm.ModalOpen);
            Gm.MapUi.enabled = true; Gm.InventoryUi.Close();
            Gm.MapUi.Open(); Gm.InventoryUi.enabled = false; Gm.InventoryUi.Open();
            Assert.IsTrue(Gm.MapUi.IsOpen); Assert.IsFalse(Gm.InventoryUi.IsOpen); Assert.IsTrue(Gm.ModalOpen);
            Gm.InventoryUi.enabled = true;
            Assert.AreEqual(original, Gm.Inventory.GetSlot(source));
            yield return null;
            Assert.IsTrue(Gm.MapUi.IsOpen); Assert.AreEqual(1, Time.timeScale);
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator IWhilePilotingCannotCloseTheMap_AndActualFlightPhysicsContinueBehindIt()
        {
            Spaceship ship = HudShipTestUtil.BuildAndBoard(world, out _);
            Assert.IsTrue(Gm.Player.IsRiding); Assert.IsTrue(Gm.Ships.IsPiloting);
            input.InventoryPressed = true; yield return null; input.InventoryPressed = false;
            Assert.IsFalse(Gm.InventoryUi.IsOpen); Assert.IsFalse(Gm.ModalOpen);
            Assert.IsTrue(ship.AssistOn, "positive control: the default ship starts with braking assist enabled");
            input.AssistTogglePressed = true; yield return null; input.AssistTogglePressed = false;
            Assert.IsFalse(ship.AssistOn, "the actual X edge disables braking before the inertial-motion observation");

            Vector3 up = Gm.Planet.transform.TransformDirection(TestWorld.Dir(250, 20));
            Vector3 tangent = Vector3.Cross(up, Vector3.up).normalized;
            Assert.Greater(tangent.sqrMagnitude, .99f);
            ship.BeginFlight(Gm.Planet.CenterExact + DVec3.From(up) * (Gm.Planet.Radius + 100), tangent * 10, Quaternion.LookRotation(tangent, up));
            input.MapPressed = true; yield return null; input.MapPressed = false;
            Assert.IsTrue(Gm.MapUi.IsOpen); Assert.IsFalse(Gm.InventoryUi.IsOpen);
            MapView original = Gm.MapUi.View;
            DVec3 before = ship.Position; double time = Gm.PlayTime;
            input.InventoryPressed = true; yield return null; input.InventoryPressed = false;
            Gm.InventoryUi.Open();
            for (int frame = 0; frame < 32; frame++) yield return null;
            Assert.IsTrue(Gm.MapUi.IsOpen); Assert.IsFalse(Gm.InventoryUi.IsOpen);
            Assert.AreSame(original, Gm.MapUi.View); Assert.IsTrue(Gm.ModalOpen);
            Assert.IsTrue(Gm.Player.IsRiding); Assert.IsTrue(Gm.Ships.IsPiloting); Assert.IsFalse(ship.IsLanded);
            Assert.IsFalse(ship.AssistOn);
            Assert.Greater(Gm.PlayTime, time); Assert.Greater((ship.Position - before).Length, 1, "the real ship keeps its inertia while I is unavailable and M is open");
            Assert.AreEqual(1, Time.timeScale);
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator ActualNumberAndWheelInputSelectsTheHotbar_WhileBAndModalTransitionFramesKeepPriority()
        {
            BuildController build = Gm.Player.GetComponent<BuildController>();
            GatheringController gather = Gm.Player.GetComponent<GatheringController>();
            Assert.AreEqual(0, Gm.Inventory.SelectedIndex);
            input.NumberPressed = 2; input.Scroll = -1; yield return null;
            input.NumberPressed = 0; input.Scroll = 0;
            Assert.AreEqual(1, Gm.Inventory.SelectedIndex); Assert.AreEqual(HeldTool.Gather, gather.Tool);
            input.Scroll = -1; yield return null; input.Scroll = 0;
            Assert.AreEqual(2, Gm.Inventory.SelectedIndex); Assert.AreEqual(HeldTool.None, gather.Tool);
            input.Scroll = 1; yield return null; input.Scroll = 0;
            Assert.AreEqual(1, Gm.Inventory.SelectedIndex);

            input.BuildMenuPressed = true; input.NumberPressed = 2; yield return null;
            input.BuildMenuPressed = false; input.NumberPressed = 0;
            Assert.IsTrue(build.MenuOpen); Assert.AreEqual(BuildTool.Turret, build.Tool);
            Assert.AreEqual(1, Gm.Inventory.SelectedIndex, "B and the construction number cannot also select a hotbar slot");
            input.NumberPressed = 1; yield return null; input.NumberPressed = 0;
            Assert.AreEqual(BuildTool.Extractor, build.Tool); Assert.AreEqual(1, Gm.Inventory.SelectedIndex);
            input.Scroll = -1; yield return null; input.Scroll = 0;
            Assert.AreEqual(BuildTool.Turret, build.Tool); Assert.AreEqual(1, Gm.Inventory.SelectedIndex);
            input.BuildMenuPressed = true; input.NumberPressed = 9; yield return null;
            input.BuildMenuPressed = false; input.NumberPressed = 0;
            Assert.IsFalse(build.MenuOpen); Assert.AreEqual(1, Gm.Inventory.SelectedIndex, "the B closing edge still belongs to construction");

            input.NumberPressed = 9; yield return null; input.NumberPressed = 0;
            Assert.AreEqual(8, Gm.Inventory.SelectedIndex); Assert.AreEqual(HeldTool.None, gather.Tool);
            input.MapPressed = true; input.NumberPressed = 2; input.Scroll = -1; yield return null;
            input.MapPressed = false; input.NumberPressed = 0; input.Scroll = 0;
            Assert.IsTrue(Gm.MapUi.IsOpen); Assert.AreEqual(8, Gm.Inventory.SelectedIndex);
            input.MapPressed = true; input.NumberPressed = 2; yield return null;
            input.MapPressed = false; input.NumberPressed = 0;
            Assert.IsFalse(Gm.MapUi.IsOpen); Assert.AreEqual(8, Gm.Inventory.SelectedIndex);
            input.NumberPressed = 2; yield return null; input.NumberPressed = 0;
            Assert.AreEqual(1, Gm.Inventory.SelectedIndex); Assert.AreEqual(HeldTool.Gather, gather.Tool);
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator SwitchingMapAndInventory_PreservesBothHeldFireLatches_UntilReleaseWithoutStoppingWalking()
        {
            PistolWeapon gun = Gm.Player.GetComponent<PistolWeapon>(); int shots = gun.ShotsFired;
            input.InventoryPressed = true; yield return null; input.InventoryPressed = false;
            Assert.IsTrue(Gm.InventoryUi.IsOpen);
            input.FireHeld = input.FirePressed = true; yield return null; input.FirePressed = false;
            input.MapPressed = true; yield return null; input.MapPressed = false;
            Assert.IsTrue(Gm.MapUi.IsOpen); Assert.IsFalse(Gm.InventoryUi.IsOpen);
            Assert.IsTrue(Gm.InventoryUi.BlocksToolAction, "the closed bag retains its own held-click release latch");
            input.InventoryPressed = true; yield return null; input.InventoryPressed = false;
            Assert.IsTrue(Gm.InventoryUi.IsOpen); Assert.IsFalse(Gm.MapUi.IsOpen);
            Assert.IsTrue(Gm.MapUi.BlocksToolAction, "the closed map also retains its own held-click release latch");
            input.InventoryPressed = true; yield return null; input.InventoryPressed = false;
            Assert.IsFalse(Gm.InventoryUi.IsOpen); Assert.IsFalse(Gm.MapUi.IsOpen);
            Assert.IsTrue(Gm.InventoryUi.BlocksToolAction); Assert.IsTrue(Gm.MapUi.BlocksToolAction); Assert.IsTrue(Gm.ToolActionBlocked);
            Vector3 before = Gm.Player.transform.position; input.Move = Vector2.up;
            for (int frame = 0; frame < 8; frame++) yield return null;
            input.Move = Vector2.zero;
            Assert.IsTrue(Gm.PlayerControlActive); Assert.Greater(Vector3.Distance(before, Gm.Player.transform.position), .02f);
            Assert.AreEqual(shots, gun.ShotsFired);
            input.FireHeld = false; yield return null;
            Assert.IsFalse(Gm.InventoryUi.BlocksToolAction); Assert.IsFalse(Gm.MapUi.BlocksToolAction); Assert.IsFalse(Gm.ToolActionBlocked);
            input.FireHeld = input.FirePressed = true; yield return null; input.FireHeld = input.FirePressed = false;
            Assert.AreEqual(shots + 1, gun.ShotsFired, "positive control: a new click fires after both latches clear");
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator AMapClickCannotFireAfterClose_UntilRelease_WhileWalkingResumes()
        {
            PistolWeapon gun = Gm.Player.GetComponent<PistolWeapon>();
            input.MapPressed = true; yield return null; input.MapPressed = false;
            int initialShots = gun.ShotsFired;
            input.FireHeld = input.FirePressed = true;
            yield return null; input.FirePressed = false;
            Assert.IsTrue(Gm.MapUi.IsOpen, "click does not relock a modal cursor");
            Assert.AreEqual(initialShots, gun.ShotsFired);
            Vector3 before = Gm.Player.transform.position;
            input.Move = Vector2.up;
            input.MapPressed = true; yield return null; input.MapPressed = false;
            for (int i = 0; i < 8; i++) yield return null;
            Assert.IsFalse(Gm.MapUi.IsOpen); Assert.IsTrue(Gm.PlayerControlActive);
            Assert.IsTrue(Gm.ToolActionBlocked);
            Assert.AreEqual(initialShots, gun.ShotsFired, "held UI click cannot become a world shot");
            Assert.Greater(Vector3.Distance(before, Gm.Player.transform.position), .02f, "walking does not wait for mouse release");
            input.Move = Vector2.zero; input.FireHeld = false; yield return null;
            Assert.IsFalse(Gm.ToolActionBlocked);
            input.FireHeld = true; yield return null; input.FireHeld = false;
            Assert.AreEqual(initialShots + 1, gun.ShotsFired, "positive control: a fresh mouse press fires normally");
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator DisableAndGameOverCloseTheMap_WithoutLeavingTheModalLatchSet()
        {
            Gm.MapUi.Open(); yield return null;
            Gm.MapUi.enabled = false;
            Assert.IsFalse(Gm.MapUi.IsOpen); Assert.IsFalse(Gm.ModalOpen);
            input.MapPressed = true; yield return null; input.MapPressed = false;
            Assert.IsFalse(Gm.MapUi.IsOpen, "GM's direct input callback also respects a disabled map controller");
            Assert.IsFalse(Gm.ModalOpen);
            Gm.MapUi.enabled = true;
            Gm.MapUi.Open(); yield return null;
            Assert.IsTrue(Gm.MapUi.IsOpen);
            Gm.Planet.SetLife(0);
            Assert.AreEqual(GameState.GameOver, Gm.State);
            Assert.IsFalse(Gm.MapUi.IsOpen); Assert.IsFalse(Gm.ModalOpen);
            Assert.AreEqual(CursorLockMode.None, cursor.LockState);
            Gm.MapUi.Close(); Gm.MapUi.Close();
            Assert.IsFalse(Gm.ModalOpen);
            LogAssert.NoUnexpectedReceived();
        }
    }
}
