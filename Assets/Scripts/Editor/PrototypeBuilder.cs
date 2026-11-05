using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace ProjectMeteor.EditorTools
{
    /// <summary>
    /// 프로토타입 에셋/씬 생성기. 한 번에 다음을 만든다:
    /// URP 에셋 + 블룸 볼륨 / 머티리얼 / 임시 모델 프리팹 / GameConfig·PrefabCatalog / Game 씬.
    /// GameConfig는 이미 있으면 덮어쓰지 않는다(밸런스 수정 보존). 다만 코드 기본값이 바뀐 필드는 GameConfigMigrations 의
    /// 미적용 항목만 한 번씩 적용한다. 나머지는 덮어쓴다.
    /// </summary>
    public static class PrototypeBuilder
    {
        public const string SettingsDir = "Assets/Settings";
        public const string ScenePath = "Assets/Scenes/Game.unity";
        public const string ConfigPath = SettingsDir + "/GameConfig.asset";
        public const string CatalogPath = SettingsDir + "/PrefabCatalog.asset";
        public const string UrpAssetPath = SettingsDir + "/Meteor_URP.asset";
        public const string RendererPath = SettingsDir + "/Meteor_Renderer.asset";
        public const string VolumePath = SettingsDir + "/Meteor_BloomVolume.asset";

        /// <summary>카메라 far clip (m). 별 구 반지름(fx.starRadius 30000)과 행성 반대편(약 2만 m)보다 멀어야 한다. near 는 0.1 그대로(근거는 Phase2Log).</summary>
        public const float CameraFarClip = 60000f;

        [MenuItem("ProjectMeteor/Build Prototype (assets + scene)")]
        static void BuildFromMenu()
        {
            if (!EditorUtility.DisplayDialog("프로토타입 다시 만들기",
                    "임시 모델 프리팹·머티리얼·씬을 다시 생성합니다.\n(GameConfig는 유지됩니다)\n계속할까요?", "계속", "취소"))
            {
                return;
            }
            BuildAll();
        }

        public static void BuildAll()
        {
            MaterialFactory.EnsureFolder(SettingsDir);
            MaterialFactory.EnsureFolder("Assets/Scenes");

            ConfigureProjectSettings();
            EnsureRenderPipeline();
            EnsureBloomProfile();

            GameConfig gameConfig = LoadOrCreate<GameConfig>(ConfigPath);
            GameConfigMigrations.MigrateAsset(gameConfig);
            ItemIconAssets.Populate(gameConfig);
            MeteorMaterials mats = MaterialFactory.CreateAll(gameConfig);
            ArtModels.EnsureReady(); // 에셋 연결: 아트 모델 공유 재질을 만들고(이미 있으면 갱신) 모델을 다시 가져와 재질 재매핑을 적용한다
            PrefabCatalog catalog = LoadOrCreate<PrefabCatalog>(CatalogPath);
            PrefabFactory.Populate(catalog, mats, gameConfig);
            CombatPrefabs.Populate(catalog, gameConfig);
            NukeAudioAssets.Build(gameConfig, catalog);
            ShotAudioAssets.Build(gameConfig.shotFeedback, catalog);
            CombatAudioAssets.Build(gameConfig.combatAudio, catalog);   // 9차 4단계: 전투 소리 10종 (있는 파일은 덮어쓰지 않는다)

            AssetDatabase.SaveAssets(); // 씬을 만들기 전에 에셋을 디스크에 확정한다.
            BuildScene();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[PrototypeBuilder] 완료: " + ScenePath);
        }

        // ── 프로젝트 / 렌더 파이프라인 ──────────────────────────

        static void ConfigureProjectSettings()
        {
            UnityEditor.PlayerSettings.colorSpace = ColorSpace.Linear;
            UnityEditor.PlayerSettings.productName = "ProjectMeteor";
            UnityEditor.PlayerSettings.defaultScreenWidth = 1600;
            UnityEditor.PlayerSettings.defaultScreenHeight = 900;
            UnityEditor.PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            UnityEditor.PlayerSettings.runInBackground = true;
        }

        static void EnsureRenderPipeline()
        {
            var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(UrpAssetPath);
            if (asset == null)
            {
                var rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(rendererData, RendererPath);
                asset = UniversalRenderPipelineAsset.Create(rendererData);
                AssetDatabase.CreateAsset(asset, UrpAssetPath);
            }

            asset.supportsHDR = true;      // 발광(HDR) 값이 블룸까지 살아남도록
            asset.msaaSampleCount = 2;
            asset.shadowDistance = 120f;
            EditorUtility.SetDirty(asset);

            GraphicsSettings.defaultRenderPipeline = asset;
            int original = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = asset;
            }
            QualitySettings.SetQualityLevel(original, false);
        }

        /// <summary>후처리는 블룸 하나만 쓴다. (톤맵/비네트/색보정 없음)</summary>
        static VolumeProfile EnsureBloomProfile()
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, VolumePath);
            }

            if (!profile.TryGet(out Bloom bloom))
            {
                bloom = profile.Add<Bloom>(false);
                AssetDatabase.AddObjectToAsset(bloom, profile);
            }
            bloom.active = true;
            bloom.threshold.Override(0.9f);   // 발광 피크(1.5~1.7)는 번지고, 햇빛 받은 지면(0.4 이하)은 번지지 않는다
            bloom.intensity.Override(1.3f);
            bloom.scatter.Override(0.7f);
            bloom.highQualityFiltering.Override(true);

            EditorUtility.SetDirty(bloom);
            EditorUtility.SetDirty(profile);
            return profile;
        }

        static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null) return existing;
            var created = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(created, path);
            return created;
        }

        // ── 씬 ──────────────────────────────────────────────────

        static void BuildScene()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // NewScene 이 메모리의 미사용 에셋을 언로드하므로(방금 만들어 수정하지 않은 에셋은 참조가 끊긴다),
            // 씬에 연결할 에셋은 반드시 새로 불러온다.
            var config = AssetDatabase.LoadAssetAtPath<GameConfig>(ConfigPath);
            var catalog = AssetDatabase.LoadAssetAtPath<PrefabCatalog>(CatalogPath);
            var bloom = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumePath);
            if (config == null || catalog == null || bloom == null)
            {
                throw new System.InvalidOperationException("씬에 연결할 에셋을 불러오지 못했습니다: "
                    + (config == null ? "GameConfig " : "") + (catalog == null ? "PrefabCatalog " : "") + (bloom == null ? "BloomVolume" : ""));
            }

            // 카메라 (실제 위치/회전은 PlayerCameraRig가 매 프레임 정한다)
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.004f, 0.007f, 0.016f);
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = CameraFarClip; // 행성 반지름 6000m: 우주 시점에서 행성 전체와 별 배경 구(30000m)가 들어가야 한다
            cam.fieldOfView = config.player.firstPersonFov;
            cam.allowHDR = true;
            camGo.AddComponent<AudioListener>();
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            camGo.transform.position = new Vector3(0f, config.planet.radius + 6f, -10f);
            camGo.transform.rotation = Quaternion.Euler(12f, 0f, 0f);

            // 조명: 강한 항성광 + 약한 푸른 보조광 + 어두운 평면 환경광
            var sunGo = new GameObject("Sun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.95f, 0.88f);
            sun.intensity = 2.4f;
            sun.shadows = LightShadows.Soft;
            sunGo.transform.rotation = Quaternion.Euler(55f, -35f, 0f);
            RenderSettings.sun = sun;

            var fillGo = new GameObject("Fill Light");
            var fill = fillGo.AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.color = new Color(0.35f, 0.5f, 1f);
            fill.intensity = 0.35f;
            fill.shadows = LightShadows.None;
            fillGo.transform.rotation = Quaternion.Euler(-40f, 140f, 0f);

            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.06f, 0.08f, 0.13f);
            RenderSettings.skybox = null;

            // 블룸 볼륨
            var volGo = new GameObject("Global Volume");
            var volume = volGo.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 1f;
            volume.sharedProfile = bloom;

            // 행성 (구조는 런타임 생성 코드와 동일하게 Planet.Create 사용: Surface(청크) + Collision)
            Planet planet = Planet.Create(config.planet, config.planetSurface, catalog.planetMaterial);

            // 게임 매니저 + HUD
            var gmGo = new GameObject("GameManager");
            var gm = gmGo.AddComponent<GameManager>();
            SetRef(gm, "config", config);
            SetRef(gm, "catalog", catalog);
            SetRef(gm, "planet", planet);
            SetRef(gm, "mainCamera", cam);

            // 참조가 실제로 저장됐는지 되짚어 확인한다. (끊기면 런타임이 조용히 기본값을 쓰게 되므로 여기서 실패시킨다)
            var check = new SerializedObject(gm);
            check.FindProperty("spawnAsteroids").boolValue = true;
            check.FindProperty("spawnResources").boolValue = true;
            check.FindProperty("spawnHeadquarters").boolValue = true;
            check.FindProperty("spawnEnemies").boolValue = true;
            check.FindProperty("spawnInvasions").boolValue = true;
            check.ApplyModifiedPropertiesWithoutUndo();
            foreach (string field in new[] { "config", "catalog", "planet", "mainCamera" })
            {
                if (check.FindProperty(field).objectReferenceValue == null)
                {
                    throw new System.InvalidOperationException("GameManager." + field + " 참조가 비어 있습니다.");
                }
            }

            var hudGo = new GameObject("HUD");
            hudGo.AddComponent<HudView>();

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }

        static void SetRef(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            SerializedProperty p = so.FindProperty(field);
            if (p == null)
            {
                Debug.LogError("직렬화 필드를 찾지 못했습니다: " + target.GetType().Name + "." + field);
                return;
            }
            p.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
