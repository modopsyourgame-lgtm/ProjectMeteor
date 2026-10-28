using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ProjectMeteor.EditorTools
{
    /// <summary>
    /// 아트(MeteorArt) 모델 연결 (에셋 연결 1단계): 가져올 모델 목록과 가져오기 설정.
    /// 모델 FBX 는 <c>Assets/Art/Models/</c> 에 복사해 둔다 (원본 <c>C:\Unity\MeteorArt</c> 는 읽기 전용). 이 폴더의 FBX 는 <see cref="ArtModelPostprocessor"/> 가 가져올 때마다 같은 설정을 다시 적용하므로,
    /// 아트 쪽이 같은 이름의 FBX 를 새로 만들어 덮어써도(Codex 가 모델을 고치는 경우) 설정과 재질 연결이 유지된다.
    /// 규칙의 출처는 <c>C:\Unity\MeteorArt\CLAUDE_HANDOFF.md</c> 4장 (단위 1 unit = 1 m, Blender Z-up / -Y front 원본을 Y-up 으로 내보냄, Bake Axis Conversion 은 끈다 -
    /// 켜면 앞쪽 방향이 바뀐다. Unity 가 FBX 좌표 변환을 모델 루트 X=270° 로 나타내는 것은 정상이고 0 으로 되돌리면 방향이 틀어진다).
    /// 3차 2단계: Spaceship(PBR 텍스처 + 노멀 맵)이 31번째 모델로 들어왔다. 이 모델만 탄젠트를 계산하고(<see cref="UsesNormalMap"/>), 재질은 자기 전용 4종(Art_Ship_*)에 연결하며(<see cref="ArtMaterials"/>),
    /// 텍스처 6장의 가져오기 규칙은 <see cref="ArtTextures"/> 가 지킨다.
    /// </summary>
    public static class ArtModels
    {
        public const string ModelDir = "Assets/Art/Models";
        public const string MaterialDir = "Assets/Art/Materials";

        /// <summary>추출기 피스톤 슬라이더의 행정 거리 (m): 아트 manifest 의 linear_actuators stroke_m (Lv1~5, 한 모델의 슬라이더는 모두 같다). 테스트가 manifest 와 맞는지 본다.</summary>
        public static readonly float[] ExtractorPistonStroke = { 0.47f, 0.69f, 0.91f, 1.13f, 1.35f };

        /// <summary>전원 단자 <c>Socket_Power</c> 가 있는 건물 모델 13종 (3차 1단계: 아트 핸드오프 "전원 단자 13개"). 모델 루트의 고정 자식이고 로컬 +Z(= socket.forward)가 건물 바깥을 향한다. Player · PowerTower · WirePole 에는 없다. 3차 3단계부터 이 소켓이 건물 프리팹의 전선 고정점이다 (<see cref="ArtPrefabs.PowerSocket"/>; 송전탑 · 전선 기둥은 자기 <c>Socket_Wire</c>).</summary>
        public static readonly string[] PowerSocketModels =
        {
            "Extractor_Lv1", "Extractor_Lv2", "Extractor_Lv3", "Extractor_Lv4", "Extractor_Lv5",
            "Turret", "MissileLauncher", "Laser", "ShieldGenerator", "Radar",
            "InterplanetaryTransmitter", "InterplanetaryReceiver", "LaunchPad", "NukeSilo",
        };

        /// <summary>연결하는 모델 31종. Rocket 은 복사도 연결도 하지 않는다 (3차 2단계에서 우주선 Spaceship 으로 교체됐다). Spaceship 은 3차 2단계에서 복사해 연결했다.</summary>
        public static readonly string[] All =
        {
            "Meteor_Small_01", "Meteor_Small_02", "Meteor_Small_03",
            "Meteor_Medium_01", "Meteor_Medium_02", "Meteor_Medium_03",
            "Meteor_Large_01", "Meteor_Large_02", "Meteor_Large_03",
            "Fragment_01", "Fragment_02", "Fragment_03",
            "Player", "Pistol",
            "Extractor_Lv1", "Extractor_Lv2", "Extractor_Lv3", "Extractor_Lv4", "Extractor_Lv5",
            "WirePole", "PowerTower", "InterplanetaryTransmitter", "InterplanetaryReceiver",
            "Turret", "MissileLauncher", "Missile", "Laser", "ShieldGenerator", "Radar",
            "LaunchPad", "Spaceship", "NukeSilo", "NukeMissile",
        };

        public static string PathOf(string modelName) => ModelDir + "/" + modelName + ".fbx";

        public static string NameOf(string assetPath) => Path.GetFileNameWithoutExtension(assetPath);

        /// <summary>이 폴더 안의 FBX 인가 (하위 폴더 포함)</summary>
        public static bool IsArtModelPath(string assetPath)
        {
            return assetPath != null
                && assetPath.StartsWith(ModelDir + "/", StringComparison.Ordinal)
                && assetPath.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>사람 리그(Humanoid)로 가져오는 모델은 Player 하나다. 나머지는 Rig = None (움직이는 부품은 Transform 으로 제어한다).</summary>
        public static bool IsHumanoid(string modelName) => modelName == "Player";

        /// <summary>노멀 맵(PBR 텍스처)을 쓰는 모델은 Spaceship 하나다. 이 모델만 탄젠트를 계산한다 (나머지 30종은 텍스처가 없어 탄젠트 없음).</summary>
        public static bool UsesNormalMap(string modelName) => modelName == "Spaceship";

        /// <summary>모델이 가져와야 하는 탄젠트 설정: 노멀 맵을 쓰는 모델은 MikkTSpace (Blender 가 노멀 맵을 구운 탄젠트 공간과 같다), 나머지는 없음</summary>
        public static ModelImporterTangents ExpectedTangents(string modelName)
        {
            return UsesNormalMap(modelName) ? ModelImporterTangents.CalculateMikk : ModelImporterTangents.None;
        }

        /// <summary>
        /// 모델 FBX 가져오기 설정 (사용자 지시): Scale Factor 1, Bake Axis Conversion OFF, 애니메이션 가져오기 OFF, Player 만 Rig = Humanoid, 나머지는 Rig = None,
        /// 재질은 슬롯 이름(Body / Mech / Accent / Emissive)으로 공유 재질에 재매핑한다 (<see cref="ArtMaterials"/>; Spaceship 은 전용 4종). 탄젠트는 노멀 맵을 쓰는 Spaceship 만 계산한다.
        /// </summary>
        public static void ApplyImporterSettings(ModelImporter mi)
        {
            string model = NameOf(mi.assetPath);

            // 단위/축
            mi.globalScale = 1f;                 // Scale Factor 1
            mi.bakeAxisConversion = false;       // Bake Axis Conversion OFF
            mi.preserveHierarchy = true;         // 내보낸 노드 구조(Root 빈 노드 포함)를 그대로 둔다

            // 애니메이션은 쓰지 않는다 (움직이는 부품은 코드가 Transform 으로 제어한다)
            mi.importAnimation = false;
            mi.importConstraints = false;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importBlendShapes = false;

            // 리그: Player 만 Humanoid
            if (IsHumanoid(model))
            {
                mi.animationType = ModelImporterAnimationType.Human;
                mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            }
            else
            {
                mi.animationType = ModelImporterAnimationType.None;
            }

            // 메시: 콜라이더는 메시 콜라이더가 아니라 프리팹 쪽에서 모델 크기에 맞춘 기본 도형을 쓴다
            mi.addCollider = false;
            mi.isReadable = true;                                // 읽기 가능: 프리팹을 만들 때 부품을 재질별로 합치려고 원본 메시를 읽는다 (ModelCombiner)
            mi.meshCompression = ModelImporterMeshCompression.Off;
            mi.importNormals = ModelImporterNormals.Import;      // 면이 각진 저폴리: 내보낸 법선을 그대로 쓴다
            mi.importTangents = ExpectedTangents(model);         // Spaceship 만 노멀 맵을 쓴다 (MikkTSpace). 나머지는 텍스처가 없어 탄젠트 없음
            mi.generateSecondaryUV = false;

            // 재질: 파일의 재질 이름(= 슬롯 이름)을 공유 재질로 재매핑
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            int mapped = 0;
            foreach (string slot in ArtMaterials.Slots)
            {
                Material shared = ArtMaterials.Load(model, slot);
                if (shared == null) continue;
                mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), slot), shared);
                mapped++;
            }
            if (mapped != ArtMaterials.Slots.Length)
            {
                Debug.LogWarning("[ArtModels] " + mi.assetPath + ": 공유 재질을 찾지 못해 연결하지 못했습니다 (" + mapped + "/" + ArtMaterials.Slots.Length
                    + "). `-Mode build` 가 재질을 만들고 모델을 다시 가져옵니다.");
            }
        }

        /// <summary>설정이 규칙과 다른 곳을 문장으로 돌려준다 (없으면 빈 목록). 테스트가 쓴다.</summary>
        public static List<string> CheckImporterSettings(ModelImporter mi)
        {
            var problems = new List<string>();
            string model = NameOf(mi.assetPath);
            if (!Mathf.Approximately(mi.globalScale, 1f)) problems.Add("Scale Factor 가 1 이 아님: " + mi.globalScale);
            if (mi.bakeAxisConversion) problems.Add("Bake Axis Conversion 이 켜져 있음");
            if (mi.importAnimation) problems.Add("애니메이션 가져오기가 켜져 있음");
            ModelImporterAnimationType expected = IsHumanoid(model) ? ModelImporterAnimationType.Human : ModelImporterAnimationType.None;
            if (mi.animationType != expected) problems.Add("Rig 가 " + expected + " 가 아님: " + mi.animationType);
            if (mi.addCollider) problems.Add("메시 콜라이더 생성이 켜져 있음");
            ModelImporterTangents tangents = ExpectedTangents(model);
            if (mi.importTangents != tangents) problems.Add("탄젠트가 " + tangents + " 가 아님: " + mi.importTangents);
            return problems;
        }

        /// <summary>폴더 안의 모든 FBX 를 다시 가져온다 (공유 재질을 새로 만든 뒤 재매핑을 적용하려고). 가져온 경로 목록을 돌려준다.</summary>
        public static List<string> ReimportAll()
        {
            var paths = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { ModelDir }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (IsArtModelPath(path)) paths.Add(path);
            }
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (string path in paths) AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
            return paths;
        }

        /// <summary>
        /// Player 의 Humanoid 매핑에 Chest 가 없으면 Chest 뼈를 직접 연결한다 (사용자 지시: Chest 가 자동 연결되지 않으면 Configure 에서 Chest 뼈에 수동 연결).
        /// 자동 매핑은 필수 뼈 48개(몸통 Spine - Neck - Head, 팔다리, 손가락)만 잡고 선택 뼈인 Chest 를 잡지 않는다. 설정이 바뀌었으면 true.
        /// 매핑은 첫 가져오기가 끝난 뒤에야 읽히므로(그 전에는 비어 있다) 가져온 다음에 부른다.
        /// </summary>
        public static bool EnsureHumanChest(ModelImporter mi)
        {
            if (mi == null || mi.animationType != ModelImporterAnimationType.Human) return false;
            HumanDescription desc = mi.humanDescription;
            if (desc.human == null || desc.human.Length == 0) return false;
            foreach (HumanBone bone in desc.human)
            {
                if (bone.humanName == "Chest") return false;
            }
            var list = new List<HumanBone>(desc.human)
            {
                new HumanBone { humanName = "Chest", boneName = "Chest", limit = new HumanLimit { useDefaultValues = true } },
            };
            desc.human = list.ToArray();
            mi.humanDescription = desc;
            return true;
        }

        /// <summary>build 가 부른다: 공유 재질을 만들고(이미 있으면 갱신) 모델을 다시 가져와 재매핑을 적용한다. Player 의 Chest 매핑도 확인한다.</summary>
        public static void EnsureReady()
        {
            ArtMaterials.EnsureAll();
            ReimportAll();

            var player = AssetImporter.GetAtPath(PathOf("Player")) as ModelImporter;
            if (EnsureHumanChest(player))
            {
                player.SaveAndReimport();
                Debug.Log("[ArtModels] Player Humanoid 매핑에 Chest 를 연결했습니다.");
            }
            AssetDatabase.SaveAssets();
        }
    }

    /// <summary><c>Assets/Art/Models</c> 의 FBX 를 가져올 때마다 <see cref="ArtModels.ApplyImporterSettings"/> 를 적용한다 (나중에 FBX 를 교체해도 설정이 유지된다).</summary>
    public sealed class ArtModelPostprocessor : AssetPostprocessor
    {
        void OnPreprocessModel()
        {
            if (!ArtModels.IsArtModelPath(assetPath)) return;
            ArtModels.ApplyImporterSettings((ModelImporter)assetImporter);
        }
    }
}
