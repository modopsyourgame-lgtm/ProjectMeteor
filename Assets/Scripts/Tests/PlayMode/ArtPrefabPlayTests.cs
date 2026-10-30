using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 에셋 연결 2단계: 게임 안에서 보는 프리팹 동작.
    /// 운석(소/중/대 각 모델 3종)과 파편(모델 3종)은 생성될 때 변형 하나를 무작위로 고르고 무작위로 돌려 둔다. 그 무작위는 게임 무작위(UnityEngine.Random)를 쓰지 않는다.
    /// 운석의 눈에 보이는 크기는 설정 지름(visualRadius x 2)이다. 건설 유령은 서브메시가 여러 개인 모델에도 모든 슬롯에 유령 재질을 입힌다.
    /// </summary>
    public class ArtPrefabPlayTests
    {
        TestWorld world;

        [SetUp]
        public void SetUp() => world = TestWorld.Create();

        [TearDown]
        public void TearDown() => world.Dispose();

        static int ActiveChildren(Transform pivot)
        {
            int n = 0;
            foreach (Transform t in pivot) if (t.gameObject.activeSelf) n++;
            return n;
        }

        [Test]
        public void MeteorsOfEverySize_PickOneOfTheThreeModels_AtSpawn_AndAreRotatedRandomly()
        {
            var lines = new List<string>();
            foreach (MeteorSize size in new[] { MeteorSize.Small, MeteorSize.Medium, MeteorSize.Large })
            {
                var chosen = new Dictionary<int, int> { { 0, 0 }, { 1, 0 }, { 2, 0 } };
                var rotations = new HashSet<string>();
                const int count = 60;
                for (int i = 0; i < count; i++)
                {
                    Meteor meteor = world.SpawnMeteor(size, world.Planet.Center + Vector3.up * (world.Planet.Radius + 3000f));
                    var variants = meteor.GetComponent<VisualVariants>();
                    Assert.IsNotNull(variants, size + ": 변형 컴포넌트");
                    Assert.AreEqual(3, variants.VariantCount);
                    Assert.That(variants.ChosenIndex, Is.InRange(0, 2));
                    chosen[variants.ChosenIndex]++;
                    Transform pivot = meteor.transform.Find("Visual");
                    Assert.AreEqual(1, ActiveChildren(pivot), size + ": 켜진 모델은 고른 하나뿐");
                    Assert.IsTrue(variants.Chosen.activeSelf);
                    Quaternion q = pivot.localRotation;
                    Assert.AreEqual(1f, Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w), 1e-3f, "회전은 정규화돼 있다");
                    rotations.Add($"{q.x:F2},{q.y:F2},{q.z:F2},{q.w:F2}");
                }
                foreach (var kv in chosen) Assert.Greater(kv.Value, 6, size + ": 변형 " + kv.Key + " 이(가) " + count + "번 중 " + kv.Value + "번 (3종이 고르게 나와야 한다)");
                Assert.Greater(rotations.Count, count * 9 / 10, size + ": 회전이 매번 다르다 (" + rotations.Count + "/" + count + ")");
                lines.Add($"{size} 변형 {chosen[0]}/{chosen[1]}/{chosen[2]} 회전 {rotations.Count}종");
            }
            Metric.Log("운석 생성 60번씩: " + string.Join(", ", lines));
        }

        [Test]
        public void TheDebris_PicksOneOfTheThreeFragmentModels_AtSpawn()
        {
            var chosen = new Dictionary<int, int> { { 0, 0 }, { 1, 0 }, { 2, 0 } };
            const int count = 60;
            for (int i = 0; i < count; i++)
            {
                Debris debris = Debris.Spawn(world.Planet.Center + Vector3.up * (world.Planet.Radius + 40f), 5);
                Assert.IsNotNull(debris);
                world.Track(debris.gameObject);
                var variants = debris.GetComponent<VisualVariants>();
                Assert.AreEqual(3, variants.VariantCount);
                chosen[variants.ChosenIndex]++;
                Assert.AreEqual(1, ActiveChildren(debris.transform.Find("Visual")));
            }
            foreach (var kv in chosen) Assert.Greater(kv.Value, 6, "파편 변형 " + kv.Key + " 이(가) " + count + "번 중 " + kv.Value + "번");
            Metric.Log($"파편 생성 {count}번: 변형 {chosen[0]}/{chosen[1]}/{chosen[2]}");
        }

        [Test]
        public void ChoosingVariants_DoesNotTouchTheGameRandomSequence()
        {
            // 같은 웨이브를 두 세계에서 비트 단위로 비교하는 테스트가 있어서, 변형 고르기가 UnityEngine.Random 의 수열을 써 버리면 안 된다.
            Random.InitState(4242);
            var expected = new float[8];
            for (int i = 0; i < expected.Length; i++) expected[i] = Random.value;

            Random.InitState(4242);
            var prefab = world.Catalog.GetMeteorPrefab(MeteorSize.Medium);
            for (int i = 0; i < 20; i++)
            {
                GameObject go = Object.Instantiate(prefab);   // Awake 에서 변형을 고른다
                world.Track(go);
            }
            var actual = new float[8];
            for (int i = 0; i < actual.Length; i++) actual[i] = Random.value;
            CollectionAssert.AreEqual(expected, actual, "변형 고르기 20번 뒤에도 UnityEngine.Random 수열이 그대로다");
            Metric.Log("변형 고르기 20번 전후의 UnityEngine.Random 수열 8개가 같다 (변형 무작위는 자체 System.Random)");
        }

        [Test]
        public void TheMeteorsVisibleSize_IsTheConfigDiameter_ForEveryVariant()
        {
            var lines = new List<string>();
            foreach (MeteorSize size in new[] { MeteorSize.Small, MeteorSize.Medium, MeteorSize.Large })
            {
                float diameter = world.Config.GetMeteor(size).visualRadius * 2f;
                float smallest = float.MaxValue, largest = 0f;
                var seen = new HashSet<int>();
                for (int i = 0; i < 40; i++)
                {
                    Meteor meteor = world.SpawnMeteor(size, world.Planet.Center + Vector3.up * (world.Planet.Radius + 3000f));
                    var variants = meteor.GetComponent<VisualVariants>();
                    seen.Add(variants.ChosenIndex);
                    meteor.transform.rotation = Quaternion.identity;                       // 운석 생성 때의 무작위 회전과 시각부의 무작위 회전을 풀어 둔다:
                    meteor.transform.Find("Visual").localRotation = Quaternion.identity;   // 돌려 두면 축 정렬 경계가 부풀어 크기를 못 잰다
                    // 눈에 보이는 크기: 고른 모델 렌더러 경계(월드 축 정렬)의 가장 긴 변. 불규칙한 바위라 지름과 똑같지는 않고, 모델 지름의 0.6~1.45 배 안이다.
                    Bounds b = default;
                    bool first = true;
                    foreach (Renderer r in variants.Chosen.GetComponentsInChildren<Renderer>())
                    {
                        if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds);
                    }
                    Assert.IsFalse(first, size + ": 렌더러가 있다");
                    float longest = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                    smallest = Mathf.Min(smallest, longest);
                    largest = Mathf.Max(largest, longest);
                    Assert.That(longest, Is.InRange(diameter * 0.6f, diameter * 1.45f), size + " 변형 " + variants.ChosenIndex + ": 보이는 크기 " + longest + "m, 설정 지름 " + diameter + "m");
                }
                Assert.AreEqual(3, seen.Count, size + ": 세 변형을 모두 봤다");
                lines.Add($"{size} 설정 지름 {diameter:F1}m, 보이는 가장 긴 변 {smallest:F2}~{largest:F2}m");
            }
            Metric.Log("운석 보이는 크기: " + string.Join(" / ", lines));
        }

        [Test]
        public void TheBuildGhost_PutsTheGhostMaterialOnEverySubMeshSlot_OfEveryModelBuilding()
        {
            BuildingService svc = world.Gm.Buildings;
            var catalog = world.Catalog;
            world.Fund(5000, 5000);   // 자원이 모자라면 유령이 무효 색이 된다
            Placement ok = svc.EvaluateAt(world.SurfacePoint(TestWorld.Dir(10f, 10f)), Vector3.forward, null, BuildingKind.Turret);
            Assert.IsTrue(ok.IsValid, ok.Result.ToString());
            int totalSlots = 0, models = 0;
            // 3차 3단계: 전선 기둥 Mk1~Mk3 도 같은 건설 유령을 쓴다 (건물 14종 + 기둥 3종)
            foreach (GameObject prefab in ModelPrefabChecks.AllBuildingPrefabs(catalog).Concat(ModelPrefabChecks.WirePolePrefabs(catalog)))
            {
                var preview = new BuildPreview();
                preview.Show(prefab, ok, catalog);
                world.Track(preview.Root.gameObject);
                int expectedParts = ModelPrefabChecks.DrawnMeshCount(prefab);   // 합친 메시(켜진 렌더러)만 유령에 들어간다
                Assert.AreEqual(expectedParts, preview.PartCount, prefab.name + ": 유령 도형 수");
                foreach (MeshRenderer r in preview.Root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (r.name == BuildPreview.IgnoredPartName) continue;
                    var mf = r.GetComponent<MeshFilter>();
                    Assert.AreEqual(mf.sharedMesh.subMeshCount, r.sharedMaterials.Length, prefab.name + "/" + r.name + ": 서브메시마다 재질 슬롯 하나");
                    foreach (Material m in r.sharedMaterials)
                    {
                        Assert.AreSame(catalog.previewValidMaterial, m, prefab.name + "/" + r.name + ": 유령 재질");
                        totalSlots++;
                    }
                }
                models++;
            }
            Metric.Log($"건설 유령: 모델 건물 {models}종 모두 유령 재질이 모든 서브메시 슬롯({totalSlots}개)에 입혀진다");
        }

        [Test]
        public void ABuiltBuilding_KeepsItsModelAndAimsTheSameAsItsPrefab()
        {
            // 건물을 실제로 세우면(Instantiate) 프리팹의 모델 구조가 그대로 따라오고, 조준용 콜라이더가 루트에 하나 있다.
            Turret turret = world.SpawnTurret(TestWorld.Dir(20f, 20f));
            Assert.IsNotNull(turret.transform.Find("Visual"), "모델 부모(Visual)");
            Assert.AreEqual(1, turret.GetComponents<Collider>().Length);
            Assert.Greater(turret.GetComponentsInChildren<MeshRenderer>().Length, 50, "포탑 모델의 렌더러");
            Assert.AreEqual(world.Catalog.turretPrefab.GetComponentsInChildren<MeshRenderer>(true).Length, turret.GetComponentsInChildren<MeshRenderer>(true).Length);
            var ray = new Ray(turret.transform.position + turret.transform.up * 6f + turret.transform.forward * 6f, (turret.transform.position + turret.transform.up * 1.5f - (turret.transform.position + turret.transform.up * 6f + turret.transform.forward * 6f)).normalized);
            Physics.SyncTransforms();
            Assert.IsTrue(Physics.Raycast(ray, out RaycastHit hit, 20f), "조준선이 포탑 콜라이더에 닿는다");
            Assert.AreSame(turret, hit.collider.GetComponentInParent<Building>());
        }

        // ── 3차 3단계: 전선 기둥 Mk1 · Mk2 · Mk3 ────────────────────

        [Test]
        public void TheWirePolePrefabs_AreThreeTiersOfTheSameModel_WithTheTierKindAndCapacity_AndAreWiredIntoTheCatalogCostAndFootprint()
        {
            // 세 등급이 같은 WirePole 모델이라 '다른 건물과 모델 구성이 다르다' 검사(AssertModelBuilding)를 받지 않는다 - 전용 검사: 같은 메시 · Accent 재질만 다름 · 등급 1/2/3 · 연결 수 4/7/10 · 전선 고정점 Socket_Wire 약 2m
            PrefabCatalog catalog = world.Catalog;
            string shape = ModelPrefabChecks.AssertWirePolePrefabs(catalog, world.Config.wire, ModelPrefabChecks.AllBuildingPrefabs(catalog));

            BuildingService svc = world.Gm.Buildings;
            List<GameObject> poles = ModelPrefabChecks.WirePolePrefabs(catalog);
            BuildConfig build = world.Config.build;
            var lines = new List<string>();
            for (int tier = 1; tier <= 3; tier++)
            {
                BuildingKind kind = WirePole.KindOfTier(tier);
                Assert.AreSame(poles[tier - 1], svc.PrefabOf(kind), kind + ": 건설 서비스가 등급의 프리팹을 준다");
                Assert.AreSame(poles[tier - 1], catalog.GetBuildingPrefab(kind), kind + ": 카탈로그가 등급의 프리팹을 준다");
                Assert.Greater(svc.CostOf(kind).Total, 0, kind + ": 건설 비용");
                Assert.AreEqual(build.footprint.wirePole, svc.FootprintOf(kind), 1e-4f, kind + ": 점유 반경은 설정의 전선 기둥 값");
                lines.Add($"Mk{tier} 비용 {svc.CostOf(kind).Total}");
            }
            Assert.Less(svc.CostOf(BuildingKind.WirePoleMk1).Total, svc.CostOf(BuildingKind.WirePoleMk2).Total, "건설 비용 Mk1 < Mk2");
            Assert.Less(svc.CostOf(BuildingKind.WirePoleMk2).Total, svc.CostOf(BuildingKind.WirePoleMk3).Total, "건설 비용 Mk2 < Mk3");
            Metric.Log($"전선 기둥 프리팹 3종: 같은 WirePole 모델 · 같은 메시, Accent 재질만 다름 (Art_Accent / Art_Accent_Mk2 / Art_Accent_Mk3), 모델 구성 [{shape}], 등급 1/2/3 · 연결 수 4/7/10 · 전선 고정점 Socket_Wire 높이 약 2m, {string.Join(" < ", lines)}, 점유 반경 {build.footprint.wirePole}m");
        }

        [Test]
        public void ABuiltWirePole_KnowsItsTierKindAndCapacity_HasNoPowerFlow_AndCanBeAimedAtFromTheWireAimRange()
        {
            int[] capacities = { 4, 7, 10 };
            var lines = new List<string>();
            for (int tier = 1; tier <= 3; tier++)
            {
                BuildingKind kind = WirePole.KindOfTier(tier);
                Building built = world.SpawnBuilding(kind, TestWorld.Dir(30f + 50f * tier, 55f));
                var pole = built as WirePole;
                Assert.IsNotNull(pole, kind + ": WirePole 컴포넌트");
                Assert.AreEqual(tier, pole.Tier, kind + ": 등급");
                Assert.AreEqual(kind, pole.Kind);
                Assert.AreEqual(capacities[tier - 1], pole.WireCapacity, kind + ": 연결 수 (Mk1 4 / Mk2 7 / Mk3 10)");
                Assert.AreEqual(WirePole.CapacityOf(tier, world.Config.wire), pole.WireCapacity, kind + ": 연결 수는 게임 설정 값");
                Assert.AreEqual(0f, pole.Production, kind + ": 생산 0");
                Assert.AreEqual(0f, pole.Consumption, kind + ": 소비 0 (순수 중계 노드)");
                Assert.AreEqual(world.Config.build.footprint.wirePole, pole.FootprintRadius, 1e-4f, kind + ": 건물이 설정의 점유 반경을 읽는다");
                Assert.AreEqual(1, pole.GetComponents<Collider>().Length, kind + ": 조준용 콜라이더는 루트에 하나");
                Assert.AreSame(world.Planet, pole.Body, kind + ": 행성의 자식");

                // 조준: 전선 도구는 wire.aimRange(30m) 안의 건물을 겨눈다 - 폭 0.7m · 높이 2m 의 작은 기둥도 그 거리에서 콜라이더로 맞는다 (눈높이에서 기둥 한가운데를 향해)
                Vector3 up = pole.transform.up;
                float range = world.Config.wire.aimRange;
                Vector3 eye = pole.transform.position + up * world.Config.player.eyeHeight + pole.transform.forward * (range - 1f);
                Vector3 aim = pole.transform.position + up * 1.0f;
                Assert.IsTrue(Hitscan.Cast(new Ray(eye, (aim - eye).normalized), range, null, out RaycastHit hit), kind + ": 조준선이 기둥 콜라이더에 닿는다");
                Assert.AreSame(pole, hit.collider.GetComponentInParent<Building>(), kind + ": 조준한 건물");
                Assert.LessOrEqual(hit.distance, range, kind + ": 조준 거리 안");
                lines.Add($"{pole.DisplayName} 연결 {pole.WireCapacity} (맞은 거리 {hit.distance:F1}m)");
            }
            Metric.Log($"전선 기둥을 세운 모습: {string.Join(", ", lines)} - 생산 · 소비 0, 점유 반경 {world.Config.build.footprint.wirePole}m, 콜라이더 하나로 전선 조준 거리 {world.Config.wire.aimRange}m 에서 조준 가능");
        }

        [Test]
        public void TheShipExhaust_EmitsNothingAtRateZero_AndFliesAlongTheSocketForwardWhenTheRateIsRaised()
        {
            // 3차 2단계: 우주선 프리팹의 배기 파티클은 방출률 0 으로 만들어지고(우주선 코드가 추력에 맞춰 올린다), 올리면 입자가 배기 소켓의 forward(= 우주선 뒤) 쪽으로 좁은 원뿔을 그리며 나간다.
            GameObject prefab = world.Catalog.spaceshipPrefab;
            Assert.IsNotNull(prefab, "카탈로그에 우주선 프리팹");
            GameObject ship = Object.Instantiate(prefab, new Vector3(0f, 400f, 0f), Quaternion.Euler(20f, 70f, 10f));   // 임의 자세로 놓아 소켓 방향을 따라가는지 본다
            world.Track(ship);
            ParticleSystem[] systems = ship.GetComponentsInChildren<ParticleSystem>(true);
            Assert.AreEqual(2, systems.Length, "배기 파티클 2개");

            int emitted = 0;
            float worstAngle = 0f;
            foreach (ParticleSystem ps in systems)
            {
                string who = ps.transform.parent.name;
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                ParticleSystem.EmissionModule emission = ps.emission;
                emission.rateOverTime = 0f;
                ps.Simulate(0.5f, false, true);
                Assert.AreEqual(0, ps.particleCount, who + ": 방출률 0 이면 입자가 하나도 나오지 않는다");

                emission.rateOverTime = 300f;
                ps.Simulate(0.3f, false, true);   // 수명 0.35초 안이라 0.3초 동안 낸 입자가 모두 살아 있다
                int count = ps.particleCount;
                Assert.Greater(count, 20, who + ": 방출률을 올리면 입자가 나온다");
                var buffer = new ParticleSystem.Particle[count];
                int got = ps.GetParticles(buffer);
                Assert.AreEqual(count, got, who);

                Vector3 forward = ps.transform.forward;   // 배기 소켓의 forward = 배기 방향
                Assert.Greater(Vector3.Dot(forward, -ship.transform.forward), 0.999f, who + ": 배기 방향은 우주선의 뒤");
                for (int i = 0; i < got; i++)
                {
                    float angle = Vector3.Angle(buffer[i].velocity, forward);
                    worstAngle = Mathf.Max(worstAngle, angle);
                    Assert.Less(angle, 8f, who + ": 입자 " + i + " 가 소켓 forward 에서 " + angle + "도 벗어났다 (좁은 원뿔)");
                    Assert.That(buffer[i].velocity.magnitude, Is.InRange(12f, 30f), who + ": 입자 " + i + " 의 속도 (시작 속도 약 22)");
                }
                emitted += got;
            }
            Metric.Log($"배기 불꽃: 방출률 0 이면 입자 0개, 300/초로 올리면 0.3초에 {emitted}개(두 배기구)가 나와 모두 소켓 forward(우주선 뒤)에서 최대 {worstAngle:F1}도 안에서 날아간다 (임의 자세 20/70/10도)");
        }
    }
}
