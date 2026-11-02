using System.Collections;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>3종 추출기의 실제 건설·입력·전력·철거·발광 경로를 확인한다.</summary>
    public class ExtractorTierPlayTests
    {
        static readonly Vector3 Home = TestWorld.Dir(30f, 20f);
        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        TestWorld world;

        BuildingService Service => world.Gm.Buildings;
        PowerNetwork Power => world.Gm.Power;
        Wallet Wallet => world.Gm.Wallet;

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            world?.Dispose();
            world = null;
        }

        void Make(bool asteroids = false)
        {
            world = TestWorld.Create(asteroids: asteroids);
            world.Planet.RotationSpeedDeg = 0f;
            world.Fund(50000, 50000);
        }

        static BuildingKind KindOf(int tier) => tier == 1 ? BuildingKind.Extractor : tier == 2 ? BuildingKind.ExtractorTier2 : BuildingKind.ExtractorTier3;

        static ResourceCost InstallCost(int tier) => tier == 1 ? new ResourceCost(217, 434) : tier == 2 ? new ResourceCost(868, 1736) : new ResourceCost(2604, 5208);

        // Independent goldens: round the legacy upgrade payment, then ceil its total x 217/20.
        // Refunds retain component-wise ToEven rounding of the actual upgrade spend.
        static ResourceCost UpgradeCost(int tier, int level) => level == 3 ? InstallCost(tier)
            : tier == 1 ? new ResourceCost(131, 260) : tier == 2 ? new ResourceCost(521, 1042) : new ResourceCost(1563, 3125);
        static ResourceCost RefundCost(int tier, int level) => level == 1 ? InstallCost(tier)
            : tier == 1 ? (level == 2 ? new ResourceCost(283, 564) : new ResourceCost(391, 781))
            : tier == 2 ? (level == 2 ? new ResourceCost(1128, 2257) : new ResourceCost(1562, 3125))
            : level == 2 ? new ResourceCost(3386, 6770) : new ResourceCost(4688, 9374);

        Extractor Place(int tier, Vector3 direction)
        {
            Vector3 point = world.SurfacePoint(direction);
            var ray = new Ray(point + direction.normalized * 40f, -direction.normalized);
            Placement placement = Service.Evaluate(ray, null, Vector3.forward, KindOf(tier));
            Assert.AreEqual(PlaceResult.Ok, placement.Result, "실제 조준 광선으로 배치가 허용된다");
            return (Extractor)Service.Place(KindOf(tier), placement);
        }

        [Test]
        public void AllThreeKinds_ArePlacedFromTheRayEvaluation_WithTheirOwnModelCostAndName()
        {
            Make();
            for (int tier = 1; tier <= 3; tier++)
            {
                int before = Wallet.Amount;
                ResourceCost beforeBalance = Wallet.Balance;
                Extractor extractor = Place(tier, TestWorld.Dir(tier * 70f, 20f));
                Assert.IsNotNull(extractor);
                Assert.AreEqual(tier, extractor.Tier);
                Assert.AreEqual(1, extractor.Level, "프리팹의 옛 모델 번호와 관계없이 Lv.1로 시작한다");
                Assert.AreEqual(KindOf(tier), extractor.Kind);
                Assert.AreEqual("추출기 " + tier + "단 Lv.1", extractor.DisplayName);
                Assert.AreEqual("Extractor_L" + (tier * 2 - 1), extractor.gameObject.name);
                Assert.AreEqual(before - Service.CostOf(KindOf(tier)).Total, Wallet.Amount);
                Assert.AreEqual(InstallCost(tier), Service.CostOf(KindOf(tier)));
                Assert.AreEqual(beforeBalance - InstallCost(tier), Wallet.Balance);
                Assert.AreSame(world.Planet, extractor.Body);
            }
            Assert.AreEqual(3, Building.All.Count);
        }

        [Test]
        public void EditingTheNewTable_InvalidatesPowerImmediately_WhileLegacyFieldsStayCompatibilityOnly()
        {
            Make();
            Extractor extractor = Place(2, Home);
            Assert.AreEqual(90f, extractor.Grid.Production);
            int solved = Power.SolveCount;
            world.Config.energy.outputByTier[3] = 123f;
            Assert.AreEqual(123f, extractor.BaseOutput);
            Assert.AreEqual(123f, extractor.Grid.Production, "같은 프레임의 표 원소 변경도 전력 캐시를 무효화한다");
            Assert.Greater(Power.SolveCount, solved);
            world.Config.energy.upgradeCostRatios[0] = .25f;
            Assert.AreEqual(651, extractor.NextUpgradeCost.Total);
            Assert.AreEqual(new ResourceCost(217, 434), extractor.NextUpgradeCost);
            world.Config.energy.maxLevel = 1;
            world.Config.energy.upgradeBaseCost = 9999f;
            world.Config.energy.upgradeCostMultiplier = 9999f;
            world.Config.energy.outputByLevel[0] = 9999f;
            Assert.IsFalse(extractor.IsMaxLevel);
            Assert.AreEqual(651, extractor.NextUpgradeCost.Total);
            Assert.AreEqual(new ResourceCost(217, 434), extractor.NextUpgradeCost);
            Assert.AreEqual(123f, extractor.Grid.Production);
            world.Config.energy.outputByTier = new[] { 77f };
            Assert.AreEqual(77f, extractor.Grid.Production, "표 배열과 길이를 바꿔도 반영된다");
            world.Config.energy.tierMaxLevel = 1;
            Assert.IsTrue(extractor.IsMaxLevel);
            Assert.AreEqual(0, extractor.NextUpgradeCost.Total);
        }

        [Test]
        public void NineOutputs_FollowPlanetLife_AndAsteroidsStayAtHalfThroughEveryUpgrade()
        {
            Make(asteroids: true);
            Asteroid asteroid = world.AsteroidNamed("L1");
            float[,] expected = { { 30f, 45f, 60f }, { 90f, 120f, 150f }, { 220f, 290f, 360f } };
            for (int tier = 1; tier <= 3; tier++)
            {
                Extractor planet = Place(tier, TestWorld.Dir(tier * 70f, 20f));
                var offworld = (Extractor)world.SpawnBuildingLocal(asteroid, KindOf(tier), TestWorld.Dir(tier * 90f, 20f));
                Assert.IsTrue(offworld.OnAsteroid);
                for (int level = 1; level <= 3; level++)
                {
                    float output = expected[tier - 1, level - 1];
                    Assert.AreEqual(output, planet.BaseOutput);
                    Assert.AreEqual(output, offworld.BaseOutput);
                    foreach (float life in new[] { 1f, .5f })
                    {
                        world.Planet.SetLife(world.Planet.MaxLife * life);
                        Assert.AreEqual(output * life, planet.Production, 1e-4f, $"{tier}단 Lv.{level}, 생명력 {life}");
                        Assert.AreEqual(output * .5f, offworld.Production, 1e-4f, "소행성은 행성 생명력과 무관하다");
                        Assert.AreEqual(planet.Production, planet.Grid.Production, 1e-4f, "생명력 변경이 전력망에도 즉시 반영된다");
                    }
                    if (level == 3) continue;
                    Assert.IsTrue(Service.TryUpgrade(planet, out string planetMessage), planetMessage);
                    Assert.IsTrue(Service.TryUpgrade(offworld, out string asteroidMessage), asteroidMessage);
                }
                world.Planet.SetLife(world.Planet.MaxLife);
            }
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void AnUpgrade_KeepsTheObjectTransformWiresModelAndFootprint_EvenBesideAnOverlappingNeighbour(int tier)
        {
            Make();
            Extractor extractor = Place(tier, Home);
            Turret consumer = world.SpawnTurret(world.Offset(Home, 50f, Vector3.forward));
            Assert.IsTrue(world.Gm.Wiring.TryConnect(extractor, consumer, out WireCheck connected), connected.ToString());
            PowerNetwork.Link wire = Power.LinkBetween(extractor, consumer);
            // 새 건설이면 막히는 이웃도 기존 시설의 제자리 업그레이드는 막지 않는다.
            world.SpawnTurret(world.Offset(Home, .5f, Vector3.right));
            GameObject original = extractor.gameObject;
            Vector3 position = extractor.transform.position;
            Quaternion rotation = extractor.transform.rotation;
            Transform parent = extractor.transform.parent;
            float radius = extractor.FootprintRadius;
            Transform[] model = extractor.GetComponentsInChildren<Transform>();
            int count = Building.All.Count;
            int spent = 0;
            ResourceCost spentPair = ResourceCost.Zero;
            foreach (int level in new[] { 2, 3 })
            {
                ResourceCost expectedPair = UpgradeCost(tier, level);
                int expectedCost = expectedPair.Total;
                ResourceCost beforeBalance = Wallet.Balance;
                Assert.AreEqual(expectedPair, extractor.NextUpgradeCost);
                Assert.AreEqual(expectedCost, extractor.NextUpgradeCost.Total);
                Assert.IsNull(Service.UpgradeBlocker(extractor));
                int before = Wallet.Amount;
                Assert.IsTrue(Service.TryUpgrade(extractor, out string message), message);
                spent += expectedCost;
                spentPair += expectedPair;
                Assert.AreEqual(before - expectedCost, Wallet.Amount);
                Assert.AreEqual(beforeBalance - expectedPair, Wallet.Balance);
                Assert.AreEqual(spentPair, extractor.UpgradeSpent);
                Assert.AreEqual(spent, extractor.UpgradeSpent.Total);
                Assert.AreEqual(level, extractor.Level);
                Assert.AreSame(original, extractor.gameObject);
                Assert.IsFalse(extractor.IsDestroyed);
                Assert.AreEqual(count, Building.All.Count);
                Assert.AreEqual(position, extractor.transform.position);
                Assert.AreEqual(rotation, extractor.transform.rotation);
                Assert.AreSame(parent, extractor.transform.parent);
                Assert.AreEqual(radius, extractor.FootprintRadius);
                CollectionAssert.AreEqual(model, extractor.GetComponentsInChildren<Transform>());
                Assert.AreSame(wire, Power.LinkBetween(extractor, consumer));
                Assert.AreSame(extractor.Grid, consumer.Grid);
                Assert.AreEqual(extractor.Production, consumer.Grid.Production);
                Assert.AreEqual(extractor.DisplayName + " 업그레이드 (-" + expectedPair + ")", message);
            }
            int finalWallet = Wallet.Amount;
            Assert.IsTrue(extractor.IsMaxLevel);
            Assert.AreEqual(3, extractor.MaxLevel);
            Assert.AreEqual(0, extractor.NextUpgradeCost.Total);
            Assert.IsFalse(Service.TryUpgrade(extractor, out string maxMessage));
            Assert.AreEqual("이미 최대 레벨입니다", maxMessage);
            Assert.AreEqual(finalWallet, Wallet.Amount);
            Assert.AreEqual(spent, extractor.UpgradeSpent.Total);
            Assert.AreEqual(3, extractor.Level);
        }

        [TestCase(1, ResourceKind.Wood)]
        [TestCase(1, ResourceKind.Ore)]
        [TestCase(2, ResourceKind.Wood)]
        [TestCase(2, ResourceKind.Ore)]
        [TestCase(3, ResourceKind.Wood)]
        [TestCase(3, ResourceKind.Ore)]
        public void InsufficientFunds_AtEitherUpgrade_LeaveLevelSpentPowerAndVisualsUntouched(int tier, ResourceKind lacking)
        {
            Make();
            Extractor extractor = Place(tier, Home);
            for (int level = 1; level <= 2; level++)
            {
                ResourceCost missing = world.LeaveShort(extractor.NextUpgradeCost, lacking);
                ResourceCost beforeBalance = Wallet.Balance;
                ResourceCost spentPair = extractor.UpgradeSpent;
                Assert.AreEqual(extractor.NextUpgradeCost.Total - 1, Wallet.Amount);
                int wallet = Wallet.Amount;
                int spent = extractor.UpgradeSpent.Total;
                int version = Power.Version;
                float production = extractor.Production;
                Color emission = ReadGlow(GlowRenderer(extractor));
                Assert.IsFalse(Service.TryUpgrade(extractor, out string message));
                StringAssert.Contains("자원이 부족합니다", message);
                Assert.AreEqual(wallet, Wallet.Amount);
                Assert.AreEqual(beforeBalance, Wallet.Balance);
                Assert.AreEqual(spentPair, extractor.UpgradeSpent);
                Assert.AreEqual(level, extractor.Level);
                Assert.AreEqual(spent, extractor.UpgradeSpent.Total);
                Assert.AreEqual(version, Power.Version);
                Assert.AreEqual(production, extractor.Production);
                Assert.AreEqual(emission, ReadGlow(GlowRenderer(extractor)));
                TestWorld.Fund(Wallet, missing.Wood, missing.Ore);
                Assert.IsTrue(Service.TryUpgrade(extractor, out message), message);
                Assert.AreEqual(ResourceCost.Zero, Wallet.Balance, "부족한 성분만 보충하면 정확 비용으로 성공");
            }
        }

        [TestCase(1, 1)]
        [TestCase(1, 2)]
        [TestCase(1, 3)]
        [TestCase(2, 1)]
        [TestCase(2, 2)]
        [TestCase(2, 3)]
        [TestCase(3, 1)]
        [TestCase(3, 2)]
        [TestCase(3, 3)]
        public void Demolition_ReturnsInstallCostAndHalfOfActualUpgradeSpending(int tier, int targetLevel)
        {
            Make();
            Extractor extractor = Place(tier, Home);
            int actualSpent = 0;
            ResourceCost actualSpentPair = ResourceCost.Zero;
            for (int level = 1; level < targetLevel; level++)
            {
                int before = Wallet.Amount;
                ResourceCost beforeBalance = Wallet.Balance;
                Assert.IsTrue(Service.TryUpgrade(extractor, out string upgraded), upgraded);
                actualSpent += before - Wallet.Amount;
                actualSpentPair += beforeBalance - Wallet.Balance;
            }
            Assert.AreEqual(actualSpent, extractor.UpgradeSpent.Total);
            Assert.AreEqual(actualSpentPair, extractor.UpgradeSpent);
            ResourceCost refundPair = RefundCost(tier, targetLevel);
            int refund = refundPair.Total;
            Assert.AreEqual(InstallCost(tier) + actualSpentPair.ScaleRounded(.5f), refundPair);
            Assert.AreEqual(refund, Service.RefundOf(extractor).Total);
            Assert.AreEqual(refundPair, Service.RefundOf(extractor));
            int wallet = Wallet.Amount;
            ResourceCost beforeRefund = Wallet.Balance;
            Assert.IsTrue(Service.TryDemolish(extractor, out string message), message);
            Assert.AreEqual(wallet + refund, Wallet.Amount);
            Assert.AreEqual(beforeRefund + refundPair, Wallet.Balance);
            Assert.IsTrue(extractor.IsDestroyed);
            Assert.AreEqual(0, Building.All.Count);
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void AnExtractor_AllowsThreePaidWires_RejectsTheFourth_AndOtherBuildingsStillAllowOne(int tier)
        {
            Make();
            Extractor extractor = Place(tier, Home);
            var consumers = new Turret[4];
            for (int i = 0; i < consumers.Length; i++) consumers[i] = world.SpawnTurret(world.Ring(Home, 50f, i * 90f));
            Assert.AreEqual(3, extractor.WireCapacity);
            for (int i = 0; i < 3; i++)
            {
                int before = Wallet.Amount;
                int oreBefore = Wallet.Ore;
                Assert.IsTrue(world.Gm.Wiring.TryConnect(extractor, consumers[i], out WireCheck result), result.ToString());
                Assert.Greater(before - Wallet.Amount, 0);
                Assert.AreEqual(before - Wallet.Amount, Power.LinkBetween(extractor, consumers[i]).Cost);
                Assert.AreEqual(oreBefore, Wallet.Ore, "전선은 광석을 쓰지 않는다");
            }
            Assert.AreEqual(3, Power.WireCountOf(extractor));
            int wallet = Wallet.Amount;
            Assert.IsFalse(world.Gm.Wiring.TryConnect(extractor, consumers[3], out WireCheck fourth));
            Assert.AreEqual(WireCheck.CapacityA, fourth);
            Assert.IsFalse(world.Gm.Wiring.TryConnect(consumers[3], extractor, out fourth));
            Assert.AreEqual(WireCheck.CapacityB, fourth);
            Assert.AreEqual(wallet, Wallet.Amount);
            Assert.IsFalse(Power.IsLinked(extractor, consumers[3]));
            Assert.AreEqual(1, consumers[0].WireCapacity);
            Assert.IsFalse(world.Gm.Wiring.TryConnect(consumers[0], consumers[1], out WireCheck ordinary));
            Assert.AreEqual(WireCheck.CapacityA, ordinary);
            Assert.AreEqual(wallet, Wallet.Amount);
        }

        static Renderer GlowRenderer(Extractor extractor)
        {
            Renderer renderer = extractor.GetComponentsInChildren<Renderer>().FirstOrDefault(r => r.sharedMaterial != null && r.sharedMaterial.name.StartsWith("Art_Emissive"));
            Assert.IsNotNull(renderer, "실제 모델에 Art_Emissive 공유 재질 렌더러가 있다");
            return renderer;
        }

        static Color ReadGlow(Renderer renderer)
        {
            var block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            return block.GetColor(EmissionId);
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void TheThreeLevels_OnlyIncreaseEmission_AndClearingHighlightRestoresTheLevelBrightness(int tier)
        {
            Make();
            Extractor extractor = Place(tier, Home);
            Renderer renderer = GlowRenderer(extractor);
            Material shared = renderer.sharedMaterial;
            Color original = shared.GetColor(EmissionId);
            float previous = 0f;
            for (int level = 1; level <= 3; level++)
            {
                Color actual = ReadGlow(renderer);
                Color expected = original * world.Config.energy.levelGlow[level - 1];
                Assert.That(Vector4.Distance(actual, expected), Is.LessThan(1e-5f));
                Assert.Greater(actual.maxColorComponent, previous);
                Assert.LessOrEqual(actual.maxColorComponent, 1.8f);
                previous = actual.maxColorComponent;
                extractor.SetHighlight(Color.magenta);
                Assert.AreEqual(Color.magenta, ReadGlow(renderer));
                extractor.SetHighlight(null);
                Assert.AreEqual(actual, ReadGlow(renderer));
                Assert.AreSame(shared, renderer.sharedMaterial);
                Assert.AreEqual(original, shared.GetColor(EmissionId), "공유 재질 원본은 바뀌지 않는다");
                if (level < 3) Assert.IsTrue(Service.TryUpgrade(extractor, out string message), message);
            }
        }

        [UnityTest]
        public IEnumerator ActualUInput_UpgradesEveryTierTwice_AndKeepsTheAimedObject()
        {
            Make();
            var input = new FakeInput();
            GameInput.Source = input;
            world.CreateCamera();
            PlayerController player = world.SpawnPlayer(Vector3.up);
            var interactor = player.GetComponent<PlayerInteractor>();
            yield return null;
            yield return null;
            for (int tier = 1; tier <= 3; tier++)
            {
                Vector3 direction = world.Offset(Vector3.up, 12f, player.transform.forward);
                Extractor extractor = Place(tier, direction);
                yield return null;
                yield return null;
                Assert.AreSame(extractor, interactor.AimedBuilding, "정면 추출기를 실제 조준하고 있다");
                for (int level = 2; level <= 3; level++)
                {
                    int wallet = Wallet.Amount;
                    int cost = extractor.NextUpgradeCost.Total;
                    ResourceCost costPair = extractor.NextUpgradeCost;
                    ResourceCost beforeBalance = Wallet.Balance;
                    input.UpgradePressed = true;
                    yield return null;
                    input.UpgradePressed = false;
                    Assert.AreEqual(level, extractor.Level);
                    Assert.AreEqual(wallet - cost, Wallet.Amount);
                    Assert.AreEqual(beforeBalance - costPair, Wallet.Balance);
                    Assert.AreSame(extractor, interactor.AimedBuilding);
                    yield return null;
                }
                int finalWallet = Wallet.Amount;
                input.UpgradePressed = true;
                yield return null;
                input.UpgradePressed = false;
                Assert.AreEqual(finalWallet, Wallet.Amount);
                Assert.AreEqual("이미 최대 레벨입니다", world.Gm.ToastText);
                extractor.Dismantle();
                yield return null;
                yield return null;
            }
        }

        [Test]
        public void EveryOutput_HasARecordedDefenseCapacity_AndTheNextConsumerCausesShortage()
        {
            Make();
            float[] use = { world.Config.turret.energyConsumption, world.Config.radar.energyConsumption, world.Config.missileLauncher.energyConsumption, world.Config.laser.energyConsumption, world.Config.shield.energyConsumption, world.Config.nuke.energyConsumption };
            CollectionAssert.AreEqual(new[] { 12f, 10f, 14f, 18f, 15f, 30f }, use);
            int[,] expected = { { 2, 3, 2, 1, 2, 1 }, { 3, 4, 3, 2, 3, 1 }, { 5, 6, 4, 3, 4, 2 }, { 7, 9, 6, 5, 6, 3 }, { 10, 12, 8, 6, 8, 4 }, { 12, 15, 10, 8, 10, 5 }, { 18, 22, 15, 12, 14, 7 }, { 24, 29, 20, 16, 19, 9 }, { 30, 36, 25, 20, 24, 12 } };
            for (int tier = 1; tier <= 3; tier++)
            {
                Extractor extractor = Place(tier, TestWorld.Dir(tier * 70f, 20f));
                for (int level = 1; level <= 3; level++)
                {
                    var row = new StringBuilder($"추출기 {tier}단 Lv.{level} 출력 {extractor.Production}: 포탑/레이더/미사일/레이저/보호막/핵 = ");
                    for (int kind = 0; kind < use.Length; kind++)
                    {
                        int count = expected[(tier - 1) * 3 + level - 1, kind];
                        var graph = new PowerGraph();
                        graph.SetNode(0, extractor.Production, 0f);
                        for (int i = 1; i <= count; i++)
                        {
                            graph.SetNode(i, 0f, use[kind]);
                            Assert.IsTrue(graph.Connect(0, i));
                        }
                        PowerGrid enough = graph.Solve().Single();
                        Assert.AreEqual(1f, enough.Satisfaction);
                        Assert.IsFalse(enough.InShortage);
                        graph.SetNode(count + 1, 0f, use[kind]);
                        graph.Connect(0, count + 1);
                        PowerGrid shortage = graph.Solve().Single();
                        Assert.IsTrue(shortage.InShortage);
                        Assert.Less(shortage.Satisfaction, 1f);
                        if (kind > 0) row.Append('/');
                        row.Append(count);
                    }
                    Metric.Log(row.ToString());
                    if (level < 3) Assert.IsTrue(Service.TryUpgrade(extractor, out string message), message);
                }
            }
            Assert.GreaterOrEqual(world.Config.energy.GetBaseOutput(1, 1), world.Config.turret.energyConsumption, "기본 1단 추출기 한 대로 포탑 한 대를 감당한다");
        }
    }
}
