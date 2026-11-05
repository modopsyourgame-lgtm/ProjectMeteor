using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 9차 3단계: 위성(발사 · 비용 · 최대 3기 · 거부 · 궤도 · 64배속 · G 키 · 건조소 안내). 위성은 건조소를 바라보고 G 로 발사하고 비용은 우주선 건조 비용과 같다.
    /// 위성 시점 화면과 반경 안 지점 지정은 <see cref="Phase6MapUiPlayTests"/> 의 위성 시험(Phase9SatelliteViewPlayTests)이 본다.
    /// </summary>
    public sealed class Phase9SatelliteSystemPlayTests
    {
        TestWorld world;
        HudView hud;
        FakeInput input;
        GameManager Gm => world.Gm;

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            GameInput.ResetToDevice();
            HudShipTestUtil.DestroyShip(world);
            world?.Dispose();
        }

        IEnumerator Setup(bool withHud = false, float spin = 0f)
        {
            world = TestWorld.Create(null, withPlayer: true, asteroids: false);
            world.Planet.RotationSpeedDeg = spin;
            input = new FakeInput(); GameInput.Source = input;   // 월드를 만들면 입력이 장치로 되돌려지므로 그 뒤에 꽂는다
            world.CreateCamera();
            if (withHud)
            {
                var go = new GameObject("HUD (Test)");
                world.Track(go);
                hud = go.AddComponent<HudView>();
            }
            yield return null; yield return null;
            Assert.IsNotNull(Gm.Satellites, "위성 시스템이 만들어졌다");
            Assert.IsNotNull(Gm.Catalog.satellitePrefab, "카탈로그에 위성 프리팹이 있어야 한다 - 먼저 -Mode build 를 돌린다");
        }

        LaunchPad Pad() => world.SpawnLaunchPad(world.Offset((Gm.Player.transform.position - world.Planet.Center).normalized, 14f, Gm.Player.transform.forward));

        static void AssertSameCost(ResourceCost expected, ResourceCost actual, string what) => Assert.AreEqual(expected, actual, what + ": 기대 " + expected + " 실제 " + actual);

        [UnityTest]
        public IEnumerator Launch_CostsExactlyTheSpaceshipBuildCost_AndStopsAtThree_WithEachInItsOwnOrbitSlot()
        {
            yield return Setup();
            LaunchPad pad = Pad();
            ResourceCost cost = Gm.Satellites.LaunchCost;
            AssertSameCost(Gm.Ships.BuildCost, cost, "위성 비용 = 우주선 건조 비용");
            Assert.AreEqual(2713, cost.Total); Assert.AreEqual(1085, cost.Wood); Assert.AreEqual(1628, cost.Ore);
            world.SetFunds(3 * cost.Wood, 3 * cost.Ore);
            for (int i = 0; i < 3; i++)
            {
                ResourceCost before = Gm.Wallet.Balance;
                Assert.IsTrue(Gm.Satellites.TryLaunch(pad, Gm.Player, out string reason), "위성 " + (i + 1) + ": " + reason);
                AssertSameCost(before - cost, Gm.Wallet.Balance, "위성 " + (i + 1) + " 발사 뒤 잔고");
                Assert.AreEqual(i + 1, Gm.Satellites.Count);
                Satellite s = Gm.Satellites.Get(i);
                Assert.AreEqual(i, s.Slot); Assert.AreEqual("위성 " + (i + 1), s.DisplayName);
                Assert.AreSame(Gm.Config.satellite.orbits[i], s.Orbit, "발사 순서대로 0, 1, 2 번 궤도");
                Assert.AreEqual(0, s.GetComponentsInChildren<Collider>(true).Length, "충돌체가 없다");
                Assert.IsNull(s.GetComponent<CelestialBody>(), "천체가 아니다");
            }
            Assert.AreEqual(ResourceCost.Zero, Gm.Wallet.Balance);
            ResourceCost rich = new ResourceCost(5000, 5000);
            TestWorld.Fund(Gm.Wallet, 5000, 5000);
            Assert.IsFalse(Gm.Satellites.TryLaunch(pad, Gm.Player, out string full));
            StringAssert.Contains("위성은 최대 3기입니다", full);
            Assert.AreEqual(rich, Gm.Wallet.Balance, "넷째는 거부되고 잔고는 그대로");
            Assert.AreEqual(3, Gm.Satellites.Count); Assert.AreEqual(3, Gm.Satellites.LaunchCount);
        }

        [UnityTest]
        public IEnumerator Launch_RefusesWhenEitherResourceIsShort_AndChangesNothing()
        {
            yield return Setup();
            LaunchPad pad = Pad();
            ResourceCost cost = Gm.Satellites.LaunchCost;
            foreach (ResourceKind lacking in new[] { ResourceKind.Ore, ResourceKind.Wood })
            {
                ResourceCost missing = world.LeaveShort(cost, lacking);
                Assert.IsFalse(Gm.Wallet.CanAfford(cost), "구성: " + lacking + " 하나가 부족하다");
                ResourceCost before = Gm.Wallet.Balance;
                Assert.IsFalse(Gm.Satellites.TryLaunch(pad, Gm.Player, out string reason));
                StringAssert.Contains("자원이 부족합니다 (위성 발사 비용 " + cost, reason);
                Assert.AreEqual(before, Gm.Wallet.Balance, lacking + " 부족: 자원 불변");
                Assert.AreEqual(0, Gm.Satellites.Count); Assert.AreEqual(0, Gm.Satellites.LaunchCount);
                Assert.AreEqual(reason, Gm.Satellites.LastMessage);
                Assert.AreEqual(reason, Gm.ToastText, "알림으로도 알린다");
            }
        }

        [UnityTest]
        public IEnumerator Launch_NeedsALiveShipyard_AndAWalkingLivingPlayer_OtherwiseNothingHappens()
        {
            yield return Setup();
            LaunchPad pad = Pad();
            world.SetFunds(Gm.Satellites.LaunchCost.Wood * 2, Gm.Satellites.LaunchCost.Ore * 2);
            ResourceCost balance = Gm.Wallet.Balance;
            Assert.IsFalse(Gm.Satellites.TryLaunch(null, Gm.Player, out _), "건조소를 안 바라보면 아무 일도 없다");
            Assert.IsFalse(Gm.Satellites.TryLaunch(pad, null, out _));
            Gm.Player.BeginRide();
            Assert.IsFalse(Gm.Satellites.TryLaunch(pad, Gm.Player, out _), "우주선에 타고 있으면 안 된다");
            Gm.Player.EndRide(world.Planet, Vector3.up);
            pad.TakeHit(pad.MaxHitPoints * 2f);
            Assert.IsTrue(pad.IsDestroyed);
            Assert.IsFalse(Gm.Satellites.TryLaunch(pad, Gm.Player, out _), "부서진 건조소에서는 안 된다");
            LaunchPad second = world.SpawnLaunchPad(world.Offset((Gm.Player.transform.position - world.Planet.Center).normalized, 30f, Gm.Player.transform.forward));
            Assert.AreEqual(balance, Gm.Wallet.Balance, "거부된 시도는 자원을 쓰지 않는다 (죽기 전까지)");
            Gm.PlayerHealth.TakeHit(Gm.PlayerHealth.MaxHitPoints + 1f);
            Assert.IsTrue(Gm.PlayerHealth.IsDead);
            ResourceCost afterDeath = Gm.Wallet.Balance;   // 죽으면 자원 일부가 떨어진다(기존 규칙) - 그 뒤의 잔고를 기준으로 본다
            Assert.IsFalse(Gm.Satellites.TryLaunch(second, Gm.Player, out _), "죽은 플레이어는 못 한다");
            Assert.AreEqual(afterDeath, Gm.Wallet.Balance); Assert.AreEqual(0, Gm.Satellites.Count);
        }

        [UnityTest]
        public IEnumerator F6_InfiniteResources_LaunchesWithoutPaying_AndTheLimitStillHolds()
        {
            yield return Setup();
            LaunchPad pad = Pad();
            world.Drain();
            Assert.IsTrue(Gm.Dev.TrySetInfiniteResources(true), "개발 도구가 켜진 설정");
            for (int i = 0; i < 3; i++) Assert.IsTrue(Gm.Satellites.TryLaunch(pad, Gm.Player, out string reason), reason);
            Assert.AreEqual(ResourceCost.Zero, Gm.Wallet.Balance, "무한 자원: 지갑은 그대로");
            Assert.IsFalse(Gm.Satellites.TryLaunch(pad, Gm.Player, out string full)); StringAssert.Contains("최대 3기", full);
        }

        [UnityTest]
        public IEnumerator Orbit_IsMeasuredFromRealPositions_FourKilometersHighWithTheSpecifiedPeriodAndInclination()
        {
            yield return Setup();
            LaunchPad pad = Pad();
            TestWorld.Fund(Gm.Wallet, 3 * Gm.Satellites.LaunchCost.Wood, 3 * Gm.Satellites.LaunchCost.Ore);
            for (int i = 0; i < 3; i++) Assert.IsTrue(Gm.Satellites.TryLaunch(pad, Gm.Player, out string reason), reason);
            double radius = Gm.Planet.Radius; DVec3 center = Gm.Planet.CenterExact; Vector3 axis = Gm.Planet.Axis;
            for (int slot = 0; slot < 3; slot++)
            {
                Satellite s = Gm.Satellites.Get(slot); SatelliteOrbitConfig o = s.Orbit;
                double best = 0, previous = s.LaunchedAt;
                // 발사 순간(게임 시간 0)에 궤도 각도가 시작 각도다 (위상은 그것을 맞추도록 정했다)
                Assert.AreEqual(0.0, Math.Abs(((OrbitMath.AngleDeg(s.PhaseDeg, s.LaunchedAt, o.periodSeconds) - o.startAngleDeg) % 360.0 + 540.0) % 360.0 - 180.0), 1e-9);
                for (double t = 0; t <= o.periodSeconds; t += 1.0)
                {
                    DVec3 relative = s.PositionAt(t) - center;
                    Assert.AreEqual(radius + o.altitude, relative.Length, 1e-6, "고도 일정 (슬롯 " + slot + ", t=" + t + ")");
                    double latitude = Math.Asin(DVec3.Dot(relative.Normalized, DVec3.From(axis).Normalized)) * 180.0 / Math.PI;   // 자전축 기준 위도
                    best = Math.Max(best, Math.Abs(latitude));
                }
                Assert.AreEqual(Math.Min(o.inclinationDeg, 180f - o.inclinationDeg), best, .35, "슬롯 " + slot + " 가장 높은 위도 = 기울기");
                Assert.AreEqual(0.0, (s.PositionAt(0) - s.PositionAt(o.periodSeconds)).Length, 1e-6, "한 주기 뒤 같은 자리 (주기 " + o.periodSeconds + "초)");
                Assert.AreEqual(4000f, o.altitude); Assert.AreEqual(1260f, o.periodSeconds);
                Assert.AreEqual(new[] { 80f, 55f, 30f }[slot], o.inclinationDeg);
            }
        }

        [UnityTest]
        public IEnumerator TheSatellitePosition_IsTheSameAtX1X8AndX64_ForTheSamePlayTime_AndTheObjectFollowsIt()
        {
            double[] errors = new double[3];
            int index = 0;
            foreach (int multiplier in new[] { 1, 8, 64 })
            {
                yield return Setup(spin: 0.8f);
                LaunchPad pad = Pad();
                TestWorld.Fund(Gm.Wallet, Gm.Satellites.LaunchCost.Wood, Gm.Satellites.LaunchCost.Ore);
                Assert.IsTrue(Gm.Satellites.TryLaunch(pad, Gm.Player, out string reason), reason);
                Satellite satellite = Gm.Satellites.Get(0);
                world.UseMultiplier(multiplier);
                const double target = 64.0;
                int frames = (int)Math.Round(target * 60.0 / multiplier);
                world.RunSimFrames(frames, 1f / 60f);
                Assert.AreEqual(target, Gm.PlayTime, 0.05, "배속 " + multiplier + " 로 게임 시간 약 " + target + "초");
                // 코루틴은 한 프레임의 Update 뒤 · LateUpdate 앞에 재개된다: 이 프레임의 LateUpdate 가 쓸 게임 시간을 적어 두고 다음 프레임에 오브젝트가 그 시각의 위치인지 본다.
                yield return null;
                double now = Gm.PlayTime;
                yield return null;
                // 독립 오라클: 설정 값 + OrbitMath (Satellite 의 코드 경로를 쓰지 않는다)
                SatelliteOrbitConfig o = Gm.Config.satellite.orbits[0];
                double launchTurns = satellite.LaunchedAt / o.periodSeconds;
                double phase = ((o.startAngleDeg - 360.0 * (launchTurns - Math.Floor(launchTurns))) % 360.0 + 360.0) % 360.0;   // 발사 순간 궤도 각도가 시작 각도가 되는 위상 (오라클: SatelliteMath 를 쓰지 않는다)
                DVec3 expected = Gm.Planet.CenterExact + OrbitMath.Position(Gm.Planet.Axis, OrbitMath.OrbitRadius(Gm.Planet.Radius, o.altitude), o.inclinationDeg, o.ascendingNodeDeg, phase, now, o.periodSeconds);
                errors[index] = (satellite.PositionAt(now) - expected).Length;
                Assert.Less(errors[index], 1e-6, "배속 " + multiplier + ": 해석식과 같은 위치 (오차 m)");
                Assert.Less(Vector3.Distance(satellite.transform.position, expected.ToVector3()), .01f, "배속 " + multiplier + ": 오브젝트가 그 위치를 따라간다");
                Metric.Log($"[P9Satellite] x{multiplier} playTime={now:F4} analyticError={errors[index]:E3} m objectError={Vector3.Distance(satellite.transform.position, expected.ToVector3()):F5} m");
                index++;
                // 월드 정리는 다음 Setup 전에 한다
                GameInput.ResetToDevice(); HudShipTestUtil.DestroyShip(world); world.Dispose(); world = null;
                yield return null;
            }
        }

        // ── G 키와 건조소 안내 ──────────────────────────────────

        IEnumerator AimAt(Building target, PlayerCameraRig rig, PlayerInteractor interactor)
        {
            foreach (float pitch in new[] { 0f, -2f, -4f, -6f, -8f, -10f, -12f })
            {
                rig.SetPitch(pitch);
                yield return null; yield return null;
                if (interactor.AimedBuilding == target) yield break;
            }
            Assert.Fail("구성: 십자선이 정면 14m 의 " + target.DisplayName + " 를 가리키지 못했다");
        }

        [UnityTest]
        public IEnumerator TheGKey_LaunchesOnlyWhileLookingAtTheShipyard_AndTheShipyardPanelShowsTheHint_WithoutChangingItsOwnText()
        {
            yield return Setup(withHud: true);
            PlayerController player = Gm.Player;
            var interactor = player.GetComponent<PlayerInteractor>(); var rig = player.GetComponent<PlayerCameraRig>();
            LaunchPad pad = Pad();
            ResourceCost cost = Gm.Satellites.LaunchCost;
            ResourceCost missing = world.LeaveShort(cost);
            yield return AimAt(pad, rig, interactor);
            hud.RefreshNow();
            // 안내: 자원이 모자라면 비용이 경고색
            string warn = UiKit.Hex(UiKit.Warn);
            Assert.AreEqual(HudView.SatelliteHintText(0, 3, cost, false, warn), hud.SatelliteHintContent);
            StringAssert.Contains("[G] 위성 발사 (0/3)", hud.SatelliteHintContent); StringAssert.Contains("<color=#" + warn + ">", hud.SatelliteHintContent);
            Assert.AreEqual("<size=18><b>우주선 건조소</b>  /  소비전력 없음  <size=15>HP 400/400</size></size>\n전선 연결 0/1",
                hud.Canvas.transform.Find("Target/TargetText").GetComponent<Text>().text, "건조소 패널의 기존 글자는 그대로다");
            // G: 자원이 모자라 거부 - 잔고 불변
            input.SatelliteLaunchPressed = true; yield return null; input.SatelliteLaunchPressed = false; yield return null;
            Assert.AreEqual(0, Gm.Satellites.Count); StringAssert.Contains("자원이 부족합니다", Gm.Satellites.LastMessage);
            // 자원을 채우면 안내가 경고색을 잃고, G 로 발사된다
            TestWorld.Fund(Gm.Wallet, missing.Wood, missing.Ore);
            hud.RefreshNow();
            Assert.AreEqual(HudView.SatelliteHintText(0, 3, cost, true, warn), hud.SatelliteHintContent); StringAssert.DoesNotContain("<color", hud.SatelliteHintContent);
            ResourceCost before = Gm.Wallet.Balance;
            input.SatelliteLaunchPressed = true; yield return null; input.SatelliteLaunchPressed = false; yield return null;
            Assert.AreEqual(1, Gm.Satellites.Count, "G 한 번에 위성 한 기");
            Assert.AreEqual(before - cost, Gm.Wallet.Balance);
            hud.RefreshNow();
            Assert.AreEqual(HudView.SatelliteHintText(1, 3, cost, Gm.Wallet.CanAfford(cost), warn), hud.SatelliteHintContent, "안내가 개수를 따라간다");
            // 건조소를 안 바라보면 G 는 아무 일도 없다 (안내도 사라진다)
            rig.SetPitch(40f); yield return null; yield return null; hud.RefreshNow();
            Assert.AreNotSame(pad, interactor.AimedBuilding);
            Assert.AreEqual(string.Empty, hud.SatelliteHintContent);
            TestWorld.Fund(Gm.Wallet, cost.Wood, cost.Ore);
            ResourceCost held = Gm.Wallet.Balance;
            input.SatelliteLaunchPressed = true; yield return null; input.SatelliteLaunchPressed = false; yield return null;
            Assert.AreEqual(1, Gm.Satellites.Count); Assert.AreEqual(held, Gm.Wallet.Balance, "건조소를 안 바라보면 아무 일도 없다");
            // 모달(지도)이 열려 있으면 조작이 죽어 있어 G 도 듣지 않는다
            yield return AimAt(pad, rig, interactor);
            Gm.MapUi.Open(); yield return null;
            input.SatelliteLaunchPressed = true; yield return null; input.SatelliteLaunchPressed = false; yield return null;
            Assert.AreEqual(1, Gm.Satellites.Count, "지도가 열려 있으면 발사하지 않는다");
            Gm.MapUi.Close();
        }
    }
}
