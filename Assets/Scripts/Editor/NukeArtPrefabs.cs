using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor.EditorTools
{
    public static class NukeArtPrefabs
    {
        public static GameObject BuildMissile(MeteorMaterials materials)
        {
            var root = new GameObject("NukeMissile");
            root.AddComponent<Missile>().enabled = false;
            GameObject model = ArtPrefabs.AddVisual(root.transform, "NukeMissile");
            ModelCombiner.Bake(root, new Transform[0]);
            Transform socket = ArtPrefabs.Node(model, "Socket_Exhaust");
            var effect = new GameObject("ExhaustFX");
            effect.transform.SetParent(socket, false);
            var particles = effect.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = particles.emission; emission.rateOverTime = 0;
            var shape = particles.shape; shape.shapeType = ParticleSystemShapeType.Cone;
            effect.GetComponent<ParticleSystemRenderer>().sharedMaterial = materials.Spark;
            var trail = effect.AddComponent<TrailRenderer>();
            trail.sharedMaterial = materials.MissileTrail;
            trail.emitting = false;
            trail.widthCurve = AnimationCurve.Linear(0, 1, 1, 0);
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;
            var exhaust = root.AddComponent<NukeExhaust>();
            PrefabFactory.SetRef(exhaust, "particles", particles);
            PrefabFactory.SetRef(exhaust, "trail", trail);
            return root;
        }

        public static GameObject BuildSilo(GameConfig config)
        {
            var root = new GameObject("NukeSilo");
            var silo = root.AddComponent<NukeSilo>();
            GameObject model = ArtPrefabs.AddVisual(root.transform, "NukeSilo");
            Transform left = ArtPrefabs.Node(model, "NukeSilo_Hatch_L");
            Transform right = ArtPrefabs.Node(model, "NukeSilo_Hatch_R");
            PrefabFactory.SetRef(silo, "leftHatch", left);
            PrefabFactory.SetRef(silo, "rightHatch", right);
            PrefabFactory.SetRef(silo, "launchSocket", ArtPrefabs.Node(model, "Socket_Launch"));
            PrefabFactory.SetRef(silo, "wireAnchor", ArtPrefabs.PowerSocket(model));

            // 땅 아래 발사관은 충돌체에서 제외한다. 덮개의 닫힘~열림 전체 공간을 포함한다.
            Quaternion l = left.localRotation, r = right.localRotation;
            var bounds = ArtPrefabs.BoundsOf("NukeSilo");
            var hatchParts = new List<MeshFilter>(left.GetComponentsInChildren<MeshFilter>(true));
            hatchParts.AddRange(right.GetComponentsInChildren<MeshFilter>(true));
            for (int step = 0; step <= 110; step++)
            {
                float angle = config.nuke.hatchOpenDegrees * step / 110f;
                left.localRotation = l * Quaternion.AngleAxis(angle, Vector3.up);
                right.localRotation = r * Quaternion.AngleAxis(-angle, Vector3.up);
                foreach (var part in hatchParts) Encapsulate(part, root.transform, ref bounds);
            }
            left.localRotation = l;
            right.localRotation = r;
            ArtPrefabs.AddBox(root, bounds);
            ModelCombiner.Bake(root, new[] { left, right });
            return root;
        }

        static void Encapsulate(MeshFilter part, Transform root, ref Bounds bounds)
        {
            Bounds b = part.sharedMesh.bounds;
            Matrix4x4 matrix = root.worldToLocalMatrix * part.transform.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
                bounds.Encapsulate(matrix.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
        }
    }
}
