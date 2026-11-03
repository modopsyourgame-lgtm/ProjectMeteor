using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectMeteor.EditorTools
{
    /// <summary>프로토타입에 쓰는 머티리얼 묶음. 발광체는 URP Lit, 파티클과 전술 범위선은 전용 Unlit 재질.</summary>
    public sealed class MeteorMaterials
    {
        public Material Planet, Wire, Tracer, Spark, Impact, PreviewValid, PreviewInvalid, Star;
        // 7차 1단계: 지도(M) 천체 모형 · 궤도선 재질 (URP Unlit 에셋). PrefabCatalog.mapMaterial 로 직렬화해 셰이더를 빌드에 싣는다
        public Material MapModel;
        // 3차 3단계: 전선 도구 미리보기의 거부(빨강) 선. 청록 Wire 와 같은 구성(Lit + 발광)의 빨강
        public Material WireInvalid;
        public Material DefenseRange;
        public Material PlayerBody, PlayerAccent, PlayerGun;
        public Material ExtractorBase;
        public readonly Material[] ExtractorLevel = new Material[5];
        public Material TurretBase, TurretHead, TurretAccent;
        // 2차 4단계 신규 방어시설 3종: 미사일(주황) / 레이저(청록) / 보호막(파랑)
        public Material LauncherBase, LauncherHead, LauncherGlow, MissileBody, MissileTrail;
        public Material LaserBase, LaserGlow, LaserBeam;
        public Material ShieldBase, ShieldGlow, ShieldDome;
        // 2차 5단계: 레이더(연두/황록) + 예상 낙하 지점 표시(붉은 주황)
        public Material RadarBase, RadarDish, RadarGlow;
        public Material ImpactMarker;
        // 2차 6단계: 송전탑(마젠타) + 송전탑 연결선
        public Material PylonBase, PylonGlow, PylonLink;
        // 2차 7단계: 소행성 (무광 회갈색, 발광 없음 - 암석 모양을 추측하지 않는다)
        public Material Asteroid;
        // 3차 2단계: 우주선 배기 불꽃 (파티클 재질: 더하기 블렌드 + 정점 색으로 색 · 투명도가 변한다). 우주선 본체의 재질은 Art_Ship_* (ArtMaterials)
        public Material ShipExhaust;
        // 2차 9단계: 송신기(레몬) / 수신기(장밋빛) + 송신기-수신기 연결선(금빛)
        public Material TransmitterBase, TransmitterGlow, ReceiverBase, ReceiverGlow, TransmissionLink;
        public readonly Material[] Meteor = new Material[3];
        public Material Debris;
    }

    public static class MaterialFactory
    {
        public const string MaterialDir = "Assets/Materials";
        public const string TextureDir = "Assets/Textures";
        public const string MeshDir = "Assets/Meshes";

        /// <summary>
        /// 발광 색의 최대 채널(피크). 톤맵 없이 블룸만 쓰므로 1을 넘는 값은 채널별로 잘려 색이 흰색으로 빠진다.
        /// 피크를 1.5 안팎으로 두면 색조(hue)를 지키면서도 블룸 임계값(1.0 미만)을 넘어 번진다.
        /// </summary>
        const float Peak = 1.6f;

        /// <summary>레벨 구분이 한눈에 되도록 색조를 멀리 떼어 놓았다. (블룸이 색을 흰색 쪽으로 끌기 때문에 가까운 색은 구분이 안 된다)</summary>
        static readonly Color[] LevelHues =
        {
            new Color(0.30f, 1.00f, 0.30f), // Lv1 초록
            new Color(0.10f, 0.95f, 1.00f), // Lv2 청록
            new Color(0.20f, 0.35f, 1.00f), // Lv3 파랑
            new Color(0.75f, 0.30f, 1.00f), // Lv4 보라
            new Color(1.00f, 0.75f, 0.15f), // Lv5 금색
        };

        /// <summary>추출기 발광 피크. 1.0 바로 위로 두어야 블룸에 번지면서도 색조가 잘리지 않는다.</summary>
        const float LevelPeak = 1.35f;

        /// <summary>
        /// 행성 지표 기본색 (sRGB). 1차 행성 텍스처(어두운 청회색 ~ 중간 청회색 얼룩)로 렌더한 지면의 평균 밝기(스크린샷 약 (57,74,93))에 맞춘 값이다.
        /// (텍스처 평균색 (0.112,0.156,0.224)로 시작했더니 지면이 약 20% 어두워서 1.25배로 올렸다)
        /// </summary>
        static readonly Color PlanetBaseColor = new Color(0.14f, 0.195f, 0.28f);

        public static Color LevelHue(int level) => LevelHues[Mathf.Clamp(level, 1, 5) - 1];

        /// <summary>색조는 유지하고 가장 큰 채널이 peak가 되도록 맞춘 HDR 발광 색.</summary>
        internal static Color Glow(Color hue, float peak = Peak)
        {
            float m = hue.maxColorComponent;
            return m > 0f ? new Color(hue.r / m * peak, hue.g / m * peak, hue.b / m * peak, 1f) : Color.black;
        }

        public static MeteorMaterials CreateAll(GameConfig config)
        {
            EnsureFolder(MaterialDir);
            EnsureFolder(TextureDir);

            var m = new MeteorMaterials();
            // 행성 표면은 큐브스피어 청크(면 전체 기준 연속 UV)라서 위경도(equirect) 텍스처를 쓰지 않는다.
            // 기본색은 한 가지 청회색(이전 행성 텍스처의 평균색, 톤 유지), 발광은 타일 테두리의 청록 선(약 1km 간격 격자), 지면 디테일은 약 4m 타일.
            // (타일을 반복하는 큰 얼룩 텍스처는 우주에서 보면 반복 무늬가 눈에 띄어 쓰지 않는다.
            //  이전 equirect 텍스처 PlanetSurface.png / PlanetGrid.png 와 LoadOrGenerate 는 7단계 소행성 후보로 남겨 둔다.)
            Texture2D planetEmission = EnsureFaceGridTexture();

            m.Planet = Lit("Planet", PlanetBaseColor, Glow(new Color(0.25f, 0.85f, 1f)), 0.1f, null, planetEmission);
            ApplyGroundDetail(m.Planet, EnsureDetailTexture());
            // 에셋에도 기본 설정 기준의 타일링을 넣어 둔다. (런타임에는 PlanetSurface 가 설정값으로 다시 정한다)
            PlanetSurface.ApplyTiling(m.Planet, config.planet.radius, config.planetSurface);
            EditorUtility.SetDirty(m.Planet);

            m.Wire = Lit("Wire", Color.black, Glow(new Color(0.35f, 0.95f, 1.4f), 1.7f), 0f);
            // 거부(빨강) 전선 (3차 3단계): 길이 초과 · 연결 수 초과 · 다른 천체 · 자원 부족이면 전선 도구 미리보기가 청록 대신 이 재질이다. 청록 Wire 와 같은 구성(검은 베이스 + HDR 발광)이고 발광 피크 1.6 (1.8 이하, 톤맵 없음).
            // 초록 · 파랑 성분을 거의 0 으로 둔다: 발광 선형 0.2 는 화면(sRGB)에서 0.48 이라 분홍빛이 되지만 1.6 x 0.03 = 0.048 은 0.24 라서 붉은색이 남는다.
            m.WireInvalid = Lit("WireInvalid", Color.black, Glow(new Color(1f, 0.03f, 0.02f), 1.6f), 0f);
            m.Tracer = Lit("Tracer", Color.black, Glow(new Color(1f, 0.85f, 0.4f), 1.8f), 0f);
            m.DefenseRange = DefenseRangeOverlay();
            m.Spark = Lit("Spark", Color.black, Glow(new Color(1f, 0.55f, 0.2f), 1.8f), 0f);
            m.Star = Lit("Star", Color.black, Glow(new Color(0.8f, 0.85f, 1.1f), 1.2f), 0f);
            m.Star.SetFloat("_Cull", 0f); // 양면
            m.MapModel = UnlitAt(MaterialDir + "/MapModel.mat", Color.white);

            m.Impact = Transparent(Lit("ImpactRange", new Color(1f, 0.5f, 0.15f, 0.35f), Glow(new Color(1f, 0.45f, 0.1f), 1.0f), 0f));
            m.PreviewValid = Transparent(Lit("PreviewValid", new Color(0.2f, 1f, 0.55f, 0.38f), Glow(new Color(0.2f, 1f, 0.55f), 0.8f), 0f));
            m.PreviewInvalid = Transparent(Lit("PreviewInvalid", new Color(1f, 0.2f, 0.2f, 0.38f), Glow(new Color(1f, 0.2f, 0.2f), 0.8f), 0f));

            m.PlayerBody = Lit("PlayerBody", new Color(0.82f, 0.88f, 0.95f), Color.black, 0.15f);
            m.PlayerAccent = Lit("PlayerAccent", new Color(0.05f, 0.1f, 0.12f), Glow(new Color(0.2f, 0.9f, 1f)), 0.1f);
            m.PlayerGun = Lit("PlayerGun", new Color(0.2f, 0.2f, 0.24f), Color.black, 0.2f);

            m.ExtractorBase = Lit("ExtractorBase", new Color(0.22f, 0.26f, 0.32f), Color.black, 0.2f);
            for (int i = 0; i < 5; i++)
            {
                m.ExtractorLevel[i] = Lit("ExtractorLv" + (i + 1), new Color(0.05f, 0.07f, 0.1f), Glow(LevelHues[i], LevelPeak), 0.2f);
            }

            m.TurretBase = Lit("TurretBase", new Color(0.24f, 0.25f, 0.29f), Color.black, 0.2f);
            m.TurretHead = Lit("TurretHead", new Color(0.32f, 0.35f, 0.40f), Color.black, 0.25f);
            m.TurretAccent = Lit("TurretAccent", new Color(0.1f, 0.06f, 0.03f), Glow(new Color(1f, 0.45f, 0.1f), 1.7f), 0.1f);

            // 신규 방어시설 3종의 발광 피크는 1.4~1.5 (톤맵이 없고 블룸이 색을 흰색 쪽으로 끌어서, 1.6~1.8 로 두면 청록/파랑이 하얗게 떠 서로 구분이 안 된다)
            // 미사일 발사대 (주황): 어두운 회색 몸체 + 주황 발광 포구/줄무늬. 미사일 본체는 어둡고 탄두/꼬리만 주황
            m.LauncherBase = Lit("LauncherBase", new Color(0.20f, 0.21f, 0.24f), Color.black, 0.2f);
            m.LauncherHead = Lit("LauncherHead", new Color(0.30f, 0.30f, 0.33f), Color.black, 0.25f);
            m.LauncherGlow = Lit("LauncherGlow", new Color(0.10f, 0.05f, 0.02f), Glow(new Color(1f, 0.36f, 0.03f), 1.5f), 0.1f); // 초록 성분이 0.55 를 넘으면 블룸에서 노랗게 뜬다
            m.MissileBody = Lit("MissileBody", new Color(0.26f, 0.26f, 0.30f), Color.black, 0.2f);
            m.MissileTrail = Lit("MissileTrail", Color.black, Glow(new Color(1f, 0.36f, 0.03f), 1.5f), 0f);

            // 레이저 (청록): 검청색 방첨탑 + 청록 발광 선/마름모 렌즈, 빔은 밝은 청록
            m.LaserBase = Lit("LaserBase", new Color(0.12f, 0.16f, 0.18f), Color.black, 0.25f);
            m.LaserGlow = Lit("LaserGlow", new Color(0.02f, 0.08f, 0.08f), Glow(new Color(0.05f, 1f, 0.8f), 1.45f), 0.1f);
            m.LaserBeam = Lit("LaserBeam", Color.black, Glow(new Color(0.1f, 1f, 0.9f), 1.5f), 0f);

            // 보호막 발생기 (파랑): 남색 받침 + 파란 발광 구/기둥 끝, 돔은 반투명 파랑.
            // 돔은 양면(앞면+뒷면 두 겹)이고 premultiplied 블렌드라 발광이 알파로 줄지 않고 두 겹이 그대로 더해진다 -> 발광 피크 0.08 (두 겹 0.16).
            // 플레이어가 돔 안에 서서 하늘을 올려다봐도 거슬리지 않게 아주 옅게 둔다. 충돌 순간에만 ShieldGenerator 가 프로퍼티 블록으로 발광을 최대 4배(피크 0.32)까지 올린다. 모두 발광 피크 1.8 이하.
            m.ShieldBase = Lit("ShieldBase", new Color(0.13f, 0.15f, 0.26f), Color.black, 0.2f);
            m.ShieldGlow = Lit("ShieldGlow", new Color(0.03f, 0.05f, 0.12f), Glow(new Color(0.12f, 0.3f, 1f), 1.4f), 0.1f);
            m.ShieldDome = Transparent(Lit("ShieldDome", new Color(0.2f, 0.45f, 1f, 0.06f), Glow(new Color(0.15f, 0.35f, 1f), 0.08f), 0f));
            m.ShieldDome.SetFloat("_Cull", 0f);

            // 레이더 (연두/황록): 어두운 받침 + 접시(빛을 받아 모양이 보이는 올리브색, 발광은 아주 약하게) + 기둥 띠와 안테나(밝은 발광). 연두(초록 성분이 크고 빨강이 중간, 파랑은 거의 0)라서
            // 미사일 주황(빨강 우세) · 레이저 청록 · 보호막 파랑 · 추출기 Lv1 초록(파랑 성분이 빨강만큼 있는 순수 초록)과 구분된다. 발광 피크 1.45 (접시 0.3).
            // (처음에는 접시 발광을 1.0 으로 두었더니 3m 짜리 접시가 통째로 납작한 연두 원판으로 보여 모양이 사라져서 낮췄다)
            m.RadarBase = Lit("RadarBase", new Color(0.22f, 0.26f, 0.20f), Color.black, 0.2f);
            m.RadarDish = Lit("RadarDish", new Color(0.30f, 0.36f, 0.22f), Glow(new Color(0.55f, 1f, 0.05f), 0.3f), 0.15f);
            m.RadarGlow = Lit("RadarGlow", new Color(0.05f, 0.08f, 0.02f), Glow(new Color(0.55f, 1f, 0.05f), 1.45f), 0.1f);

            // 예상 낙하 지점 표시 (링 + 기둥): 붉은 주황 발광, 피크 1.3. 운석 발광(주황~빨강 피크 1.7)보다 약간 낮춰 하늘의 운석과 섞여 번지지 않게 한다.
            m.ImpactMarker = Lit("ImpactMarker", Color.black, Glow(new Color(1f, 0.22f, 0.10f), 1.3f), 0f);

            // 송전탑 (마젠타): 어두운 보랏빛 회색 받침/기둥 + 마젠타 발광 띠/링/꼭대기 구, 연결선도 같은 마젠타. 빨강이 가장 크고 파랑이 중간, 초록은 거의 없어서
            // 추출기 Lv4 보라(파랑 우세) · 미사일 주황(초록 중간) · 레이저 청록 · 보호막 파랑 · 레이더 연두 · 전선 청록과 구분된다. 발광 피크 1.45 (연결선 1.4).
            m.PylonBase = Lit("PylonBase", new Color(0.20f, 0.18f, 0.25f), Color.black, 0.2f);
            m.PylonGlow = Lit("PylonGlow", new Color(0.12f, 0.03f, 0.09f), Glow(new Color(1f, 0.08f, 0.55f), 1.45f), 0.1f);
            m.PylonLink = Lit("PylonLink", Color.black, Glow(new Color(1f, 0.08f, 0.55f), 1.4f), 0f);

            // 소행성 (2차 7단계): 무광 회갈색 한 가지 색, 발광 없음. 건물의 발광 색과 겹치지 않고 푸른 회색 행성과도 구분된다. 모양은 평범한 구 (표면 요철을 추측해 만들지 않는다).
            m.Asteroid = Lit("Asteroid", new Color(0.30f, 0.265f, 0.235f), Color.black, 0f);

            // 우주선 배기 불꽃 (3차 2단계): 더하기 파티클 재질. 기본 색 = 흰색 x 피크 1.45 (HDR 밝기), 색 · 투명도는 파티클의 정점 색이 정한다 (뜨거운 주황빛 흰색 -> 투명한 주황, ArtPrefabs.AddExhaust).
            // 우주선 본체는 PBR 텍스처 재질(Art_Ship_*, ArtMaterials)이라 여기 없다. 예전 로켓 · 발사대의 임시 도형 재질 4종은 없어졌다.
            m.ShipExhaust = ParticleAdditiveAt(MaterialDir + "/ShipExhaust.mat", new Color(ShipExhaustPeak, ShipExhaustPeak, ShipExhaustPeak, 1f), EnsureSoftDotTexture());

            // 송신기 (레몬 = 연노랑 + 연두 기운): 어두운 올리브 회색 받침/상자 + 레몬색 발광 띠/날개/꼭대기 구. 추출기 Lv5 금색(주황 기운) · 레이더 연두(초록 우세)와 색 거리 0.6 이상이고, 발광 피크 1.45.
            // 수신기 (장밋빛 = 연분홍 + 연보라 기운): 어두운 자줏빛 회색 받침/기둥 + 장밋빛 발광 원판/구. 송전탑 마젠타(초록 거의 0) · 추출기 Lv4 보라(파랑 우세)와 색 거리 0.6 이상이고, 발광 피크 1.45.
            // 둘 사이 색 거리 0.85. 연결선은 금빛 호박색(전선 청록 · 송전탑 연결선 마젠타와 구분), 피크 1.3.
            // (처음에는 상아색 (1.5, 1.43, 1.28) 이었는데 세 채널이 모두 1 을 넘어 블룸에서 하얗게 포화돼 굵은 흰 막대로 보였다 - 수정 라운드 11.
            //  가장 큰 채널만 1 을 넘기고 나머지는 1 아래라 색조가 남는다)
            m.TransmitterBase = Lit("TransmitterBase", new Color(0.22f, 0.24f, 0.19f), Color.black, 0.2f);
            m.TransmitterGlow = Lit("TransmitterGlow", new Color(0.09f, 0.10f, 0.04f), Glow(new Color(0.9f, 1f, 0.45f), 1.45f), 0.1f);
            m.ReceiverBase = Lit("ReceiverBase", new Color(0.24f, 0.19f, 0.24f), Color.black, 0.2f);
            m.ReceiverGlow = Lit("ReceiverGlow", new Color(0.10f, 0.06f, 0.09f), Glow(new Color(0.95f, 0.55f, 0.8f), 1.45f), 0.1f);
            m.TransmissionLink = Lit("TransmissionLink", Color.black, Glow(new Color(1f, 0.70f, 0.12f), 1.3f), 0f);

            m.Meteor[0] = Lit("MeteorSmall", new Color(0.09f, 0.06f, 0.05f), Glow(new Color(1f, 0.50f, 0.10f), 1.7f), 0.1f);
            m.Meteor[1] = Lit("MeteorMedium", new Color(0.09f, 0.05f, 0.05f), Glow(new Color(1f, 0.30f, 0.08f), 1.7f), 0.1f);
            m.Meteor[2] = Lit("MeteorLarge", new Color(0.08f, 0.04f, 0.05f), Glow(new Color(1f, 0.15f, 0.10f), 1.7f), 0.1f);

            m.Debris = Lit("Debris", new Color(0.1f, 0.08f, 0.02f), Glow(new Color(1f, 0.85f, 0.2f), 1.5f), 0.2f);

            AssetDatabase.SaveAssets();
            return m;
        }

        // ── 머티리얼 ────────────────────────────────────────────

        /// <summary>지표 좌표를 유지하면서 지평선 너머도 보여 주는 깊이 검사 없는 전술 범위선.</summary>
        static Material DefenseRangeOverlay()
        {
            const string path = MaterialDir + "/DefenseRange.mat";
            Shader shader = Shader.Find("ProjectMeteor/DefenseRangeOverlay");
            if (shader == null) throw new System.InvalidOperationException("DefenseRangeOverlay shader is missing.");
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            else material.shader = shader;
            material.SetColor("_BaseColor", Color.white);
            material.renderQueue = (int)RenderQueue.Transparent - 10; // 지형 뒤 범위선은 보이되 HUD 글자보다 먼저 그린다.
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>무광 URP Lit. 스페큘러와 환경 반사를 끄고 금속성을 0으로 둔다.</summary>
        static Material Lit(string name, Color baseColor, Color emission, float smoothness,
            Texture2D baseMap = null, Texture2D emissionMap = null)
        {
            return LitAt(MaterialDir + "/" + name + ".mat", baseColor, emission, smoothness, baseMap, emissionMap);
        }

        /// <summary>
        /// URP Unlit 재질 에셋 (7차 1단계: 지도 천체 모형). 에디터에서만 셰이더를 이름으로 찾고, 런타임은 이 에셋을 PrefabCatalog 의 직렬화 참조로 받는다
        /// (런타임의 Shader.Find 는 출시 플레이어에서 포함되지 않은 셰이더에 null 을 준다). 같은 경로의 에셋이 있으면 같은 에셋(GUID 유지)을 갱신한다.
        /// </summary>
        static Material UnlitAt(string path, Color baseColor)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) throw new System.InvalidOperationException("URP Unlit shader is missing.");
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            else m.shader = shader;
            m.SetColor("_BaseColor", baseColor);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>
        /// <see cref="Lit"/> 와 같은 설정을 지정한 경로의 에셋에 쓴다 (없으면 만들고, 있으면 같은 에셋(GUID 유지)을 갱신한다).
        /// 에셋 연결(MeteorArt 모델)의 공유 재질도 이 경로로 만든다 - 모델이 재질 슬롯 참조를 .meta 에 들고 있어서 GUID 가 바뀌면 안 된다.
        /// </summary>
        internal static Material LitAt(string path, Color baseColor, Color emission, float smoothness,
            Texture2D baseMap = null, Texture2D emissionMap = null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            else
            {
                m.shader = shader;
            }

            m.SetColor("_BaseColor", baseColor);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_SpecularHighlights", 0f);
            m.SetFloat("_EnvironmentReflections", 0f);
            m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            if (baseMap != null) m.SetTexture("_BaseMap", baseMap);

            if (emission.maxColorComponent > 0f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission);
                if (emissionMap != null) m.SetTexture("_EmissionMap", emissionMap);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else
            {
                m.DisableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", Color.black);
            }

            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>
        /// URP Lit을 알파 블렌딩 투명으로 바꾼다. (머티리얼 인스펙터가 하는 설정을 코드로 옮긴 것)
        /// URP 17 의 알파 블렌드는 '스페큘러 보존'(_BlendModePreserveSpecular = 1, 기본값)이면 premultiplied 로 그려진다: 소스 블렌드 One + _ALPHAPREMULTIPLY_ON 이고
        /// 셰이더가 알베도에만 알파를 곱한다 -> **발광(Emission)은 알파로 줄지 않고 화면에 그대로 더해진다.** 그래서 반투명 재질의 발광은 낮게 잡아야 한다(보호막 돔 0.08).
        /// (처음에는 소스 블렌드를 SrcAlpha 로 쓰고 키워드를 껐는데, 그 상태는 Unity 가 그래픽 모드에서 머티리얼을 다시 검증할 때 위 형태로 바뀌어
        ///  build 를 돌릴 때마다 ImpactRange / PreviewValid / PreviewInvalid 가 바뀐 것처럼 보였다. 처음부터 같은 형태로 쓴다.)
        /// </summary>
        static Material Transparent(Material m)
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_BlendModePreserveSpecular", 1f);
            m.SetFloat("_SrcBlend", (float)BlendMode.One);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            m.SetShaderPassEnabled("ShadowCaster", false);
            m.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(m);
            return m;
        }

        // ── 우주선 재질 · 배기 불꽃 (3차 2단계) ──────────────────

        /// <summary>
        /// PBR URP Lit (우주선 전용 재질 4종, <see cref="ArtMaterials"/> 의 Art_Ship_*): 같은 UV 아틀라스 텍스처를 모두 쓰고 기본 색은 흰색이다 (아틀라스에 슬롯 색을 다시 곱하면 의도보다 어두워진다).
        /// 금속성 맵 = R 금속성 / A 매끄러움 (스무스니스 배율 1), 노멀 맵, 발광 맵은 emission 이 있는 재질에만 연결한다 (없으면 발광 끔).
        /// 키워드는 URP Lit 인스펙터(LitShader.SetMaterialKeywords)가 텍스처 유무에서 정하는 것과 같은 상태로 직접 쓴다 - 그래픽 모드에서 Unity 가 재질을 다시 검증해도 바뀌지 않는다.
        /// specularHighlights / environmentReflections 를 켜 두면 URP Lit 기본 상태다 (끄면 `_*_OFF` 키워드). 같은 경로의 에셋이 있으면 같은 에셋(GUID 유지)을 갱신한다.
        /// </summary>
        internal static Material PbrLitAt(string path, Color baseColor, Texture2D baseMap, Texture2D normalMap, Texture2D metallicSmoothnessMap,
            Texture2D emissionMap, Color emission, bool specularHighlights, bool environmentReflections)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            else
            {
                m.shader = shader;
            }

            m.SetColor("_BaseColor", baseColor);
            m.SetTexture("_BaseMap", baseMap);
            m.SetTexture("_BumpMap", normalMap);
            m.SetFloat("_BumpScale", 1f);
            m.SetTexture("_MetallicGlossMap", metallicSmoothnessMap);
            m.SetFloat("_Metallic", 1f);                    // 맵이 있으면 쓰이지 않는다 (URP Lit 은 맵의 R 을 그대로 금속성으로 쓴다)
            m.SetFloat("_Smoothness", 1f);                  // 맵의 A 에 곱하는 배율
            m.SetFloat("_SmoothnessTextureChannel", 0f);    // 매끄러움 = 금속성 맵의 알파 (0 = Metallic Alpha)
            m.SetFloat("_SpecularHighlights", specularHighlights ? 1f : 0f);
            m.SetFloat("_EnvironmentReflections", environmentReflections ? 1f : 0f);
            SetKeyword(m, "_NORMALMAP", normalMap != null);
            SetKeyword(m, "_METALLICSPECGLOSSMAP", metallicSmoothnessMap != null);
            SetKeyword(m, "_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A", false);
            SetKeyword(m, "_SPECULARHIGHLIGHTS_OFF", !specularHighlights);
            SetKeyword(m, "_ENVIRONMENTREFLECTIONS_OFF", !environmentReflections);

            bool glows = emission.maxColorComponent > 0f;
            m.SetTexture("_EmissionMap", glows ? emissionMap : null);
            m.SetColor("_EmissionColor", glows ? emission : Color.black);
            SetKeyword(m, "_EMISSION", glows);
            m.globalIlluminationFlags = glows ? MaterialGlobalIlluminationFlags.RealtimeEmissive : MaterialGlobalIlluminationFlags.EmissiveIsBlack;

            EditorUtility.SetDirty(m);
            return m;
        }

        static void SetKeyword(Material m, string keyword, bool on)
        {
            if (on)
            {
                m.EnableKeyword(keyword);
            }
            else
            {
                m.DisableKeyword(keyword);
            }
        }

        /// <summary>배기 불꽃 재질의 기본 색 밝기(피크). 1.8 이하 (프로젝트 규칙: 톤맵이 없어 1 을 크게 넘으면 흰색으로 잘린다). 블룸이 색을 흰색 쪽으로 끌어서 1.45.</summary>
        const float ShipExhaustPeak = 1.45f;

        /// <summary>
        /// URP 파티클 Unlit 더하기(Additive) 재질: 파티클의 정점 색(시작 색 x 수명 동안의 색 변화)과 알파가 그대로 먹는다. 불꽃이 '뜨거운 주황빛 흰색 -> 투명한 주황'으로 변하려면 정점 색을 읽는 셰이더가 필요하다 (URP Lit 은 정점 색을 무시한다).
        /// 기본 색(_BaseColor)이 HDR 밝기를 준다 (피크 <see cref="ShipExhaustPeak"/>). 파티클 셰이더를 못 찾으면 Unlit, 그것도 없으면 Lit 로 물러난다 (시험이 셰이더 이름을 확인한다).
        /// 상태는 URP 의 BaseShaderGUI.SetupMaterialBlendModeInternal 이 투명 + 더하기에 쓰는 값과 같다 (소스 알파 / 대상 1, 깊이 쓰기 끔, 큐 Transparent) - 인스펙터가 다시 검증해도 바뀌지 않는다.
        /// </summary>
        static Material ParticleAdditiveAt(string path, Color baseColor, Texture2D baseMap)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            else
            {
                m.shader = shader;
            }

            m.SetColor("_BaseColor", baseColor);
            m.SetTexture("_BaseMap", baseMap);
            m.SetColor("_EmissionColor", Color.black);
            m.DisableKeyword("_EMISSION");
            m.SetFloat("_Surface", 1f);                                   // Transparent
            m.SetFloat("_Blend", 2f);                                     // Additive
            m.SetFloat("_BlendOp", (float)BlendOp.Add);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.One);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.DisableKeyword("_ALPHAMODULATE_ON");
            m.SetShaderPassEnabled("DepthOnly", false);
            m.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>
        /// 부드러운 점 (파티클 스프라이트): 64x64, 색은 흰색이고 알파가 가운데 1 에서 가장자리 0 으로 부드럽게 줄어든다 (제곱 감쇠). 흰 네모 대신 둥글게 번지는 불꽃 입자를 만든다.
        /// 한 번 만들면 그대로 쓴다 (이미 있으면 다시 만들지 않는다).
        /// </summary>
        static Texture2D EnsureSoftDotTexture()
        {
            const string path = TextureDir + "/SoftDot.png";
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (existing != null) return existing;

            const int size = 64;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f;
                    float dy = (y + 0.5f) / size * 2f - 1f;
                    float falloff = 1f - Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
                    byte alpha = (byte)Mathf.Clamp(Mathf.RoundToInt(falloff * falloff * 255f), 0, 255);
                    pixels[y * size + x] = new Color32(255, 255, 255, alpha);
                }
            }

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
            tex.SetPixels32(pixels);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ── 행성 메시 (촘촘한 UV 구체) ──────────────────────────

        public static Mesh EnsurePlanetMesh()
        {
            EnsureFolder(MeshDir);
            const string path = MeshDir + "/PlanetSphere.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) return existing;

            Mesh mesh = SphereMeshBuilder.Create(SphereMeshBuilder.DefaultLongitudeSegments, SphereMeshBuilder.DefaultLatitudeSegments);
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        /// <summary>
        /// 소행성 구 메시 (2차 7단계): 설정(asteroid.meshLongitudeSegments x meshLatitudeSegments)대로 만든 지름 1짜리 UV 구. 분할 수가 설정과 다르면 같은 에셋(GUID 유지)을 다시 채운다.
        /// 행성의 청크 LOD(PlanetSurface)는 쓰지 않는다: 반지름 150m 구 하나는 메시 하나로 충분하고(분할 256x128 = 걷는 높이와 보이는 면의 차이 최대 2.3cm), 소행성 5개가 카메라에 대해 초당 31~45m 로 움직여
        /// 청크 선택을 매 프레임 다시 해야 하며, 청크 재질의 격자선(행성 큐브 면 UV)은 암석에 맞지 않는다.
        /// </summary>
        public static Mesh EnsureAsteroidMesh(AsteroidConfig cfg)
        {
            EnsureFolder(MeshDir);
            const string path = MeshDir + "/AsteroidSphere.asset";
            int lon = cfg.meshLongitudeSegments, lat = cfg.meshLatitudeSegments;
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null && existing.vertexCount == (lon + 1) * (lat + 1)) return existing;

            Mesh mesh = SphereMeshBuilder.Create(lon, lat);
            mesh.name = "AsteroidSphere_" + lon + "x" + lat;
            if (existing != null)
            {
                EditorUtility.CopySerialized(mesh, existing);
                Object.DestroyImmediate(mesh);
                EditorUtility.SetDirty(existing);
                return existing;
            }
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        // ── 지면 디테일 (걷는 속도감을 주는 촘촘한 타일 격자) ────

        /// <summary>
        /// 약 4m 칸의 은은한 격자 + 얼룩. 행성 전체 텍스처(2048px)는 1픽셀이 0.5m라 발밑 디테일이 없어서
        /// 걸어도 움직이는 느낌이 약하다. URP Lit의 Detail Albedo(×2 곱셈)로 타일링해 덧입힌다.
        /// 중립색은 선형 0.5(= sRGB 188)이다. 이보다 어두우면 어두워지고 밝으면 밝아진다.
        /// </summary>
        static Texture2D EnsureDetailTexture()
        {
            const string path = TextureDir + "/PlanetDetail.png";
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (existing != null) return existing;

            const int size = 256;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float blotch = PeriodicNoise(x, y, size, 6) - 0.5f;   // 큰 얼룩
                    float patch = PeriodicNoise(x, y, size, 24) - 0.5f;   // 중간 얼룩
                    float grain = Hash2(x, y) - 0.5f;                     // 잔 알갱이
                    float v = 188f + blotch * 30f + patch * 16f + grain * 12f;
                    if (x < 2 || y < 2) v -= 62f;                         // 타일 경계선(= 칸 사이 선)
                    byte b = (byte)Mathf.Clamp(Mathf.RoundToInt(v), 0, 255);
                    pixels[y * size + x] = new Color32(b, b, b, 255);
                }
            }

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
            tex.SetPixels32(pixels);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.mipmapEnabled = true;
            importer.anisoLevel = 8;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.textureCompression = TextureImporterCompression.Uncompressed; // 얇은 선이 압축으로 뭉개지지 않게
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>타일링(칸 수)은 PlanetSurface.ApplyTiling 이 큐브 면 한 변(π/2 x 반지름)과 설정의 타일 크기로 정한다.</summary>
        static void ApplyGroundDetail(Material m, Texture2D detail)
        {
            m.SetTexture("_DetailAlbedoMap", detail);
            m.SetFloat("_DetailAlbedoMapScale", 1f);
            m.EnableKeyword("_DETAIL_MULX2");
            EditorUtility.SetDirty(m);
        }

        // ── 큐브 면 기준 지표 텍스처 (타일로 반복) ──────────────

        const int FaceTextureSize = 512;

        /// <summary>
        /// 타일 테두리를 따라 지나는 청록 발광선. 타일을 이어 붙이면 격자가 된다. (면 경계에서 어긋나는 것은 허용)
        /// 보존하는 원본 마스크: 각 경계 양쪽 9px, 전체 18px(기본 실제 주기 1047.2m에서 약 36.82m)다.
        /// 6차부터 PlanetSurface가 GameConfig의 폭/발광 배율로 런타임 마스크를 공유한다. 이 원본은 덮어쓰지 않는다.
        /// </summary>
        static Texture2D EnsureFaceGridTexture()
        {
            const string path = TextureDir + "/PlanetFaceGrid.png";
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (existing != null) return existing;

            int size = FaceTextureSize;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // 가장 가까운 테두리까지의 거리(픽셀, 타일을 이어 붙여 양쪽에서 대칭)
                    float dx = Mathf.Min(x + 0.5f, size - x - 0.5f);
                    float dy = Mathf.Min(y + 0.5f, size - y - 0.5f);
                    float d = Mathf.Min(dx, dy);
                    float line = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((d - 3f) / 6f)); // 중심 3px 는 최대, 9px 에서 0 (Mathf.SmoothStep 은 GLSL smoothstep 이 아니라 from~to 사이 보간이다)
                    pixels[y * size + x] = ToColor32(new Color(0.25f, 0.85f, 1f) * (line * 0.9f));
                }
            }
            SaveTilingTexture(path, pixels, size, TextureImporterCompression.Uncompressed);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static void SaveTilingTexture(string path, Color32[] pixels, int size, TextureImporterCompression compression)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
            tex.SetPixels32(pixels);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.mipmapEnabled = true;
            importer.anisoLevel = 8;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.maxTextureSize = 2048;
            importer.textureCompression = compression;
            importer.SaveAndReimport();
        }

        /// <summary>격자 한 칸이 cells × cells 인 값 노이즈. 가장자리를 감아서 타일로 이어 붙여도 이음매가 없다.</summary>
        static float PeriodicNoise(int x, int y, int size, int cells)
        {
            float fx = x / (float)size * cells;
            float fy = y / (float)size * cells;
            int x0 = Mathf.FloorToInt(fx), y0 = Mathf.FloorToInt(fy);
            float tx = Fade(fx - x0), ty = Fade(fy - y0);
            int x1 = (x0 + 1) % cells, y1 = (y0 + 1) % cells;
            x0 %= cells; y0 %= cells;
            float a = Mathf.Lerp(Hash2(x0 * 7919, y0 * 104729), Hash2(x1 * 7919, y0 * 104729), tx);
            float b = Mathf.Lerp(Hash2(x0 * 7919, y1 * 104729), Hash2(x1 * 7919, y1 * 104729), tx);
            return Mathf.Lerp(a, b, ty);
        }

        static float Hash2(int x, int y)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / (float)0x1000000;
            }
        }

        // ── 행성 표면 텍스처 (절차 생성) ────────────────────────

        /// <summary>
        /// 3D 노이즈로 만든 이음매 없는 행성 표면. 격자선(15도 간격)은 걸어 다니거나 행성이 도는 것을 눈으로 확인하는 기준점이다.
        /// emissionOnly = true 이면 격자선만 있는 발광 맵(절반 해상도).
        /// </summary>
        static Texture2D LoadOrGenerate(string path, bool emissionOnly)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (existing != null) return existing;

            int w = emissionOnly ? 1024 : 2048;
            int h = emissionOnly ? 512 : 1024;
            var pixels = new Color32[w * h];

            for (int y = 0; y < h; y++)
            {
                float lat = ((y + 0.5f) / h - 0.5f) * Mathf.PI;
                float latDeg = lat * Mathf.Rad2Deg;
                float cosLat = Mathf.Cos(lat);
                float sinLat = Mathf.Sin(lat);
                float latLine = LineMask(latDeg, 15f, 0.14f);

                for (int x = 0; x < w; x++)
                {
                    float lon = (x + 0.5f) / w * Mathf.PI * 2f;
                    float lonDeg = lon * Mathf.Rad2Deg;
                    float lonLine = LineMask(lonDeg, 15f, 0.14f / Mathf.Max(cosLat, 0.15f));
                    float grid = Mathf.Max(latLine, lonLine * Mathf.Clamp01(cosLat * 3f));

                    if (emissionOnly)
                    {
                        pixels[y * w + x] = ToColor32(new Color(0.25f, 0.85f, 1f) * (grid * 0.9f));
                        continue;
                    }

                    var dir = new Vector3(cosLat * Mathf.Cos(lon), sinLat, cosLat * Mathf.Sin(lon));
                    float n = Fbm(dir * 2.4f);
                    float detail = Fbm(dir * 9f + new Vector3(5.2f, 1.3f, 8.7f));
                    Color land = Color.Lerp(new Color(0.065f, 0.095f, 0.150f), new Color(0.200f, 0.270f, 0.360f), Mathf.SmoothStep(0.25f, 0.8f, n));
                    land *= 0.85f + 0.3f * detail;
                    land += new Color(0.05f, 0.10f, 0.13f) * grid;
                    land.a = 1f;
                    pixels[y * w + x] = ToColor32(land);
                }
            }

            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
            tex.SetPixels32(pixels);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.mipmapEnabled = true;
            importer.anisoLevel = 8;
            importer.wrapModeU = TextureWrapMode.Repeat;
            importer.wrapModeV = TextureWrapMode.Clamp;
            importer.maxTextureSize = 2048;
            importer.textureCompression = TextureImporterCompression.Compressed;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Color32 ToColor32(Color c)
        {
            return new Color32(
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.r * 255f), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.g * 255f), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.b * 255f), 0, 255),
                255);
        }

        /// <summary>value를 spacing 간격 격자에 맞췄을 때 가장 가까운 선까지의 거리로 만든 0~1 마스크</summary>
        static float LineMask(float valueDeg, float spacingDeg, float halfWidthDeg)
        {
            float d = Mathf.Abs(Mathf.Repeat(valueDeg + spacingDeg * 0.5f, spacingDeg) - spacingDeg * 0.5f);
            return 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(d / Mathf.Max(halfWidthDeg, 0.0001f)));
        }

        static float Fbm(Vector3 p)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            for (int i = 0; i < 4; i++)
            {
                sum += amp * Noise3(p);
                norm += amp;
                p *= 2.03f;
                amp *= 0.5f;
            }
            return sum / norm;
        }

        static float Noise3(Vector3 p)
        {
            int xi = Mathf.FloorToInt(p.x), yi = Mathf.FloorToInt(p.y), zi = Mathf.FloorToInt(p.z);
            float xf = p.x - xi, yf = p.y - yi, zf = p.z - zi;
            float u = Fade(xf), v = Fade(yf), w = Fade(zf);

            float c000 = Hash(xi, yi, zi), c100 = Hash(xi + 1, yi, zi);
            float c010 = Hash(xi, yi + 1, zi), c110 = Hash(xi + 1, yi + 1, zi);
            float c001 = Hash(xi, yi, zi + 1), c101 = Hash(xi + 1, yi, zi + 1);
            float c011 = Hash(xi, yi + 1, zi + 1), c111 = Hash(xi + 1, yi + 1, zi + 1);

            float x00 = Mathf.Lerp(c000, c100, u), x10 = Mathf.Lerp(c010, c110, u);
            float x01 = Mathf.Lerp(c001, c101, u), x11 = Mathf.Lerp(c011, c111, u);
            return Mathf.Lerp(Mathf.Lerp(x00, x10, v), Mathf.Lerp(x01, x11, v), w);
        }

        static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);

        static float Hash(int x, int y, int z)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + z * 2147483647);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / (float)0x1000000;
            }
        }

        // ── 유틸 ────────────────────────────────────────────────

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            string leaf = Path.GetFileName(path);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
