using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 에셋 연결 3단계: 건물별 점유 반경. 건물 14종(추출기는 레벨마다)의 모든 쌍이 '두 반경의 합 + 여백' 미만이면 거절되고 그 이상이면 허용되는지,
    /// 그 거리에서 실제 콜라이더가 어느 방향으로 돌려 놓아도 겹치지 않는지, 추출기 업그레이드가 다음 레벨의 점유가 이웃과 겹치면 '공간 부족' 으로 거절되는지.
    /// 3차 3단계: 건물 옆 자동 전선 기둥이 없어져 점유 반경이 모델 바닥 모서리만으로 줄었고(추출기 Lv1 5.0 · 미사일 발사대 2.1 · 레이저 2.3 · 보호막 2.1 · 송신기 2.3 · 수신기 2.5),
    /// 전선 기둥 Mk1~Mk3 (반경 0.5)가 건물 종류로 더해져 변형이 17종(추출기 5 + 나머지 12)이다. 건물 종류를 모두 도는 검사라 기둥은 자동으로 들어간다.
    /// </summary>
    public class FootprintPlayTests
    {
        TestWorld world;

        [SetUp]
        public void SetUp() => world = TestWorld.Create(asteroids: true);

        [TearDown]
        public void TearDown() => world.Dispose();

        static IEnumerable<(BuildingKind kind, int level)> Variants()
        {
            for (int level = 1; level <= 3; level++)
            foreach (var kind in new[] { BuildingKind.Extractor, BuildingKind.ExtractorTier2, BuildingKind.ExtractorTier3 }) yield return (kind, level);
            foreach (BuildingKind kind in Enum.GetValues(typeof(BuildingKind)))
            {
                if (kind != BuildingKind.Extractor && kind != BuildingKind.ExtractorTier2 && kind != BuildingKind.ExtractorTier3) yield return (kind, 1);
            }
        }

        static string Name(BuildingKind kind, int level) => kind == BuildingKind.Extractor ? "추출기 Lv" + level : kind.ToString();

        /// <summary>fromDir 에서 직선(현) 거리 chord 만큼 떨어진 지표 방향</summary>
        Vector3 PointAtChord(Vector3 fromDir, float chord, Vector3 tangentHint)
        {
            float angleDeg = 2f * Mathf.Asin(chord / (2f * world.Planet.Radius)) * Mathf.Rad2Deg;
            Vector3 up = fromDir.normalized;
            Vector3 heading = Vector3.ProjectOnPlane(tangentHint, up).normalized;
            return Quaternion.AngleAxis(angleDeg, Vector3.Cross(up, heading).normalized) * up;
        }

        [Test]
        public void EveryPairOfBuildings_IsRefusedBelowTheSumOfTheRadiiPlusTheGap_AndAllowedFromIt()
        {
            world.Fund(500000, 500000);
            BuildingService svc = world.Gm.Buildings;
            FootprintConfig f = world.Config.build.footprint;
            Vector3 baseDir = TestWorld.Dir(20f, 30f);
            int checks = 0;
            float smallest = float.MaxValue, largest = 0f;
            foreach ((BuildingKind existingKind, int existingLevel) in Variants())
            {
                int tier = existingKind == BuildingKind.Extractor ? 1 : existingKind == BuildingKind.ExtractorTier2 ? 2 : existingKind == BuildingKind.ExtractorTier3 ? 3 : 0;
                Building existing = tier > 0 ? world.SpawnExtractor(baseDir, tier, existingLevel) : world.SpawnBuilding(existingKind, baseDir);
                if (existing is Extractor extractor) Assert.AreEqual(existingLevel, extractor.Level, "열거한 레벨이 실제 객체에 적용된다");
                Assert.AreEqual(f.RadiusOf(existingKind, existingLevel), existing.FootprintRadius, 1e-4f, Name(existingKind, existingLevel) + ": 건물이 설정의 점유 반경을 읽는다");
                foreach (BuildingKind newKind in Enum.GetValues(typeof(BuildingKind)))
                {
                    float need = f.RadiusOf(existingKind, existingLevel) + f.RadiusOf(newKind, 1) + f.gap;
                    smallest = Mathf.Min(smallest, need);
                    largest = Mathf.Max(largest, need);
                    foreach ((float distance, bool valid) in new[] { (need * 0.5f, false), (need - 0.2f, false), (need + 0.2f, true), (need * 1.5f, true) })
                    {
                        Vector3 dir = PointAtChord(baseDir, distance, Vector3.up);
                        Placement p = svc.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, newKind);
                        Assert.AreEqual(valid ? PlaceResult.Ok : PlaceResult.TooClose, p.Result,
                            $"기존 {Name(existingKind, existingLevel)} 옆 새 {newKind}: {distance:F1}m (필요 {need:F1}m = {f.RadiusOf(existingKind, existingLevel)} + {f.RadiusOf(newKind, 1)} + 여백 {f.gap})");
                        checks++;
                    }
                }
                Object.DestroyImmediate(existing.gameObject);   // 한 쌍씩만 본다 (DestroyImmediate 는 Building.All 에서도 바로 뺀다)
            }
            Assert.AreEqual(0, Building.All.Count);
            Metric.Log($"점유 반경 쌍 검사: 기존 변형 {Variants().Count()}종(추출기3단x3레벨/본부 포함) x 새 건물 {Enum.GetValues(typeof(BuildingKind)).Length}종 x 거리4곳 = {checks}번, 필요한 중심 거리 {smallest:F1}m ~ {largest:F1}m (모두 '반경 합 + 여백 {f.gap}m' 미만 TooClose / 이상 Ok)");
        }

        [Test]
        public void TheSameSpotBesideATurret_IsFreeForSmallBuildings_AndTooCloseForBigOnes()
        {
            // 전역 8m 규칙에서는 불가능했다: 기존 포탑 옆의 같은 자리가 새 건물의 크기에 따라 갈린다
            world.Fund(50000, 50000);
            FootprintConfig f = world.Config.build.footprint;
            Vector3 baseDir = TestWorld.Dir(20f, 30f);
            world.SpawnTurret(baseDir);
            BuildingService svc = world.Gm.Buildings;
            PlaceResult At(float meters, BuildingKind kind) => svc.EvaluateAt(world.SurfacePoint(PointAtChord(baseDir, meters, Vector3.up)), Vector3.forward, null, kind).Result;

            // 7m: 포탑 · 미사일 발사대 · 레이저 · 보호막 · 송전탑 · 송신기 · 수신기 · 전선 기둥 Mk1~Mk3 (필요 4.1~6.8m)는 되고, 추출기 Lv1(8.6m) · 레이더(9.3m) · 발사대(14.3m)는 안 된다
            // (3차 3단계: 자동 전선 기둥이 없어져 추출기 Lv1 · 미사일 발사대 · 레이저 · 보호막 · 송신기 · 수신기의 반경이 줄었다. 전선 기둥 3종은 반경 0.5)
            var smalls = new[]
            {
                BuildingKind.Turret, BuildingKind.MissileLauncher, BuildingKind.Laser, BuildingKind.ShieldGenerator, BuildingKind.Pylon, BuildingKind.Transmitter, BuildingKind.Receiver,
                BuildingKind.WirePoleMk1, BuildingKind.WirePoleMk2, BuildingKind.WirePoleMk3,
            };
            foreach (BuildingKind small in smalls)
            {
                Assert.Less(f.turret + f.RadiusOf(small) + f.gap, 7f, small + " 필요 거리");
                Assert.AreEqual(PlaceResult.Ok, At(7f, small), small + ": 포탑에서 7m");
            }
            foreach (BuildingKind big in new[] { BuildingKind.Extractor, BuildingKind.Radar, BuildingKind.LaunchPad })
            {
                Assert.Greater(f.turret + f.RadiusOf(big) + f.gap, 7f, big + " 필요 거리");
                Assert.AreEqual(PlaceResult.TooClose, At(7f, big), big + ": 포탑에서 7m 는 너무 가깝다");
            }
            // 9.5m: 발사대(14.3m)만 안 된다 (레이더는 9.3m 라 된다)
            foreach (BuildingKind kind in Enum.GetValues(typeof(BuildingKind)))
            {
                Assert.AreEqual(kind == BuildingKind.LaunchPad || kind == BuildingKind.NukeSilo || kind == BuildingKind.ExtractorTier2 || kind == BuildingKind.ExtractorTier3 ? PlaceResult.TooClose : PlaceResult.Ok, At(9.5f, kind), kind + ": 포탑에서 9.5m");
            }
            Metric.Log($"같은 자리 판정: 포탑 옆 7m 에서 작은 건물 {smalls.Length}종(전선 기둥 3종 포함) Ok / 추출기 Lv1 · 레이더 · 발사대 TooClose, 9.5m 에서는 발사대만 TooClose (전역 8m 규칙에서는 모두 같은 결과였다)");
        }

        [Test]
        public void TheCollidersOfTwoBuildings_DoNotOverlap_AtTheRequiredDistance_InAnyOrientation()
        {
            // 점유 원이 서로 닿지 않으면 모델(콜라이더)도 닿지 않는다: 모든 쌍을 필요한 거리에 두고 8방향 x 양쪽 8방향으로 돌려 본다.
            world.Fund(500000, 500000);
            FootprintConfig f = world.Config.build.footprint;
            var instances = new Dictionary<(BuildingKind, int), Collider>();
            float x = 0f;
            foreach ((BuildingKind kind, int level) in Variants())
            {
                GameObject prefab = world.Catalog.GetBuildingPrefab(kind);
                GameObject go = Object.Instantiate(prefab, new Vector3(x, 5000f, 0f), Quaternion.identity);
                world.Track(go);
                if (go.GetComponent<Extractor>() is Extractor extractor)
                {
                    for (int target = 2; target <= level; target++) Assert.IsTrue(world.Gm.Buildings.TryUpgrade(extractor, out string message), message);
                    Assert.AreEqual(level, extractor.Level);
                }
                instances[(kind, level)] = go.GetComponent<Collider>();
                x += 100f;
            }
            Physics.SyncTransforms();

            int pairs = 0, poses = 0;
            float closest = float.MaxValue;
            foreach ((BuildingKind ka, int la) in Variants())
            {
                foreach ((BuildingKind kb, int lb) in Variants())
                {
                    Collider a = instances[(ka, la)], b = instances[(kb, lb)];
                    float need = BuildRules.RequiredDistance(f.RadiusOf(ka, la), f.RadiusOf(kb, lb), f.gap);
                    for (int bearing = 0; bearing < 8; bearing++)
                    {
                        Vector3 offset = Quaternion.Euler(0f, bearing * 45f, 0f) * Vector3.forward * need;
                        for (int yawA = 0; yawA < 8; yawA++)
                        {
                            for (int yawB = 0; yawB < 8; yawB++)
                            {
                                Quaternion ra = Quaternion.Euler(0f, yawA * 45f, 0f), rb = Quaternion.Euler(0f, yawB * 45f, 0f);
                                bool overlap = Physics.ComputePenetration(a, Vector3.zero, ra, b, offset, rb, out _, out float depth);
                                Assert.IsFalse(overlap, $"{Name(ka, la)} (방향 {yawA * 45}도) 와 {Name(kb, lb)} (방향 {yawB * 45}도) 를 {need:F1}m (방위 {bearing * 45}도) 에 두면 콜라이더가 {depth:F2}m 겹친다");
                                poses++;
                            }
                        }
                    }
                    closest = Mathf.Min(closest, need);
                    pairs++;
                }
            }
            Metric.Log($"콜라이더 겹침 검사: 건물 {instances.Count}종(전선 기둥 3종 포함)의 모든 쌍 {pairs}개 x 방위 8 x 방향 8 x 8 = {poses}가지 자세에서 필요한 거리(최소 {closest:F1}m)에 두면 겹침 0");
        }

        [Test]
        public void UpgradeInPlace_DoesNotUseTheOldLargerFootprint_AndPreservesNeighbours()
        {
            world.Fund(50000, 50000);
            var svc = world.Gm.Buildings;
            Vector3 dir = TestWorld.Dir(20,30);
            var extractor = world.SpawnExtractor(dir, 1, 1);
            var neighbour = world.SpawnTurret(PointAtChord(dir, 9.5f, Vector3.up));
            Assert.IsNull(svc.UpgradeBlocker(extractor));
            int before = world.Gm.Wallet.Amount, cost = extractor.NextUpgradeCost.Total;
            float radius = extractor.FootprintRadius;
            Assert.IsTrue(svc.TryUpgrade(extractor, out string message), message);
            Assert.AreEqual(before-cost, world.Gm.Wallet.Amount);
            Assert.AreEqual(2, extractor.Level);
            Assert.AreEqual(radius, extractor.FootprintRadius);
            Assert.AreSame(extractor, Building.All.OfType<Extractor>().Single());
            Assert.IsFalse(neighbour.IsDestroyed); Assert.AreEqual(2, Building.All.Count);
        }

        [Test]
        public void Tier3Upgrade_HasNoSpaceRefusal_AndNamesTheNewTierLevel()
        {
            world.Fund(50000, 50000);
            Vector3 dir = TestWorld.Dir(20,30);
            var extractor = world.SpawnExtractor(dir, 3, 1);
            var neighbour = world.SpawnRadar(PointAtChord(dir, 22, Vector3.up));
            float radius=extractor.FootprintRadius;
            Assert.IsTrue(world.Gm.Buildings.TryUpgrade(extractor, out string message), message);
            StringAssert.Contains("3단", message); StringAssert.Contains("Lv.2", message);
            Assert.AreEqual(2,extractor.Level); Assert.AreEqual(radius,extractor.FootprintRadius);
            Assert.IsFalse(neighbour.IsDestroyed);
        }

        [Test]
        public void AnExtractorWithNoNeighbours_UpgradesAllTheWayToLevelThree()
        {
            world.Fund(500000, 500000);
            Extractor extractor = world.SpawnExtractor(TestWorld.Dir(20f, 30f), 1);
            for (int level = 1; level < 3; level++)
            {
                Assert.IsNull(world.Gm.Buildings.UpgradeBlocker(extractor), "Lv" + level + " -> Lv" + (level + 1));
                Assert.IsTrue(world.Gm.Buildings.TryUpgrade(extractor, out string message), message);
                extractor = Building.All.OfType<Extractor>().Single();
                Assert.AreEqual(level + 1, extractor.Level);
            }
            Assert.IsNull(world.Gm.Buildings.UpgradeBlocker(extractor), "최대 레벨에서는 막는 건물이 없다");
            Assert.IsFalse(world.Gm.Buildings.TryUpgrade(extractor, out string maxMessage));
            StringAssert.Contains("최대 레벨", maxMessage);
        }

        [Test]
        public void TheUpgradeDoesNotCountTheExtractorItself_NorBuildingsOnAnotherBody()
        {
            world.Fund(50000, 50000);
            Extractor extractor = world.SpawnExtractor(TestWorld.Dir(20f, 30f), 1);
            // 다른 천체(소행성) 위의 건물은 간격 검사에 섞이지 않는다
            Asteroid asteroid = world.AsteroidNamed("L1");
            world.SpawnBuildingLocal(asteroid, BuildingKind.Turret, Vector3.up);
            Assert.IsNull(world.Gm.Buildings.UpgradeBlocker(extractor), "자기 자신과 다른 천체의 건물은 막지 않는다");
            Assert.IsTrue(world.Gm.Buildings.TryUpgrade(extractor, out string message), message);
        }
    }
}
