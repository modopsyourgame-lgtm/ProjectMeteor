using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ProjectMeteor.EditorTools
{
    /// <summary>
    /// 아트(MeteorArt) 모델의 공유 재질 (에셋 연결 1단계). 모든 모델의 재질 슬롯 이름은 Body / Mech / Accent / Emissive 네 개이고 텍스처는 없다.
    /// 슬롯 이름으로 이 재질들에 자동 연결한다 (<see cref="ArtModels.ApplyImporterSettings"/> 가 가져오기 때 재매핑).
    /// 재질은 URP Lit 이고 프로젝트 규칙대로 무광이다 (환경 반사가 없는 장면이라 스페큘러/환경 반사를 끄고 금속성 0). 발광은 HDR 값의 피크를 1.8 이하로 둔다.
    ///
    /// 색은 MeteorArt 의 <c>scripts/common.py</c> 의 COLORS (Blender 선형 값: Body (0.68, 0.76, 0.79) / Mech (0.045, 0.067, 0.09) / Accent (0.95, 0.24, 0.045) / Emissive (0.025, 0.8, 1))를
    /// 선형 -> 감마(sRGB)로 바꿔 쓴다 (Unity 재질 색은 감마 값으로 넣는다). 다만 이 프로젝트의 장면은 톤맵이 없고 항성광이 강해서(세기 2.4) 선형 0.68 은 햇빛을 받으면 통째로 1 을 넘어 하얗게 날아간다 -
    /// 그래서 밝은 슬롯은 선형 값에 노출 배율(<see cref="BodyExposure"/> 등)을 곱한다 (미리보기 PNG 의 '밝은 회백색 몸체 + 어두운 기계부 + 주황 포인트 + 청록 발광' 인상을 지키는 선에서 정했다).
    ///
    /// 모델별 변형 (사용자 허용): 운석 균열 · 파편 광석은 모델이 Emissive/Accent 슬롯에 칠한 색이 모델마다 다르다(아트 스크립트 <c>stage1.py</c> 의 recolor: 운석 주황 (0.95, 0.115, 0.012),
    /// 파편 1 청록 (0.012, 0.61, 0.72) / 파편 2 주황 (0.98, 0.22, 0.018) / 파편 3 청록-초록 (0.08, 0.75, 0.56), 몸체는 어두운 청회색 암석). 플레이어의 Emissive 는 발광 청록이 아니라 어두운 반사 바이저(<c>player_cloth.py</c>).
    ///
    /// 전선 기둥 등급 (3차 3단계): 전선 기둥 Mk1 / Mk2 / Mk3 은 같은 WirePole 모델이라 Accent 슬롯(꼭대기 접점 3개)의 색만 다르다. Mk1 은 공유 <c>Art_Accent</c> (주황빨강) 그대로이고, Mk2 는 <c>Art_Accent_Mk2</c> (호박/금색),
    /// Mk3 은 <c>Art_Accent_Mk3</c> (파랑)다. 노출 배율 · 무광 · 발광 없음은 Art_Accent 와 같고 <see cref="AllPaths"/> 에 들어간다. 모델 파일의 재질 연결(슬롯 이름 -> 공유 재질)은 그대로이고,
    /// 프리팹 빌더(ArtPrefabs.BuildWirePole)가 재질 에셋으로 찾아 바꿔 끼운다 (<see cref="PoleAccentFile"/> · <see cref="LoadPoleAccent"/>).
    ///
    /// 우주선 재질 세트 "Ship" (3차 2단계): Spaceship 모델만 색 대신 PBR 텍스처 6장(<see cref="ArtTextures"/>)을 쓴다. 슬롯 이름은 그대로 Body / Mech / Accent / Emissive 라서 슬롯마다 URP Lit 재질 4종(Art_Ship_*)을 두되,
    /// 네 재질이 <b>같은 UV 아틀라스</b>(기본 색 · 노멀 · 금속성+매끄러움)를 모두 쓰고 기본 색은 <b>흰색</b>이다 (아틀라스에 슬롯 색을 다시 곱하면 의도보다 어두워진다). 발광 맵은 Emissive 에만 연결하고(발광 색 = 흰색 x 피크 1.45)
    /// 나머지 셋은 발광을 끈다. 위의 공유/변형 17종(<see cref="AllPaths"/>)은 무광(금속성 0 · 스페큘러 끔)이지만 우주선 4종은 금속성 맵이 있어 스페큘러 · 환경 반사를 켜 둔다 (<see cref="ShipSpecularHighlights"/> ·
    /// <see cref="ShipEnvironmentReflections"/>): 이 장면은 하늘이 검어 환경 반사가 거의 없으므로 금속부가 어둡게 보이면 화면에서 보고 이 값을 조정한다.
    /// </summary>
    public static class ArtMaterials
    {
        public const string Dir = ArtModels.MaterialDir;

        /// <summary>모델 재질 슬롯 이름 (순서 고정)</summary>
        public static readonly string[] Slots = { "Body", "Mech", "Accent", "Emissive" };

        /// <summary>재질 변형 묶음 이름 (빈 문자열 = 공유 4종, SetShip = 우주선 전용 PBR 4종)</summary>
        public const string SetShared = "", SetMeteor = "Meteor", SetFrag1 = "Frag1", SetFrag2 = "Frag2", SetFrag3 = "Frag3", SetPlayer = "Player", SetShip = "Ship";

        /// <summary>
        /// 우주선 발광 맵에 곱하는 발광 색의 피크 (흰색 x 이 값). 프로젝트 규칙: 발광 피크 1.8 이하, 블룸이 색을 흰색 쪽으로 끌어서 1.45.
        /// 참고 (텍스처를 직접 읽어 잰 값): Spaceship_Emission 은 발광 화소가 아틀라스의 0.8% 뿐이고 가장 밝은 채널이 sRGB 33/255 (선형 0.015)라서, 흰색 x 1.45 의 실제 발광은 최대 약 0.02 - 화면에서 거의 보이지 않고 블룸(임계값 0.9)도 걸리지 않는다.
        /// 눈에 띄게 하려면 이 값을 키워야 하는데 프로젝트 규칙(1.8)과 부딪히므로 사람이 화면에서 보고 정한다.
        /// </summary>
        public const float ShipEmissionPeak = 1.45f;

        /// <summary>
        /// 우주선 재질의 스페큘러 하이라이트 / 환경 반사 켜짐 (URP Lit 기본 상태: 금속성 맵의 효과를 살린다). 이 장면은 하늘이 검어 환경 반사가 거의 없고 항성광의 스페큘러 하이라이트만 남으므로
        /// 금속부가 어둡게 보일 수 있다 - 화면(스크린샷)에서 보고 이 값을 조정한다. 바꾸면 `-Mode build` 가 재질을 다시 쓴다.
        /// 참고 (텍스처를 직접 읽어 잰 값): 기본 색 맵은 어두운 올리브(쓰는 화소의 선형 평균 0.035, 최대 0.08), 금속성은 쓰는 화소의 평균 0.65 (아틀라스 전체의 21%가 0.5 초과), 매끄러움 평균 0.58 -
        /// 환경 반사가 검으면 금속부는 항성광이 닿는 하이라이트만 밝고 나머지는 거의 검게 보일 것이다.
        /// </summary>
        public static readonly bool ShipSpecularHighlights = true, ShipEnvironmentReflections = true;

        // 노출 배율: 선형 반사율에 곱한다 (톤맵 없는 장면 + 항성광 세기 2.4 에서 흰색으로 날아가지 않게)
        const float BodyExposure = 0.42f;
        const float MechExposure = 1.6f;    // 어두운 기계부: 그늘(파란 보조광뿐)에서 새까맣게 묻히지 않도록 살짝 올린다 (스크린샷 A1~A6 에서 확인)
        const float AccentExposure = 0.45f;
        const float RockExposure = 1.4f;

        /// <summary>발광 피크 (최대 채널). 톤맵이 없고 블룸이 색을 흰색 쪽으로 끌어서 1.4~1.5 가 적당하다 (프로젝트 함정 4단계). 운석 균열은 1.7, 파편 광석은 1.3.</summary>
        const float EmissivePeak = 1.45f;
        const float MeteorCrackPeak = 1.7f;
        const float OrePeak = 1.3f;

        struct Def
        {
            public string File;
            public Color Base;      // 감마 (재질에 그대로 넣는 값)
            public Color Emission;  // HDR (비발광이면 검정)
            public float Smoothness;
        }

        static Color Linear(float r, float g, float b, float scale = 1f) => new Color(r * scale, g * scale, b * scale).gamma;

        static Color Emit(float r, float g, float b, float peak) => MaterialFactory.Glow(new Color(r, g, b), peak);

        static IEnumerable<Def> Defs()
        {
            // 공유 4종
            yield return new Def { File = "Art_Body", Base = Linear(0.68f, 0.76f, 0.79f, BodyExposure), Emission = Color.black, Smoothness = 0.12f };
            yield return new Def { File = "Art_Mech", Base = Linear(0.045f, 0.067f, 0.09f, MechExposure), Emission = Color.black, Smoothness = 0.2f };
            yield return new Def { File = "Art_Accent", Base = Linear(0.95f, 0.24f, 0.045f, AccentExposure), Emission = Color.black, Smoothness = 0.15f };
            // 발광: 어두운 청록 베이스 + 청록 HDR 발광 (아트의 Emissive (0.025, 0.8, 1))
            yield return new Def { File = "Art_Emissive", Base = Linear(0.0025f, 0.08f, 0.10f), Emission = Emit(0.025f, 0.8f, 1f, EmissivePeak), Smoothness = 0.1f };

            // 전선 기둥 등급 구분 (3차 3단계): 같은 WirePole 모델의 Accent 슬롯만 등급마다 색이 다르다. Mk1 은 위의 공유 Art_Accent (주황빨강, 색조 약 24도).
            // Mk2 호박/금색 (색조 약 50도), Mk3 파랑 (색조 약 218도). Mk3 의 이전 마젠타는 정상 URP Lit 이어도 밝은 면이 셰이더 오류의 분홍색과 구별되지 않아 파랑으로 정했다.
            // 노출 배율 · 무광 · 발광 없음은 Art_Accent 와 같다.
            yield return new Def { File = PoleAccentFile(2), Base = Linear(0.95f, 0.68f, 0.03f, AccentExposure), Emission = Color.black, Smoothness = 0.15f };
            yield return new Def { File = PoleAccentFile(3), Base = Linear(0.03f, 0.20f, 0.95f, AccentExposure), Emission = Color.black, Smoothness = 0.15f };

            // 암석 (운석 · 파편): 어두운 청회색 몸체/벽
            yield return new Def { File = "Art_Rock_Body", Base = Linear(0.115f, 0.135f, 0.155f, RockExposure), Emission = Color.black, Smoothness = 0.05f };
            yield return new Def { File = "Art_Rock_Mech", Base = Linear(0.05f, 0.065f, 0.08f, RockExposure), Emission = Color.black, Smoothness = 0.05f };

            // 운석 균열: 주황빨강 (Accent = 발광색의 40% 어두운 칠, Emissive = 발광)
            yield return new Def { File = "Art_Meteor_Accent", Base = Linear(0.95f, 0.115f, 0.012f, 0.40f), Emission = Color.black, Smoothness = 0.1f };
            yield return new Def { File = "Art_Meteor_Emissive", Base = Linear(0.95f, 0.115f, 0.012f, 0.08f), Emission = Emit(0.95f, 0.115f, 0.012f, MeteorCrackPeak), Smoothness = 0.1f };

            // 파편 광석 3종
            yield return new Def { File = "Art_Frag1_Accent", Base = Linear(0.012f, 0.61f, 0.72f, 0.40f), Emission = Color.black, Smoothness = 0.1f };
            yield return new Def { File = "Art_Frag1_Emissive", Base = Linear(0.012f, 0.61f, 0.72f, 0.12f), Emission = Emit(0.012f, 0.61f, 0.72f, OrePeak), Smoothness = 0.1f };
            yield return new Def { File = "Art_Frag2_Accent", Base = Linear(0.98f, 0.22f, 0.018f, 0.40f), Emission = Color.black, Smoothness = 0.1f };
            yield return new Def { File = "Art_Frag2_Emissive", Base = Linear(0.98f, 0.22f, 0.018f, 0.12f), Emission = Emit(0.98f, 0.22f, 0.018f, OrePeak), Smoothness = 0.1f };
            yield return new Def { File = "Art_Frag3_Accent", Base = Linear(0.08f, 0.75f, 0.56f, 0.40f), Emission = Color.black, Smoothness = 0.1f };
            yield return new Def { File = "Art_Frag3_Emissive", Base = Linear(0.08f, 0.75f, 0.56f, 0.12f), Emission = Emit(0.08f, 0.75f, 0.56f, OrePeak), Smoothness = 0.1f };

            // 플레이어 바이저: 불투명한 어두운 청록 (아트: base (0.012, 0.055, 0.075), 발광 (0.015, 0.12, 0.16) x 0.32 - 거의 어둡다). 환경 반사가 없는 장면이라 반짝임은 없고 은은한 청록 기운만 남긴다.
            yield return new Def { File = "Art_Player_Visor", Base = Linear(0.012f, 0.055f, 0.075f), Emission = new Color(0.03f, 0.24f, 0.32f), Smoothness = 0.3f };
        }

        /// <summary>모든 공유/변형 재질(17종: 공유 4 + 변형 11 + 전선 기둥 등급 Accent 변형 2)이 있는 에셋 경로 목록. 우주선 재질 4종은 따로 <see cref="ShipPaths"/> 에 있다 (무광이 아니라 PBR 이라 같은 점검에 묶지 않는다).</summary>
        public static IEnumerable<string> AllPaths()
        {
            foreach (Def d in Defs()) yield return PathOfFile(d.File);
        }

        /// <summary>우주선 전용 PBR 재질 4종(Art_Ship_Body / _Mech / _Accent / _Emissive)의 에셋 경로 목록</summary>
        public static IEnumerable<string> ShipPaths()
        {
            foreach (string slot in Slots) yield return PathOfFile(FileFor(SetShip, slot));
        }

        public static string PathOfFile(string file) => Dir + "/" + file + ".mat";

        /// <summary>모델 이름 -> 재질 변형 묶음 이름</summary>
        public static string SetOf(string modelName)
        {
            if (modelName.StartsWith("Meteor_")) return SetMeteor;
            switch (modelName)
            {
                case "Fragment_01": return SetFrag1;
                case "Fragment_02": return SetFrag2;
                case "Fragment_03": return SetFrag3;
                case "Player": return SetPlayer;
                case "Spaceship": return SetShip;
                default: return SetShared;
            }
        }

        /// <summary>묶음 + 슬롯 이름 -> 재질 파일 이름 (변형이 없는 슬롯은 공유 재질)</summary>
        public static string FileFor(string set, string slot)
        {
            switch (set)
            {
                case SetMeteor:
                    if (slot == "Body") return "Art_Rock_Body";
                    if (slot == "Mech") return "Art_Rock_Mech";
                    return "Art_Meteor_" + slot;
                case SetFrag1:
                case SetFrag2:
                case SetFrag3:
                    if (slot == "Body") return "Art_Rock_Body";
                    if (slot == "Mech") return "Art_Rock_Mech";
                    return "Art_" + set + "_" + slot;
                case SetPlayer:
                    if (slot == "Emissive") return "Art_Player_Visor";
                    break;
                case SetShip:
                    return "Art_Ship_" + slot;
            }
            return "Art_" + slot;
        }

        /// <summary>모델의 슬롯에 연결할 재질 에셋 (없으면 null)</summary>
        public static Material Load(string modelName, string slot)
        {
            return AssetDatabase.LoadAssetAtPath<Material>(PathOfFile(FileFor(SetOf(modelName), slot)));
        }

        /// <summary>전선 기둥 등급(1~3)의 Accent 재질 파일 이름: Mk1 = 공유 <c>Art_Accent</c>, Mk2 = <c>Art_Accent_Mk2</c>, Mk3 = <c>Art_Accent_Mk3</c> (같은 WirePole 모델에 Accent 색만 다르다)</summary>
        public static string PoleAccentFile(int tier)
        {
            switch (tier)
            {
                case 2: return "Art_Accent_Mk2";
                case 3: return "Art_Accent_Mk3";
                default: return "Art_Accent";
            }
        }

        /// <summary>전선 기둥 등급(1~3)의 Accent 재질 에셋 (없으면 null)</summary>
        public static Material LoadPoleAccent(int tier)
        {
            return AssetDatabase.LoadAssetAtPath<Material>(PathOfFile(PoleAccentFile(tier)));
        }

        /// <summary>
        /// 재질을 만들거나 갱신한다 (이미 있으면 같은 에셋 - GUID 유지). 색을 고쳐도 모델 쪽 참조가 끊기지 않는다.
        /// 공유/변형 17종과 우주선 PBR 4종(<see cref="EnsureShip"/>)을 같은 build 단계에서 만든다.
        /// </summary>
        public static void EnsureAll()
        {
            MaterialFactory.EnsureFolder(Dir);
            foreach (Def d in Defs())
            {
                MaterialFactory.LitAt(PathOfFile(d.File), d.Base, d.Emission, d.Smoothness);
            }
            EnsureShip();
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// 우주선 재질 4종을 만들거나 갱신한다 (같은 에셋 - GUID 유지, 모델의 재질 재매핑이 끊기지 않는다). 텍스처 6장의 가져오기 설정을 먼저 확인한다 (<see cref="ArtTextures.EnsureSpaceshipImported"/>;
        /// 텍스처가 없으면 예외 - 재질이 텍스처 없이 만들어지면 우주선이 하얗게 나온다).
        /// 네 재질 모두: 기본 색 흰색 + 기본 색 맵 + 노멀 맵 + 금속성/매끄러움 맵(R 금속성, A 매끄러움, 스무스니스 배율 1). 발광 맵은 Emissive 에만(발광 색 = 흰색 x <see cref="ShipEmissionPeak"/>), 나머지 셋은 발광 끔.
        /// </summary>
        public static void EnsureShip()
        {
            ArtTextures.EnsureSpaceshipImported();
            Texture2D baseMap = ArtTextures.Load(ArtTextures.BaseColor);
            Texture2D normalMap = ArtTextures.Load(ArtTextures.Normal);
            Texture2D metallicSmoothnessMap = ArtTextures.Load(ArtTextures.MetallicSmoothness);
            Texture2D emissionMap = ArtTextures.Load(ArtTextures.Emission);
            if (baseMap == null || normalMap == null || metallicSmoothnessMap == null || emissionMap == null)
            {
                throw new System.InvalidOperationException("우주선 텍스처를 불러오지 못했습니다: " + ArtTextures.SpaceshipDir);
            }

            Color glow = new Color(ShipEmissionPeak, ShipEmissionPeak, ShipEmissionPeak, 1f);
            foreach (string slot in Slots)
            {
                bool glows = slot == "Emissive";
                MaterialFactory.PbrLitAt(PathOfFile(FileFor(SetShip, slot)), Color.white, baseMap, normalMap, metallicSmoothnessMap,
                    glows ? emissionMap : null, glows ? glow : Color.black, ShipSpecularHighlights, ShipEnvironmentReflections);
            }
        }

        /// <summary>모든 재질이 에셋으로 있는가</summary>
        public static bool AllExist()
        {
            foreach (string path in AllPaths())
            {
                if (AssetDatabase.LoadAssetAtPath<Material>(path) == null) return false;
            }
            return true;
        }
    }
}
