using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ProjectMeteor.EditorTools
{
    /// <summary>
    /// 가져온 아트 모델(FBX)의 구조를 읽는 도구 (에셋 연결). 가져오기 규칙 검증 테스트와 프리팹 빌더가 같이 쓴다.
    /// 모델 에셋(프리팹 형태로 불러온 FBX)을 읽기만 하고 고치지 않는다.
    /// </summary>
    public static class ArtModelInspector
    {
        public sealed class Info
        {
            public string Name;
            public GameObject Asset;
            public int RendererCount;
            public int SkinnedCount;
            public int NodeCount;
            public int[] TrianglesPerSlot = new int[4];
            public readonly SortedSet<string> MaterialNames = new SortedSet<string>();
            public readonly List<string> NonMeshNodes = new List<string>();
            /// <summary>모델 에셋 루트 기준 축 정렬 경계 (렌더러 메시 경계의 8 모서리를 모델 루트 공간으로 옮겨 합친 값)</summary>
            public Bounds Bounds;
            public bool HasBounds;
        }

        public static GameObject Load(string modelName)
        {
            return AssetDatabase.LoadAssetAtPath<GameObject>(ArtModels.PathOf(modelName));
        }

        public static Info Inspect(string modelName)
        {
            GameObject asset = Load(modelName);
            if (asset == null) return null;

            var info = new Info { Name = modelName, Asset = asset };
            Matrix4x4 toRoot = asset.transform.worldToLocalMatrix;
            foreach (Transform t in asset.GetComponentsInChildren<Transform>(true))
            {
                info.NodeCount++;
                var mr = t.GetComponent<Renderer>();
                if (mr == null) info.NonMeshNodes.Add(t.name);
            }

            foreach (Renderer r in asset.GetComponentsInChildren<Renderer>(true))
            {
                info.RendererCount++;
                Mesh mesh = null;
                if (r is SkinnedMeshRenderer smr) { info.SkinnedCount++; mesh = smr.sharedMesh; }
                else if (r.TryGetComponent(out MeshFilter mf)) mesh = mf.sharedMesh;

                foreach (Material m in r.sharedMaterials) info.MaterialNames.Add(m != null ? m.name : "(null)");
                if (mesh == null) continue;

                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    int slot = Mathf.Min(s, 3);
                    info.TrianglesPerSlot[slot] += (int)(mesh.GetSubMesh(s).indexCount / 3);
                }

                Bounds mb = mesh.bounds;
                Matrix4x4 m2r = toRoot * r.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 p = m2r.MultiplyPoint3x4(corner);
                    if (!info.HasBounds) { info.Bounds = new Bounds(p, Vector3.zero); info.HasBounds = true; }
                    else info.Bounds.Encapsulate(p);
                }
            }
            return info;
        }

        /// <summary>노드 한 줄 설명 (이름 / 부모 / 로컬 위치 / 로컬 오일러 / 로컬 스케일). 구조 점검 로그용.</summary>
        public static string Describe(Transform t, Transform stopAt = null)
        {
            string parent = t.parent != null ? t.parent.name : "-";
            Vector3 p = t.localPosition, e = t.localEulerAngles, s = t.localScale;
            return t.name + " | parent=" + parent
                + " | pos=(" + p.x.ToString("F3") + "," + p.y.ToString("F3") + "," + p.z.ToString("F3") + ")"
                + " | euler=(" + e.x.ToString("F2") + "," + e.y.ToString("F2") + "," + e.z.ToString("F2") + ")"
                + " | scale=(" + s.x.ToString("F3") + "," + s.y.ToString("F3") + "," + s.z.ToString("F3") + ")";
        }

        /// <summary>모델 안에서 이름으로 노드를 찾는다 (재귀, 첫 일치). 소켓 이름은 모델 간 반복될 수 있으므로 반드시 그 모델의 하위에서 찾는다.</summary>
        public static Transform FindNode(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindNode(root.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }

        public static string Summarize(Info info)
        {
            var sb = new StringBuilder();
            sb.Append(info.Name).Append(": 노드 ").Append(info.NodeCount).Append(" / 렌더러 ").Append(info.RendererCount)
              .Append(" (스킨 ").Append(info.SkinnedCount).Append(") / 슬롯별 삼각형 ")
              .Append(info.TrianglesPerSlot[0]).Append('/').Append(info.TrianglesPerSlot[1]).Append('/').Append(info.TrianglesPerSlot[2]).Append('/').Append(info.TrianglesPerSlot[3])
              .Append(" / 재질 [").Append(string.Join(",", info.MaterialNames)).Append("]");
            if (info.HasBounds)
            {
                sb.Append(" / 경계 min=").Append(info.Bounds.min.ToString("F3")).Append(" max=").Append(info.Bounds.max.ToString("F3"))
                  .Append(" size=").Append(info.Bounds.size.ToString("F3"));
            }
            return sb.ToString();
        }
    }
}
