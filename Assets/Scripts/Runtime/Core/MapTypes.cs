using UnityEngine;

namespace ProjectMeteor
{
    public readonly struct MapObserver
    {
        public readonly DVec3 Position;
        public readonly CelestialBody SurfaceBody, FrameBody;
        public readonly Vector3 Forward;
        public MapObserver(DVec3 position, CelestialBody surfaceBody, CelestialBody frameBody, Vector3 forward)
        {
            Position = position; SurfaceBody = surfaceBody; FrameBody = frameBody; Forward = forward;
        }
    }

    public readonly struct MapMarker
    {
        public readonly int Id;
        public readonly CelestialBody Body;
        public readonly Vector3 LocalDirection;
        public MapMarker(int id, CelestialBody body, Vector3 localDirection)
        {
            Id = id; Body = body; LocalDirection = localDirection;
        }
    }
}
