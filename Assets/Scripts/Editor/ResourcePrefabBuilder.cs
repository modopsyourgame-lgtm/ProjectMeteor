using UnityEditor;
using UnityEngine;

namespace ProjectMeteor.EditorTools
{
    /// <summary>교체 가능한 자원/채집 도구 템플릿. 콜라이더·개별 노드 스크립트 없이 기본 도형과 에셋 공유 재질만 쓴다.</summary>
    public static class ResourcePrefabBuilder
    {
        public static void Populate(PrefabCatalog catalog, GameConfig config)
        {
            MaterialFactory.EnsureFolder(PrefabFactory.PrefabDir);
            MaterialFactory.EnsureFolder(MaterialFactory.MaterialDir);
            Material bark = Material("Resource_Bark", new Color(0.32f, 0.20f, 0.12f));
            Material leaves = Material("Resource_Leaves", new Color(0.17f, 0.42f, 0.16f));
            Material ore = Material("Resource_Ore", new Color(0.42f, 0.45f, 0.49f));
            Material tool = Material("Resource_GatherTool", new Color(0.76f, 0.53f, 0.18f));

            // 단위 템플릿은 R1/H6 및 R1.1/H1.8이다. 사용자 크기는 필드의 인스턴스 행렬에서만 배율로 반영한다.
            var tree = new GameObject("ResourceTree");
            Prims.Create("Trunk", Prims.Cylinder, bark, tree.transform, new Vector3(0, 2.5f, 0), new Vector3(.4f, 2.5f, .4f));
            Prims.Create("Crown", Prims.Sphere, leaves, tree.transform, new Vector3(0, 5f, 0), Vector3.one * 2f);
            catalog.treePrefab = Save(tree, "ResourceTree");

            var rock = new GameObject("ResourceOre");
            Prims.Create("Ore", Prims.Sphere, ore, rock.transform, new Vector3(0, .9f, 0), new Vector3(2.2f, 1.8f, 2.2f));
            catalog.orePrefab = Save(rock, "ResourceOre");

            var gatherTool = new GameObject("GatherTool");
            Prims.Create("Tool", Prims.Cube, tool, gatherTool.transform, new Vector3(0, 0, .3f), new Vector3(.12f, .12f, .6f));
            catalog.gatherToolPrefab = Save(gatherTool, "GatherTool");
            EditorUtility.SetDirty(catalog);
        }

        static Material Material(string name, Color color)
        {
            Material material = MaterialFactory.LitAt(MaterialFactory.MaterialDir + "/" + name + ".mat", color, Color.black, 0f);
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        static GameObject Save(GameObject root, string name)
        {
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabFactory.PrefabDir + "/" + name + ".prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }
    }
}
