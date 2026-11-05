using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 9차 2단계 샌드박스 패널(F7): 모달 규칙(열기 · 닫기 · 우선순위 · 커서 복원 · 닫는 클릭이 사격으로 새지 않음), 버튼이 개발 도구 · 스위치 · 무적을 바꾸는지,
    /// 적 · 운석 탭의 입력 해석과 소환(내 앞 · 조준점 · 지도 선택), 숫자 입력 칸(새 Input System 문자 이벤트), 잘못된 입력 거부, 잠금.
    /// </summary>
    public sealed class Phase9SandboxPanelPlayTests
    {
        TestWorld world;
        FakeInput input;
        FakeCursor cursor;
        Keyboard testKeyboard;

        InputSettings.BackgroundBehavior savedBackground;
        InputSettings.EditorInputBehaviorInPlayMode savedEditorBehavior;
        bool inputSettingsSaved;

        [TearDown]
        public void Cleanup()
        {
            if (testKeyboard != null) { InputSystem.RemoveDevice(testKeyboard); testKeyboard = null; }
            if (inputSettingsSaved)
            {
                InputSystem.settings.backgroundBehavior = savedBackground;
                InputSystem.settings.editorInputBehaviorInPlayMode = savedEditorBehavior;
                inputSettingsSaved = false;
            }
            GameInput.ResetToDevice();
            world?.Dispose(); world = null;
        }

        void Create(bool full = false)
        {
            world = TestWorld.Create(c => c.planet.rotationSpeedDeg = 0, withPlayer: true, withWaves: full, withEnemies: full, withInvasions: full, withHeadquarters: full);
            world.CreateCamera();
            input = new FakeInput(); GameInput.Source = input;
            cursor = new FakeCursor { LockState = CursorLockMode.Locked, Visible = false };
            world.Gm.CursorControl = cursor; world.Gm.CursorLockEnabled = true;
            world.Gm.Player.PlaceOnSurface(world.Planet, Vector3.up);
        }

        IEnumerator Press(System.Action<FakeInput> set, System.Action<FakeInput> clear)
        {
            set(input); yield return null; clear(input);
        }

        [UnityTest]
        public IEnumerator F7_OpensAndClosesTheModal_ChangesNoTime_AndRestoresTheCursorAndTheClickLatch()
        {
            Create();
            GameManager gm = world.Gm; SandboxPanel panel = gm.SandboxUi;
            Assert.IsNotNull(panel, "개발 도구가 컴파일된 에디터에서는 패널이 있다");
            yield return null;
            float scale = Time.timeScale;
            yield return Press(i => i.SandboxTogglePressed = true, i => i.SandboxTogglePressed = false);
            Assert.IsTrue(panel.IsOpen); Assert.IsTrue(gm.ModalOpen); Assert.IsFalse(gm.PlayerControlActive);
            Assert.AreEqual(CursorLockMode.None, cursor.LockState); Assert.IsTrue(cursor.Visible);
            Assert.AreEqual(scale, Time.timeScale, "샌드박스는 시간을 멈추지 않는다");
            Assert.IsTrue(panel.BlocksToolAction); Assert.IsTrue(gm.ToolActionBlocked);
            yield return Press(i => i.FirePressed = true, i => i.FirePressed = false);
            Assert.AreEqual(CursorLockMode.None, cursor.LockState, "패널 안 클릭이 게임 커서 잠금으로 새지 않는다");
            // Esc 로 닫으면 커서가 다시 잠기고, 마우스를 누른 채 닫으면 놓을 때까지 도구 입력을 막는다
            input.FireHeld = true;
            yield return Press(i => i.UnlockCursorPressed = true, i => i.UnlockCursorPressed = false);
            Assert.IsFalse(panel.IsOpen); Assert.IsFalse(gm.ModalOpen); Assert.AreEqual(CursorLockMode.Locked, cursor.LockState);
            Assert.IsTrue(panel.BlocksToolAction, "누른 채 닫으면 도구 입력이 막힌다");
            input.FireHeld = false; yield return null;
            Assert.IsFalse(panel.BlocksToolAction); Assert.IsFalse(gm.ToolActionBlocked);
            // 다시 F7 으로 열고 닫기
            yield return Press(i => i.SandboxTogglePressed = true, i => i.SandboxTogglePressed = false);
            Assert.IsTrue(panel.IsOpen);
            yield return Press(i => i.SandboxTogglePressed = true, i => i.SandboxTogglePressed = false);
            Assert.IsFalse(panel.IsOpen); Assert.AreEqual(CursorLockMode.Locked, cursor.LockState);
        }

        [UnityTest]
        public IEnumerator WhenLockedForAutomation_F7DoesNothing_AndLeavesTheCursorAlone()
        {
            Create();
            GameManager gm = world.Gm; SandboxPanel panel = gm.SandboxUi;
            gm.Dev.LockForAutomation();
            yield return null;
            yield return Press(i => i.SandboxTogglePressed = true, i => i.SandboxTogglePressed = false);
            Assert.IsFalse(panel.IsOpen); Assert.IsFalse(gm.ModalOpen); Assert.IsTrue(gm.PlayerControlActive);
            Assert.AreEqual(CursorLockMode.Locked, cursor.LockState);
            Assert.IsFalse(panel.BlocksToolAction);
        }

        [UnityTest]
        public IEnumerator ModalPriority_IsSettingsThenSandboxThenMapThenInventory()
        {
            Create();
            GameManager gm = world.Gm; SandboxPanel panel = gm.SandboxUi;
            yield return null;
            // 지도가 열려 있을 때 F7: 지도를 닫고 샌드박스가 열린다
            gm.MapUi.Open(); Assert.IsTrue(gm.MapUi.IsOpen);
            yield return Press(i => i.SandboxTogglePressed = true, i => i.SandboxTogglePressed = false);
            Assert.IsTrue(panel.IsOpen); Assert.IsFalse(gm.MapUi.IsOpen);
            // 샌드박스가 열려 있을 때 M: 지도는 열리지 않는다 (모달은 동시에 하나)
            yield return Press(i => i.MapPressed = true, i => i.MapPressed = false);
            Assert.IsTrue(panel.IsOpen); Assert.IsFalse(gm.MapUi.IsOpen);
            // F10: 샌드박스를 닫고 설정이 열린다
            yield return Press(i => i.SettingsPressed = true, i => i.SettingsPressed = false);
            Assert.IsFalse(panel.IsOpen); Assert.IsTrue(gm.Settings.IsOpen);
            // 설정이 열려 있을 때 F7: 무시
            yield return Press(i => i.SandboxTogglePressed = true, i => i.SandboxTogglePressed = false);
            Assert.IsFalse(panel.IsOpen); Assert.IsTrue(gm.Settings.IsOpen);
            gm.Settings.Close();
            // 게임 오버면 열려 있던 패널이 닫히고 다시 열리지 않는다
            panel.Open(); Assert.IsTrue(panel.IsOpen);
            gm.EndGame(GameOverReason.PlanetDestroyed);
            Assert.IsFalse(panel.IsOpen); Assert.IsFalse(gm.ModalOpen);
            Assert.IsFalse(panel.Open());
        }

        [UnityTest]
        public IEnumerator Buttons_ChangeTheDevToolsTheSwitchesAndInvincibility()
        {
            Create(full: true);
            GameManager gm = world.Gm; SandboxPanel panel = gm.SandboxUi;
            yield return null;
            Assert.IsTrue(panel.Open());
            Assert.IsFalse(gm.Dev.FlightEnabled);
            panel.FlightButton.onClick.Invoke(); Assert.IsTrue(gm.Dev.FlightEnabled);
            panel.FlightButton.onClick.Invoke(); Assert.IsFalse(gm.Dev.FlightEnabled);
            panel.InfiniteButton.onClick.Invoke(); Assert.IsTrue(gm.Dev.InfiniteResourcesEnabled);
            bool grid = gm.Dev.PlanetGridEnabled;
            panel.GridButton.onClick.Invoke(); Assert.AreNotEqual(grid, gm.Dev.PlanetGridEnabled);
            int multiplier = gm.Sim.Multiplier;
            panel.MultiplierUpButton.onClick.Invoke(); Assert.Greater(gm.Sim.Multiplier, multiplier);
            panel.MultiplierDownButton.onClick.Invoke(); Assert.AreEqual(multiplier, gm.Sim.Multiplier);
            Assert.IsTrue(gm.Enemies.Running && gm.Invasions.Running && gm.Waves.Running);
            panel.NativeButton.onClick.Invoke(); Assert.IsFalse(gm.Enemies.Running);
            panel.InvasionButton.onClick.Invoke(); Assert.IsFalse(gm.Invasions.Running);
            panel.MeteorEventButton.onClick.Invoke(); Assert.IsFalse(gm.Waves.Running);
            panel.NativeButton.onClick.Invoke(); panel.InvasionButton.onClick.Invoke(); panel.MeteorEventButton.onClick.Invoke();
            Assert.IsTrue(gm.Enemies.Running && gm.Invasions.Running && gm.Waves.Running);
            panel.InvincibleButton.onClick.Invoke(); Assert.IsTrue(gm.Dev.PlayerInvincible);
            // 소환물 지우기
            gm.Sandbox.SpawnActors(SandboxActor.Spider, 2, gm.Sandbox.SpotFromMap(world.Planet, Vector3.right), null, null);
            Assert.AreEqual(2, Enemy.Active.Count);
            panel.ClearButton.onClick.Invoke(); Assert.AreEqual(0, Enemy.Active.Count); StringAssert.Contains("2개", panel.StatusText);
            // 잠그면 패널이 열려 있어도 버튼이 아무것도 바꾸지 못한다
            gm.Dev.LockForAutomation();
            Assert.IsFalse(gm.Dev.PlayerInvincible);
            panel.InvincibleButton.onClick.Invoke(); Assert.IsFalse(gm.Dev.PlayerInvincible);
            panel.FlightButton.onClick.Invoke(); Assert.IsFalse(gm.Dev.FlightEnabled);
            panel.NativeButton.onClick.Invoke(); Assert.IsTrue(gm.Enemies.Running);
            yield return null;
            Assert.IsFalse(panel.IsOpen, "잠기면 열려 있던 패널도 다음 입력 처리에서 닫힌다");
        }

        [UnityTest]
        public IEnumerator EnemyTab_SpawnsAheadOfThePlayer_WithTheTypedValues_AndRejectsBadInput()
        {
            Create();
            GameManager gm = world.Gm; SandboxPanel panel = gm.SandboxUi;
            yield return null;
            panel.Open();
            Vector3 playerUp = world.Planet.transform.InverseTransformPoint(gm.Player.transform.position).normalized;
            panel.ActorButtons[(int)SandboxActor.Drone].onClick.Invoke();
            panel.EnemyPlaceButtons[(int)SandboxPlace.Ahead].onClick.Invoke();
            panel.CountField.SetValue("3"); panel.EnemyAheadField.SetValue("15"); panel.EnemyHpField.SetValue("55"); panel.EnemyDamageField.SetValue("2.5");
            panel.SpawnEnemyButton.onClick.Invoke();
            Assert.AreEqual(3, Enemy.Active.Count, panel.StatusText);
            StringAssert.Contains("드론 3마리", panel.StatusText);
            foreach (Enemy drone in Enemy.Active) { Assert.AreEqual(EnemyKind.Drone, drone.Archetype); Assert.AreEqual(55f, drone.MaxHealth); Assert.IsTrue(drone.SandboxSpawned); }
            float distance = SurfaceNav.ArcDistance(playerUp, Enemy.Active[0].Mover.LocalDirection, world.Planet.Radius);
            Assert.AreEqual(15f, distance, .5f, "내 앞 15m 에 놓인다 (첫 개체가 중심)");
            // 잘못된 입력은 아무것도 만들지 않고 이유를 알려 준다
            world.Gm.Sandbox.ClearSpawned();
            foreach (string bad in new[] { "0", "abc", "101", "" })
            {
                panel.CountField.SetValue(bad == "" ? "x" : bad);
                panel.SpawnEnemyButton.onClick.Invoke();
                Assert.AreEqual(0, Enemy.Active.Count, "수량 '" + bad + "' 은 거부");
                StringAssert.Contains("수량", panel.StatusText);
            }
            panel.CountField.SetValue("2"); panel.EnemyHpField.SetValue("0");
            panel.SpawnEnemyButton.onClick.Invoke();
            Assert.AreEqual(0, Enemy.Active.Count); StringAssert.Contains("체력", panel.StatusText);
            panel.EnemyHpField.SetValue(""); panel.EnemyDamageField.SetValue("-1");
            panel.SpawnEnemyButton.onClick.Invoke();
            Assert.AreEqual(0, Enemy.Active.Count); StringAssert.Contains("공격력", panel.StatusText);
            panel.EnemyDamageField.SetValue(""); panel.EnemyAheadField.SetValue("9999");
            panel.SpawnEnemyButton.onClick.Invoke();
            Assert.AreEqual(0, Enemy.Active.Count); StringAssert.Contains("내 앞 거리", panel.StatusText);
            // 비워 둔 칸은 기본값: 체력 · 공격력을 비우면 설정 값
            panel.EnemyAheadField.SetValue("");
            panel.CountField.SetValue("1");
            panel.SpawnEnemyButton.onClick.Invoke();
            Assert.AreEqual(1, Enemy.Active.Count); Assert.AreEqual(world.Config.enemy.Get(EnemyKind.Drone).hitPoints, Enemy.Active[0].MaxHealth);
        }

        [UnityTest]
        public IEnumerator MeteorTab_DropsAMeteorAfterTheLateUpdate_WithTheTypedValues()
        {
            Create();
            GameManager gm = world.Gm; SandboxPanel panel = gm.SandboxUi;
            yield return null;
            panel.Open();
            panel.ShowTab(2);
            panel.SizeButtons[(int)MeteorSize.Large].onClick.Invoke();
            panel.MeteorPlaceButtons[(int)SandboxPlace.Ahead].onClick.Invoke();
            panel.DiameterField.SetValue("12"); panel.SecondsField.SetValue("25"); panel.MeteorAheadField.SetValue("40");
            panel.MeteorHpField.SetValue("90"); panel.MeteorRadiusField.SetValue("6.5");
            panel.DropMeteorButton.onClick.Invoke();
            Assert.AreEqual(0, Meteor.Active.Count, "클릭 시점에는 줄만 세운다");
            Assert.AreEqual(1, gm.Sandbox.PendingMeteorCount);
            yield return null; // 이 프레임의 LateUpdate 가 만든다
            Assert.AreEqual(0, gm.Sandbox.PendingMeteorCount);
            Assert.AreEqual(1, Meteor.Active.Count);
            Meteor meteor = Meteor.Active[0];
            Assert.IsTrue(meteor.SandboxSpawned); Assert.AreEqual(MeteorSize.Large, meteor.Size);
            Assert.AreEqual(6f, meteor.Settings.visualRadius); Assert.AreEqual(90f, meteor.Health); Assert.AreEqual(6.5f, meteor.Settings.damageRadius);
            Assert.AreEqual(25f, meteor.SecondsToImpact, .5f, "다음 프레임에 만들어졌으니 요청한 25초에서 한 프레임 안쪽");
            Vector3 playerUp = world.Planet.transform.InverseTransformPoint(gm.Player.transform.position).normalized;
            Assert.AreEqual(40f, SurfaceNav.ArcDistance(playerUp, meteor.PredictedImpactLocal, world.Planet.Radius), .5f, "겨냥한 곳은 내 앞 40m");
            // 잘못된 입력
            gm.Sandbox.ClearSpawned();
            panel.SecondsField.SetValue("0"); panel.DropMeteorButton.onClick.Invoke();
            Assert.AreEqual(0, gm.Sandbox.PendingMeteorCount); StringAssert.Contains("착탄까지", panel.StatusText);
            panel.SecondsField.SetValue(""); panel.DiameterField.SetValue("500"); panel.DropMeteorButton.onClick.Invoke();
            Assert.AreEqual(0, gm.Sandbox.PendingMeteorCount); StringAssert.Contains("지름", panel.StatusText);
        }

        [UnityTest]
        public IEnumerator AimPlace_UsesTheCrosshairRayOntoTheGround()
        {
            Create();
            GameManager gm = world.Gm; SandboxPanel panel = gm.SandboxUi;
            var rig = gm.Player.GetComponent<PlayerCameraRig>();
            rig.SetMode(CameraMode.FirstPerson); rig.SetPitch(-22); rig.Place(1); // 피치 음수 = 아래
            yield return null;
            panel.Open();
            panel.CountField.SetValue("1");
            panel.SpawnEnemyButton.onClick.Invoke();
            Assert.AreEqual(1, Enemy.Active.Count, panel.StatusText);
            Vector3 playerUp = world.Planet.transform.InverseTransformPoint(gm.Player.transform.position).normalized;
            float distance = SurfaceNav.ArcDistance(playerUp, Enemy.Active[0].Mover.LocalDirection, world.Planet.Radius);
            Assert.Greater(distance, 2f); Assert.Less(distance, 12f, "아래로 22도 보는 1인칭 시선이 몇 미터 앞 땅에 닿는다");
            // 하늘을 보면 거부한다
            gm.Sandbox.ClearSpawned();
            rig.SetPitch(60); rig.Place(1); // 위
            panel.SpawnEnemyButton.onClick.Invoke();
            Assert.AreEqual(0, Enemy.Active.Count); StringAssert.Contains("지표를 조준", panel.StatusText);
        }

        [UnityTest]
        public IEnumerator MapPlace_HidesThePanel_PicksAPoint_AndSpawnsThereOrCancelsBack()
        {
            Create();
            GameManager gm = world.Gm; SandboxPanel panel = gm.SandboxUi;
            yield return null;
            panel.Open();
            panel.EnemyPlaceButtons[(int)SandboxPlace.Map].onClick.Invoke();
            panel.CountField.SetValue("2");
            panel.SpawnEnemyButton.onClick.Invoke();
            Assert.IsFalse(panel.IsOpen); Assert.IsTrue(panel.IsSuspendedForMap); Assert.IsTrue(gm.MapUi.IsOpen); Assert.IsTrue(gm.MapUi.IsPicking);
            Assert.AreEqual(0, Enemy.Active.Count);
            Vector3 chosen = world.Offset(Vector3.up, 800, Vector3.right);
            Assert.IsTrue(gm.MapUi.ChoosePoint(world.Planet, chosen));
            Assert.IsFalse(gm.MapUi.IsOpen); Assert.IsFalse(gm.MapUi.IsPicking);
            Assert.IsTrue(panel.IsOpen, "고른 뒤 패널이 돌아온다"); Assert.IsFalse(panel.IsSuspendedForMap);
            Assert.AreEqual(2, Enemy.Active.Count, panel.StatusText);
            Assert.Less(SurfaceNav.ArcDistance(chosen, Enemy.Active[0].Mover.LocalDirection, world.Planet.Radius), 3f, "고른 곳에 놓인다");
            // 취소: 지도를 닫으면 패널만 돌아오고 아무것도 만들지 않는다
            gm.Sandbox.ClearSpawned();
            panel.SpawnEnemyButton.onClick.Invoke();
            Assert.IsTrue(gm.MapUi.IsPicking);
            gm.MapUi.Close();
            Assert.IsTrue(panel.IsOpen); Assert.IsFalse(gm.MapUi.IsPicking); Assert.AreEqual(0, Enemy.Active.Count);
            StringAssert.Contains("취소", panel.StatusText);
            // 닫는 길에서 커서는 패널 때문에 한 번만 잠긴다
            panel.Close();
            Assert.AreEqual(CursorLockMode.Locked, cursor.LockState); Assert.IsFalse(gm.ModalOpen);
        }

        [UnityTest]
        public IEnumerator NumberFields_TakeTextFromTheInputSystem_DigitsAndOnePointOnly_BackspaceRepeats()
        {
            Create();
            GameManager gm = world.Gm; SandboxPanel panel = gm.SandboxUi;
            // 배치 모드에는 게임 창 포커스가 없어 키 상태 이벤트가 걸러질 수 있으므로 시험 동안만 포커스를 무시한다 (끝나면 되돌린다)
            savedBackground = InputSystem.settings.backgroundBehavior; savedEditorBehavior = InputSystem.settings.editorInputBehaviorInPlayMode; inputSettingsSaved = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            testKeyboard = InputSystem.AddDevice<Keyboard>();
            testKeyboard.MakeCurrent();
            yield return null;
            panel.Open();
            panel.ShowTab(1); // 입력 칸은 보이는 탭에서만 선택된다 (꺼진 탭의 칸은 선택 이벤트를 받지 못한다)
            SandboxField field = panel.CountField;
            field.Focus();
            Assert.IsTrue(field.Focused);
            foreach (char c in "1a2.-x3") InputSystem.QueueTextEvent(testKeyboard, c);
            yield return null; // 입력 시스템이 프레임 시작에 이벤트를 처리한다
            Assert.AreEqual("12.3", field.Value, "숫자와 소수점만 받는다 (소수점이 둘이면 해석에서 거른다)");
            InputSystem.QueueStateEvent(testKeyboard, new KeyboardState(Key.Backspace));
            yield return null;
            Assert.AreEqual("12.", field.Value, "Backspace 한 번에 한 글자");
            InputSystem.QueueStateEvent(testKeyboard, new KeyboardState());
            yield return null;
            // 다른 곳을 누르면 포커스가 풀리고 더는 입력을 받지 않는다
            UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
            Assert.IsFalse(field.Focused);
            InputSystem.QueueTextEvent(testKeyboard, '9');
            yield return null;
            Assert.AreEqual("12.", field.Value);
            // 길이 한계
            field.SetValue(""); field.MaxLength = 4; field.Focus();
            foreach (char c in "123456") InputSystem.QueueTextEvent(testKeyboard, c);
            yield return null;
            Assert.AreEqual("1234", field.Value);
            // 패널을 닫으면 포커스가 풀리고 구독도 풀린다
            panel.Close();
            Assert.IsFalse(field.Focused);
        }
    }
}
