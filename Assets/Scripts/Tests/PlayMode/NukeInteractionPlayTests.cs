using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ProjectMeteor.Tests
{
    public class NukeInteractionPlayTests
    {
        TestWorld world;
        [TearDown] public void Cleanup() => world?.Dispose();

        [Test]
        public void BuildingCosts6510_AndUsesTheSharedPlacementAndWalletRules()
        {
            world = TestWorld.Create();
            var service = world.Gm.Buildings;
            Vector3 point = world.SurfacePoint(Vector3.up);
            world.SetFunds(1085, 5424);
            var refused = service.EvaluateAt(point, Vector3.forward, null, BuildingKind.NukeSilo);
            Assert.AreEqual(PlaceResult.NotEnoughResources, refused.Result);
            Assert.IsNull(service.Place(BuildingKind.NukeSilo, refused));
            Assert.AreEqual(6509, world.Gm.Wallet.Amount);
            TestWorld.Fund(world.Gm.Wallet, 0, 1);
            var valid = service.EvaluateAt(point, Vector3.forward, null, BuildingKind.NukeSilo);
            var built = service.Place(BuildingKind.NukeSilo, valid);
            Assert.IsInstanceOf<NukeSilo>(built);
            Assert.AreEqual(0, world.Gm.Wallet.Amount);
            Assert.AreEqual(30, built.Consumption);
            Assert.AreEqual(1, built.WireCapacity);
        }

        [UnityTest]
        public IEnumerator NKeySelectsTheSilo_TDoesNotOrderEitherSilo_AndHudCachesManualMapHint()
        {
            world = TestWorld.Create(withPlayer: true);
            world.Planet.RotationSpeedDeg = 0;
            var input = new FakeInput();
            GameInput.Source = input;
            world.CreateCamera();
            var player = world.Gm.Player;
            var rig = player.GetComponent<PlayerCameraRig>();
            var interactor = player.GetComponent<PlayerInteractor>();
            var build = player.GetComponent<BuildController>();
            Vector3 up = player.transform.up;
            var silo = (NukeSilo)world.SpawnBuilding(BuildingKind.NukeSilo, world.Offset(up, 14, player.transform.forward));
            var other = (NukeSilo)world.SpawnBuilding(BuildingKind.NukeSilo, world.Offset(up, 80, player.transform.right));
            var hudGo = new GameObject("Nuke HUD test"); world.Track(hudGo);
            var hud = hudGo.AddComponent<HudView>();
            rig.SetPitch(0);
            yield return null; yield return null;
            Assert.AreSame(silo, interactor.AimedBuilding, "실제 카메라 광선으로 사일로 조준");
            input.BuildMenuPressed = true; yield return null; input.BuildMenuPressed = false;
            input.NumberPressed = 15; yield return null; input.NumberPressed = 0;
            Assert.AreEqual(BuildTool.NukeSilo, build.Tool);
            hud.RefreshNow();
            StringAssert.Contains("[N]", hud.MenuContent); StringAssert.Contains("핵 사일로", hud.MenuContent); StringAssert.Contains("나무 1085", hud.MenuContent); StringAssert.Contains("광석 5425", hud.MenuContent);
            build.CloseMenu();
            input.TargetModePressed = true; yield return null; input.TargetModePressed = false;
            yield return null;
            Assert.AreEqual(NukeState.Idle, silo.State); Assert.AreEqual(NukeState.Idle, other.State);
            hud.RefreshNow();
            var label = hud.Canvas.transform.Find("Target/TargetText").GetComponent<Text>();
            StringAssert.Contains("[M] 지도에서 핵 목표 지정", label.text);
            StringAssert.DoesNotContain("[T]", label.text);
            StringAssert.Contains("상태  대기", label.text);
            StringAssert.Contains("재장전", label.text);
            int before = hud.TargetRebuildCount;
            for (int i = 0; i < 20; i++) hud.RefreshNow();
            Assert.AreEqual(before, hud.TargetRebuildCount);
            Assert.AreEqual(0, DefenseRangeView.RangeFor(world.Config, BuildingKind.NukeSilo),
                "a planet-wide coordinate strike has no fixed engagement ring");
        }
    }
}
