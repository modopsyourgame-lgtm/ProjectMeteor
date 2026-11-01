using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    public class HudGatherTests
    {
        GatherTestRig scene;
        HudView hud;

        [TearDown]
        public void Cleanup() { scene?.Dispose(); scene = null; }

        IEnumerator Setup()
        {
            scene = new GatherTestRig(ResourceKind.Ore);
            var go = new GameObject("Gather HUD test");
            scene.World.Track(go);
            hud = go.AddComponent<HudView>();
            yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator EmptyOrResourceSlots_HaveNoTool_AndTheAdapterDoesNotCreateAMissingPistol()
        {
            yield return Setup();
            scene.Gm.Inventory.SelectHotbar(2); hud.RefreshNow();
            Assert.AreEqual(HeldTool.None, scene.Gather.Tool);
            Assert.AreEqual(GatheringController.EmptyHint, hud.PromptContent);
            Assert.IsTrue(scene.Gm.Inventory.TryMoveOrMergeOrSwap(new SlotRef(InventoryArea.Hotbar, 0), new SlotRef(InventoryArea.Storage, 29)));
            int version = scene.Gm.Inventory.Version;
            scene.Gather.SelectTool(HeldTool.Pistol);
            Assert.AreEqual(2, scene.Gm.Inventory.SelectedIndex);
            Assert.AreEqual(HeldTool.None, scene.Gather.Tool);
            Assert.AreEqual(version, scene.Gm.Inventory.Version, "a missing hotbar tool adapter never creates or moves an item");
            Assert.IsTrue(scene.Gm.Inventory.TryAdd(ItemId.Ore, 1));
            int oreSlot = -1;
            for (int i = 0; i < scene.Gm.Inventory.StorageCount; i++)
                if (scene.Gm.Inventory.GetSlot(new SlotRef(InventoryArea.Storage, i)).Id == ItemId.Ore) { oreSlot = i; break; }
            Assert.GreaterOrEqual(oreSlot, 0);
            Assert.IsTrue(scene.Gm.Inventory.TryMoveOrMergeOrSwap(new SlotRef(InventoryArea.Storage, oreSlot), new SlotRef(InventoryArea.Hotbar, 2)));
            hud.RefreshNow();
            Assert.AreEqual(HeldTool.None, scene.Gather.Tool);
            Assert.AreEqual(GatheringController.EmptyHint, hud.PromptContent);
        }

        [UnityTest]
        public IEnumerator ARealGatherHold_ReusesTheNamedBar_AndTheSteadyControllerAndHudAllocateNothing()
        {
            yield return Setup();
            scene.StartHold(); scene.Gather.Step(.5f);
            hud.RefreshNow();
            Assert.IsTrue(hud.HoldBar.Visible);
            Assert.AreEqual(50, hud.HoldBar.Percent);
            Assert.AreEqual("채집 50%  광석", hud.HoldBar.Label);
            Assert.AreEqual(hud.HoldBar.Label, hud.PromptContent);
            Action refresh = () => { scene.Gather.Step(0); hud.RefreshNow(); hud.RefreshMarkersNow(); };
            for (int i = 0; i < 10; i++) refresh();
            int writes = hud.HoldBar.LabelWriteCount;
            string sameLabel = hud.HoldBar.Label;
            long bytes = HudAllocationPlayTests.MeasureMinBytes(1000, refresh);
            Assert.AreEqual(0L, bytes, "진행 정수가 그대로인 실제 채집+HUD 갱신은 할당 0");
            Assert.AreEqual(writes, hud.HoldBar.LabelWriteCount, "중간 Hide가 없어 라벨을 다시 만들지 않는다");
            Assert.AreSame(sameLabel, hud.HoldBar.Label);
            Metric.Log("채집 정상 상태: 도구Step(0)+HUD/마커1000회 관리 할당 " + bytes + "바이트, 막대 라벨 재생성0");
        }

        [UnityTest]
        public IEnumerator DemolitionHasPriorityOverGathering_AndTheBarReturnsToGatherWithoutASecondOverlay()
        {
            yield return Setup();
            scene.StartHold(); scene.Gather.Step(.5f);
            Turret turret = scene.World.SpawnTurret(Vector3.down);
            scene.Interactor.StepDemolish(0, true, true, turret);
            scene.Interactor.StepDemolish(.4f, true, true, turret);
            hud.RefreshNow();
            Assert.AreEqual("철거 40%  기관총 포탑", hud.HoldBar.Label);
            Assert.AreEqual(hud.HoldBar.Label, hud.PromptContent);
            Assert.AreEqual(1, CountBars(), "철거와 채집이 하나의 막대를 공유한다");
            scene.Interactor.StepDemolish(0, false, true, turret);
            hud.RefreshNow();
            Assert.AreEqual("채집 50%  광석", hud.HoldBar.Label);
            scene.Input.FireHeld = false; scene.Gather.Step(0); hud.RefreshNow();
            Assert.IsFalse(hud.HoldBar.Visible);
        }

        int CountBars()
        {
            int count = 0;
            foreach (Transform child in hud.Canvas.transform) if (child.name == "HoldBar") count++;
            return count;
        }

        [UnityTest]
        public IEnumerator ToolHintsAppearOutsideTheBuildMenu_AndFitThePrompt()
        {
            yield return Setup();
            hud.RefreshNow();
            Assert.AreEqual(GatheringController.GatherHint, hud.PromptContent);
            var prompt = hud.Canvas.transform.Find("Prompt/PromptText").GetComponent<UnityEngine.UI.Text>();
            Assert.LessOrEqual(prompt.preferredWidth, prompt.rectTransform.rect.width);
            Assert.LessOrEqual(prompt.preferredHeight, prompt.rectTransform.rect.height);
            scene.Gather.SelectTool(HeldTool.Pistol); hud.RefreshNow();
            Assert.AreEqual(GatheringController.PistolHint, hud.PromptContent);
            var build = scene.Gm.Player.GetComponent<BuildController>();
            build.OpenMenu();
            scene.Input.NumberPressed = 2; scene.Gather.Step(0); hud.RefreshNow();
            Assert.AreEqual(HeldTool.Pistol, scene.Gather.Tool);
            StringAssert.DoesNotContain("채집 도구", hud.PromptContent, "메뉴의 숫자키 안내와 무기 안내를 섞지 않는다");
        }

        [UnityTest]
        public IEnumerator DisablingTheField_CancelsTheHold_AndDoesNotOfferAnUnavailableGatherTool()
        {
            yield return Setup();
            scene.StartHold(); scene.Gather.Step(.5f); hud.RefreshNow();
            Assert.IsTrue(hud.HoldBar.Visible);
            scene.Gm.Resources.enabled = false;
            scene.Gather.Step(0); hud.RefreshNow();
            Assert.IsFalse(scene.Gather.Holding);
            Assert.AreEqual(0, scene.Gather.Progress);
            Assert.IsFalse(hud.HoldBar.Visible);
            Assert.AreEqual(string.Empty, hud.PromptContent, "레거시 씬 opt-out 상태에서는 채집 안내를 제공하지 않는다");
        }
    }
}
