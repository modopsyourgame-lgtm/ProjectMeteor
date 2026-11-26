using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ProjectMeteor.EditorTools
{
    /// <summary>
    /// 우주선(Spaceship) PBR 텍스처 6장 (3차 2단계). 원본은 아트 저장소 <c>D:\Unity\MeteorArt\textures\Spaceship\</c> (읽기 전용)이고 <c>Assets/Art/Textures/Spaceship/</c> 에 복사해 뒀다 (목록과 SHA-256 은 <c>Docs/ArtModelSources.txt</c>).
    /// 6장은 모두 2048x2048 이고 같은 UV 아틀라스를 쓴다. 재질(<see cref="ArtMaterials"/> 의 Art_Ship_*)이 쓰는 것은 4장이다:
    ///  - BaseColor (sRGB) = 기본 색 / Normal (Normal Map) = 노멀 맵 / MetallicSmoothness (sRGB 끔, R = 금속성, A = 매끄러움) = 금속성 · 스무스니스 맵 / Emission (sRGB) = 발광 맵 (Emissive 슬롯에만).
    ///  - Roughness · Metallic 단독 맵은 DCC(Blender) 용이라 재질에 쓰지 않는다: 선형(sRGB 끔)으로 가져오고 밉맵은 만들지 않는다.
    /// 가져오기 규칙은 <see cref="ArtTexturePostprocessor"/> 가 이 폴더의 PNG 를 가져올 때마다 다시 적용한다 (아트 쪽이 같은 이름으로 덮어써도 설정이 유지된다).
    /// 규칙은 파일 이름의 마지막 밑줄 뒤(BaseColor, Normal ...)로 고르므로 같은 폴더에 같은 이름 규칙의 복사본을 둘 수 있다 (시험이 이용한다).
    /// </summary>
    public static class ArtTextures
    {
        public const string SpaceshipDir = "Assets/Art/Textures/Spaceship";

        /// <summary>텍스처 최대 크기 (원본이 2048x2048 이다)</summary>
        public const int MaxSize = 2048;

        /// <summary>맵 이름 (파일 이름 <c>Spaceship_&lt;맵&gt;.png</c> 의 맵)</summary>
        public const string BaseColor = "BaseColor", Emission = "Emission", Normal = "Normal", MetallicSmoothness = "MetallicSmoothness", Roughness = "Roughness", Metallic = "Metallic";

        /// <summary>6장 전부</summary>
        public static readonly string[] SpaceshipMaps = { BaseColor, Normal, MetallicSmoothness, Emission, Roughness, Metallic };

        /// <summary>재질이 쓰는 4장 (밉맵 있음)</summary>
        public static readonly string[] UsedMaps = { BaseColor, Normal, MetallicSmoothness, Emission };

        /// <summary>DCC 전용 2장 (재질에 쓰지 않는다)</summary>
        public static readonly string[] DccOnlyMaps = { Roughness, Metallic };

        /// <summary>맵 하나의 가져오기 규칙</summary>
        public sealed class Rule
        {
            public readonly TextureImporterType Type;
            public readonly bool SRgb;
            public readonly TextureImporterAlphaSource Alpha;
            public readonly bool Mipmaps;

            public Rule(TextureImporterType type, bool srgb, TextureImporterAlphaSource alpha, bool mipmaps)
            {
                Type = type;
                SRgb = srgb;
                Alpha = alpha;
                Mipmaps = mipmaps;
            }
        }

        public static string PathOf(string map) => SpaceshipDir + "/Spaceship_" + map + ".png";

        public static Texture2D Load(string map) => AssetDatabase.LoadAssetAtPath<Texture2D>(PathOf(map));

        /// <summary>이 폴더 안의 PNG 인가 (하위 폴더 포함)</summary>
        public static bool IsSpaceshipTexturePath(string assetPath)
        {
            return assetPath != null
                && assetPath.StartsWith(SpaceshipDir + "/", StringComparison.Ordinal)
                && assetPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>파일 이름의 마지막 밑줄 뒤 (Spaceship_Normal.png -> Normal). 밑줄이 없으면 파일 이름 전체</summary>
        public static string MapOf(string assetPath)
        {
            string name = Path.GetFileNameWithoutExtension(assetPath);
            int underscore = name.LastIndexOf('_');
            return underscore >= 0 ? name.Substring(underscore + 1) : name;
        }

        /// <summary>맵의 가져오기 규칙 (규칙에 없는 이름은 null - 건드리지 않는다)</summary>
        public static Rule RuleOf(string map)
        {
            switch (map)
            {
                case BaseColor:
                case Emission:
                    return new Rule(TextureImporterType.Default, true, TextureImporterAlphaSource.None, true);
                case Normal:
                    return new Rule(TextureImporterType.NormalMap, false, TextureImporterAlphaSource.None, true);
                case MetallicSmoothness:
                    return new Rule(TextureImporterType.Default, false, TextureImporterAlphaSource.FromInput, true);   // A = 매끄러움이라 알파를 살린다
                case Roughness:
                case Metallic:
                    return new Rule(TextureImporterType.Default, false, TextureImporterAlphaSource.None, false);
                default:
                    return null;
            }
        }

        /// <summary>
        /// 텍스처 가져오기 설정: 맵마다 색 공간 · 종류 · 밉맵(<see cref="RuleOf"/>), 최대 크기 2048, 보통 품질 압축, 알파는 투명도가 아니다. 아틀라스라 가장자리는 Clamp 로 둔다.
        /// 규칙에 없는 이름의 파일은 건드리지 않는다.
        /// </summary>
        public static void ApplyImporterSettings(TextureImporter ti)
        {
            Rule rule = RuleOf(MapOf(ti.assetPath));
            if (rule == null) return;

            ti.textureType = rule.Type;
            ti.sRGBTexture = rule.SRgb;
            ti.alphaSource = rule.Alpha;
            ti.alphaIsTransparency = false;
            ti.mipmapEnabled = rule.Mipmaps;
            ti.maxTextureSize = MaxSize;
            ti.textureCompression = TextureImporterCompression.Compressed;
            ti.crunchedCompression = false;
            ti.isReadable = false;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.filterMode = FilterMode.Bilinear;
            ti.anisoLevel = rule.Mipmaps ? 4 : 1;
        }

        /// <summary>설정이 규칙과 다른 곳을 문장으로 돌려준다 (없으면 빈 목록). 테스트가 쓴다.</summary>
        public static List<string> CheckImporterSettings(TextureImporter ti)
        {
            var problems = new List<string>();
            Rule rule = RuleOf(MapOf(ti.assetPath));
            if (rule == null)
            {
                problems.Add("규칙에 없는 텍스처 이름: " + ti.assetPath);
                return problems;
            }
            if (ti.textureType != rule.Type) problems.Add("종류가 " + rule.Type + " 가 아님: " + ti.textureType);
            if (rule.Type != TextureImporterType.NormalMap)
            {
                // Normal Map 종류는 sRGB · 알파 소스를 Unity 가 알아서 다루므로(인스펙터에도 없다) 비교하지 않는다
                if (ti.sRGBTexture != rule.SRgb) problems.Add("sRGB 가 " + rule.SRgb + " 가 아님");
                if (ti.alphaSource != rule.Alpha) problems.Add("알파 소스가 " + rule.Alpha + " 가 아님: " + ti.alphaSource);
            }
            if (ti.alphaIsTransparency) problems.Add("알파를 투명도로 쓰고 있음");
            if (ti.mipmapEnabled != rule.Mipmaps) problems.Add("밉맵이 " + rule.Mipmaps + " 가 아님");
            if (ti.maxTextureSize != MaxSize) problems.Add("최대 크기가 " + MaxSize + " 가 아님: " + ti.maxTextureSize);
            if (ti.textureCompression != TextureImporterCompression.Compressed) problems.Add("압축이 보통 품질이 아님: " + ti.textureCompression);
            return problems;
        }

        /// <summary>
        /// build 가 재질을 만들기 전에 부른다: 6장이 모두 있고 가져오기 설정이 규칙과 같은지 보고, 다르면 규칙을 적용해 다시 가져온다.
        /// (후처리기는 '가져올 때'만 적용된다 - 후처리기가 생기기 전에 가져온 텍스처나 설정이 어긋난 .meta 를 바로잡는다.) 다시 가져온 경로 목록을 돌려준다.
        /// </summary>
        public static List<string> EnsureSpaceshipImported()
        {
            var reimported = new List<string>();
            foreach (string map in SpaceshipMaps)
            {
                string path = PathOf(map);
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null && File.Exists(path))
                {
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);   // 파일은 있는데 아직 가져오지 않았다
                    importer = AssetImporter.GetAtPath(path) as TextureImporter;
                }
                if (importer == null)
                {
                    throw new InvalidOperationException("우주선 텍스처를 찾지 못했습니다: " + path + " (아트 저장소의 textures\\Spaceship 에서 복사해야 한다)");
                }
                if (CheckImporterSettings(importer).Count == 0) continue;

                ApplyImporterSettings(importer);
                importer.SaveAndReimport();   // 다시 가져올 때 후처리기가 같은 규칙을 한 번 더 적용한다 (같은 값)
                reimported.Add(path);
            }
            return reimported;
        }
    }

    /// <summary><c>Assets/Art/Textures/Spaceship</c> 의 PNG 를 가져올 때마다 <see cref="ArtTextures.ApplyImporterSettings"/> 를 적용한다 (나중에 텍스처를 교체해도 설정이 유지된다).</summary>
    public sealed class ArtTexturePostprocessor : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!ArtTextures.IsSpaceshipTexturePath(assetPath)) return;
            ArtTextures.ApplyImporterSettings((TextureImporter)assetImporter);
        }
    }
}
