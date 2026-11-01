using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>실제 결정적 노드와 광선 판정으로 채집을 구동하는 작은 시험 장면.</summary>
    public sealed class GatherTestRig : IDisposable
    {
        public readonly TestWorld World;
        public readonly FakeInput Input;
        public readonly GatheringController Gather;
        public readonly PlayerCameraRig Rig;
        public readonly PlayerInteractor Interactor;
        public readonly Camera Camera;
        public ResourceNode Node { get; private set; }
        public ResourceHandle Handle => new ResourceHandle(World.Planet, Node.Id);
        public GameManager Gm => World.Gm;

        public GatherTestRig(ResourceKind kind)
        {
            World = TestWorld.Create(c =>
            {
                c.resources.spawnClearRadius = 0;
                c.resources.viewRadius = 30;
                c.resources.cellsPerFrame = 200; // 도구 시험은 스트리밍 완료 상태에서 시간을 잰다.
                c.resources.treesPerHectare = kind == ResourceKind.Wood ? 60 : 0;
                c.resources.orePerHectare = kind == ResourceKind.Ore ? 60 : 0;
            }, withPlayer: true, withResources: true);
            World.Planet.RotationSpeedDeg = 0;
            Input = new FakeInput();
            GameInput.Source = Input;
            Camera = World.CreateCamera();
            Rig = Gm.Player.GetComponent<PlayerCameraRig>();
            Gather = Gm.Player.GetComponent<GatheringController>();
            Interactor = Gm.Player.GetComponent<PlayerInteractor>();
            Assert.IsNotNull(Gather, "플레이어 프리팹에 채집 컴포넌트가 있다");
            Gather.enabled = false;
            Gm.Player.enabled = false;
            Gm.Player.GetComponent<PistolWeapon>().enabled = false;
            Interactor.enabled = false;
            Rig.enabled = false;
            Gather.Step(0); // OnDisable의 누름 대기를 해제한다.
            FindAndAim(kind);
            Gather.SelectTool(HeldTool.Gather);
        }

        public void FindAndAim(ResourceKind kind, ResourceNodeId? except = null)
        {
            var cells = new List<ChunkId>();
            var nodes = new List<ResourceNode>();
            ResourceMath.CellsInCap(Vector3.up, .04, Gm.Config.resources.cellDepth, cells);
            foreach (ChunkId cell in cells)
            {
                Gm.Resources.GetNodes(World.Planet, cell, nodes);
                foreach (ResourceNode node in nodes)
                {
                    if (node.Kind != kind || (except.HasValue && node.Id == except.Value)) continue;
                    for (int heading = 0; heading < 4; heading++)
                    {
                        Aim(node, heading * 90f);
                        if (!Gm.Resources.TryPick(Rig.AimRay, Gm.Config.resources.gatherRange, out ResourceHit hit) || hit.Handle.Id != node.Id) continue;
                        Node = node;
                        return;
                    }
                }
            }
            Assert.Fail("구성: 실제 채집 거리에서 조준할 " + kind + " 노드를 찾지 못했다");
        }

        void Aim(ResourceNode node, float heading)
        {
            Vector3 near = World.Ring(node.LocalDirection, 3.5f, heading);
            Vector3 point = World.Planet.Center + node.LocalDirection * (World.Planet.Radius + node.Height * .5f);
            Gm.Player.EnterBody(World.Planet, near, 0, point - World.SurfacePoint(near));
            Rig.SetMode(CameraMode.FirstPerson);
            Rig.Place(1);
            Camera.transform.rotation = Quaternion.LookRotation(point - Camera.transform.position, Gm.Player.transform.up);
            Gm.Resources.UpdateStreaming(World.Planet, Gm.Player.transform.position);
        }

        public void StartHold()
        {
            Input.FireHeld = true;
            Gather.Step(0);
            Assert.IsTrue(Gather.Holding);
            Assert.AreEqual(0, Gather.Progress);
        }

        public void Dispose() => World.Dispose();
    }

    public class GatheringPlayTests
    {
        GatherTestRig scene;
        TestWorld world;
        [TearDown]
        public void Cleanup()
        {
            scene?.Dispose(); scene = null;
            world?.Dispose(); world = null;
        }

        [TestCase(ResourceKind.Wood)]
        [TestCase(ResourceKind.Ore)]
        public void HarvestRequiresTheConfiguredRealTime_AndPaysTheCorrectComponent(ResourceKind kind)
        {
            scene = new GatherTestRig(kind);
            ResourceConfig cfg = scene.Gm.Config.resources;
            float duration = kind == ResourceKind.Wood ? cfg.treeGatherSeconds : cfg.oreGatherSeconds;
            ResourceCost before = scene.Gm.Wallet.Balance;
            scene.StartHold();
            scene.Gather.Step(duration - .01f);
            Assert.AreEqual(before, scene.Gm.Wallet.Balance);
            Assert.Less(scene.Gather.Progress, 1);
            scene.Gather.Step(.01f);
            ResourceCost expected = kind == ResourceKind.Wood ? new ResourceCost(cfg.treeYield, 0) : new ResourceCost(0, cfg.oreYield);
            Assert.AreEqual(before + expected, scene.Gm.Wallet.Balance);
            Assert.AreEqual(expected.Total, scene.Gm.Stats.ResourcesCollected);
        }

        [Test]
        public void HoldingTheSameOre_ContinuesOneYieldPerDuration_UntilTheReserveIsEmpty()
        {
            scene = new GatherTestRig(ResourceKind.Ore);
            ResourceConfig cfg = scene.Gm.Config.resources;
            ResourceCost before = scene.Gm.Wallet.Balance;
            scene.StartHold();
            for (int i = 1; i <= cfg.oreReserve / cfg.oreYield; i++)
            {
                scene.Gather.Step(cfg.oreGatherSeconds);
                Assert.AreEqual(before + new ResourceCost(0, cfg.oreYield * i), scene.Gm.Wallet.Balance);
                Assert.AreEqual(cfg.oreReserve - cfg.oreYield * i, scene.Gm.Resources.Remaining(scene.Handle));
            }
            Assert.IsFalse(scene.Gather.Holding);
            Assert.AreEqual(0, scene.Gather.Progress);
            scene.Gather.Step(10000);
            Assert.AreEqual(before + new ResourceCost(0, cfg.oreReserve), scene.Gm.Wallet.Balance);
        }

        [Test]
        public void ALongFramePaysOnce_AndChangingTargetsCannotCarryProgressOrCatchUp()
        {
            scene = new GatherTestRig(ResourceKind.Ore);
            ResourceCost before = scene.Gm.Wallet.Balance;
            scene.StartHold();
            scene.Gather.Step(10000);
            Assert.AreEqual(before + new ResourceCost(0, 10), scene.Gm.Wallet.Balance);
            scene.Gather.Step(.5f);
            Assert.AreEqual(.5f, scene.Gather.Progress, 1e-5f);
            ResourceNodeId old = scene.Node.Id;
            scene.FindAndAim(ResourceKind.Ore, old);
            scene.Gather.Step(10000);
            Assert.AreEqual(0, scene.Gather.Progress, "새 목표의 첫 프레임은 이전 목표의 시간을 이어받지 않는다");
            Assert.AreEqual(before + new ResourceCost(0, 10), scene.Gm.Wallet.Balance);
            scene.Gather.Step(1);
            Assert.AreEqual(before + new ResourceCost(0, 20), scene.Gm.Wallet.Balance);
        }

        [Test]
        public void ReleasingOrLosingTheTarget_ResetsProgress()
        {
            scene = new GatherTestRig(ResourceKind.Ore);
            ResourceCost before = scene.Gm.Wallet.Balance;
            scene.StartHold(); scene.Gather.Step(.5f);
            scene.Input.FireHeld = false; scene.Gather.Step(100);
            Assert.IsFalse(scene.Gather.Holding); Assert.AreEqual(0, scene.Gather.Progress);
            scene.StartHold(); scene.Gather.Step(.5f);
            Vector3 far = scene.World.Ring(scene.Node.LocalDirection, 20, 0);
            Vector3 point = scene.World.Planet.Center + scene.Node.LocalDirection * (scene.World.Planet.Radius + scene.Node.Height * .5f);
            scene.Gm.Player.EnterBody(scene.World.Planet, far, 0, point - scene.World.SurfacePoint(far));
            scene.Rig.Place(1);
            scene.Camera.transform.rotation = Quaternion.LookRotation(point - scene.Camera.transform.position, scene.Gm.Player.transform.up);
            Assert.IsFalse(scene.Gm.Resources.TryPick(scene.Rig.AimRay, scene.Gm.Config.resources.gatherRange, out _),
                "구성: 플레이어를 옮겨 조준한 자원이 실제 채집 거리 밖에 있어야 한다");
            scene.Gather.Step(100);
            Assert.IsFalse(scene.Gather.Holding); Assert.AreEqual(0, scene.Gather.Progress);
            Assert.AreEqual(before, scene.Gm.Wallet.Balance);
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        public void MenuModalRidingToolSwitchAndDemolition_CancelGathering(int reason)
        {
            scene = new GatherTestRig(ResourceKind.Ore);
            ResourceCost before = scene.Gm.Wallet.Balance;
            scene.StartHold(); scene.Gather.Step(.5f);
            if (reason == 0) scene.Gm.Player.GetComponent<BuildController>().OpenMenu();
            else if (reason == 1) scene.Gm.ModalOpen = true;
            else if (reason == 2) scene.Gm.Player.BeginRide();
            else if (reason == 3) scene.Gather.SelectTool(HeldTool.Pistol);
            else scene.Input.DemolishHeld = true;
            scene.Gather.Step(100);
            Assert.IsFalse(scene.Gather.Holding); Assert.AreEqual(0, scene.Gather.Progress);
            Assert.AreEqual(before, scene.Gm.Wallet.Balance);
        }

        [Test]
        public void ATreeRegrowingUnderAContinuousHold_DoesNotRestartUntilRelease()
        {
            scene = new GatherTestRig(ResourceKind.Wood);
            scene.StartHold(); scene.Gather.Step(scene.Gm.Config.resources.treeGatherSeconds);
            ResourceCost after = scene.Gm.Wallet.Balance;
            scene.Gm.SetPlayTime(scene.Gm.Config.resources.treeRegrowSeconds + 1);
            Assert.IsTrue(scene.Gm.Resources.IsAvailable(scene.Handle));
            scene.Gather.Step(10000);
            Assert.IsFalse(scene.Gather.Holding); Assert.AreEqual(after, scene.Gm.Wallet.Balance);
            scene.Input.FireHeld = false; scene.Gather.Step(0);
            scene.StartHold(); scene.Gather.Step(scene.Gm.Config.resources.treeGatherSeconds);
            Assert.AreEqual(after + new ResourceCost(scene.Gm.Config.resources.treeYield, 0), scene.Gm.Wallet.Balance);
        }

        [Test]
        public void ACloserPhysicalObstacle_BlocksAnalyticResourcePicking_WithoutRemovingTheNode()
        {
            scene = new GatherTestRig(ResourceKind.Ore);
            GameObject blocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            scene.World.Track(blocker);
            blocker.transform.position = scene.Rig.AimRay.GetPoint(1);
            blocker.transform.localScale = Vector3.one * .5f;
            Physics.SyncTransforms();
            scene.Input.FireHeld = true; scene.Gather.Step(100);
            Assert.IsFalse(scene.Gather.Holding);
            Assert.IsTrue(scene.Gm.Resources.IsAvailable(scene.Handle));
            Assert.AreEqual(0, scene.Gm.Stats.ResourcesCollected);
        }

        [Test]
        public void DirectStepConsumesThePassedGameSeconds_WithoutApplyingTheSelectedMultiplierAgain()
        {
            scene = new GatherTestRig(ResourceKind.Ore);
            scene.World.UseMultiplier(64);
            scene.StartHold(); scene.Gather.Step(.5f);
            Assert.AreEqual(.5f, scene.Gather.Progress, 1e-5f);
            Assert.AreEqual(0, scene.Gm.Stats.ResourcesCollected);
            scene.Gather.Step(.5f);
            Assert.AreEqual(10, scene.Gm.Stats.ResourcesCollected);
        }

        [Test]
        public void InvalidFrameTimesDoNotAccumulate_AndInvalidDurationKeepsProgressFinite()
        {
            scene = new GatherTestRig(ResourceKind.Ore);
            scene.StartHold();
            scene.Gather.Step(float.NaN); scene.Gather.Step(float.PositiveInfinity);
            Assert.AreEqual(0, scene.Gather.Progress);
            Assert.AreEqual(0, scene.Gm.Stats.ResourcesCollected);
            scene.Gm.Config.resources.oreGatherSeconds = float.NaN;
            scene.Gather.Step(.01f);
            Assert.AreEqual(10, scene.Gm.Stats.ResourcesCollected);
            Assert.IsFalse(float.IsNaN(scene.Gather.Progress) || float.IsInfinity(scene.Gather.Progress));
        }

        [UnityTest]
        public IEnumerator DigitsSwitchToolsOnlyWithTheMenuClosed_AndGatherSelectionBlocksTheSameFramesPistolShot()
        {
            world = TestWorld.Create(withPlayer: true);
            world.CreateCamera();
            var input = new FakeInput(); GameInput.Source = input;
            var gather = world.Gm.Player.GetComponent<GatheringController>();
            var pistol = world.Gm.Player.GetComponent<PistolWeapon>();
            var build = world.Gm.Player.GetComponent<BuildController>();
            yield return null; yield return null;
            int shots = pistol.ShotsFired;
            input.NumberPressed = 2; input.FireHeld = true;
            yield return null;
            Assert.AreEqual(HeldTool.Gather, gather.Tool);
            Assert.AreEqual(shots, pistol.ShotsFired, "2번을 누른 프레임에도 권총이 먼저 쏘지 않는다");
            input.FireHeld = false; input.NumberPressed = 1; build.OpenMenu();
            yield return null;
            Assert.AreEqual(BuildTool.Extractor, build.Tool);
            Assert.AreEqual(HeldTool.Gather, gather.Tool, "메뉴의1번은 건설 도구다");
            build.CloseMenu();
            yield return null;
            Assert.AreEqual(HeldTool.Pistol, gather.Tool);
            input.NumberPressed = 0;
            gather.SelectTool(HeldTool.Gather);
            pistol.Fire(new Ray(world.Gm.Player.transform.position + world.Gm.Player.transform.up * 2, world.Gm.Player.transform.up));
            Assert.AreEqual(shots + 1, pistol.ShotsFired, "직접 Fire API는 기존 시험을 위해 도구 선택과 독립이다");
        }

        [UnityTest]
        public IEnumerator TheSeparateGatherPrefab_IsVisibleInBothViews_AndHidesThePistol()
        {
            scene = new GatherTestRig(ResourceKind.Ore);
            scene.Gather.enabled = true;
            yield return null;
            GameObject visual = scene.Gather.ToolVisual;
            Assert.IsNotNull(visual); Assert.IsTrue(visual.activeSelf);
            PlayerAvatar avatar = scene.Rig.Avatar;
            foreach (Renderer renderer in avatar.Pistol.GetComponentsInChildren<Renderer>(true)) Assert.IsFalse(renderer.enabled);
            scene.Rig.SetMode(CameraMode.ThirdPerson); scene.Rig.Place(10);
            yield return null;
            Assert.Less(Vector3.Distance(avatar.PalmPosition, visual.transform.position), .001f);
            scene.Rig.SetMode(CameraMode.FirstPerson); scene.Rig.Place(10);
            yield return null;
            Assert.IsTrue(visual.activeSelf);
            Assert.Less(Quaternion.Angle(scene.Camera.transform.rotation, visual.transform.rotation), .001f);
            scene.Gather.SelectTool(HeldTool.Pistol);
            Assert.IsFalse(visual.activeSelf);
            bool anyVisible = false;
            foreach (Renderer renderer in avatar.Pistol.GetComponentsInChildren<Renderer>(true)) anyVisible |= renderer.enabled;
            Assert.IsTrue(anyVisible);
        }

        [Test]
        public void ResourceTemplates_HaveNoCollidersOrNodeScripts_AndUseInstancedAssetMaterials()
        {
            world = TestWorld.Create();
            foreach (GameObject prefab in new[] { world.Catalog.treePrefab, world.Catalog.orePrefab, world.Catalog.gatherToolPrefab })
            {
                Assert.IsNotNull(prefab);
                Assert.IsEmpty(prefab.GetComponentsInChildren<Collider>(true));
                Assert.IsEmpty(prefab.GetComponentsInChildren<MonoBehaviour>(true));
                Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);
                Assert.IsNotEmpty(renderers);
                foreach (Renderer renderer in renderers)
                {
                    Assert.IsTrue(renderer.sharedMaterial.enableInstancing);
#if UNITY_EDITOR
                    Assert.IsTrue(UnityEditor.AssetDatabase.Contains(renderer.sharedMaterial));
#endif
                }
            }
        }
    }
}
