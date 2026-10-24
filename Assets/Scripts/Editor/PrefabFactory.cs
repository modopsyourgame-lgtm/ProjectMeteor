using UnityEditor;
using UnityEngine;

namespace ProjectMeteor.EditorTools
{
    /// <summary>
    /// 임시 모델 프리팹 생성기. Unity 기본 도형(구/큐브/실린더) 조합만 쓴다.
    /// 실제 모델로 바꿀 때는 PrefabCatalog의 슬롯만 교체하면 되고, 이 코드는 다시 돌리지 않아도 된다.
    /// (Cylinder 메시: 반지름 0.5, 높이 2 → 스케일 x = 지름, y = 높이/2)
    /// </summary>
    public static class PrefabFactory
    {
        public const string PrefabDir = "Assets/Prefabs";

        public static void Populate(PrefabCatalog catalog, MeteorMaterials m)
        {
            MaterialFactory.EnsureFolder(PrefabDir);

            catalog.playerPrefab = Save(BuildPlayer(m), "Player");
            for (int level = 1; level <= 5; level++)
            {
                catalog.extractorLevelPrefabs[level - 1] = Save(BuildExtractor(level, m), "Extractor_L" + level);
            }
            catalog.turretPrefab = Save(BuildTurret(m), "Turret");

            string[] meteorNames = { "Meteor_Small", "Meteor_Medium", "Meteor_Large" };
            for (int i = 0; i < 3; i++)
            {
                catalog.meteorPrefabs[i] = Save(BuildMeteor(meteorNames[i], m.Meteor[i]), meteorNames[i]);
            }
            catalog.debrisPrefab = Save(BuildDebris(m), "Debris");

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

        // ── 추출기: 레벨마다 프리팹 분리. 높이와 색만 다르다. ────

        static GameObject BuildExtractor(int level, MeteorMaterials m)
        {
            const float baseH = 0.3f;
            const float coreDia = 0.9f;
            float pillarH = 1.0f + 0.7f * (level - 1);
            float totalH = baseH + pillarH + coreDia;
            Material glow = m.ExtractorLevel[level - 1];

            var root = new GameObject("Extractor_L" + level);
            var extractor = root.AddComponent<Extractor>();

            Prims.Create("Base", Prims.Cylinder, m.ExtractorBase, root.transform,
                new Vector3(0f, baseH * 0.5f, 0f), new Vector3(2.4f, baseH * 0.5f, 2.4f));
            Prims.Create("Pillar", Prims.Cylinder, m.ExtractorBase, root.transform,
                new Vector3(0f, baseH + pillarH * 0.5f, 0f), new Vector3(0.9f, pillarH * 0.5f, 0.9f));
            Prims.Create("Ring", Prims.Cylinder, glow, root.transform,
                new Vector3(0f, baseH + pillarH * 0.5f, 0f), new Vector3(1.15f, 0.05f, 1.15f));
            Prims.Create("Core", Prims.Sphere, glow, root.transform,
                new Vector3(0f, baseH + pillarH + coreDia * 0.5f, 0f), Vector3.one * coreDia);

            Transform anchor = NewChild(root.transform, "WireAnchor", new Vector3(0f, totalH, 0f));

            var col = root.AddComponent<CapsuleCollider>();
            col.direction = 1;
            col.radius = 1.1f;
            col.height = totalH;
            col.center = new Vector3(0f, totalH * 0.5f, 0f);

            SetInt(extractor, "level", level);
            SetRef(extractor, "wireAnchor", anchor);
            return root;
        }

        // ── 자동 기관총 포탑 ────────────────────────────────────

        static GameObject BuildTurret(MeteorMaterials m)
        {
            var root = new GameObject("Turret");
            var turret = root.AddComponent<Turret>();

            Prims.Create("Base", Prims.Cylinder, m.TurretBase, root.transform,
                new Vector3(0f, 0.2f, 0f), new Vector3(2.0f, 0.2f, 2.0f));
            Prims.Create("Pedestal", Prims.Cylinder, m.TurretHead, root.transform,
                new Vector3(0f, 0.75f, 0f), new Vector3(0.9f, 0.35f, 0.9f));

            // 회전부(head): 표적 쪽으로 돌아간다. +Z가 포신 방향.
            Transform head = NewChild(root.transform, "Head", new Vector3(0f, 1.3f, 0f));
            Prims.Create("Body", Prims.Cube, m.TurretHead, head, new Vector3(0f, 0f, 0.1f), new Vector3(1.0f, 0.6f, 1.2f));
            Prims.Create("Accent", Prims.Cube, m.TurretAccent, head, new Vector3(0f, 0.34f, 0f), new Vector3(0.5f, 0.1f, 0.6f));
            GameObject barrelL = Prims.Create("BarrelL", Prims.Cylinder, m.TurretBase, head,
                new Vector3(-0.25f, 0.05f, 1.1f), new Vector3(0.14f, 0.7f, 0.14f));
            GameObject barrelR = Prims.Create("BarrelR", Prims.Cylinder, m.TurretBase, head,
                new Vector3(0.25f, 0.05f, 1.1f), new Vector3(0.14f, 0.7f, 0.14f));
            barrelL.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            barrelR.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Transform muzzle = NewChild(head, "Muzzle", new Vector3(0f, 0.05f, 1.85f));

            Transform anchor = NewChild(root.transform, "WireAnchor", new Vector3(0f, 1.9f, 0f));

            var col = root.AddComponent<CapsuleCollider>();
            col.direction = 1;
            col.radius = 1.0f;
            col.height = 2.2f;
            col.center = new Vector3(0f, 1.1f, 0f);

            SetRef(turret, "head", head);
            SetRef(turret, "muzzle", muzzle);
            SetRef(turret, "wireAnchor", anchor);
            return root;
        }

        // ── 운석 / 파편 ─────────────────────────────────────────

        static GameObject BuildMeteor(string name, Material material)
        {
            var root = new GameObject(name);
            root.AddComponent<Meteor>();
            Prims.Create("Mesh", Prims.Sphere, material, root.transform, Vector3.zero, Vector3.one);
            var col = root.AddComponent<SphereCollider>();
            col.radius = 0.5f; // 루트 스케일(= 지름)이 곱해져 실제 반지름이 된다.
            return root;
        }

        static GameObject BuildDebris(MeteorMaterials m)
        {
            var root = new GameObject("Debris");
            root.AddComponent<Debris>();
            GameObject a = Prims.Create("ShardA", Prims.Cube, m.Debris, root.transform, Vector3.zero, new Vector3(0.5f, 0.5f, 0.5f));
            GameObject b = Prims.Create("ShardB", Prims.Cube, m.Debris, root.transform, new Vector3(0.28f, 0.12f, 0.1f), new Vector3(0.3f, 0.3f, 0.3f));
            a.transform.localRotation = Quaternion.Euler(20f, 35f, 10f);
            b.transform.localRotation = Quaternion.Euler(45f, 10f, 60f);
            return root;
        }

        // ── 플레이어 ────────────────────────────────────────────

        static GameObject BuildPlayer(MeteorMaterials m)
        {
            var root = new GameObject("Player");
            var controller = root.AddComponent<PlayerController>();
            var rig = root.AddComponent<PlayerCameraRig>();
            var pistol = root.AddComponent<PistolWeapon>();
            root.AddComponent<PlayerInteractor>();
            root.AddComponent<BuildController>();

            var col = root.AddComponent<CapsuleCollider>();
            col.direction = 1;
            col.radius = 0.4f;
            col.height = 1.8f;
            col.center = new Vector3(0f, 0.9f, 0f);

            Transform model = NewChild(root.transform, "Model", Vector3.zero);
            Prims.Create("Legs", Prims.Cylinder, m.PlayerGun, model, new Vector3(0f, 0.4f, 0f), new Vector3(0.42f, 0.4f, 0.42f));
            Prims.Create("Torso", Prims.Cylinder, m.PlayerBody, model, new Vector3(0f, 1.15f, 0f), new Vector3(0.62f, 0.35f, 0.5f));
            Prims.Create("Head", Prims.Sphere, m.PlayerBody, model, new Vector3(0f, 1.62f, 0f), Vector3.one * 0.38f);
            Prims.Create("Visor", Prims.Cube, m.PlayerAccent, model, new Vector3(0f, 1.64f, 0.15f), new Vector3(0.28f, 0.09f, 0.1f));
            Prims.Create("Backpack", Prims.Cube, m.PlayerAccent, model, new Vector3(0f, 1.15f, -0.3f), new Vector3(0.4f, 0.5f, 0.2f));
            Prims.Create("Pistol", Prims.Cube, m.PlayerGun, model, new Vector3(0.32f, 1.1f, 0.32f), new Vector3(0.1f, 0.14f, 0.42f));
            Transform muzzle = NewChild(model, "Muzzle", new Vector3(0.32f, 1.14f, 0.56f));

            SetRef(controller, "body", col);
            SetRef(rig, "bodyModel", model.gameObject);
            SetRef(pistol, "muzzle", muzzle);
            return root;
        }

        // ── 유틸 ────────────────────────────────────────────────

        static Transform NewChild(Transform parent, string name, Vector3 localPosition)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            return go.transform;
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

        static void SetInt(Object target, string field, int value)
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
