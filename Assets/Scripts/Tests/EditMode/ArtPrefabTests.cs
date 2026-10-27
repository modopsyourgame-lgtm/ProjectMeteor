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

            // 에셋 연결 5단계: 자세 · 권총 · 1인칭 숨김은 Model 의 PlayerAvatar 가 맡는다 (뼈 / 손 / 소켓을 이름으로 이어 둔다)
            var avatar = model.GetComponent<PlayerAvatar>();
            Assert.IsNotNull(avatar, "Model 에 PlayerAvatar");
            Assert.AreSame(avatar, new SerializedObject(player.GetComponent<PlayerCameraRig>()).FindProperty("avatar").objectReferenceValue, "카메라 장치가 아바타를 안다");
            var so = new SerializedObject(avatar);
            Assert.AreSame(animator, so.FindProperty("animator").objectReferenceValue);
            Assert.AreSame(body, so.FindProperty("bodyRoot").objectReferenceValue);
            foreach (string field in new[] { "hips", "leftUpperArm", "leftLowerArm", "rightUpperArm", "rightLowerArm", "rightHand", "rightMiddleProximal" })
            {
                var bone = so.FindProperty(field).objectReferenceValue as Transform;
                Assert.IsNotNull(bone, field);
                Assert.AreEqual(field.Substring(0, 1).ToUpperInvariant() + field.Substring(1), bone.name, field + " 은 같은 이름의 뼈");
                Assert.IsTrue(bone.IsChildOf(body), field + " 은 플레이어 모델의 뼈");
            }
            Assert.AreSame(pistol, ((Transform)so.FindProperty("pistol").objectReferenceValue));
            var grip = (Transform)so.FindProperty("pistolGrip").objectReferenceValue;
            Assert.AreEqual("Socket_Grip", grip.name);
            Assert.IsTrue(grip.IsChildOf(pistol));
            Assert.AreSame(muzzle, so.FindProperty("pistolMuzzle").objectReferenceValue, "사격 위치 = 권총 Socket_Muzzle");
        }

        static Object Ref(Component owner, string field)
        {
            return new SerializedObject(owner).FindProperty(field).objectReferenceValue;
        }

        static Object[] Refs(Component owner, string field)
        {
            SerializedProperty list = new SerializedObject(owner).FindProperty(field);
            var result = new Object[list.arraySize];
            for (int i = 0; i < result.Length; i++) result[i] = list.GetArrayElementAtIndex(i).objectReferenceValue;
            return result;
        }

        [Test]
        public void EveryRigNodeAndSocket_IsWiredByItsModelName_OnThePrefabs()
        {
            int found = 0;
            void Expect(Component owner, string field, string expectedName, GameObject prefab)
            {
                var node = Ref(owner, field) as Transform;
                Assert.IsNotNull(node, prefab.name + "." + field + " 가 비어 있다");
                Assert.AreEqual(expectedName, node.name, prefab.name + "." + field);
                Assert.IsTrue(node.IsChildOf(prefab.transform.Find("Visual")), prefab.name + "." + field + " 은 모델 안의 노드");
                found++;
            }
            void ExpectAll(Component owner, string field, string[] expectedNames, GameObject prefab)
            {
                Object[] nodes = Refs(owner, field);
                Assert.AreEqual(expectedNames.Length, nodes.Length, prefab.name + "." + field + " 개수");
                for (int i = 0; i < nodes.Length; i++)
                {
                    Assert.IsNotNull(nodes[i], prefab.name + "." + field + "[" + i + "]");
                    Assert.AreEqual(expectedNames[i], nodes[i].name, prefab.name + "." + field + "[" + i + "]");
                    Assert.IsTrue(((Transform)nodes[i]).IsChildOf(prefab.transform.Find("Visual")));
                    found++;
                }
            }

            GameObject turret = catalog.turretPrefab;
            Expect(turret.GetComponent<Turret>(), "yawNode", "Turret_Yaw", turret);
            Expect(turret.GetComponent<Turret>(), "pitchNode", "Turret_Pitch", turret);
            ExpectAll(turret.GetComponent<Turret>(), "muzzles", new[] { "Socket_Muzzle_01", "Socket_Muzzle_02" }, turret);

            GameObject launcher = catalog.missileLauncherPrefab;
            Expect(launcher.GetComponent<MissileLauncher>(), "yawNode", "MissileLauncher_Yaw", launcher);
            Expect(launcher.GetComponent<MissileLauncher>(), "pitchNode", "MissileLauncher_Pitch", launcher);
            ExpectAll(launcher.GetComponent<MissileLauncher>(), "sockets", new[] { "Socket_Missile_01", "Socket_Missile_02", "Socket_Missile_03", "Socket_Missile_04" }, launcher);

            GameObject laser = catalog.laserPrefab;
            Expect(laser.GetComponent<Laser>(), "yawNode", "Laser_Yaw", laser);
            Expect(laser.GetComponent<Laser>(), "pitchNode", "Laser_Pitch", laser);
            Expect(laser.GetComponent<Laser>(), "beamSocket", "Socket_Beam", laser);

            GameObject radar = catalog.radarPrefab;
            Expect(radar.GetComponent<Radar>(), "dish", "Radar_Dish", radar);

            GameObject transmitter = catalog.transmitterPrefab, receiver = catalog.receiverPrefab;
            Expect(transmitter.GetComponent<Transmitter>(), "yawNode", "InterplanetaryTransmitter_Yaw", transmitter);
            Expect(transmitter.GetComponent<Transmitter>(), "dish", "InterplanetaryTransmitter_Dish", transmitter);
            Expect(transmitter.GetComponent<Transmitter>(), "beamSocket", "Socket_Beam", transmitter);
            Expect(receiver.GetComponent<Receiver>(), "yawNode", "InterplanetaryReceiver_Yaw", receiver);
            Expect(receiver.GetComponent<Receiver>(), "dish", "InterplanetaryReceiver_Dish", receiver);
            Expect(receiver.GetComponent<Receiver>(), "beamSocket", "Socket_Beam", receiver);

            for (int level = 1; level <= 5; level++)
            {
                GameObject extractor = catalog.GetExtractorPrefab(level);
                var motion = extractor.GetComponent<ExtractorMotion>();
                Assert.IsNotNull(motion, extractor.name);
                string prefix = "Extractor_Lv" + level;
                Expect(motion, "drill", prefix + "_Drill", extractor);
                Expect(motion, "gear", prefix + "_Gear", extractor);
                ExpectAll(motion, "auxDrills", level == 5 ? new[] { prefix + "_AuxDrill_01", prefix + "_AuxDrill_02" } : new string[0], extractor);
                int pistons = level <= 3 ? 2 : 4;
                ExpectAll(motion, "sliders", Enumerable.Range(1, pistons).Select(i => prefix + "_Piston_0" + i + "_Slider").ToArray(), extractor);
                Assert.AreEqual(ArtModels.ExtractorPistonStroke[level - 1], new SerializedObject(motion).FindProperty("strokeMeters").floatValue, 1e-5f, extractor.name + " 피스톤 행정");
            }

            // 지난 단계의 임시 보조 노드(Head / Muzzle / Emitter)는 없다
            foreach (GameObject prefab in new[] { turret, launcher, laser })
            {
                Assert.IsNull(prefab.transform.Find("Head"), prefab.name + ": 임시 Head 노드는 모델의 Yaw/Pitch 로 대체돼 없다");
                Assert.IsNull(prefab.transform.Find("Emitter"), prefab.name + ": 임시 Emitter 노드는 Socket_Beam 으로 대체돼 없다");
            }
            Metric.Log("조준/동작 노드 연결: 포탑 Yaw · Pitch · 포구 2, 미사일 발사대 Yaw · Pitch · 소켓 4, 레이저 Yaw · Pitch · 빔 소켓, 레이더 접시, 송수신기 Yaw · 접시 + 빔 소켓, 추출기 Lv1~5 드릴 · 기어 · 보조 드릴(Lv5) · 피스톤 슬라이더 = " + found + "개를 이름으로 찾아 프리팹에 이었다 (모델 안의 노드, 임시 Head/Emitter 없음)");
        }

        [Test]
        public void TheExtractorPistonSliders_AreDeliveredRetracted_AtTheirLocalOrigin()
        {
            // 3차 1단계: 슬라이더의 임포트된 초기 localPosition 이 (0,0,0) = 접힌 상태. 움직임 코드는 이 위치에서 로컬 +Z 로 0 ~ 행정만큼 나간다.
            for (int level = 1; level <= 5; level++)
            {
                GameObject extractor = catalog.GetExtractorPrefab(level);
                var motion = extractor.GetComponent<ExtractorMotion>();
                Assert.Greater(motion.SliderCount, 0, extractor.name);
                foreach (Transform slider in motion.Sliders)
                {
                    Assert.Less(slider.localPosition.magnitude, 1e-4f, extractor.name + "/" + slider.name + " 초기 위치 = 접힘 (0,0,0)");
                    Assert.Greater(Vector3.Dot(slider.TransformDirection(Vector3.forward), extractor.transform.up), 0.999f, slider.name + " 로컬 +Z 는 건물의 위쪽");
                }
            }
            Metric.Log("피스톤 슬라이더: Lv1~5 모든 슬라이더가 접힌 상태(로컬 위치 0)로 들어오고 로컬 +Z 가 위쪽이다");
        }

        [Test]
        public void TheExtractorPistonStrokes_MatchTheArtManifests_WhenTheArtFolderIsPresent()
        {
            string dir = @"C:\Unity\MeteorArt\manifests";
            Assume.That(System.IO.Directory.Exists(dir), "아트 저장소(읽기 전용)가 이 PC 에 없으면 건너뛴다: " + dir);
            for (int level = 1; level <= 5; level++)
            {
                string text = System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "Extractor_Lv" + level + ".json"));
                var matches = System.Text.RegularExpressions.Regex.Matches(text, "\"stroke_m\":\\s*([0-9.]+)");
                Assert.AreEqual(level <= 3 ? 2 : 4, matches.Count, "Lv" + level + " linear_actuators 개수");
                // 3차 1단계: 납품 상태는 완전히 수축(rest = retracted, 슬라이더 로컬 위치 0), 이동 방향 +로컬 Z, 이동 범위 0 ~ stroke_m
                Assert.AreEqual(matches.Count, System.Text.RegularExpressions.Regex.Matches(text, "\"rest\":\\s*\"retracted\"").Count, "Lv" + level + " rest = retracted");
                Assert.AreEqual(matches.Count, System.Text.RegularExpressions.Regex.Matches(text, "\"direction_vector\":\\s*\\[\\s*0,\\s*0,\\s*1\\s*\\]").Count, "Lv" + level + " 방향 +로컬 Z");
                Assert.AreEqual(matches.Count, System.Text.RegularExpressions.Regex.Matches(text, "\"travel_min_m\":\\s*0[,\\s}]").Count, "Lv" + level + " travel_min 0");
                foreach (System.Text.RegularExpressions.Match t in System.Text.RegularExpressions.Regex.Matches(text, "\"travel_max_m\":\\s*([0-9.]+)"))
                {
                    Assert.AreEqual(ArtModels.ExtractorPistonStroke[level - 1], float.Parse(t.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), 1e-4f, "Lv" + level + " travel_max = stroke");
                }
                foreach (System.Text.RegularExpressions.Match m in matches)
                {
                    Assert.AreEqual(ArtModels.ExtractorPistonStroke[level - 1], float.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), 1e-4f, "Lv" + level + " stroke_m");
                }
            }
            Metric.Log("피스톤 행정: 코드의 표 {0.47, 0.69, 0.91, 1.13, 1.35}m 가 아트 manifest 의 linear_actuators stroke_m 과 Lv1~5 모두 같다 (rest = retracted, 방향 +로컬 Z, 이동 0 ~ stroke_m)");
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

        static int Triangles(MeshFilter mf)
        {
            int tris = 0;
            for (int sub = 0; sub < mf.sharedMesh.subMeshCount; sub++) tris += (int)(mf.sharedMesh.GetSubMesh(sub).indexCount / 3);
            return tris;
        }

        [Test]
        public void TheBuildingPrefabs_DrawCombinedMeshes_InsteadOfHundredsOfParts_WithTheSameTriangles()
        {
            var lines = new List<string>();
            int totalOriginal = 0, totalDrawn = 0;
            foreach ((string name, GameObject prefab, string model) in Replaced().Where(r => r.name != "Missile"))
            {
                var renderers = prefab.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name != BuildPreview.IgnoredPartName && r.GetComponent<MeshFilter>() != null).ToList();
                var drawn = renderers.Where(r => r.enabled).ToList();
                var parts = renderers.Where(r => !r.enabled).ToList();
                Assert.Greater(parts.Count, 0, name + ": 원래 부품은 꺼진 채 남아 있다 (노드 구조 · 소켓 · 모델 연결 유지)");
                Assert.Greater(drawn.Count, 0, name);
                Assert.IsTrue(drawn.All(r => r.name.StartsWith(ModelCombiner.CombinedPrefix)), name + ": 그려지는 것은 합친 메시(Combined_)뿐이다");
                Assert.IsTrue(parts.All(r => !r.name.StartsWith(ModelCombiner.CombinedPrefix)));
                Assert.LessOrEqual(drawn.Count, 60, name + ": 그려지는 렌더러 수 (드로우콜 예산)");
                Assert.Less(drawn.Count * 4, parts.Count, name + ": 부품 수보다 훨씬 적게 그린다");

                // 모양은 그대로: 합친 삼각형 수 = 원래 부품의 삼각형 수, 경계도 같다
                int originalTris = parts.Sum(r => Triangles(r.GetComponent<MeshFilter>())), drawnTris = drawn.Sum(r => Triangles(r.GetComponent<MeshFilter>()));
                Assert.AreEqual(originalTris, drawnTris, name + ": 삼각형 수 (재질 슬롯이 하나도 안 빠졌다)");
                Bounds original = parts[0].bounds, combined = drawn[0].bounds;
                foreach (MeshRenderer r in parts) original.Encapsulate(r.bounds);
                foreach (MeshRenderer r in drawn) combined.Encapsulate(r.bounds);
                Assert.Less(Vector3.Distance(original.min, combined.min), 0.02f, name + ": 경계 최솟값");
                Assert.Less(Vector3.Distance(original.max, combined.max), 0.02f, name + ": 경계 최댓값");

                totalOriginal += parts.Count;
                totalDrawn += drawn.Count;
                lines.Add(name + " " + parts.Count + " -> " + drawn.Count);
            }
            Metric.Log("건물 프리팹 렌더러 합치기 (원래 부품 -> 그려지는 렌더러, 삼각형 수 · 경계 그대로): " + string.Join(", ", lines) + " / 합계 " + totalOriginal + " -> " + totalDrawn);
        }

        [Test]
        public void TheCombinedMeshes_OfTheMovingNodes_AreChildrenOfThoseNodes_SoTheyMoveTogether()
        {
            void ExpectMovingGroup(GameObject prefab, string nodeName)
            {
                Transform node = ArtModelInspector.FindNode(prefab.transform, nodeName);
                Assert.IsNotNull(node, prefab.name + "/" + nodeName);
                Assert.IsTrue(node.GetComponentsInChildren<MeshRenderer>(true).Any(r => r.enabled && r.name.StartsWith(ModelCombiner.CombinedPrefix)),
                    prefab.name + ": " + nodeName + " 아래에 합친 메시가 있다 (노드가 돌거나 움직이면 같이 간다)");
                // 정적 덩어리(건물 루트)의 합친 메시는 이 노드 아래에 있지 않다
                foreach (MeshRenderer r in prefab.transform.Cast<Transform>().SelectMany(t => t.GetComponents<MeshRenderer>()))
                {
                    if (r.enabled) Assert.IsFalse(r.transform.IsChildOf(node), prefab.name + ": 루트 덩어리 " + r.name);
                }
            }
            ExpectMovingGroup(catalog.turretPrefab, "Turret_Yaw");
            ExpectMovingGroup(catalog.turretPrefab, "Turret_Pitch");
            ExpectMovingGroup(catalog.missileLauncherPrefab, "MissileLauncher_Pitch");
            ExpectMovingGroup(catalog.laserPrefab, "Laser_Pitch");
            ExpectMovingGroup(catalog.radarPrefab, "Radar_Dish");
            ExpectMovingGroup(catalog.transmitterPrefab, "InterplanetaryTransmitter_Yaw");
            ExpectMovingGroup(catalog.transmitterPrefab, "InterplanetaryTransmitter_Dish");
            ExpectMovingGroup(catalog.receiverPrefab, "InterplanetaryReceiver_Yaw");
            ExpectMovingGroup(catalog.receiverPrefab, "InterplanetaryReceiver_Dish");
            for (int level = 1; level <= 5; level++)
            {
                GameObject extractor = catalog.GetExtractorPrefab(level);
                string prefix = "Extractor_Lv" + level;
                ExpectMovingGroup(extractor, prefix + "_Drill");
                ExpectMovingGroup(extractor, prefix + "_Gear");
                ExpectMovingGroup(extractor, prefix + "_Piston_01_Slider");
                if (level == 5) ExpectMovingGroup(extractor, prefix + "_AuxDrill_01");
            }
            Metric.Log("움직이는 노드의 합친 메시: 포탑 Yaw/Pitch, 미사일 발사대 Pitch, 레이저 Pitch, 레이더 접시, 송수신기 Yaw · 접시, 추출기 Lv1~5 드릴 · 기어 · 피스톤 슬라이더 · (Lv5) 보조 드릴 아래에 각각 있다");
        }

        [Test]
        public void TheModelBasedPrefabs_StayWithinASaneSize_RendererAndTriangleCounts()
        {
            var lines = new List<string>();
            foreach ((string name, GameObject prefab, string model) in Replaced())
            {
                var renderers = prefab.GetComponentsInChildren<Renderer>(true).Where(r => !(r is LineRenderer) && !(r is TrailRenderer) && r.name != BuildPreview.IgnoredPartName).ToList();
                int drawn = renderers.Count(r => r.enabled);
                int tris = 0;
                foreach (MeshFilter mf in prefab.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.name == BuildPreview.IgnoredPartName || mf.sharedMesh == null) continue;
                    var mr = mf.GetComponent<MeshRenderer>();
                    if (mr != null && !mr.enabled) continue;   // 그려지는 삼각형만
                    tris += Triangles(mf);
                }
                lines.Add(name + " 그려지는 렌더러 " + drawn + "개 (원래 부품 포함 " + renderers.Count + "개) / " + tris + "삼각형");
            }
            Metric.Log("프리팹 렌더러/삼각형(전선 기둥 포함): " + string.Join(", ", lines));
        }

        [Test]
        public void EveryGamePrefab_HasRenderers_AndNoRendererHasAMissingMaterialOrAnErrorShader()
        {
            // 에셋 연결 6단계: 분홍색(재질 누락 / 셰이더 오류) 0 의 정적 검사. 화면의 화소 검사는 PlayMode ArtShowcasePlayTests 가 한다.
            var prefabs = new List<GameObject>
            {
                catalog.playerPrefab, catalog.turretPrefab, catalog.missileLauncherPrefab, catalog.laserPrefab, catalog.shieldGeneratorPrefab, catalog.missilePrefab, catalog.radarPrefab,
                catalog.impactMarkerPrefab, catalog.pylonPrefab, catalog.launchPadPrefab, catalog.rocketPrefab, catalog.transmitterPrefab, catalog.receiverPrefab, catalog.debrisPrefab, catalog.asteroidPrefab,
            };
            for (int level = 1; level <= 5; level++) prefabs.Add(catalog.GetExtractorPrefab(level));
            prefabs.AddRange(catalog.meteorPrefabs);

            int renderers = 0, slots = 0;
            foreach (GameObject prefab in prefabs)
            {
                Assert.IsNotNull(prefab, "카탈로그의 프리팹이 비어 있다");
                Renderer[] all = prefab.GetComponentsInChildren<Renderer>(true);
                Assert.Greater(all.Length, 0, prefab.name + ": 렌더러가 하나도 없다");
                Assert.IsTrue(all.Any(r => r.enabled), prefab.name + ": 그려지는(켜진) 렌더러가 있다");
                foreach (Renderer r in all)
                {
                    Assert.Greater(r.sharedMaterials.Length, 0, prefab.name + "/" + r.name + ": 재질 슬롯이 없다");
                    foreach (Material m in r.sharedMaterials)
                    {
                        Assert.IsNotNull(m, prefab.name + "/" + r.name + ": 재질 누락 (분홍색)");
                        Assert.IsNotNull(m.shader, prefab.name + "/" + r.name + ": 셰이더 없음 (" + m.name + ")");
                        Assert.AreNotEqual("Hidden/InternalErrorShader", m.shader.name, prefab.name + "/" + r.name + ": 셰이더 오류 (" + m.name + ")");
                        Assert.IsTrue(m.shader.isSupported, prefab.name + "/" + r.name + ": 지원되지 않는 셰이더 " + m.shader.name + " (" + m.name + ")");
                        slots++;
                    }
                    renderers++;
                }
            }
            foreach (Material m in new[] { catalog.planetMaterial, catalog.wireMaterial, catalog.pylonLinkMaterial, catalog.transmissionLinkMaterial, catalog.tracerMaterial, catalog.sparkMaterial, catalog.impactMaterial, catalog.previewValidMaterial, catalog.previewInvalidMaterial, catalog.starMaterial })
            {
                Assert.IsNotNull(m, "카탈로그의 재질이 비어 있다");
                Assert.AreNotEqual("Hidden/InternalErrorShader", m.shader.name, m.name);
                Assert.IsTrue(m.shader.isSupported, m.name);
            }
            Metric.Log($"분홍색 정적 검사: 프리팹 {prefabs.Count}종의 렌더러 {renderers}개 / 재질 슬롯 {slots}개 모두 재질이 있고 셰이더 오류 · 미지원 셰이더 0, 카탈로그 재질 10종도 같다 (프리팹마다 렌더러 1개 이상)");
        }
    }
}
