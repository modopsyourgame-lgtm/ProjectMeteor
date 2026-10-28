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
            for (int level = 1; level <= 5; level++) yield return (BuildingKind.Extractor, level);
            foreach (BuildingKind kind in Enum.GetValues(typeof(BuildingKind)))
            {
                if (kind != BuildingKind.Extractor) yield return (kind, 1);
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
            world.Gm.Wallet.Add(1000000);
            BuildingService svc = world.Gm.Buildings;
            FootprintConfig f = world.Config.build.footprint;
            Vector3 baseDir = TestWorld.Dir(20f, 30f);
            int checks = 0;
            float smallest = float.MaxValue, largest = 0f;
            foreach ((BuildingKind existingKind, int existingLevel) in Variants())
            {
                Building existing = world.SpawnBuilding(existingKind, baseDir, existingLevel);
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
            Metric.Log($"점유 반경 쌍 검사: 기존 건물 17종(전선 기둥 3종 포함) x 새 건물 13종 x 거리 4곳 = {checks}번, 필요한 중심 거리 {smallest:F1}m ~ {largest:F1}m (모두 '반경 합 + 여백 {f.gap}m' 미만 TooClose / 이상 Ok)");
        }

        [Test]
        public void TheSameSpotBesideATurret_IsFreeForSmallBuildings_AndTooCloseForBigOnes()
        {
            // 전역 8m 규칙에서는 불가능했다: 기존 포탑 옆의 같은 자리가 새 건물의 크기에 따라 갈린다
            world.Gm.Wallet.Add(100000);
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
                Assert.AreEqual(kind == BuildingKind.LaunchPad || kind == BuildingKind.NukeSilo ? PlaceResult.TooClose : PlaceResult.Ok, At(9.5f, kind), kind + ": 포탑에서 9.5m");
            }
            Metric.Log($"같은 자리 판정: 포탑 옆 7m 에서 작은 건물 {smalls.Length}종(전선 기둥 3종 포함) Ok / 추출기 Lv1 · 레이더 · 발사대 TooClose, 9.5m 에서는 발사대만 TooClose (전역 8m 규칙에서는 모두 같은 결과였다)");
        }

        [Test]
        public void TheCollidersOfTwoBuildings_DoNotOverlap_AtTheRequiredDistance_InAnyOrientation()
        {
            // 점유 원이 서로 닿지 않으면 모델(콜라이더)도 닿지 않는다: 모든 쌍을 필요한 거리에 두고 8방향 x 양쪽 8방향으로 돌려 본다.
            FootprintConfig f = world.Config.build.footprint;
            var instances = new Dictionary<(BuildingKind, int), Collider>();
            float x = 0f;
            foreach ((BuildingKind kind, int level) in Variants())
            {
                GameObject prefab = kind == BuildingKind.Extractor ? world.Catalog.GetExtractorPrefab(level) : world.Catalog.GetBuildingPrefab(kind);
                GameObject go = Object.Instantiate(prefab, new Vector3(x, 5000f, 0f), Quaternion.identity);
                world.Track(go);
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
        public void TheUpgrade_IsRefusedForNoRoom_WhenTheNextLevelFootprintOverlapsANeighbour()
        {
            world.Gm.Wallet.Add(100000);
            BuildingService svc = world.Gm.Buildings;
            FootprintConfig f = world.Config.build.footprint;
            Vector3 baseDir = TestWorld.Dir(20f, 30f);
            Extractor extractor = world.SpawnExtractor(baseDir, 1);

            // 이웃 포탑: Lv1 점유와는 겹치지 않고(5.0 + 2.6 + 1.0 = 8.6m 이상) Lv2 점유(6.9 + 2.6 + 1.0 = 10.5m)와는 겹치는 거리
            float need1 = f.RadiusOf(BuildingKind.Extractor, 1) + f.turret + f.gap;
            float need2 = f.RadiusOf(BuildingKind.Extractor, 2) + f.turret + f.gap;
            Assert.Less(need1, need2);
            float distance = (need1 + need2) * 0.5f;
            Vector3 neighbourDir = PointAtChord(baseDir, distance, Vector3.up);
            Assert.AreEqual(PlaceResult.Ok, svc.EvaluateAt(world.SurfacePoint(neighbourDir), Vector3.forward, null, BuildingKind.Turret).Result, "Lv1 일 때는 이 자리에 포탑을 지을 수 있었다");
            Turret neighbour = world.SpawnTurret(neighbourDir);

            int wallet = world.Gm.Wallet.Amount;
            Assert.AreSame(neighbour, svc.UpgradeBlocker(extractor), "올리면 겹치는 이웃");
            bool refused = svc.TryUpgrade(extractor, out string message);
            Assert.IsFalse(refused, message);
            StringAssert.Contains("공간 부족", message);
            StringAssert.Contains("Lv.2", message);
            StringAssert.Contains(neighbour.DisplayName, message);
            Assert.AreEqual(wallet, world.Gm.Wallet.Amount, "거절하면 자원을 쓰지 않는다");
            Assert.AreEqual(1, extractor.Level);
            Assert.IsFalse(extractor.IsDestroyed, "원래 추출기가 그대로 있다");
            Assert.AreEqual(2, Building.All.Count);

            // 이웃을 치우면 올릴 수 있다
            Object.DestroyImmediate(neighbour.gameObject);
            Assert.IsNull(svc.UpgradeBlocker(extractor));
            bool upgraded = svc.TryUpgrade(extractor, out message);
            Assert.IsTrue(upgraded, message);
            Extractor next = Building.All.OfType<Extractor>().Single();
            Assert.AreEqual(2, next.Level);
            Assert.AreEqual(f.RadiusOf(BuildingKind.Extractor, 2), next.FootprintRadius, 1e-4f, "올린 추출기는 Lv2 의 점유 반경");
            Assert.Less(world.Gm.Wallet.Amount, wallet, "올리면 자원을 쓴다");
            Metric.Log($"업그레이드 공간: 추출기 Lv1 - 포탑 {distance:F1}m (Lv1 필요 {need1:F1}m < {distance:F1}m < Lv2 필요 {need2:F1}m) -> '{message}' 거절 없이 올림은 이웃을 치운 뒤, 거절 때 자원 변화 0, 거절 문구에 '공간 부족' · 'Lv.2' · 이웃 이름");
        }

        [Test]
        public void TheUpgradeRefusalMessage_NamesTheNextLevelRadiusAndTheBlockingBuilding()
        {
            world.Gm.Wallet.Add(100000);
            Vector3 baseDir = TestWorld.Dir(20f, 30f);
            Extractor extractor = world.SpawnExtractor(baseDir, 3);
            FootprintConfig f = world.Config.build.footprint;
            // Lv3 필요: 8.8 + 레이더 5.7 + 1.0 = 15.5m, Lv4 필요: 11.2 + 5.7 + 1.0 = 17.9m -> 그 가운데 16.7m
            float need3 = f.RadiusOf(BuildingKind.Extractor, 3) + f.radar + f.gap, need4 = f.RadiusOf(BuildingKind.Extractor, 4) + f.radar + f.gap;
            world.SpawnRadar(PointAtChord(baseDir, (need3 + need4) * 0.5f, Vector3.up));
            bool refused = world.Gm.Buildings.TryUpgrade(extractor, out string message);
            Assert.IsFalse(refused);
            StringAssert.Contains("공간 부족", message);
            StringAssert.Contains("Lv.4", message);
            StringAssert.Contains(f.RadiusOf(BuildingKind.Extractor, 4).ToString("F1") + "m", message, "다음 레벨의 점유 반경");
            StringAssert.Contains("레이더", message, "겹치는 건물 이름");
            Assert.AreEqual(3, extractor.Level);
        }

        [Test]
        public void AnExtractorWithNoNeighbours_UpgradesAllTheWayToLevelFive()
        {
            world.Gm.Wallet.Add(1000000);
            Extractor extractor = world.SpawnExtractor(TestWorld.Dir(20f, 30f), 1);
            for (int level = 1; level < 5; level++)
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
            world.Gm.Wallet.Add(100000);
            Extractor extractor = world.SpawnExtractor(TestWorld.Dir(20f, 30f), 1);
            // 다른 천체(소행성) 위의 건물은 간격 검사에 섞이지 않는다
            Asteroid asteroid = world.AsteroidNamed("L1");
            world.SpawnBuildingLocal(asteroid, BuildingKind.Turret, Vector3.up);
            Assert.IsNull(world.Gm.Buildings.UpgradeBlocker(extractor), "자기 자신과 다른 천체의 건물은 막지 않는다");
            Assert.IsTrue(world.Gm.Buildings.TryUpgrade(extractor, out string message), message);
        }
    }
}
