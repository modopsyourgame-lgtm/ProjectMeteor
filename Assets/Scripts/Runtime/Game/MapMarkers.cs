using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>이번 세계에만 속하는 사용자 표식. 천체 로컬 방향을 보관해 자전·공전을 따라간다. 개수 상한이 있고 (7차 5단계) 넘으면 가장 오래된 표식부터 지운다.</summary>
    public sealed class MapMarkers
    {
        public const int DefaultCapacity = 50;
        readonly List<MapMarker> entries = new List<MapMarker>();
        readonly IReadOnlyList<MapMarker> readonlyEntries;
        long nextId = 1;
        public IReadOnlyList<MapMarker> Entries => readonlyEntries;
        public int Version { get; private set; }

        /// <summary>표식 개수 상한 (지도 설정 <c>maxUserMarkers</c>). 가득 찬 뒤에 더하면 가장 오래된 표식을 지우고 새 표식을 둔다</summary>
        public int Capacity { get; }

        public MapMarkers(int capacity = DefaultCapacity)
        {
            readonlyEntries = entries.AsReadOnly();
            Capacity = Math.Max(1, capacity);
        }

        public bool TryAdd(CelestialBody body, Vector3 localDirection, out int id) => TryAdd(body, localDirection, out id, out _);

        /// <summary>표식을 더한다. 상한이면 가장 오래된 표식을 먼저 지우고 그 번호를 evictedId 로 돌려준다 (지운 것이 없으면 0)</summary>
        public bool TryAdd(CelestialBody body, Vector3 localDirection, out int id, out int evictedId)
        {
            id = 0; evictedId = 0;
            if (body == null || !body.isActiveAndEnabled || nextId > int.MaxValue
                || !CompassMath.TryUnit(localDirection, out DVec3 direction)) return false;
            if (entries.Count >= Capacity) { evictedId = entries[0].Id; entries.RemoveAt(0); }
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
