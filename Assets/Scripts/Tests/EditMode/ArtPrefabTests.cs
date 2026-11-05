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
    /// 3차 2단계: 우주선 프리팹(콜라이더 없음 · 전용 PBR 재질 · 다리 셋은 따로 합친 움직이는 덩어리 · 배기 파티클)과 갑판만 감싸는 건조소 콜라이더.
    /// 3차 3단계: 건물 옆 자동 전선 기둥이 없어졌다 - 전선 고정점은 건물 13종의 모델 <c>Socket_Power</c> / 송전탑 · 전선 기둥의 <c>Socket_Wire</c> 이고, 전선 기둥 Mk1 · Mk2 · Mk3 프리팹 3종(같은 모델, Accent 재질만 다르다)이 더해졌다 (프리팹 14 -> 17).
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
            yield return ("WirePole_Mk1", catalog.wirePoleMk1Prefab, "WirePole");   // 3차 3단계: 전선 기둥 3종은 같은 WirePole 모델 (Accent 재질만 다르다)
            yield return ("WirePole_Mk2", catalog.wirePoleMk2Prefab, "WirePole");
            yield return ("WirePole_Mk3", catalog.wirePoleMk3Prefab, "WirePole");
            yield return ("Missile", catalog.missilePrefab, "Missile");
            yield return ("NukeSilo", catalog.nukeSiloPrefab, "NukeSilo");
            yield return ("NukeMissile", catalog.nukeMissilePrefab, "NukeMissile");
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
            var all = Replaced().Select(r => r.prefab).Append(catalog.playerPrefab).Append(catalog.debrisPrefab).Append(catalog.spaceshipPrefab).Concat(catalog.meteorPrefabs);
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
                    if (r is LineRenderer || r is TrailRenderer || r is ParticleSystemRenderer) continue;   // 우주선의 배기 파티클은 따로 (더하기 파티클 재질 ShipExhaust)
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
            Metric.Log("프리팹 렌더러: 교체한 프리팹(우주선 포함)의 렌더러 " + renderers + "개에 기본 도형 0개, 모두 Assets/Art/Materials 의 재질 (우주선의 배기 파티클 렌더러 제외)");
        }

        [Test]
        public void TheRootColliders_AreBasicShapesFittingTheModel_NeverMeshColliders_AndOnlyTheGroundPart()
        {
            var lines = new List<string>();
            foreach ((string name, GameObject prefab, string model) in Replaced().Where(r => r.name != "Missile" && r.name != "NukeMissile"))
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
                if (name == "NukeSilo")
                {
                    Assert.That(cb.max.y, Is.InRange(4.85f, 4.88f), "덮개가 이동하는 전체 지상 공간 (완전 열린 자세보다 중간 자세가 더 높다)");
                }
                else if (name == "LaunchPad")
                {
                    // 3차 2단계: 우주선 건조소의 콜라이더는 모델 전체(3m)가 아니라 갑판(1.1m)까지만이다 (플레이어가 갑판에 올라서 우주선 옆에 설 수 있게; 모서리의 방출 탑은 단단하지 않다)
                    float deck = new SpaceshipConfig().shipyardDeckHeight;
                    Assert.AreEqual(deck, cb.max.y, 0.01f, name + ": 콜라이더 높이 = 갑판 높이 (spaceship.shipyardDeckHeight)");
                    Assert.Less(cb.max.y, mb.max.y - 1f, name + ": 갑판은 모델(방출 탑 포함)보다 한참 낮다");
                }
                else
                {
                    Assert.AreEqual(mb.max.y, cb.max.y, 0.01f, name + ": 콜라이더 높이 = 모델의 지상 높이");
                }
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
        public void TheWireAnchors_AreThePowerSocketsOfTheThirteenBuildings_AndTheWireSocketsOfThePylonAndThePoles_WithNoWirePoleLeftOnAnyBuilding()
        {
            // 3차 3단계: 건물 옆에 자동으로 서 있던 전선 기둥은 없다. 전선 고정점(wireAnchor)은 건물 13종의 모델 전원 단자 Socket_Power, 송전탑과 전선 기둥(Mk1~Mk3)은 자기 Socket_Wire.
            // 소켓은 모델 루트의 고정 자식이라 Yaw / Pitch / 접시가 돌아도 움직이지 않고, 프리팹의 고정점은 모델 에셋의 같은 소켓과 같은 자리다.
            int power = 0, wire = 0;
            float lowest = float.MaxValue, highest = 0f;
            foreach ((string name, GameObject prefab, string model) in Replaced().Where(r => r.name != "Missile" && r.name != "NukeMissile"))
            {
                var building = prefab.GetComponent<Building>();
                Assert.IsNotNull(building, name);
                Transform anchor = AnchorOf(building);
                Assert.IsNotNull(anchor, name + ": wireAnchor");
                Assert.IsNull(prefab.transform.Find("WirePole"), name + ": 건물 옆에 자동으로 서 있던 'WirePole' 자식은 없다 (3차 3단계)");
                Assert.IsTrue(anchor.IsChildOf(prefab.transform.Find("Visual")), name + ": 전선 고정점은 모델 안의 소켓이다");
                Assert.AreEqual(model + "_Root", anchor.parent.name, name + ": 소켓은 모델 루트의 고정 자식 (움직이는 노드의 자식이 아니다)");

                bool hasPowerSocket = ArtModels.PowerSocketModels.Contains(model);
                string socketName = hasPowerSocket ? "Socket_Power" : "Socket_Wire";
                Assert.AreEqual(socketName, anchor.name, name + (hasPowerSocket ? ": 건물의 전선 고정점은 모델의 전원 단자" : ": 송전탑 · 전선 기둥은 자기 Socket_Wire"));

                Transform assetSocket = ArtModelInspector.FindNode(ArtModelInspector.Load(model).transform, socketName);
                Assert.IsNotNull(assetSocket, model + " 에 " + socketName);
                Vector3 local = prefab.transform.InverseTransformPoint(anchor.position);
                Assert.AreEqual(0f, Vector3.Distance(assetSocket.position, local), 0.01f, name + ": 프리팹의 고정점은 모델 에셋의 같은 소켓 자리 (프리팹 " + local + " / 모델 " + assetSocket.position + ")");

                if (hasPowerSocket)
                {
                    Assert.That(local.y, Is.InRange(1.5f, 2.5f), name + ": 전원 단자 높이");
                    lowest = Mathf.Min(lowest, local.y);
                    highest = Mathf.Max(highest, local.y);
                    power++;
                }
                else if (name == "Pylon")
                {
                    Assert.AreEqual(12f, local.y, 0.01f, "송전탑 Socket_Wire 높이 12m");
                    wire++;
                }
                else
                {
                    Assert.AreEqual(2f, local.y, 0.01f, name + ": 전선 기둥 Socket_Wire 높이 2m");
                    Assert.Less(new Vector2(local.x, local.z).magnitude, 0.02f, name + ": 기둥 꼭대기 한가운데");
                    wire++;
                }
            }
            Assert.AreEqual(14, power, "전원 단자를 쓰는 건물 프리팹 13개");
            Assert.AreEqual(4, wire, "자기 Socket_Wire 를 쓰는 프리팹: 송전탑 1 + 전선 기둥 3");
            Metric.Log("전선 고정점: 건물 프리팹 " + power + "개는 모델의 Socket_Power (높이 " + lowest.ToString("F3") + "~" + highest.ToString("F3") + "m, 건물 옆 전선 기둥 없음), 송전탑은 PowerTower 꼭대기 Socket_Wire(12m), 전선 기둥 Mk1~Mk3 는 WirePole 꼭대기 Socket_Wire(2m)");
        }

        static Transform AnchorOf(Building building)
        {
            var so = new SerializedObject(building);
            return (Transform)so.FindProperty("wireAnchor").objectReferenceValue;
        }

        [Test]
        public void EveryBuildingKind_HasItsOwnPrefabAsset_SeventeenInAll()
        {
            var assets = Replaced().Where(r => r.name != "Missile" && r.name != "NukeMissile").Select(r => r.prefab).ToList();
            Assert.AreEqual(18, assets.Count, "추출기 5 + 포탑 · 미사일 발사대 · 레이저 · 보호막 · 레이더 · 송전탑 · 발사대 · 송신기 · 수신기 + 전선 기둥 Mk1 · Mk2 · Mk3 (3차 3단계)");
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

        [Test]
        public void TheMissilePrefab_DrawsCombinedMeshes_WithTheSameTrianglesAndBoundsAsItsParts_AndNoMeshIsMissing()
        {
            // 9차 5단계: 발사대마다 미사일 네 발이 상주하므로 부품 11개를 재질별 메시로 합쳤다. 합친 메시 에셋(Assets/Art/Combined/Missile__*)이 커밋에서 빠지면 미사일이 안 보이는데
            // (null 메시), 일반 검사는 메시가 null 이어도 통과시키므로 여기서 직접 본다. 모양은 그대로여야 한다: 삼각형 수와 경계가 원래 부품과 같다.
            GameObject prefab = catalog.missilePrefab;
            var renderers = prefab.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.GetComponent<MeshFilter>() != null).ToList();
            var drawn = renderers.Where(r => r.enabled).ToList();
            var parts = renderers.Where(r => !r.enabled).ToList();
            Assert.Greater(parts.Count, 0, "원래 부품은 꺼진 채 남아 있다 (노드 구조 · 소켓 유지)");
            Assert.Greater(drawn.Count, 0);
            Assert.IsTrue(renderers.All(r => r.GetComponent<MeshFilter>().sharedMesh != null), "모든 메시가 연결돼 있다 (합친 메시 에셋이 빠지면 null)");
            Assert.IsTrue(drawn.All(r => r.name.StartsWith(ModelCombiner.CombinedPrefix)), "그려지는 것은 합친 메시뿐이다");
            Assert.LessOrEqual(drawn.Count, 4, "재질 슬롯마다 하나 (몸통 · 강조 · 기계 · 발광)");
            Assert.Less(drawn.Count, parts.Count, "부품 수보다 적게 그린다");
            Assert.AreEqual(parts.Sum(r => Triangles(r.GetComponent<MeshFilter>())), drawn.Sum(r => Triangles(r.GetComponent<MeshFilter>())), "삼각형 수 (재질 슬롯이 하나도 안 빠졌다)");
            Bounds original = parts[0].bounds, combined = drawn[0].bounds;
            foreach (MeshRenderer r in parts) original.Encapsulate(r.bounds);
            foreach (MeshRenderer r in drawn) combined.Encapsulate(r.bounds);
            Assert.Less(Vector3.Distance(original.min, combined.min), 0.02f, "경계 최솟값");
            Assert.Less(Vector3.Distance(original.max, combined.max), 0.02f, "경계 최댓값");
            Metric.Log($"[P9S5MISSILE] 미사일 렌더러 {parts.Count} -> {drawn.Count}, 삼각형 {drawn.Sum(r => Triangles(r.GetComponent<MeshFilter>()))}, 경계 {combined.size}");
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
            foreach ((string name, GameObject prefab, string model) in Replaced().Where(r => r.name != "Missile" && r.name != "NukeMissile"))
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
            Metric.Log("프리팹 렌더러/삼각형(전선 기둥 Mk1~Mk3 프리팹 포함, 건물에는 더는 전선 기둥이 붙지 않는다): " + string.Join(", ", lines));
        }

        [Test]
        public void EveryGamePrefab_HasRenderers_AndNoRendererHasAMissingMaterialOrAnErrorShader()
        {
            // 에셋 연결 6단계: 분홍색(재질 누락 / 셰이더 오류) 0 의 정적 검사. 화면의 화소 검사는 PlayMode ArtShowcasePlayTests 가 한다.
            var prefabs = new List<GameObject>
            {
                catalog.playerPrefab, catalog.turretPrefab, catalog.missileLauncherPrefab, catalog.laserPrefab, catalog.shieldGeneratorPrefab, catalog.missilePrefab, catalog.radarPrefab,
                catalog.impactMarkerPrefab, catalog.pylonPrefab, catalog.launchPadPrefab, catalog.spaceshipPrefab, catalog.transmitterPrefab, catalog.receiverPrefab, catalog.debrisPrefab, catalog.asteroidPrefab,
                catalog.wirePoleMk1Prefab, catalog.wirePoleMk2Prefab, catalog.wirePoleMk3Prefab,   // 3차 3단계: 전선 기둥 3종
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
            foreach (Material m in new[] { catalog.planetMaterial, catalog.wireMaterial, catalog.wireInvalidMaterial, catalog.pylonLinkMaterial, catalog.transmissionLinkMaterial, catalog.tracerMaterial, catalog.sparkMaterial, catalog.impactMaterial, catalog.previewValidMaterial, catalog.previewInvalidMaterial, catalog.starMaterial })
            {
                Assert.IsNotNull(m, "카탈로그의 재질이 비어 있다");
                Assert.AreNotEqual("Hidden/InternalErrorShader", m.shader.name, m.name);
                Assert.IsTrue(m.shader.isSupported, m.name);
            }
            Metric.Log($"분홍색 정적 검사: 프리팹 {prefabs.Count}종(우주선 포함, 로켓은 없다)의 렌더러 {renderers}개 / 재질 슬롯 {slots}개 모두 재질이 있고 셰이더 오류 · 미지원 셰이더 0, 카탈로그 재질 11종(빨강 전선 포함)도 같다 (프리팹마다 렌더러 1개 이상)");
        }

        // ── 3차 2단계: 우주선 건조소 갑판 콜라이더 · 우주선 프리팹 ────────────────────────

        [Test]
        public void TheLaunchPadCollider_CoversOnlyTheDeck_SoThePlayerCanStandBesideAParkedShip_AndTheTowersAreNotSolid()
        {
            GameObject pad = catalog.launchPadPrefab;
            float deck = new SpaceshipConfig().shipyardDeckHeight;
            Assert.AreEqual(1.1f, deck, 1e-4f, "갑판 높이 설정 기본값 1.1m");

            Assert.AreEqual(1, pad.GetComponentsInChildren<Collider>(true).Length, "건조소의 콜라이더는 루트의 박스 하나뿐");
            var box = pad.GetComponent<BoxCollider>();
            Assert.IsNotNull(box, "박스 콜라이더");
            ArtModelInspector.Info info = ArtModelInspector.Inspect("LaunchPad");
            Assert.AreEqual(15f, box.size.x, 0.25f, "가로 = 모델 15m");
            Assert.AreEqual(15f, box.size.z, 0.25f, "세로 = 모델 15m");
            Assert.AreEqual(info.Bounds.size.x, box.size.x, 0.01f, "가로는 모델 경계에서 온 값");
            Assert.AreEqual(info.Bounds.size.z, box.size.z, 0.01f, "세로는 모델 경계에서 온 값");
            Assert.AreEqual(deck, box.size.y, 1e-4f, "높이 = 갑판 높이 (우주선이 앉는 높이와 같다)");
            Assert.AreEqual(deck * 0.5f, box.center.y, 1e-4f, "박스의 바닥은 지면 (center.y = 갑판 / 2)");
            Assert.AreEqual(info.Bounds.center.x, box.center.x, 0.01f, "가운데 X");
            Assert.AreEqual(info.Bounds.center.z, box.center.z, 0.01f, "가운데 Z");
            Assert.Greater(info.Bounds.max.y - deck, 1f, "모델(방출 탑 포함 약 3m)은 갑판보다 높다 - 그 위쪽은 콜라이더가 감싸지 않는다 (의도한 변경)");
            Metric.Log($"건조소 콜라이더: 갑판만 Box {box.size.x:F1} x {box.size.y:F1} x {box.size.z:F1} (center y {box.center.y:F2}), 모델은 {info.Bounds.size.x:F1} x {info.Bounds.size.y:F1} x {info.Bounds.size.z:F1} - 방출 탑 네 개는 단단하지 않다");
        }

        [Test]
        public void TheSpaceshipPrefab_IsAZeroRotationVisualOverTheImportedModel_WithTheShipComponent_AndNoColliderAtAll()
        {
            GameObject prefab = catalog.spaceshipPrefab;
            Assert.IsNotNull(prefab, "카탈로그에 우주선 프리팹");
            Assert.AreEqual("Spaceship", prefab.name);
            Assert.IsNotNull(prefab.GetComponent<Spaceship>(), "루트에 Spaceship 컴포넌트");
            Assert.IsNull(prefab.GetComponent<Building>(), "우주선은 건물이 아니다");
            Assert.IsNull(prefab.transform.Find("WirePole"), "건물이 아니므로 전선 기둥이 없다");
            Assert.AreNotSame(prefab, catalog.launchPadPrefab, "건조소와 우주선은 프리팹이 따로");
            Assert.IsEmpty(prefab.GetComponentsInChildren<Collider>(true), "우주선에는 콜라이더가 하나도 없다 (조준 · 사격 · 건설 판정에 걸리지 않는다. 땅은 코드가 천체와 건조소 갑판으로 본다)");
            Assert.IsEmpty(prefab.GetComponentsInChildren<Rigidbody>(true), "리지드바디도 없다 (직접 적분한다)");

            Transform visual = prefab.transform.Find("Visual");
            Assert.IsNotNull(visual, "'Visual' 부모");
            Assert.AreEqual(Quaternion.identity, visual.localRotation, "부모 회전 0");
            Assert.AreEqual(Vector3.one, visual.localScale);
            Assert.AreEqual(1, visual.childCount, "부모 아래 모델 하나");
            Transform instance = visual.GetChild(0);
            Assert.AreEqual(ArtModels.PathOf("Spaceship"), SourceModelPath(instance.gameObject), "가져온 FBX 모델의 프리팹 인스턴스(모델 파일을 교체하면 따라간다)");
            Transform modelRoot = ArtModelInspector.FindNode(instance, "Spaceship_Root");
            Assert.IsNotNull(modelRoot);
            Assert.AreEqual(0f, Quaternion.Angle(modelRoot.localRotation, Quaternion.Euler(-90f, 0f, 0f)), 0.1f, "모델 루트 회전(X -90°)을 초기화하지 않았다");

            foreach (MeshFilter mf in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                string meshName = mf.sharedMesh != null ? mf.sharedMesh.name : "";
                Assert.IsFalse(meshName == "Sphere" || meshName == "Cube" || meshName == "Cylinder", mf.name + ": 임시 기본 도형이 남아 있다 (" + meshName + ")");
            }
            Metric.Log("우주선 프리팹: Spaceship 컴포넌트 + 'Visual'(회전 0) > Spaceship.fbx 인스턴스(모델 루트 X -90° 유지), 콜라이더 · 리지드바디 · 건물 컴포넌트 · 기본 도형 0개");
        }

        [Test]
        public void TheSpaceshipComponent_IsWiredToTheNamedModelNodes_AndEachExhaustParticleSitsOnItsExhaustSocket()
        {
            GameObject prefab = catalog.spaceshipPrefab;
            var ship = prefab.GetComponent<Spaceship>();
            Transform visual = prefab.transform.Find("Visual");
            int found = 0;

            void ExpectNode(string field, string expectedName)
            {
                var node = Ref(ship, field) as Transform;
                Assert.IsNotNull(node, "Spaceship." + field + " 가 비어 있다");
                Assert.AreEqual(expectedName, node.name, "Spaceship." + field);
                Assert.IsTrue(node.IsChildOf(visual), "Spaceship." + field + " 은 모델 안의 노드");
                found++;
            }

            void ExpectNodes(string field, string[] expectedNames)
            {
                Object[] nodes = Refs(ship, field);
                Assert.AreEqual(expectedNames.Length, nodes.Length, "Spaceship." + field + " 개수");
                for (int i = 0; i < nodes.Length; i++)
                {
                    Assert.IsNotNull(nodes[i], "Spaceship." + field + "[" + i + "]");
                    Assert.AreEqual(expectedNames[i], nodes[i].name, "Spaceship." + field + "[" + i + "]");
                    Assert.IsTrue(((Transform)nodes[i]).IsChildOf(visual), "Spaceship." + field + "[" + i + "] 은 모델 안의 노드");
                    found++;
                }
            }

            ExpectNodes("gearNodes", new[] { "Spaceship_Gear_01", "Spaceship_Gear_02", "Spaceship_Gear_03" });
            ExpectNode("boardSocket", "Socket_Board");
            ExpectNode("cockpitSocket", "Socket_Cockpit");
            ExpectNodes("exhaustSockets", new[] { "Socket_Exhaust_01", "Socket_Exhaust_02" });
            ExpectNodes("weaponSockets", new[] { "Socket_Weapon_01", "Socket_Weapon_02" });

            Object[] sockets = Refs(ship, "exhaustSockets");
            Object[] particles = Refs(ship, "exhaustParticles");
            Assert.AreEqual(sockets.Length, particles.Length, "배기 소켓마다 파티클 하나");
            for (int i = 0; i < particles.Length; i++)
            {
                var ps = particles[i] as ParticleSystem;
                Assert.IsNotNull(ps, "Spaceship.exhaustParticles[" + i + "]");
                Assert.AreEqual("Exhaust", ps.name, "파티클 오브젝트 이름");
                Assert.AreSame(sockets[i], ps.transform.parent, "파티클 " + i + " 은 배기 소켓 " + i + " 의 자식");
                found++;
            }

            // 공개 접근자도 같은 노드를 돌려준다
            Assert.AreEqual(3, ship.GearNodes.Length);
            Assert.AreEqual("Socket_Board", ship.BoardSocket.name);
            Assert.AreEqual("Socket_Cockpit", ship.CockpitSocket.name);
            Assert.AreEqual(2, ship.ExhaustSockets.Length);
            Assert.AreEqual(2, ship.WeaponSockets.Length);
            Metric.Log("우주선 노드 연결: 다리 3 · 탑승 · 조종석 · 배기 소켓 2 · 무장 소켓 2 · 배기 파티클 2 = " + found + "개를 이름으로 찾아 프리팹에 이었다 (모두 모델 안의 노드, 파티클은 배기 소켓의 자식)");
        }

        [Test]
        public void EveryShipRendererSlot_UsesTheShipMaterials_NoSlotIsLeftOnTheSharedMatteMaterials()
        {
            GameObject prefab = catalog.spaceshipPrefab;
            var allowed = new HashSet<string>(ArtMaterials.ShipPaths());
            var matte = new HashSet<string>(ArtMaterials.AllPaths());
            var used = new SortedSet<string>();
            int slots = 0;
            foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer) continue;   // 배기 파티클은 더하기 파티클 재질 (TheShipExhaustMaterial_...)
                Assert.Greater(r.sharedMaterials.Length, 0, r.name + ": 재질 슬롯");
                foreach (Material m in r.sharedMaterials)
                {
                    Assert.IsNotNull(m, r.name + ": 재질 누락 (분홍색)");
                    string path = AssetDatabase.GetAssetPath(m);
                    Assert.IsFalse(matte.Contains(path), r.name + ": 공유 무광 재질이 남아 있다 (" + path + ")");
                    Assert.IsTrue(allowed.Contains(path), r.name + ": 우주선 전용 재질(Art_Ship_*)이 아니다 (" + path + ")");
                    used.Add(m.name);
                    slots++;
                }
            }
            Assert.Greater(slots, 0, "우주선 렌더러 슬롯");

            // 모델 에셋 자체도 슬롯 이름으로 전용 재질에 연결돼 있다 (꺼진 원래 부품이 쓰는 재질)
            foreach (string materialName in ArtModelInspector.Inspect("Spaceship").MaterialNames)
            {
                Assert.IsTrue(materialName.StartsWith("Art_Ship_"), "모델의 재질 " + materialName + " 은 Art_Ship_*");
            }
            Metric.Log("우주선 재질 연결: 프리팹 렌더러 슬롯 " + slots + "개 모두 Art_Ship_* (" + string.Join(", ", used) + "), 공유 무광 재질 슬롯 0");
        }

        [Test]
        public void TheSpaceshipPrefab_DrawsFewCombinedRenderers_InsteadOfHundredsOfParts_WithTheSameTriangles()
        {
            GameObject prefab = catalog.spaceshipPrefab;
            var renderers = prefab.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.GetComponent<MeshFilter>() != null).ToList();
            var drawn = renderers.Where(r => r.enabled).ToList();
            var parts = renderers.Where(r => !r.enabled).ToList();
            Assert.Greater(parts.Count, 50, "원래 부품은 꺼진 채 남아 있다 (노드 구조 · 소켓 · 모델 연결 유지)");
            Assert.Greater(drawn.Count, 0);
            Assert.Less(drawn.Count, 40, "그려지는 렌더러 수 40 미만 (드로우콜 예산)");
            Assert.Less(drawn.Count * 4, parts.Count, "부품 수보다 훨씬 적게 그린다");
            Assert.IsTrue(drawn.All(r => r.name.StartsWith(ModelCombiner.CombinedPrefix)), "그려지는 것은 합친 메시(Combined_)뿐이다");
            Assert.IsTrue(parts.All(r => !r.name.StartsWith(ModelCombiner.CombinedPrefix)));
            foreach (MeshRenderer r in drawn)
            {
                // 노멀 맵이 합친 메시에도 먹으려면 법선 · 탄젠트 · UV 가 합칠 때 살아남아야 한다
                Mesh combinedMesh = r.GetComponent<MeshFilter>().sharedMesh;
                Assert.IsTrue(combinedMesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Normal), r.name + ": 법선");
                Assert.IsTrue(combinedMesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Tangent), r.name + ": 탄젠트 (노멀 맵)");
                Assert.IsTrue(combinedMesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0), r.name + ": UV (아틀라스)");
            }

            // 모양은 그대로: 합친 삼각형 수 = 원래 부품의 삼각형 수, 경계도 같고 모델 크기 (10 x 4.5 x 14m) 다
            int originalTris = parts.Sum(r => Triangles(r.GetComponent<MeshFilter>())), drawnTris = drawn.Sum(r => Triangles(r.GetComponent<MeshFilter>()));
            Assert.AreEqual(originalTris, drawnTris, "삼각형 수 (재질 슬롯이 하나도 안 빠졌다)");
            Assert.That(drawnTris, Is.InRange(10000, 20000), "아트 예산 10,000 ~ 20,000 삼각형 (manifest 19,708)");
            Bounds original = parts[0].bounds, combined = drawn[0].bounds;
            foreach (MeshRenderer r in parts) original.Encapsulate(r.bounds);
            foreach (MeshRenderer r in drawn) combined.Encapsulate(r.bounds);
            Assert.Less(Vector3.Distance(original.min, combined.min), 0.02f, "경계 최솟값");
            Assert.Less(Vector3.Distance(original.max, combined.max), 0.02f, "경계 최댓값");
            Assert.AreEqual(10f, combined.size.x, 0.2f, "폭 10m");
            Assert.AreEqual(4.5f, combined.size.y, 0.1f, "착륙 다리를 펼친 높이 4.5m");
            Assert.AreEqual(14f, combined.size.z, 0.2f, "길이 14m");
            Metric.Log("우주선 프리팹 렌더러 합치기 (원래 부품 -> 그려지는 렌더러, 삼각형 수 · 경계 그대로): " + parts.Count + " -> " + drawn.Count + " / " + drawnTris + "삼각형 / 크기 "
                + combined.size.x.ToString("F1") + " x " + combined.size.y.ToString("F1") + " x " + combined.size.z.ToString("F1") + "m");
        }

        [Test]
        public void TheThreeLandingGears_AreSeparateMovingGroups_OfCombinedMeshes_UnderTheirGearNodes_SoTheyFoldIndependentlyOfTheHull()
        {
            GameObject prefab = catalog.spaceshipPrefab;
            Transform[] gears = prefab.GetComponent<Spaceship>().GearNodes;
            Assert.AreEqual(3, gears.Length);
            Assert.AreEqual(3, gears.Distinct().Count(), "다리 셋은 서로 다른 노드");
            foreach (Transform a in gears)
            {
                foreach (Transform b in gears)
                {
                    if (a != b) Assert.IsFalse(a.IsChildOf(b), a.name + " 은 " + b.name + " 의 자식이 아니다 (독립 힌지)");
                }
            }

            int gearTriangles = 0;
            foreach (Transform gear in gears)
            {
                var all = gear.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.GetComponent<MeshFilter>() != null).ToList();
                var combined = all.Where(r => r.enabled && r.name.StartsWith(ModelCombiner.CombinedPrefix)).ToList();
                var parts = all.Where(r => !r.enabled).ToList();
                Assert.Greater(combined.Count, 0, gear.name + ": 합친 메시가 다리 노드 아래에 있다 (노드가 돌면 같이 간다)");
                Assert.Greater(parts.Count, 0, gear.name + ": 원래 다리 부품이 노드 아래에 꺼진 채 남아 있다");
                foreach (MeshRenderer r in combined) Assert.AreSame(gear, r.transform.parent, gear.name + "/" + r.name + ": 합친 메시는 다리 노드의 직계 자식");
                int combinedTriangles = combined.Sum(r => Triangles(r.GetComponent<MeshFilter>()));
                Assert.AreEqual(parts.Sum(r => Triangles(r.GetComponent<MeshFilter>())), combinedTriangles, gear.name + ": 다리의 삼각형 수가 같다 (다리 부품이 하나도 선체에 구워지지 않았다)");
                gearTriangles += combinedTriangles;
            }

            // 선체(움직이지 않는 덩어리): 합친 메시는 루트의 직계 자식이고 다리 노드 아래가 아니다
            var hull = prefab.GetComponentsInChildren<MeshRenderer>(true)
                .Where(r => r.enabled && r.name.StartsWith(ModelCombiner.CombinedPrefix) && !gears.Any(g => r.transform.IsChildOf(g))).ToList();
            Assert.Greater(hull.Count, 0, "선체의 합친 메시");
            foreach (MeshRenderer r in hull) Assert.AreSame(prefab.transform, r.transform.parent, r.name + ": 선체의 합친 메시는 루트의 직계 자식");
            int hullTriangles = hull.Sum(r => Triangles(r.GetComponent<MeshFilter>()));
            int allPartTriangles = prefab.GetComponentsInChildren<MeshRenderer>(true).Where(r => !r.enabled && r.GetComponent<MeshFilter>() != null).Sum(r => Triangles(r.GetComponent<MeshFilter>()));
            Assert.AreEqual(allPartTriangles, hullTriangles + gearTriangles, "선체 + 다리 셋의 삼각형 = 전체 부품의 삼각형");
            Assert.Greater(hullTriangles, gearTriangles, "선체가 다리 셋보다 훨씬 크다");
            Metric.Log("착륙 다리: 셋이 서로 독립인 움직이는 덩어리 (다리마다 합친 메시가 자기 노드의 직계 자식), 다리 삼각형 합계 " + gearTriangles + " / 선체 " + hullTriangles + " (ModelCombiner.Bake 에 다리 노드 3개를 넘겼다)");
        }

        [Test]
        public void TheExhaustParticles_AreLoopingWorldSpaceCones_PointingBackAlongTheSocket_AndEmitNothingUntilTheRateIsRaised()
        {
            GameObject prefab = catalog.spaceshipPrefab;
            var ship = prefab.GetComponent<Spaceship>();
            Object[] sockets = Refs(ship, "exhaustSockets");
            Object[] particles = Refs(ship, "exhaustParticles");
            Assert.AreEqual(2, particles.Length, "배기 파티클 2개");
            for (int i = 0; i < particles.Length; i++)
            {
                var ps = (ParticleSystem)particles[i];
                string who = ((Transform)sockets[i]).name + "/" + ps.name;

                // 소켓과 같은 위치 · 방향: 소켓의 로컬 +Z(= forward)가 배기 방향이고 원뿔의 발사 방향도 로컬 +Z 다. 우주선 루트 회전 0 일 때 그것은 뒤(-Z)
                Assert.AreEqual(Vector3.zero, ps.transform.localPosition, who + ": 소켓과 같은 위치");
                Assert.AreEqual(Quaternion.identity, ps.transform.localRotation, who + ": 소켓과 같은 방향");
                Assert.Greater(Vector3.Dot(ps.transform.forward, prefab.transform.TransformDirection(Vector3.back)), 0.999f, who + ": 배기 방향 = 우주선 뒤");

                ParticleSystem.MainModule main = ps.main;
                Assert.IsTrue(main.loop, who + ": 반복 재생");
                Assert.IsTrue(main.playOnAwake, who + ": 생성되면 재생 (방출률은 0 이다)");
                Assert.AreEqual(ParticleSystemSimulationSpace.World, main.simulationSpace, who + ": 월드 공간 시뮬레이션");
                Assert.That(main.startLifetime.constant, Is.InRange(0.3f, 0.4f), who + ": 수명 약 0.35초");
                Assert.That(main.startSpeed.constant, Is.InRange(18f, 26f), who + ": 시작 속도 약 22");
                Assert.That(main.startSize.constant, Is.InRange(0.7f, 1.1f), who + ": 시작 크기 약 0.9");
                Assert.AreEqual(200, main.maxParticles, who + ": 최대 입자 200개");
                Assert.AreEqual(0f, ps.emission.rateOverTime.constant, 1e-6f, who + ": 방출률 0 (우주선 코드가 추력에 맞춰 올린다)");

                ParticleSystem.ShapeModule shape = ps.shape;
                Assert.IsTrue(shape.enabled, who + ": 모양 모듈");
                Assert.AreEqual(ParticleSystemShapeType.Cone, shape.shapeType, who + ": 원뿔");
                Assert.That(shape.angle, Is.InRange(0.5f, 10f), who + ": 좁은 원뿔");

                Assert.IsTrue(ps.sizeOverLifetime.enabled, who + ": 수명 동안 크기가 줄어든다");
                Assert.IsTrue(ps.colorOverLifetime.enabled, who + ": 수명 동안 색이 변한다");
                Color start = main.startColor.color;
                Assert.Greater(start.r, start.g, who + ": 시작 색은 주황빛 (R > G)");
                Assert.Greater(start.g, start.b, who + ": 시작 색은 주황빛 (G > B)");
                Assert.Greater(start.g, 0.6f, who + ": 시작 색은 뜨거운 흰색 쪽 (G 가 높다)");
                Gradient gradient = ps.colorOverLifetime.color.gradient;
                Assert.AreEqual(1f, gradient.Evaluate(0f).a, 1e-3f, who + ": 처음에는 불투명");
                Assert.AreEqual(0f, gradient.Evaluate(1f).a, 1e-3f, who + ": 수명이 끝나면 투명");
                Color end = gradient.Evaluate(1f);
                Assert.Greater(end.r, end.g, who + ": 끝 색은 주황 (R > G)");
                Assert.Greater(end.g, end.b, who + ": 끝 색은 주황 (G > B)");

                var particleRenderer = ps.GetComponent<ParticleSystemRenderer>();
                Assert.IsNotNull(particleRenderer, who + ": 파티클 렌더러");
                Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.Off, particleRenderer.shadowCastingMode, who + ": 그림자를 드리우지 않는다");
                Assert.IsFalse(particleRenderer.receiveShadows, who + ": 그림자를 받지 않는다");
                Assert.AreEqual(MaterialFactory.MaterialDir + "/ShipExhaust.mat", AssetDatabase.GetAssetPath(particleRenderer.sharedMaterial), who + ": 재질 = ShipExhaust");
            }
            Metric.Log("배기 파티클 2개: 배기 소켓의 자식(위치 0 · 회전 0, 소켓 forward = 배기 방향 = 뒤), 반복 · 월드 공간 · 방출률 0 · 좁은 원뿔 · 수명 0.35초 · 속도 22 · 크기 0.9(줄어든다) · 최대 200개 · 주황빛 흰색 -> 투명한 주황 · 그림자 없음");
        }

        [Test]
        public void TheShipExhaustMaterial_IsAnAdditiveUrpParticleMaterial_WithAnEmissionPeakUnderTheProjectRule()
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(MaterialFactory.MaterialDir + "/ShipExhaust.mat");
            Assert.IsNotNull(m, "ShipExhaust 재질");
            Assert.AreEqual("Universal Render Pipeline/Particles/Unlit", m.shader.name, "정점 색을 읽는 URP 파티클 셰이더 (Lit 은 정점 색을 무시해 색 · 투명도 변화가 안 먹는다)");
            Assert.AreEqual(1f, m.GetFloat("_Surface"), "투명 (Transparent)");
            Assert.AreEqual(2f, m.GetFloat("_Blend"), "더하기 (Additive)");
            Assert.AreEqual((float)UnityEngine.Rendering.BlendMode.SrcAlpha, m.GetFloat("_SrcBlend"), "소스 = 알파");
            Assert.AreEqual((float)UnityEngine.Rendering.BlendMode.One, m.GetFloat("_DstBlend"), "대상 = 1 (더하기)");
            Assert.AreEqual(0f, m.GetFloat("_ZWrite"), "깊이 쓰기 끔");
            Assert.AreEqual((int)UnityEngine.Rendering.RenderQueue.Transparent, m.renderQueue, "렌더 큐 Transparent");
            Color baseColor = m.GetColor("_BaseColor");
            Assert.Greater(baseColor.maxColorComponent, 1f, "기본 색이 HDR 밝기를 준다 (블룸)");
            Assert.LessOrEqual(baseColor.maxColorComponent, 1.8f + 1e-4f, "밝기 피크 1.8 이하 (톤맵이 없어 1 을 크게 넘으면 흰색으로 잘린다)");
            Assert.LessOrEqual(m.GetColor("_EmissionColor").maxColorComponent, 1.8f + 1e-4f, "발광 피크 1.8 이하");
            Assert.IsNotNull(m.GetTexture("_BaseMap"), "부드러운 점 스프라이트");
            Metric.Log("배기 재질 ShipExhaust: URP 파티클 Unlit / 투명 더하기 / 깊이 쓰기 끔 / 기본 색 피크 " + baseColor.maxColorComponent.ToString("F2") + " (1.8 이하)");
        }

        // ── 3차 3단계: 전선 기둥 Mk1 · Mk2 · Mk3 (같은 모델, Accent 재질만 다르다) · 거부(빨강) 전선 재질 ────────────────

        IEnumerable<(int tier, GameObject prefab)> Poles()
        {
            yield return (1, catalog.wirePoleMk1Prefab);
            yield return (2, catalog.wirePoleMk2Prefab);
            yield return (3, catalog.wirePoleMk3Prefab);
        }

        /// <summary>프리팹 안 모든 렌더러(꺼 둔 원래 부품 포함)가 쓰는 재질 중 이름이 Art_Accent 로 시작하는 것 (전선 기둥 등급 색을 가르는 재질)</summary>
        static SortedSet<string> AccentMaterialsUsedBy(GameObject prefab)
        {
            var names = new SortedSet<string>();
            foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>(true))
            {
                foreach (Material m in r.sharedMaterials)
                {
                    if (m != null && m.name.StartsWith("Art_Accent")) names.Add(m.name);
                }
            }
            return names;
        }

        [Test]
        public void TheThreeWirePolePrefabs_AreOneModelInThreeTiers_WithOnlyTheAccentMaterialDifferent_AndTheirOwnCombinedMeshAssets()
        {
            string[] expectedAccent = { "Art_Accent", "Art_Accent_Mk2", "Art_Accent_Mk3" };
            var shared = new Dictionary<string, Material>();
            foreach (string slot in ArtMaterials.Slots) shared[slot] = ArtMaterials.Load("WirePole", slot);

            List<string> reference = null;       // Mk1 의 (정규화한 재질 : 삼각형 : 정점 : 메시 경계) 목록
            var meshPaths = new List<string>();
            var lines = new List<string>();
            foreach ((int tier, GameObject prefab) in Poles())
            {
                string who = "WirePole_Mk" + tier;
                Assert.IsNotNull(prefab, who + " 프리팹");
                Assert.AreEqual(who, prefab.name, "루트 이름이 등급마다 달라야 합친 메시 에셋 이름이 겹치지 않는다");
                Assert.AreEqual(PrefabFactory.PrefabDir + "/" + who + ".prefab", AssetDatabase.GetAssetPath(prefab), who + ": 저장 경로");

                // 컴포넌트: WirePole + 직렬화된 등급
                var pole = prefab.GetComponent<WirePole>();
                Assert.IsNotNull(pole, who + ": WirePole 컴포넌트");
                Assert.AreEqual(tier, new SerializedObject(pole).FindProperty("tier").intValue, who + ": 직렬화된 tier");
                Assert.AreEqual(tier, pole.Tier, who);
                Assert.AreEqual(WirePole.KindOfTier(tier), pole.Kind, who + ": 종류");

                // 구조: 루트 > Visual(회전 0) > 같은 WirePole 모델의 프리팹 인스턴스, 콜라이더는 루트에 하나
                Transform visual = prefab.transform.Find("Visual");
                Assert.IsNotNull(visual, who + ": Visual");
                Assert.AreEqual(Quaternion.identity, visual.localRotation, who + ": 부모 회전 0");
                Assert.AreEqual(1, visual.childCount, who + ": 부모 아래 모델 하나");
                Assert.AreEqual(ArtModels.PathOf("WirePole"), SourceModelPath(visual.GetChild(0).gameObject), who + ": 세 등급이 같은 WirePole 모델이다");
                Assert.AreEqual(1, prefab.GetComponents<Collider>().Length, who + ": 조준용 콜라이더는 루트에 하나");
                Assert.AreEqual(1, prefab.GetComponentsInChildren<Collider>(true).Length, who + ": 모델 아래에는 콜라이더가 없다");

                // 재질: 이 등급의 Accent 만 쓴다 (꺼 둔 원래 부품까지 - 다른 등급의 Accent 는 하나도 없다)
                Material accent = ArtMaterials.LoadPoleAccent(tier);
                Assert.IsNotNull(accent, who + ": Accent 재질 에셋 " + ArtMaterials.PoleAccentFile(tier));
                Assert.AreEqual(expectedAccent[tier - 1], accent.name, who + ": Accent 재질 이름");
                CollectionAssert.AreEqual(new[] { expectedAccent[tier - 1] }, AccentMaterialsUsedBy(prefab).ToArray(), who + ": 모든 렌더러(꺼 둔 원래 부품 포함)가 이 등급의 Accent 만 쓴다");

                // 합친 메시: 움직이는 노드가 없어 재질마다 하나, 루트의 직계 자식이고 메시 에셋 이름에 루트 이름이 들어 있다
                var all = prefab.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.GetComponent<MeshFilter>() != null).ToList();
                var drawn = all.Where(r => r.enabled).ToList();
                var parts = all.Where(r => !r.enabled).ToList();
                Assert.IsTrue(drawn.All(r => r.name.StartsWith(ModelCombiner.CombinedPrefix)), who + ": 그려지는 것은 합친 메시뿐");
                var usedMaterials = new HashSet<Material>();   // 원래 부품의 서브메시가 실제로 쓰는 재질 (ModelCombiner.Bake 가 묶는 단위)
                foreach (MeshRenderer part in parts)
                {
                    Mesh partMesh = part.GetComponent<MeshFilter>().sharedMesh;
                    Material[] slots = part.sharedMaterials;
                    for (int sub = 0; sub < partMesh.subMeshCount && sub < slots.Length; sub++)
                    {
                        if (slots[sub] != null) usedMaterials.Add(slots[sub]);
                    }
                }
                Assert.AreEqual(usedMaterials.Count, drawn.Count, who + ": 정적 덩어리 하나라 재질마다 합친 메시 하나");
                Assert.Less(drawn.Count * 4, parts.Count, who + ": 부품 수보다 훨씬 적게 그린다 (" + parts.Count + " -> " + drawn.Count + ")");

                var signature = new List<string>();
                int accentRenderers = 0;
                foreach (MeshRenderer r in drawn)
                {
                    Assert.AreSame(prefab.transform, r.transform.parent, who + "/" + r.name + ": 정적 덩어리의 합친 메시는 루트의 직계 자식");
                    Material m = r.sharedMaterial;
                    Assert.IsNotNull(m, who + "/" + r.name + ": 재질");
                    string normalized = m.name;
                    if (m.name.StartsWith("Art_Accent"))
                    {
                        Assert.AreSame(accent, m, who + ": 합친 Accent 메시의 재질은 이 등급의 Accent");
                        normalized = "Art_Accent*";
                        accentRenderers++;
                    }
                    else
                    {
                        Assert.IsTrue(shared.ContainsValue(m), who + "/" + r.name + ": Accent 말고는 공유 Body / Mech / Emissive 재질 그대로 (" + m.name + ")");
                    }
                    Mesh mesh = r.GetComponent<MeshFilter>().sharedMesh;
                    string meshPath = AssetDatabase.GetAssetPath(mesh);
                    Assert.AreEqual(ModelCombiner.MeshDir + "/" + who + "__Static__" + m.name + ".asset", meshPath, who + ": 합친 메시 에셋 이름 = 루트 이름 + 덩어리 + 재질");
                    meshPaths.Add(meshPath);
                    signature.Add(normalized + ":" + Triangles(r.GetComponent<MeshFilter>()) + "tri:" + mesh.vertexCount + "v:" + mesh.bounds.center.ToString("F3") + mesh.bounds.size.ToString("F3"));
                }
                Assert.AreEqual(1, accentRenderers, who + ": Accent 합친 메시는 하나");
                signature.Sort(string.CompareOrdinal);
                if (reference == null) reference = signature;
                else CollectionAssert.AreEqual(reference, signature, who + ": Mk1 과 메시(삼각형 · 정점 · 경계)가 같고 Accent 재질만 다르다");
                lines.Add(who + " Accent " + accent.name + " (렌더러 " + parts.Count + " -> " + drawn.Count + ")");
            }
            Assert.AreEqual(meshPaths.Count, meshPaths.Distinct().Count(), "세 등급의 합친 메시 에셋은 서로 다른 파일이다 (한 등급이 다른 등급의 메시를 덮어쓰지 않는다)");
            Metric.Log("전선 기둥 프리팹 3종: 같은 WirePole 모델 · 같은 메시(삼각형 · 정점 · 경계)에 Accent 재질만 다르다 - " + string.Join(", ", lines) + ", 합친 메시 에셋 " + meshPaths.Count + "개가 모두 다른 파일 (루트 이름 WirePole_Mk1~3)");
        }

        [Test]
        public void TheRejectedWireMaterial_IsARedGlowingLitMaterial_UnderTheEmissionPeakRule_AndDiffersFromTheTealWire()
        {
            Material red = catalog.wireInvalidMaterial, teal = catalog.wireMaterial;
            Assert.IsNotNull(red, "카탈로그에 거부(빨강) 전선 재질");
            Assert.AreNotSame(teal, red);
            Assert.AreEqual(MaterialFactory.MaterialDir + "/WireInvalid.mat", AssetDatabase.GetAssetPath(red), "재질 경로");
            Assert.AreEqual("Universal Render Pipeline/Lit", red.shader.name, "셰이더 (분홍색 방지)");
            Assert.AreEqual(teal.shader.name, red.shader.name, "청록 전선과 같은 구성 (Lit + 발광)");
            Assert.AreEqual(0f, red.GetFloat("_Metallic"), "금속성 0");
            Assert.AreEqual(0f, red.GetFloat("_SpecularHighlights"), "스페큘러 끔");
            Assert.AreEqual(0f, red.GetColor("_BaseColor").maxColorComponent, 1e-4f, "기본 색은 검정 (청록 전선처럼 발광이 전부다)");
            Assert.IsTrue(red.IsKeywordEnabled("_EMISSION"), "발광 켬");
            Color glow = red.GetColor("_EmissionColor");
            Assert.LessOrEqual(glow.maxColorComponent, 1.8f + 1e-4f, "발광 피크 1.8 이하 (톤맵 없음)");
            Assert.Greater(glow.maxColorComponent, 1f, "블룸을 일으키는 밝기 (1 위)");
            Assert.Greater(glow.r, glow.g * 4f, "빨강이 지배적 (초록 성분이 낮다)");
            Assert.Greater(glow.r, glow.b * 4f, "빨강이 지배적 (파랑 성분이 낮다)");
            Color tealGlow = teal.GetColor("_EmissionColor");
            Assert.Greater(Vector4.Distance(glow, tealGlow), 1f, "청록 전선과 색이 멀다");
            Metric.Log("거부(빨강) 전선 재질: Assets/Materials/WireInvalid.mat URP Lit + 발광 (" + glow.r.ToString("F2") + ", " + glow.g.ToString("F2") + ", " + glow.b.ToString("F2") + ") 피크 " + glow.maxColorComponent.ToString("F2")
                + " (1.8 이하), 청록 전선 (" + tealGlow.r.ToString("F2") + ", " + tealGlow.g.ToString("F2") + ", " + tealGlow.b.ToString("F2") + ") 과 색 거리 " + Vector4.Distance(glow, tealGlow).ToString("F2"));
        }
    }
}
