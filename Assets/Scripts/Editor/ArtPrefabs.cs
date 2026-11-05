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
    /// 3차 2단계: 우주선 건조소(<see cref="BuildLaunchPad"/>)의 콜라이더는 <b>갑판</b>만 감싸고(모델 전체가 아니다), 우주선(<see cref="BuildSpaceship"/>)은 건물이 아니며 <b>콜라이더가 없다</b>.
    /// 3차 3단계: 건물 옆에 자동으로 서 있던 전선 기둥(예전의 <c>AddWirePole</c>)이 없어졌다 - 건물의 전선 고정점(<c>wireAnchor</c>)은 모델의 전원 단자 <c>Socket_Power</c> 다 (<see cref="PowerSocket"/>; 송전탑은 자기 <c>Socket_Wire</c>).
    /// 전선 기둥은 플레이어가 짓는 별도 건물이다 (<see cref="BuildWirePole"/>: Mk1 / Mk2 / Mk3 세 프리팹이 같은 WirePole 모델에 Accent 재질만 다르다).
    /// </summary>
    public static class ArtPrefabs
    {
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

        /// <summary>
        /// 갑판만 감싸는 박스 (우주선 건조소): 모델 경계의 가로 · 세로, 높이는 지면(y=0)에서 deckHeight 까지.
        /// 모델 전체를 감싸는 <see cref="AddBox"/> 와 달리 갑판보다 높은 부분(모서리의 방출 탑 등)은 단단하지 않다.
        /// </summary>
        public static BoxCollider AddDeckBox(GameObject root, Bounds modelBounds, float deckHeight)
        {
            float height = Mathf.Max(0.1f, deckHeight);
            var col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(modelBounds.center.x, height * 0.5f, modelBounds.center.z);
            col.size = new Vector3(modelBounds.size.x, height, modelBounds.size.z);
            return col;
        }

        // ── 전선 고정점 · 전선 기둥 등급 색 (3차 3단계) ────────────

        /// <summary>
        /// 건물 모델의 전원 단자 <c>Socket_Power</c> (3차 3단계부터 건물의 전선 고정점 <c>Building.wireAnchor</c>). 모델 루트의 고정 자식이라 움직이는 노드(Yaw · Pitch · 접시)와 함께 돌지 않고,
        /// 로컬 +Z(= socket.forward)가 건물 바깥이다. <see cref="ArtModels.PowerSocketModels"/> 의 13종에만 있다 (송전탑 · 전선 기둥은 자기 <c>Socket_Wire</c> 를 쓴다).
        /// </summary>
        public static Transform PowerSocket(GameObject modelInstance)
        {
            return Node(modelInstance, "Socket_Power");
        }

        /// <summary>
        /// 전선 기둥 등급의 Accent 색 (Mk1 은 공유 <c>Art_Accent</c> 그대로): 모델 인스턴스의 렌더러 중 공유 Accent 재질을 쓰는 슬롯을 등급의 변형 재질(<see cref="ArtMaterials.LoadPoleAccent"/>)로 바꿔 끼운다.
        /// 슬롯 번호가 아니라 <b>재질 에셋</b>으로 찾는다 (Unity 는 쓰지 않는 슬롯을 생략할 수 있어 번호가 렌더러마다 다르다). 프리팹 인스턴스의 재정의(override)로 저장되도록 SerializedObject 로 쓴다.
        /// <see cref="ModelCombiner.Bake"/> 가 이 재질 그대로 묶으므로 합친 메시도 등급 색이고, 꺼 둔 원래 부품도 같은 재질이다 (합친 메시와 원래 부품을 화소로 비교하는 시험이 등급마다 맞는다).
        /// 바꿀 슬롯이 하나도 없으면 예외다 (세 등급이 조용히 같은 색이 되지 않게).
        /// </summary>
        static void ApplyPoleAccent(GameObject modelInstance, int tier)
        {
            if (tier <= 1) return;
            Material shared = ArtMaterials.Load("WirePole", "Accent");
            Material variant = ArtMaterials.LoadPoleAccent(tier);
            if (shared == null || variant == null)
            {
                throw new System.InvalidOperationException("전선 기둥 Accent 재질을 찾지 못했습니다 (공유 " + (shared != null) + " / Mk" + tier + " " + (variant != null) + "): ArtMaterials.EnsureAll 이 먼저 돌아야 한다");
            }

            int replaced = 0;
            foreach (Renderer r in modelInstance.GetComponentsInChildren<Renderer>(true))
            {
                var so = new SerializedObject(r);
                SerializedProperty slots = so.FindProperty("m_Materials");
                if (slots == null) continue;
                bool changed = false;
                for (int i = 0; i < slots.arraySize; i++)
                {
                    SerializedProperty slot = slots.GetArrayElementAtIndex(i);
                    if (slot.objectReferenceValue != shared) continue;
                    slot.objectReferenceValue = variant;
                    changed = true;
                    replaced++;
                }
                if (changed) so.ApplyModifiedPropertiesWithoutUndo();
            }
            if (replaced == 0)
            {
                throw new System.InvalidOperationException("WirePole 모델에서 공유 Accent 재질(" + shared.name + ")을 쓰는 슬롯을 찾지 못했습니다 - 등급 색을 바꿀 수 없다");
            }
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
            // 기존 아트 5개는 보존하고 게임용 1·3·5번 모델을 각각 1·2·3단으로 쓴다.
            PrefabFactory.SetInt(extractor, "tier", (level + 1) / 2);
            PrefabFactory.SetRef(extractor, "wireAnchor", PowerSocket(instance));   // 3차 3단계: 전선 고정점 = 모델의 전원 단자 (건물 옆 자동 전선 기둥은 없어졌다)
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

            // 조준: 모델의 Yaw / Pitch 노드와 포구 소켓 두 개 (AimRig 가 노드의 실제 로컬 축으로 돌린다)
            PrefabFactory.SetRef(turret, "yawNode", Node(model, "Turret_Yaw"));
            PrefabFactory.SetRef(turret, "pitchNode", Node(model, "Turret_Pitch"));
            PrefabFactory.SetRefs(turret, "muzzles", new Object[] { Node(model, "Socket_Muzzle_01"), Node(model, "Socket_Muzzle_02") });
            PrefabFactory.SetRef(turret, "wireAnchor", PowerSocket(model));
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

            PrefabFactory.SetRef(launcher, "yawNode", Node(model, "MissileLauncher_Yaw"));
            PrefabFactory.SetRef(launcher, "pitchNode", Node(model, "MissileLauncher_Pitch"));
            PrefabFactory.SetRefs(launcher, "sockets", new Object[]
            {
                Node(model, "Socket_Missile_01"), Node(model, "Socket_Missile_02"), Node(model, "Socket_Missile_03"), Node(model, "Socket_Missile_04"),
            });
            PrefabFactory.SetRef(launcher, "wireAnchor", PowerSocket(model));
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

            PrefabFactory.SetRef(laser, "yawNode", Node(model, "Laser_Yaw"));
            PrefabFactory.SetRef(laser, "pitchNode", Node(model, "Laser_Pitch"));
            PrefabFactory.SetRef(laser, "beamSocket", Node(model, "Socket_Beam"));
            PrefabFactory.SetRef(laser, "beam", beam);
            PrefabFactory.SetRef(laser, "wireAnchor", PowerSocket(model));
            ModelCombiner.Bake(root, new[] { Node(model, "Laser_Yaw"), Node(model, "Laser_Pitch") });
            return root;
        }

        public static GameObject BuildShieldGenerator(MeteorMaterials m)
        {
            var root = new GameObject("ShieldGenerator");
            var shield = root.AddComponent<ShieldGenerator>();
            GameObject model = AddVisual(root.transform, "ShieldGenerator");
            Bounds b = BoundsOf("ShieldGenerator");
            AddCapsule(root, b);

            // 돔: 건물 위치(지표)가 중심인 반투명 구 (기존 처리 유지). 지름은 런타임에 설정 반지름으로 다시 맞춘다 (ShieldGenerator.Awake). 콜라이더 없음.
            GameObject dome = Prims.Create("Dome", Prims.Sphere, m.ShieldDome, root.transform, Vector3.zero, Vector3.one * (new ShieldConfig().radius * 2f));
            var domeRenderer = dome.GetComponent<MeshRenderer>();
            domeRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            domeRenderer.receiveShadows = false;

            PrefabFactory.SetRef(shield, "dome", dome.transform);
            PrefabFactory.SetRef(shield, "wireAnchor", PowerSocket(model));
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
            PrefabFactory.SetRef(radar, "dish", Node(model, "Radar_Dish"));
            PrefabFactory.SetRef(radar, "wireAnchor", PowerSocket(model));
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

        /// <summary>
        /// 전선 기둥 Mk1 / Mk2 / Mk3 (3차 3단계): 플레이어가 직접 세우는 전선 중계 건물. 루트(<c>WirePole</c> 컴포넌트, 직렬화 정수 <c>tier</c> = 등급, <b>콜라이더 하나</b>) > 'Visual'(회전 0) > WirePole 모델 (프리팹 인스턴스).
        /// 세 등급이 <b>같은 모델</b>(WirePole.fbx)이고 Accent 재질만 다르다 (Mk1 = 공유 <c>Art_Accent</c>, Mk2 / Mk3 = 색만 다른 변형 <c>Art_Accent_Mk2</c> / <c>Art_Accent_Mk3</c>, <see cref="ApplyPoleAccent"/>).
        /// 루트 이름이 등급마다 달라야 한다 (<c>WirePole_Mk{등급}</c>): <see cref="ModelCombiner.Bake"/> 가 합친 메시 에셋을 (루트 이름 + 덩어리 + 재질) 이름으로 저장해서, 이름이 같으면 세 등급이 서로의 메시를 덮어쓴다.
        /// 전선 고정점(<c>Building.wireAnchor</c>)은 모델의 <c>Socket_Wire</c> (기둥 꼭대기, 높이 2m)다. 콜라이더는 다른 건물 프리팹과 똑같이 루트에 박스/캡슐 <b>하나</b>다 (조준 · 점유 겹침 시험이 루트 콜라이더 하나를 전제한다):
        /// 모델 바닥이 거의 정사각형(0.70 x 0.68m)이라 캡슐보다 모델에 꼭 맞는 박스로 한다 (전선 도구가 이 콜라이더를 겨눈다 - 작은 기둥이라 넓게 맞는 쪽이 조준하기 쉽다). 움직이는 노드가 없다.
        /// </summary>
        public static GameObject BuildWirePole(int tier)
        {
            if (tier < 1 || tier > 3) throw new System.ArgumentOutOfRangeException(nameof(tier), tier, "전선 기둥 등급은 1~3 이다");
            var root = new GameObject("WirePole_Mk" + tier);
            var pole = root.AddComponent<WirePole>();
            GameObject model = AddVisual(root.transform, "WirePole");
            Bounds b = BoundsOf("WirePole");
            AddBox(root, b);
            ApplyPoleAccent(model, tier);   // 합치기 전에 바꿔야 합친 메시가 등급 색이다
            PrefabFactory.SetInt(pole, "tier", tier);
            PrefabFactory.SetRef(pole, "wireAnchor", Node(model, "Socket_Wire"));
            ModelCombiner.Bake(root, new Transform[0]);
            return root;
        }

        /// <summary>
        /// 우주선 건조소 (2차 8단계의 로켓 발사대). 콜라이더는 <b>갑판만</b> 감싼다: 모델 가로 · 세로(15m x 15m) x 갑판 높이(<c>spaceship.shipyardDeckHeight</c>, 1.1m)의 박스 하나.
        /// 예전에는 모델 전체(높이 3m)를 감쌌는데 그러면 플레이어가 갑판에 올라서거나 그 위에 앉은 우주선 옆에 설 수 없다. 모서리의 방출 탑 네 개(높이 3m)는 갑판보다 높아 <b>더는 단단하지 않다</b>
        /// (의도한 변경: 걸어서 지나갈 수 있고 사격 · 조준 광선도 통과한다). 점유 반경(<c>build.footprint.launchPad</c>)은 가로 · 세로가 그대로라 바뀌지 않는다.
        /// </summary>
        public static GameObject BuildLaunchPad(float deckHeight)
        {
            var root = new GameObject("LaunchPad");
            var pad = root.AddComponent<LaunchPad>();
            GameObject model = AddVisual(root.transform, "LaunchPad");
            Bounds b = BoundsOf("LaunchPad");
            AddDeckBox(root, b, deckHeight);   // 우주선이 앉는 높이(spaceship.shipyardDeckHeight)와 같은 값: 콜라이더가 설정과 어긋나지 않게 build 때 설정에서 받는다
            PrefabFactory.SetRef(pad, "wireAnchor", PowerSocket(model));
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
            PrefabFactory.SetRef(relay, "yawNode", Node(model, "InterplanetaryTransmitter_Yaw"));
            PrefabFactory.SetRef(relay, "dish", Node(model, "InterplanetaryTransmitter_Dish"));
            PrefabFactory.SetRef(relay, "beamSocket", Node(model, "Socket_Beam"));
            PrefabFactory.SetRef(relay, "wireAnchor", PowerSocket(model));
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
            PrefabFactory.SetRef(relay, "yawNode", Node(model, "InterplanetaryReceiver_Yaw"));
            PrefabFactory.SetRef(relay, "dish", Node(model, "InterplanetaryReceiver_Dish"));
            PrefabFactory.SetRef(relay, "beamSocket", Node(model, "Socket_Beam"));
            PrefabFactory.SetRef(relay, "wireAnchor", PowerSocket(model));
            ModelCombiner.Bake(root, new[] { Node(model, "InterplanetaryReceiver_Yaw"), Node(model, "InterplanetaryReceiver_Dish") });
            return root;
        }

        // ── 우주선 (3차 2단계) ───────────────────────────────

        // 배기 불꽃의 수치 (명세): 수명 약 0.35초, 시작 속도 약 22, 시작 크기 약 0.9 (수명 동안 줄어든다), 최대 입자 200개. 방출률은 0 이다 (우주선 코드가 추력에 맞춰 올린다).
        const float ExhaustLifetime = 0.35f;
        const float ExhaustSpeed = 22f;
        const float ExhaustSize = 0.9f;
        const float ExhaustConeAngle = 4f;        // 좁은 원뿔의 반각 (도)
        const float ExhaustNozzleRadius = 0.3f;   // 원뿔 밑면(노즐) 반지름 (m)
        const int ExhaustMaxParticles = 200;

        /// <summary>
        /// 우주선: 루트(Spaceship 컴포넌트, <b>콜라이더 없음</b> - 조준 · 사격 · 건설 판정에 걸리지 않고 땅은 코드가 천체의 해석 구와 건조소 갑판으로 본다) > 'Visual'(회전 0) > 아트 모델 Spaceship (프리팹 인스턴스).
        /// 건물이 아니다 (Building 컴포넌트 없음, 전선 기둥 없음). 모델 안의 노드를 이름으로 찾아 컴포넌트에 잇는다: 착륙 다리 Spaceship_Gear_01~03 (노드의 로컬 X 둘레로 접고 편다) · 탑승 Socket_Board · 조종석 Socket_Cockpit ·
        /// 배기 Socket_Exhaust_01/02 (소켓의 forward 가 배기 방향 = 뒤) · 무장 Socket_Weapon_01/02 (비어 있다). 배기 파티클은 배기 소켓마다 자식 'Exhaust' 에 하나씩 만든다 (<see cref="AddExhaust"/>).
        /// 착륙 다리 세 개는 <b>움직이는 노드</b>다: ModelCombiner 에 넘겨 선체 덩어리와 따로, 다리마다 독립 덩어리로 합친다 (안 넘기면 다리 부품이 선체에 구워져 다리가 접히지 않는다).
        /// </summary>
        public static GameObject BuildSpaceship(MeteorMaterials m)
        {
            var root = new GameObject("Spaceship");
            var ship = root.AddComponent<Spaceship>();
            GameObject model = AddVisual(root.transform, "Spaceship");

            Transform[] gears = { Node(model, "Spaceship_Gear_01"), Node(model, "Spaceship_Gear_02"), Node(model, "Spaceship_Gear_03") };
            Transform boardSocket = Node(model, "Socket_Board");
            Transform cockpitSocket = Node(model, "Socket_Cockpit");
            Transform[] exhaustSockets = { Node(model, "Socket_Exhaust_01"), Node(model, "Socket_Exhaust_02") };
            Transform[] weaponSockets = { Node(model, "Socket_Weapon_01"), Node(model, "Socket_Weapon_02") };

            var exhaustParticles = new Object[exhaustSockets.Length];
            for (int i = 0; i < exhaustSockets.Length; i++) exhaustParticles[i] = AddExhaust(exhaustSockets[i], m.ShipExhaust);

            PrefabFactory.SetRefs(ship, "gearNodes", new Object[] { gears[0], gears[1], gears[2] });
            PrefabFactory.SetRef(ship, "boardSocket", boardSocket);
            PrefabFactory.SetRef(ship, "cockpitSocket", cockpitSocket);
            PrefabFactory.SetRefs(ship, "exhaustSockets", new Object[] { exhaustSockets[0], exhaustSockets[1] });
            PrefabFactory.SetRefs(ship, "weaponSockets", new Object[] { weaponSockets[0], weaponSockets[1] });
            PrefabFactory.SetRefs(ship, "exhaustParticles", exhaustParticles);

            ModelCombiner.Bake(root, gears);   // 다리 세 개는 움직이는 노드: 선체와 따로 합쳐 각자의 노드 아래에 둔다
            return root;
        }

        /// <summary>
        /// 배기 불꽃 하나: 배기 소켓의 자식 'Exhaust' 에 파티클 시스템을 만든다. 소켓과 같은 위치 · 방향이고(위치 0 · 회전 0) 소켓의 로컬 +Z(= forward)가 배기 방향(뒤)이다 - 원뿔(Cone) 모양의 발사 방향도 로컬 +Z 다.
        /// 반복 재생 · 월드 공간 시뮬레이션(우주선이 움직이면 입자가 뒤에 남아 궤적이 된다) · 방출률 0 (우주선 코드가 추력에 맞춰 올린다). 좁은 원뿔, 수명 0.35초, 시작 속도 22, 시작 크기 0.9(수명 동안 줄어든다),
        /// 시작 색 뜨거운 주황빛 흰색 -> 수명 동안 투명한 주황 (정점 색), 최대 입자 200개, 그림자 없음. 재질은 더하기 파티클 재질(ShipExhaust).
        /// </summary>
        static ParticleSystem AddExhaust(Transform socket, Material material)
        {
            var go = new GameObject("Exhaust");
            go.transform.SetParent(socket, false);

            var ps = go.AddComponent<ParticleSystem>();

            ParticleSystem.MainModule main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.prewarm = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = ExhaustLifetime;
            main.startSpeed = ExhaustSpeed;
            main.startSize = ExhaustSize;
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.55f, 1f));
            main.gravityModifier = 0f;
            main.maxParticles = ExhaustMaxParticles;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = ExhaustConeAngle;
            shape.radius = ExhaustNozzleRadius;
            shape.radiusThickness = 1f;
            shape.position = Vector3.zero;
            shape.rotation = Vector3.zero;
            shape.scale = Vector3.one;
            shape.alignToDirection = false;

            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.5f, 0.15f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.7f, 0.4f), new GradientAlphaKey(0f, 1f) });
            ParticleSystem.ColorOverLifetimeModule colorModule = ps.colorOverLifetime;
            colorModule.enabled = true;
            colorModule.color = new ParticleSystem.MinMaxGradient(gradient);

            ParticleSystem.SizeOverLifetimeModule sizeModule = ps.sizeOverLifetime;
            sizeModule.enabled = true;
            sizeModule.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.15f));

            var particleRenderer = go.GetComponent<ParticleSystemRenderer>();
            particleRenderer.renderMode = ParticleSystemRenderMode.Billboard;
            particleRenderer.sharedMaterial = material;
            particleRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            particleRenderer.receiveShadows = false;
            particleRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            particleRenderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            return ps;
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
            root.AddComponent<GatheringController>();
            root.AddComponent<PlayerHealth>();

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
            var missile = root.AddComponent<Missile>();
            missile.enabled = false;   // 9차 5단계: 미사일 발사대의 발사관에 얹힌 채 만들어진다. 쏠 때(InitCombat)에야 켜져 날기 시작한다
            GameObject model = AddVisual(root.transform, "Missile");

            // 꼬리 불꽃 궤적: 배기 소켓(Socket_Exhaust)에서 나온다. 얹혀 있는 동안은 그리지 않는다 (InitCombat 가 켠다)
            Transform exhaust = PrefabFactory.NewChild(root.transform, "Trail", root.transform.InverseTransformPoint(Node(model, "Socket_Exhaust").position));
            var trail = exhaust.gameObject.AddComponent<TrailRenderer>();
            trail.sharedMaterial = m.MissileTrail;
            trail.time = 0.35f;
            trail.minVertexDistance = 0.25f;
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.4f), new Keyframe(1f, 0f));
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.alignment = LineAlignment.View;
            trail.emitting = false;
            PrefabFactory.SetRef(missile, "trail", trail);

            // 발사대마다 네 발이 얹혀 있으므로 부품(11개)을 재질별 메시로 합쳐 드로우콜을 줄인다 (미사일 한 발은 움직이는 노드가 없다)
            ModelCombiner.Bake(root, new Transform[0]);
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
