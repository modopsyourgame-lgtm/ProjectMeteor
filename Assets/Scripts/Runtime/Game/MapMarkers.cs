using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>이번 세계에만 속하는 사용자 표식. 천체 로컬 방향을 보관해 자전·공전을 따라간다.</summary>
    public sealed class MapMarkers
    {
        readonly List<MapMarker> entries = new List<MapMarker>();
        readonly IReadOnlyList<MapMarker> readonlyEntries;
        long nextId = 1;
        public IReadOnlyList<MapMarker> Entries => readonlyEntries;
        public int Version { get; private set; }

        public MapMarkers() => readonlyEntries = entries.AsReadOnly();

        public bool TryAdd(CelestialBody body, Vector3 localDirection, out int id)
        {
            id = 0;
            if (body == null || !body.isActiveAndEnabled || nextId > int.MaxValue
                || !CompassMath.TryUnit(localDirection, out DVec3 direction)) return false;
            id = (int)nextId++;
            entries.Add(new MapMarker(id, body, direction.ToVector3()));
            unchecked { Version++; }
            return true;
        }

        public bool Remove(int id)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].Id != id) continue;
                entries.RemoveAt(i); unchecked { Version++; } return true;
            }
            return false;
        }

        public void Clear()
        {
            if (entries.Count == 0) return;
            entries.Clear(); unchecked { Version++; }
        }
    }
}
