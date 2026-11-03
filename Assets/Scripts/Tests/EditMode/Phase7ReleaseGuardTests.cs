using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 7차 1단계: 출시 플레이어에서만 드러나는 위험(런타임에 이름으로 셰이더 · 에셋 찾기)을 에디터 시험으로 막는다.
    /// 에디터에서는 Shader.Find 가 항상 성공해서 에디터 시험은 이런 오류를 보지 못한다 (H1: MapView 의 Shader.Find 가 출시 플레이어에서 null → HUD 전체가 깨졌다).
    /// 실제 플레이어로 확인하는 것은 Tools/unity-smoke.ps1.
    /// </summary>
    public sealed class Phase7ReleaseGuardTests
    {
        const string CatalogPath = "Assets/Settings/PrefabCatalog.asset";
        const string ScenePath = "Assets/Scenes/Game.unity";
        static readonly Regex NameLookup = new Regex(@"\bShader\.Find\s*\(|\bResources\.(Load|LoadAll|LoadAsync|FindObjectsOfTypeAll)\b", RegexOptions.Compiled);

        [Test]
        public void RuntimeCode_HasNoNameBasedShaderOrResourceLookup()
        {
            var hits = new List<string>();
            foreach (string file in Directory.GetFiles("Assets/Scripts/Runtime", "*.cs", SearchOption.AllDirectories))
            {
                string[] lines = File.ReadAllLines(file);
                for (int i = 0; i < lines.Length; i++)
                {
                    string code = lines[i];
                    int comment = code.IndexOf("//", System.StringComparison.Ordinal);
                    if (comment >= 0) code = code.Substring(0, comment);
                    if (NameLookup.IsMatch(code)) hits.Add(file.Replace('\\', '/') + ":" + (i + 1) + "  " + lines[i].Trim());
                }
            }
            Assert.IsEmpty(hits, "Runtime code must not look shaders/resources up by name: a player build only contains what an included asset references, so the lookup returns null there. "
                + "Reference the asset from PrefabCatalog (serialized) instead.\n" + string.Join("\n", hits));
        }

        [Test]
        public void MapMaterial_IsSerializedInTheCatalog_AndTheGameSceneReachesItsShader()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<PrefabCatalog>(CatalogPath);
            Assert.IsNotNull(catalog);
            Material map = catalog.mapMaterial;
            Assert.IsNotNull(map, "PrefabCatalog.mapMaterial must be assigned (run -Mode build / ProjectMeteor > Build Prototype)");
            Assert.IsNotNull(map.shader);
            Assert.AreEqual("Universal Render Pipeline/Unlit", map.shader.name);
            Assert.IsTrue(map.shader.isSupported);

            string materialPath = AssetDatabase.GetAssetPath(map), shaderPath = AssetDatabase.GetAssetPath(map.shader);
            Assert.IsNotEmpty(materialPath, "the map material must be an asset, not a scene-only object");
            Assert.IsNotEmpty(shaderPath);
            // Whatever the included Game scene reaches through serialized references ends up in the player; this is what the old Shader.Find path lacked.
            var reached = new HashSet<string>(AssetDatabase.GetDependencies(ScenePath, true));
            Assert.IsTrue(reached.Contains(materialPath), "the Game scene must reach " + materialPath + " (scene -> GameManager.catalog -> mapMaterial)");
            Assert.IsTrue(reached.Contains(shaderPath), "the Game scene must reach the shader " + shaderPath + " through the map material");
        }
    }
}
