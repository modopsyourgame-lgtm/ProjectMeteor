using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 어두운 우주 배경용 별. 멀리 있는 작은 사각형들을 한 메시로 묶고, 카메라 위치를 따라다녀 시차가 없게 한다.
    /// (명세의 "어두운 우주 배경" 분위기를 위한 것이며 모델이 아니다. 필요 없으면 이 오브젝트만 지우면 된다.)
    /// </summary>
    public sealed class StarField : MonoBehaviour
    {
        Transform follow;

        public static StarField Create(int count, float radius, Material material, int seed)
        {
            var go = new GameObject("StarField");
            var field = go.AddComponent<StarField>();

            var rng = new System.Random(seed);
            var verts = new Vector3[count * 4];
            var uvs = new Vector2[count * 4];
            var tris = new int[count * 6];

            for (int i = 0; i < count; i++)
            {
                Vector3 d = SphereMath.RandomUnitVector(rng);
                // 대부분 작고, 가끔 큰 별
                float size = radius * Mathf.Lerp(0.0006f, 0.0022f, Mathf.Pow((float)rng.NextDouble(), 4f));
                Vector3 t1 = Vector3.Cross(d, Mathf.Abs(d.y) < 0.99f ? Vector3.up : Vector3.right).normalized;
                Vector3 t2 = Vector3.Cross(d, t1);
                Vector3 p = d * radius;

                int v = i * 4;
                verts[v + 0] = p - t1 * size - t2 * size;
                verts[v + 1] = p + t1 * size - t2 * size;
                verts[v + 2] = p + t1 * size + t2 * size;
                verts[v + 3] = p - t1 * size + t2 * size;
                uvs[v + 0] = new Vector2(0f, 0f);
                uvs[v + 1] = new Vector2(1f, 0f);
                uvs[v + 2] = new Vector2(1f, 1f);
                uvs[v + 3] = new Vector2(0f, 1f);

                int t = i * 6;
                tris[t + 0] = v; tris[t + 1] = v + 1; tris[t + 2] = v + 2;
                tris[t + 3] = v; tris[t + 4] = v + 2; tris[t + 5] = v + 3;
            }

            var mesh = new Mesh { name = "Stars" };
            if (verts.Length > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * radius * 2.2f);

            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return field;
        }

        void LateUpdate()
        {
            if (follow == null)
            {
                Camera cam = Camera.main;
                if (cam != null) follow = cam.transform;
            }
            if (follow != null) transform.position = follow.position;
        }
    }
}
