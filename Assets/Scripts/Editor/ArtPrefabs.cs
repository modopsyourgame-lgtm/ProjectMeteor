using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ProjectMeteor.EditorTools
{
    /// <summary>
    /// 아트(MeteorArt) 모델로 만드는 게임 프리팹 (에셋 연결 2단계). 임시 기본 도형의 시각부를 없애고 '회전 0 인 부모(Visual) > 가져온 모델(FBX 인스턴스)' 구조로 바꾼다.
    /// 가져온 모델 루트의 회전(X -90° 등 FBX 좌표 변환)은 초기화하지 않는다 (0 으로 돌리면 방향이 틀어진다). 게임 로직 컴포넌트 · PrefabCatalog 참조 · 기존 테스트가 쓰는 구조(루트의 Building 컴포넌트,
    /// 루트의 콜라이더, WireAnchor)는 그대로 둔다. 모델 안의 노드(회전 부품 · 소켓)는 이름으로 찾는다 (모델 파일을 같은 이름으로 교체해도 이어진다).
    /// 콜라이더는 메시 콜라이더가 아니라 모델 크기에 맞춘 박스/캡슐이다 (추출기는 지상 부분만: 지하 드릴은 지면 아래로 들어가 보이지 않는다).
    /// </summary>
    public static class ArtPrefabs
    {
        /// <summary>건물 옆에 세우는 전선 기둥과 모델 가장자리 사이의 간격 (m)</summary>
        public const float PoleGap = 1.0f;

        /// <summary>모델 FBX 를 부모 아래에 놓는다 (프리팹 인스턴스로 연결 - 모델 파일을 교체하면 프리팹도 따라간다). 모델 루트의 회전은 건드리지 않는다.</summary>
        public static GameObject Instantiate(string modelName, Transform parent)
        {
            GameObject asset = ArtModelInspector.Load(modelName);
            if (asset == null) throw new System.InvalidOperationException("아트 모델을 찾지 못했습니다: " + ArtModels.PathOf(modelName) + " (ArtModels.EnsureReady 가 먼저 돌아야 한다)");
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localScale = Vector3.one;
            return instance;
        }

        /// <summary>회전 0 인 부모 'Visual' 을 만들고 그 아래에 모델을 놓는다. 모델 인스턴스를 돌려준다.</summary>
        public static GameObject AddVisual(Transform root, string modelName, string visualName = "Visual")
        {
            var visual = new GameObject(visualName);
            visual.transform.SetParent(root, false);
            return Instantiate(modelName, visual.transform);
        }

        /// <summary>모델 크기 (모델 에셋 루트 기준 축 정렬 경계, Unity 축: y = 위)</summary>
        public static Bounds BoundsOf(string modelName)
        {
            ArtModelInspector.Info info = ArtModelInspector.Inspect(modelName);
            if (info == null || !info.HasBounds) throw new System.InvalidOperationException("모델 경계를 읽지 못했습니다: " + modelName);
            return info.Bounds;
        }

        public static Transform Node(GameObject modelInstance, string nodeName)
        {
            Transform t = ArtModelInspector.FindNode(modelInstance.transform, nodeName);
            if (t == null) throw new System.InvalidOperationException(modelInstance.name + " 에 노드 " + nodeName + " 가 없습니다");
            return t;
        }

        // ── 콜라이더 (모델 크기에 맞춘 기본 도형, 루트에 하나) ───

        /// <summary>서 있는 모델용 캡슐: 반지름 = 바닥 폭/깊이 중 작은 쪽의 절반, 높이 = 모델 높이 (지하 부분은 뺀다)</summary>
        public static CapsuleCollider AddCapsule(GameObject root, Bounds modelBounds)
        {
            float height = Mathf.Max(0.1f, modelBounds.max.y);
            var col = root.AddComponent<CapsuleCollider>();
            col.direction = 1;
            col.radius = Mathf.Min(modelBounds.extents.x, modelBounds.extents.z);
            col.height = height;
            col.center = new Vector3(0f, height * 0.5f, 0f);
            return col;
        }

        /// <summary>지상 부분을 감싸는 박스 (모델 경계의 가로/세로, 높이는 지면(y=0)부터 모델 꼭대기까지)</summary>
        public static BoxCollider AddBox(GameObject root, Bounds modelBounds)
        {
            float height = Mathf.Max(0.1f, modelBounds.max.y);
            var col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(modelBounds.center.x, height * 0.5f, modelBounds.center.z);
            col.size = new Vector3(modelBounds.size.x, height, modelBounds.size.z);
            return col;
        }

        // ── 전선 기둥 ────────────────────────────────────────

        /// <summary>
        /// 건물 옆(모델 오른쪽 가장자리 + <see cref="PoleGap"/>)에 전선 기둥(WirePole 모델)을 세우고 그 Socket_Wire 를 돌려준다.
        /// 전선(WireView) · 송전탑 연결선(PylonLinkView)은 건물의 WireAnchor 끼리 잇는데, 그 WireAnchor 가 이 소켓이다 ("전선은 Socket_Wire 사이에 연결").
        /// </summary>
        public static Transform AddWirePole(Transform root, Bounds buildingBounds)
        {
            var holder = new GameObject("WirePole");
            holder.transform.SetParent(root, false);
            holder.transform.localPosition = new Vector3(buildingBounds.max.x + PoleGap, 0f, 0f);
            GameObject pole = Instantiate("WirePole", holder.transform);
            return Node(pole, "Socket_Wire");
        }

        // ── 건물 ─────────────────────────────────────────────

        public static GameObject BuildExtractor(int level)
        {
            string model = "Extractor_Lv" + level;
            var root = new GameObject("Extractor_L" + level);
            var extractor = root.AddComponent<Extractor>();
            GameObject instance = AddVisual(root.transform, model);
            Bounds b = BoundsOf(model);
            AddBox(root, b); // 지상 부분만 (지하 드릴 깊이 4/7/11/16/22m 는 지면 아래)
            Transform anchor = AddWirePole(root.transform, b);
            PrefabFactory.SetInt(extractor, "level", level);
            PrefabFactory.SetRef(extractor, "wireAnchor", anchor);
            AddExtractorMotion(root, instance, level);
            ModelCombiner.Bake(root, ExtractorMovingNodes(instance, level));
            return root;
        }

        /// <summary>추출기에서 따로 움직이는 노드: 드릴 · 기어 · (Lv5) 보조 드릴 · 피스톤 슬라이더 (이름은 <see cref="AddExtractorMotion"/> 과 같다)</summary>
        static List<Transform> ExtractorMovingNodes(GameObject instance, int level)
        {
            string prefix = "Extractor_Lv" + level;
            var nodes = new List<Transform> { Node(instance, prefix + "_Drill"), Node(instance, prefix + "_Gear") };
            if (level == 5)
            {
                nodes.Add(Node(instance, prefix + "_AuxDrill_01"));
                nodes.Add(Node(instance, prefix + "_AuxDrill_02"));
            }
            int pistons = level <= 3 ? 2 : 4;
            for (int i = 1; i <= pistons; i++) nodes.Add(Node(instance, prefix + "_Piston_0" + i + "_Slider"));
            return nodes;
        }

        /// <summary>드릴 · 기어 · (Lv5) 보조 드릴 · 피스톤 슬라이더 노드를 이름으로 찾아 움직임 컴포넌트에 잇는다 (슬라이더 수: Lv1~3 두 개, Lv4~5 네 개).</summary>
        static void AddExtractorMotion(GameObject root, GameObject instance, int level)
        {
            string prefix = "Extractor_Lv" + level;
            var motion = root.AddComponent<ExtractorMotion>();
            PrefabFactory.SetRef(motion, "drill", Node(instance, prefix + "_Drill"));
            PrefabFactory.SetRef(motion, "gear", Node(instance, prefix + "_Gear"));
            var aux = level == 5 ? new Object[] { Node(instance, prefix + "_AuxDrill_01"), Node(instance, prefix + "_AuxDrill_02") } : new Object[0];
            PrefabFactory.SetRefs(motion, "auxDrills", aux);
            int pistons = level <= 3 ? 2 : 4;
            var sliders = new Object[pistons];
            for (int i = 0; i < pistons; i++) sliders[i] = Node(instance, prefix + "_Piston_0" + (i + 1) + "_Slider");
            PrefabFactory.SetRefs(motion, "sliders", sliders);
            var so = new SerializedObject(motion);
            so.FindProperty("strokeMeters").floatValue = ArtModels.ExtractorPistonStroke[level - 1];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static GameObject BuildTurret()
        {
            var root = new GameObject("Turret");
            var turret = root.AddComponent<Turret>();
            GameObject model = AddVisual(root.transform, "Turret");
            Bounds b = BoundsOf("Turret");
            AddCapsule(root, b);
            Transform anchor = AddWirePole(root.transform, b);

            // 조준: 모델의 Yaw / Pitch 노드와 포구 소켓 두 개 (AimRig 가 노드의 실제 로컬 축으로 돌린다)
            PrefabFactory.SetRef(turret, "yawNode", Node(model, "Turret_Yaw"));
            PrefabFactory.SetRef(turret, "pitchNode", Node(model, "Turret_Pitch"));
            PrefabFactory.SetRefs(turret, "muzzles", new Object[] { Node(model, "Socket_Muzzle_01"), Node(model, "Socket_Muzzle_02") });
            PrefabFactory.SetRef(turret, "wireAnchor", anchor);
            ModelCombiner.Bake(root, new[] { Node(model, "Turret_Yaw"), Node(model, "Turret_Pitch") });
            return root;
        }

        public static GameObject BuildMissileLauncher()
        {
            var root = new GameObject("MissileLauncher");
            var launcher = root.AddComponent<MissileLauncher>();
            GameObject model = AddVisual(root.transform, "MissileLauncher");
            Bounds b = BoundsOf("MissileLauncher");
            AddCapsule(root, b);
            Transform anchor = AddWirePole(root.transform, b);

            PrefabFactory.SetRef(launcher, "yawNode", Node(model, "MissileLauncher_Yaw"));
            PrefabFactory.SetRef(launcher, "pitchNode", Node(model, "MissileLauncher_Pitch"));
            PrefabFactory.SetRefs(launcher, "sockets", new Object[]
            {
                Node(model, "Socket_Missile_01"), Node(model, "Socket_Missile_02"), Node(model, "Socket_Missile_03"), Node(model, "Socket_Missile_04"),
            });
            PrefabFactory.SetRef(launcher, "wireAnchor", anchor);
            ModelCombiner.Bake(root, new[] { Node(model, "MissileLauncher_Yaw"), Node(model, "MissileLauncher_Pitch") });
            return root;
        }

        public static GameObject BuildLaser(MeteorMaterials m)
        {
            var root = new GameObject("Laser");
            var laser = root.AddComponent<Laser>();
            GameObject model = AddVisual(root.transform, "Laser");
            Bounds b = BoundsOf("Laser");
            AddCapsule(root, b);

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

            Transform anchor = AddWirePole(root.transform, b);
            PrefabFactory.SetRef(laser, "yawNode", Node(model, "Laser_Yaw"));
            PrefabFactory.SetRef(laser, "pitchNode", Node(model, "Laser_Pitch"));
            PrefabFactory.SetRef(laser, "beamSocket", Node(model, "Socket_Beam"));
            PrefabFactory.SetRef(laser, "beam", beam);
            PrefabFactory.SetRef(laser, "wireAnchor", anchor);
            ModelCombiner.Bake(root, new[] { Node(model, "Laser_Yaw"), Node(model, "Laser_Pitch") });
            return root;
        }

        public static GameObject BuildShieldGenerator(MeteorMaterials m)
        {
            var root = new GameObject("ShieldGenerator");
            var shield = root.AddComponent<ShieldGenerator>();
            AddVisual(root.transform, "ShieldGenerator");
            Bounds b = BoundsOf("ShieldGenerator");
            AddCapsule(root, b);

            // 돔: 건물 위치(지표)가 중심인 반투명 구 (기존 처리 유지). 지름은 런타임에 설정 반지름으로 다시 맞춘다 (ShieldGenerator.Awake). 콜라이더 없음.
            GameObject dome = Prims.Create("Dome", Prims.Sphere, m.ShieldDome, root.transform, Vector3.zero, Vector3.one * (new ShieldConfig().radius * 2f));
            var domeRenderer = dome.GetComponent<MeshRenderer>();
            domeRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            domeRenderer.receiveShadows = false;

            Transform anchor = AddWirePole(root.transform, b);
            PrefabFactory.SetRef(shield, "dome", dome.transform);
            PrefabFactory.SetRef(shield, "wireAnchor", anchor);
            ModelCombiner.Bake(root, new Transform[0]);   // 돔(Dome)은 합치지 않는다
            return root;
        }

        public static GameObject BuildRadar()
        {
            var root = new GameObject("Radar");
            var radar = root.AddComponent<Radar>();
            GameObject model = AddVisual(root.transform, "Radar");
            Bounds b = BoundsOf("Radar");
            AddBox(root, b);
            Transform anchor = AddWirePole(root.transform, b);
            PrefabFactory.SetRef(radar, "dish", Node(model, "Radar_Dish"));
            PrefabFactory.SetRef(radar, "wireAnchor", anchor);
            ModelCombiner.Bake(root, new[] { Node(model, "Radar_Dish") });
            return root;
        }

        public static GameObject BuildPylon()
        {
            var root = new GameObject("Pylon");
            var pylon = root.AddComponent<Pylon>();
            GameObject model = AddVisual(root.transform, "PowerTower");
            Bounds b = BoundsOf("PowerTower");
            AddBox(root, b);
            PrefabFactory.SetRef(pylon, "wireAnchor", Node(model, "Socket_Wire")); // 송전탑은 자기 꼭대기 소켓이 전선 고정점이다 (따로 기둥을 세우지 않는다)
            ModelCombiner.Bake(root, new Transform[0]);
            return root;
        }

        public static GameObject BuildLaunchPad()
        {
            var root = new GameObject("LaunchPad");
            var pad = root.AddComponent<LaunchPad>();
            AddVisual(root.transform, "LaunchPad");
            Bounds b = BoundsOf("LaunchPad");
            AddBox(root, b);
            Transform anchor = AddWirePole(root.transform, b);
            PrefabFactory.SetRef(pad, "wireAnchor", anchor);
            ModelCombiner.Bake(root, new Transform[0]);
            return root;
        }

        public static GameObject BuildTransmitter()
        {
            var root = new GameObject("Transmitter");
            var relay = root.AddComponent<Transmitter>();
            GameObject model = AddVisual(root.transform, "InterplanetaryTransmitter");
            Bounds b = BoundsOf("InterplanetaryTransmitter");
            AddCapsule(root, b);
            Transform anchor = AddWirePole(root.transform, b);
            PrefabFactory.SetRef(relay, "yawNode", Node(model, "InterplanetaryTransmitter_Yaw"));
            PrefabFactory.SetRef(relay, "dish", Node(model, "InterplanetaryTransmitter_Dish"));
            PrefabFactory.SetRef(relay, "beamSocket", Node(model, "Socket_Beam"));
            PrefabFactory.SetRef(relay, "wireAnchor", anchor);
            ModelCombiner.Bake(root, new[] { Node(model, "InterplanetaryTransmitter_Yaw"), Node(model, "InterplanetaryTransmitter_Dish") });
            return root;
        }

        public static GameObject BuildReceiver()
        {
            var root = new GameObject("Receiver");
            var relay = root.AddComponent<Receiver>();
            GameObject model = AddVisual(root.transform, "InterplanetaryReceiver");
            Bounds b = BoundsOf("InterplanetaryReceiver");
            AddCapsule(root, b);
            Transform anchor = AddWirePole(root.transform, b);
            PrefabFactory.SetRef(relay, "yawNode", Node(model, "InterplanetaryReceiver_Yaw"));
            PrefabFactory.SetRef(relay, "dish", Node(model, "InterplanetaryReceiver_Dish"));
            PrefabFactory.SetRef(relay, "beamSocket", Node(model, "Socket_Beam"));
            PrefabFactory.SetRef(relay, "wireAnchor", anchor);
            ModelCombiner.Bake(root, new[] { Node(model, "InterplanetaryReceiver_Yaw"), Node(model, "InterplanetaryReceiver_Dish") });
            return root;
        }

        // ── 플레이어 / 권총 ──────────────────────────────────

        /// <summary>
        /// 플레이어: 루트(컨트롤러 · 카메라 리그 · 권총 · 상호작용 · 건설 + 캡슐 콜라이더) + 'Model'(회전 0 부모) 아래에 Player 모델(Humanoid) 과 권총 모델.
        /// 에셋 연결 5단계: 자세(차렷) · 권총(3인칭 오른손 / 1인칭 카메라 앞) · 1인칭에서 몸체 숨김(그림자 유지)은 PlayerAvatar 가 맡는다. 발사 위치는 권총의 Socket_Muzzle.
        /// </summary>
        public static GameObject BuildPlayer()
        {
            var root = new GameObject("Player");
            var controller = root.AddComponent<PlayerController>();
            var rig = root.AddComponent<PlayerCameraRig>();
            var pistolWeapon = root.AddComponent<PistolWeapon>();
            root.AddComponent<PlayerInteractor>();
            root.AddComponent<BuildController>();

            var col = root.AddComponent<CapsuleCollider>();
            col.direction = 1;
            col.radius = 0.4f;
            col.height = 1.8f;
            col.center = new Vector3(0f, 0.9f, 0f);

            Transform model = PrefabFactory.NewChild(root.transform, "Model", Vector3.zero);
            GameObject body = Instantiate("Player", model);
            GameObject pistol = Instantiate("Pistol", model);
            pistol.transform.localPosition = new Vector3(0.32f, 1.0f, 0.2f);   // 프리팹에서의 자리: PlayerAvatar 가 시작할 때 오른손 뼈로 옮긴다
            Transform muzzle = Node(pistol, "Socket_Muzzle");

            // 자세 · 권총 · 1인칭 숨김은 PlayerAvatar 가 맡는다: 팔 뼈 / 손 / 손바닥 방향 뼈 / 권총 소켓을 이름으로 이어 둔다
            var avatar = model.gameObject.AddComponent<PlayerAvatar>();
            PrefabFactory.SetRef(avatar, "animator", body.GetComponent<Animator>());
            PrefabFactory.SetRef(avatar, "bodyRoot", body.transform);
            PrefabFactory.SetRef(avatar, "hips", Node(body, "Hips"));
            PrefabFactory.SetRef(avatar, "leftUpperArm", Node(body, "LeftUpperArm"));
            PrefabFactory.SetRef(avatar, "leftLowerArm", Node(body, "LeftLowerArm"));
            PrefabFactory.SetRef(avatar, "rightUpperArm", Node(body, "RightUpperArm"));
            PrefabFactory.SetRef(avatar, "rightLowerArm", Node(body, "RightLowerArm"));
            PrefabFactory.SetRef(avatar, "rightHand", Node(body, "RightHand"));
            PrefabFactory.SetRef(avatar, "rightMiddleProximal", Node(body, "RightMiddleProximal"));
            PrefabFactory.SetRef(avatar, "pistol", pistol.transform);
            PrefabFactory.SetRef(avatar, "pistolGrip", Node(pistol, "Socket_Grip"));
            PrefabFactory.SetRef(avatar, "pistolMuzzle", muzzle);

            PrefabFactory.SetRef(controller, "body", col);
            PrefabFactory.SetRef(rig, "avatar", avatar);
            PrefabFactory.SetRef(pistolWeapon, "muzzle", muzzle);
            return root;
        }

        // ── 미사일 / 운석 / 파편 ────────────────────────────

        public static GameObject BuildMissile(MeteorMaterials m)
        {
            var root = new GameObject("Missile");
            root.AddComponent<Missile>();
            GameObject model = AddVisual(root.transform, "Missile");

            // 꼬리 불꽃 궤적: 배기 소켓(Socket_Exhaust)에서 나온다
            Transform exhaust = PrefabFactory.NewChild(root.transform, "Trail", root.transform.InverseTransformPoint(Node(model, "Socket_Exhaust").position));
            var trail = exhaust.gameObject.AddComponent<TrailRenderer>();
            trail.sharedMaterial = m.MissileTrail;
            trail.time = 0.35f;
            trail.minVertexDistance = 0.25f;
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.4f), new Keyframe(1f, 0f));
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.alignment = LineAlignment.View;
            return root;
        }

        /// <summary>운석: 루트(Meteor + 구 콜라이더 지름 1, 런타임에 루트 스케일 = 운석 지름) + 변형 3종 중 하나를 생성 때 무작위로 고르는 시각부. 시각부 스케일 = 1/모델 지름 (루트 스케일이 곱해져 설정 지름이 된다).</summary>
        public static GameObject BuildMeteor(string name, string sizeName, float artDiameter)
        {
            var root = new GameObject(name);
            root.AddComponent<Meteor>();
            var pivot = new GameObject("Visual");
            pivot.transform.SetParent(root.transform, false);
            pivot.transform.localScale = Vector3.one / artDiameter;
            var variants = new GameObject[3];
            for (int v = 0; v < 3; v++) variants[v] = Instantiate("Meteor_" + sizeName + "_0" + (v + 1), pivot.transform);

            var col = root.AddComponent<SphereCollider>();
            col.radius = 0.5f; // 루트 스케일(= 지름)이 곱해져 실제 반지름이 된다.
            AddVariants(root, variants, pivot.transform);
            return root;
        }

        /// <summary>파편: 모델 3종 중 하나를 생성 때 무작위로 (지름 0.5m 모델 그대로)</summary>
        public static GameObject BuildDebris()
        {
            var root = new GameObject("Debris");
            root.AddComponent<Debris>();
            var pivot = new GameObject("Visual");
            pivot.transform.SetParent(root.transform, false);
            var variants = new GameObject[3];
            for (int v = 0; v < 3; v++) variants[v] = Instantiate("Fragment_0" + (v + 1), pivot.transform);
            AddVariants(root, variants, pivot.transform);
            return root;
        }

        static void AddVariants(GameObject root, GameObject[] variants, Transform pivot)
        {
            var vv = root.AddComponent<VisualVariants>();
            var so = new SerializedObject(vv);
            SerializedProperty list = so.FindProperty("variants");
            list.arraySize = variants.Length;
            for (int i = 0; i < variants.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = variants[i];
            so.FindProperty("pivot").objectReferenceValue = pivot;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
