using UnityEditor;
using UnityEngine;

namespace ProjectMeteor.EditorTools
{
    /// <summary>교체 가능한 임시 전투 프리팹. 기본 도형과 공유 색 재질만 사용한다.</summary>
    public static class CombatPrefabs
    {
        public static void Populate(PrefabCatalog catalog, GameConfig config)
        {
            MaterialFactory.EnsureFolder(PrefabFactory.PrefabDir);
            MaterialFactory.EnsureFolder(MaterialFactory.MaterialDir);
            Color[] colors = { new Color(.5f,.22f,.15f), new Color(.44f,.48f,.12f), new Color(.5f,.56f,.65f), new Color(.7f,.25f,.18f) };
            string[] names = { "Enemy_Spider", "Enemy_Insect", "Enemy_Robot", "Enemy_Drone" };
            catalog.enemyPrefabs = new GameObject[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                Material material = MakeMaterial(names[i], colors[i]);
                var actor = new GameObject(names[i]);
                actor.AddComponent<Enemy>();
                var hit = actor.AddComponent<SphereCollider>();
                hit.center = Vector3.up * config.nav.agentRadius;
                hit.radius = config.nav.agentRadius;
                float diameter = config.nav.agentRadius * 2;
                if (i < 2)
                {
                    Prims.Create("Body", Prims.Sphere, material, actor.transform, Vector3.up * diameter * .5f, new Vector3(.6f,.4f,.65f) * diameter);
                    int legs = i == 0 ? 8 : 6;
                    for (int leg = 0; leg < legs; leg++)
                    {
                        float angle = leg * 360f / legs;
                        Vector3 center = Quaternion.Euler(0, angle, 0) * Vector3.forward * diameter * .31f + Vector3.up * diameter * .3f;
                        GameObject part = Prims.Create("Leg_" + leg, Prims.Cube, material, actor.transform, center, new Vector3(.07f,.07f,.28f) * diameter);
                        part.transform.localRotation = Quaternion.Euler(0, angle, 0);
                    }
                }
                else if (i == 2)
                {
                    Prims.Create("Body", Prims.Cube, material, actor.transform, Vector3.up * diameter * .5f, new Vector3(.5f,.8f,.4f) * diameter);
                    Prims.Create("Head", Prims.Sphere, material, actor.transform, Vector3.up * diameter * .83f, Vector3.one * diameter * .25f);
                }
                else
                {
                    Prims.Create("Body", Prims.Sphere, material, actor.transform, Vector3.up * diameter * .5f, new Vector3(.9f,.35f,.9f) * diameter);
                }
                catalog.enemyPrefabs[i] = Save(actor, names[i]);
            }
            NestAppearanceConfig appearance = config.nest.appearance;
            Material nestMaterial = MakeMaterial("Enemy_Nest", appearance.moundColor);
            Material nestEntrance = MakeMaterial("Enemy_NestEntrance", appearance.entranceColor);
            var nest = new GameObject("Enemy_Nest");
            nest.AddComponent<Nest>();
            var nestHit = nest.AddComponent<SphereCollider>();
            nestHit.radius = config.nest.footprintRadius;
            nestHit.center = Vector3.up * config.nest.footprintRadius * .5f;
            // A stepped mound and a dark entrance stay inside the existing three-metre footprint.
            float radius = nestHit.radius;
            Prims.Create("Base", Prims.Sphere, nestMaterial, nest.transform, Vector3.up * (appearance.baseHeight * radius), appearance.baseScale * radius);
            Prims.Create("Mound", Prims.Sphere, nestMaterial, nest.transform, Vector3.up * (appearance.moundHeight * radius), appearance.moundScale * radius);
            Prims.Create("Crown", Prims.Sphere, nestMaterial, nest.transform, Vector3.up * (appearance.crownHeight * radius), appearance.crownScale * radius);
            Prims.Create("Entrance", Prims.Sphere, nestEntrance, nest.transform, appearance.entrancePosition * radius, appearance.entranceScale * radius);
            catalog.nestPrefab = Save(nest, "Enemy_Nest");

            Material shipMaterial = MakeMaterial("Invasion_Ship", new Color(.32f,.12f,.18f));
            Material accent = MakeMaterial("Invasion_Accent", new Color(.8f,.25f,.1f));
            var ship = new GameObject("InvasionShip");
            ship.AddComponent<InvasionShip>();
            var shipHit = ship.AddComponent<SphereCollider>();
            shipHit.radius = config.invasion.hitRadius;
            shipHit.center = Vector3.up * config.invasion.bodyHeight * .5f;
            Prims.Create("Body", Prims.Cube, shipMaterial, ship.transform, shipHit.center,
                new Vector3(config.invasion.footprintRadius * 1.2f, config.invasion.bodyHeight, config.invasion.footprintRadius * 1.2f));
            Prims.Create("Top", Prims.Cube, accent, ship.transform, Vector3.up * config.invasion.bodyHeight,
                new Vector3(config.invasion.footprintRadius * .5f, config.invasion.bodyHeight * .2f, config.invasion.footprintRadius * .5f));
            catalog.invasionShipPrefab = Save(ship, "InvasionShip");
            catalog.invasionMarkerMaterial = accent;
            EditorUtility.SetDirty(catalog);
        }

        static Material MakeMaterial(string name, Color color)
        {
            Material material = MaterialFactory.LitAt(MaterialFactory.MaterialDir + "/" + name + ".mat", color, color, .2f);
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }
        static GameObject Save(GameObject actor, string name)
        {
            GameObject result = PrefabUtility.SaveAsPrefabAsset(actor, PrefabFactory.PrefabDir + "/" + name + ".prefab");
            Object.DestroyImmediate(actor);
            return result;
        }
    }
}
