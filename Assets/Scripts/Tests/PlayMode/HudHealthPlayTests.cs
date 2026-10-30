using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ProjectMeteor.Tests
{
    public sealed class HudHealthPlayTests
    {
        static readonly PropertyInfo AimProperty = typeof(PlayerInteractor).GetProperty("AimedBuilding");
        TestWorld world;
        HudView hud;
        PlayerInteractor interactor;
        Text target;
        GameManager Gm => world.Gm;

        [UnitySetUp]
        public IEnumerator Setup()
        {
            world = TestWorld.Create(withPlayer: true, withHeadquarters: true);
            world.Planet.RotationSpeedDeg = 0;
            GameInput.Source = new FakeInput();
            world.CreateCamera();
            var go = new GameObject("Health HUD test"); world.Track(go);
            hud = go.AddComponent<HudView>();
            yield return null; yield return null;
            Gm.enabled = false; // 표시 정수의 경계는 시험이 게임 시계로 직접 움직인다.
            interactor = Gm.Player.GetComponent<PlayerInteractor>(); interactor.enabled = false;
            target = hud.Canvas.transform.Find("Target/TargetText").GetComponent<Text>();
        }

        [TearDown] public void Cleanup() => world?.Dispose();

        void Aim(Building building) { AimProperty.SetValue(interactor, building); hud.RefreshNow(); }

        void Stable()
        {
            Action refresh = () => { hud.RefreshNow(); hud.RefreshMarkersNow(); };
            for (int i = 0; i < 10; i++) refresh();
            int writes = hud.Vitals.WriteCount, targets = hud.TargetRebuildCount;
            string text = hud.Vitals.Content, prompt = hud.PromptContent;
            long bytes = HudAllocationPlayTests.MeasureMinBytes(1000, refresh);
            Assert.AreEqual(0, bytes, "체력·수리·사망 표시 정수가 그대로인 전체 HUD는 할당 0");
            Assert.AreEqual(writes, hud.Vitals.WriteCount);
            Assert.AreEqual(targets, hud.TargetRebuildCount);
            Assert.AreSame(text, hud.Vitals.Content); Assert.AreSame(prompt, hud.PromptContent);
        }

        [Test]
        public void VitalsShowPlayerAndHeadquartersHp_AndStableDamagedRepairStateAllocatesNothing()
        {
            Gm.PlayerHealth.TakeHit(25.25f);
            Gm.Headquarters.TakeHit(100.25f);
            world.Fund(10000, 10000);
            Aim(Gm.Headquarters);
            StringAssert.Contains("플레이어  75 / 100", hud.Vitals.Content);
            StringAssert.Contains("본부  900 / 1000", hud.Vitals.Content);
            StringAssert.Contains("[R] 수리", hud.PromptContent);
            StringAssert.DoesNotContain("[X]", hud.PromptContent, "철거할 수 없는 본부도 R 수리는 안내한다");
            Stable();
        }

        [Test]
        public void EveryKindShowsHpInItsExistingTitleRow_AndAllSeventeenTitlesFit()
        {
            foreach (BuildingKind kind in Enum.GetValues(typeof(BuildingKind)))
            {
                Building building = world.SpawnBuilding(kind, Vector3.down);
                Aim(building);
                string first = target.text.Split('\n')[0];
                StringAssert.Contains("HP " + Mathf.CeilToInt(building.HitPoints) + "/" + Mathf.CeilToInt(building.MaxHitPoints), first, kind.ToString());
                StringAssert.Contains(building.DisplayName, first, kind.ToString());
                Assert.LessOrEqual(target.preferredWidth + 16, ((RectTransform)target.transform.parent).rect.width + .1f, kind + " 기존 패널 가로");
                Assert.LessOrEqual(target.preferredHeight + 10, ((RectTransform)target.transform.parent).rect.height + .1f, kind + " HP가 새 줄을 늘리지 않는다");
                building.Dismantle();
            }
        }

        [Test]
        public void LaunchPadHpKeysComeBeforeTheEarlyReturn_AndCeilHpOnlyRebuildsAtVisibleBoundaries()
        {
            Building pad = world.SpawnBuilding(BuildingKind.LaunchPad, Vector3.down);
            Aim(pad);
            int count = hud.TargetRebuildCount;
            pad.TakeHit(.1f); hud.RefreshNow();
            Assert.AreEqual(count, hud.TargetRebuildCount, "399.9도 제목의 올림 HP400이다");
            pad.TakeHit(1); hud.RefreshNow();
            Assert.AreEqual(count + 1, hud.TargetRebuildCount);
            StringAssert.Contains("HP 399/400", target.text.Split('\n')[0]);
            Gm.Config.health.hitPointsByKind[(int)BuildingKind.LaunchPad] = 450;
            hud.RefreshNow();
            Assert.AreEqual(count + 2, hud.TargetRebuildCount);
            StringAssert.Contains("/450", target.text.Split('\n')[0]);
            Stable();
        }

        [Test]
        public void RepairPromptKeysCoverBothPriceComponentsAndEachAffordabilityShortage()
        {
            Headquarters hq = Gm.Headquarters;
            hq.TakeHit(500);
            ResourceCost cost = Gm.Buildings.RepairCostOf(hq);
            world.SetFunds(cost.Wood, cost.Ore);
            Aim(hq);
            StringAssert.Contains(cost.ToString(), hud.PromptContent);
            StringAssert.DoesNotContain("<color", hud.PromptContent);
            world.SetFunds(cost.Wood - 1, cost.Ore + 1000); hud.RefreshNow();
            StringAssert.Contains("<color", hud.PromptContent, "광석이 충분해도 나무 부족");
            world.SetFunds(cost.Wood + 1000, cost.Ore - 1); hud.RefreshNow();
            StringAssert.Contains("<color", hud.PromptContent, "나무가 충분해도 광석 부족");
            world.Fund(10000, 10000); hud.RefreshNow();
            string original = hud.PromptContent;
            int total = Gm.Config.headquarters.repairReferenceCost;
            Gm.Config.headquarters.repairReferenceWood += 20;
            hud.RefreshNow();
            Assert.AreEqual(total, Gm.Config.headquarters.repairReferenceCost);
            Assert.AreNotEqual(original, hud.PromptContent, "수리 총점이 같아도 두 성분이 바뀌면 갱신한다");
            StringAssert.Contains(Gm.Buildings.RepairCostOf(hq).ToString(), hud.PromptContent);
            Stable();
        }

        [Test]
        public void DeathHidesAimMenuAndHolds_AndTheCeilRespawnCountdownIsCached()
        {
            Building turret = world.SpawnTurret(Vector3.down);
            Aim(turret);
            interactor.StepDemolish(0, true, true, turret); interactor.StepDemolish(.4f, true, true, turret);
            Gm.Player.GetComponent<BuildController>().OpenMenu();
            hud.RefreshNow(); Assert.IsTrue(hud.HoldBar.Visible);
            double deathAt = Gm.PlayTime;
            Gm.PlayerHealth.TakeHit(100); hud.RefreshNow();
            StringAssert.Contains("플레이어  0 / 100", hud.Vitals.Content);
            StringAssert.Contains("부활까지 5초", hud.Vitals.Content);
            Assert.IsFalse(hud.Canvas.transform.Find("Crosshair").gameObject.activeSelf);
            Assert.IsFalse(target.transform.parent.gameObject.activeSelf);
            Assert.IsFalse(hud.Canvas.transform.Find("BuildMenu").gameObject.activeSelf);
            Assert.IsFalse(hud.HoldBar.Visible);
            Assert.AreEqual(string.Empty, hud.PromptContent);
            int writes = hud.Vitals.WriteCount;
            Gm.SetPlayTime(deathAt + .25); hud.RefreshNow();
            Assert.AreEqual(writes, hud.Vitals.WriteCount);
            Gm.SetPlayTime(deathAt + 1.01); hud.RefreshNow();
            Assert.AreEqual(writes + 1, hud.Vitals.WriteCount);
            StringAssert.Contains("부활까지 4초", hud.Vitals.Content);
            Stable();
            Gm.SetPlayTime(deathAt + 5); Gm.PlayerHealth.SimStep(0); hud.RefreshNow();
            StringAssert.DoesNotContain("부활까지", hud.Vitals.Content);
            StringAssert.Contains("플레이어  100 / 100", hud.Vitals.Content);
            Assert.IsTrue(hud.Canvas.transform.Find("Crosshair").gameObject.activeSelf);
        }

        [Test]
        public void GameOverReasonAndRestartReadinessAreIndependentCacheInputs()
        {
            Gm.EndGame(GameOverReason.HeadquartersDestroyed); hud.RefreshNow();
            Text body = hud.Canvas.transform.Find("GameOver/BodyRect/Body").GetComponent<Text>();
            StringAssert.Contains("본부가 파괴되었습니다", body.text);
            StringAssert.DoesNotContain("[R]", body.text, "유예 중 R 수리의 마지막 누름이 재시작 안내가 되지 않는다");
            Gm.Config.health.restartGraceSeconds = 0; hud.RefreshNow();
            StringAssert.Contains("[R] 다시 시작", body.text);
            Stable();
        }

        [Test]
        public void VitalsAndTheLongestDeathTextFitTheirFixedBox_AndMissingHqShowsADash()
        {
            Gm.PlayerHealth.TakeHit(100); hud.RefreshNow();
            Text label = hud.Vitals.Rect.Find("VitalsText").GetComponent<Text>();
            Assert.LessOrEqual(label.preferredWidth + 24, hud.Vitals.Rect.rect.width);
            Assert.LessOrEqual(label.preferredHeight + 12, hud.Vitals.Rect.rect.height);
            Assert.AreEqual(new Vector2(330, 96), hud.Vitals.Rect.sizeDelta);
            Assert.AreEqual(new Vector2(24, 84), hud.Vitals.Rect.anchoredPosition);
            Gm.Headquarters.Dismantle(); hud.RefreshNow();
            StringAssert.Contains("본부  -", hud.Vitals.Content);
        }
    }
}
