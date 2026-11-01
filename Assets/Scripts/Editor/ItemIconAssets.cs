using System.IO;
using UnityEditor;
using UnityEngine;

namespace ProjectMeteor.EditorTools
{
    /// <summary>기본 임시 아이콘만 생성한다. 사용자 아이콘/기존 PNG의 픽셀은 덮어쓰지 않는다.</summary>
    public static class ItemIconAssets
    {
        public const string IconDir = "Assets/Textures/ItemIcons";

        public static void Populate(GameConfig config)
        {
            if (config.inventory == null || config.inventory.items == null) return;
            MaterialFactory.EnsureFolder(IconDir);
            bool changed = false;
            foreach (ItemDefinition item in config.inventory.items)
            {
                if (item == null || item.icon != null) continue;
                string glyph = Glyph(item.id);
                if (glyph == null) continue;
                string path = IconDir + "/" + item.id + ".png";
                Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (sprite == null)
                {
                    if (!File.Exists(path)) WriteIcon(path, glyph);
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                    var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                    if (importer == null) throw new InvalidDataException("Item icon importer missing: " + path);
                    importer.textureType = TextureImporterType.Sprite;
                    importer.spriteImportMode = SpriteImportMode.Single;
                    importer.sRGBTexture = true;
                    importer.mipmapEnabled = false;
                    importer.alphaIsTransparency = true;
                    importer.filterMode = FilterMode.Point;
                    importer.textureCompression = TextureImporterCompression.Uncompressed;
                    importer.SaveAndReimport();
                    sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                }
                if (sprite == null) throw new InvalidDataException("Item icon Sprite missing: " + path);
                item.icon = sprite; changed = true;
            }
            if (changed) EditorUtility.SetDirty(config);
        }

        static string Glyph(ItemId id)
        {
            switch (id)
            {
                case ItemId.Pistol: return "11110/10001/10001/11110/10000/10000/10000";
                case ItemId.GatherTool: return "01111/10000/10000/10111/10001/10001/01111";
                case ItemId.Wood: return "10001/10001/10001/10101/10101/11011/10001";
                case ItemId.Ore: return "01110/10001/10001/10001/10001/10001/01110";
                default: return null;
            }
        }

        static void WriteIcon(string path, string glyph)
        {
            const int size = 32, scale = 3;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
            var pixels = new Color32[size * size];
            Color inkColor = UiKit.PanelColor; inkColor.a = 1;
            Color32 background = UiKit.Accent, ink = inkColor;
            for (int i = 0; i < pixels.Length; i++) pixels[i] = background;
            string[] rows = glyph.Split('/');
            for (int y = 0; y < rows.Length; y++)
            for (int x = 0; x < rows[y].Length; x++)
            {
                if (rows[y][x] != '1') continue;
                for (int dy = 0; dy < scale; dy++)
                for (int dx = 0; dx < scale; dx++)
                    pixels[(5 + (6 - y) * scale + dy) * size + 8 + x * scale + dx] = ink;
            }
            texture.SetPixels32(pixels); texture.Apply();
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
        }
    }
}
