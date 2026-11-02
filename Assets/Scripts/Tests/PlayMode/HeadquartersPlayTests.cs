using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    public class HeadquartersPlayTests
    {
        TestWorld world;
        static readonly Vector3 Home = TestWorld.Dir(30, 20);

        [TearDown] public void Cleanup() => world?.Dispose();
        void Make(bool asteroids = false) => world = TestWorld.Create(c => c.planet.rotationSpeedDeg = 0f, asteroids: asteroids);

        [Test]
        public void Prefab_HasOneRootBoxAndASeparateCatalogSlot_WithinItsFivePointSevenMeterFootprint()
        {
            Make();
            GameObject prefab = world.Catalog.GetBuildingPrefab(BuildingKind.Headquarters);
            Assert.IsNotNull(prefab);
            Assert.IsNotNull(prefab.GetComponent<Headquarters>());
            Assert.AreEqual(BuildingKind.Headquarters, prefab.GetComponent<Building>().Kind);
            Assert.AreEqual(1, prefab.GetComponents<Collider>().Length);
            Assert.AreEqual(1, prefab.GetComponentsInChildren<Collider>(true).Length);
            BoxCollider box = prefab.GetComponent<BoxCollider>();
            Assert.IsNotNull(box);
            Assert.AreEqual(new Vector3(8, 5, 8), box.size);
            Assert.AreEqual(new Vector3(0, 2.5f, 0), box.center);
            Assert.IsEmpty(prefab.GetComponentsInChildren<MeshCollider>(true));
            float radius = world.Config.build.footprint.RadiusOf(BuildingKind.Headquarters);
            Assert.AreEqual(5.7f, radius);
            Assert.LessOrEqual(Mathf.Sqrt(4 * 4 + 4 * 4), radius, "8x8 바닥 모서리를 점유 반경이 덮는다");
            Assert.AreEqual(0f, box.center.y - box.size.y * .5f, "콜라이더는 지면에서 시작한다");
            foreach (BuildingKind kind in System.Enum.GetValues(typeof(BuildingKind)))
                if (kind != BuildingKind.Headquarters) Assert.AreNotSame(prefab, world.Catalog.GetBuildingPrefab(kind), kind.ToString());
            Assert.Greater(prefab.GetComponentsInChildren<MeshFilter>(true).Length, 0, "교체 가능한 임시 시각부가 있다");
            foreach (MeshFilter filter in prefab.GetComponentsInChildren<MeshFilter>(true)) Assert.IsNotNull(filter.sharedMesh);
        }

        [Test]
        public void ServicePlacement_IsFreeAtZeroBalance_AndRegistersTheFirstHeadquarters()
        {
            Make();
            Assert.IsNull(world.Gm.Headquarters, "기존 TestWorld의 본부 기본값은 OFF다");
            world.Drain();
            Assert.AreEqual(ResourceCost.Zero, world.Gm.Buildings.CostOf(BuildingKind.Headquarters));
            Placement placement = world.Gm.Buildings.EvaluateAt(world.Planet, world.SurfacePoint(Home), Vector3.forward, null, BuildingKind.Headquarters);
            Assert.IsTrue(placement.IsValid, placement.Result.ToString());
            Building built = world.Gm.Buildings.Place(BuildingKind.Headquarters, placement);
            Assert.IsInstanceOf<Headquarters>(built);
            Assert.AreSame(built, world.Gm.Headquarters);
            Assert.AreSame(world.Planet, built.Body);
            Assert.AreEqual(ResourceCost.Zero, world.Gm.Wallet.Balance);
            Assert.AreEqual(1000f, built.HitPoints);
            Assert.AreEqual(20f, built.Production);
            Assert.AreEqual(0f, built.Consumption);
            Assert.AreEqual(3, built.WireCapacity);
        }

        [Test]
        public void OnlyThreePaidWiresCanConnect_AndTheFourthRefusalChangesNothing()
        {
            Make();
            Headquarters hq = world.SpawnHeadquarters(Home);
            var turrets = new Turret[4];
            for (int i = 0; i < turrets.Length; i++) turrets[i] = world.SpawnTurret(world.Ring(Home, 30, i * 90));
            world.SetFunds(217, 99); // The original 20-wood wire fixture budget scaled by 217/20.
            int paid = 0;
            for (int i = 0; i < 3; i++)
            {
                Assert.AreEqual(WireCheck.Ok, world.Gm.Wiring.Check(hq, turrets[i], out _, out int price));
                Assert.Greater(price, 0);
                Assert.IsTrue(world.Gm.Wiring.TryConnect(hq, turrets[i], out WireCheck result), result.ToString());
                paid += price;
            }
            Assert.AreEqual(3, world.Gm.Power.WireCountOf(hq));
            Assert.AreEqual(new ResourceCost(217 - paid, 99), world.Gm.Wallet.Balance, "전선은 나무만 지불한다");
            ResourceCost before = world.Gm.Wallet.Balance;
            Assert.IsFalse(world.Gm.Wiring.TryConnect(hq, turrets[3], out WireCheck refused));
            Assert.AreEqual(WireCheck.CapacityA, refused);
            Assert.AreEqual(before, world.Gm.Wallet.Balance);
            Assert.AreEqual(3, world.Gm.Power.WireCountOf(hq));
            Assert.AreEqual(0, world.Gm.Power.WireCountOf(turrets[3]));
            Assert.AreEqual(20f, hq.Grid.Production);
            Assert.AreEqual(36f, hq.Grid.Consumption);
            Assert.That(hq.Grid.Satisfaction, Is.EqualTo(20f / 36f).Within(1e-6));
            world.Config.wire.hqCapacity = 4;
            Assert.AreEqual(4, hq.WireCapacity, "본부의 별도 연결수 설정을 읽는다");
            Assert.IsTrue(world.Gm.Wiring.TryConnect(hq, turrets[3], out WireCheck expanded), expanded.ToString());
        }

        [Test]
        public void Production_IsConstantOnBothBodies_AndDoesNotUsePlanetLifeOrTheAsteroidExtractorMultiplier()
        {
            Make(asteroids: true);
            Headquarters planet = world.SpawnHeadquarters(Home);
            Headquarters asteroid = (Headquarters)world.SpawnBuildingLocal(world.Gm.Asteroids[0], BuildingKind.Headquarters, Home);
            world.Planet.SetLife(world.Planet.MaxLife * .5f);
            world.Config.asteroid.extractorOutputMultiplier = .1f;
            Assert.AreEqual(20f, planet.Production);
            Assert.AreEqual(20f, asteroid.Production);
            Assert.AreEqual(3, asteroid.WireCapacity);
            Assert.AreSame(planet, world.Gm.Headquarters, "이후 직접 만든 본부가 첫 등록을 덮어쓰지 않는다");
        }

        [Test]
        public void ProductionSetting_InvalidatesPowerInTheSameFrame_WithoutRebuildingProximityEdges()
        {
            Make();
            Headquarters hq = world.SpawnHeadquarters(Home);
            Assert.AreEqual(20f, hq.Grid.Production);
            PowerNetwork power = world.Gm.Power;
            int version = power.Version, solves = power.SolveCount, edges = power.PylonRecomputeCount;
            world.Config.headquarters.production = 31;
            Assert.Greater(power.Version, version);
            Assert.AreEqual(31f, hq.Grid.Production);
            Assert.AreEqual(solves + 1, power.SolveCount);
            Assert.AreEqual(edges, power.PylonRecomputeCount, "출력 변경은 근접 간선 구조를 바꾸지 않는다");
            version = power.Version; solves = power.SolveCount;
            world.Config.headquarters.production = 31;
            Assert.AreEqual(version, power.Version);
            Assert.AreEqual(31f, hq.Grid.Production);
            Assert.AreEqual(solves, power.SolveCount);
        }

        [Test]
        public void DemolitionIsAlwaysBlocked_ButDamagedHeadquartersCanBeRepairedUsingItsSeparateReferencePrice()
        {
            Make();
            Headquarters hq = world.SpawnHeadquarters(Home);
            world.SetFunds(272, 271);
            foreach (float damage in new[] { 0f, 500f })
            {
                hq.TakeHit(damage);
                float health = hq.HitPoints;
                ResourceCost before = world.Gm.Wallet.Balance;
                Assert.AreEqual("본부는 철거할 수 없습니다", world.Gm.Buildings.CanDemolish(hq));
                Assert.IsFalse(world.Gm.Buildings.TryDemolish(hq, out string message));
                Assert.AreEqual("본부는 철거할 수 없습니다", message);
                Assert.AreEqual(health, hq.HitPoints);
                Assert.AreEqual(before, world.Gm.Wallet.Balance);
                Assert.IsFalse(hq.IsDestroyed);
                Assert.AreEqual(0, world.Gm.Stats.BuildingsDemolished);
            }
            Assert.AreEqual(ResourceCost.Zero, world.Gm.Buildings.RefundOf(hq));
            Assert.AreEqual(new ResourceCost(272, 271), world.Gm.Buildings.RepairCostOf(hq), "legacy half-health payment 25/25 scaled to total 543, wood 272");
            Assert.IsTrue(world.Gm.Buildings.TryRepair(hq, out string repaired), repaired);
            Assert.AreEqual(1000f, hq.HitPoints);
            Assert.AreEqual(ResourceCost.Zero, world.Gm.Wallet.Balance);
            hq.TakeHit(500);
            world.Config.headquarters.repairReferenceCost = 301;
            world.Config.headquarters.repairReferenceWood = 37;
            Assert.AreEqual(new ResourceCost(10, 66), world.Gm.Buildings.RepairCostOf(hq), "37나무/264광석 x 잃은비율.5 x 수리비율.5를 각각 올림");
        }

        [Test]
        public void DuplicateHeadquartersCannotReplaceTheRegisteredOne_AndItsDestructionDoesNotEndTheGame()
        {
            Make();
            Headquarters first = world.SpawnHeadquarters(Home);
            Headquarters duplicate = world.SpawnHeadquarters(world.Offset(Home, 50, Vector3.forward));
            world.Gm.RegisterHeadquarters(first);
            Assert.AreSame(first, world.Gm.Headquarters);
            duplicate.TakeHit(1000);
            Assert.IsTrue(duplicate.IsDestroyed);
            Assert.IsTrue(first.IsAlive);
            Assert.AreSame(first, world.Gm.Headquarters);
            Assert.AreEqual(GameState.Playing, world.Gm.State);
        }

        [Test]
        public void FatalHitOnTheRegisteredHeadquarters_SendsTheBreakEventBeforeUnregistering()
        {
            Make();
            Headquarters hq = world.SpawnHeadquarters(Home);
            int destroyed = 0;
            hq.Destroyed += _ => destroyed++;
            hq.TakeHit(1000);
            Assert.AreEqual(1, destroyed, "OnRemoved에서 구독을 먼저 해제하면 본부 파괴를 잃는다");
            Assert.AreEqual(GameState.GameOver, world.Gm.State);
            Assert.AreEqual(GameOverReason.HeadquartersDestroyed, world.Gm.EndReason);
            Assert.AreEqual(0f, hq.HitPoints);
            Assert.AreEqual(1000f, world.Gm.Stats.HeadquartersDamageTaken);
            hq.Break();
            Assert.AreEqual(1, destroyed);
        }

        [Test]
        public void TenThousandSmallHits_RecordTheExactActualHpLoss_InDoubleStatistics()
        {
            // 6차 6단계: 실제 HP 손실 합은 1000인데 float 누적 통계는 999.86처럼 줄어 기록됐다.
            Make();
            Headquarters hq = world.SpawnHeadquarters(Home);
            Assert.AreEqual(1000f, hq.MaxHitPoints);
            float floatReplay = 0; double actualLoss = 0; int hits = 0;
            while (hq.IsAlive)
            {
                float before = hq.HitPoints;
                hq.TakeHit(.1f);
                float loss = before - hq.HitPoints;
                floatReplay += loss; actualLoss += loss;
                Assert.Less(++hits, 20000);
            }
            Assert.AreEqual(10001, hits);
            Assert.AreEqual(1000d, actualLoss, "건물마다 실제 손실의 독립 double 합");
            Assert.AreNotEqual(1000f, floatReplay, "이전 float 누적 방식이면 이 시험이 실패해야 한다");
            Assert.AreEqual(1000d, world.Gm.Stats.HeadquartersDamageTaken);
            Assert.AreEqual(1000d, world.Gm.Stats.BuildingDamageTaken);
        }

        [UnityTest]
        public IEnumerator QuietDismantling_UnregistersWithoutGameOver_AndAllowsANewHeadquartersRegistration()
        {
            Make();
            Headquarters first = world.SpawnHeadquarters(Home);
            int destroyed = 0;
            first.Destroyed += _ => destroyed++;
            first.Dismantle();
            Assert.AreEqual(0f, first.HitPoints);
            Assert.AreEqual(0, destroyed);
            Assert.AreEqual(GameState.Playing, world.Gm.State);
            yield return null;
            Assert.IsNull(world.Gm.Headquarters);
            Headquarters replacement = world.SpawnHeadquarters(Home);
            Assert.AreSame(replacement, world.Gm.Headquarters);
            Assert.AreEqual(GameState.Playing, world.Gm.State);
            Assert.AreEqual(GameOverReason.None, world.Gm.EndReason);
        }
    }
}
