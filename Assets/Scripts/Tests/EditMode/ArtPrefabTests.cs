using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProjectMeteor.EditorTools;
using UnityEditor;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 에셋 연결 2단계: 게임 프리팹의 임시 도형 시각부가 아트 모델로 바뀌었는지 (회전 0 인 부모 > 가져온 모델, 모델 루트 회전 유지, 메시 콜라이더 없음,
    /// 기본 도형 없음, 공유 재질만, 전선 고정점 = Socket_Wire, 운석/파편 변형 3종).
    /// </summary>
    public sealed class ArtPrefabTests
    {
        PrefabCatalog catalog;

        [SetUp]
        public void SetUp()
        {
            catalog = AssetDatabase.LoadAssetAtPath<PrefabCatalog>(PrototypeBuilder.CatalogPath);
            Assert.IsNotNull(catalog, "PrefabCatalog 에셋");
        }

        /// <summary>프리팹 이름 -> (프리팹, 그 프리팹의 'Visual' 아래에 놓인 모델 이름)</summary>
        IEnumerable<(string name, GameObject prefab, string model)> Replaced()
        {
            for (int level = 1; level <= 5; level++) yield return ("Extractor_L" + level, catalog.GetExtractorPrefab(level), "Extractor_Lv" + level);
            yield return ("Turret", catalog.turretPrefab, "Turret");
            yield return ("MissileLauncher", catalog.missileLauncherPrefab, "MissileLauncher");
            yield return ("Laser", catalog.laserPrefab, "Laser");
            yield return ("ShieldGenerator", catalog.shieldGeneratorPrefab, "ShieldGenerator");
            yield return ("Radar", catalog.radarPrefab, "Radar");
            yield return ("Pylon", catalog.pylonPrefab, "PowerTower");
            yield return ("LaunchPad", catalog.launchPadPrefab, "LaunchPad");
            yield return ("Transmitter", catalog.transmitterPrefab, "InterplanetaryTransmitter");
            yield return ("Receiver", catalog.receiverPrefab, "InterplanetaryReceiver");
            yield return ("Missile", catalog.missilePrefab, "Missile");
        }

        static string SourceModelPath(GameObject instance)
        {
            GameObject source = PrefabUtility.GetCorrespondingObjectFromSource(instance);
            return source != null ? AssetDatabase.GetAssetPath(source) : "";
        }

        [Test]
        public void EveryReplacedPrefab_IsAZeroRotationVisualParentOverTheImportedModel_WhoseRootRotationIsKept()
        {
            int count = 0;
            foreach ((string name, GameObject prefab, string model) in Replaced())
            {
                Assert.IsNotNull(prefab, name);
                Transform visual = prefab.transform.Find("Visual");
                Assert.IsNotNull(visual, name + ": 'Visual' 부모");
                Assert.AreEqual(Quaternion.identity, visual.localRotation, name + ": 부모 회전 0");
                Assert.AreEqual(Vector3.one, visual.localScale, name);
                Assert.AreEqual(1, visual.childCount, name + ": 부모 아래 모델 하나");
                Transform instance = visual.GetChild(0);
                Assert.AreEqual(ArtModels.PathOf(model), SourceModelPath(instance.gameObject), name + ": 가져온 FBX 모델의 프리팹 인스턴스(모델 파일을 교체하면 따라간다)");
                Transform modelRoot = ArtModelInspector.FindNode(instance, model + "_Root");
                Assert.IsNotNull(modelRoot, name);
                Assert.AreEqual(0f, Quaternion.Angle(modelRoot.localRotation, Quaternion.Euler(-90f, 0f, 0f)), 0.1f, name + ": 모델 루트 회전(X -90°)을 초기화하지 않았다");
                count++;
            }
            Metric.Log("프리팹 시각부: " + count + "개가 '회전 0 인 Visual 부모 > FBX 프리팹 인스턴스' 구조이고 모델 루트 회전 X -90° 를 그대로 둔다");
        }

        [Test]
        public void TheReplacedPrefabs_HaveNoPrimitiveShapeLeft_AndOnlyTheSharedArtMaterials()
        {
            int renderers = 0;
            var all = Replaced().Select(r => r.prefab).Append(catalog.playerPrefab).Append(catalog.debrisPrefab).Concat(catalog.meteorPrefabs);
            foreach (GameObject prefab in all)
            {
                foreach (MeshFilter mf in prefab.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.name == BuildPreview.IgnoredPartName) continue; // 보호막 돔은 기존 처리 유지
                    string meshName = mf.sharedMesh != null ? mf.sharedMesh.name : "";
                    Assert.IsFalse(meshName == "Sphere" || meshName == "Cube" || meshName == "Cylinder", prefab.name + "/" + mf.name + ": 임시 기본 도형이 남아 있다 (" + meshName + ")");
                }
                foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>(true))
                {
                    if (r is LineRenderer || r is TrailRenderer) continue;
                    if (r.name == BuildPreview.IgnoredPartName) continue;
                    renderers++;
                    Assert.Greater(r.sharedMaterials.Length, 0, prefab.name + "/" + r.name);
                    foreach (Material m in r.sharedMaterials)
                    {
                        Assert.IsNotNull(m, prefab.name + "/" + r.name + ": 재질 누락(분홍색)");
                        Assert.IsTrue(AssetDatabase.GetAssetPath(m).StartsWith(ArtModels.MaterialDir), prefab.name + "/" + r.name + ": 공유 재질이 아니다 (" + AssetDatabase.GetAssetPath(m) + ")");
                    }
                }
            }
            // 로켓(곧 우주선으로 교체 예정)은 기존 임시 모양 유지: 기본 도형이 그대로 있어야 한다
            Assert.IsTrue(catalog.rocketPrefab.GetComponentsInChildren<MeshFilter>().Any(mf => mf.sharedMesh != null && mf.sharedMesh.name == "Cylinder"), "로켓 본체는 기존 임시 모양 유지");
            Assert.IsEmpty(catalog.rocketPrefab.GetComponentsInChildren<Collider>(), "로켓에는 콜라이더가 없다");
            Metric.Log("프리팹 렌더러: 교체한 프리팹의 렌더러 " + renderers + "개에 기본 도형 0개, 모두 Assets/Art/Materials 의 공유 재질 (로켓은 임시 모양 그대로)");
        }

        [Test]
        public void TheRootColliders_AreBasicShapesFittingTheModel_NeverMeshColliders_AndOnlyTheGroundPart()
        {
            var lines = new List<string>();
            foreach ((string name, GameObject prefab, string model) in Replaced().Where(r => r.name != "Missile"))
            {
                Assert.IsEmpty(prefab.GetComponentsInChildren<MeshCollider>(true), name + ": 메시 콜라이더 없음");
                Collider[] cols = prefab.GetComponents<Collider>();
                Assert.AreEqual(1, cols.Length, name + ": 조준용 콜라이더는 루트에 하나");
                Assert.IsTrue(cols[0] is BoxCollider || cols[0] is CapsuleCollider, name + ": 박스/캡슐");
                Assert.AreEqual(1, prefab.GetComponentsInChildren<Collider>(true).Length, name + ": 모델 아래에는 콜라이더가 없다");

                ArtModelInspector.Info info = ArtModelInspector.Inspect(model);
                Bounds mb = info.Bounds;
                Bounds cb = cols[0] is BoxCollider box ? new Bounds(box.center, box.size) : new Bounds(((CapsuleCollider)cols[0]).center, new Vector3(((CapsuleCollider)cols[0]).radius * 2f, ((CapsuleCollider)cols[0]).height, ((CapsuleCollider)cols[0]).radius * 2f));
                Assert.AreEqual(0f, cb.min.y, 0.01f, name + ": 콜라이더는 지면(y=0)에서 시작한다 (지하 드릴 부분을 감싸지 않는다)");
                Assert.AreEqual(mb.max.y, cb.max.y, 0.01f, name + ": 콜라이더 높이 = 모델의 지상 높이");
                Assert.LessOrEqual(cb.size.x, mb.size.x + 0.01f, name + ": 콜라이더 가로가 모델 가로를 넘지 않는다");
                Assert.LessOrEqual(cb.size.z, mb.size.z + 0.01f, name + ": 콜라이더 앞뒤가 모델 앞뒤를 넘지 않는다");
                Assert.GreaterOrEqual(Mathf.Min(cb.size.x, cb.size.z), Mathf.Min(mb.size.x, mb.size.z) * 0.9f, name + ": 콜라이더가 모델 바닥 크기에 맞는다");
                lines.Add(name + " " + cols[0].GetType().Name.Replace("Collider", "") + " " + cb.size.x.ToString("F1") + "x" + cb.size.y.ToString("F1") + "x" + cb.size.z.ToString("F1") + " (모델 " + mb.size.x.ToString("F1") + "x" + mb.size.y.ToString("F1") + "x" + mb.size.z.ToString("F1") + ")");
            }
            Assert.IsEmpty(catalog.missilePrefab.GetComponentsInChildren<Collider>(true), "미사일에는 콜라이더가 없다 (판정은 선분-구)");
            Metric.Log("콜라이더: " + string.Join(" / ", lines));
        }

        [Test]
        public void TheExtractorColliders_CoverOnlyTheGroundPart_WhileTheDrillGoesBelowTheGround()
        {
            float[] aboveGround = { 10f, 14f, 19f, 26f, 35f };
            float[] depth = { 4f, 7f, 11f, 16f, 22f };
            for (int level = 1; level <= 5; level++)
            {
                ArtModelInspector.Info info = ArtModelInspector.Inspect("Extractor_Lv" + level);
                Assert.AreEqual(aboveGround[level - 1], info.Bounds.max.y, 0.01f, "Lv" + level + " 지상 높이");
                Assert.AreEqual(-depth[level - 1], info.Bounds.min.y, 0.01f, "Lv" + level + " 지하 드릴 깊이 (루트는 지면, 최저점이 아니다)");
                var box = catalog.GetExtractorPrefab(level).GetComponent<BoxCollider>();
                Assert.AreEqual(0f, box.center.y - box.size.y * 0.5f, 0.01f, "Lv" + level + " 콜라이더 바닥 = 지면");
                Assert.AreEqual(aboveGround[level - 1], box.center.y + box.size.y * 0.5f, 0.01f, "Lv" + level + " 콜라이더 꼭대기");
            }
            Metric.Log("추출기 Lv1~5: 지상 높이 10/14/19/26/35m 까지만 콜라이더, 지하 드릴 4/7/11/16/22m 는 지면 아래 (루트 = 지면)");
        }

        [Test]
        public void TheWireAnchors_AreTheWireSocketsOfTheWirePoles_AndOfThePowerTower()
        {
            int poles = 0;
            foreach ((string name, GameObject prefab, string model) in Replaced().Where(r => r.name != "Missile"))
            {
                var building = prefab.GetComponent<Building>();
                Assert.IsNotNull(building, name);
                Transform anchor = AnchorOf(building);
                Assert.IsNotNull(anchor, name + ": wireAnchor");
                Assert.AreEqual("Socket_Wire", anchor.name, name + ": 전선은 Socket_Wire 사이에 연결");
                if (name == "Pylon")
                {
                    Assert.IsTrue(anchor.IsChildOf(prefab.transform.Find("Visual")), "송전탑은 자기 모델의 꼭대기 소켓이다");
                    Assert.AreEqual(12f, prefab.transform.InverseTransformPoint(anchor.position).y, 0.01f, "송전탑 Socket_Wire 높이 12m");
                }
                else
                {
                    Transform holder = prefab.transform.Find("WirePole");
                    Assert.IsNotNull(holder, name + ": 건물 옆 전선 기둥");
                    Assert.IsTrue(anchor.IsChildOf(holder), name + ": 전선 고정점은 기둥의 소켓");
                    Bounds b = ArtModelInspector.Inspect(model).Bounds;
                    Vector3 local = prefab.transform.InverseTransformPoint(anchor.position);
                    Assert.AreEqual(b.max.x + ArtPrefabs.PoleGap, local.x, 0.01f, name + ": 기둥은 모델 오른쪽 가장자리 + 간격");
                    Assert.AreEqual(2f, local.y, 0.01f, name + ": 전선 기둥 높이 2m");
                    Assert.AreEqual(ArtModels.PathOf("WirePole"), SourceModelPath(holder.GetChild(0).gameObject), name + ": 기둥은 WirePole 모델");
                    poles++;
                }
            }
            Metric.Log("전선 고정점: 건물 프리팹 " + poles + "개는 건물 옆 WirePole 의 Socket_Wire(높이 2m), 송전탑은 PowerTower 꼭대기 Socket_Wire(12m)");
        }

        static Transform AnchorOf(Building building)
        {
            var so = new SerializedObject(building);
            return (Transform)so.FindProperty("wireAnchor").objectReferenceValue;
        }

        [Test]
        public void EveryBuildingKind_HasItsOwnPrefabAsset_FourteenInAll()
        {
            var assets = Replaced().Where(r => r.name != "Missile").Select(r => r.prefab).ToList();
            Assert.AreEqual(14, assets.Count, "추출기 5 + 포탑 · 미사일 발사대 · 레이저 · 보호막 · 레이더 · 송전탑 · 발사대 · 송신기 · 수신기");
            Assert.AreEqual(assets.Count, assets.Distinct().Count(), "건물마다 프리팹 분리");
            Assert.AreEqual(assets.Count, assets.Select(AssetDatabase.GetAssetPath).Distinct().Count());
        }

        [Test]
        public void TheMeteorPrefabs_HoldThreeModelVariants_ScaledSoTheConfigDiameterIsTheModelDiameter()
        {
            string[] sizes = { "Small", "Medium", "Large" };
            float[] diameters = { 2f, 5f, 10f };
            for (int i = 0; i < 3; i++)
            {
                GameObject prefab = catalog.meteorPrefabs[i];
                Assert.IsNotNull(prefab.GetComponent<Meteor>(), sizes[i]);
                var sphere = prefab.GetComponent<SphereCollider>();
                Assert.AreEqual(0.5f, sphere.radius, "루트 스케일(= 운석 지름)이 곱해져 실제 반지름이 된다");
                var variants = prefab.GetComponent<VisualVariants>();
                Assert.IsNotNull(variants, sizes[i]);
                Assert.AreEqual(3, variants.VariantCount, sizes[i] + ": 변형 3종");
                Transform pivot = prefab.transform.Find("Visual");
                Assert.AreEqual(1f / diameters[i], pivot.localScale.x, 1e-6f, sizes[i] + ": 시각부 스케일 = 1 / 모델 지름 (루트 스케일 = 설정 지름)");
                Assert.AreEqual(3, pivot.childCount);
                for (int v = 0; v < 3; v++)
                {
                    Assert.AreEqual(ArtModels.PathOf("Meteor_" + sizes[i] + "_0" + (v + 1)), SourceModelPath(pivot.GetChild(v).gameObject), sizes[i] + " 변형 " + (v + 1));
                }
            }
            var debris = catalog.debrisPrefab;
            Assert.IsNotNull(debris.GetComponent<Debris>());
            Assert.AreEqual(3, debris.GetComponent<VisualVariants>().VariantCount, "파편 변형 3종");
            for (int v = 0; v < 3; v++) Assert.AreEqual(ArtModels.PathOf("Fragment_0" + (v + 1)), SourceModelPath(debris.transform.Find("Visual").GetChild(v).gameObject));
            Metric.Log("운석/파편 프리팹: 소/중/대 각 3종 + 파편 3종이 변형으로 들어 있고(생성 때 무작위로 하나), 시각부 스케일 1/2 · 1/5 · 1/10 (모델 지름 2/5/10m), 구 콜라이더 반지름 0.5");
        }

        [Test]
        public void ThePlayerPrefab_HasTheHumanoidModelAndThePistol_WithTheMuzzleSocket()
        {
            GameObject player = catalog.playerPrefab;
            Transform model = player.transform.Find("Model");
            Assert.IsNotNull(model, "Model(회전 0 부모)");
            Assert.AreEqual(Quaternion.identity, model.localRotation);
            Transform body = model.Cast<Transform>().FirstOrDefault(t => SourceModelPath(t.gameObject) == ArtModels.PathOf("Player"));
            Transform pistol = model.Cast<Transform>().FirstOrDefault(t => SourceModelPath(t.gameObject) == ArtModels.PathOf("Pistol"));
            Assert.IsNotNull(body, "Player 모델");
            Assert.IsNotNull(pistol, "Pistol 모델");
            var animator = body.GetComponent<Animator>();
            Assert.IsNotNull(animator, "Humanoid 모델에는 Animator 가 따라온다");
            Assert.IsTrue(animator.avatar != null && animator.avatar.isValid && animator.avatar.isHuman, "Avatar isValid / isHuman");
            Assert.IsNotNull(player.GetComponent<CapsuleCollider>(), "플레이어 캡슐 콜라이더");
            var weapon = player.GetComponent<PistolWeapon>();
            var muzzle = (Transform)new SerializedObject(weapon).FindProperty("muzzle").objectReferenceValue;
            Assert.AreEqual("Socket_Muzzle", muzzle.name, "발사 위치 = 권총 Socket_Muzzle");
            Assert.IsTrue(muzzle.IsChildOf(pistol));
            Assert.AreSame(model.gameObject, new SerializedObject(player.GetComponent<PlayerCameraRig>()).FindProperty("bodyModel").objectReferenceValue);
        }

        [Test]
        public void TheMissilePrefab_HasATrailAtTheExhaustSocket()
        {
            GameObject missile = catalog.missilePrefab;
            Transform trail = missile.transform.Find("Trail");
            Assert.IsNotNull(trail, "꼬리 불꽃 궤적");
            Assert.IsNotNull(trail.GetComponent<TrailRenderer>());
            Transform exhaust = ArtModelInspector.FindNode(missile.transform, "Socket_Exhaust");
            Assert.AreEqual(0f, Vector3.Distance(trail.position, exhaust.position), 0.01f, "궤적은 배기 소켓에서 나온다");
            Assert.Less(trail.localPosition.z, -0.5f, "미사일 뒤쪽 (모델 앞 = +Z)");
        }

        [Test]
        public void TheModelBasedPrefabs_StayWithinASaneSize_RendererAndTriangleCounts()
        {
            var lines = new List<string>();
            foreach ((string name, GameObject prefab, string model) in Replaced())
            {
                int renderers = prefab.GetComponentsInChildren<Renderer>(true).Count(r => !(r is LineRenderer) && !(r is TrailRenderer) && r.name != BuildPreview.IgnoredPartName);
                int tris = 0;
                foreach (MeshFilter mf in prefab.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.name == BuildPreview.IgnoredPartName || mf.sharedMesh == null) continue;
                    for (int s = 0; s < mf.sharedMesh.subMeshCount; s++) tris += (int)(mf.sharedMesh.GetSubMesh(s).indexCount / 3);
                }
                lines.Add(name + " " + renderers + "개/" + tris + "삼각형");
            }
            Metric.Log("프리팹 렌더러/삼각형(전선 기둥 포함): " + string.Join(", ", lines));
        }
    }
}
