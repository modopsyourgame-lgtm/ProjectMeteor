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
    /// 에셋 연결 1단계(3차 2단계에서 우주선이 더해져 33종): 아트(MeteorArt) 모델 33종의 가져오기 규칙 검증 (Scale Factor 1 / Bake Axis Conversion OFF / 애니메이션 OFF / Player 만 Humanoid / 공유 재질 4종 자동 연결 / 크기 / 노드 / 소켓).
    /// 크기와 노드 목록은 아트 쪽 manifest(<c>C:\Unity\MeteorArt\manifests</c>)의 값을 옮겨 적은 것이다 (테스트가 프로젝트 밖 폴더를 읽지 않게).
    /// 3차 2단계: Spaceship 이 31번째 모델로 들어왔다 - 이 모델만 탄젠트를 계산하고 PBR 텍스처 6장(가져오기 규칙)과 전용 재질 4종(Art_Ship_*)을 쓴다. Rocket 은 연결하지 않는다.
    /// 3차 3단계: 전선 기둥 등급을 가르는 Accent 변형 재질 2종(Art_Accent_Mk2 · Art_Accent_Mk3)이 공유/변형 재질 목록에 더해졌다 (15 -> 17종). 모델 파일의 재질 연결(슬롯 이름 -> 공유 재질)은 그대로다.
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
            { "NukeSilo", new Vector3(10f, 10f, 19f) }, { "NukeMissile", new Vector3(.8f, 6f, .8f) },
            { "Spaceship", new Vector3(10.000f, 14.000f, 4.500f) },   // 3차 2단계: 길이 14m x 폭 10m x 착륙 다리를 펼친 높이 4.5m (manifest dimensions)
        };

        /// <summary>Spaceship 에 있어야 하는 노드 (Spaceship_Root 는 모델 공통 규칙으로 따로 더한다): 착륙 다리 셋(독립 힌지) + 탑승 · 조종석 · 배기 둘 · 무장 둘 소켓</summary>
        static readonly string[] SpaceshipNodes =
        {
            "Spaceship_Gear_01", "Spaceship_Gear_02", "Spaceship_Gear_03",
            "Socket_Board", "Socket_Cockpit", "Socket_Exhaust_01", "Socket_Exhaust_02", "Socket_Weapon_01", "Socket_Weapon_02",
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
                case "Missile": case "NukeMissile": yield return "Socket_Exhaust"; break;
                case "NukeSilo": yield return "NukeSilo_Hatch_L"; yield return "NukeSilo_Hatch_R"; yield return "Socket_Launch"; break;
                case "InterplanetaryTransmitter": yield return "InterplanetaryTransmitter_Yaw"; yield return "InterplanetaryTransmitter_Dish"; yield return "Socket_Beam"; break;
                case "InterplanetaryReceiver": yield return "InterplanetaryReceiver_Yaw"; yield return "InterplanetaryReceiver_Dish"; yield return "Socket_Beam"; break;
                case "PowerTower": yield return "Socket_Wire"; break;
                case "WirePole": yield return "Socket_Wire"; break;
                case "Pistol": foreach (string n in new[] { "Pistol_Slide", "Pistol_Trigger", "Socket_Muzzle", "Socket_Grip" }) yield return n; break;
                case "LaunchPad": foreach (string n in new[] { "LaunchPad_Clamp1", "LaunchPad_Clamp2", "LaunchPad_Clamp3", "LaunchPad_Clamp4" }) yield return n; break;
                case "Spaceship": foreach (string n in SpaceshipNodes) yield return n; break;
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
        public void TheThirtyOneModels_ExistInTheModelFolder_SpaceshipIsConnected_AndRocketIsNot()
        {
            Assert.AreEqual(33, ArtModels.All.Length);
            Assert.AreEqual(33, ArtModels.All.Distinct().Count(), "모델 이름 중복 없음");
            foreach (string model in ArtModels.All)
            {
                Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<GameObject>(ArtModels.PathOf(model)), model + " FBX 가 모델 폴더에 있다");
            }
            // 3차 2단계: Spaceship 을 복사해 연결했다. Rocket 은 우주선으로 교체됐으므로 복사도 연결도 하지 않는다
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<Object>(ArtModels.ModelDir + "/Spaceship.fbx"), "Spaceship 은 복사해 연결했다");
            Assert.IsTrue(ArtModels.All.Contains("Spaceship"));
            Assert.IsNull(AssetDatabase.LoadAssetAtPath<Object>(ArtModels.ModelDir + "/Rocket.fbx"), "Rocket 은 복사하지 않는다");
            Assert.IsFalse(ArtModels.All.Contains("Rocket"));
            int fbxInFolder = AssetDatabase.FindAssets("t:Model", new[] { ArtModels.ModelDir }).Length;
            Assert.AreEqual(33, fbxInFolder, "폴더 안 모델은 정확히 33종");
            Metric.Log("아트 모델 33종 연결: 폴더 안 FBX " + fbxInFolder + "개, Spaceship 있음 / Rocket 없음");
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
                // 3차 2단계: 노멀 맵을 쓰는 Spaceship 만 탄젠트를 계산한다 (MikkTSpace = Blender 가 노멀 맵을 구운 탄젠트 공간). 나머지는 텍스처가 없어 탄젠트 없음
                ModelImporterTangents expectedTangents = model == "Spaceship" ? ModelImporterTangents.CalculateMikk : ModelImporterTangents.None;
                Assert.AreEqual(expectedTangents, mi.importTangents, model + " 탄젠트");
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
            Metric.Log("가져오기 설정: 33종 모두 Scale Factor 1 / Bake Axis Conversion OFF / 애니메이션 OFF, Humanoid 1종(Player) + Rig None 30종, 탄젠트는 Spaceship 만 MikkTSpace 계산(나머지 30종 없음)");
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
            Metric.Log("재질 연결: 렌더러 " + renderers + "개 / 슬롯 " + slots + "개 모두 공유 재질 (임베디드 · 빈 슬롯 0; Spaceship 은 전용 PBR 재질 Art_Ship_*)");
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
            Assert.AreEqual(17, count, "공유 4 + 변형 11 + 전선 기둥 등급 Accent 변형 2 (3차 3단계: Art_Accent_Mk2 · Art_Accent_Mk3)");
            Metric.Log("공유 재질: " + count + "종(공유 4 + 변형 11 + 전선 기둥 Accent 변형 2) 모두 URP Lit / 금속성 0 / 스페큘러 끔 / 발광 피크 1.8 이하");
        }

        [Test]
        public void ThePoleAccentVariants_AreMatteLitMaterialsInAmberAndBlue_DistinctFromTheOrangeAccent_AndKeepTheExposureStyleAndTheEmissionRule()
        {
            // 3차 3단계: 전선 기둥 Mk1 / Mk2 / Mk3 는 같은 WirePole 모델이라 Accent 슬롯(꼭대기 접점)의 색만 다르다. Mk1 = 공유 Art_Accent (주황빨강), Mk2 = 호박/금색, Mk3 = 파랑.
            Assert.AreEqual("Art_Accent", ArtMaterials.PoleAccentFile(1), "Mk1 은 공유 Accent 그대로");
            Assert.AreEqual("Art_Accent_Mk2", ArtMaterials.PoleAccentFile(2));
            Assert.AreEqual("Art_Accent_Mk3", ArtMaterials.PoleAccentFile(3));
            var all = new HashSet<string>(ArtMaterials.AllPaths());
            var hsv = new Vector3[3];
            var gamma = new Color[3];
            float linearPeak = 0f;
            for (int tier = 1; tier <= 3; tier++)
            {
                string path = ArtMaterials.PathOfFile(ArtMaterials.PoleAccentFile(tier));
                Assert.IsTrue(all.Contains(path), path + ": 공유/변형 재질 목록(AllPaths)에 들어 있다 (EnsureAll 이 만든다)");
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                Assert.IsNotNull(m, path);
                Assert.AreSame(m, ArtMaterials.LoadPoleAccent(tier), "등급 " + tier + " 의 Accent 재질 에셋");
                Assert.AreEqual("Universal Render Pipeline/Lit", m.shader.name, path + " 셰이더 (분홍색 방지)");
                Assert.AreEqual(0f, m.GetFloat("_Metallic"), path + " 금속성 0");
                Assert.AreEqual(0f, m.GetFloat("_SpecularHighlights"), path + " 스페큘러 끔");
                Assert.AreEqual(0f, m.GetColor("_EmissionColor").maxColorComponent, 1e-6f, path + ": Art_Accent 처럼 발광 없음");
                Assert.LessOrEqual(m.GetColor("_EmissionColor").maxColorComponent, 1.8f + 1e-4f, path + " 발광 피크 1.8 이하 (톤맵 없음)");
                gamma[tier - 1] = m.GetColor("_BaseColor");
                Color.RGBToHSV(gamma[tier - 1], out float h, out float s, out float v);
                hsv[tier - 1] = new Vector3(h * 360f, s, v);
                Assert.GreaterOrEqual(s, 0.5f, path + ": 채도가 높다 (읽히는 색)");
                Assert.GreaterOrEqual(v, 0.4f, path + ": 너무 어둡지 않다");
                if (tier == 1) linearPeak = gamma[0].linear.maxColorComponent;
                else Assert.AreEqual(linearPeak, gamma[tier - 1].linear.maxColorComponent, 0.01f, path + ": Art_Accent 와 같은 노출 배율 (선형 최대 채널이 같다)");
            }
            Assert.That(hsv[1].x, Is.InRange(35f, 60f), "Mk2 호박/금색 색조 " + hsv[1].x);
            Assert.That(hsv[2].x, Is.InRange(200f, 235f), "Mk3 파랑 색조 (셰이더 오류의 마젠타와 구분) " + hsv[2].x);
            Assert.That(hsv[0].x, Is.InRange(5f, 30f), "Mk1(공유 Accent) 주황빨강 색조 " + hsv[0].x);
            Assert.GreaterOrEqual(hsv[1].x - hsv[0].x, 15f, "Mk1 과 Mk2 의 색조 차이");
            for (int a = 0; a < 3; a++)
            {
                for (int b = a + 1; b < 3; b++)
                {
                    float distance = Vector3.Distance(new Vector3(gamma[a].r, gamma[a].g, gamma[a].b), new Vector3(gamma[b].r, gamma[b].g, gamma[b].b));
                    Assert.GreaterOrEqual(distance, 0.15f, "Mk" + (a + 1) + " 과 Mk" + (b + 1) + " 의 화면 색 거리");
                }
            }
            Metric.Log("전선 기둥 Accent 색: Mk1 Art_Accent 색조 " + hsv[0].x.ToString("F0") + "도 / Mk2 Art_Accent_Mk2 호박·금색 " + hsv[1].x.ToString("F0") + "도 / Mk3 Art_Accent_Mk3 파랑 " + hsv[2].x.ToString("F0")
                + "도 (채도 " + hsv[0].y.ToString("F2") + "/" + hsv[1].y.ToString("F2") + "/" + hsv[2].y.ToString("F2") + "), 모두 URP Lit 무광 + 발광 없음, 선형 최대 채널 " + linearPeak.ToString("F3") + " 로 노출 배율이 같다");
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
            Metric.Log("모델 크기: 33종 x 3축이 manifest 와 최대 " + (worst * 100.0).ToString("F3") + "% 차이 (" + worstName + ", 허용 1.5%)");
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
            Metric.Log("노드/소켓: 필요한 이름 있는 노드 " + nodes + "개를 33종 모델 안에서 모두 찾았다 (루트 · Yaw/Pitch · Dish · Drill/Gear/Piston/Slider · Spaceship_Gear · Socket_*)");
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
            Assert.AreEqual(14, ArtModels.PowerSocketModels.Length);
            Assert.AreEqual(14, ArtModels.PowerSocketModels.Distinct().Count());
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

        // ── 3차 2단계: Spaceship (탄젠트 · 노드 · PBR 텍스처 · 전용 재질) ────────────────

        [Test]
        public void TheSpaceshipMeshes_HaveNormalsTangentsAndUvs_ForTheNormalMap_WhileTheTexturelessModelsStayWithoutTangents()
        {
            int meshes = 0;
            foreach (MeshFilter mf in ArtModelInspector.Load("Spaceship").GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = mf.sharedMesh;
                Assert.IsNotNull(mesh, mf.name + " 메시");
                Assert.IsTrue(mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Normal), mf.name + ": 법선");
                Assert.IsTrue(mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Tangent), mf.name + ": 탄젠트 (노멀 맵을 쓰는 모델은 계산한다)");
                Assert.IsTrue(mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0), mf.name + ": UV (아틀라스)");
                meshes++;
            }
            Assert.Greater(meshes, 50, "Spaceship 은 부품이 많다 (manifest 379개)");

            // 텍스처가 없는 모델은 탄젠트를 만들지 않는다 (가져오기 시간 · 메모리)
            foreach (string model in new[] { "Turret", "Radar", "LaunchPad" })
            {
                foreach (MeshFilter mf in ArtModelInspector.Load(model).GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.sharedMesh == null) continue;
                    Assert.IsFalse(mf.sharedMesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Tangent), model + "/" + mf.name + ": 텍스처가 없는 모델은 탄젠트가 없다");
                }
            }
            Metric.Log("Spaceship 메시: " + meshes + "개 모두 법선 · 탄젠트 · UV0 가 있다 (노멀 맵용 MikkTSpace). 텍스처가 없는 포탑 · 레이더 · 건조소는 탄젠트 없음");
        }

        [Test]
        public void TheSpaceshipNodes_FollowTheArtReport_GearsHingeOnLocalX_ExhaustPointsBack_WeaponsAndCockpitPointFront_BoardPointsAtTheHull()
        {
            // 아트 보고서(spaceship_validation.md)의 실제 Unity 값: 소켓 forward = Exhaust (0, 0, -1) / Weapon · Cockpit (0, 0, 1) / Board (-1, 0, 0). 모델을 회전 0 으로 놓았을 때(에셋 루트 = 월드).
            GameObject asset = ArtModelInspector.Load("Spaceship");
            Transform Node(string name)
            {
                Transform t = ArtModelInspector.FindNode(asset.transform, name);
                Assert.IsNotNull(t, "Spaceship/" + name);
                return t;
            }

            // 착륙 다리 셋: 각자 독립 힌지 노드이고 로컬 X 둘레로 접는다. 로컬 X 는 기체의 좌우 축이다 (부호는 FBX 왼손 좌표 변환에 따라 +- 라서 코드가 접히는 쪽을 정한다)
            foreach (string gear in new[] { "Spaceship_Gear_01", "Spaceship_Gear_02", "Spaceship_Gear_03" })
            {
                Transform g = Node(gear);
                Assert.Greater(Mathf.Abs(Vector3.Dot(g.TransformDirection(Vector3.right), Vector3.right)), 0.999f, gear + ": 힌지 축(로컬 X)이 기체의 좌우 축");
                Assert.AreEqual("Spaceship_Root", g.parent.name, gear + ": 모델 루트의 직계 자식 (서로 독립)");
                Assert.Greater(g.GetComponentsInChildren<MeshFilter>(true).Length, 5, gear + ": 다리 부품 메시가 노드 아래에 있다 (manifest 13개)");
            }

            foreach (string exhaust in new[] { "Socket_Exhaust_01", "Socket_Exhaust_02" })
            {
                Assert.Greater(Vector3.Dot(Node(exhaust).forward, Vector3.back), 0.999f, exhaust + ": 배기 방향(소켓 forward)은 뒤 -Z");
            }
            foreach (string front in new[] { "Socket_Weapon_01", "Socket_Weapon_02", "Socket_Cockpit" })
            {
                Assert.Greater(Vector3.Dot(Node(front).forward, Vector3.forward), 0.999f, front + ": 소켓 forward 는 기체 앞 +Z");
            }
            Transform board = Node("Socket_Board");
            Assert.Greater(Vector3.Dot(board.forward, Vector3.left), 0.999f, "Socket_Board forward 는 동체를 향한 -X (보고서)");
            Assert.Greater(board.position.x, 2f, "Socket_Board 는 기체 오른쪽 (+X)");

            // 위치 (manifest world_origin 을 Unity 축으로: 좌우 x 는 부호가 뒤집히므로 크기로 보고, 높이 y = Blender z, 앞뒤 z = -(Blender y))
            void ExpectAt(string name, float absX, float y, float z)
            {
                Vector3 p = Node(name).position;
                Assert.AreEqual(absX, Mathf.Abs(p.x), 0.02f, name + " 좌우 크기");
                Assert.AreEqual(y, p.y, 0.02f, name + " 높이");
                Assert.AreEqual(z, p.z, 0.02f, name + " 앞뒤 (+Z 가 앞)");
            }
            ExpectAt("Socket_Board", 2.8f, 0.2f, 1.25f);
            ExpectAt("Socket_Cockpit", 0f, 3.28f, 3.6f);
            ExpectAt("Socket_Weapon_01", 1.47f, 2.23f, 5.42f);
            ExpectAt("Socket_Weapon_02", 1.47f, 2.23f, 5.42f);
            ExpectAt("Socket_Exhaust_01", 2.65f, 2.52f, -7.01f);
            ExpectAt("Socket_Exhaust_02", 2.65f, 2.52f, -7.01f);
            ExpectAt("Spaceship_Gear_01", 0f, 1.78f, 3.75f);
            ExpectAt("Spaceship_Gear_02", 2.15f, 1.78f, -2.75f);
            ExpectAt("Spaceship_Gear_03", 2.15f, 1.78f, -2.75f);
            Assert.AreEqual(-Node("Socket_Weapon_01").position.x, Node("Socket_Weapon_02").position.x, 0.02f, "무장 소켓 둘은 좌우 대칭");
            Assert.AreEqual(-Node("Socket_Exhaust_01").position.x, Node("Socket_Exhaust_02").position.x, 0.02f, "배기 소켓 둘은 좌우 대칭");
            Metric.Log("Spaceship 노드 축: 착륙 다리 셋의 힌지 = 로컬 X(기체 좌우 축), 배기 소켓 forward = 뒤 -Z, 무장 · 조종석 소켓 forward = 앞 +Z, 탑승 소켓 forward = 동체 쪽 -X (기체 오른쪽 +2.8m, 지면 위 0.2m), 소켓 · 다리 위치가 manifest 와 2cm 안에서 같다");
        }

        [Test]
        public void TheSpaceshipTextures_UseThePbrImportSettings_SoEachMapIsReadInTheRightColourSpace()
        {
            Assert.AreEqual(6, ArtTextures.SpaceshipMaps.Length, "텍스처 6장");
            var lines = new List<string>();
            foreach (string map in ArtTextures.SpaceshipMaps)
            {
                string path = ArtTextures.PathOf(map);
                var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                Assert.IsNotNull(ti, path + " 텍스처가 있다");
                Assert.IsEmpty(ArtTextures.CheckImporterSettings(ti), path + " 가져오기 설정");
                Assert.AreEqual(2048, ti.maxTextureSize, path + " 최대 크기 2048");
                Assert.AreEqual(TextureImporterCompression.Compressed, ti.textureCompression, path + " 압축 = 보통 품질");
                Assert.IsFalse(ti.alphaIsTransparency, path + " 알파는 투명도가 아니다");
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                Assert.IsNotNull(tex, path);
                Assert.AreEqual(2048, tex.width, path + " 가로");
                Assert.AreEqual(2048, tex.height, path + " 세로");

                switch (map)
                {
                    case "BaseColor":
                    case "Emission":
                        Assert.AreEqual(TextureImporterType.Default, ti.textureType, path);
                        Assert.IsTrue(ti.sRGBTexture, path + ": 색 텍스처는 sRGB");
                        Assert.IsTrue(ti.mipmapEnabled, path + ": 밉맵");
                        break;
                    case "Normal":
                        Assert.AreEqual(TextureImporterType.NormalMap, ti.textureType, path + ": Normal Map 으로 가져온다");
                        Assert.IsTrue(ti.mipmapEnabled, path + ": 밉맵");
                        break;
                    case "MetallicSmoothness":
                        Assert.AreEqual(TextureImporterType.Default, ti.textureType, path);
                        Assert.IsFalse(ti.sRGBTexture, path + ": sRGB 끔 (R = 금속성, A = 매끄러움은 색이 아니다)");
                        Assert.AreEqual(TextureImporterAlphaSource.FromInput, ti.alphaSource, path + ": A 채널(매끄러움)을 살린다");
                        Assert.IsTrue(ti.mipmapEnabled, path + ": 밉맵");
                        break;
                    case "Roughness":
                    case "Metallic":
                        Assert.AreEqual(TextureImporterType.Default, ti.textureType, path);
                        Assert.IsFalse(ti.sRGBTexture, path + ": DCC 전용 단독 맵은 선형(sRGB 끔)");
                        Assert.IsFalse(ti.mipmapEnabled, path + ": DCC 전용 단독 맵은 밉맵이 필요 없다");
                        break;
                    default:
                        Assert.Fail("알 수 없는 맵 이름: " + map);
                        break;
                }
                lines.Add(map + " " + ti.textureType + (ti.sRGBTexture ? " sRGB" : " 선형") + (ti.mipmapEnabled ? " 밉맵" : " 밉맵없음"));
            }
            Metric.Log("우주선 텍스처 6장 (2048x2048, 최대 크기 2048, 보통 품질 압축): " + string.Join(" / ", lines));
        }

        [Test]
        public void TheTexturePostprocessor_ReappliesTheRules_WhenATextureIsReimportedOrReplacedByTheArtSide()
        {
            // 모델(FBX)과 같은 방식: 폴더에 규칙 이름(마지막 밑줄 뒤 = Emission)을 가진 임시 PNG 를 두고 (1) 인스펙터에서 규칙과 다르게 바꾼 뒤 다시 가져오기 (2) 아트 쪽이 같은 이름의 PNG 를 새로 덮어쓰기를 흉내 낸다.
            string source = ArtTextures.PathOf(ArtTextures.Emission);   // 가장 작은 맵 (약 110KB)
            string probe = ArtTextures.SpaceshipDir + "/ZZ_Probe_" + ArtTextures.Emission + ".png";
            string projectRoot = Directory.GetCurrentDirectory();
            try
            {
                Assert.IsTrue(AssetDatabase.CopyAsset(source, probe), "임시 텍스처 복사");
                var ti = (TextureImporter)AssetImporter.GetAtPath(probe);
                Assert.IsEmpty(ArtTextures.CheckImporterSettings(ti), "복사본도 규칙대로 가져와진다");

                ti.textureType = TextureImporterType.NormalMap;
                ti.sRGBTexture = false;
                ti.alphaSource = TextureImporterAlphaSource.FromInput;
                ti.mipmapEnabled = false;
                ti.maxTextureSize = 256;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.SaveAndReimport();

                ti = (TextureImporter)AssetImporter.GetAtPath(probe);
                Assert.IsEmpty(ArtTextures.CheckImporterSettings(ti), "인스펙터에서 규칙을 어긋나게 바꿔도 다시 가져오면 규칙으로 돌아온다");
                Assert.AreEqual(TextureImporterType.Default, ti.textureType, "Emission 은 색 텍스처 (Normal Map 이 아니다)");
                Assert.IsTrue(ti.sRGBTexture, "Emission 은 sRGB");

                // 아트 쪽이 PNG 를 새로 만들어 덮어쓴다 (같은 이름, 내용이 바뀐 파일)
                File.Copy(Path.Combine(projectRoot, ArtTextures.PathOf(ArtTextures.Normal)), Path.Combine(projectRoot, probe), true);
                AssetDatabase.ImportAsset(probe, ImportAssetOptions.ForceUpdate);
                ti = (TextureImporter)AssetImporter.GetAtPath(probe);
                Assert.IsEmpty(ArtTextures.CheckImporterSettings(ti), "PNG 를 교체한 뒤에도 규칙");
                Metric.Log("텍스처 가져오기 규칙 유지: 인스펙터에서 어긋나게 바꾼 PNG 와 새 내용으로 덮어쓴 PNG 가 다시 가져올 때 같은 규칙(종류 · sRGB · 밉맵 · 최대 크기 2048 · 압축)으로 돌아온다");
            }
            finally
            {
                AssetDatabase.DeleteAsset(probe);
            }
        }

        [Test]
        public void TheShipMaterials_AreFourUrpLitPbrMaterials_SharingTheAtlas_WithWhiteBaseColor_AndTheEmissionMapOnlyOnEmissive()
        {
            string[] paths = ArtMaterials.ShipPaths().ToArray();
            Assert.AreEqual(4, paths.Length, "우주선 재질은 슬롯마다 하나, 4종");
            Assert.AreEqual(4, paths.Distinct().Count());
            Assert.AreEqual("Ship", ArtMaterials.SetOf("Spaceship"), "Spaceship 은 전용 재질 세트");
            foreach (string slot in ArtMaterials.Slots)
            {
                Assert.AreEqual("Art_Ship_" + slot, ArtMaterials.FileFor(ArtMaterials.SetOf("Spaceship"), slot), "슬롯 " + slot + " -> Art_Ship_" + slot);
            }
            var matte = new HashSet<string>(ArtMaterials.AllPaths());
            Assert.AreEqual(17, matte.Count, "공유/변형 무광 재질 17종(15종 + 3차 3단계의 전선 기둥 Accent 변형 2종)은 우주선 재질과 따로다");

            string emissivePath = ArtMaterials.PathOfFile("Art_Ship_Emissive");
            foreach (string path in paths)
            {
                Assert.IsFalse(matte.Contains(path), path + ": 공유/변형 17종과 따로 있다");
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                Assert.IsNotNull(m, path);
                Assert.AreEqual("Universal Render Pipeline/Lit", m.shader.name, path + " 셰이더 (분홍색 방지)");

                // 네 재질 모두: 흰색 기본 색 + 같은 UV 아틀라스 (기본 색 · 노멀 · 금속성+매끄러움)
                Color baseColor = m.GetColor("_BaseColor");
                Assert.AreEqual(1f, baseColor.r, 1e-4f, path + " 기본 색 R - 흰색 (슬롯 색을 다시 곱하지 않는다)");
                Assert.AreEqual(1f, baseColor.g, 1e-4f, path + " 기본 색 G");
                Assert.AreEqual(1f, baseColor.b, 1e-4f, path + " 기본 색 B");
                Assert.AreEqual(ArtTextures.PathOf("BaseColor"), AssetDatabase.GetAssetPath(m.GetTexture("_BaseMap")), path + " 기본 색 맵");
                Assert.AreEqual(ArtTextures.PathOf("Normal"), AssetDatabase.GetAssetPath(m.GetTexture("_BumpMap")), path + " 노멀 맵");
                Assert.AreEqual(ArtTextures.PathOf("MetallicSmoothness"), AssetDatabase.GetAssetPath(m.GetTexture("_MetallicGlossMap")), path + " 금속성 + 매끄러움 맵 (R 금속성 / A 매끄러움)");
                Assert.IsTrue(m.IsKeywordEnabled("_NORMALMAP"), path + " 노멀 맵 키워드");
                Assert.IsTrue(m.IsKeywordEnabled("_METALLICSPECGLOSSMAP"), path + " 금속성 맵 키워드");
                Assert.IsFalse(m.IsKeywordEnabled("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A"), path + ": 매끄러움은 기본 색 알파가 아니라 금속성 맵의 알파");
                Assert.AreEqual(0f, m.GetFloat("_SmoothnessTextureChannel"), path + " 매끄러움 출처 = 금속성 맵 알파");
                Assert.AreEqual(1f, m.GetFloat("_Smoothness"), 1e-4f, path + " 스무스니스 배율 1");
                Assert.AreEqual(1f, m.GetFloat("_BumpScale"), 1e-4f, path + " 노멀 세기 1");
                Assert.AreEqual(ArtMaterials.ShipSpecularHighlights ? 1f : 0f, m.GetFloat("_SpecularHighlights"), path + " 스페큘러 하이라이트 (ArtMaterials.ShipSpecularHighlights)");
                Assert.AreEqual(ArtMaterials.ShipEnvironmentReflections ? 1f : 0f, m.GetFloat("_EnvironmentReflections"), path + " 환경 반사 (ArtMaterials.ShipEnvironmentReflections)");

                // 발광 맵은 Emissive 에만, 발광 색 = 흰색 x 피크 (1.8 이하 - 프로젝트 규칙), 나머지 셋은 발광 끔
                Color emission = m.GetColor("_EmissionColor");
                if (path == emissivePath)
                {
                    Assert.AreEqual(ArtTextures.PathOf("Emission"), AssetDatabase.GetAssetPath(m.GetTexture("_EmissionMap")), path + " 발광 맵");
                    Assert.IsTrue(m.IsKeywordEnabled("_EMISSION"), path + " 발광 켬");
                    Assert.AreEqual(ArtMaterials.ShipEmissionPeak, emission.maxColorComponent, 1e-3f, path + " 발광 피크 = ArtMaterials.ShipEmissionPeak (사용자 지시 1.45)");
                    Assert.AreEqual(emission.r, emission.g, 1e-4f, path + " 발광 색은 흰색 (R = G)");
                    Assert.AreEqual(emission.r, emission.b, 1e-4f, path + " 발광 색은 흰색 (R = B)");
                }
                else
                {
                    Assert.IsNull(m.GetTexture("_EmissionMap"), path + ": 발광 맵은 Emissive 에만");
                    Assert.IsFalse(m.IsKeywordEnabled("_EMISSION"), path + " 발광 끔");
                    Assert.AreEqual(0f, emission.maxColorComponent, 1e-6f, path + " 발광 색 검정");
                }
                Assert.LessOrEqual(emission.maxColorComponent, 1.8f + 1e-4f, path + " 발광 피크 1.8 이하 (톤맵 없음)");
            }
            Metric.Log("우주선 재질: Art_Ship_Body / Mech / Accent / Emissive 4종 모두 URP Lit, 흰색 기본 색 + 같은 아틀라스(기본 색 · 노멀 · 금속성+매끄러움 스무스니스 배율 1), 발광 맵은 Emissive 에만 (흰색 x 1.45), 스페큘러 "
                + (ArtMaterials.ShipSpecularHighlights ? "켬" : "끔") + " / 환경 반사 " + (ArtMaterials.ShipEnvironmentReflections ? "켬" : "끔"));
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
