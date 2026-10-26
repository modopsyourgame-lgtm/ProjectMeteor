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
    /// </summary>
    public static class ArtMaterials
    {
        public const string Dir = ArtModels.MaterialDir;

        /// <summary>모델 재질 슬롯 이름 (순서 고정)</summary>
        public static readonly string[] Slots = { "Body", "Mech", "Accent", "Emissive" };

        /// <summary>재질 변형 묶음 이름 (빈 문자열 = 공유 4종)</summary>
        public const string SetShared = "", SetMeteor = "Meteor", SetFrag1 = "Frag1", SetFrag2 = "Frag2", SetFrag3 = "Frag3", SetPlayer = "Player";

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

        /// <summary>모든 공유/변형 재질이 있는 에셋 경로 목록</summary>
        public static IEnumerable<string> AllPaths()
        {
            foreach (Def d in Defs()) yield return PathOfFile(d.File);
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
            }
            return "Art_" + slot;
        }

        /// <summary>모델의 슬롯에 연결할 재질 에셋 (없으면 null)</summary>
        public static Material Load(string modelName, string slot)
        {
            return AssetDatabase.LoadAssetAtPath<Material>(PathOfFile(FileFor(SetOf(modelName), slot)));
        }

        /// <summary>
        /// 재질을 만들거나 갱신한다 (이미 있으면 같은 에셋 - GUID 유지). 색을 고쳐도 모델 쪽 참조가 끊기지 않는다.
        /// </summary>
        public static void EnsureAll()
        {
            MaterialFactory.EnsureFolder(Dir);
            foreach (Def d in Defs())
            {
                MaterialFactory.LitAt(PathOfFile(d.File), d.Base, d.Emission, d.Smoothness);
            }
            AssetDatabase.SaveAssets();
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
