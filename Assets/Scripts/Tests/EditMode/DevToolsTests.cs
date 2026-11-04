using System;
using System.Collections.Generic;
using NUnit.Framework;
using ProjectMeteor.EditorTools;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 개발 도구 (5차 1단계: 시간 배속 · 철거 설정) 의 순수 부분: 배속 키 매핑 · 가용성 판정 · 설정 기본값 · 마이그레이션 23 · 구동기의 실행 순서와 게임이 없을 때의 안전성.
    /// 모두 게임 세계 없이 EditMode 에서 확인한다. 구동기가 실제 월드를 도는 동작은 PlayMode (<c>TimeMultiplierPlayTests</c>), 스텝 계획 수식은 <see cref="SimStepPlanTests"/>.
    /// </summary>
    public class DevToolsTests
    {
        [Test]
        public void DeviceInput_MapsF5AndF6ToSeparatePressedEdges_WithoutConsumingOtherBindings()
        {
            IInputSource previousSource = GameInput.Source;
            Keyboard previousKeyboard = Keyboard.current;
            InputSettings previousSettings = InputSystem.settings;
            InputSettings fixtureSettings = null;
            Keyboard keyboard = null;
            try
            {
                fixtureSettings = Object.Instantiate(previousSettings);
                fixtureSettings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
                fixtureSettings.SetInternalFeatureFlag("RUN_PLAYER_UPDATES_IN_EDIT_MODE", true);
                InputSystem.settings = fixtureSettings;
                keyboard = InputSystem.AddDevice<Keyboard>(); keyboard.MakeCurrent(); GameInput.ResetToDevice();
                void State(params Key[] keys) { InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys)); InputSystem.Update(); }
                State();
                Assert.IsFalse(GameInput.FlightTogglePressed); Assert.IsFalse(GameInput.InfiniteResourcesTogglePressed);
                State(Key.R);
                Assert.IsTrue(GameInput.ShipAscendHeld && GameInput.RepairPressed);
                Assert.IsFalse(GameInput.AscendHeld || GameInput.ShipLandingPressed || GameInput.ShipDescendHeld);
                State(Key.R);
                Assert.IsTrue(GameInput.ShipAscendHeld); Assert.IsFalse(GameInput.RepairPressed);
                State(Key.F);
                Assert.IsTrue(GameInput.ShipDescendHeld); Assert.IsFalse(GameInput.DescendHeld || GameInput.ShipAscendHeld);
                State(Key.Space);
                Assert.IsTrue(GameInput.JumpPressed && GameInput.AscendHeld && GameInput.ShipLandingPressed);
                Assert.IsFalse(GameInput.ShipAscendHeld || GameInput.ShipDescendHeld);
                State(Key.Space);
                Assert.IsTrue(GameInput.AscendHeld); Assert.IsFalse(GameInput.ShipLandingPressed || GameInput.JumpPressed);
                State(Key.LeftCtrl);
                Assert.IsTrue(GameInput.DescendHeld); Assert.IsFalse(GameInput.ShipDescendHeld);
                State(Key.F5);
                Assert.IsTrue(keyboard.wasUpdatedThisFrame, "the fixture advances the actual player input frame, rather than Editor-only state");
                Assert.IsTrue(GameInput.FlightTogglePressed); Assert.IsFalse(GameInput.InfiniteResourcesTogglePressed);
                Assert.AreEqual(0, GameInput.NumberPressed); Assert.AreEqual(0, GameInput.TimeScaleStepPressed);
                State(Key.F5);
                Assert.IsFalse(GameInput.FlightTogglePressed, "held F5 does not become another toggle edge");
                State(Key.F6);
                Assert.IsFalse(GameInput.FlightTogglePressed); Assert.IsTrue(GameInput.InfiniteResourcesTogglePressed);
                State(Key.F5, Key.F6);
                Assert.IsTrue(GameInput.FlightTogglePressed); Assert.IsFalse(GameInput.InfiniteResourcesTogglePressed, "F6 remains held from the previous update");
                State(); State(Key.F5, Key.F6);
                Assert.IsTrue(GameInput.FlightTogglePressed); Assert.IsTrue(GameInput.InfiniteResourcesTogglePressed);
                State(Key.F10, Key.Digit1, Key.RightBracket);
                Assert.IsFalse(GameInput.FlightTogglePressed); Assert.IsFalse(GameInput.InfiniteResourcesTogglePressed);
                Assert.IsTrue(GameInput.SettingsPressed); Assert.AreEqual(1, GameInput.NumberPressed); Assert.AreEqual(1, GameInput.TimeScaleStepPressed);
            }
            finally
            {
                try
                {
                    if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
                    // Clear while this settings object is still active: restoring an original object with no feature flags
                    // skips that part of InputManager.ApplySettings and would otherwise leave the override enabled.
                    if (fixtureSettings != null) fixtureSettings.SetInternalFeatureFlag("RUN_PLAYER_UPDATES_IN_EDIT_MODE", false);
                }
                finally
                {
                    InputSystem.settings = previousSettings;
                    if (fixtureSettings != null) Object.DestroyImmediate(fixtureSettings);
                    if (previousKeyboard != null && previousKeyboard.added) previousKeyboard.MakeCurrent();
                    GameInput.Source = previousSource;
                }
            }
            Assert.AreSame(previousSettings, InputSystem.settings);
            Assert.AreSame(previousSource, GameInput.Source);
            if (previousKeyboard != null && previousKeyboard.added) Assert.AreSame(previousKeyboard, Keyboard.current);
        }

        [TestCase(false, false, "")]
        [TestCase(true, false, "비행")]
        [TestCase(false, true, "무한 자원")]
        [TestCase(true, true, "비행 · 무한 자원")]
        public void DevToolHudStatus_HasFourIndependentConstantLabels(bool flight, bool infinite, string expected)
        {
            Assert.AreEqual(expected, HudText.DevToolStatus(flight, infinite));
            Assert.AreSame(HudText.DevToolStatus(flight, infinite), HudText.DevToolStatus(flight, infinite));
        }

        [Test]
        public void LegacyNegativeEffectiveTag_DoesNotClaimPilotingRunsAtX1()
        {
            Assert.AreEqual("운석 이벤트 3  <b>x16</b>", HudText.WaveTitle(3, 16, -1, string.Empty));
        }

        // ── 배속 키 매핑 ([ ]) ───────────────────────────────────

        [TestCase(false, false, 0)]   // 아무 키도 없음
        [TestCase(false, true, 1)]    // ] 만: 한 단계 위
        [TestCase(true, false, -1)]   // [ 만: 한 단계 아래
        [TestCase(true, true, 0)]     // 둘 다 눌렀으면 상쇄
        public void TimeScaleStepFromKeys_Table(bool leftBracket, bool rightBracket, int expected)
        {
            int actual = GameInput.TimeScaleStepFromKeys(k => (k == Key.LeftBracket && leftBracket) || (k == Key.RightBracket && rightBracket));
            Assert.AreEqual(expected, actual);
        }

        [Test]
        public void TimeScaleStepFromKeys_ReactsToNothingButTheTwoBracketKeys()
        {
            int checkedKeys = 0;
            foreach (Key key in Enum.GetValues(typeof(Key)))
            {
                Key pressed = key;
                int expected = key == Key.RightBracket ? 1 : key == Key.LeftBracket ? -1 : 0;
                Assert.AreEqual(expected, GameInput.TimeScaleStepFromKeys(k => k == pressed), "키 " + key);
                checkedKeys++;
            }
            Assert.Greater(checkedKeys, 100, "키 열거 전체를 훑었다");
            Assert.AreEqual(0, GameInput.TimeScaleStepFromKeys(k => false), "아무 키도 없으면 0");
            Assert.AreEqual(0, GameInput.TimeScaleStepFromKeys(k => k == Key.Equals || k == Key.N || k == Key.Digit1 || k == Key.X), "전선 기둥 · 핵 · 철거 키는 배속이 아니다");
        }

        [Test]
        public void TheBracketKeys_StillSelectWirePoles13And14_BecauseTheTimeKeysAreAMemberOfTheirOwn()
        {
            // 건설 메뉴가 열려 있을 때 [ ] 는 전선 기둥 Mk2 / Mk3 도구(13 / 14)다 - 배속 키는 NumberFromKeys 를 건드리지 않고 별도 멤버로 읽는다
            Assert.AreEqual(13, GameInput.NumberFromKeys(k => k == Key.LeftBracket));
            Assert.AreEqual(14, GameInput.NumberFromKeys(k => k == Key.RightBracket));
            Assert.AreEqual(-1, GameInput.TimeScaleStepFromKeys(k => k == Key.LeftBracket));
            Assert.AreEqual(1, GameInput.TimeScaleStepFromKeys(k => k == Key.RightBracket));
        }

        // ── 가용성 ───────────────────────────────────────────────

        [Test]
        public void IsAvailable_IsTrueForTheDefaultConfig_InTheEditor()
        {
            var c = GameConfig.CreateDefault();
            try
            {
                Assert.IsTrue(DevTools.CompiledIn, "에디터에는 개발 도구가 컴파일돼 있다 (UNITY_EDITOR)");
                Assert.IsTrue(c.devTools.enabled, "기본 설정은 켜짐");
                Assert.IsTrue(DevTools.IsAvailable(c));
            }
            finally { Object.DestroyImmediate(c); }
        }

        [Test]
        public void IsAvailable_IsFalseWhenDisabledOrWhenTheConfigOrItsGroupIsMissing()
        {
            Assert.IsFalse(DevTools.IsAvailable(null), "설정이 없으면 꺼짐");

            var c = GameConfig.CreateDefault();
            try
            {
                c.devTools.enabled = false;
                Assert.IsFalse(DevTools.IsAvailable(c), "설정으로 끄면 에디터에서도 꺼짐");
                c.devTools.enabled = true;
                Assert.IsTrue(DevTools.IsAvailable(c));
                c.devTools = null;
                Assert.IsFalse(DevTools.IsAvailable(c), "개발 도구 그룹이 없는(마이그레이션 전) 설정은 꺼짐");
            }
            finally { Object.DestroyImmediate(c); }
        }

        // ── 설정 기본값 ──────────────────────────────────────────

        [Test]
        public void DevToolsConfig_Defaults_MatchTheSpec()
        {
            var dev = new DevToolsConfig();
            Assert.IsTrue(dev.enabled);
            CollectionAssert.AreEqual(new[] { 1, 2, 4, 8, 16, 32, 64 }, dev.timeMultipliers, "명세: 1 -> 2 -> 4 -> 8 -> 16 -> 32 -> 64배");
            Assert.AreEqual(1, dev.timeMultipliers[0], "첫 단계는 1배속 (끄기)");
            for (int i = 1; i < dev.timeMultipliers.Length; i++) Assert.AreEqual(dev.timeMultipliers[i - 1] * 2, dev.timeMultipliers[i], "단계마다 2배");
            Assert.AreEqual(1f / 60f, dev.maxSubstepSeconds, 1e-7f, "하위 스텝 최대 길이 1/60초 (1배속 60fps 한 프레임)");
            Assert.AreEqual(128, dev.maxStepsPerFrame, "60fps 64배(64 스텝)의 두 배 여유");

            var viaConfig = GameConfig.CreateDefault();
            try
            {
                Assert.IsNotNull(viaConfig.devTools, "GameConfig 가 개발 도구 그룹을 가진다");
                Assert.AreEqual(JsonUtility.ToJson(dev), JsonUtility.ToJson(viaConfig.devTools));
            }
            finally { Object.DestroyImmediate(viaConfig); }
        }

        [Test]
        public void DemolishConfig_Defaults_MatchTheSpec()
        {
            var demolish = new DemolishConfig();
            Assert.AreEqual(1f, demolish.holdSeconds, "명세: X 를 1초 길게 누르면 철거");
            Assert.AreEqual(1f, demolish.refundRatio, "명세: 설치비 100% 회수 (손상돼 있어도 전액)");
            Assert.AreEqual(0.5f, demolish.upgradeRefundRatio, "명세: 업그레이드에 쓴 비용 50% 회수");

            var viaConfig = GameConfig.CreateDefault();
            try
            {
                Assert.IsNotNull(viaConfig.demolish, "GameConfig 가 철거 그룹을 가진다");
                Assert.AreEqual(JsonUtility.ToJson(demolish), JsonUtility.ToJson(viaConfig.demolish));
            }
            finally { Object.DestroyImmediate(viaConfig); }
        }

        // ── 마이그레이션 23 ──────────────────────────────────────

        [Test]
        public void Migration23_IsNumberedInSequence_AndIsThePhase5Step1Entry()
        {
            IReadOnlyList<GameConfigMigrations.Step> steps = GameConfigMigrations.Steps;
            Assert.GreaterOrEqual(steps.Count, 23, "5차 1단계가 23번 항목을 더했다 (이후 단계가 더 붙을 수 있으니 마지막 번호를 고정하지 않는다)");
            for (int i = 0; i < steps.Count; i++) Assert.AreEqual(i + 1, steps[i].Version, "번호는 1부터 연속");

            GameConfigMigrations.Step step = steps[22];
            Assert.AreEqual(23, step.Version);
            StringAssert.Contains("5차 1단계", step.Description);
            Assert.IsNotNull(step.Apply);
            Assert.GreaterOrEqual(GameConfigMigrations.LatestVersion, 23);
            Assert.AreEqual(steps[steps.Count - 1].Version, GameConfigMigrations.LatestVersion);
            Metric.Log("마이그레이션 23: " + step.Description + " (현재 마지막 번호 " + GameConfigMigrations.LatestVersion + ")");
        }

        [Test]
        public void Migration23_ChangesNothing_OnAConfigThatAlreadyHasBothGroups()
        {
            var fresh = GameConfig.CreateDefault();
            var custom = GameConfig.CreateDefault();
            try
            {
                string freshBefore = JsonUtility.ToJson(fresh);
                GameConfigMigrations.Steps[22].Apply(fresh);
                Assert.AreEqual(freshBefore, JsonUtility.ToJson(fresh), "기본값이 이미 모두 있는 설정에서는 아무것도 바꾸지 않는다");

                // 사용자가 고친 값은 그대로 (이미 있는 그룹은 건드리지 않는다)
                custom.devTools.enabled = false;
                custom.devTools.timeMultipliers = new[] { 1, 3, 9 };
                custom.devTools.maxSubstepSeconds = 0.05f;
                custom.devTools.maxStepsPerFrame = 7;
                custom.demolish.holdSeconds = 2.5f;
                custom.demolish.refundRatio = 0.8f;
                custom.demolish.upgradeRefundRatio = 0.25f;
                string customBefore = JsonUtility.ToJson(custom);
                GameConfigMigrations.Steps[22].Apply(custom);
                Assert.AreEqual(customBefore, JsonUtility.ToJson(custom), "사용자 값 보존");
                Assert.IsFalse(custom.devTools.enabled);
                CollectionAssert.AreEqual(new[] { 1, 3, 9 }, custom.devTools.timeMultipliers);
                Assert.AreEqual(2.5f, custom.demolish.holdSeconds);
            }
            finally
            {
                Object.DestroyImmediate(fresh);
                Object.DestroyImmediate(custom);
            }
        }

        [Test]
        public void Migration23_FillsOnlyTheMissingGroups_WithCodeDefaults()
        {
            var c = GameConfig.CreateDefault();
            try
            {
                c.devTools = null;
                c.demolish.holdSeconds = 3f;
                GameConfigMigrations.Steps[22].Apply(c);
                Assert.IsNotNull(c.devTools);
                Assert.AreEqual(JsonUtility.ToJson(new DevToolsConfig()), JsonUtility.ToJson(c.devTools), "빠진 그룹은 코드 기본값");
                Assert.AreEqual(3f, c.demolish.holdSeconds, "있는 그룹은 건드리지 않는다");

                c.demolish = null;
                c.devTools.maxStepsPerFrame = 9;
                GameConfigMigrations.Steps[22].Apply(c);
                Assert.IsNotNull(c.demolish);
                Assert.AreEqual(JsonUtility.ToJson(new DemolishConfig()), JsonUtility.ToJson(c.demolish));
                Assert.AreEqual(9, c.devTools.maxStepsPerFrame);
            }
            finally { Object.DestroyImmediate(c); }
        }

        [Test]
        public void MigratingFrom22_RunsStep23ThroughTheLatest_AndTheResultIsStable()
        {
            var c = GameConfig.CreateDefault();
            try
            {
                c.schemaVersion = 22;
                c.devTools = null;
                c.demolish = null;
                int applied = GameConfigMigrations.Apply(c);
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 22, applied, "22 -> 최신: 23번부터 마지막까지");
                Assert.AreEqual(GameConfigMigrations.LatestVersion, c.schemaVersion);
                Assert.AreEqual(JsonUtility.ToJson(new DevToolsConfig()), JsonUtility.ToJson(c.devTools));
                Assert.AreEqual(JsonUtility.ToJson(new DemolishConfig()), JsonUtility.ToJson(c.demolish));

                string once = JsonUtility.ToJson(c);
                Assert.AreEqual(0, GameConfigMigrations.Apply(c), "다시 적용하지 않는다");
                Assert.AreEqual(once, JsonUtility.ToJson(c));
            }
            finally { Object.DestroyImmediate(c); }
        }

        // ── 구동기 (게임 없이) ───────────────────────────────────

        static int OrderOf(Type type)
        {
            var attribute = (DefaultExecutionOrder)Attribute.GetCustomAttribute(type, typeof(DefaultExecutionOrder));
            return attribute != null ? attribute.order : 0;
        }

        [Test]
        public void TheDriver_RunsAfterTheGameManagerAndBeforeTheWorldSystems()
        {
            int manager = OrderOf(typeof(GameManager));
            int sim = OrderOf(typeof(SimulationLoop));
            Assert.AreEqual(-150, sim, "구동기는 -150 (명세 · 개발 노트의 실행 순서 표)");
            Assert.Less(manager, sim, "GameManager.Update 가 먼저 배속 키를 읽어 이 프레임의 구동 여부를 정한다 (BeginFrame)");
            Assert.Less(sim, OrderOf(typeof(Planet)), "행성(-100) 앞");
            Assert.Less(sim, OrderOf(typeof(Asteroid)), "소행성(-50) 앞");
            Assert.Less(sim, OrderOf(typeof(Meteor)), "운석(0) 앞");
            Metric.Log($"Update 실행 순서(5차 1단계): GameManager {manager} < SimulationLoop {sim} < Planet {OrderOf(typeof(Planet))} < Asteroid {OrderOf(typeof(Asteroid))} < Meteor {OrderOf(typeof(Meteor))}");
        }

        [Test]
        public void SimPhase_Values_AreTheExecutionOrdersOfTheSystemsTheyStandFor()
        {
            Assert.AreEqual(OrderOf(typeof(Meteor)), (int)SimPhase.World, "World starts with the meteor/wave order (0); shields follow meteors within this phase");
            Assert.AreEqual(OrderOf(typeof(Turret)), (int)SimPhase.Defense, "Defense = 포탑 · 레이저 · 발사대 · 사일로의 실행 순서 (10)");
            Assert.AreEqual(OrderOf(typeof(Missile)), (int)SimPhase.Projectile, "Projectile = 미사일의 실행 순서 (20)");
            Assert.Less((int)SimPhase.World, (int)SimPhase.Defense);
            Assert.Less((int)SimPhase.Defense, (int)SimPhase.Projectile);
        }

        [Test]
        public void ThePipelineOrder_MatchesTheExecutionOrdersOfTheUpdatesItReplaces()
        {
            // 구동기의 한 스텝: 행성 -> 소행성 -> [웨이브 · 운석 · 보호막] -> 송수신 -> 탐지 -> [포탑 · 레이저 · 발사대 · 사일로] -> 미사일.
            // 누가 실행 순서를 바꾸면 배속 구동기의 파이프라인 순서도 다시 봐야 한다 (기존 Update 와 같은 순서로 돌아야 1배와 결과가 같다).
            Assert.Less(OrderOf(typeof(Planet)), OrderOf(typeof(Asteroid)), "행성 자전이 소행성 공전보다 먼저");
            Assert.Less(OrderOf(typeof(Asteroid)), OrderOf(typeof(WaveManager)), "하늘이 먼저 움직인 뒤 웨이브");
            Assert.AreEqual(OrderOf(typeof(WaveManager)), OrderOf(typeof(Meteor)), "웨이브와 운석은 같은 순서 - 새 운석은 만들어진 스텝에 움직이지 않는다 (스냅샷)");
            // Actual hit-frame regression found a one-tick difference when both Updates had order 0.
            // The explicit order must match the driver's Meteor -> Shield sequence, not just share a phase.
            Assert.AreEqual(1, OrderOf(typeof(ShieldGenerator)));
            Assert.Less(OrderOf(typeof(Meteor)), OrderOf(typeof(ShieldGenerator)), "shield regeneration follows meteor damage in both execution paths");
            Assert.Less(OrderOf(typeof(ShieldGenerator)), OrderOf(typeof(TransmissionSystem)), "송수신 평가는 월드 시스템 뒤");
            Assert.Less(OrderOf(typeof(TransmissionSystem)), OrderOf(typeof(DetectionSystem)), "탐지는 송수신 뒤");
            Assert.Less(OrderOf(typeof(DetectionSystem)), OrderOf(typeof(Turret)), "방어시설은 탐지 뒤");
            Assert.AreEqual(OrderOf(typeof(Turret)), OrderOf(typeof(Laser)));
            Assert.AreEqual(OrderOf(typeof(Turret)), OrderOf(typeof(MissileLauncher)));
            Assert.AreEqual(OrderOf(typeof(Turret)), OrderOf(typeof(NukeSilo)));
            Assert.Less(OrderOf(typeof(NukeSilo)), OrderOf(typeof(Missile)), "미사일은 방어시설 뒤 - 발사대가 쏜 미사일은 다음 스텝부터 움직인다");
        }

        sealed class CountingStep : ISimStep
        {
            public int Calls;
            public void SimStep(float h) => Calls++;
        }

        [Test]
        public void TheDriver_WithoutAGame_IsHarmless()
        {
            var go = new GameObject("SimulationLoop (EditMode 시험)");
            try
            {
                var sim = go.AddComponent<SimulationLoop>();   // Init 하지 않은 구동기 = 게임이 없는 상태
                Assert.IsFalse(SimulationLoop.IsDriving, "게임이 없으면 구동 중이 아니다");
                Assert.IsFalse(SimulationLoop.CosmeticFxMuted, "게임이 없으면 연출을 막지 않는다");

                Assert.IsFalse(sim.Available);
                Assert.AreEqual(1, sim.Multiplier);
                Assert.AreEqual(0, sim.MultiplierIndex);
                Assert.IsFalse(sim.SetMultiplierIndex(3), "개발 도구를 쓸 수 없으면 배속을 바꾸지 않는다");
                Assert.IsFalse(sim.StepMultiplier(+1));
                Assert.IsFalse(sim.StepMultiplier(-1));
                Assert.AreEqual(1, sim.Multiplier);
                Assert.AreEqual(0, sim.MultiplierIndex);

                sim.ForceDriver = true;
                sim.BeginFrame();
                Assert.IsFalse(sim.DrivesThisFrame, "강제해도 개발 도구를 쓸 수 없으면 구동하지 않는다");
                Assert.IsFalse(SimulationLoop.IsDriving);

                var counter = new CountingStep();
                sim.Register(counter, SimPhase.World);
                sim.Register(counter, SimPhase.Defense);   // 같은 객체의 중복 등록은 무시
                sim.Register(null, SimPhase.Projectile);   // null 은 무시
                sim.RunFrame(1f / 60f);
                sim.Step(1f / 60f);
                Assert.AreEqual(0, counter.Calls, "게임이 없으면 아무것도 돌리지 않는다");
                Assert.AreEqual(0, sim.LastStepCount);
                Assert.AreEqual(0f, sim.LastStepSeconds);
                Assert.AreEqual(1f, sim.EffectiveMultiplier);
                Assert.IsFalse(sim.MuteCosmeticFx);

                sim.Unregister(counter);
                sim.Unregister(counter);   // 두 번 해제해도 안전
                sim.Unregister(null);
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
