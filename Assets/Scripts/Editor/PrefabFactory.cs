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

        public static void Populate(PrefabCatalog catalog, MeteorMaterials m, GameConfig config)
        {
            MaterialFactory.EnsureFolder(PrefabDir);

            catalog.playerPrefab = Save(BuildPlayer(m), "Player");
            for (int level = 1; level <= 5; level++)
            {
                catalog.extractorLevelPrefabs[level - 1] = Save(BuildExtractor(level, m), "Extractor_L" + level);
            }
            catalog.turretPrefab = Save(BuildTurret(m), "Turret");
            // 2차 4단계: 신규 방어시설 3종 + 미사일. 건물마다 프리팹을 분리해 둔다 (나중에 실제 모델로 교체).
            catalog.missileLauncherPrefab = Save(BuildMissileLauncher(m), "MissileLauncher");
            catalog.laserPrefab = Save(BuildLaser(m), "Laser");
            catalog.shieldGeneratorPrefab = Save(BuildShieldGenerator(m), "ShieldGenerator");
            catalog.missilePrefab = Save(BuildMissile(m), "Missile");
            // 2차 5단계: 레이더 + 예상 낙하 지점 표시 (건물마다 프리팹 분리)
            catalog.radarPrefab = Save(BuildRadar(m), "Radar");
            catalog.impactMarkerPrefab = Save(BuildImpactMarker(m), "ImpactMarker");
            // 2차 6단계: 송전탑 (건물마다 프리팹 분리) + 연결선 재질
            catalog.pylonPrefab = Save(BuildPylon(m), "Pylon");
            catalog.pylonLinkMaterial = m.PylonLink;

            // 2차 7단계: 소행성 (프리팹 1종)
            catalog.asteroidPrefab = Save(BuildAsteroid(m, config.asteroid), "Asteroid");

            // 2차 8단계: 로켓 발사대 (건물마다 프리팹 분리) + 비행 중인 로켓 (프리팹 1종, 건물이 아니다)
            catalog.launchPadPrefab = Save(BuildLaunchPad(m), "LaunchPad");
            catalog.rocketPrefab = Save(BuildRocket(m), "Rocket");

            // 2차 9단계: 송신기 · 수신기 (건물마다 프리팹 분리) + 연결선 재질
            catalog.transmitterPrefab = Save(BuildTransmitter(m), "Transmitter");
            catalog.receiverPrefab = Save(BuildReceiver(m), "Receiver");
            catalog.transmissionLinkMaterial = m.TransmissionLink;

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

        // ── 미사일 발사대 (주황): 넓은 받침 + 돌아가는 발사대(상자 + 앞으로 기운 포구 4개) ────

        static GameObject BuildMissileLauncher(MeteorMaterials m)
        {
            var root = new GameObject("MissileLauncher");
            var launcher = root.AddComponent<MissileLauncher>();

            Prims.Create("Base", Prims.Cylinder, m.LauncherBase, root.transform,
                new Vector3(0f, 0.2f, 0f), new Vector3(2.6f, 0.2f, 2.6f));
            Prims.Create("Pedestal", Prims.Cylinder, m.LauncherBase, root.transform,
                new Vector3(0f, 0.65f, 0f), new Vector3(1.0f, 0.25f, 1.0f));

            // 회전부(head): 표적 쪽으로 돌아간다. +Z가 발사 방향.
            Transform head = NewChild(root.transform, "Head", new Vector3(0f, 1.25f, 0f));
            Prims.Create("Rack", Prims.Cube, m.LauncherHead, head, new Vector3(0f, 0f, 0f), new Vector3(1.7f, 0.55f, 1.3f));
            Prims.Create("Stripe", Prims.Cube, m.LauncherGlow, head, new Vector3(0f, 0.3f, -0.1f), new Vector3(1.0f, 0.06f, 0.8f));
            float[] tubeX = { -0.42f, 0.42f, -0.42f, 0.42f };
            float[] tubeY = { 0.14f, 0.14f, -0.2f, -0.2f };
            for (int i = 0; i < 4; i++)
            {
                GameObject tube = Prims.Create("Tube" + i, Prims.Cylinder, m.LauncherBase, head,
                    new Vector3(tubeX[i], tubeY[i], 0.75f), new Vector3(0.45f, 0.9f, 0.45f));
                tube.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                GameObject cap = Prims.Create("Cap" + i, Prims.Cylinder, m.LauncherGlow, head,
                    new Vector3(tubeX[i], tubeY[i], 1.66f), new Vector3(0.5f, 0.03f, 0.5f));
                cap.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            }
            Transform muzzle = NewChild(head, "Muzzle", new Vector3(0f, -0.03f, 1.75f));

            Transform anchor = NewChild(root.transform, "WireAnchor", new Vector3(0f, 2.0f, 0f));

            var col = root.AddComponent<CapsuleCollider>();
            col.direction = 1;
            col.radius = 1.1f;
            col.height = 2.2f;
            col.center = new Vector3(0f, 1.1f, 0f);

            SetRef(launcher, "head", head);
            SetRef(launcher, "muzzle", muzzle);
            SetRef(launcher, "wireAnchor", anchor);
            return root;
        }

        // ── 미사일 (주황 탄두 + 꼬리 불꽃 + 궤적) ───────────────

        static GameObject BuildMissile(MeteorMaterials m)
        {
            var root = new GameObject("Missile");
            root.AddComponent<Missile>();

            // +Z가 비행 방향. 실린더 축(Y)을 Z로 눕힌다.
            GameObject body = Prims.Create("Body", Prims.Cylinder, m.MissileBody, root.transform, Vector3.zero, new Vector3(0.28f, 0.6f, 0.28f));
            body.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Prims.Create("Nose", Prims.Sphere, m.LauncherGlow, root.transform, new Vector3(0f, 0f, 0.6f), Vector3.one * 0.3f);
            Prims.Create("FinH", Prims.Cube, m.MissileBody, root.transform, new Vector3(0f, 0f, -0.45f), new Vector3(0.7f, 0.04f, 0.3f));
            Prims.Create("FinV", Prims.Cube, m.MissileBody, root.transform, new Vector3(0f, 0f, -0.45f), new Vector3(0.04f, 0.7f, 0.3f));
            Prims.Create("Exhaust", Prims.Sphere, m.LauncherGlow, root.transform, new Vector3(0f, 0f, -0.68f), Vector3.one * 0.34f);

            var trail = root.AddComponent<TrailRenderer>();
            trail.sharedMaterial = m.MissileTrail;
            trail.time = 0.35f;
            trail.minVertexDistance = 0.25f;
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.4f), new Keyframe(1f, 0f));
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.alignment = LineAlignment.View;
            return root;
        }

        // ── 레이저 (청록): 낮은 받침 + 방첨탑 + 청록 발광선 + 마름모 렌즈 ────

        static GameObject BuildLaser(MeteorMaterials m)
        {
            var root = new GameObject("Laser");
            var laser = root.AddComponent<Laser>();

            Prims.Create("Base", Prims.Cylinder, m.LaserBase, root.transform,
                new Vector3(0f, 0.15f, 0f), new Vector3(2.2f, 0.15f, 2.2f));
            Prims.Create("Obelisk", Prims.Cube, m.LaserBase, root.transform,
                new Vector3(0f, 1.45f, 0f), new Vector3(0.55f, 2.6f, 0.55f));
            Prims.Create("LineE", Prims.Cube, m.LaserGlow, root.transform, new Vector3(0.29f, 1.45f, 0f), new Vector3(0.04f, 2.2f, 0.18f));
            Prims.Create("LineW", Prims.Cube, m.LaserGlow, root.transform, new Vector3(-0.29f, 1.45f, 0f), new Vector3(0.04f, 2.2f, 0.18f));
            Prims.Create("LineN", Prims.Cube, m.LaserGlow, root.transform, new Vector3(0f, 1.45f, 0.29f), new Vector3(0.18f, 2.2f, 0.04f));
            Prims.Create("LineS", Prims.Cube, m.LaserGlow, root.transform, new Vector3(0f, 1.45f, -0.29f), new Vector3(0.18f, 2.2f, 0.04f));
            GameObject lens = Prims.Create("Lens", Prims.Cube, m.LaserGlow, root.transform, new Vector3(0f, 3.15f, 0f), Vector3.one * 0.85f);
            lens.transform.localRotation = Quaternion.Euler(45f, 45f, 0f);

            Transform emitter = NewChild(root.transform, "Emitter", new Vector3(0f, 3.15f, 0f));
            var beamGo = new GameObject("Beam");
            beamGo.transform.SetParent(root.transform, false);
            var beam = beamGo.AddComponent<LineRenderer>();
            beam.positionCount = 2;
            beam.useWorldSpace = true;
            beam.sharedMaterial = m.LaserBeam;
            beam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            beam.receiveShadows = false;
            beam.alignment = LineAlignment.View;
            beam.widthMultiplier = new LaserConfig().beamWidth;
            beam.enabled = false;

            Transform anchor = NewChild(root.transform, "WireAnchor", new Vector3(0f, 3.8f, 0f));

            var col = root.AddComponent<CapsuleCollider>();
            col.direction = 1;
            col.radius = 0.9f;
            col.height = 3.7f;
            col.center = new Vector3(0f, 1.85f, 0f);

            SetRef(laser, "emitter", emitter);
            SetRef(laser, "beam", beam);
            SetRef(laser, "wireAnchor", anchor);
            return root;
        }

        // ── 보호막 발생기 (파랑): 넓은 받침 + 큰 발광 구 + 기둥 3개 + 반투명 돔 ────

        static GameObject BuildShieldGenerator(MeteorMaterials m)
        {
            var root = new GameObject("ShieldGenerator");
            var shield = root.AddComponent<ShieldGenerator>();

            Prims.Create("Base", Prims.Cylinder, m.ShieldBase, root.transform,
                new Vector3(0f, 0.2f, 0f), new Vector3(3.0f, 0.2f, 3.0f));
            Prims.Create("Pedestal", Prims.Cylinder, m.ShieldBase, root.transform,
                new Vector3(0f, 0.75f, 0f), new Vector3(1.2f, 0.35f, 1.2f));
            Prims.Create("Core", Prims.Sphere, m.ShieldGlow, root.transform, new Vector3(0f, 1.9f, 0f), Vector3.one * 1.7f);
            Prims.Create("Halo", Prims.Cylinder, m.ShieldGlow, root.transform, new Vector3(0f, 1.9f, 0f), new Vector3(2.5f, 0.03f, 2.5f));
            for (int i = 0; i < 3; i++)
            {
                float angle = i * 120f * Mathf.Deg2Rad;
                var p = new Vector3(Mathf.Sin(angle) * 1.2f, 0f, Mathf.Cos(angle) * 1.2f);
                Prims.Create("Pylon" + i, Prims.Cylinder, m.ShieldBase, root.transform, p + new Vector3(0f, 1.0f, 0f), new Vector3(0.35f, 0.8f, 0.35f));
                Prims.Create("PylonTip" + i, Prims.Sphere, m.ShieldGlow, root.transform, p + new Vector3(0f, 1.95f, 0f), Vector3.one * 0.42f);
            }

            // 돔: 건물 위치(지표)가 중심인 반투명 구. 지름은 런타임에 설정 반지름으로 다시 맞춘다 (ShieldGenerator.Awake). 콜라이더 없음.
            GameObject dome = Prims.Create("Dome", Prims.Sphere, m.ShieldDome, root.transform, Vector3.zero, Vector3.one * (new ShieldConfig().radius * 2f));
            var domeRenderer = dome.GetComponent<MeshRenderer>();
            domeRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            domeRenderer.receiveShadows = false;

            Transform anchor = NewChild(root.transform, "WireAnchor", new Vector3(0f, 3.1f, 0f));

            var col = root.AddComponent<CapsuleCollider>();
            col.direction = 1;
            col.radius = 1.6f;
            col.height = 3.2f;
            col.center = new Vector3(0f, 1.6f, 0f);

            SetRef(shield, "dome", dome.transform);
            SetRef(shield, "wireAnchor", anchor);
            return root;
        }

        // ── 레이더 (연두/황록): 낮은 받침 + 기둥(발광 띠) + 기울어진 납작한 구 접시 + 접시 앞의 받침대(가는 실린더) 끝 안테나(작은 구) ────

        static GameObject BuildRadar(MeteorMaterials m)
        {
            var root = new GameObject("Radar");
            var radar = root.AddComponent<Radar>();

            Prims.Create("Base", Prims.Cylinder, m.RadarBase, root.transform,
                new Vector3(0f, 0.15f, 0f), new Vector3(2.6f, 0.15f, 2.6f));
            Prims.Create("Pillar", Prims.Cylinder, m.RadarBase, root.transform,
                new Vector3(0f, 1.6f, 0f), new Vector3(0.7f, 1.3f, 0.7f));
            Prims.Create("Collar", Prims.Cylinder, m.RadarGlow, root.transform,
                new Vector3(0f, 1.25f, 0f), new Vector3(0.95f, 0.07f, 0.95f)); // 기둥을 두른 발광 띠 (추출기의 Ring 과 같은 방식)

            // 접시: 납작한 구를 앞(+Z)으로 35도 기울인다. 접시의 위쪽(법선)은 기울인 회전의 위쪽 축.
            Quaternion tilt = Quaternion.Euler(35f, 0f, 0f);
            Vector3 normal = tilt * Vector3.up;
            Vector3 dishCenter = new Vector3(0f, 3.15f, 0f);
            GameObject dish = Prims.Create("Dish", Prims.Sphere, m.RadarDish, root.transform, dishCenter, new Vector3(3.2f, 0.55f, 3.2f));
            dish.transform.localRotation = tilt;
            GameObject arm = Prims.Create("Arm", Prims.Cylinder, m.RadarBase, root.transform, dishCenter + normal * 0.75f, new Vector3(0.09f, 0.6f, 0.09f));
            arm.transform.localRotation = tilt;
            Prims.Create("Antenna", Prims.Sphere, m.RadarGlow, root.transform, dishCenter + normal * 1.4f, Vector3.one * 0.42f);

            Transform anchor = NewChild(root.transform, "WireAnchor", new Vector3(0f, 4.0f, 0f));

            var col = root.AddComponent<CapsuleCollider>();
            col.direction = 1;
            col.radius = 1.4f;
            col.height = 4.4f;
            col.center = new Vector3(0f, 2.2f, 0f);

            SetRef(radar, "wireAnchor", anchor);
            return root;
        }

        // ── 송전탑 (마젠타): 작은 받침 + 가는 기둥(실린더) + 기둥 아래쪽 발광 띠 + 위쪽 발광 링 + 꼭대기 작은 발광 구. 전선 고정점은 꼭대기 ────

        static GameObject BuildPylon(MeteorMaterials m)
        {
            var root = new GameObject("Pylon");
            root.AddComponent<Pylon>();

            Prims.Create("Base", Prims.Cylinder, m.PylonBase, root.transform,
                new Vector3(0f, 0.15f, 0f), new Vector3(1.6f, 0.15f, 1.6f));
            Prims.Create("Pole", Prims.Cylinder, m.PylonBase, root.transform,
                new Vector3(0f, 3.3f, 0f), new Vector3(0.3f, 3.0f, 0.3f));          // 지름 0.3m, 높이 6m (0.3 ~ 6.3m)
            Prims.Create("Band", Prims.Cylinder, m.PylonGlow, root.transform,
                new Vector3(0f, 1.2f, 0f), new Vector3(0.6f, 0.06f, 0.6f));         // 기둥 아래쪽 발광 띠
            Prims.Create("Ring", Prims.Cylinder, m.PylonGlow, root.transform,
                new Vector3(0f, 5.6f, 0f), new Vector3(1.8f, 0.04f, 1.8f));         // 위쪽 발광 링 (납작한 실린더)
            Prims.Create("Top", Prims.Sphere, m.PylonGlow, root.transform,
                new Vector3(0f, 6.65f, 0f), Vector3.one * 0.7f);                    // 꼭대기 작은 구

            Transform anchor = NewChild(root.transform, "WireAnchor", new Vector3(0f, 7.0f, 0f));

            var col = root.AddComponent<CapsuleCollider>();
            col.direction = 1;
            col.radius = 0.6f;
            col.height = 7.0f;
            col.center = new Vector3(0f, 3.5f, 0f);

            SetRef(root.GetComponent<Pylon>(), "wireAnchor", anchor);
            return root;
        }

        // ── 로켓 발사대 (하늘색): 납작한 실린더 받침 + 작은 기둥 4개 + 위에 얹은 로켓 모양 장식(실린더 몸통 + 구 코) + 발광 띠 ────

        static GameObject BuildLaunchPad(MeteorMaterials m)
        {
            var root = new GameObject("LaunchPad");
            root.AddComponent<LaunchPad>();

            Prims.Create("Base", Prims.Cylinder, m.LaunchPadBase, root.transform,
                new Vector3(0f, 0.15f, 0f), new Vector3(6.0f, 0.15f, 6.0f));          // 지름 6m, 높이 0.3m 의 납작한 받침
            for (int i = 0; i < 4; i++)
            {
                float angle = i * 90f * Mathf.Deg2Rad;
                Prims.Create("Post" + i, Prims.Cylinder, m.LaunchPadBase, root.transform,
                    new Vector3(Mathf.Sin(angle) * 2.3f, 1.5f, Mathf.Cos(angle) * 2.3f), new Vector3(0.28f, 1.2f, 0.28f)); // 받침 가장자리의 작은 기둥 (지름 0.28m, 높이 2.4m)
            }
            Prims.Create("Ring", Prims.Cylinder, m.LaunchPadGlow, root.transform,
                new Vector3(0f, 0.33f, 0f), new Vector3(4.2f, 0.03f, 4.2f));          // 받침 위의 발광 띠
            Prims.Create("RocketBody", Prims.Cylinder, m.LaunchPadBase, root.transform,
                new Vector3(0f, 1.8f, 0f), new Vector3(1.2f, 1.5f, 1.2f));            // 장식 로켓 몸통: 지름 1.2m, 높이 3m (0.3 ~ 3.3m)
            Prims.Create("RocketBand", Prims.Cylinder, m.LaunchPadGlow, root.transform,
                new Vector3(0f, 1.2f, 0f), new Vector3(1.28f, 0.07f, 1.28f));         // 몸통을 두른 발광 띠
            Prims.Create("RocketNose", Prims.Sphere, m.LaunchPadGlow, root.transform,
                new Vector3(0f, 3.5f, 0f), Vector3.one * 1.2f);                       // 장식 로켓의 코 (구)

            Transform anchor = NewChild(root.transform, "WireAnchor", new Vector3(0f, 4.4f, 0f));

            var col = root.AddComponent<CapsuleCollider>();
            col.direction = 1;
            col.radius = 2.6f;
            col.height = 4.2f;
            col.center = new Vector3(0f, 2.1f, 0f);

            SetRef(root.GetComponent<LaunchPad>(), "wireAnchor", anchor);
            return root;
        }

        // ── 송신기 (레몬): 납작한 받침 + 어두운 상자 + 상자를 두른 발광 띠 + 가는 기둥(실린더) + 기둥 위의 가로 날개 + 꼭대기 작은 구 (안테나 지점 = 구의 중심, 높이 6m) ────

        static GameObject BuildTransmitter(MeteorMaterials m)
        {
            var root = new GameObject("Transmitter");
            root.AddComponent<Transmitter>();

            Prims.Create("Base", Prims.Cylinder, m.TransmitterBase, root.transform,
                new Vector3(0f, 0.15f, 0f), new Vector3(2.4f, 0.15f, 2.4f));             // 받침: 지름 2.4m, 높이 0.3m
            Prims.Create("Box", Prims.Cube, m.TransmitterBase, root.transform,
                new Vector3(0f, 1.1f, 0f), new Vector3(1.3f, 1.6f, 1.3f));                // 상자: 0.3 ~ 1.9m
            Prims.Create("Band", Prims.Cube, m.TransmitterGlow, root.transform,
                new Vector3(0f, 1.0f, 0f), new Vector3(1.36f, 0.14f, 1.36f));             // 상자를 두른 발광 띠
            Prims.Create("Mast", Prims.Cylinder, m.TransmitterBase, root.transform,
                new Vector3(0f, 3.85f, 0f), new Vector3(0.22f, 1.95f, 0.22f));            // 기둥: 지름 0.22m, 높이 3.9m (1.9 ~ 5.8m)
            Prims.Create("Vane", Prims.Cube, m.TransmitterGlow, root.transform,
                new Vector3(0f, 5.0f, 0f), new Vector3(1.9f, 0.07f, 0.4f));               // 기둥 위쪽의 가로 날개 (발광)
            Prims.Create("Tip", Prims.Sphere, m.TransmitterGlow, root.transform,
                new Vector3(0f, 6.0f, 0f), Vector3.one * 0.7f);                           // 꼭대기 작은 구: 중심이 안테나 지점 (높이 6m = transmission.antennaHeight)

            Transform anchor = NewChild(root.transform, "WireAnchor", new Vector3(0f, 6.4f, 0f));

            var col = root.AddComponent<CapsuleCollider>();
            col.direction = 1;
            col.radius = 0.9f;
            col.height = 6.4f;
            col.center = new Vector3(0f, 3.2f, 0f);

            SetRef(root.GetComponent<Transmitter>(), "wireAnchor", anchor);
            return root;
        }

        // ── 수신기 (장밋빛): 납작한 받침 + 기둥(실린더) + 옆의 작은 상자 + 위를 향한 납작한 원판(실린더) + 원판 위 중심 구 + 가장자리의 작은 구 2개 (꼭대기 높이 6m) ────

        static GameObject BuildReceiver(MeteorMaterials m)
        {
            var root = new GameObject("Receiver");
            root.AddComponent<Receiver>();

            Prims.Create("Base", Prims.Cylinder, m.ReceiverBase, root.transform,
                new Vector3(0f, 0.15f, 0f), new Vector3(2.4f, 0.15f, 2.4f));             // 받침: 지름 2.4m, 높이 0.3m
            Prims.Create("Post", Prims.Cylinder, m.ReceiverBase, root.transform,
                new Vector3(0f, 2.6f, 0f), new Vector3(0.35f, 2.3f, 0.35f));              // 기둥: 지름 0.35m, 높이 4.6m (0.3 ~ 4.9m)
            Prims.Create("Box", Prims.Cube, m.ReceiverBase, root.transform,
                new Vector3(0.95f, 0.8f, 0f), new Vector3(0.9f, 1.0f, 0.7f));             // 기둥 옆의 작은 제어 상자
            Prims.Create("Dish", Prims.Cylinder, m.ReceiverGlow, root.transform,
                new Vector3(0f, 5.0f, 0f), new Vector3(2.8f, 0.11f, 2.8f));               // 위를 향한 납작한 원판 (발광): 지름 2.8m, 높이 0.22m
            Prims.Create("Core", Prims.Sphere, m.ReceiverGlow, root.transform,
                new Vector3(0f, 5.55f, 0f), Vector3.one * 0.9f);                          // 원판 위 중심 구: 꼭대기 6.0m (= transmission.antennaHeight)
            Prims.Create("OrbA", Prims.Sphere, m.ReceiverGlow, root.transform,
                new Vector3(1.25f, 5.2f, 0f), Vector3.one * 0.42f);                       // 원판 가장자리의 작은 구
            Prims.Create("OrbB", Prims.Sphere, m.ReceiverGlow, root.transform,
                new Vector3(-1.25f, 5.2f, 0f), Vector3.one * 0.42f);

            Transform anchor = NewChild(root.transform, "WireAnchor", new Vector3(0f, 6.4f, 0f));

            var col = root.AddComponent<CapsuleCollider>();
            col.direction = 1;
            col.radius = 1.2f;
            col.height = 6.2f;
            col.center = new Vector3(0f, 3.1f, 0f);

            SetRef(root.GetComponent<Receiver>(), "wireAnchor", anchor);
            return root;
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
