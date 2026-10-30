using UnityEditor;
using UnityEngine;

namespace ProjectMeteor.EditorTools
{
    /// <summary>본부의 교체 가능한 기본 도형 프리팹. 루트 충돌 상자 하나, 전원 소켓 하나.</summary>
    public static class HeadquartersPrefabBuilder
    {
        public static void Populate(PrefabCatalog catalog)
        {
            MaterialFactory.EnsureFolder(PrefabFactory.PrefabDir);
            Material body = MaterialFactory.LitAt(MaterialFactory.MaterialDir + "/HQ_Body.mat", new Color(.16f, .24f, .29f), Color.black, 0);
            Material accent = MaterialFactory.LitAt(MaterialFactory.MaterialDir + "/HQ_Accent.mat", new Color(.7f, .52f, .12f), new Color(.85f, .55f, .12f), .25f);
            var root = new GameObject("Headquarters");
            var headquarters = root.AddComponent<Headquarters>();
            var collider = root.AddComponent<BoxCollider>();
            collider.center = new Vector3(0, 2.5f, 0);
            collider.size = new Vector3(8, 5, 8);
            Prims.Create("Body", Prims.Cube, body, root.transform, new Vector3(0, 2, 0), new Vector3(8, 4, 8));
            Prims.Create("Top", Prims.Cube, accent, root.transform, new Vector3(0, 4.5f, 0), new Vector3(2, 1, 2));
            var socket = new GameObject("Socket_Power");
            socket.transform.SetParent(root.transform, false);
            socket.transform.localPosition = new Vector3(3.7f, 1.4f, 0);
            PrefabFactory.SetRef(headquarters, "wireAnchor", socket.transform);
            catalog.headquartersPrefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabFactory.PrefabDir + "/Headquarters.prefab");
            Object.DestroyImmediate(root);
            EditorUtility.SetDirty(catalog);
        }
    }
}
