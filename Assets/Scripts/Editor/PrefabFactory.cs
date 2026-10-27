using UnityEditor;
using UnityEngine;

namespace ProjectMeteor.EditorTools
{
    /// <summary>
    /// 게임 프리팹 생성기. 에셋 연결(MeteorArt 모델) 2단계부터 플레이어 · 건물 · 미사일 · 운석 · 파편은 아트 모델(FBX)로 만든다 (<see cref="ArtPrefabs"/>:
    /// 회전 0 인 부모 > 가져온 모델 구조). 아직 모델이 없는 것(비행 중 로켓 · 예상 낙하 지점 표시 · 소행성)은 Unity 기본 도형(구/큐브/실린더) 임시 조합을 그대로 쓴다.
    /// (Cylinder 메시: 반지름 0.5, 높이 2 → 스케일 x = 지름, y = 높이/2)
    /// </summary>
    public static class PrefabFactory
    {
        public const string PrefabDir = "Assets/Prefabs";

        public static void Populate(PrefabCatalog catalog, MeteorMaterials m, GameConfig config)
        {
            MaterialFactory.EnsureFolder(PrefabDir);

            catalog.playerPrefab = Save(ArtPrefabs.BuildPlayer(), "Player");
            for (int level = 1; level <= 5; level++)
            {
                catalog.extractorLevelPrefabs[level - 1] = Save(ArtPrefabs.BuildExtractor(level), "Extractor_L" + level);
            }
            catalog.turretPrefab = Save(ArtPrefabs.BuildTurret(), "Turret");
            // 2차 4단계: 신규 방어시설 3종 + 미사일. 건물마다 프리팹을 분리해 둔다.
            catalog.missileLauncherPrefab = Save(ArtPrefabs.BuildMissileLauncher(), "MissileLauncher");
            catalog.laserPrefab = Save(ArtPrefabs.BuildLaser(m), "Laser");
            catalog.shieldGeneratorPrefab = Save(ArtPrefabs.BuildShieldGenerator(m), "ShieldGenerator");
            catalog.missilePrefab = Save(ArtPrefabs.BuildMissile(m), "Missile");
            // 2차 5단계: 레이더 + 예상 낙하 지점 표시 (건물마다 프리팹 분리)
            catalog.radarPrefab = Save(ArtPrefabs.BuildRadar(), "Radar");
            catalog.impactMarkerPrefab = Save(BuildImpactMarker(m), "ImpactMarker");
            // 2차 6단계: 송전탑 (건물마다 프리팹 분리) + 연결선 재질
            catalog.pylonPrefab = Save(ArtPrefabs.BuildPylon(), "Pylon");
            catalog.pylonLinkMaterial = m.PylonLink;

            // 2차 7단계: 소행성 (프리팹 1종)
            catalog.asteroidPrefab = Save(BuildAsteroid(m, config.asteroid), "Asteroid");

            // 2차 8단계: 로켓 발사대 (건물마다 프리팹 분리) + 비행 중인 로켓 (프리팹 1종, 건물이 아니다. 로켓 본체는 곧 우주선으로 교체 예정이라 기존 임시 모양을 유지한다)
            catalog.launchPadPrefab = Save(ArtPrefabs.BuildLaunchPad(), "LaunchPad");
            catalog.rocketPrefab = Save(BuildRocket(m), "Rocket");

            // 2차 9단계: 송신기 · 수신기 (건물마다 프리팹 분리) + 연결선 재질
            catalog.transmitterPrefab = Save(ArtPrefabs.BuildTransmitter(), "Transmitter");
            catalog.receiverPrefab = Save(ArtPrefabs.BuildReceiver(), "Receiver");
            catalog.transmissionLinkMaterial = m.TransmissionLink;

            // 운석: 크기마다 프리팹 하나, 안에 모델 변형 3종 중 하나를 생성 때 무작위로 고른다. 모델 지름 2 / 5 / 10m (최대 경계 상자 길이)
            string[] meteorNames = { "Meteor_Small", "Meteor_Medium", "Meteor_Large" };
            string[] sizeNames = { "Small", "Medium", "Large" };
            float[] modelDiameters = { 2f, 5f, 10f };
            for (int i = 0; i < 3; i++)
            {
                catalog.meteorPrefabs[i] = Save(ArtPrefabs.BuildMeteor(meteorNames[i], sizeNames[i], modelDiameters[i]), meteorNames[i]);
            }
            catalog.debrisPrefab = Save(ArtPrefabs.BuildDebris(), "Debris");

            catalog.planetMesh = MaterialFactory.EnsurePlanetMesh();
            catalog.planetMaterial = m.Planet;
            catalog.wireMaterial = m.Wire;
            catalog.tracerMaterial = m.Tracer;
            catalog.sparkMaterial = m.Spark;
            catalog.impactMaterial = m.Impact;
            catalog.previewValidMaterial = m.PreviewValid;
            catalog.previewInvalidMaterial = m.PreviewInvalid;
            catalog.starMaterial = m.Star;
            EditorUtility.SetDirty(catalog);
        }

