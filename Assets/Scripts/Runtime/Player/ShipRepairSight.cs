using UnityEngine;

namespace ProjectMeteor
{
    // The ship has no physics collider. Check the visible hull and gear, stopping at the first
    // real world obstruction. Vertex/index arrays are read once, only for intersected renderers.
    sealed class ShipRepairSight
    {
        sealed class Part
        {
            public Mesh Mesh;
            public MeshRenderer Renderer;
            public Vector3[] Vertices;
            public int[] Indices;
            public int LastTriangle;
        }
        Spaceship owner;
        Part[] parts;
        public bool Hits(Spaceship ship, Ray ray, float limit)
        {
            if (ship == null || !ship.isActiveAndEnabled || limit <= 0) return false;
            if (owner != ship)
            {
                owner = ship;
                MeshFilter[] meshes = ship.GetComponentsInChildren<MeshFilter>(true);
                parts = new Part[meshes.Length];
                for (int i = 0; i < meshes.Length; i++)
                    parts[i] = new Part { Mesh = meshes[i].sharedMesh, Renderer = meshes[i].GetComponent<MeshRenderer>() };
            }
            foreach (Part part in parts)
            {
                var r = part.Renderer;
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy || part.Mesh == null ||
                    !r.bounds.IntersectRay(ray, out float entry) || entry > limit) continue;
                if (part.Vertices == null)
                {
                    part.Vertices = part.Mesh.vertices;
                    part.Indices = part.Mesh.triangles;
                }
                Matrix4x4 inverse = r.transform.worldToLocalMatrix;
                Vector3 origin = inverse.MultiplyPoint3x4(ray.origin);
                Vector3 direction = inverse.MultiplyVector(ray.direction); // t still measures world metres
                if (part.Indices.Length < 3) continue;
                if (Intersects(part, part.LastTriangle, origin, direction, limit)) return true;
                for (int i = 0; i < part.Indices.Length; i += 3)
                    if (Intersects(part, i, origin, direction, limit)) { part.LastTriangle = i; return true; }
            }
            return false;
        }
        static bool Intersects(Part part, int i, Vector3 origin, Vector3 direction, float limit)
        {
            Vector3 a = part.Vertices[part.Indices[i]];
            Vector3 ab = part.Vertices[part.Indices[i+1]] - a, ac = part.Vertices[part.Indices[i+2]] - a;
            Vector3 p = Vector3.Cross(direction, ac);
            float det = Vector3.Dot(ab, p);
            if (Mathf.Abs(det) < 1e-8f) return false;
            Vector3 offset = origin - a;
            float u = Vector3.Dot(offset, p) / det;
            if (u < 0 || u > 1) return false;
            Vector3 q = Vector3.Cross(offset, ab);
            float v = Vector3.Dot(direction, q) / det;
            if (v < 0 || u + v > 1) return false;
            float distance = Vector3.Dot(ac, q) / det;
            return distance >= 0 && distance <= limit;
        }
    }
}
