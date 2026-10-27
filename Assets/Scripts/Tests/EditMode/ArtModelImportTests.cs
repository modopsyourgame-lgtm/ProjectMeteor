using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProjectMeteor.EditorTools;
using UnityEditor;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 에셋 연결 1단계: 아트(MeteorArt) 모델 30종의 가져오기 규칙 검증 (Scale Factor 1 / Bake Axis Conversion OFF / 애니메이션 OFF / Player 만 Humanoid / 공유 재질 4종 자동 연결 / 크기 / 노드 / 소켓).
    /// 크기와 노드 목록은 아트 쪽 manifest(<c>C:\Unity\MeteorArt\manifests</c>)의 값을 옮겨 적은 것이다 (테스트가 프로젝트 밖 폴더를 읽지 않게).
    /// </summary>
    public sealed class ArtModelImportTests
    {
        /// <summary>
        /// manifest 의 Blender 크기 (X, Y, Z = 높이). Unity 에서는 (X, Z, Y) = (가로, 높이, 앞뒤)로 읽힌다.
        /// 3차 1단계: 수정된 14종(Player · 추출기 5 · 포탑 · 미사일 발사대 · 레이저 · 보호막 · 레이더 · 송수신기 · 발사대)의 새 manifest dimensions 로 바꿨다 - 전원 단자 지주가 붙어 포탑 / 미사일 발사대 / 레이저의 폭(X)이 늘었다.
        /// </summary>
        static readonly Dictionary<string, Vector3> BlenderSize = new Dictionary<string, Vector3>
        {
            { "Fragment_01", new Vector3(0.468f, 0.421f, 0.500f) }, { "Fragment_02", new Vector3(0.496f, 0.366f, 0.500f) }, { "Fragment_03", new Vector3(0.470f, 0.500f, 0.500f) },
            { "Meteor_Large_01", new Vector3(10.000f, 9.347f, 9.942f) }, { "Meteor_Large_02", new Vector3(10.000f, 7.557f, 7.727f) }, { "Meteor_Large_03", new Vector3(9.859f, 10.000f, 8.961f) },
            { "Meteor_Medium_01", new Vector3(5.000f, 4.537f, 4.639f) }, { "Meteor_Medium_02", new Vector3(5.000f, 3.592f, 3.697f) }, { "Meteor_Medium_03", new Vector3(4.872f, 5.000f, 4.319f) },
            { "Meteor_Small_01", new Vector3(2.000f, 1.868f, 1.970f) }, { "Meteor_Small_02", new Vector3(2.000f, 1.477f, 1.483f) }, { "Meteor_Small_03", new Vector3(1.971f, 2.000f, 1.853f) },
            { "Pistol", new Vector3(0.081f, 0.300f, 0.231f) }, { "Player", new Vector3(1.892f, 0.537f, 1.800f) },
            { "Extractor_Lv1", new Vector3(8.000f, 5.920f, 14.000f) }, { "Extractor_Lv2", new Vector3(11.000f, 8.140f, 21.000f) }, { "Extractor_Lv3", new Vector3(14.000f, 10.360f, 30.000f) },
            { "Extractor_Lv4", new Vector3(18.000f, 13.320f, 42.000f) }, { "Extractor_Lv5", new Vector3(24.000f, 17.760f, 57.000f) },
            { "InterplanetaryReceiver", new Vector3(3.560f, 3.240f, 8.000f) }, { "InterplanetaryTransmitter", new Vector3(3.240f, 3.240f, 8.000f) },
            { "PowerTower", new Vector3(5.500f, 3.120f, 12.000f) }, { "WirePole", new Vector3(0.700f, 0.680f, 2.000f) },
            { "Laser", new Vector3(3.142f, 2.564f, 4.000f) }, { "Missile", new Vector3(0.420f, 1.200f, 0.420f) }, { "MissileLauncher", new Vector3(2.890f, 2.230f, 3.000f) },
            { "Radar", new Vector3(8.120f, 7.359f, 6.000f) }, { "ShieldGenerator", new Vector3(2.900f, 2.900f, 4.000f) }, { "Turret", new Vector3(2.875f, 3.006f, 3.000f) },
            { "LaunchPad", new Vector3(15.000f, 15.000f, 3.000f) },
        };

        /// <summary>모델마다 있어야 하는 이름 있는 노드 (회전 부품 · 소켓 · 루트). 소켓 이름은 모델 간 반복되므로 항상 그 모델 안에서 찾는다.</summary>
        static IEnumerable<string> RequiredNodes(string model)
        {
            yield return model + "_Root";
            switch (model)
            {
                case "Turret": foreach (string n in new[] { "Turret_Yaw", "Turret_Pitch", "Socket_Muzzle_01", "Socket_Muzzle_02" }) yield return n; break;
                case "MissileLauncher":
                    foreach (string n in new[] { "MissileLauncher_Yaw", "MissileLauncher_Pitch", "Socket_Missile_01", "Socket_Missile_02", "Socket_Missile_03", "Socket_Missile_04" }) yield return n; break;
                case "Laser": foreach (string n in new[] { "Laser_Yaw", "Laser_Pitch", "Socket_Beam" }) yield return n; break;
                case "Radar": yield return "Radar_Dish"; break;
                case "Missile": yield return "Socket_Exhaust"; break;
                case "InterplanetaryTransmitter": yield return "InterplanetaryTransmitter_Yaw"; yield return "InterplanetaryTransmitter_Dish"; yield return "Socket_Beam"; break;
                case "InterplanetaryReceiver": yield return "InterplanetaryReceiver_Yaw"; yield return "InterplanetaryReceiver_Dish"; yield return "Socket_Beam"; break;
                case "PowerTower": yield return "Socket_Wire"; break;
                case "WirePole": yield return "Socket_Wire"; break;
                case "Pistol": foreach (string n in new[] { "Pistol_Slide", "Pistol_Trigger", "Socket_Muzzle", "Socket_Grip" }) yield return n; break;
                case "LaunchPad": foreach (string n in new[] { "LaunchPad_Clamp1", "LaunchPad_Clamp2", "LaunchPad_Clamp3", "LaunchPad_Clamp4" }) yield return n; break;
                case "Player": foreach (string n in new[] { "Player_Rig", "Hips", "Spine", "Chest", "Neck", "Head", "LeftUpperArm", "RightUpperArm", "LeftHand", "RightHand", "LeftFoot", "RightFoot" }) yield return n; break;
                case "Extractor_Lv1":
                case "Extractor_Lv2":
                case "Extractor_Lv3":
                case "Extractor_Lv4":
                case "Extractor_Lv5":
                    yield return model + "_Drill";
                    yield return model + "_Gear";
                    int pistons = model == "Extractor_Lv1" || model == "Extractor_Lv2" || model == "Extractor_Lv3" ? 2 : 4;
                    for (int i = 1; i <= pistons; i++)
                    {
                        yield return model + "_Piston_0" + i;
                        yield return model + "_Piston_0" + i + "_Slider";
                    }
                    if (model == "Extractor_Lv5")
                    {
                        yield return model + "_AuxDrill_01";
                        yield return model + "_AuxDrill_02";
                    }
                    break;
            }
            if (ArtModels.PowerSocketModels.Contains(model)) yield return "Socket_Power";
        }

        static IEnumerable<string> AllModels() => ArtModels.All;

        [Test]
        public void TheThirtyModels_ExistInTheModelFolder_AndRocketAndSpaceshipAreNotConnected()
        {
            Assert.AreEqual(30, ArtModels.All.Length);
            Assert.AreEqual(30, ArtModels.All.Distinct().Count(), "모델 이름 중복 없음");
            foreach (string model in ArtModels.All)
            {
                Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<GameObject>(ArtModels.PathOf(model)), model + " FBX 가 모델 폴더에 있다");
            }
            // 사용자 지시: Rocket(곧 우주선으로 교체 예정)과 Spaceship(다른 작업에서 제작 중)은 복사도 연결도 하지 않는다
            Assert.IsNull(AssetDatabase.LoadAssetAtPath<Object>(ArtModels.ModelDir + "/Rocket.fbx"), "Rocket 은 복사하지 않는다");
            Assert.IsNull(AssetDatabase.LoadAssetAtPath<Object>(ArtModels.ModelDir + "/Spaceship.fbx"), "Spaceship 은 복사하지 않는다");
            Assert.IsFalse(ArtModels.All.Contains("Rocket") || ArtModels.All.Contains("Spaceship"));
            int fbxInFolder = AssetDatabase.FindAssets("t:Model", new[] { ArtModels.ModelDir }).Length;
            Assert.AreEqual(30, fbxInFolder, "폴더 안 모델은 정확히 30종");
            Metric.Log("아트 모델 30종 연결: 폴더 안 FBX " + fbxInFolder + "개, Rocket/Spaceship 없음");
        }

        [Test]
        public void EveryModel_UsesTheRequiredImporterSettings()
        {
            int human = 0;
            foreach (string model in AllModels())
            {
                var mi = (ModelImporter)AssetImporter.GetAtPath(ArtModels.PathOf(model));
                Assert.IsNotNull(mi, model);
                Assert.IsEmpty(ArtModels.CheckImporterSettings(mi), model + " 가져오기 설정");
                Assert.AreEqual(1f, mi.globalScale, 1e-6f, model + " Scale Factor 1");
                Assert.IsFalse(mi.bakeAxisConversion, model + " Bake Axis Conversion OFF");
                Assert.IsFalse(mi.importAnimation, model + " 애니메이션 가져오기 OFF");
                if (model == "Player")
                {
                    Assert.AreEqual(ModelImporterAnimationType.Human, mi.animationType, "Player 는 Humanoid");
                    human++;
                }
                else
                {
                    Assert.AreEqual(ModelImporterAnimationType.None, mi.animationType, model + " 은 Rig = None");
                }
            }
            Assert.AreEqual(1, human);
            Metric.Log("가져오기 설정: 30종 모두 Scale Factor 1 / Bake Axis Conversion OFF / 애니메이션 OFF, Humanoid 1종(Player) + Rig None 29종");
        }

        [Test]
        public void EveryModel_HasItsFourMaterialSlotsMappedToTheSharedMaterials_NoEmbeddedOrMissingMaterial()
        {
            int renderers = 0, slots = 0;
            foreach (string model in AllModels())
            {
                var info = ArtModelInspector.Inspect(model);
                string set = ArtMaterials.SetOf(model);
                var allowed = new HashSet<string>(ArtMaterials.Slots.Select(s => ArtMaterials.PathOfFile(ArtMaterials.FileFor(set, s))));
                foreach (Renderer r in info.Asset.GetComponentsInChildren<Renderer>(true))
                {
                    renderers++;
                    foreach (Material m in r.sharedMaterials)
                    {
                        Assert.IsNotNull(m, model + "/" + r.name + " 재질 슬롯이 비어 있다 (분홍색)");
                        string path = AssetDatabase.GetAssetPath(m);
                        Assert.IsTrue(allowed.Contains(path), model + "/" + r.name + " 재질이 공유 재질이 아니다: " + path + " (" + m.name + ")");
                        slots++;
                    }
                }
            }
            Metric.Log("재질 연결: 렌더러 " + renderers + "개 / 슬롯 " + slots + "개 모두 공유 재질 (임베디드 · 빈 슬롯 0)");
        }

        [Test]
        public void TheSharedMaterials_AreURPLit_Matte_AndKeepTheEmissionPeakRule()
        {
            int count = 0;
            foreach (string path in ArtMaterials.AllPaths())
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                Assert.IsNotNull(m, path);
                Assert.AreEqual("Universal Render Pipeline/Lit", m.shader.name, path + " 셰이더 (분홍색 방지)");
                Assert.AreEqual(0f, m.GetFloat("_Metallic"), path + " 금속성 0 (환경 반사가 없는 장면)");
                Assert.AreEqual(0f, m.GetFloat("_SpecularHighlights"), path + " 스페큘러 끔");
                Color e = m.GetColor("_EmissionColor");
                Assert.LessOrEqual(e.maxColorComponent, 1.8f + 1e-4f, path + " 발광 피크 1.8 이하 (톤맵 없음)");
                count++;
            }
            Assert.AreEqual(15, count);
            Metric.Log("공유 재질: " + count + "종(공유 4 + 변형 11) 모두 URP Lit / 금속성 0 / 스페큘러 끔 / 발광 피크 1.8 이하");
        }

        [Test]
        public void TheFourSharedMaterials_KeepTheArtPaletteHues()
        {
            // 아트 common.py 의 COLORS (Blender 선형): Body (0.68, 0.76, 0.79) / Mech (0.045, 0.067, 0.09) / Accent (0.95, 0.24, 0.045) / Emissive (0.025, 0.8, 1).
            // 노출 배율(톤맵 없는 장면에서 흰색으로 날아가지 않게)만 곱하므로 선형 색의 채널 비율은 같다.
            AssertHue("Art_Body", new Vector3(0.68f, 0.76f, 0.79f));
            AssertHue("Art_Mech", new Vector3(0.045f, 0.067f, 0.09f));
            AssertHue("Art_Accent", new Vector3(0.95f, 0.24f, 0.045f));
            var emissive = AssetDatabase.LoadAssetAtPath<Material>(ArtMaterials.PathOfFile("Art_Emissive"));
            Color e = emissive.GetColor("_EmissionColor");
            Assert.Greater(e.b, e.g, "발광 청록: 파랑 >= 초록");
            Assert.Greater(e.g, e.r * 10f, "발광 청록: 빨강은 거의 없다");
            Assert.AreEqual(1.45f, e.maxColorComponent, 1e-3f, "발광 피크 1.45");
            Metric.Log("공유 재질 색조: Body/Mech/Accent 의 선형 채널 비율이 아트 팔레트와 같고, Emissive 발광은 청록 피크 " + e.maxColorComponent.ToString("F2"));
        }

        static void AssertHue(string file, Vector3 blenderLinear)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(ArtMaterials.PathOfFile(file));
            Color lin = m.GetColor("_BaseColor").linear;
            float scale = lin.maxColorComponent / Mathf.Max(blenderLinear.x, Mathf.Max(blenderLinear.y, blenderLinear.z));
            Assert.AreEqual(blenderLinear.x * scale, lin.r, 0.005f, file + " R");
            Assert.AreEqual(blenderLinear.y * scale, lin.g, 0.005f, file + " G");
            Assert.AreEqual(blenderLinear.z * scale, lin.b, 0.005f, file + " B");
        }

        [Test]
        public void EveryModel_HasTheSizeOfTheArtManifest_InUnityAxes()
        {
            double worst = 0.0;
            string worstName = "";
            foreach (string model in AllModels())
            {
                var info = ArtModelInspector.Inspect(model);
                Assert.IsTrue(info.HasBounds, model);
                Vector3 s = info.Bounds.size;
                Vector3 expected = BlenderSize[model];                // Blender (X, Y, Z)
                Vector3 unity = new Vector3(expected.x, expected.z, expected.y);   // Unity (X, Y = 높이, Z = 앞뒤)
                for (int axis = 0; axis < 3; axis++)
                {
                    double err = System.Math.Abs(s[axis] - unity[axis]);
                    double tol = 0.015 * unity[axis] + 0.005;
                    Assert.LessOrEqual(err, tol, model + " 축 " + axis + ": Unity " + s[axis].ToString("F3") + " 대 manifest " + unity[axis].ToString("F3"));
                    double rel = unity[axis] > 0.0 ? err / unity[axis] : 0.0;
                    if (rel > worst) { worst = rel; worstName = model + " 축 " + axis; }
                }
            }
            Metric.Log("모델 크기: 30종 x 3축이 manifest 와 최대 " + (worst * 100.0).ToString("F3") + "% 차이 (" + worstName + ", 허용 1.5%)");
        }

        [Test]
        public void EveryModel_HasItsNamedNodes_RotatingPartsAndSockets()
        {
            int nodes = 0;
            foreach (string model in AllModels())
            {
                GameObject asset = ArtModelInspector.Load(model);
                foreach (string node in RequiredNodes(model))
                {
                    Assert.IsNotNull(ArtModelInspector.FindNode(asset.transform, node), model + " 에 노드 " + node + " 가 없다");
                    nodes++;
                }
            }
            Metric.Log("노드/소켓: 필요한 이름 있는 노드 " + nodes + "개를 30종 모델 안에서 모두 찾았다 (루트 · Yaw/Pitch · Dish · Drill/Gear/Piston/Slider · Socket_*)");
        }

        [Test]
        public void TheImportedRootRotation_IsTheFbxAxisConversion_NotZero()
        {
            // 핸드오프 4장: Unity 가 FBX 좌표 변환을 모델 루트 X=270°(-90°)로 나타낸다. 0 으로 바꾸면 방향이 틀어지므로 건드리지 않고, 게임 쪽은 '회전 0 인 부모 > 모델' 로 감싼다.
            foreach (string model in new[] { "Turret", "Extractor_Lv1", "Meteor_Small_01", "Player", "Radar" })
            {
                GameObject asset = ArtModelInspector.Load(model);
                Transform root = ArtModelInspector.FindNode(asset.transform, model + "_Root");
                Assert.AreEqual(0f, Quaternion.Angle(Quaternion.Euler(-90f, 0f, 0f), root.localRotation), 0.1f, model + " 루트 회전은 X=-90°");
                Assert.AreEqual(Quaternion.identity, asset.transform.localRotation, model + " 에셋 루트는 회전 0");
            }
        }

        static Vector3 WorldDir(string model, string node, Vector3 local)
        {
            GameObject asset = ArtModelInspector.Load(model);
            Transform t = ArtModelInspector.FindNode(asset.transform, node);
            Assert.IsNotNull(t, model + "/" + node);
            return t.TransformDirection(local);
        }

        [Test]
        public void TheNodeAxes_FollowTheHandoff_YawAndSpinAreLocalZ_PitchAndDishAreLocalX_SocketsPointFront()
        {
            // 핸드오프 4장: Yaw / Radar_Dish / Drill / Gear / AuxDrill 은 로컬 Z, Pitch 와 송수신기 Dish 는 로컬 X 로 회전하고, Piston 슬라이더는 로컬 Z 로 왕복한다.
            // 모델을 회전 0 으로 놓았을 때(에셋 루트 = 월드) 로컬 Z 는 위(+Y), 로컬 X 는 오른쪽(+X). 실제 제어 코드는 이 값에 기대지 않고 가져온 노드의 실제 축을 (건물 위쪽 / 소켓 앞쪽으로) 다시 구한다.
            var spin = new List<(string model, string node)>
            {
                ("Turret", "Turret_Yaw"), ("MissileLauncher", "MissileLauncher_Yaw"), ("Laser", "Laser_Yaw"), ("Radar", "Radar_Dish"),
                ("InterplanetaryTransmitter", "InterplanetaryTransmitter_Yaw"), ("InterplanetaryReceiver", "InterplanetaryReceiver_Yaw"),
            };
            foreach (string lv in new[] { "Extractor_Lv1", "Extractor_Lv2", "Extractor_Lv3", "Extractor_Lv4", "Extractor_Lv5" })
            {
                spin.Add((lv, lv + "_Drill"));
                spin.Add((lv, lv + "_Gear"));
                spin.Add((lv, lv + "_Piston_01_Slider"));
            }
            spin.Add(("Extractor_Lv5", "Extractor_Lv5_AuxDrill_01"));
            spin.Add(("Extractor_Lv5", "Extractor_Lv5_AuxDrill_02"));
            foreach ((string model, string node) in spin)
            {
                Assert.Greater(Vector3.Dot(WorldDir(model, node, Vector3.forward), Vector3.up), 0.999f, model + "/" + node + " 로컬 Z 가 위쪽 (회전축)");
            }
            foreach ((string model, string node) in new[] { ("Turret", "Turret_Pitch"), ("MissileLauncher", "MissileLauncher_Pitch"), ("Laser", "Laser_Pitch"),
                ("InterplanetaryTransmitter", "InterplanetaryTransmitter_Dish"), ("InterplanetaryReceiver", "InterplanetaryReceiver_Dish") })
            {
                Assert.Greater(Vector3.Dot(WorldDir(model, node, Vector3.right), Vector3.right), 0.999f, model + "/" + node + " 로컬 X 가 오른쪽 (경사 회전축)");
            }

            // 소켓: 로컬 +Z 가 발사/빔 방향(모델 앞 = +Z). 미사일의 Socket_Exhaust 는 배기 방향(뒤 = -Z)
            var fronts = new List<(string model, string node)>
            {
                ("Turret", "Socket_Muzzle_01"), ("Turret", "Socket_Muzzle_02"), ("Laser", "Socket_Beam"),
                ("MissileLauncher", "Socket_Missile_01"), ("MissileLauncher", "Socket_Missile_02"), ("MissileLauncher", "Socket_Missile_03"), ("MissileLauncher", "Socket_Missile_04"),
                ("InterplanetaryTransmitter", "Socket_Beam"), ("InterplanetaryReceiver", "Socket_Beam"), ("Pistol", "Socket_Muzzle"),
            };
            foreach ((string model, string node) in fronts)
            {
                Assert.Greater(Vector3.Dot(WorldDir(model, node, Vector3.forward), Vector3.forward), 0.999f, model + "/" + node + " 의 앞쪽(+Z)이 모델 앞쪽");
            }
            Assert.Greater(Vector3.Dot(WorldDir("Missile", "Socket_Exhaust", Vector3.forward), Vector3.back), 0.999f, "미사일 Socket_Exhaust 는 뒤쪽을 본다 (배기 방향)");
            Metric.Log("노드 축: 회전 부품 " + (spin.Count + 5) + "개의 로컬 축과 소켓 " + (fronts.Count + 1) + "개의 앞쪽 방향이 핸드오프 4장대로다 (Yaw/Drill/Gear/Slider 로컬 Z = 위, Pitch/Dish 로컬 X = 오른쪽, 소켓 로컬 +Z = 발사 방향)");
        }

        [Test]
        public void ThePowerSockets_ExistOnThe13PoweredBuildings_AtTerminalHeight_PointingOutward_AsFixedChildrenOfTheRoot()
        {
            // 3차 1단계: 아트 핸드오프 "전원 단자 13개" - 각 모델 Root 의 고정 자식 Socket_Power, 높이 1.5~2.5m, 로컬 +Z(= socket.forward)가 바깥(= 모델 앞쪽 Unity +Z).
            Assert.AreEqual(13, ArtModels.PowerSocketModels.Length);
            Assert.AreEqual(13, ArtModels.PowerSocketModels.Distinct().Count());
            var lines = new List<string>();
            foreach (string model in ArtModels.PowerSocketModels)
            {
                GameObject asset = ArtModelInspector.Load(model);
                Transform socket = ArtModelInspector.FindNode(asset.transform, "Socket_Power");
                Assert.IsNotNull(socket, model + " 에 Socket_Power 가 없다");
                Assert.AreEqual(model + "_Root", socket.parent.name, model + ": 전원 단자는 모델 루트의 고정 자식 (Yaw / Pitch / 접시의 자식이 아니다)");
                Assert.That(socket.position.y, Is.InRange(1.5f, 2.5f), model + " 단자 높이");
                Assert.Greater(Vector3.Dot(socket.forward, Vector3.forward), 0.999f, model + ": 로컬 +Z(socket.forward)가 건물 바깥");
                lines.Add(model + " " + socket.position.y.ToString("F3") + "m");
            }
            foreach (string model in ArtModels.All.Except(ArtModels.PowerSocketModels))
            {
                Assert.IsNull(ArtModelInspector.FindNode(ArtModelInspector.Load(model).transform, "Socket_Power"), model + " 은 전원 단자가 없는 모델");
            }
            Metric.Log("전원 단자: Socket_Power " + ArtModels.PowerSocketModels.Length + "개 (모델 루트의 고정 자식, socket.forward = 건물 바깥) 높이 " + string.Join(", ", lines));
        }

        [Test]
        public void ThePostprocessor_ReappliesTheRules_WhenAnFbxIsReimportedOrReplacedByTheArtSide()
        {
            // 사용자 지시: AssetPostprocessor 로 가져오기 설정을 자동 적용해, 나중에 FBX 를 교체해도 설정이 유지되게 한다.
            // 폴더에 같은 규칙의 임시 FBX(권총 복사본)를 두고 (1) 인스펙터에서 규칙과 다르게 바꾼 뒤 다시 가져오기 (2) 아트 쪽이 같은 이름의 FBX 파일을 새로 덮어쓰기를 흉내 낸다.
            string source = ArtModels.PathOf("Pistol");
            string probe = ArtModels.ModelDir + "/ZZ_PostprocessProbe.fbx";
            string projectRoot = Directory.GetCurrentDirectory();
            try
            {
                Assert.IsTrue(AssetDatabase.CopyAsset(source, probe), "임시 FBX 복사");
                var mi = (ModelImporter)AssetImporter.GetAtPath(probe);
                mi.globalScale = 3f;
                mi.bakeAxisConversion = true;
                mi.importAnimation = true;
                mi.animationType = ModelImporterAnimationType.Generic;
                mi.SaveAndReimport();

                mi = (ModelImporter)AssetImporter.GetAtPath(probe);
                Assert.IsEmpty(ArtModels.CheckImporterSettings(mi), "인스펙터에서 규칙을 어긋나게 바꿔도 다시 가져오면 규칙으로 돌아온다");
                Assert.AreEqual(4, mi.GetExternalObjectMap().Count, "재질 재매핑 4개(슬롯 이름)가 다시 걸린다");

                // 아트 쪽이 FBX 를 새로 만들어 덮어쓴다 (같은 이름, 내용이 바뀐 파일)
                File.Copy(Path.Combine(projectRoot, ArtModels.PathOf("Laser")), Path.Combine(projectRoot, probe), true);
                AssetDatabase.ImportAsset(probe, ImportAssetOptions.ForceUpdate);
                mi = (ModelImporter)AssetImporter.GetAtPath(probe);
                Assert.IsEmpty(ArtModels.CheckImporterSettings(mi), "FBX 를 교체한 뒤에도 규칙");
                var swapped = AssetDatabase.LoadAssetAtPath<GameObject>(probe);
                Assert.IsNotNull(ArtModelInspector.FindNode(swapped.transform, "Laser_Yaw"), "교체한 파일의 내용이 가져와졌다");
                foreach (Renderer r in swapped.GetComponentsInChildren<Renderer>(true))
                {
                    foreach (Material m in r.sharedMaterials)
                    {
                        Assert.IsTrue(AssetDatabase.GetAssetPath(m).StartsWith(ArtModels.MaterialDir), "교체한 파일도 슬롯 이름으로 공유 재질에 연결된다: " + m.name);
                    }
                }
                Metric.Log("가져오기 규칙 유지: 인스펙터에서 어긋나게 바꾼 FBX 와 새 내용으로 덮어쓴 FBX 가 다시 가져올 때 같은 규칙(Scale 1 / Bake Axis OFF / 애니메이션 OFF / Rig None)과 재질 재매핑 4개로 돌아온다");
            }
            finally
            {
                AssetDatabase.DeleteAsset(probe);
            }
        }

        [Test]
        public void ThePlayer_HasAValidHumanoidAvatar_WithTheChestBoneMapped()
        {
            string path = ArtModels.PathOf("Player");
            Avatar avatar = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Avatar>().FirstOrDefault();
            Assert.IsNotNull(avatar, "Player 에 Avatar 가 있다");
            Assert.IsTrue(avatar.isValid, "Avatar.isValid");
            Assert.IsTrue(avatar.isHuman, "Avatar.isHuman");

            var mi = (ModelImporter)AssetImporter.GetAtPath(path);
            HumanBone chest = mi.humanDescription.human.FirstOrDefault(b => b.humanName == "Chest");
            Assert.AreEqual("Chest", chest.boneName, "Chest 뼈 수동 연결 (자동 매핑은 선택 뼈 Chest 를 잡지 않는다)");
            int mapped = mi.humanDescription.human.Length;
            Assert.GreaterOrEqual(mapped, 49, "필수 뼈 + 손가락 + Chest");
            Metric.Log("Player Avatar: isValid=" + avatar.isValid + " isHuman=" + avatar.isHuman + ", 매핑된 사람 뼈 " + mapped + "개 (Chest -> " + chest.boneName + " 포함)");
        }
    }
}
