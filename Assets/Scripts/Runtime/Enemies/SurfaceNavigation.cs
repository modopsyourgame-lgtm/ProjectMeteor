using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>천체 로컬 장애물의 동기 조회. 기하 캐시는 ResourceField가 공유하고 이동기 목록은 별도로 등록하지 않는다.</summary>
    public sealed class SurfaceNavigation
    {
        readonly GameManager gm;
        readonly List<ResourceObstacle> resources = new List<ResourceObstacle>();
        public long QueryCount { get; private set; }
        public SurfaceNavigation(GameManager manager) { gm = manager; }
        internal ResourceField ActiveResources => gm.Resources != null && gm.Resources.isActiveAndEnabled && gm.Config.resources.enabled ? gm.Resources : null;

        public void QueryObstacles(CelestialBody body, Vector3 localDirection, float radius, List<NavObstacle> output)
        {
            output.Clear();
            if (body == null) return;
            QueryCount++;
            localDirection = SurfaceNav.Unit(localDirection);
            radius = SurfaceNav.Finite(radius) ? Mathf.Max(0f, radius) : 0f;
            for (int i = 0; i < Building.All.Count; i++)
            {
                Building building = Building.All[i];
                if (building == null || building.IsDestroyed || building.Body != body) continue;
                Vector3 direction = body.transform.InverseTransformPoint(building.transform.position).normalized;
                float footprint = building.FootprintRadius;
                if (SurfaceNav.ArcDistance(localDirection, direction, body.Radius) <= radius + footprint)
                    output.Add(new NavObstacle(direction, footprint));
            }
            for (int i = 0; i < Nest.Active.Count; i++)
            {
                Nest nest = Nest.Active[i];
                if (nest == null || !nest.IsPresent || nest.Body != body) continue;
                if (SurfaceNav.ArcDistance(localDirection, nest.LocalDirection, body.Radius) <= radius + nest.FootprintRadius)
                    output.Add(new NavObstacle(nest.LocalDirection, nest.FootprintRadius));
            }
            for (int i = 0; i < InvasionShip.Active.Count; i++)
            {
                InvasionShip ship = InvasionShip.Active[i];
                if (ship == null || !ship.IsGroundObstacle || ship.Body != body) continue;
                float footprint = ship.FootprintRadius;
                if (SurfaceNav.ArcDistance(localDirection, ship.LandingLocalDirection, body.Radius) <= radius + footprint)
                    output.Add(new NavObstacle(ship.LandingLocalDirection, footprint));
            }
            ResourceField field = ActiveResources;
            if (field == null) return;
            field.QueryObstacles(body, body.transform.TransformPoint(localDirection * body.Radius), radius, resources);
            for (int i = 0; i < resources.Count; i++) output.Add(new NavObstacle(resources[i].LocalDirection, resources[i].Radius));
        }

        internal void CaptureVersions(CelestialBody body, Vector3 direction, float radius, List<ChunkId> cells, List<int> versions)
        {
            cells.Clear(); versions.Clear();
            ResourceField field = ActiveResources;
            if (field == null) return;
            if (body is Asteroid) cells.Add(ResourceField.AsteroidCellId);
            else
            {
                ResourceConfig resources = gm.Config.resources;
                float largest = Mathf.Max(0f, Mathf.Max(resources.treeRadius, resources.oreRadius));
                ResourceMath.CellsInCap(direction, (radius + largest) / body.Radius, resources.cellDepth, cells);
            }
            for (int i = 0; i < cells.Count; i++) versions.Add(field.GetObstacleVersion(body, cells[i]));
        }

        internal bool VersionsMatch(CelestialBody body, ResourceField previous, List<ChunkId> cells, List<int> versions)
        {
            ResourceField field = ActiveResources;
            if (field != previous) return false;
            if (field == null) return true;
            for (int i = 0; i < cells.Count; i++) if (field.GetObstacleVersion(body, cells[i]) != versions[i]) return false;
            return true;
        }
    }
}
