using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 시험용 건물 (5차 1단계 철거 시험): 철거 불가 사유(<see cref="Reason"/>)를 시험이 마음대로 바꿀 수 있는 가장 작은 건물이다.
    /// 5단계의 본부가 <see cref="Building.DemolishBlockReason"/> 을 override 하는 것과 같은 모양이라, 본부가 생기기 전에 "사유가 있는 건물은 철거되지 않는다" 규칙을 시험한다.
    /// 종류는 포탑이다 (설치비 · 점유 반경 규칙이 포탑과 같고, 종류로 형 변환하는 시스템이 없다).
    /// </summary>
    public sealed class DemolishProbeBuilding : Building
    {
        /// <summary>null 이면 철거할 수 있고, 아니면 철거를 막는 사유 문장</summary>
        public string Reason;

        public override BuildingKind Kind => BuildingKind.Turret;
        public override string DisplayName => "철거 시험 건물";
        public override string DemolishBlockReason => Reason;
    }

    /// <summary>
    /// 건물 철거 (5차 1단계): <see cref="BuildingService.CanDemolish"/> / <see cref="BuildingService.RefundOf"/> / <see cref="BuildingService.TryDemolish"/> 의 규칙과
    /// <see cref="PlayerInteractor"/> 의 X 길게 누르기 흐름. 프레임이 없는 [Test] 는 <see cref="PlayerInteractor.StepDemolish"/> 이음매(누름 · 허용 · 조준 건물을 값으로 받는다)를 고정 dt 로 직접 부르고,
    /// 실제 Update 루프는 [UnityTest] 가 FakeInput 과 <c>Time.captureDeltaTime</c> 으로 본다.
    /// <b>환불</b>: 설치비 100% (손상 · 전원과 무관, 전선 기둥 본체도 100%), 업그레이드에 쓴 비용 50%, 붙은 전선은 지불액 그대로 - 합친 알림 한 문장 "철거: 건물 +A, 전선 +B".
    /// 운석 파괴(Break)와 내부 제거(Dismantle)는 건물 본체를 환불하지 않는 기존 규칙 그대로다.
    /// <b>불가</b>: 사유가 있는 건물(시험용 건물 · 경보 / 발사 중인 핵 사일로)은 아무것도 바꾸지 않고 거절한다.
    /// <b>길게 누르기</b>: 1초(실제 시간)를 채워야 철거되고 짧게 떼면 취소, 시선이 벗어나거나 우주선을 타거나 모달이 열리거나 게임이 끝나면 취소되며, 그런 상태에서 누르기 시작한 것은 상태가 돌아와도 시작하지 않는다.
    /// 키를 누르는 순간의 틱은 시간을 세지 않는다 (<see cref="HoldProgress"/>) - 그래서 "1초 누름" 은 누른 틱 하나 + 합이 1초인 틱들이다.
    /// </summary>
    public class DemolishPlayTests
    {
        const float Dt = 1f / 60f;

        static readonly Vector3 Origin = TestWorld.Dir(30f, 20f);

        /// <summary>철거 시험이 도는 16가지 건물 종류 (추출기 3종 포함).</summary>
        static readonly BuildingKind[] Kinds =
        {
            BuildingKind.Extractor, BuildingKind.Turret, BuildingKind.MissileLauncher, BuildingKind.Laser, BuildingKind.ShieldGenerator, BuildingKind.Radar, BuildingKind.Pylon,
            BuildingKind.LaunchPad, BuildingKind.Transmitter, BuildingKind.Receiver, BuildingKind.WirePoleMk1, BuildingKind.WirePoleMk2, BuildingKind.WirePoleMk3, BuildingKind.NukeSilo, BuildingKind.ExtractorTier2, BuildingKind.ExtractorTier3,
        };

        TestWorld world;
        FakeInput input;
        PlayerController player;
        PlayerInteractor interactor;

        GameManager Gm => world.Gm;
        BuildingService Service => world.Gm.Buildings;
        PowerNetwork Power => world.Gm.Power;
        int Wallet => world.Gm.Wallet.Amount;

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            if (world != null) world.Dispose();   // 입력도 장치로 되돌린다
            world = null;
            input = null;
            player = null;
            interactor = null;
        }

        /// <summary>시험 세계를 만든다. 행성은 돌지 않는다 (건물이 플레이어 앞에서 밀려나지 않게). withPlayer 면 실제 게임처럼 플레이어를 스폰하고 FakeInput 을 꽂는다.</summary>
        void Make(System.Action<GameConfig> tweak = null, bool withPlayer = false)
        {
            world = TestWorld.Create(tweak, withPlayer: withPlayer);
            world.Planet.RotationSpeedDeg = 0f;
            input = new FakeInput();
            GameInput.Source = input;   // TestWorld.Create 가 입력을 장치로 되돌리므로 만든 뒤에 꽂는다
            if (!withPlayer) return;
            player = world.Gm.Player;
            Assert.IsNotNull(player, "withPlayer: 실제 플레이어가 있다");
            interactor = player.GetComponent<PlayerInteractor>();
            Assert.IsNotNull(interactor, "플레이어에 PlayerInteractor 가 있다");
        }

        /// <summary>설정에 적힌 설치비 (BuildingService.CostOf 와 따로 설정 필드를 직접 읽는다 - 환불 기준을 독립적으로 확인하려는 것)</summary>
        static int ConfiguredCost(GameConfig c, BuildingKind kind)
        {
            switch (kind)
            {
                case BuildingKind.Extractor: return c.build.extractorCost;
                case BuildingKind.ExtractorTier2: return c.build.extractorTier2Cost;
                case BuildingKind.ExtractorTier3: return c.build.extractorTier3Cost;
                case BuildingKind.Turret: return c.build.turretCost;
                case BuildingKind.MissileLauncher: return c.build.missileLauncherCost;
                case BuildingKind.Laser: return c.build.laserCost;
                case BuildingKind.ShieldGenerator: return c.build.shieldGeneratorCost;
                case BuildingKind.Radar: return c.build.radarCost;
                case BuildingKind.Pylon: return c.build.pylonCost;
                case BuildingKind.LaunchPad: return c.build.launchPadCost;
                case BuildingKind.Transmitter: return c.build.transmitterCost;
                case BuildingKind.Receiver: return c.build.receiverCost;
                case BuildingKind.WirePoleMk1: return c.build.wirePoleMk1Cost;
                case BuildingKind.WirePoleMk2: return c.build.wirePoleMk2Cost;
                case BuildingKind.WirePoleMk3: return c.build.wirePoleMk3Cost;
                case BuildingKind.NukeSilo: return c.nuke.buildCost;
                default:
                    Assert.Fail("설치비를 모르는 건물 종류: " + kind);
                    return -1;
            }
        }

        static ResourceCost ConfiguredPair(GameConfig c, BuildingKind kind)
        {
            int wood;
            switch (kind)
            {
                case BuildingKind.Extractor: wood = c.build.extractorWood; break;
                case BuildingKind.ExtractorTier2: wood = c.build.extractorTier2Wood; break;
                case BuildingKind.ExtractorTier3: wood = c.build.extractorTier3Wood; break;
                case BuildingKind.Turret: wood = c.build.turretWood; break;
                case BuildingKind.MissileLauncher: wood = c.build.missileLauncherWood; break;
                case BuildingKind.Laser: wood = c.build.laserWood; break;
                case BuildingKind.ShieldGenerator: wood = c.build.shieldGeneratorWood; break;
                case BuildingKind.Radar: wood = c.build.radarWood; break;
                case BuildingKind.Pylon: wood = c.build.pylonWood; break;
                case BuildingKind.LaunchPad: wood = c.build.launchPadWood; break;
                case BuildingKind.Transmitter: wood = c.build.transmitterWood; break;
                case BuildingKind.Receiver: wood = c.build.receiverWood; break;
                case BuildingKind.WirePoleMk1: wood = c.build.wirePoleMk1Wood; break;
                case BuildingKind.WirePoleMk2: wood = c.build.wirePoleMk2Wood; break;
                case BuildingKind.WirePoleMk3: wood = c.build.wirePoleMk3Wood; break;
                case BuildingKind.NukeSilo: wood = c.nuke.buildWood; break;
                default: Assert.Fail("설치비를 모르는 건물 종류: " + kind); return ResourceCost.Zero;
            }
            return ResourceCost.FromTotal(ConfiguredCost(c, kind), wood);
        }

        static string DemolitionText(ResourceCost body, int wire = 0)
            => "철거: 건물 +" + body + (wire > 0 ? ", 전선 +나무 " + wire : "");

        /// <summary>전선 도구와 같은 규칙(WireService)으로 잇고, 실제로 지갑에서 나간 값을 돌려준다 (그 값이 전선에 기록돼 철거 때 돌아와야 한다)</summary>
        int Wire(Building a, Building b)
        {
            int before = Wallet;
            ResourceCost balanceBefore = Gm.Wallet.Balance;
            Assert.IsTrue(Gm.Wiring.TryConnect(a, b, out WireCheck result), a.DisplayName + " - " + b.DisplayName + " 전선: " + result);
            int paid = before - Wallet;
            Assert.Greater(paid, 0, "전선은 값을 치른다 (ceil(길이 / 25) >= 1)");
            Assert.AreEqual(paid, Power.LinkBetween(a, b).Cost, "지불액이 전선에 기록된다 (철거 환불의 근거)");
            Assert.AreEqual(balanceBefore - new ResourceCost(paid, 0), Gm.Wallet.Balance, "전선은 나무만 차감한다");
            return paid;
        }

        /// <summary>Origin 에서 지표를 따라 meters 만큼 tangent 쪽으로 간 곳에 건물을 바로 세운다 (점유 검사 없이)</summary>
        Building SpawnAt(BuildingKind kind, float meters, Vector3 tangent)
        {
            return world.SpawnBuilding(kind, world.Offset(Origin, meters, tangent));
        }

        /// <summary>철거 불가 사유를 시험이 바꿀 수 있는 건물을 지표에 바로 세운다</summary>
        DemolishProbeBuilding SpawnProbe(Vector3 direction)
        {
            Vector3 up = direction.normalized;
            var go = new GameObject("DemolishProbe");
            go.transform.SetPositionAndRotation(world.Planet.Center + up * world.Planet.Radius, SphereMath.SurfaceRotation(up, Vector3.forward));
            go.transform.SetParent(world.Planet.transform, true);
            world.Track(go);
            return go.AddComponent<DemolishProbeBuilding>();
        }

        /// <summary>플레이어 정면 meters 앞 (옆으로 side) 의 지표에 포탑을 바로 세운다</summary>
        Turret SpawnAhead(float meters, float side = 0f)
        {
            Vector3 playerDir = (player.transform.position - world.Planet.Center).normalized;
            Vector3 dir = world.Offset(playerDir, meters, player.transform.forward);
            if (side != 0f) dir = world.Offset(dir, side, player.transform.right);
            return world.SpawnTurret(dir);
        }

        void AssertNoDanglingLinks()
        {
            foreach (PowerNetwork.Link link in Power.Links)
            {
                Assert.IsTrue(link.A != null && link.B != null && !link.A.IsDestroyed && !link.B.IsDestroyed, "사라진 건물에 매달린 전선이 없다");
            }
            foreach (PowerNetwork.Link link in Power.PylonLinks)
            {
                Assert.IsTrue(link.A != null && link.B != null && !link.A.IsDestroyed && !link.B.IsDestroyed, "사라진 건물에 매달린 근접 연결이 없다");
            }
        }

        /// <summary>철거가 거절됐을 때 아무것도 바뀌지 않았는지 한꺼번에 본다 (사유 · 지갑 · 건물 목록 · 전선 · 철거 횟수 · 알림)</summary>
        void AssertRefused(Building b, string reason, string why)
        {
            int wallet = Wallet;
            int buildings = Building.All.Count;
            int links = Power.Links.Count;
            int demolished = Gm.Stats.BuildingsDemolished;
            string toast = Gm.ToastText;

            Assert.AreEqual(reason, Service.CanDemolish(b), why + ": CanDemolish 가 사유를 돌려준다");
            Assert.IsFalse(Service.TryDemolish(b, out string message), why + ": 거절");
            Assert.AreEqual(reason, message, why + ": 사유 문장");
            Assert.IsFalse(b.IsDestroyed, why + ": 건물이 그대로 있다");
            Assert.AreEqual(wallet, Wallet, why + ": 자원 그대로");
            Assert.AreEqual(buildings, Building.All.Count, why + ": 건물 목록 그대로");
            Assert.AreEqual(links, Power.Links.Count, why + ": 전선 그대로");
            Assert.AreEqual(demolished, Gm.Stats.BuildingsDemolished, why + ": 철거 횟수 그대로");
            Assert.AreEqual(toast, Gm.ToastText, why + ": 거절은 알림을 띄우지 않는다 (알리는 것은 누른 쪽이다)");
        }

        // ── 환불액 ──────────────────────────────────────────────

        [Test]
        public void EveryKind_RefundsItsInstallCostInFull_IsGoneAtOnce_AndIsNotCountedAsDestroyed()
        {
            Make();
            GameConfig c = world.Config;
            int destroyedEvents = 0;
            var report = new System.Text.StringBuilder();
            for (int i = 0; i < Kinds.Length; i++)
            {
                world.SetFunds(0, 0); // Each independent full-wallet-refund case starts with room; overflow has separate inventory regressions.
                BuildingKind kind = Kinds[i];
                Building b = world.SpawnBuilding(kind, TestWorld.Dir(i * 25f, 10f));
                b.Destroyed += _ => destroyedEvents++;
                int cost = ConfiguredCost(c, kind);
                ResourceCost costPair = ConfiguredPair(c, kind);
                Assert.Greater(cost, 0, kind + ": 구성: 설치비가 있다");
                Assert.IsNull(Service.CanDemolish(b), kind + ": 철거할 수 있다");
                Assert.AreEqual(cost, Service.RefundOf(b).Total, kind + ": 환불액 = 설치비의 100%");
                Assert.AreEqual(costPair, Service.RefundOf(b), "각 자원 설치비를 전액 회수한다");

                int before = Wallet;
                ResourceCost balanceBefore = Gm.Wallet.Balance;
                Assert.IsTrue(Service.TryDemolish(b, out string message), kind + ": " + message);
                Assert.AreEqual(before + cost, Wallet, kind + ": 설치비 전액이 지갑으로");
                Assert.AreEqual(balanceBefore + costPair, Gm.Wallet.Balance);
                Assert.IsTrue(b.IsDestroyed, kind + ": 사라졌다");
                Assert.IsFalse(Building.All.Contains(b), kind + ": 건물 목록에서 바로 빠졌다");
                Assert.AreEqual(DemolitionText(costPair), message, kind + ": 알림 문장 (전선이 없으면 건물 몫만)");
                Assert.AreEqual(message, Gm.ToastText, kind + ": 화면 알림도 같은 문장");
                report.Append(kind).Append(' ').Append(cost).Append("  ");
            }

            Assert.AreEqual(Kinds.Length, Gm.Stats.BuildingsDemolished, "철거 횟수");
            Assert.AreEqual(0, Gm.Stats.BuildingsDestroyed, "철거는 파괴(운석)로 세지 않는다");
            Assert.AreEqual(0, destroyedEvents, "Destroyed 이벤트(파괴 전용)는 부르지 않는다");
            Assert.AreEqual(0, Building.All.Count);
            Metric.Log("철거 환불 (설치비 100%): " + report);
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void ThePoleBody_IsRefundedInFull_OnlyWhenThePlayerDemolishesIt(int tier)
        {
            // 3차 3단계의 "기둥 본체 환불 없음" 은 운석 파괴(Break)와 Dismantle(내부 제거 · 기둥 롤백)에 그대로이고, 플레이어의 철거에만 100% 환불이 새로 생겼다
            Make();
            BuildingKind kind = WirePole.KindOfTier(tier);
            int cost = ConfiguredCost(world.Config, kind);

            WirePole demolished = world.SpawnWirePole(Origin, tier);
            int before = Wallet;
            Assert.IsTrue(Service.TryDemolish(demolished, out _));
            Assert.AreEqual(before + cost, Wallet, "플레이어가 철거한 기둥 Mk" + tier + " 본체는 설치비 " + cost + " 전액을 돌려받는다");

            WirePole broken = world.SpawnWirePole(TestWorld.Dir(120f, 20f), tier);
            before = Wallet;
            broken.Break();
            Assert.AreEqual(before, Wallet, "운석에 부서진 기둥 본체는 환불이 없다 (기존 규칙 그대로)");

            WirePole dismantled = world.SpawnWirePole(TestWorld.Dir(240f, 20f), tier);
            before = Wallet;
            dismantled.Dismantle();
            Assert.AreEqual(before, Wallet, "Dismantle (내부 제거 · 기둥 롤백) 도 본체를 환불하지 않는다 (기존 규칙 그대로)");

            Assert.AreEqual(1, Gm.Stats.BuildingsDemolished);
            Assert.AreEqual(1, Gm.Stats.BuildingsDestroyed, "Break 한 번만 파괴로 센다");
            Metric.Log($"전선 기둥 Mk{tier}: 플레이어 철거 +{cost} / 운석 파괴 +0 / Dismantle +0");
        }

        [Test]
        public void TheRefund_DependsOnlyOnTheKindAndTheUpgradeSpend_NotOnTheWorldsHealthOrPower()
        {
            // 건물 체력은 5단계에 생긴다. 지금은 손상처럼 보이는 상황 (행성이 거의 죽어 추출기 출력이 10%, 전원이 없는 포탑) 에서도 환불이 같은지 본다 - 환불은 종류와 업그레이드 지출로만 정해진다
            Make();
            GameConfig c = world.Config;
            Extractor extractor = world.SpawnExtractor(Origin, 2, 1);
            Turret unpowered = world.SpawnTurret(world.Offset(Origin, 40f, Vector3.forward));
            int healthyExtractor = Service.RefundOf(extractor).Total;
            int healthyTurret = Service.RefundOf(unpowered).Total;

            world.Planet.SetLife(world.Planet.MaxLife * 0.1f);
            Assert.AreEqual(c.energy.GetBaseOutput(2, 1) * 0.1f, extractor.Production, 1e-3f, "구성: 행성이 죽어 가서 추출기 출력이 정말 줄었다");
            Assert.AreEqual(0f, unpowered.PowerSatisfaction, "구성: 전원이 없는 포탑");
            Assert.AreEqual(c.build.extractorTier2Cost, healthyExtractor, "추출기 환불 = 설치비");
            Assert.AreEqual(healthyExtractor, Service.RefundOf(extractor).Total, "행성 생명력 10% 에서도 같다");
            Assert.AreEqual(healthyTurret, Service.RefundOf(unpowered).Total, "전원이 없어도 같다");

            int before = Wallet;
            Assert.IsTrue(Service.TryDemolish(extractor, out _));
            Assert.IsTrue(Service.TryDemolish(unpowered, out _));
            Assert.AreEqual(before + c.build.extractorTier2Cost + c.build.turretCost, Wallet, "설치비 전액");
        }

        [Test]
        public void TheRefundFollowsTheConfiguredRatios()
        {
            Make();
            DemolishConfig demolish = world.Config.demolish;
            world.Config.build.turretWood = 20; // Explicit 20/60 ratio fixture, independent of default price inflation.
            world.Config.build.turretCost = 80;   // 튜닝과 무관하게 계산이 눈에 보이도록 고정
            Turret turret = world.SpawnTurret(Origin);
            turret.UpgradeSpent = new ResourceCost(0, 250);

            demolish.refundRatio = 1f;
            demolish.upgradeRefundRatio = 0.5f;
            Assert.AreEqual(80 + 125, Service.RefundOf(turret).Total, "기본: 설치비 100% + 업그레이드 50%");
            Assert.AreEqual(new ResourceCost(20, 185), Service.RefundOf(turret));

            demolish.refundRatio = 0.25f;
            demolish.upgradeRefundRatio = 0.1f;
            Assert.AreEqual(20 + 25, Service.RefundOf(turret).Total, "설치비 25% (80 -> 20) + 업그레이드 10% (250 -> 25)");
            Assert.AreEqual(new ResourceCost(5, 40), Service.RefundOf(turret));

            demolish.refundRatio = 0f;
            demolish.upgradeRefundRatio = 0f;
            Assert.AreEqual(0, Service.RefundOf(turret).Total, "비율 0 이면 환불 0");
            int before = Wallet;
            Assert.IsTrue(Service.TryDemolish(turret, out string message), "환불이 0 이어도 철거는 된다");
            Assert.AreEqual(before, Wallet);
            Assert.AreEqual(DemolitionText(ResourceCost.Zero), message);
            Assert.IsTrue(turret.IsDestroyed);
        }

        [Test]
        public void AnUpgradedExtractor_RefundsItsCostPlusHalfOfTheUpgradeSpend_AfterInPlaceUpgrades()
        {
            Make();
            GameConfig c = world.Config;
            world.Fund(5000, 5000);
            Extractor first = world.SpawnExtractor(Origin, 1, 1);
            Assert.AreEqual(0, first.UpgradeSpent.Total, "구성: 업그레이드하지 않은 추출기는 지출이 없다");
            Assert.AreEqual(c.build.extractorCost, Service.RefundOf(first).Total, "업그레이드 전에는 설치비뿐");

            ResourceCost firstPair = first.NextUpgradeCost;
            Assert.AreEqual(new ResourceCost(131, 260), firstPair, "legacy 12/24 payment scaled to total 391, wood 131");
            int firstCost = firstPair.Total;
            int before = Wallet;
            Assert.IsTrue(Service.TryUpgrade(first, out string message1), message1);
            Assert.AreEqual(before - firstCost, Wallet, "제자리 업그레이드는 본체를 환불하지 않는다 (지불한 비용만 나간다)");
            var second = (Extractor)Building.All.Single(b => b is Extractor);
            Assert.AreSame(first, second, "업그레이드는 같은 오브젝트에서 진행한다");
            Assert.AreEqual(firstCost, second.UpgradeSpent.Total, "같은 추출기에 업그레이드 지출이 누적된다");
            Assert.AreEqual(firstPair, second.UpgradeSpent);

            ResourceCost secondPair = second.NextUpgradeCost;
            Assert.AreEqual(new ResourceCost(217, 434), secondPair, "legacy 20/40 payment scaled to total 651, wood 217");
            int secondCost = secondPair.Total;
            Assert.IsTrue(Service.TryUpgrade(second, out string message2), message2);
            var third = (Extractor)Building.All.Single(b => b is Extractor);
            Assert.AreSame(first, third, "두 번째 업그레이드도 같은 객체");
            Assert.AreEqual(3, third.Level);
            Assert.AreEqual(firstCost + secondCost, third.UpgradeSpent.Total, "누적 지출");
            Assert.AreEqual(firstPair + secondPair, third.UpgradeSpent);
            Assert.AreEqual(new ResourceCost(348, 694), third.UpgradeSpent, "actual paid amounts accumulate before refund rounding");

            int expected = c.build.extractorCost
                + (int)System.Math.Round((firstPair.Wood + secondPair.Wood) * (double)c.demolish.upgradeRefundRatio, System.MidpointRounding.ToEven)
                + (int)System.Math.Round((firstPair.Ore + secondPair.Ore) * (double)c.demolish.upgradeRefundRatio, System.MidpointRounding.ToEven);
            ResourceCost expectedPair = ConfiguredPair(c, BuildingKind.Extractor) + (firstPair + secondPair).ScaleRounded(c.demolish.upgradeRefundRatio);
            Assert.AreEqual(expected, Service.RefundOf(third).Total, "환불 = 설치비 + 업그레이드 지출의 50%");
            Assert.AreEqual(expectedPair, Service.RefundOf(third));
            Assert.AreEqual(new ResourceCost(391, 781), Service.RefundOf(third), "217/434 install + half of actual 348/694 spend; both half-components are integral");

            before = Wallet;
            ResourceCost beforeRefund = Gm.Wallet.Balance;
            Assert.IsTrue(Service.TryDemolish(third, out string message), message);
            Assert.AreEqual(before + expected, Wallet);
            Assert.AreEqual(beforeRefund + expectedPair, Gm.Wallet.Balance);
            Assert.AreEqual(DemolitionText(expectedPair), message);
            Assert.AreEqual(0, Building.All.Count);
            Metric.Log($"업그레이드한 추출기 Lv3 철거: 설치비 {c.build.extractorCost} + 업그레이드 지출 {firstCost}+{secondCost} 의 50% = {expected}");
        }

        [Test]
        public void HalfUnitsInTheUpgradeRefund_RoundToTheEvenNeighbour()
        {
            // 문서화된 반올림: Mathf.RoundToInt (가장 가까운 정수, 정확히 .5 는 짝수 쪽). 지출 233 의 50% 는 116.5 -> 116, 235 의 50% 는 117.5 -> 118
            Make();
            Turret turret = world.SpawnTurret(Origin);
            int cost = world.Config.build.turretCost;

            turret.UpgradeSpent = new ResourceCost(0, 233);
            Assert.AreEqual(cost + 116, Service.RefundOf(turret).Total, "116.5 -> 116");
            turret.UpgradeSpent = new ResourceCost(0, 235);
            Assert.AreEqual(cost + 118, Service.RefundOf(turret).Total, "117.5 -> 118");
            turret.UpgradeSpent = new ResourceCost(0, 72);
            Assert.AreEqual(cost + 36, Service.RefundOf(turret).Total, "36 은 그대로");
            turret.UpgradeSpent = new ResourceCost(0, -10);
            Assert.AreEqual(cost, Service.RefundOf(turret).Total, "음수 지출은 환불에 보태지 않는다");
        }

        // ── 전선 ────────────────────────────────────────────────

        [Test]
        public void ABuildingWithOneWire_IsRefundedTogetherWithItsWire_InOneComposedToast()
        {
            Make();
            Building a = world.SpawnBuilding(BuildingKind.Turret, Origin);
            Building b = SpawnAt(BuildingKind.Turret, 40f, Vector3.forward);
            int start = Wallet;
            ResourceCost startBalance = Gm.Wallet.Balance;
            int paid = Wire(a, b);
            Assert.AreEqual(start - paid, Wallet, "구성: 전선 값을 치렀다");
            ResourceCost bodyPair = ConfiguredPair(world.Config, a.Kind);
            int body = Service.RefundOf(a).Total;
            Gm.Toast("이전 알림");

            Assert.IsTrue(Service.TryDemolish(a, out string message), message);
            Assert.AreEqual(start + body, Wallet, "전선 지불액 전액 + 건물 설치비 전액이 돌아온다 (건물은 공짜로 세웠으니 시작 + 설치비)");
            Assert.AreEqual(startBalance + bodyPair, Gm.Wallet.Balance, "붙은 전선의 나무와 본체 두 자원을 각각 정확히 반환한다");
            Assert.AreEqual(0, Power.Links.Count, "붙은 전선이 사라졌다");
            Assert.AreEqual(0, Power.WireCountOf(b), "반대쪽 건물의 연결 자리가 다시 비었다");
            Assert.IsFalse(b.IsDestroyed, "반대쪽 건물은 그대로");
            Assert.AreEqual(DemolitionText(bodyPair, paid), message);
            Assert.AreEqual(message, Gm.ToastText, "마지막으로 남은 알림은 합친 한 문장이다");
            StringAssert.DoesNotContain("전선 환불", Gm.ToastText, "전선 환불 통로의 알림을 덮어썼다");
            Metric.Log($"철거 + 전선 1개: 건물 +{body} 전선 +{paid} = 지갑 {start - paid} -> {Wallet}");
        }

        [TestCase(BuildingKind.WirePoleMk1)]
        [TestCase(BuildingKind.Pylon)]
        public void AHubWithSeveralWires_RemovesThemAll_AndRefundsEachPaidCostPlusItsBody(BuildingKind hubKind)
        {
            Make();
            Building hub = world.SpawnBuilding(hubKind, Origin);
            Building t1 = SpawnAt(BuildingKind.Turret, 30f, Vector3.forward);
            Building t2 = SpawnAt(BuildingKind.Turret, 35f, -Vector3.forward);
            Building t3 = SpawnAt(BuildingKind.Turret, 40f, Vector3.right);
            int start = Wallet;
            ResourceCost startBalance = Gm.Wallet.Balance;
            int paid = Wire(hub, t1) + Wire(hub, t2) + Wire(hub, t3);
            Assert.AreEqual(3, Power.WireCountOf(hub), "구성: 허브에 전선 셋");
            if (hubKind == BuildingKind.Pylon) Assert.Greater(Power.PylonLinks.Count, 0, "구성: 송전탑은 반경 안 건물과 무선 근접 연결도 있다 (값이 없다)");
            ResourceCost bodyPair = ConfiguredPair(world.Config, hubKind);
            int body = ConfiguredCost(world.Config, hubKind);

            Assert.IsTrue(Service.TryDemolish(hub, out string message), message);
            Assert.AreEqual(start + body, Wallet, "전선 셋의 지불액 전부 + 허브 설치비 전액");
            Assert.AreEqual(startBalance + bodyPair, Gm.Wallet.Balance);
            Assert.AreEqual(DemolitionText(bodyPair, paid), message, "전선 환불은 합쳐서 한 문장");
            Assert.AreEqual(message, Gm.ToastText);
            Assert.AreEqual(0, Power.Links.Count);
            Assert.AreEqual(0, Power.PylonLinks.Count, "송전탑이 사라지면 근접 연결도 사라진다 (환불 없음)");
            Assert.AreEqual(0, Power.WireCountOf(t1) + Power.WireCountOf(t2) + Power.WireCountOf(t3), "포탑들의 연결 자리가 모두 비었다");
            Assert.AreEqual(0, Gm.Wires.LineCount, "전선 모양(WireView)도 모두 사라졌다");
            AssertNoDanglingLinks();
            Metric.Log($"{hubKind} 철거 (전선 3개): 건물 +{body} 전선 +{paid}");
        }

        [Test]
        public void LinksThatWerePaidNothing_AddNothing_AndTheToastOmitsTheWirePart()
        {
            // 규칙 없는 Power.Connect (시험 픽스처 · 근접 간선 · 송수신기 쌍) 는 값을 치르지 않아 환불도 0 이다
            Make();
            Building a = world.SpawnBuilding(BuildingKind.Turret, Origin);
            Building b = SpawnAt(BuildingKind.Turret, 40f, Vector3.forward);
            Assert.IsTrue(Power.Connect(a, b), "구성: 값 없이 이은 전선");
            int start = Wallet;
            ResourceCost bodyPair = ConfiguredPair(world.Config, a.Kind);
            int body = Service.RefundOf(a).Total;

            Assert.IsTrue(Service.TryDemolish(a, out string message), message);
            Assert.AreEqual(start + body, Wallet);
            Assert.AreEqual(DemolitionText(bodyPair), message, "전선 환불이 0 이면 전선 몫을 적지 않는다");
            Assert.AreEqual(0, Power.Links.Count, "전선은 그래도 사라진다");
        }

        [Test]
        public void TheNetworkIsUpdated_NoDanglingLinks_TheGridSplits_AndTheWiresVanish()
        {
            Make();
            Extractor plant = world.SpawnExtractor(Origin, 2, 1);                                       // 생산 90
            Vector3 poleDir = world.Offset(Origin, 30f, Vector3.forward);
            Building pole = world.SpawnBuilding(BuildingKind.WirePoleMk1, poleDir);
            Building t1 = world.SpawnBuilding(BuildingKind.Turret, world.Offset(poleDir, 30f, Vector3.forward));   // 소비 12
            Building t2 = world.SpawnBuilding(BuildingKind.Turret, world.Offset(poleDir, 30f, Vector3.right));     // 소비 12
            Wire(plant, pole);
            Wire(pole, t1);
            Wire(pole, t2);
            Assert.AreEqual(1, Power.Grids.Count, "구성: 넷이 한 전력망이다");
            Assert.AreEqual(1f, t1.PowerSatisfaction, 1e-4f, "구성: 생산 90 이 소비 24 를 채운다");
            Assert.AreEqual(3, Gm.Wires.LineCount, "구성: 전선 셋이 그려져 있다");
            int poleId = pole.NodeId;
            int changes = 0;
            Power.Changed += () => changes++;
            int version = Power.Version;

            Assert.IsTrue(Service.TryDemolish(pole, out string message), message);

            Assert.GreaterOrEqual(changes, 1, "전선 구조가 바뀌었다고 알렸다 (Power.Changed -> 전선 모양 갱신)");
            Assert.Greater(Power.Version, version, "전력 구조 번호가 올랐다 (캐시가 새로 계산된다)");
            Assert.AreEqual(0, Power.Links.Count);
            AssertNoDanglingLinks();
            Assert.AreEqual(3, Power.Grids.Count, "기둥이 사라져 전력망이 셋으로 갈라졌다 (추출기 / 포탑 / 포탑)");
            foreach (PowerGrid grid in Power.Grids) CollectionAssert.DoesNotContain(grid.NodeIds, poleId, "사라진 기둥은 어느 전력망에도 없다");
            Assert.AreEqual(0f, t1.PowerSatisfaction, "고립된 포탑은 전원이 없다");
            Assert.AreEqual(0f, t2.PowerSatisfaction);
            Assert.AreEqual(1f, plant.PowerSatisfaction, "소비가 없는 추출기만 남은 망은 충족률 1");
            Assert.AreEqual(0, Gm.Wires.LineCount, "전선 모양이 모두 사라졌다");
        }

        // ── 철거 불가 ───────────────────────────────────────────

        [Test]
        public void ABuildingWithABlockReason_IsRefused_WithItsReason_AndNothingChanges()
        {
            Make();
            DemolishProbeBuilding probe = SpawnProbe(Origin);
            Building other = SpawnAt(BuildingKind.Turret, 40f, Vector3.forward);
            int paid = Wire(probe, other);
            probe.Reason = "철거 시험: 철거할 수 없는 건물입니다";
            Gm.Toast("이전 알림");

            AssertRefused(probe, probe.Reason, "사유가 있는 건물");
            Assert.AreEqual(1, Power.WireCountOf(probe), "연결된 전선도 그대로");

            // 사유가 없어지면 철거된다 (전선 환불 포함)
            probe.Reason = null;
            Assert.IsNull(Service.CanDemolish(probe));
            int before = Wallet;
            Assert.IsTrue(Service.TryDemolish(probe, out string message), message);
            Assert.AreEqual(before + world.Config.build.turretCost + paid, Wallet, "사유가 사라진 뒤에는 설치비 + 전선 지불액을 돌려받는다");
            Assert.AreEqual(DemolitionText(ConfiguredPair(world.Config, BuildingKind.Turret), paid), message);
            Assert.IsFalse(other.IsDestroyed, "반대쪽 건물은 그대로");
        }

        [Test]
        public void NothingToDemolish_AndABuildingAlreadyGone_AreRefused_WithoutChangingAnything()
        {
            Make();
            Assert.AreEqual(BuildingService.NothingToDemolishMessage, Service.CanDemolish(null));
            Assert.IsFalse(Service.TryDemolish(null, out string nullMessage));
            Assert.AreEqual(BuildingService.NothingToDemolishMessage, nullMessage);
            Assert.AreEqual(0, Service.RefundOf(null).Total, "건물이 없으면 환불도 0");

            Turret demolished = world.SpawnTurret(Origin);
            Assert.IsTrue(Service.TryDemolish(demolished, out _));
            int wallet = Wallet;
            Assert.AreEqual(BuildingService.NothingToDemolishMessage, Service.CanDemolish(demolished), "이미 철거한 건물");
            Assert.IsFalse(Service.TryDemolish(demolished, out string twice));
            Assert.AreEqual(BuildingService.NothingToDemolishMessage, twice);
            Assert.AreEqual(wallet, Wallet, "두 번 철거해도 환불은 한 번뿐");

            Turret broken = world.SpawnTurret(world.Offset(Origin, 40f, Vector3.forward));
            broken.Break();
            Assert.IsFalse(Service.TryDemolish(broken, out _), "운석에 부서진 건물도 철거할 수 없다 (이미 사라졌다)");
            Assert.AreEqual(wallet, Wallet);
            Assert.AreEqual(1, Gm.Stats.BuildingsDemolished, "철거 횟수는 한 번");
            Assert.AreEqual(1, Gm.Stats.BuildingsDestroyed, "파괴 횟수는 따로 한 번");
        }

        [Test]
        public void ANukeSilo_IsRefusedWhileWarningOrLaunching_AndAllowedWhileIdleOrReloading()
        {
            // 핵 시험(NukeWeaponPlayTests)과 같은 구성: 운석이 떨어지지 않게 하고, 추출기 2단 Lv.1 를 이은 사일로 위 300m 에 소형 운석 셋
            Make(c =>
            {
                foreach (var m in c.meteors) m.fallSpeed = 0f;
            });
            var silo = (NukeSilo)world.SpawnBuilding(BuildingKind.NukeSilo, Vector3.up);
            Extractor source = world.SpawnExtractor(world.Offset(Vector3.up, 25f, Vector3.right), 2, 1);
            int wirePaid = Wire(source, silo);
            silo.EnsureRound();
            world.SetFunds(0, 2170); // Exact current warhead payment; wires were paid above.
            for (int i = 0; i < 3; i++)
            {
                world.SpawnMeteor(MeteorSize.Small, silo.LaunchSocket.position + Vector3.up * 300f + Vector3.right * ((i - 1) * 20f));
            }

            Assert.AreEqual(NukeState.Idle, silo.State);
            Assert.IsNull(Service.CanDemolish(silo), "대기 중에는 철거할 수 있다");

            Assert.IsTrue(silo.TryOrderStrike(world.Planet, world.Planet.transform.InverseTransformDirection(Vector3.up), out string reason), reason);
            Assert.AreEqual(NukeState.Warning, silo.State, "구성: 경보가 시작됐다");
            AssertRefused(silo, NukeSilo.DemolishBlockedMessage, "경보 중");

            silo.Tick(3f);
            Assert.AreEqual(NukeState.Launching, silo.State, "구성: 발사가 시작됐다");
            AssertRefused(silo, NukeSilo.DemolishBlockedMessage, "발사 중");

            Missile missile = silo.FlyingMissile;
            Assert.IsNotNull(missile, "구성: 날고 있는 핵 미사일");
            NukeWarhead warhead = silo.LastWarhead;
            missile.Step(.01f);
            missile.Step(.1f);
            Assert.AreEqual(NukeState.Reloading, silo.State, "구성: 안전 이탈이 끝나 재장전 중이다");
            Assert.IsNull(Service.CanDemolish(silo), "재장전 중에는 철거할 수 있다");

            int before = Wallet;
            Assert.IsTrue(Service.TryDemolish(silo, out string message), message);
            ResourceCost bodyPair = ConfiguredPair(world.Config, BuildingKind.NukeSilo);
            int body = world.Config.nuke.buildCost;
            Assert.AreEqual(before + body + wirePaid, Wallet, "핵 사일로 설치비 + 전선 지불액");
            Assert.AreEqual(DemolitionText(bodyPair, wirePaid), message);
            Assert.IsTrue(silo.IsDestroyed);

            // 탄은 이미 안전하게 나가 천체 위를 독립해서 날고 있다: 사일로가 사라져도 계속 날아가 터진다
            Assert.IsTrue(missile != null, "날고 있는 미사일은 사일로와 함께 사라지지 않는다");
            missile.Step(5f);
            Assert.IsTrue(warhead.HasExploded, "탄두가 예정대로 폭발했다");
            Assert.AreEqual(3, warhead.Vaporized, "운석 셋을 증발시켰다");
            Metric.Log($"핵 사일로 철거: 경보 / 발사 중 거절, 대기 / 재장전 중 허용 (재장전 중 철거해도 탄두는 비행해 {warhead.Vaporized}개 증발) 환불 {body}+{wirePaid}");
        }

        // ── X 길게 누르기: 한 틱씩 ───────────────────────────────

        /// <summary>철거 길게 누르기 한 틱: 실제 Update 와 같은 인자 (FakeInput 의 X, 실제 허용 판정, 주어진 조준 건물)</summary>
        bool Step(float dt, Building aimed)
        {
            return interactor.StepDemolish(dt, GameInput.DemolishHeld, interactor.DemolishAllowed, aimed);
        }

        /// <summary>합계가 seconds 가 되는 0.1초 틱을 이어 간다. 철거가 끝나면 멈추고 true</summary>
        bool HoldFor(float seconds, Building aimed)
        {
            int ticks = Mathf.RoundToInt(seconds / 0.1f);
            for (int i = 0; i < ticks; i++)
            {
                if (Step(0.1f, aimed)) return true;
            }
            return false;
        }

        /// <summary>X 를 새로 누른다 (누름 상승 에지 틱)</summary>
        void Press(Building aimed)
        {
            input.DemolishHeld = true;
            Step(Dt, aimed);
        }

        /// <summary>X 를 뗀다</summary>
        void Release(Building aimed)
        {
            input.DemolishHeld = false;
            Step(Dt, aimed);
        }

        void AssertIdle(string why)
        {
            Assert.IsFalse(interactor.DemolishHolding, why + ": 진행 중이 아니다");
            Assert.AreEqual(0f, interactor.DemolishProgress, why + ": 진행 0");
            Assert.IsNull(interactor.DemolishTarget, why + ": 대상 없음");
        }

        [Test]
        public void HoldingFor099Seconds_ThenReleasing_DemolishesNothing_AndResetsTheProgress()
        {
            Make(withPlayer: true);
            Turret turret = SpawnAhead(7f);
            int wallet = Wallet;

            input.DemolishHeld = true;
            Assert.IsFalse(Step(Dt, turret), "누른 틱");
            Assert.IsTrue(interactor.DemolishHolding, "새로 눌렀고 허용 + 건물을 보고 있다: 시작");
            Assert.AreSame(turret, interactor.DemolishTarget);
            Assert.AreEqual(0f, interactor.DemolishProgress, "누른 틱은 시간을 세지 않는다");
            for (int i = 0; i < 3; i++) Assert.IsFalse(Step(0.33f, turret), "0.33초 x " + (i + 1));
            Assert.AreEqual(0.99f, interactor.DemolishProgress, 1e-3f, "0.99초 누름");
            Assert.IsFalse(turret.IsDestroyed);

            input.DemolishHeld = false;
            Assert.IsFalse(Step(Dt, turret));
            AssertIdle("0.99초 누르고 뗌");
            Assert.IsFalse(turret.IsDestroyed, "1초 미만 누름은 취소된다");
            Assert.AreEqual(wallet, Wallet, "자원 그대로");
            Assert.AreEqual(0, Gm.Stats.BuildingsDemolished);
            Metric.Log("철거 길게 누르기: 0.99초 누르고 떼면 취소 (철거 0, 진행 0)");
        }

        [Test]
        public void HoldingForOneSecond_Demolishes_Once_AndRefundsAndToastsOnce()
        {
            Make(withPlayer: true);
            Turret turret = SpawnAhead(7f);
            int wallet = Wallet;
            int cost = world.Config.build.turretCost;

            input.DemolishHeld = true;
            Step(Dt, turret);
            for (int i = 1; i <= 9; i++)
            {
                Assert.IsFalse(Step(0.1f, turret), i + "번째 0.1초 틱: 아직");
                Assert.AreEqual(i * 0.1f, interactor.DemolishProgress, 1e-3f);
            }
            Assert.IsFalse(turret.IsDestroyed, "0.9초까지는 그대로");

            Assert.IsTrue(Step(0.1f, turret), "합계 1초가 되는 틱에 철거");
            Assert.IsTrue(turret.IsDestroyed);
            Assert.AreEqual(wallet + cost, Wallet);
            Assert.AreEqual(DemolitionText(ConfiguredPair(world.Config, BuildingKind.Turret)), Gm.ToastText, "합친 알림 한 문장");
            Assert.AreEqual(1, Gm.Stats.BuildingsDemolished);
            AssertIdle("철거를 마친 뒤");

            // 계속 눌러도 다시 철거하지 않는다 (사라진 건물을 계속 보고 있어도)
            Gm.Toast("이후 알림");
            Assert.IsFalse(HoldFor(3f, turret));
            Assert.AreEqual(wallet + cost, Wallet, "자원 그대로");
            Assert.AreEqual(1, Gm.Stats.BuildingsDemolished);
            Assert.AreEqual("이후 알림", Gm.ToastText, "아무 일도 없었다");
            Metric.Log($"철거 길게 누르기: 누른 틱 + 0.1초 x 10 = 1초째 틱에 철거, +{cost}");
        }

        [Test]
        public void ReleasingAndPressingAgain_ReArms_AnAbandonedHoldStartsOverAndAFinishedOneNeedsANewPress()
        {
            Make(withPlayer: true);
            Turret a = SpawnAhead(7f);
            Turret b = SpawnAhead(7f, 12f);

            Press(a);
            Assert.IsFalse(HoldFor(0.5f, a));
            Assert.AreEqual(0.5f, interactor.DemolishProgress, 1e-3f);
            Release(a);
            AssertIdle("반쯤 누르다 뗌");

            Press(a);
            Assert.AreEqual(0f, interactor.DemolishProgress, "다시 누르면 처음부터 (반쯤 찼던 진행을 이어 받지 않는다)");
            Assert.IsFalse(HoldFor(0.9f, a), "0.9초는 아직");
            Assert.IsFalse(a.IsDestroyed);
            Assert.IsTrue(HoldFor(0.1f, a), "다시 끝까지 누르면 철거");
            Assert.IsTrue(a.IsDestroyed);

            // 철거를 마친 뒤 키를 떼지 않고 다음 건물로 시선을 옮겨 계속 누르면 시작하지 않는다
            Assert.IsFalse(HoldFor(3f, b));
            AssertIdle("키를 떼지 않은 채 다음 건물");
            Assert.IsFalse(b.IsDestroyed);

            // 떼었다 다시 누르면 철거한다
            Release(b);
            Press(b);
            Assert.IsTrue(HoldFor(1f, b), "새로 누르고 1초");
            Assert.IsTrue(b.IsDestroyed);
            Assert.AreEqual(2, Gm.Stats.BuildingsDemolished);
        }

        [Test]
        public void LookingAwayMidHold_Cancels_AndLookingBackOrAtAnotherBuildingWhileStillHoldingDoesNotResume()
        {
            Make(withPlayer: true);
            Turret a = SpawnAhead(7f);
            Turret b = SpawnAhead(7f, 12f);

            Press(a);
            Assert.IsFalse(HoldFor(0.5f, a));
            Assert.IsTrue(interactor.DemolishHolding);
            Assert.IsFalse(Step(0.1f, null), "시선이 건물을 벗어났다");
            AssertIdle("아무것도 안 봄");
            Assert.IsFalse(HoldFor(3f, a), "다시 같은 건물을 봐도 누른 채로는 이어지지 않는다");
            AssertIdle("다시 같은 건물");
            Assert.IsFalse(a.IsDestroyed);

            Release(a);
            Press(a);
            Assert.IsFalse(HoldFor(0.5f, a));
            Assert.IsFalse(Step(0.1f, b), "다른 건물로 시선이 옮겨 갔다");
            AssertIdle("대상이 바뀜");
            Assert.IsFalse(HoldFor(3f, b), "새 건물에서도 누른 채로는 시작하지 않는다");
            AssertIdle("새 건물");
            Assert.IsFalse(a.IsDestroyed);
            Assert.IsFalse(b.IsDestroyed);
            Assert.AreEqual(0, Gm.Stats.BuildingsDemolished);
        }

        [Test]
        public void TheTargetBeingDestroyedMidHold_CancelsTheHold_WithoutRefundOrDoubleCounting()
        {
            Make(withPlayer: true);
            Turret turret = SpawnAhead(7f);
            Press(turret);
            Assert.IsFalse(HoldFor(0.5f, turret));
            int wallet = Wallet;

            turret.Break();   // 운석이 맞혔다 (Destroy 는 프레임 끝에 반영되므로 같은 틱에도 조준 대상으로 남아 있을 수 있다)
            Assert.IsFalse(Step(0.1f, turret), "사라진 건물은 조준 대상이 아니다");
            AssertIdle("대상이 파괴됨");
            Assert.IsFalse(HoldFor(3f, turret));
            Assert.AreEqual(wallet, Wallet, "파괴된 건물은 환불이 없다");
            Assert.AreEqual(0, Gm.Stats.BuildingsDemolished);
            Assert.AreEqual(1, Gm.Stats.BuildingsDestroyed);
        }

        [Test]
        public void RidingTheShip_IgnoresX_AHoldBegunWhileRidingNeverStarts_AndBoardingMidHoldCancels()
        {
            Make(withPlayer: true);
            Turret a = SpawnAhead(7f);
            Turret b = SpawnAhead(7f, 12f);
            Vector3 playerDir = (player.transform.position - world.Planet.Center).normalized;

            // 타고 있는 동안: 허용이 꺼지고, 조준한 건물이 있어도 시작하지 않는다
            player.BeginRide();
            Assert.IsTrue(player.IsRiding);
            Assert.IsFalse(interactor.DemolishAllowed, "우주선을 타고 있으면 철거할 수 없다 (X 는 감속 보조다)");
            Press(a);
            AssertIdle("탄 채로 누름");
            Assert.IsFalse(HoldFor(3f, a), "타고 있는 동안 3초를 눌러도");
            Assert.IsFalse(a.IsDestroyed);

            // X 를 누른 채 내려도 새로 누르기 전에는 시작하지 않는다
            player.EndRide(world.Planet, playerDir);
            Assert.IsFalse(player.IsRiding);
            Assert.IsTrue(interactor.DemolishAllowed, "내리면 다시 허용된다");
            Assert.IsFalse(HoldFor(3f, a), "누른 채로 내렸다");
            AssertIdle("누른 채로 내림");
            Assert.IsFalse(a.IsDestroyed);

            // 떼었다 다시 누르면 철거된다
            Release(a);
            Press(a);
            Assert.IsTrue(HoldFor(1f, a));
            Assert.IsTrue(a.IsDestroyed);

            // 철거하는 도중에 타면 취소된다
            Release(b);
            Press(b);
            Assert.IsFalse(HoldFor(0.5f, b));
            Assert.IsTrue(interactor.DemolishHolding);
            player.BeginRide();
            Assert.IsFalse(Step(0.1f, b), "진행 중에 우주선에 탔다");
            AssertIdle("진행 중에 탐");
            player.EndRide(world.Planet, playerDir);
            Assert.IsFalse(HoldFor(3f, b), "내려도 누른 채로는 이어지지 않는다");
            Assert.IsFalse(b.IsDestroyed);
            Assert.AreEqual(1, Gm.Stats.BuildingsDemolished);
        }

        [Test]
        public void WhileBoardedOnTheRealShip_DemolitionIsNotAllowed_XIsTheShipsAssistToggle_AndStepOutGivesTheControlsBack()
        {
            // 우주선 시험(ShipyardPlayTests)과 같은 방식으로 건조 · 탑승한다
            Make();
            world.SetFunds(1085, 1628); // Exact current ship construction price.
            LaunchPad pad = world.SpawnLaunchPad(Origin);
            player = world.SpawnPlayer(TestWorld.Dir(30.4f, 20f));
            interactor = player.GetComponent<PlayerInteractor>();
            Turret turret = world.SpawnTurret(world.Offset(Origin, 60f, Vector3.right));
            Assert.IsTrue(Gm.Ships.UseShipyard(pad, player), "건조");
            Spaceship ship = Gm.Ships.Ship;
            Assert.IsNotNull(ship, "the real shipyard interaction constructed the ship");
            player.transform.position = ship.BoardSocket.position + ship.transform.right * 2f;
            Assert.IsTrue(Gm.Ships.Board(player), "탑승");
            Assert.IsTrue(player.IsRiding);
            Assert.IsFalse(interactor.DemolishAllowed, "조종 중에는 철거 허용이 꺼진다");

            input.DemolishHeld = true;
            Step(Dt, turret);
            AssertIdle("조종 중에 X");
            Assert.IsFalse(HoldFor(3f, turret));
            Assert.IsFalse(turret.IsDestroyed, "X 를 3초 눌러도 건물은 그대로");

            // 같은 X 가 우주선에서는 감속 보조 토글이다 (이 입력은 우주선 쪽만 반응한다)
            bool assist = ship.AssistOn;
            Gm.Ships.Tick(Dt, new ShipInput { ToggleAssist = true });
            Assert.AreNotEqual(assist, ship.AssistOn, "조종 중의 X = 감속 보조 토글");

            // 내리면 철거 허용이 돌아오지만 X 를 누른 채 내렸다면 새로 눌러야 한다
            Assert.IsTrue(Gm.Ships.Disembark(), "착륙해 있으니 하차");
            Assert.IsFalse(player.IsRiding);
            Assert.IsTrue(interactor.DemolishAllowed);
            Assert.IsFalse(HoldFor(3f, turret), "X 를 누른 채 내렸다");
            Assert.IsFalse(turret.IsDestroyed);
            Release(turret);
            Press(turret);
            Assert.IsTrue(HoldFor(1f, turret), "새로 누르고 1초");
            Assert.IsTrue(turret.IsDestroyed);
        }

        [Test]
        public void AHoldThatBeganWhileAModalWasOpen_NeverStarts_AndAModalOpeningMidHoldCancels()
        {
            Make(withPlayer: true);
            Turret a = SpawnAhead(7f);
            Turret b = SpawnAhead(7f, 12f);

            Gm.ModalOpen = true;
            Assert.IsFalse(interactor.DemolishAllowed, "모달이 열려 있으면 조작이 죽는다");
            Press(a);
            AssertIdle("모달 중에 누름");
            Assert.IsFalse(HoldFor(1f, a));
            Gm.ModalOpen = false;
            Assert.IsTrue(interactor.DemolishAllowed);
            Assert.IsFalse(HoldFor(3f, a), "모달이 닫혀도 누른 채로는 시작하지 않는다");
            AssertIdle("모달이 닫힌 뒤에도 누른 채");
            Assert.IsFalse(a.IsDestroyed);
            Release(a);
            Press(a);
            Assert.IsTrue(HoldFor(1f, a), "떼었다 다시 누르면 시작한다");

            Release(b);
            Press(b);
            Assert.IsFalse(HoldFor(0.5f, b));
            Assert.IsTrue(interactor.DemolishHolding);
            Gm.ModalOpen = true;
            Step(0.1f, b);
            AssertIdle("진행 중에 모달이 열림");
            Gm.ModalOpen = false;
            Assert.IsFalse(HoldFor(3f, b));
            Assert.IsFalse(b.IsDestroyed);
        }

        [Test]
        public void WhenTheGameIsOver_XDoesNothing_AndCancelsAHoldInProgress()
        {
            Make(withPlayer: true);
            Turret a = SpawnAhead(7f);
            Press(a);
            Assert.IsFalse(HoldFor(0.5f, a));
            Assert.IsTrue(interactor.DemolishHolding);

            world.Planet.SetLife(0f);
            Assert.AreEqual(GameState.GameOver, Gm.State);
            Assert.IsFalse(interactor.DemolishAllowed, "게임 오버에서는 조작이 죽는다");
            Step(0.1f, a);
            AssertIdle("게임 오버");
            Release(a);
            Press(a);
            Assert.IsFalse(HoldFor(3f, a), "게임 오버에서는 새로 눌러도 시작하지 않는다");
            Assert.IsFalse(a.IsDestroyed);
            Assert.AreEqual(0, Gm.Stats.BuildingsDemolished);
        }

        [Test]
        public void PressingXOnABlockedBuilding_ToastsTheReasonOnce_NeverStarts_AndABlockAppearingMidHoldCancelsWithTheReason()
        {
            Make(withPlayer: true);
            DemolishProbeBuilding probe = SpawnProbe(world.Offset((player.transform.position - world.Planet.Center).normalized, 12f, player.transform.forward));
            probe.Reason = "철거 시험: 지금은 철거할 수 없습니다";

            // 새로 눌렀을 때 철거할 수 없는 건물이면 사유만 알리고 시작하지 않는다
            Gm.Toast("이전 알림");
            Press(probe);
            AssertIdle("막힌 건물을 새로 누름");
            Assert.AreEqual(probe.Reason, Gm.ToastText, "사유를 알렸다");
            Gm.Toast("사유 이후");
            Assert.IsFalse(HoldFor(3f, probe), "누른 채로 3초");
            Assert.AreEqual("사유 이후", Gm.ToastText, "계속 눌러도 다시 알리지 않는다");
            AssertIdle("계속 누름");
            Assert.IsFalse(probe.IsDestroyed);

            // 막힘이 풀린 뒤 새로 누르면 시작한다. 진행 중에 다시 막히면 사유를 알리고 거둔다
            probe.Reason = null;
            Release(probe);
            Press(probe);
            Assert.IsTrue(interactor.DemolishHolding, "막힘이 풀렸으니 시작");
            Assert.IsFalse(HoldFor(0.5f, probe));
            Assert.IsTrue(interactor.DemolishHolding);
            Gm.Toast("진행 중");
            probe.Reason = "철거 시험: 누르는 동안 막혔습니다";
            Assert.IsFalse(Step(0.1f, probe));
            AssertIdle("누르는 동안 막힘");
            Assert.AreEqual(probe.Reason, Gm.ToastText, "막힌 사유를 알렸다");
            Assert.IsFalse(HoldFor(3f, probe), "막힘이 이어져도 누른 채로는 다시 시작하지 않는다");
            Assert.IsFalse(probe.IsDestroyed);
            Assert.AreEqual(0, Gm.Stats.BuildingsDemolished);
        }

        [Test]
        public void ANukeSiloThatBeginsItsWarningMidHold_StopsTheHold_AndToastsTheNukeReason()
        {
            Make(c =>
            {
                foreach (var m in c.meteors) m.fallSpeed = 0f;
            }, withPlayer: true);
            // 사일로는 핵 시험과 같이 극점에 둔다 (월드 위쪽 = 사일로의 위쪽). 철거 틱은 조준 건물을 값으로 받으므로 플레이어와 멀어도 상관없다
            var silo = (NukeSilo)world.SpawnBuilding(BuildingKind.NukeSilo, Vector3.up);
            Extractor source = world.SpawnExtractor(world.Offset(Vector3.up, 25f, Vector3.right), 2, 1);
            Wire(source, silo);
            silo.EnsureRound();
            world.SetFunds(0, 2170); // Exact current warhead payment; wires were paid above.

            Press(silo);
            Assert.IsTrue(interactor.DemolishHolding, "대기 중인 사일로는 철거를 시작할 수 있다");
            Assert.IsFalse(HoldFor(0.5f, silo));
            for (int i = 0; i < 3; i++)
            {
                world.SpawnMeteor(MeteorSize.Small, silo.LaunchSocket.position + Vector3.up * 300f + Vector3.right * ((i - 1) * 20f));
            }
            Assert.IsTrue(silo.TryOrderStrike(world.Planet, world.Planet.transform.InverseTransformDirection(Vector3.up), out string reason), reason);
            Assert.AreEqual(NukeState.Warning, silo.State, "구성: 누르는 동안 좌표 발사 경보가 시작됐다");

            Assert.IsFalse(Step(0.1f, silo));
            AssertIdle("경보가 시작됨");
            Assert.AreEqual(NukeSilo.DemolishBlockedMessage, Gm.ToastText, "핵 사일로의 사유를 알렸다");
            Assert.IsFalse(HoldFor(3f, silo), "누른 채로는 다시 시작하지 않는다");
            Assert.IsFalse(silo.IsDestroyed);
        }

        [Test]
        public void TheProgressProperties_FollowTheHold_AndAPausedFrameAddsNoTime()
        {
            Make(withPlayer: true);
            Turret a = SpawnAhead(7f);
            AssertIdle("처음");

            Press(a);
            Assert.IsTrue(interactor.DemolishHolding);
            Assert.AreSame(a, interactor.DemolishTarget);
            Assert.AreEqual(0f, interactor.DemolishProgress);

            Step(0.5f, a);
            Assert.AreEqual(0.5f, interactor.DemolishProgress, 1e-4f);
            Step(0f, a);   // F10 일시정지: Time.deltaTime 이 0 이다
            Assert.AreEqual(0.5f, interactor.DemolishProgress, 1e-4f, "일시정지 프레임은 시간을 더하지 않는다");
            Step(0.25f, a);
            Assert.AreEqual(0.75f, interactor.DemolishProgress, 1e-4f);
            Assert.AreSame(a, interactor.DemolishTarget);

            Release(a);
            AssertIdle("뗌");
        }

        [Test]
        public void DisablingTheInteractorMidHold_CancelsTheHold_AndTheHeldKeyDoesNotResumeIt()
        {
            Make(withPlayer: true);
            Turret a = SpawnAhead(7f);
            Press(a);
            Assert.IsFalse(HoldFor(0.5f, a));
            Assert.IsTrue(interactor.DemolishHolding);

            interactor.enabled = false;
            AssertIdle("컴포넌트가 꺼짐");
            interactor.enabled = true;
            Assert.IsFalse(HoldFor(3f, a), "다시 켜져도 누른 채로는 이어지지 않는다");
            AssertIdle("다시 켜짐");
            Assert.IsFalse(a.IsDestroyed);
        }

        // ── 실제 Update 루프 ────────────────────────────────────

        /// <summary>십자선이 target 을 가리킬 때까지 시선을 위아래로 바꿔 본다 (HUD 시험과 같은 방식). 못 가리키면 시험 구성 실패</summary>
        IEnumerator AimAt(Building target)
        {
            var rig = player.GetComponent<PlayerCameraRig>();
            foreach (float pitch in new[] { 0f, -2f, -4f, -6f, -8f, -10f, -12f })
            {
                rig.SetPitch(pitch);
                yield return null;
                yield return null;
                if (interactor.AimedBuilding == target) yield break;
            }
            Assert.Fail("구성: 십자선이 " + target.DisplayName + " 를 가리키지 못했다 (조준 대상 " + (interactor.AimedBuilding != null ? interactor.AimedBuilding.DisplayName : "없음") + ")");
        }

        [UnityTest]
        public IEnumerator InTheRealUpdateLoop_AShortHoldDoesNothing_AndOneSecondOfRealFramesDemolishes()
        {
            Make(withPlayer: true);
            world.CreateCamera();
            yield return null;   // 플레이어와 카메라가 자리를 잡은 뒤에 건물을 세운다 (HUD 시험과 같다)
            yield return null;
            Time.captureDeltaTime = 0.1f;   // 프레임마다 정확히 0.1초 (Time.deltaTime): 누른 프레임 뒤 열 프레임 = 1초
            Turret turret = SpawnAhead(7f);
            yield return AimAt(turret);
            Assert.AreEqual(1f, world.Config.demolish.holdSeconds, "구성: 철거는 1초");
            int wallet = Wallet;
            int cost = world.Config.build.turretCost;

            // 0.8초 누르고 뗀다: 철거 없음
            input.DemolishHeld = true;
            yield return null;   // 누른 프레임: 시작 (시간은 세지 않는다)
            Assert.IsTrue(interactor.DemolishHolding, "실제 루프에서도 새로 누르면 시작한다");
            Assert.AreSame(turret, interactor.DemolishTarget);
            for (int i = 0; i < 8; i++) yield return null;
            Assert.IsFalse(turret.IsDestroyed, "0.8초는 아직이다");
            Assert.AreEqual(0.8f, interactor.DemolishProgress, 0.11f, "진행률이 실제 프레임 시간으로 오른다");
            input.DemolishHeld = false;
            yield return null;
            AssertIdle("떼었다");
            Assert.IsFalse(turret.IsDestroyed);
            Assert.AreEqual(wallet, Wallet);

            // 다시 끝까지 누른다: 누른 프레임 뒤 열 프레임(1초)째에 철거
            input.DemolishHeld = true;
            yield return null;
            int frames = 0;
            while (!turret.IsDestroyed && frames < 20)
            {
                yield return null;
                frames++;
            }
            Assert.IsTrue(turret.IsDestroyed, "끝까지 누르면 철거된다");
            Assert.AreEqual(10.0, (double)frames, 1.0, "누른 프레임 뒤 0.1초 x 10 = 1초 (실제 Time.deltaTime 으로 센다. 프레임 경계 한 칸의 어긋남은 허용)");
            Assert.AreEqual(wallet + cost, Wallet);
            Assert.AreEqual(DemolitionText(ConfiguredPair(world.Config, BuildingKind.Turret)), Gm.ToastText);
            Assert.AreEqual(1, Gm.Stats.BuildingsDemolished);

            // 계속 눌러도 더 일어나지 않는다
            for (int i = 0; i < 15; i++) yield return null;
            Assert.AreEqual(wallet + cost, Wallet);
            Assert.AreEqual(1, Gm.Stats.BuildingsDemolished);
            Metric.Log($"철거 (실제 루프, 프레임 0.1초): 0.8초 누름 = 취소, 누른 프레임 + {frames} 프레임 = 철거 +{cost}");
        }

        [UnityTest]
        public IEnumerator InTheRealUpdateLoop_XIsIgnoredWhileRiding_EvenWhenABuildingIsAimed_AndAKeyHeldAcrossStepOutNeverStarts()
        {
            Make(withPlayer: true);
            world.CreateCamera();
            yield return null;
            yield return null;
            Time.captureDeltaTime = 0.1f;
            Turret turret = SpawnAhead(7f);
            yield return AimAt(turret);
            Vector3 playerDir = (player.transform.position - world.Planet.Center).normalized;
            Vector3 facing = player.transform.forward;

            player.BeginRide();   // 우주선 탑승이 하는 일
            input.DemolishHeld = true;
            for (int i = 0; i < 15; i++) yield return null;   // 1.5초
            Assert.AreSame(turret, interactor.AimedBuilding, "구성: 타고 있어도 같은 건물이 십자선에 있다 - 막은 것은 조준이 아니라 탑승 상태다");
            Assert.IsFalse(interactor.DemolishHolding);
            Assert.IsFalse(turret.IsDestroyed, "탑승 중의 X 는 철거가 아니다");

            player.EndRide(world.Planet, playerDir, 0f, facing);
            yield return AimAt(turret);
            Assert.IsFalse(player.IsRiding);
            for (int i = 0; i < 15; i++) yield return null;   // X 를 누른 채 내렸다
            Assert.IsFalse(interactor.DemolishHolding, "누른 채로 내리면 시작하지 않는다");
            Assert.IsFalse(turret.IsDestroyed);

            input.DemolishHeld = false;
            yield return null;
            input.DemolishHeld = true;
            for (int i = 0; i < 14 && !turret.IsDestroyed; i++) yield return null;
            Assert.IsTrue(turret.IsDestroyed, "떼었다 다시 누르면 철거된다");
        }
    }
}