        static GameObject Save(GameObject root, string name)
        {
            string path = PrefabDir + "/" + name + ".prefab";
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        // ── 비행 중인 로켓 (하늘색): 실린더 몸통 + 구 코 + 큐브 날개 4개 + 구 배기 + 발광 띠. 원점 = 밑바닥, +Y = 위쪽. 콜라이더 없음 ────

        static GameObject BuildRocket(MeteorMaterials m)
        {
            var root = new GameObject("Rocket");
            root.AddComponent<Rocket>();

            Prims.Create("Body", Prims.Cylinder, m.RocketBody, root.transform,
                new Vector3(0f, 2.5f, 0f), new Vector3(1.6f, 2.0f, 1.6f));            // 몸통: 지름 1.6m, 높이 4m (0.5 ~ 4.5m)
            Prims.Create("Band", Prims.Cylinder, m.RocketGlow, root.transform,
                new Vector3(0f, 3.2f, 0f), new Vector3(1.7f, 0.08f, 1.7f));           // 발광 띠
            Prims.Create("Nose", Prims.Sphere, m.RocketGlow, root.transform,
                new Vector3(0f, 4.5f, 0f), Vector3.one * 1.6f);                       // 코 (구)
            for (int i = 0; i < 4; i++)
            {
                float angle = i * 90f * Mathf.Deg2Rad;
                GameObject fin = Prims.Create("Fin" + i, Prims.Cube, m.RocketBody, root.transform,
                    new Vector3(Mathf.Sin(angle) * 1.0f, 1.0f, Mathf.Cos(angle) * 1.0f), new Vector3(0.08f, 1.2f, 0.7f));   // 날개: 얇은 큐브
                fin.transform.localRotation = Quaternion.Euler(0f, i * 90f, 0f);
            }
            Prims.Create("Exhaust", Prims.Sphere, m.RocketGlow, root.transform,
                new Vector3(0f, 0.25f, 0f), new Vector3(1.0f, 0.7f, 1.0f));           // 배기 (납작한 구)
            return root;
        }

        // ── 예상 낙하 지점 표시: 지표의 얇은 링(LineRenderer, 지표 위쪽 = 로컬 +Y 평면) + 발광 기둥. 링 반지름/기둥 크기는 런타임에 설정 값으로 맞춘다 ────

        static GameObject BuildImpactMarker(MeteorMaterials m)
        {
            var root = new GameObject("ImpactMarker");
            var marker = root.AddComponent<ImpactMarker>();

            GameObject pillar = Prims.Create("Pillar", Prims.Cylinder, m.ImpactMarker, root.transform,
                new Vector3(0f, 30f, 0f), new Vector3(0.6f, 30f, 0.6f));
            var pillarRenderer = pillar.GetComponent<MeshRenderer>();
            pillarRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pillarRenderer.receiveShadows = false;

            var ringGo = new GameObject("Ring");
            ringGo.transform.SetParent(root.transform, false);
            var ring = ringGo.AddComponent<LineRenderer>();
            ring.loop = true;
            ring.useWorldSpace = false;
            ring.positionCount = ImpactMarker.RingSegments;
            ring.sharedMaterial = m.ImpactMarker;
            ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ring.receiveShadows = false;
            ring.alignment = LineAlignment.View;
            ring.widthMultiplier = new DetectionConfig().impactMarkerRingWidth;
            float defaultRadius = new MeteorConfig().damageRadius;
            for (int i = 0; i < ImpactMarker.RingSegments; i++)
            {
                float angle = i * (2f * Mathf.PI / ImpactMarker.RingSegments);
                ring.SetPosition(i, new Vector3(Mathf.Cos(angle) * defaultRadius, 0f, Mathf.Sin(angle) * defaultRadius));
            }

            SetRef(marker, "ring", ring);
            SetRef(marker, "pillar", pillar.transform);
            root.SetActive(true);
            return root;
        }

        // ── 소행성: 루트(스케일 1, 건물이 자식으로 세워지므로) + 시각 구 메시(지름 스케일) + 반지름 R 의 구 콜라이더. 무광 회갈색 평범한 구 ────

        static GameObject BuildAsteroid(MeteorMaterials m, AsteroidConfig cfg)
        {
            var root = new GameObject("Asteroid");
            var asteroid = root.AddComponent<Asteroid>();

            Mesh mesh = MaterialFactory.EnsureAsteroidMesh(cfg);
            GameObject surface = Prims.Create("Surface", mesh, m.Asteroid, root.transform, Vector3.zero, Vector3.one * (cfg.radius * 2f)); // 메시 지름 1 -> 스케일 = 지름 (런타임에 설정 반지름으로 다시 맞춘다)

            var collisionGo = new GameObject("Collision");
            collisionGo.transform.SetParent(root.transform, false);
            var collider = collisionGo.AddComponent<SphereCollider>();
            collider.radius = cfg.radius;

            SetRef(asteroid, "surface", surface.transform);
            SetRef(asteroid, "collision", collider);
            return root;
        }

        // ── 유틸 (ArtPrefabs 도 쓴다) ───────────────────────────

        internal static Transform NewChild(Transform parent, string name, Vector3 localPosition)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            return go.transform;
        }

        internal static void SetRef(Object target, string field, Object value)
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

        internal static void SetRefs(Object target, string field, Object[] values)
        {
            var so = new SerializedObject(target);
            SerializedProperty list = so.FindProperty(field);
            if (list == null)
            {
                Debug.LogError("직렬화 필드를 찾지 못했습니다: " + target.GetType().Name + "." + field);
                return;
            }
            list.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        internal static void SetInt(Object target, string field, int value)
        {
            var so = new SerializedObject(target);
            SerializedProperty p = so.FindProperty(field);
            if (p == null)
            {
                Debug.LogError("직렬화 필드를 찾지 못했습니다: " + target.GetType().Name + "." + field);
                return;
            }
            p.intValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
