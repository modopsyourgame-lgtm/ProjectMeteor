using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>추출기 출력(행성 생명력 연동), 종류별 비용의 제자리 업그레이드, 아트 프리팹 보존</summary>
    public class ExtractorPlayTests
    {
        TestWorld world;

        [SetUp]
        public void SetUp() => world = TestWorld.Create();

        [TearDown]
        public void TearDown() => world.Dispose();

        [Test]
        public void Output_IsHalf_WhenPlanetLifeIs50Percent()
        {
            Planet planet = world.Planet;
            EnergyConfig energy = world.Config.energy;
            var extractors = new Extractor[3 * energy.tierMaxLevel];
            for (int tier = 1; tier <= 3; tier++)
            for (int level = 1; level <= energy.tierMaxLevel; level++)
            {
                int index = (tier - 1) * energy.tierMaxLevel + level - 1;
                extractors[index] = world.SpawnExtractor(TestWorld.Dir(index * 30f, 0f), tier, level);
            }

            planet.SetLife(planet.MaxLife);
            float[] full = extractors.Select(e => e.Production).ToArray();
            for (int i = 0; i < full.Length; i++)
            {
                Assert.That(full[i], Is.EqualTo(energy.outputByTier[i]).Within(1e-4f), $"출력 표 {i} 생명력 100%");
            }

            planet.SetLife(planet.MaxLife * 0.5f);
            var line = new StringBuilder();
            for (int i = 0; i < extractors.Length; i++)
            {
                float half = extractors[i].Production;
                Assert.That(half, Is.EqualTo(full[i] * 0.5f).Within(1e-4f), $"Lv{i + 1} 생명력 50%");
                Assert.That(half, Is.EqualTo(energy.outputByTier[i] * 0.5f).Within(1e-4f));
                line.Append($"  Lv{i + 1}: {full[i]:F2} -> {half:F2}");
            }

            // 전력망 합계에도 그대로 반영되어야 한다.
            for (int i = 0; i < extractors.Length - 1; i++) world.Gm.Power.Connect(extractors[i], extractors[i + 1]);
            PowerGrid grid = extractors[0].Grid;
            float expectedTotal = energy.outputByTier.Take(extractors.Length).Sum() * 0.5f;
            Assert.That(grid.Production, Is.EqualTo(expectedTotal).Within(1e-3f));

            Metric.Log($"추출기 출력 (행성 생명력 100% -> 50%){line}  | 전력망 생산 합계 {grid.Production:F2} (기대 {expectedTotal:F2})");
        }

        [Test]
        public void Output_FollowsLifeRatio_AcrossTheRange()
        {
            Planet planet = world.Planet;
            Extractor e = world.SpawnExtractor(Vector3.up, 1, 1);
            float baseOutput = world.Config.energy.GetBaseOutput(1, 1);

            foreach (float ratio in new[] { 1f, 0.75f, 0.5f, 0.25f, 0.1f, 0f })
            {
                planet.SetLife(planet.MaxLife * ratio);
                Assert.That(e.Production, Is.EqualTo(baseOutput * ratio).Within(1e-4f), $"비율 {ratio}");
            }
        }

        [Test]
        public void Output_DropsAfterAMeteorHitsTheGround()
        {
            Planet planet = world.Planet;
            Extractor e = world.SpawnExtractor(TestWorld.Dir(0f, 0f), 1, 1); // 충돌 지점에서 멀리 떨어진 곳
            float baseOutput = world.Config.energy.GetBaseOutput(1, 1);
            Assert.That(e.Production, Is.EqualTo(baseOutput).Within(1e-4f));

            MeteorConfig large = world.Config.GetMeteor(MeteorSize.Large);
            ImpactResolver.Resolve(planet, world.SurfacePoint(Vector3.up), large.damageRadius, large.planetDamage);

            float expectedRatio = (planet.MaxLife - large.planetDamage) / planet.MaxLife;
            Assert.IsFalse(e.IsDestroyed);
            Assert.That(e.Production, Is.EqualTo(baseOutput * expectedRatio).Within(1e-4f));
            Metric.Log($"운석(대) 충돌 후 생명력 {planet.Life}/{planet.MaxLife} -> 추출기 1단 Lv.1 출력 {baseOutput:F2} -> {e.Production:F2}");
        }

        [Test]
        public void Upgrade_ScalesTheLegacyRatioPayment_AndKeepsTheSameObjectAndPrefab()
        {
            EnergyConfig energy = world.Config.energy;
            world.Fund(50000, 50000);
            Extractor current = world.SpawnExtractor(Vector3.up, 1, 1);
            GameObject original = current.gameObject;
            string originalName = current.name;
            float footprint = current.FootprintRadius;

            // Legacy 12/24 and 20/40 payments, independently scaled by 217/20.
            ResourceCost[] expectedPayments = { new ResourceCost(131, 260), new ResourceCost(217, 434) };
            Assert.AreEqual(expectedPayments.Length + 1, energy.tierMaxLevel);
            var line = new StringBuilder();
            for (int level = 1; level < energy.tierMaxLevel; level++)
            {
                int before = world.Gm.Wallet.Amount;
                ResourceCost expectedCost = expectedPayments[level - 1];
                int cost = expectedCost.Total;
                ResourceCost beforeBalance = world.Gm.Wallet.Balance;
                Assert.AreEqual(expectedCost, current.NextUpgradeCost);
                Assert.AreEqual(cost, current.NextUpgradeCost.Total, "HUD에 보이는 비용");

                Assert.IsTrue(world.Gm.Buildings.TryUpgrade(current, out string message), message);
                int spent = before - world.Gm.Wallet.Amount;
                Assert.AreEqual(cost, spent, $"Lv{level}->Lv{level + 1} 실제 지불");
                Assert.AreEqual(beforeBalance - expectedCost, world.Gm.Wallet.Balance);

                Assert.AreEqual(1, Building.All.Count, "제자리 업그레이드 뒤에도 시설은 하나");
                Assert.AreSame(current, Building.All[0]);
                Assert.AreEqual(level + 1, current.Level);
                Assert.AreSame(original, current.gameObject);
                Assert.AreEqual(originalName, current.name, "같은 종류는 모델을 바꾸지 않는다");
                Assert.AreEqual(footprint, current.FootprintRadius, "점유 반경도 그대로");
                line.Append($"  Lv{level}->{level + 1}: {spent}");
            }

            int walletAtMax = world.Gm.Wallet.Amount;
            Assert.IsTrue(current.IsMaxLevel);
            Assert.IsFalse(world.Gm.Buildings.TryUpgrade(current, out _), "최대 레벨은 더 못 올린다");
            Assert.AreEqual(walletAtMax, world.Gm.Wallet.Amount, "실패하면 자원이 줄지 않는다");
            Metric.Log($"추출기 1단 제자리 업그레이드 비용 (기존 정수 비용의 217/20배 올림){line}");
        }

        [Test]
        public void Upgrade_Fails_AndKeepsEverything_WhenNotEnoughResources()
        {
            Extractor e = world.SpawnExtractor(Vector3.up, 1, 1);
            int cost = e.NextUpgradeCost.Total;
            Assert.Greater(cost, 0);
            world.Drain(); // 두 자원 모두 소진

            Assert.IsFalse(world.Gm.Buildings.TryUpgrade(e, out string message));
            StringAssert.Contains(e.NextUpgradeCost.ToString(), message);
            Assert.AreEqual(0, world.Gm.Wallet.Amount);
            Assert.AreEqual(1, e.Level);
            Assert.IsFalse(e.IsDestroyed);
        }

        [Test]
        public void Upgrade_KeepsTheWiresAttached()
        {
            Extractor ex = world.SpawnExtractor(TestWorld.Dir(0f, 90f), 1, 1);
            Turret turret = world.SpawnTurret(TestWorld.Dir(20f, 90f - 5f));
            world.Fund(5000, 5000);
            Assert.IsTrue(world.Gm.Power.Connect(ex, turret));

            Assert.IsTrue(world.Gm.Buildings.TryUpgrade(ex, out _));

            var upgraded = (Extractor)Building.All.Single(b => b is Extractor);
            Assert.AreSame(ex, upgraded);
            Assert.AreEqual(2, upgraded.Level);
            Assert.IsTrue(world.Gm.Power.IsLinked(upgraded, turret), "같은 추출기에 전선이 남아 있어야 한다");
            Assert.AreEqual(1, world.Gm.Power.Links.Count);
            Assert.That(upgraded.Grid.Production, Is.EqualTo(world.Config.energy.GetBaseOutput(1, 2)).Within(1e-4f));
        }

        [Test]
        public void TheFiveArtPrefabs_KeepTheirDifferentGeometry_AndBakeTheExpectedTier()
        {
            // 기존 5개 아트 슬롯은 높이/폭/삼각형을 그대로 보존한다. 게임은 L1/L3/L5를 세 종류로 사용한다.
            // 지상 높이 10/14/19/26/35m, 바닥 최대 폭 8/11/14/18/24m (아트 manifest 의 값), 콜라이더는 지상 부분만 감싸는 박스.
            PrefabCatalog catalog = world.Catalog;
            Assert.AreEqual(5, catalog.extractorLevelPrefabs.Length);
            int[] tiers = { 1, 1, 2, 2, 3 };

            float[] aboveGround = { 10f, 14f, 19f, 26f, 35f };
            float[] width = { 8f, 11f, 14f, 18f, 24f };
            float previousHeight = 0f, previousWidth = 0f;
            int previousTriangles = 0;
            var lines = new System.Collections.Generic.List<string>();
            for (int level = 1; level <= catalog.extractorLevelPrefabs.Length; level++)
            {
                GameObject prefab = catalog.GetExtractorPrefab(level);
                Assert.IsNotNull(prefab, "Lv" + level);
                Assert.AreEqual(tiers[level - 1], prefab.GetComponent<Extractor>().Tier, "아트 슬롯에 구운 종류 값");
                Assert.AreEqual(1, prefab.GetComponent<Extractor>().Level, "프리팹의 시작 레벨");

                var box = prefab.GetComponent<BoxCollider>();
                Assert.IsNotNull(box, "Lv" + level + ": 지상 부분을 감싸는 박스 콜라이더");
                float height = box.size.y;
                Assert.AreEqual(aboveGround[level - 1], height, 0.01f, "Lv" + level + " 지상 높이");
                Assert.Greater(height, previousHeight, "레벨이 오를수록 높아진다");
                Assert.AreEqual(width[level - 1], box.size.x, 0.01f, "Lv" + level + " 바닥 최대 폭");
                Assert.Greater(box.size.x, previousWidth, "레벨이 오를수록 넓어진다");
                previousHeight = height;
                previousWidth = box.size.x;

                int triangles = 0;
                foreach (MeshFilter mf in prefab.GetComponentsInChildren<MeshFilter>())
                {
                    for (int s = 0; s < mf.sharedMesh.subMeshCount; s++) triangles += (int)(mf.sharedMesh.GetSubMesh(s).indexCount / 3);
                }
                Assert.Greater(triangles, previousTriangles, "레벨이 오를수록 모델이 복잡해진다");
                previousTriangles = triangles;
                lines.Add($"Lv{level} 높이 {height:F0}m / 폭 {box.size.x:F0}m / 삼각형 {triangles}");
            }
            Assert.AreEqual(5, catalog.extractorLevelPrefabs.Distinct().Count(), "프리팹 5개가 서로 다른 에셋");
            Metric.Log("추출기 아트 슬롯 프리팹: " + string.Join(" | ", lines) + " (전선 기둥 포함 삼각형)");
        }
    }

    /// <summary>전력망: 생산/소비 합산, 전선 끊기, 시설 파괴 시 분리, 전력 부족 효율</summary>
    public class PowerNetworkPlayTests
    {
        TestWorld world;

        [SetUp]
        public void SetUp() => world = TestWorld.Create();

        [TearDown]
        public void TearDown() => world.Dispose();

        [Test]
        public void GridTotals_MatchTheBuildings_AndAnUnwiredTurretHasNoPower()
        {
            EnergyConfig e = world.Config.energy;
            float turretUse = world.Config.turret.energyConsumption;
            Extractor ex1 = world.SpawnExtractor(TestWorld.Dir(0f, 0f), 1, 1);
            Extractor ex2 = world.SpawnExtractor(TestWorld.Dir(30f, 0f), 1, 1);
            Turret t1 = world.SpawnTurret(TestWorld.Dir(60f, 0f));
            Turret t2 = world.SpawnTurret(TestWorld.Dir(90f, 0f)); // 선 없음

            PowerNetwork net = world.Gm.Power;
            Assert.IsTrue(net.Connect(ex1, t1));
            Assert.IsTrue(net.Connect(ex2, t1));
            net.Refresh(true);

            Assert.AreEqual(2, net.Grids.Count);
            PowerGrid main = t1.Grid;
            Assert.That(main.Production, Is.EqualTo(e.GetBaseOutput(1, 1) * 2f).Within(1e-4f));
            Assert.That(main.Consumption, Is.EqualTo(turretUse).Within(1e-4f));
            Assert.That(main.Satisfaction, Is.EqualTo(1f).Within(1e-6f));

            PowerGrid alone = t2.Grid;
            Assert.AreNotSame(main, alone);
            Assert.That(alone.Production, Is.EqualTo(0f));
            Assert.That(alone.Consumption, Is.EqualTo(turretUse).Within(1e-4f));
            Assert.That(t2.Efficiency, Is.EqualTo(0f));

            Assert.That(net.TotalProduction, Is.EqualTo(main.Production).Within(1e-4f));
            Assert.That(net.TotalConsumption, Is.EqualTo(turretUse * 2f).Within(1e-4f));
            Metric.Log($"전력망 합산: 망A 생산 {main.Production} / 소비 {main.Consumption} (충족 {main.Satisfaction:P0}), 망B(전선 없는 포탑) 생산 {alone.Production} / 소비 {alone.Consumption} (충족 {alone.Satisfaction:P0}), 전체 생산 {net.TotalProduction} / 소비 {net.TotalConsumption}");
        }

        [Test]
        public void CuttingAWire_SplitsTheNetworkIntoTwo()
        {
            EnergyConfig e = world.Config.energy;
            // 소비 24에서는 부족하고 분리 후 소비 12는 감당하는 시험 공급량.
            e.outputByTier[0] = 22f;
            float turretUse = world.Config.turret.energyConsumption;
            Extractor ex = world.SpawnExtractor(TestWorld.Dir(0f, 0f), 1, 1);
            Turret t1 = world.SpawnTurret(TestWorld.Dir(30f, 0f));
            Turret t2 = world.SpawnTurret(TestWorld.Dir(60f, 0f));
            PowerNetwork net = world.Gm.Power;
            net.Connect(ex, t1);
            net.Connect(t1, t2);

            // 끊기 전: 한 망, 생산 22 / 소비 24 -> 부족
            net.Refresh(true);
            Assert.AreEqual(1, net.Grids.Count);
            PowerGrid before = ex.Grid;
            Assert.That(before.Production, Is.EqualTo(e.GetBaseOutput(1, 1)).Within(1e-4f));
            Assert.That(before.Consumption, Is.EqualTo(turretUse * 2f).Within(1e-4f));
            Assert.IsTrue(before.InShortage);
            float satBefore = before.Satisfaction;
            Assert.That(t1.Efficiency, Is.EqualTo(satBefore).Within(1e-6f));
            Assert.That(t2.Efficiency, Is.EqualTo(satBefore).Within(1e-6f));

            // 전선 끊기
            Assert.IsTrue(net.Disconnect(t1, t2));
            net.Refresh(true);
            Assert.AreEqual(2, net.Grids.Count, "전선을 끊으면 망이 분리");
            PowerGrid left = ex.Grid;
            PowerGrid right = t2.Grid;
            Assert.AreSame(left, t1.Grid);
            Assert.AreNotSame(left, right);
            Assert.That(left.Production, Is.EqualTo(e.GetBaseOutput(1, 1)).Within(1e-4f));
            Assert.That(left.Consumption, Is.EqualTo(turretUse).Within(1e-4f));
            Assert.That(left.Satisfaction, Is.EqualTo(1f).Within(1e-6f));
            Assert.That(right.Production, Is.EqualTo(0f));
            Assert.That(right.Consumption, Is.EqualTo(turretUse).Within(1e-4f));
            Assert.That(t2.Efficiency, Is.EqualTo(0f));

            // 다시 이으면 합쳐진다
            Assert.IsTrue(net.Connect(t1, t2));
            net.Refresh(true);
            Assert.AreEqual(1, net.Grids.Count);

            Metric.Log($"전선 끊기: 1망 [생산 {before.Production}/소비 {before.Consumption}, 충족 {satBefore:P1}] -> 2망 [생산 {left.Production}/소비 {left.Consumption}, 충족 {left.Satisfaction:P0}] + [생산 {right.Production}/소비 {right.Consumption}, 충족 {right.Satisfaction:P0}]");
        }

        [Test]
        public void ADestroyedBuilding_TakesItsWiresWithIt_AndSplitsTheNetwork()
        {
            Extractor a = world.SpawnExtractor(TestWorld.Dir(0f, 0f), 1, 1);
            Turret b = world.SpawnTurret(TestWorld.Dir(30f, 0f));
            Turret c = world.SpawnTurret(TestWorld.Dir(60f, 0f));
            PowerNetwork net = world.Gm.Power;
            net.Connect(a, b);
            net.Connect(b, c);
            net.Refresh(true);
            Assert.AreEqual(1, net.Grids.Count);
            Assert.AreEqual(2, net.Links.Count);

            b.Break();

            Assert.AreEqual(0, net.Links.Count, "가운데 시설의 전선 2개가 함께 사라진다");
            Assert.AreEqual(2, net.Grids.Count);
            Assert.AreNotSame(a.Grid, c.Grid);
            Assert.AreEqual(2, Building.All.Count);
        }

        [Test]
        public void Connect_RejectsDuplicatesAndSelf()
        {
            Extractor a = world.SpawnExtractor(TestWorld.Dir(0f, 0f), 1, 1);
            Turret b = world.SpawnTurret(TestWorld.Dir(30f, 0f));
            PowerNetwork net = world.Gm.Power;

            Assert.IsFalse(net.Connect(a, a));
            Assert.IsTrue(net.Connect(a, b));
            Assert.IsFalse(net.Connect(b, a), "같은 쌍을 다시 잇지 못한다");
            Assert.AreEqual(1, net.Links.Count);
            Assert.IsTrue(net.Disconnect(b, a));
            Assert.AreEqual(0, net.Links.Count);
        }

        [Test]
        public void WireView_DrawsOneLinePerLink_AndFollowsChanges()
        {
            Extractor a = world.SpawnExtractor(TestWorld.Dir(0f, 0f), 1, 1);
            Turret b = world.SpawnTurret(TestWorld.Dir(30f, 0f));
            Turret c = world.SpawnTurret(TestWorld.Dir(60f, 0f));
            Assert.AreEqual(0, world.Gm.Wires.LineCount);

            world.Gm.Power.Connect(a, b);
            world.Gm.Power.Connect(b, c);
            Assert.AreEqual(2, world.Gm.Wires.LineCount);

            world.Gm.Power.Disconnect(a, b);
            Assert.AreEqual(1, world.Gm.Wires.LineCount);
        }
    }
}
