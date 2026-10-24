using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// Unity 기본 도형(구/큐브/실린더) 메시 캐시 + 콜라이더 없는 도형 생성 헬퍼.
    /// 모든 임시 모델은 이 도형들의 조합으로만 만든다.
    /// </summary>
    public static class Prims
    {
        static Mesh sphere;
        static Mesh cube;
        static Mesh cylinder;

        public static Mesh Sphere => sphere != null ? sphere : (sphere = Extract(PrimitiveType.Sphere));
        public static Mesh Cube => cube != null ? cube : (cube = Extract(PrimitiveType.Cube));
        public static Mesh Cylinder => cylinder != null ? cylinder : (cylinder = Extract(PrimitiveType.Cylinder));

        static Mesh Extract(PrimitiveType type)
        {
            GameObject tmp = GameObject.CreatePrimitive(type);
            Mesh mesh = tmp.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(tmp);
            return mesh;
        }

        /// <summary>콜라이더 없이 메시+렌더러만 가진 오브젝트를 만든다.</summary>
        public static GameObject Create(string name, Mesh mesh, Material material, Transform parent,
            Vector3 localPosition, Vector3 localScale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = localScale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }
    }
}
