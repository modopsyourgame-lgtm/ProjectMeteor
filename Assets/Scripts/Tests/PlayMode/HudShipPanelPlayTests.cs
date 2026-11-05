using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 우주선 HUD 시험의 공용 도우미 (3차 2단계): 조종 중 상태를 만든다. <see cref="TestWorld"/> 를 건드리지 않고 <see cref="SpaceshipSystem"/> 의 공개 API 만 쓴다 -
    /// 건조소에서 E(<see cref="SpaceshipSystem.UseShipyard"/>) -> 탑승 소켓 아래로 걸어가기(<see cref="PlayerController.PlaceOnSurface(CelestialBody, Vector3)"/>) -> 탑승(<see cref="SpaceshipSystem.Board"/>).
    /// HUD 시험(<c>HudLayoutPlayTests</c> · <c>HudStatusPlayTests</c> · <c>HudAllocationPlayTests</c> · 이 파일)이 같이 쓴다.
    /// 이 도우미가 쓰는 우주선 프리팹은 카탈로그(<c>PrefabCatalog.spaceshipPrefab</c>)에 있어야 한다 - 프리팹 빌더(Build Prototype)를 먼저 돌린다.
    /// </summary>
    public static class HudShipTestUtil
    {
        /// <summary>건조소 pad 에서 우주선을 건조한다 (자원이 모자라면 건조 비용만큼 채워 준다). 건조소 갑판 위에 착륙한 우주선을 돌려준다.</summary>
        public static Spaceship BuildShip(TestWorld world, LaunchPad pad)
        {
            GameManager gm = world.Gm;
            Assert.IsNotNull(gm.Ships, "GameManager.Ships (우주선 시스템)가 있어야 한다");
            Assert.IsNotNull(world.Catalog.spaceshipPrefab, "카탈로그에 우주선 프리팹이 있어야 한다. 먼저 'ProjectMeteor > Build Prototype (assets + scene)' (build 모드)를 실행하세요.");
            ResourceCost cost = gm.Ships.BuildCost;
            if (!gm.Wallet.CanAfford(cost)) TestWorld.Fund(gm.Wallet, cost.Wood, cost.Ore);
            Assert.IsTrue(gm.Ships.UseShipyard(pad, gm.Player), "건조소에서 E: 우주선 건조 (마지막 메시지 '" + gm.Ships.LastMessage + "')");
            Assert.IsTrue(gm.Ships.Exists, "건조한 우주선이 있다 (마지막 메시지 '" + gm.Ships.LastMessage + "')");
            Spaceship ship = gm.Ships.Ship;
            Assert.IsNotNull(ship, "우주선 본체");
            Assert.IsTrue(ship.IsLanded, "건조한 우주선은 건조소 갑판 위에 착륙해 있다");
            return ship;
        }

        /// <summary>플레이어를 우주선의 탑승 소켓 바로 아래 지표에 세운다 (탑승 거리 안). 프레임을 지나기 전에 탑승해야 한다 - 프레임이 지나면 플레이어가 건조소 충돌체에 밀려날 수 있다.</summary>
        public static void WalkToBoardSocket(TestWorld world, Spaceship ship)
        {
            Assert.IsNotNull(ship.BoardSocket, "우주선에 탑승 소켓(Socket_Board)이 있다");
            CelestialBody body = ship.LandedBody;
            Assert.IsNotNull(body, "착륙한 우주선은 착륙한 천체가 있다");
            PlayerController player = world.Gm.Player;
            player.PlaceOnSurface(body, ship.BoardSocket.position - body.Center);
            bool near = world.Gm.Ships.CanBoard(player, out float distance);
            Assert.IsTrue(near, "탑승 소켓 아래 지표에 서면 탑승 거리 안이다 (거리 " + distance + "m)");
        }

        /// <summary>
        /// 행성 지표 한 곳(경도 250 · 위도 20, 플레이어 시작 지점에서 약 8km)에 건조소를 세우고 우주선을 건조해 탑승한 채 돌려준다 (조종 중, 착륙해 있음).
        /// 플레이어는 걷던 천체를 떠나 우주선의 조종석에 앉는다 (<see cref="PlayerController.IsRiding"/>).
        /// </summary>
        public static Spaceship BuildAndBoard(TestWorld world, out LaunchPad pad)
        {
            pad = world.SpawnLaunchPad(TestWorld.Dir(250f, 20f));
            Spaceship ship = BuildShip(world, pad);
            WalkToBoardSocket(world, ship);
            Assert.IsTrue(world.Gm.Ships.Board(world.Gm.Player), "탑승");
            Assert.IsTrue(world.Gm.Ships.IsPiloting, "조종 중");
            Assert.IsTrue(world.Gm.Player.IsRiding, "플레이어는 우주선에 타고 있다");
            return ship;
        }

        /// <summary>같은 입력으로 우주선을 dt 초 간격으로 steps 번 진행한다 (프레임을 지나지 않는다)</summary>
        public static void TakeOffAndRise(Spaceship ship, int steps)
        {
            ship.Step(.05f, new ShipInput { LandingPressed = true, Thrust = Vector3.up });
            Drive(ship, new ShipInput { Thrust = Vector3.up }, steps - 1);
        }
        public static void Drive(Spaceship ship, ShipInput input, int steps, float dt = 0.05f)
        {
            for (int i = 0; i < steps; i++) ship.Step(dt, input);
        }

        /// <summary>done 이 참이 될 때까지 (처음부터 참이면 진행하지 않는다) 같은 입력으로 최대 maxSteps 번 진행한다. 끝났을 때 done 이면 true</summary>
        public static bool DriveUntil(Spaceship ship, ShipInput input, Func<bool> done, int maxSteps, float dt = 0.05f)
        {
            for (int i = 0; i < maxSteps; i++)
            {
                if (done()) return true;
                ship.Step(dt, input);
            }
            return done();
        }

        /// <summary>실패 메시지에 붙일 우주선 상태 한 줄</summary>
        public static string Describe(Spaceship ship)
        {
            return ship.State + " / 경사 " + ship.TiltDeg.ToString("F1") + "도 / 속도 " + ship.RelativeSpeed.ToString("F1") + " m/s / 고도 " + ship.Altitude.ToString("F1") + " m / 판정 " + ship.Readiness;
        }

        /// <summary>시험이 만든 우주선 객체를 없앤다 (날고 있으면 천체의 자식이 아니라 월드 정리 때 같이 사라지지 않는다). TearDown 에서 월드를 정리하기 전에 부른다.</summary>
        public static void DestroyShip(TestWorld world)
        {
            if (world == null || world.Gm == null || world.Gm.Ships == null) return;
            Spaceship ship = world.Gm.Ships.Ship;
            if (ship != null) UnityEngine.Object.DestroyImmediate(ship.gameObject);
        }
    }

    /// <summary>
    /// 우주선 계기 패널 (3차 2단계) 통합 검증: 조종 중에만 켜지고 / 줄마다 우주선의 값(속도 · 가까운 천체와 고도 · 착륙 가능 여부 · 보조 장치 · 하차)을 보여 주고 /
    /// 착륙 줄이 판정 5가지(멀다 · 가능 · 경사 불가 · 속도 불가 · 둘 다 불가)를 따라가고 / 이륙하면 하차 줄만 사라지며 위쪽 끝은 그대로이고 / 키(보이는 정수)가 바뀐 줄만 다시 만들고 /
    /// 조종 중에는 십자선 · 조준 정보 · 건설 메뉴 · 안내 줄이 숨고 / 건조소를 바라볼 때의 안내(건조 · 호출 · 이미 있음)와 탑승 안내가 우주선 상태를 따라간다.
    /// 우주선은 실제 건조소에서 건조하고 실제 탑승 소켓 옆에서 탑승한다 (<see cref="HudShipTestUtil"/>). 비행은 <c>Spaceship.Step</c> 을 같은 프레임에 직접 불러 만든다 (시간이 흐르지 않아 결과가 정해진다).
    /// 순수 문구는 EditMode <c>HudShipTextTests</c>, 배치는 <c>HudLayoutTests</c> · <c>HudLayoutPlayTests</c>, 할당은 <c>HudAllocationPlayTests</c>.
    /// </summary>
    public class HudShipPanelPlayTests
    {
        TestWorld world;
        HudView hud;

        GameManager Gm => world.Gm;
        HudConfig Cfg => Gm.Config.hud;

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            GameInput.ResetToDevice();
            HudShipTestUtil.DestroyShip(world);
            world?.Dispose();
        }

        IEnumerator Setup(Action<GameConfig> tweak = null)
        {
            world = TestWorld.Create(tweak, withPlayer: true, asteroids: false);
            world.Planet.RotationSpeedDeg = 0f;
            GameInput.Source = new FakeInput();   // 월드를 만들면 입력이 장치로 되돌려지므로 그 뒤에 꽂는다
            world.CreateCamera();
            var go = new GameObject("HUD (Test)");
            world.Track(go);
            hud = go.AddComponent<HudView>();
            yield return null;
            yield return null;
            Assert.IsNotNull(hud.ShipPanel, "우주선 계기 패널이 만들어졌다");
        }

        RectTransform Panel(string name) => (RectTransform)hud.Canvas.transform.Find(name);

        /// <summary>우주선의 지금 읽기 값으로 계산한 착륙 줄 (패널이 읽는 값과 같은 순수 함수)</summary>
        static string ExpectedLanding(Spaceship ship, SpaceshipConfig c)
        {
            LandingReadiness r = ship.Readiness;
            HudText.ShipLandingNumbers(r, ship.TiltDeg, ship.RelativeSpeed, c.landingMaxTiltDeg, c.landingMaxSpeed, out int tilt, out int speed, out int limitTilt, out int limitSpeed);
            return HudText.ShipLanding(r, tilt, speed, limitTilt, limitSpeed);
        }

        /// <summary>착륙 줄이 우주선의 지금 판정과 같고 판정에 맞는 색이다</summary>
        void AssertLandingRow(Spaceship ship, string stage)
        {
            HudShipPanel panel = hud.ShipPanel;
            SpaceshipConfig c = Gm.Config.spaceship;
            Assert.AreEqual(ExpectedLanding(ship, c), panel.LandingContent, stage + ": 착륙 줄 (" + HudShipTestUtil.Describe(ship) + ")");
            Assert.AreEqual(HudShipPanel.LandingColor(ship.Readiness), panel.RowLabel(HudShipPanel.RowLanding).color, stage + ": 착륙 줄 색");
        }

        // ── 켜짐 / 꺼짐 ─────────────────────────────────────────

        [UnityTest]
        public IEnumerator TheShipPanel_IsHiddenUntilYouBoard_AndHidesAgainWhenYouLeave()
        {
            yield return Setup();
            hud.RefreshNow();
            Assert.IsFalse(hud.ShipPanelShown, "걷는 동안에는 꺼져 있다");
            Assert.AreEqual(string.Empty, hud.ShipPanelContent);
            Assert.IsFalse(Panel("ShipPanel").gameObject.activeSelf);
            Assert.AreEqual(HudLayout.ShipPanelRows, hud.ShipPanel.RowCapacity, "줄 상자는 5개");

            HudShipTestUtil.BuildAndBoard(world, out _);
            hud.RefreshNow();
            Assert.IsTrue(hud.ShipPanelShown, "조종 중에는 켜진다");
            Assert.IsTrue(Panel("ShipPanel").gameObject.activeInHierarchy);
            StringAssert.Contains("속도", hud.ShipPanelContent);
            StringAssert.Contains("접지:", hud.ShipPanelContent);

            Assert.IsTrue(Gm.Ships.Disembark(), "착륙한 우주선에서 하차");
            hud.RefreshNow();
            Assert.IsFalse(hud.ShipPanelShown, "내리면 꺼진다");
            Assert.AreEqual(string.Empty, hud.ShipPanelContent);
            Metric.Log("HUD 우주선 계기 패널: 걷는 동안 꺼짐 -> 탑승하면 켜짐 -> 하차하면 꺼짐");
        }

        [UnityTest]
        public IEnumerator TheCameraLine_FollowsTheShipView_WhilePiloting_AndTheCameraRigWhenWalking()
        {
            // 조종 중에는 카메라를 우주선 시스템이 맡는다: 추적 = 3인칭, V 로 조종석 = 1인칭 (독립 검토에서 지적: 이 줄을 단정하는 시험이 없었다)
            yield return Setup();
            hud.RefreshNow();
            Text cameraText = Panel("BottomLeft").Find("Camera").GetComponent<Text>();
            string walking = cameraText.text;
            StringAssert.Contains("[V] 전환", walking);

            HudShipTestUtil.BuildAndBoard(world, out _);
            hud.RefreshNow();
            Assert.AreEqual("카메라  <b>3인칭</b>   [V] 전환", cameraText.text, "탑승하면 추적(3인칭) 시점으로 시작한다");
            Gm.Ships.CockpitView = true;
            hud.RefreshNow();
            Assert.AreEqual("카메라  <b>1인칭</b>   [V] 전환", cameraText.text, "V 로 조종석(1인칭)");
            Gm.Ships.CockpitView = false;
            hud.RefreshNow();
            Assert.AreEqual("카메라  <b>3인칭</b>   [V] 전환", cameraText.text, "다시 추적(3인칭)");

            Assert.IsTrue(Gm.Ships.Disembark());
            hud.RefreshNow();
            Assert.AreEqual(walking, cameraText.text, "내리면 플레이어 카메라 장치의 시점으로 돌아온다");
        }

        [UnityTest]
        public IEnumerator WhilePiloting_WithTheCursorReleased_ThePromptSaysHowToResume_AndThePanelStays()
        {
            // Esc 로 커서를 풀면 조작이 멈추고 하단 안내 줄만 '화면을 클릭하면 조작이 재개됩니다' 가 된다 (계기 패널은 그대로). 조작 재개 > (조종 중이면 빈 줄) 우선순위 (독립 검토에서 지적)
            yield return Setup();
            HudShipTestUtil.BuildAndBoard(world, out _);
            var cursor = new FakeCursor();   // LockState None: 커서가 풀린 상태
            Gm.CursorLockEnabled = true;
            Gm.CursorControl = cursor;
            hud.RefreshNow();
            Assert.IsFalse(Gm.InputLive, "구성: 커서가 풀려 입력이 멈췄다");
            Assert.AreEqual(HudView.PausedPromptText, hud.PromptContent, "조작 재개 안내");
            Assert.IsTrue(hud.ShipPanelShown, "계기 패널은 그대로 켜져 있다");

            cursor.LockState = CursorLockMode.Locked;
            hud.RefreshNow();
            Assert.AreEqual(string.Empty, hud.PromptContent, "커서가 잠겨 조작이 살아 있으면 조종 중에는 안내 줄이 비어 있다");
            Assert.IsTrue(hud.ShipPanelShown);
        }

        // ── 줄 내용 ─────────────────────────────────────────────

        [UnityTest]
        public IEnumerator WhileLanded_ThePanelShowsSpeedBodyAltitudeLandingAndAssistRows_AndTheDisembarkHint()
        {
            yield return Setup();
            Spaceship ship = HudShipTestUtil.BuildAndBoard(world, out _);
            hud.RefreshNow();
            HudShipPanel panel = hud.ShipPanel;
            SpaceshipConfig sc = Gm.Config.spaceship;

            Assert.IsTrue(ship.IsLanded, "구성: 착륙해 있다");
            Assert.AreEqual(HudLayout.ShipPanelRows, panel.VisibleRowCount, "착륙해 있으면 하차 줄까지 5줄");
            Assert.AreEqual("속도  0 m/s   체력 500/500", panel.SpeedContent, "착륙 중 속도와 기체 체력");
            Assert.AreSame(Gm.Planet, ship.NearestBody, "구성: 행성 위 건조소에 앉은 우주선의 가장 가까운 천체는 행성");
            Assert.IsFalse(ship.AltitudeHoldOn, "구성: 고도 자동 유지는 기본이 꺼짐 (9차 6단계)");
            Assert.AreEqual(HudText.ShipAltitude("행성", HudText.Whole(ship.Altitude)) + "   유지 끔 [C]   [R/F] 상하", panel.AltitudeContent);
            StringAssert.StartsWith("행성  고도 ", panel.AltitudeContent);
            StringAssert.EndsWith(" m   유지 끔 [C]   [R/F] 상하", panel.AltitudeContent);
            Assert.AreEqual(ExpectedLanding(ship, sc), panel.LandingContent, "착륙 줄은 우주선의 판정을 따른다");
            Assert.AreEqual(HudShipPanel.LandingColor(ship.Readiness), panel.RowLabel(HudShipPanel.RowLanding).color);
            Assert.AreEqual(HudText.ShipAssist(ship.AssistOn, ship.LevelOn), panel.AssistContent, "보조 장치 줄은 우주선의 켜짐 상태를 따른다");
            Assert.AreEqual(HudText.ShipAssist(sc.assistDefaultOn, sc.levelDefaultOn), panel.AssistContent, "처음 상태는 설정 값");
            Assert.AreEqual("[E] 하차", panel.DisembarkContent, "착륙해 있을 때만 하차 안내");
            Assert.AreEqual(UiKit.Accent, panel.RowLabel(HudShipPanel.RowDisembark).color);

            string[] lines = panel.Content.Split('\n');
            Assert.AreEqual(5, lines.Length, "패널 글자는 보이는 5줄");
            Assert.AreEqual(panel.SpeedContent, lines[HudShipPanel.RowSpeed]);
            Assert.AreEqual(panel.AltitudeContent, lines[HudShipPanel.RowAltitude]);
            Assert.AreEqual(panel.LandingContent, lines[HudShipPanel.RowLanding]);
            Assert.AreEqual(panel.AssistContent, lines[HudShipPanel.RowAssist]);
            Assert.AreEqual("[Space] 이륙   [E] 하차", lines[HudShipPanel.RowDisembark]);
            StringAssert.DoesNotContain("로켓", panel.Content);

            // 모양: 우하단, 알림 줄 위, 위쪽 끝 기준 (순수 계산과 같은 숫자)
            UiBox box = HudLayout.ShipPanel(Cfg, panel.VisibleRowCount, panel.PanelWidth);
            Assert.AreEqual(box.Position.x, panel.Rect.anchoredPosition.x, 1e-3f, "오른쪽 끝 24");
            Assert.AreEqual(box.Position.y, panel.Rect.anchoredPosition.y, 1e-3f, "위쪽 끝");
            Assert.AreEqual(box.Size.y, panel.Rect.sizeDelta.y, 1e-3f, "세로 = 위아래 여백 + 5줄");
            Assert.AreEqual(panel.PanelWidth, panel.Rect.sizeDelta.x, 1e-3f);
            Assert.AreEqual(new Vector2(1f, 0f), panel.Rect.anchorMin, "앵커는 우하단");
            Assert.AreEqual(new Vector2(1f, 1f), panel.Rect.pivot, "피벗은 우상단 (위쪽 끝 고정)");
            Assert.GreaterOrEqual(panel.PanelWidth, HudLayout.ShipPanelWidth);
            Assert.LessOrEqual(panel.PanelWidth, HudLayout.ShipPanelMaxWidth);
            Metric.Log($"HUD 우주선 계기 패널(착륙, 조종 중): {string.Join(" | ", lines)} / 패널 {panel.Rect.sizeDelta.x:F0}x{panel.Rect.sizeDelta.y:F0}");
        }

        [UnityTest]
        public IEnumerator TheAssistAndLevelToggles_RewriteOnlyTheirOwnRow()
        {
            yield return Setup();
            Spaceship ship = HudShipTestUtil.BuildAndBoard(world, out _);
            hud.RefreshNow();
            HudShipPanel panel = hud.ShipPanel;
            bool assist = ship.AssistOn, level = ship.LevelOn;
            int speedWrites = panel.SpeedWriteCount, altitudeWrites = panel.AltitudeWriteCount, landingWrites = panel.LandingWriteCount, assistWrites = panel.AssistWriteCount;

            // X: 감속 보조
            ship.Step(0.016f, new ShipInput { ToggleAssist = true });
            hud.RefreshNow();
            Assert.AreEqual(!assist, ship.AssistOn, "구성: X 로 감속 보조가 바뀌었다");
            Assert.AreEqual(HudText.ShipAssist(!assist, level), panel.AssistContent);
            Assert.AreEqual(assistWrites + 1, panel.AssistWriteCount, "보조 장치 줄만 한 번 다시 만든다");
            Assert.AreEqual(speedWrites, panel.SpeedWriteCount, "속도 줄은 그대로");
            Assert.AreEqual(altitudeWrites, panel.AltitudeWriteCount, "고도 줄은 그대로");
            Assert.AreEqual(landingWrites, panel.LandingWriteCount, "착륙 줄은 그대로");

            // H: 수평 보정
            ship.Step(0.016f, new ShipInput { ToggleLevel = true });
            hud.RefreshNow();
            Assert.AreEqual(!level, ship.LevelOn, "구성: H 로 수평 보정이 바뀌었다");
            Assert.AreEqual(HudText.ShipAssist(!assist, !level), panel.AssistContent);
            Assert.AreEqual(assistWrites + 2, panel.AssistWriteCount);

            // 같은 상태로 다시 갱신하면 안 만든다
            hud.RefreshNow();
            hud.RefreshNow();
            Assert.AreEqual(assistWrites + 2, panel.AssistWriteCount, "그대로이면 다시 만들지 않는다");

            // 다시 X, H: 처음 상태로
            ship.Step(0.016f, new ShipInput { ToggleAssist = true, ToggleLevel = true });
            hud.RefreshNow();
            Assert.AreEqual(assist, ship.AssistOn);
            Assert.AreEqual(level, ship.LevelOn);
            Assert.AreEqual(HudText.ShipAssist(assist, level), panel.AssistContent, "한 스텝에 두 스위치가 함께 바뀌어도 한 번 다시 만든다");
            Assert.AreEqual(assistWrites + 3, panel.AssistWriteCount);
            Assert.AreEqual(speedWrites, panel.SpeedWriteCount);
            Assert.AreEqual(altitudeWrites, panel.AltitudeWriteCount);
            Assert.AreEqual(landingWrites, panel.LandingWriteCount);
            Metric.Log($"HUD 보조 장치 줄: 처음 '{HudText.ShipAssist(assist, level)}' -> X '{HudText.ShipAssist(!assist, level)}' -> H '{HudText.ShipAssist(!assist, !level)}' -> 둘 다 원래대로 (줄을 다시 만든 횟수 3, 다른 줄 0)");
        }

        [UnityTest]
        public IEnumerator TheAltitudeHoldToggle_RewritesOnlyTheAltitudeRow_AndShowsTheOptionNotTheInstantState()
        {
            // 9차 6단계: 고도 줄은 플레이어 옵션(켬/끔 + 키 [C])을 보인다. 토글은 고도 줄만 다시 만들고, 이륙 상승처럼 제어기가 잠깐 도는 순간 상태는 줄을 바꾸지 않는다.
            yield return Setup();
            Spaceship ship = HudShipTestUtil.BuildAndBoard(world, out _);
            hud.RefreshNow();
            HudShipPanel panel = hud.ShipPanel;
            bool hold = ship.AltitudeHoldOn;
            Assert.IsFalse(hold, "구성: 기본은 꺼짐");
            StringAssert.Contains(HudText.ShipAltitudeHold(false), panel.AltitudeContent);
            int speedWrites = panel.SpeedWriteCount, altitudeWrites = panel.AltitudeWriteCount, landingWrites = panel.LandingWriteCount, assistWrites = panel.AssistWriteCount, commandWrites = panel.CommandWriteCount;

            ship.Step(0.016f, new ShipInput { ToggleAltitudeHold = true });
            hud.RefreshNow();
            Assert.AreEqual(!hold, ship.AltitudeHoldOn, "구성: C 로 옵션이 바뀌었다");
            StringAssert.Contains(HudText.ShipAltitudeHold(true), panel.AltitudeContent);
            StringAssert.EndsWith("   [R/F] 상하", panel.AltitudeContent);
            Assert.AreEqual(altitudeWrites + 1, panel.AltitudeWriteCount, "고도 줄만 한 번 다시 만든다");
            Assert.AreEqual(speedWrites, panel.SpeedWriteCount, "속도 줄은 그대로");
            Assert.AreEqual(landingWrites, panel.LandingWriteCount, "착륙 줄은 그대로");
            Assert.AreEqual(assistWrites, panel.AssistWriteCount, "보조 장치 줄은 그대로");
            Assert.AreEqual(commandWrites, panel.CommandWriteCount, "명령 줄은 그대로");

            hud.RefreshNow(); hud.RefreshNow();
            Assert.AreEqual(altitudeWrites + 1, panel.AltitudeWriteCount, "그대로이면 다시 만들지 않는다");

            // 옵션이 꺼진 채 이륙 상승이 도는 동안(IsAltitudeHolding 이 잠깐 참)에는 줄이 '꺼짐'으로 그대로다 - 순간 상태가 아니라 옵션을 보인다
            ship.Step(0.016f, new ShipInput { ToggleAltitudeHold = true });
            hud.RefreshNow();
            StringAssert.Contains(HudText.ShipAltitudeHold(false), panel.AltitudeContent);
            Assert.AreEqual(altitudeWrites + 2, panel.AltitudeWriteCount);
            Metric.Log($"HUD 고도 유지 줄: '{HudText.ShipAltitudeHold(false)}' -> C '{HudText.ShipAltitudeHold(true)}' -> C '{HudText.ShipAltitudeHold(false)}' (고도 줄만 다시 만든 횟수 2, 다른 줄 0)");
        }

        [UnityTest]
        public IEnumerator DuringTheTakeoffClimb_WithTheOptionOff_TheAltitudeRowStillShowsTheOptionOff_NotTheInstantControllerState()
        {
            // 옵션이 꺼진 채 Space 로 이륙하면 이륙 높이까지 오르는 동안 제어기가 잠깐 돈다(IsAltitudeHolding 참). HUD 는 순간 상태가 아니라 옵션을 보여야 줄이 깜박이지 않는다.
            yield return Setup();
            Spaceship ship = HudShipTestUtil.BuildAndBoard(world, out _);
            HudShipPanel panel = hud.ShipPanel;
            Assert.IsFalse(ship.AltitudeHoldOn, "구성: 옵션 꺼짐");
            ship.Step(0.016f, new ShipInput { LandingPressed = true });
            for (int i = 0; i < 12; i++) ship.Step(0.016f, default);
            Assert.IsFalse(ship.IsLanded, "구성: 이륙했다");
            Assert.IsTrue(ship.IsAltitudeHolding, "구성: 이륙 상승 중이라 제어기가 돈다");
            hud.RefreshNow();
            StringAssert.Contains(HudText.ShipAltitudeHold(false), panel.AltitudeContent, "제어기가 돌아도 줄은 옵션('끔')을 보인다");
            StringAssert.DoesNotContain(HudText.ShipAltitudeHold(true), panel.AltitudeContent);
            for (int i = 0; i < 120 && ship.IsAltitudeHolding; i++) { ship.Step(0.016f, default); hud.RefreshNow(); StringAssert.Contains(HudText.ShipAltitudeHold(false), panel.AltitudeContent, "상승 도중 매 프레임 같다"); }
            Assert.IsFalse(ship.IsAltitudeHolding, "구성: 상승이 끝났다");
            hud.RefreshNow();
            StringAssert.Contains(HudText.ShipAltitudeHold(false), panel.AltitudeContent, "상승이 끝나도 같다");
        }

        [UnityTest]
        public IEnumerator TakingOff_HidesTheDisembarkRow_AndKeepsTheTopEdgeOfThePanel()
        {
            yield return Setup();
            Spaceship ship = HudShipTestUtil.BuildAndBoard(world, out _);
            hud.RefreshNow();
            HudShipPanel panel = hud.ShipPanel;
            Vector2 anchored = panel.Rect.anchoredPosition;
            float height = panel.Rect.sizeDelta.y;
            Assert.AreEqual(HudLayout.ShipPanelRows, panel.VisibleRowCount);
            Assert.IsTrue(panel.RowLabel(HudShipPanel.RowDisembark).gameObject.activeSelf, "착륙해 있을 때 하차 줄이 보인다");

            HudShipTestUtil.TakeOffAndRise(ship, 8);
            Assert.IsFalse(ship.IsLanded, "구성: 이륙했다 (" + HudShipTestUtil.Describe(ship) + ")");
            hud.RefreshNow();
            Assert.AreEqual(HudLayout.ShipPanelRows, panel.VisibleRowCount, "비행 중에도 Space 명령 줄이 보인다");
            Assert.IsTrue(panel.RowLabel(HudShipPanel.RowDisembark).gameObject.activeSelf);
            StringAssert.Contains("[Space]", panel.CommandContent);
            Assert.AreEqual(string.Empty, panel.DisembarkContent);
            StringAssert.DoesNotContain("하차", panel.Content);
            Assert.AreEqual(height, panel.Rect.sizeDelta.y, 1e-3f, "같은 줄이 하차에서 착륙 명령 안내로 바뀐다");
            Assert.AreEqual(anchored, panel.Rect.anchoredPosition, "위쪽 끝(앵커 위치)은 그대로 - 나머지 줄은 제자리에 머문다");
            Assert.AreEqual(5, panel.Content.Split('\n').Length);

            Assert.Greater(ship.RelativeSpeed, 1f, "구성: 날고 있으면 속도가 있다 (" + HudShipTestUtil.Describe(ship) + ")");
            Assert.AreEqual(HudText.ShipSpeed(HudText.Whole(ship.RelativeSpeed)) + "   체력 500/500", panel.SpeedContent);
            Assert.AreEqual(HudText.ShipAltitude("행성", HudText.Whole(ship.Altitude)) +
                "   " + HudText.ShipAltitudeHold(ship.AltitudeHoldOn) + "   [R/F] 상하", panel.AltitudeContent);   // 9차 6단계: 순간 상태가 아니라 플레이어 옵션(이륙 상승 중에도 옵션 그대로)
            Metric.Log($"HUD 이륙: 높이 {height:F0}, '{panel.SpeedContent}' / '{panel.AltitudeContent}' / '{panel.CommandContent}'");
        }

        // ── 착륙 줄: 판정 5가지 ─────────────────────────────────

        [UnityTest]
        public IEnumerator TheLandingRow_FollowsTheShipsReadiness_ThroughReadyTooTiltedTiltedAndFastTooFastAndAway()
        {
            yield return Setup();
            Spaceship ship = HudShipTestUtil.BuildAndBoard(world, out _);
            HudShipPanel panel = hud.ShipPanel;
            SpaceshipConfig sc = Gm.Config.spaceship;
            var rows = new List<string>();
            if (!ship.AssistOn) ship.Step(0.016f, new ShipInput { ToggleAssist = true });   // 이 시험은 감속 보조로 낮게 멈춰 뜨는 것에서 시작한다

            // 0) 착륙해 있다: 착륙 줄은 우주선의 판정(멀다)을 따른다
            hud.RefreshNow();
            Assert.IsTrue(ship.IsLanded);
            AssertLandingRow(ship, "착륙해 있음");
            rows.Add("착륙해 있음 '" + panel.LandingContent + "'");

            // 1) 이륙해 낮게 멈춰 뜬다 (위로 짧게 추력 -> 감속 보조가 멈춘다): 수평 · 속도 0 -> 착륙 가능
            HudShipTestUtil.TakeOffAndRise(ship, 3);
            HudShipTestUtil.Drive(ship, default(ShipInput), 6);
            hud.RefreshNow();
            Assert.IsFalse(ship.IsLanded, "구성: 이륙했다 (" + HudShipTestUtil.Describe(ship) + ")");
            Assert.AreEqual(LandingReadiness.Ready, ship.Readiness, "구성: 낮게 멈춰 뜨면 착륙 가능 (" + HudShipTestUtil.Describe(ship) + ")");
            AssertLandingRow(ship, "착륙 가능");
            Assert.AreEqual("접지: 가능", panel.LandingContent);
            Assert.AreEqual(UiKit.Good, panel.RowLabel(HudShipPanel.RowLanding).color, "가능은 초록");
            rows.Add("가능 '" + panel.LandingContent + "'");

            // 2) 기수를 든다 -> 경사 불가
            bool reached = HudShipTestUtil.DriveUntil(ship, new ShipInput { LookDegrees = new Vector2(0f, 6f) }, () => ship.Readiness == LandingReadiness.TooTilted, 40);
            Assert.IsTrue(reached, "구성: 기수를 들면 경사 불가가 된다 (" + HudShipTestUtil.Describe(ship) + ")");
            hud.RefreshNow();
            AssertLandingRow(ship, "경사 불가");
            StringAssert.StartsWith("접지: 불가 (경사 ", panel.LandingContent);
            StringAssert.EndsWith("도 / 최대 " + HudText.Limit(sc.landingMaxTiltDeg) + "도)", panel.LandingContent);
            StringAssert.DoesNotContain("속도", panel.LandingContent, "경사 불가는 속도를 보여 주지 않는다");
            Assert.AreEqual(UiKit.Warn, panel.RowLabel(HudShipPanel.RowLanding).color, "불가는 경고색");
            AssertShownNumbersAgree(ship, sc);
            rows.Add("경사 불가 '" + panel.LandingContent + "'");

            // 3) 기수를 든 채 앞으로 밀면 속도도 넘는다 -> 둘 다 불가
            reached = HudShipTestUtil.DriveUntil(ship, new ShipInput { Thrust = Vector3.forward }, () => ship.Readiness == LandingReadiness.TiltedAndFast, 40);
            Assert.IsTrue(reached, "구성: 기수를 든 채 밀면 경사 · 속도 모두 불가가 된다 (" + HudShipTestUtil.Describe(ship) + ")");
            hud.RefreshNow();
            AssertLandingRow(ship, "경사 · 속도 불가");
            StringAssert.StartsWith("접지: 불가 (경사 ", panel.LandingContent);
            StringAssert.Contains("도 · 속도 ", panel.LandingContent);
            StringAssert.EndsWith(" m/s)", panel.LandingContent);
            StringAssert.DoesNotContain("최대", panel.LandingContent, "둘 다 불가는 한계를 문구에 넣지 않는다");
            Assert.AreEqual(UiKit.Warn, panel.RowLabel(HudShipPanel.RowLanding).color);
            AssertShownNumbersAgree(ship, sc);
            rows.Add("둘 다 불가 '" + panel.LandingContent + "'");

            // 4) 기수를 내리며 계속 밀면 경사는 들어오고 속도만 넘는다 -> 속도 불가
            reached = HudShipTestUtil.DriveUntil(ship, new ShipInput { Thrust = Vector3.forward, LookDegrees = new Vector2(0f, -6f) }, () => ship.Readiness == LandingReadiness.TooFast, 40);
            Assert.IsTrue(reached, "구성: 기수를 내리며 밀면 속도 불가가 된다 (" + HudShipTestUtil.Describe(ship) + ")");
            hud.RefreshNow();
            AssertLandingRow(ship, "속도 불가");
            StringAssert.StartsWith("접지: 불가 (속도 ", panel.LandingContent);
            StringAssert.EndsWith(" m/s / 최대 " + HudText.Limit(sc.landingMaxSpeed) + ")", panel.LandingContent);
            StringAssert.DoesNotContain("경사", panel.LandingContent, "속도 불가는 경사를 보여 주지 않는다");
            Assert.AreEqual(UiKit.Warn, panel.RowLabel(HudShipPanel.RowLanding).color);
            AssertShownNumbersAgree(ship, sc);
            rows.Add("속도 불가 '" + panel.LandingContent + "'");

            // 5) 위로 올라가 착륙 다리를 펴는 고도(60m)보다 높아지면 멀다
            reached = HudShipTestUtil.DriveUntil(ship, new ShipInput { Thrust = new Vector3(0f, 1f, 1f) }, () => ship.Readiness == LandingReadiness.Away, 160);
            Assert.IsTrue(reached, "구성: 충분히 올라가면 착륙할 만큼 가깝지 않다 (" + HudShipTestUtil.Describe(ship) + ")");
            hud.RefreshNow();
            AssertLandingRow(ship, "멀다");
            Assert.AreEqual("접지: -", panel.LandingContent);
            Assert.AreEqual(UiKit.Dim, panel.RowLabel(HudShipPanel.RowLanding).color, "멀다는 흐린 글자");
            Assert.AreEqual(HudLayout.ShipPanelRows, panel.VisibleRowCount);
            rows.Add("멀다 '" + panel.LandingContent + "'");

            Metric.Log("HUD 착륙 줄(실제 비행): " + string.Join(" -> ", rows));
        }

        /// <summary>착륙 줄에 보이는 숫자가 우주선의 실제 값과 1 미만 차이이고 '넘었다'는 이유와 어긋나지 않는다</summary>
        void AssertShownNumbersAgree(Spaceship ship, SpaceshipConfig c)
        {
            HudText.ShipLandingNumbers(ship.Readiness, ship.TiltDeg, ship.RelativeSpeed, c.landingMaxTiltDeg, c.landingMaxSpeed, out int tilt, out int speed, out int limitTilt, out int limitSpeed);
            string info = HudShipTestUtil.Describe(ship) + " -> (" + tilt + ", " + speed + ", " + limitTilt + ", " + limitSpeed + ")";
            if (ship.Readiness == LandingReadiness.TooTilted || ship.Readiness == LandingReadiness.TiltedAndFast)
            {
                Assert.Greater(tilt, HudText.Limit(c.landingMaxTiltDeg), "보이는 경사가 보이는 한계보다 크다: " + info);
                Assert.Less(Math.Abs(tilt - ship.TiltDeg), 1f, "보이는 경사가 실제 경사와 1도 미만 차이: " + info);
            }
            if (ship.Readiness == LandingReadiness.TooFast || ship.Readiness == LandingReadiness.TiltedAndFast)
            {
                Assert.Greater(speed, HudText.Limit(c.landingMaxSpeed), "보이는 속도가 보이는 한계보다 크다: " + info);
                Assert.Less(Math.Abs(speed - ship.RelativeSpeed), 1f, "보이는 속도가 실제 속도와 1 m/s 미만 차이: " + info);
            }
        }

        // ── 줄은 키가 바뀔 때만 다시 만든다 ──────────────────────

        [UnityTest]
        public IEnumerator TheRows_AreRewrittenOnlyWhenTheirKeyChanges()
        {
            yield return Setup();
            Spaceship ship = HudShipTestUtil.BuildAndBoard(world, out _);
            hud.RefreshNow();
            HudShipPanel panel = hud.ShipPanel;
            if (!ship.AssistOn) ship.Step(0.016f, new ShipInput { ToggleAssist = true });
            hud.RefreshNow();

            // 값이 그대로이면 몇 번을 갱신해도 문자열을 만들지 않는다
            int writes = panel.TextWriteCount;
            for (int i = 0; i < 50; i++) hud.RefreshNow();
            Assert.AreEqual(writes, panel.TextWriteCount, "그대로이면 50번 갱신해도 문자열을 만들지 않는다");

            // 낮게 멈춰 뜬다 (착륙 가능): 경사가 몇 도 달라져도 착륙 줄 글자는 그대로다 (가능 문구에 경사가 없다) -> 다시 만들지 않는다
            HudShipTestUtil.TakeOffAndRise(ship, 3);
            HudShipTestUtil.Drive(ship, default(ShipInput), 6);
            hud.RefreshNow();
            Assert.AreEqual(LandingReadiness.Ready, ship.Readiness, "구성: 낮게 멈춰 뜨면 착륙 가능 (" + HudShipTestUtil.Describe(ship) + ")");
            int landingWrites = panel.LandingWriteCount;
            string landingText = panel.LandingContent;
            float tiltBefore = ship.TiltDeg;
            for (int i = 0; i < 4; i++)
            {
                ship.Step(0.05f, new ShipInput { LookDegrees = new Vector2(0f, 1f) });   // 기수를 조금씩 든다
                hud.RefreshNow();
                Assert.AreEqual(LandingReadiness.Ready, ship.Readiness, "구성: 조금 들어서는 아직 가능 (" + HudShipTestUtil.Describe(ship) + ")");
            }
            Assert.Greater(ship.TiltDeg, tiltBefore + 0.2f, "구성: 경사가 실제로 달라졌다 (" + tiltBefore.ToString("F2") + " -> " + ship.TiltDeg.ToString("F2") + ")");
            Assert.AreEqual(landingWrites, panel.LandingWriteCount, "가능 상태에서는 경사가 달라져도 착륙 줄을 다시 만들지 않는다");
            Assert.AreEqual(landingText, panel.LandingContent);

            // 속도 줄은 정수 m/s 가 바뀔 때만: 앞으로 밀면 바뀐다
            int speedWrites = panel.SpeedWriteCount;
            ship.Step(0.05f, new ShipInput { Thrust = Vector3.forward });
            hud.RefreshNow();
            Assert.Greater(panel.SpeedWriteCount, speedWrites, "속도가 달라지면 속도 줄을 다시 만든다");
            Assert.AreEqual(HudText.ShipSpeed(HudText.Whole(ship.RelativeSpeed)) + "   체력 500/500", panel.SpeedContent);
            int after = panel.SpeedWriteCount;
            hud.RefreshNow();
            hud.RefreshNow();
            Assert.AreEqual(after, panel.SpeedWriteCount, "같은 프레임에 다시 갱신하면 안 만든다");
            Metric.Log($"HUD 계기 패널 문자열 갱신: 값이 그대로인 50번 0번, 착륙 가능 상태에서 경사 {tiltBefore:F2} -> {ship.TiltDeg:F2}도 로 달라져도 착륙 줄 0번, 속도 줄은 속도가 바뀔 때만");
        }

        // ── 글자 너비 ───────────────────────────────────────────

        [UnityTest]
        public IEnumerator TheLongestRowTexts_FitInsideThePanel_AtItsMaximumWidth()
        {
            yield return Setup();
            HudConfig cfg = Cfg;
            var holder = new GameObject("Measure (Test)", typeof(RectTransform), typeof(Canvas));   // 글자를 재려면 캔버스 아래에 있어야 HUD 와 같은 조건이다
            world.Track(holder);
            Text label = UiKit.Label(holder.transform, "Measure", cfg.statusFontSize, TextAnchor.MiddleLeft, UiKit.TextMain, 0f, 0f, 2000f, 30f);

            // 가장 긴 줄 후보 (경사 · 속도가 세 자리여도): 착륙 줄 셋 + 보조 장치 줄 넷 + 속도 · 고도 줄
            var candidates = new List<string>
            {
                "속도  1800 m/s   체력 500/500",
                "소행성 H2  고도 12345 m   유지 켬 [C]   [R/F] 상하",
                HudText.ShipAltitude("소행성 H2", 123456) + "   " + HudText.ShipAltitudeHold(true) + "   [R/F] 상하",   // 9차 6단계: 고도 줄의 실제 최장 후보 (여섯 자리 고도 + 새 키 안내)
                "[Space] 이륙   [E] 하차", "[Space] 착륙 불가 · 착륙 공간 부족",
                HudText.ShipLanding(LandingReadiness.TiltedAndFast, 180, 450, 0, 0),
                HudText.ShipLanding(LandingReadiness.TooTilted, 180, 0, 25, 0),
                HudText.ShipLanding(LandingReadiness.TooFast, 0, 450, 0, 10),
                HudText.ShipAssist(true, true),
                HudText.ShipAssist(true, false),
                HudText.ShipAssist(false, true),
                HudText.ShipAssist(false, false),
                HudText.ShipSpeed(1800),
                HudText.ShipAltitude("소행성 H2", 123456),
                HudText.ShipDisembark,
            };
            float widest = 0f;
            string widestText = string.Empty;
            var sb = new StringBuilder();
            foreach (string text in candidates)
            {
                label.text = text;
                float width = label.preferredWidth;
                sb.Append(width.ToString("F0")).Append("px '").Append(text).Append("' / ");
                if (width > widest)
                {
                    widest = width;
                    widestText = text;
                }
            }
            float capacityMax = HudLayout.ShipPanelMaxWidth - cfg.statusSidePadding - cfg.statusWidthSlack;
            float capacityMin = HudLayout.ShipPanelWidth - cfg.statusSidePadding - cfg.statusWidthSlack;
            Assert.LessOrEqual(widest, capacityMax, "가장 긴 줄 '" + widestText + "' " + widest.ToString("F1") + "px 이(가) 최대 가로 " + HudLayout.ShipPanelMaxWidth + " 에서 여백을 뺀 " + capacityMax + "px 안에 들어간다");
            Metric.Log($"HUD 계기 패널 줄 글자 너비(글자 크기 {cfg.statusFontSize}): 가장 긴 줄 {widest:F1}px '{widestText}' (최소 가로 {HudLayout.ShipPanelWidth} 에서 여백을 뺀 {capacityMin}px {(widest <= capacityMin ? "안" : "밖 - 패널이 넓어진다")}, 최대 {capacityMax}px 안) / {sb}");
        }

        // ── 조종 중에는 숨는 것들 ───────────────────────────────

        [UnityTest]
        public IEnumerator WhilePiloting_TheCrosshairTheAimedPanelTheBuildMenuAndThePromptsAreHidden_AndTheyReturnAfterLeaving()
        {
            yield return Setup();
            PlayerController player = Gm.Player;
            var interactor = player.GetComponent<PlayerInteractor>();
            var build = player.GetComponent<BuildController>();
            Vector3 playerDir = (player.transform.position - world.Planet.Center).normalized;
            Turret turret = world.SpawnTurret(world.Offset(playerDir, 6f, player.transform.forward));
            build.OpenMenu();
            yield return null;
            yield return null;
            Assert.AreSame(turret, interactor.AimedBuilding, "구성: 정면 6m 앞의 포탑을 바라본다");
            hud.RefreshNow();
            Assert.IsTrue(Panel("Crosshair").gameObject.activeSelf, "걷는 동안 십자선");
            Assert.IsTrue(Panel("Target").gameObject.activeSelf, "걷는 동안 조준 건물 정보");
            Assert.IsTrue(Panel("BuildMenu").gameObject.activeSelf, "걷는 동안 건설 메뉴");

            // 우주선을 건조해 탑승한다 (먼 건조소). 탑승하면 열려 있던 메뉴가 닫히므로 다시 연다: HUD 는 메뉴 상태가 열려 있어도 조종 중에는 가려야 한다
            HudShipTestUtil.BuildAndBoard(world, out _);
            build.OpenMenu();
            hud.RefreshNow();
            Assert.IsTrue(Gm.Ships.IsPiloting);
            Assert.IsTrue(build.MenuOpen, "구성: 건설 메뉴 상태는 열림");
            Assert.IsFalse(Panel("Crosshair").gameObject.activeSelf, "조종 중에는 십자선이 숨는다");
            Assert.IsFalse(Panel("Target").gameObject.activeSelf, "조종 중에는 조준 건물 정보가 숨는다");
            Assert.IsFalse(Panel("BuildMenu").gameObject.activeSelf, "조종 중에는 건설 메뉴가 숨는다");
            Assert.AreEqual(string.Empty, hud.PromptContent, "조종 중에는 상호작용 안내가 없다");
            Assert.IsTrue(hud.ShipPanelShown);

            // 내리면 돌아온다
            Assert.IsTrue(Gm.Ships.Disembark(), "착륙한 우주선에서 하차");
            hud.RefreshNow();
            Assert.IsFalse(hud.ShipPanelShown);
            Assert.IsTrue(Panel("Crosshair").gameObject.activeSelf, "내리면 십자선이 돌아온다");
            Assert.IsTrue(Panel("BuildMenu").gameObject.activeSelf, "열려 있던 건설 메뉴 상태가 그대로라 메뉴가 돌아온다");
            Metric.Log("HUD 조종 중: 십자선 · 조준 건물 정보 · 건설 메뉴 · 안내 줄 숨김 -> 하차하면 십자선 · 건설 메뉴 복귀");
        }

        // ── 건조소를 바라볼 때의 안내 (건조 · 호출 · 이미 있음) 와 탑승 안내 ─────────

        /// <summary>십자선이 target 을 가리킬 때까지 시선을 위아래로 바꿔 본다 (건조소 충돌체가 낮아 수평으로는 위를 지나칠 수 있다). 못 가리키면 시험 구성 실패</summary>
        IEnumerator AimAt(Building target, PlayerCameraRig rig, PlayerInteractor interactor)
        {
            foreach (float pitch in new[] { 0f, -2f, -4f, -6f, -8f, -10f, -12f })
            {
                rig.SetPitch(pitch);
                yield return null;
                yield return null;
                if (interactor.AimedBuilding == target) yield break;
            }
            Assert.Fail("구성: 십자선이 정면 14m 의 " + target.DisplayName + " 를 가리키지 못했다 (조준 대상 " + (interactor.AimedBuilding != null ? interactor.AimedBuilding.DisplayName : "없음") + ")");
        }

        [UnityTest]
        public IEnumerator TheShipyardPrompts_FollowTheShipsState_AndTheBoardPromptWinsWhenYouAreNextToTheShip()
        {
            yield return Setup();
            PlayerController player = Gm.Player;
            var interactor = player.GetComponent<PlayerInteractor>();
            var rig = player.GetComponent<PlayerCameraRig>();
            ResourceCost cost = Gm.Ships.BuildCost;
            Vector3 playerDir = (player.transform.position - world.Planet.Center).normalized;
            LaunchPad ahead = world.SpawnLaunchPad(world.Offset(playerDir, 14f, player.transform.forward));   // 정면 14m (interactRange 14m 안: 가까운 면)
            Assert.AreEqual("우주선 건조소", ahead.DisplayName, "건조소의 표시 이름");
            ResourceCost missing = world.LeaveShort(cost);
            Assert.IsFalse(Gm.Wallet.CanAfford(cost), "구성: 광석 하나가 부족하다");
            Assert.AreEqual(cost.Wood, Gm.Wallet.Wood);
            Assert.AreEqual(cost.Ore - 1, Gm.Wallet.Ore);
            yield return AimAt(ahead, rig, interactor);

            // ① 우주선이 없고 자원이 모자라다: 건조 안내, 비용이 경고색
            hud.RefreshNow();
            Assert.IsFalse(Gm.Ships.Exists);
            Assert.AreEqual(HudView.ShipBuildPromptText(cost, false), hud.PromptContent, "우주선이 없으면 건조 안내 (자원이 모자라면 비용이 경고색)");
            StringAssert.Contains("<color=#" + UiKit.Hex(UiKit.Warn) + ">" + cost + "</color>", hud.PromptContent);

            // 조준 건물 정보: 새 표시 이름만 보여 주고 로켓 줄은 없다 (3차 3단계: 모든 건물처럼 '전선 연결 n/m' 줄이 하나 붙는다 - 건조소는 일반 건물이라 전선 1개)
            string targetText = Panel("Target").Find("TargetText").GetComponent<Text>().text;
            Assert.IsTrue(Panel("Target").gameObject.activeSelf, "건조소를 바라보면 조준 건물 정보가 뜬다");
            Assert.AreEqual("<size=18><b>우주선 건조소</b>  /  소비전력 없음  <size=15>HP 400/400</size></size>\n전선 연결 0/" + Gm.Config.wire.buildingCapacity, targetText);
            Assert.AreEqual("<size=18><b>우주선 건조소</b>  /  소비전력 없음  <size=15>HP 400/400</size></size>\n전선 연결 0/1", targetText, "기본 설정에서는 제목에 HP400/400, 전선 연결 0/1");
            StringAssert.DoesNotContain("로켓", targetText);
            StringAssert.DoesNotContain("발사 비용", targetText);
            StringAssert.DoesNotContain("비행 시간", targetText);

            // ② 자원이 충분하면 경고색이 없다
            TestWorld.Fund(Gm.Wallet, missing.Wood, missing.Ore);
            hud.RefreshNow();
            Assert.AreEqual(HudView.ShipBuildPromptText(cost, true), hud.PromptContent);
            Assert.AreEqual("[E] 우주선 건조 (비용 " + cost + ")", hud.PromptContent);
            StringAssert.DoesNotContain("<color", hud.PromptContent);
            world.SetFunds(cost.Wood - 1, cost.Ore + 1000);
            hud.RefreshNow();
            Assert.Greater(Gm.Wallet.Amount, cost.Total);
            Assert.AreEqual(HudView.ShipBuildPromptText(cost, false), hud.PromptContent, "광석이 많아도 나무 하나가 부족하면 경고색이다");
            world.SetFunds(cost.Wood, cost.Ore);
            hud.RefreshNow();
            Assert.AreEqual(HudView.ShipBuildPromptText(cost, true), hud.PromptContent);

            // ③ 우주선이 다른 곳(먼 건조소)에 있다: 호출 안내
            LaunchPad far = world.SpawnLaunchPad(TestWorld.Dir(250f, 20f));
            Spaceship ship = HudShipTestUtil.BuildShip(world, far);
            Assert.IsFalse(Gm.Ships.IsShipOn(ahead));
            Assert.IsFalse(Gm.Ships.CanBoard(player, out float farDistance), "구성: 우주선은 멀리 있어 탑승 거리 밖 (" + farDistance + "m)");
            hud.RefreshNow();
            Assert.AreSame(ahead, interactor.AimedBuilding, "구성: 아직 정면의 건조소를 바라본다");
            Assert.AreEqual(HudView.ShipCallPromptText, hud.PromptContent, "우주선이 다른 곳에 있으면 호출 안내");
            Assert.AreEqual("[E] 우주선 호출", hud.PromptContent);

            // ④ 이 건조소 위로 불렀다: 이미 이 건조소 위에 있다
            Assert.IsTrue(Gm.Ships.UseShipyard(ahead, player), "건조소에서 E: 호출");
            Assert.IsTrue(Gm.Ships.IsShipOn(ahead), "구성: 우주선이 이 건조소 위에 앉았다");
            Assert.IsFalse(Gm.Ships.CanBoard(player, out float nearDistance), "구성: 정면 14m 의 우주선은 탑승 거리 밖 (" + nearDistance + "m)");
            hud.RefreshNow();
            Assert.AreEqual(HudView.ShipHerePromptText, hud.PromptContent, "우주선이 이 건조소 위에 있으면 알림만 뜬다는 안내");
            Assert.AreEqual("우주선이 이미 이 건조소 위에 있습니다", hud.PromptContent);

            // ⑤ 우주선 탑승 소켓 가까이 가면 건조소를 바라보고 있어도(조준 정보가 그대로여도) 탑승 안내가 이긴다
            HudShipTestUtil.WalkToBoardSocket(world, ship);
            hud.RefreshNow();
            Assert.AreSame(ahead, interactor.AimedBuilding, "구성: 프레임이 지나지 않아 조준 대상은 그대로 건조소");
            Assert.AreEqual(HudView.ShipBoardPromptText, hud.PromptContent, "탑승 거리 안이면 탑승 안내가 건조 / 호출 안내보다 먼저다");
            Assert.AreEqual("[E] 우주선 탑승", hud.PromptContent);
            Metric.Log($"HUD 건조소 안내: 자원 부족 '{HudView.ShipBuildPromptText(cost, false)}' -> 충분 '{HudView.ShipBuildPromptText(cost, true)}' -> 우주선이 먼 건조소에 있음 '{HudView.ShipCallPromptText}' -> 이 건조소 위로 호출 '{HudView.ShipHerePromptText}' -> 소켓 5m 안 '{HudView.ShipBoardPromptText}' (조준 정보: {targetText})");
        }

        [UnityTest]
        public IEnumerator TheBuildMenu_NamesTheNinthToolTheSpaceshipShipyard()
        {
            yield return Setup();
            var build = Gm.Player.GetComponent<BuildController>();
            build.OpenMenu();
            build.SelectTool(BuildTool.LaunchPad);
            yield return null;
            yield return null;
            hud.RefreshNow();
            string ninth = string.Empty;
            foreach (string line in hud.MenuContent.Split('\n'))
            {
                if (line.Contains("[9]")) ninth = line;
            }
            Assert.IsNotEmpty(ninth, "건설 메뉴에 [9] 줄이 있다");
            StringAssert.Contains("우주선 건조소", ninth);
            StringAssert.Contains(Gm.Buildings.CostOf(BuildingKind.LaunchPad).ToString(), ninth, "건설 비용은 두 성분으로 보인다");
            StringAssert.StartsWith(">", ninth, "9번 도구를 들고 있어 선택 표시가 붙는다");
            StringAssert.DoesNotContain("로켓", hud.MenuContent);
            Metric.Log($"HUD 건설 메뉴 9번 줄: '{ninth}'");
        }
    }
}
