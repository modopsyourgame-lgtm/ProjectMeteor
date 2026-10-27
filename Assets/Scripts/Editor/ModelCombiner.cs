using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectMeteor.EditorTools
{
    /// <summary>
    /// 건물 프리팹의 부품(렌더러)을 재질별 메시로 합친다 (에셋 연결 6단계).
    /// 아트 모델은 부품이 수백 개(추출기 Lv5 497개)라서 건물 40개를 세우면 드로우콜이 약 1만 5천 개가 되어 프레임이 2.7ms 에서 약 30ms 로 늘었다
    /// (실험: 렌더러를 숨기면 드로우콜 수에 거의 비례해 줄었다). 모델 모양은 그대로 두고 그리는 횟수만 줄인다:
    ///  - 같은 '단단한 덩어리'(= 회전 · 왕복하지 않는 부분 전체, 그리고 회전 · 왕복 노드 하나하나)에 속한 부품을 재질별 메시 하나로 합쳐 그 덩어리의 자식 렌더러(Combined_재질)로 넣는다.
    ///    덩어리의 로컬 좌표로 합치므로 노드가 돌거나 움직이면 합친 메시도 함께 간다 (조준 · 드릴 · 피스톤 · 접시 동작은 그대로).
    ///  - 원래 부품의 렌더러는 지우지 않고 꺼 둔다: 노드 구조 · 소켓 · 모델 파일과의 연결(프리팹 인스턴스)이 그대로라 FBX 를 교체하고 `-Mode build` 를 다시 돌리면 합친 메시도 새로 만들어진다.
    ///  - 합친 메시는 `Assets/Art/Combined/` 에 모은다 (같은 이름의 에셋은 GUID 를 유지하며 내용만 갱신).
    /// 보호막 돔(Dome)과 선 · 궤적 렌더러, 스킨 렌더러는 합치지 않는다. 원본 메시를 읽어야 해서 모델 가져오기 설정이 읽기 가능(isReadable)이어야 한다 (<see cref="ArtModels.ApplyImporterSettings"/>).
    /// </summary>
    public static class ModelCombiner
    {
        public const string MeshDir = "Assets/Art/Combined";
        public const string CombinedPrefix = "Combined_";

        public sealed class Result
        {
            public int OriginalParts;
            public int CombinedRenderers;
            public int Triangles;
        }

        /// <summary>
        /// root 아래의 켜진 부품 렌더러를 합친다. movingNodes 는 따로 움직이는 노드(Yaw / Pitch / 드릴 / 기어 / 피스톤 슬라이더 / 접시 ...)로,
        /// 각 노드 아래(그 안의 다른 움직이는 노드는 제외)의 부품은 그 노드의 덩어리가 되고 나머지는 root 의 덩어리가 된다.
        /// </summary>
        public static Result Bake(GameObject root, IEnumerable<Transform> movingNodes)
        {
            var moving = new HashSet<Transform>();
            foreach (Transform t in movingNodes)
            {
                if (t != null) moving.Add(t);
            }

            var groups = new Dictionary<Transform, Dictionary<Material, List<CombineInstance>>>();
            var groupOrder = new List<Transform>();
            var originals = new List<MeshRenderer>();
            foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!r.enabled || r.name == BuildPreview.IgnoredPartName || r.name.StartsWith(CombinedPrefix)) continue;
                var filter = r.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) continue;
                Mesh mesh = filter.sharedMesh;
                if (!mesh.isReadable) throw new System.InvalidOperationException(mesh.name + " 메시를 읽을 수 없습니다 (모델 가져오기 설정 isReadable 이 꺼져 있다: " + r.name + ")");

                Transform group = GroupOf(r.transform, root.transform, moving);
                if (!groups.TryGetValue(group, out Dictionary<Material, List<CombineInstance>> perMaterial))
                {
                    perMaterial = new Dictionary<Material, List<CombineInstance>>();
                    groups[group] = perMaterial;
                    groupOrder.Add(group);
                }

                Material[] materials = r.sharedMaterials;
                Matrix4x4 toGroup = group.worldToLocalMatrix * r.transform.localToWorldMatrix;
                for (int sub = 0; sub < mesh.subMeshCount && sub < materials.Length; sub++)
                {
                    Material material = materials[sub];
                    if (material == null) continue;
                    if (!perMaterial.TryGetValue(material, out List<CombineInstance> list))
                    {
                        list = new List<CombineInstance>();
                        perMaterial[material] = list;
                    }
                    list.Add(new CombineInstance { mesh = mesh, subMeshIndex = sub, transform = toGroup });
                }
                originals.Add(r);
            }

            var result = new Result { OriginalParts = originals.Count };
            foreach (Transform group in groupOrder)
            {
                foreach (KeyValuePair<Material, List<CombineInstance>> kv in groups[group])
                {
                    string groupName = group == root.transform ? "Static" : group.name;
                    Mesh asset = SaveMesh(Combine(kv.Value, root.name + "__" + groupName + "__" + kv.Key.name), root.name + "__" + groupName + "__" + kv.Key.name);

                    var go = new GameObject(CombinedPrefix + kv.Key.name);
                    go.transform.SetParent(group, false);
                    go.AddComponent<MeshFilter>().sharedMesh = asset;
                    var renderer = go.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = kv.Key;
                    result.CombinedRenderers++;
                    result.Triangles += (int)(asset.GetIndexCount(0) / 3);
                }
            }
            foreach (MeshRenderer r in originals) r.enabled = false;
            return result;
        }

        /// <summary>부품 하나가 속한 덩어리: 위로 올라가며 처음 만나는 움직이는 노드(자기 자신 포함), 없으면 root</summary>
        static Transform GroupOf(Transform part, Transform root, HashSet<Transform> moving)
        {
            for (Transform t = part; t != null && t != root; t = t.parent)
            {
                if (moving.Contains(t)) return t;
            }
            return root;
        }

        static Mesh Combine(List<CombineInstance> instances, string name)
        {
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.CombineMeshes(instances.ToArray(), true, true, false);
            mesh.RecalculateBounds();
            return mesh;
        }

        static Mesh SaveMesh(Mesh mesh, string name)
        {
            if (!AssetDatabase.IsValidFolder(MeshDir))
            {
                if (!AssetDatabase.IsValidFolder("Assets/Art")) AssetDatabase.CreateFolder("Assets", "Art");
                AssetDatabase.CreateFolder("Assets/Art", "Combined");
            }
            string path = MeshDir + "/" + name + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                EditorUtility.CopySerialized(mesh, existing);   // 같은 에셋(GUID)을 유지하고 내용만 갱신한다
                EditorUtility.SetDirty(existing);
                Object.DestroyImmediate(mesh);
                return existing;
            }
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }
    }
}
