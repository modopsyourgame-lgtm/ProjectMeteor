using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 탐지 시스템 (2차 5단계). 레이더 목록과 운석별 탐지 여부를 계산해 캐시한다. 계산식은 순수 <see cref="DetectionMath"/>:
    /// 탐지 고도(낙하 지점) = min(기본 + Σ(그 지점이 담당 구역 안에 있는 레이더 증가량 x 효율), 최대), 운석 고도 &lt;= 탐지 고도 이면 탐지.
    /// 방어시설(포탑 · 미사일 · 레이저)은 <c>Meteor.IsTargetable</c>(= 살아 있음 + 탐지됨) 한 곳을 통해 이 결과를 쓰므로 시설 코드에 탐지 분기가 없다.
    ///
    /// 비용: 운석별 탐지 여부를 '탐지 에포크'가 같은 동안 운석에 캐시해 둔다 - 시설이 틱마다 운석 전부에 IsTargetable 을 물어도 필드 하나를 읽을 뿐이다.
    /// 에포크가 바뀌는 때: (1) 프레임마다 <see cref="Update"/>(실행 순서 5: 운석 이동 뒤, 방어시설 10 앞)가 모든 운석을 한 번 다시 계산한다,
    /// (2) 레이더 목록이 바뀜(<see cref="Radar.Version"/>) 또는 전력망이 바뀜(<see cref="PowerNetwork.Version"/>) - 같은 프레임 안에서도 즉시 반영된다,
    /// (3) 운석이 움직임(<c>Meteor.Advance</c> 가 그 운석의 캐시만 무효화) - 프레임 없이 Advance/Tick 을 직접 부르는 테스트도 낡은 값을 보지 않는다.
    /// 캐시에 없는 운석(방금 생김)은 처음 물을 때 그 운석만 계산한다.
    /// 레이더 위치는 행성 로컬 방향으로, 운석의 예상 낙하 지점도 행성 로컬 방향으로 비교하므로 행성 자전과 무관하게 판정이 유지된다.
    /// </summary>
    [DefaultExecutionOrder(5)]
    public sealed class DetectionSystem : MonoBehaviour
    {
        struct RadarSnapshot
        {
            public double X, Y, Z;     // 행성 로컬 단위 방향 (double)
            public float Efficiency;   // 전력 효율 0~1
        }

        GameManager gm;
        GameConfig cfg;
        int epoch;
        int seenPowerVersion = -1;
        int seenRadarVersion = -1;
        bool snapshotValid;
        double cosZone = -1.0;
        readonly List<RadarSnapshot> radars = new List<RadarSnapshot>();
        readonly List<Meteor> detected = new List<Meteor>();
        struct BodyRadarSnapshot { public CelestialBody Body; public Vector3d Direction; public float Efficiency; }
        struct ShipCache { public int Epoch; public CelestialBody Body; public Vector3 Direction; public float Altitude, Limit; public bool Detected; }
        readonly List<BodyRadarSnapshot> bodyRadars = new List<BodyRadarSnapshot>();
        readonly Dictionary<InvasionShip, ShipCache> shipCache = new Dictionary<InvasionShip, ShipCache>();
        public int ShipEvaluationCount { get; private set; }
        // 낙하가 임박한 순서로 정렬한 탐지 운석 (Refresh 뒤 처음 필요할 때 한 번 만든다: HUD 마커와 낙하 지점 표시가 같이 쓴다). 키는 운석마다 한 번만 계산한다.
        Meteor[] sortedItems = new Meteor[0];
        float[] sortedKeys = new float[0];
        int sortedCount;
        bool sortedValid;

        /// <summary>탐지된 운석 목록 (마지막 <see cref="Refresh"/> 기준. 그 뒤 죽은 운석이 남아 있을 수 있어 쓰는 쪽이 IsAlive 를 본다)</summary>
        public IReadOnlyList<Meteor> Detected => detected;

        /// <summary>마지막 <see cref="Refresh"/> 기준 탐지된 운석 수</summary>
        public int DetectedCount => detected.Count;

        /// <summary>
        /// 전역 HUD 의 '탐지 운석 n / 전체 m' (2차 10단계): 지금 살아 있는 탐지 운석 수와 살아 있는 전체 비행 중 운석 수.
        /// 탐지 목록(<see cref="Detected"/>)은 마지막 <see cref="Refresh"/> 기준이라 그 뒤 격추된 운석이 남아 있을 수 있어(방어시설 순서 10 &gt; 탐지 5) 살아 있는 것만 센다 -
        /// 그래야 탐지 수가 전체 수를 넘지 않는다. 목록 두 개를 한 번씩 훑을 뿐이라 매 프레임 불러도 싸고 할당이 없다.
        /// </summary>
        public void CountForHud(out int detectedAlive, out int totalAlive)
        {
            int d = 0;
            for (int i = 0; i < detected.Count; i++)
            {
                Meteor m = detected[i];
                if (m != null && m.IsAlive && m.isActiveAndEnabled) d++; // 꺼진 운석(enabled=false)은 Meteor.Active 에서도 빠지므로 전체 수와 같은 기준으로 센다
            }
            int t = 0;
            List<Meteor> active = Meteor.Active;
            for (int i = 0; i < active.Count; i++)
            {
                Meteor m = active[i];
                if (m != null && m.IsAlive) t++;
            }
            detectedAlive = d;
            totalAlive = t;
        }

        /// <summary>관찰용(테스트): 운석 한 마리의 탐지 여부를 새로 계산한 횟수. 캐시가 일하면 질의 횟수보다 훨씬 적다</summary>
        public int EvaluationCount { get; private set; }

        /// <summary>관찰용: <see cref="Refresh"/> 를 부른 횟수 (Update 가 프레임마다 한 번)</summary>
        public int RefreshCount { get; private set; }

        /// <summary>관찰용: 레이더 스냅샷을 새로 만든 횟수</summary>
        public int SnapshotCount { get; private set; }

        /// <summary>지금 탐지 계산에 쓰는 레이더 수 (행성 위의 살아 있는 레이더 + 2차 9단계부터 소행성 위의 살아 있는 레이더)</summary>
        public int RadarCount
        {
            get
            {
                Prepare();
                return radars.Count;
            }
        }

        public void Init(GameManager manager)
        {
            gm = manager;
            cfg = manager.Config;
        }

        void Update()
        {
            if (SimulationLoop.IsDriving) return; // 5차 1단계: 시간 배속 중에는 SimulationLoop 가 하위 스텝마다 Refresh 를 부른다
            Refresh();
        }

        /// <summary>
        /// 프레임당 한 번(Update): 모든 떠 있는 운석의 탐지 여부를 새로 계산하고 탐지 목록을 다시 만든다.
        /// 프레임이 없는 테스트는 운석을 움직인 뒤 직접 부른다 (안 불러도 <c>IsTargetable</c> 은 낡은 값을 보지 않는다 - 위 설명 (2)(3)).
        /// </summary>
        public void Refresh()
        {
            epoch++;               // 이 호출 이전에 계산된 캐시는 모두 낡은 것
            snapshotValid = false; // 효율은 프레임마다 다시 읽는다 (알리지 않고 변한 전력 상태도 한 프레임 안에 반영)
            sortedValid = false;
            shipCache.Clear(); // capacity is retained; destroyed actors are not held after this refresh.
            Prepare();
            RefreshCount++;
            DiscoverNests();

            detected.Clear();
            List<Meteor> active = Meteor.Active;
            for (int i = 0; i < active.Count; i++)
            {
                Meteor m = active[i];
                if (m == null || !m.IsAlive) continue;
                Evaluate(m);
                if (m.DetectedCache) detected.Add(m);
            }
        }

        /// <summary>캐시를 모두 낡은 것으로 만든다 (테스트가 설정을 바꾼 뒤 부른다). 다음 질의 때 다시 계산한다.</summary>
        public void Invalidate()
        {
            epoch++;
            snapshotValid = false;
        }

        /// <summary>운석이 탐지됐는가 (캐시. 에포크가 바뀌었거나 처음이면 이 운석만 계산한다)</summary>
        public bool IsDetected(Meteor meteor)
        {
            if (meteor.DetectionEpoch != Prepare()) Evaluate(meteor);
            return meteor.DetectedCache;
        }

        /// <summary>기본 고도 탐지와 별도로, 작동 중인 레이더가 예상 낙하 구역과 고도를 모두 덮는지 판정한다.</summary>
        public bool IsRadarWarning(Meteor meteor)
            => meteor != null && meteor.IsPresent && IsDetected(meteor) && meteor.RadarWarningCache;

        internal int CopyRadarWarnings(List<Meteor> into)
        {
            into.Clear();
            Prepare();
            if (radars.Count == 0) return 0;
            List<Meteor> active = Meteor.Active;
            for (int i = 0; i < active.Count; i++)
            {
                Meteor meteor = active[i];
                if (IsRadarWarning(meteor)) into.Add(meteor);
            }
            return into.Count;
        }

        /// <summary>운석의 예상 낙하 지점에서의 탐지 고도 (m, 지표 위)</summary>
        public float DetectionAltitudeFor(Meteor meteor)
        {
            IsDetected(meteor);
            return meteor.DetectionAltitudeCache;
        }

        public bool IsDetected(InvasionShip ship)
        {
            if (ship == null || !ship.IsPresent || ship.Body == null) return false;
            int current = Prepare();
            float altitude = ship.AltitudeMeters;
            Vector3 direction = ship.LandingLocalDirection;
            if (!shipCache.TryGetValue(ship, out ShipCache value) || value.Epoch != current || value.Body != ship.Body
                || !value.Altitude.Equals(altitude) || !value.Direction.Equals(direction))
            {
                double limit = ShipDetectionAltitude(ship.Body, Normalize(direction));
                value = new ShipCache { Epoch = current, Body = ship.Body, Direction = direction, Altitude = altitude,
                    Limit = (float)limit, Detected = DetectionMath.IsDetected(altitude, limit) };
                shipCache[ship] = value;
                ShipEvaluationCount++;
            }
            return value.Detected;
        }

        /// <summary>작동 중인 같은 천체의 레이더가 표면 좌표를 덮는가. 구역 경계는 포함한다.</summary>
        public bool HasPoweredRadarCoverage(CelestialBody body, Vector3 localDirection)
        {
            if (gm == null || body == null || !(localDirection.sqrMagnitude > 0)) return false;
            Prepare();
            return CoversSurface(body, Normalize(localDirection), DetectionMath.CosOfZone(cfg.radar.zoneRadius, body.Radius));
        }

        /// <summary>같은 천체의 레이더가 표면 좌표를 덮는가 - 전력과 무관하다 (전력이 없는 레이더도 센다). 미사일 발사대의 '레이더 전력 없음' 이유를 가르는 데 쓴다. 구역 경계는 포함한다.</summary>
        public bool HasRadarCoverage(CelestialBody body, Vector3 localDirection)
        {
            if (gm == null || body == null || !(localDirection.sqrMagnitude > 0)) return false;
            Prepare();
            return CoversSurface(body, Normalize(localDirection), DetectionMath.CosOfZone(cfg.radar.zoneRadius, body.Radius), false);
        }

        bool CoversSurface(CelestialBody body, Vector3d point, double cosine, bool requirePower = true)
        {
            for (int i = 0; i < bodyRadars.Count; i++)
            {
                BodyRadarSnapshot radar = bodyRadars[i];
                if (radar.Body != body || requirePower && !(radar.Efficiency > 0)) continue;
                Vector3d r = radar.Direction;
                if (DetectionMath.InZoneByDot(point.X * r.X + point.Y * r.Y + point.Z * r.Z, cosine)) return true;
            }
            return false;
        }

        void DiscoverNests()
        {
            if (Nest.Active.Count == Nest.Discovered.Count || gm.State != GameState.Playing || gm.Planet == null) return;
            Planet planet = gm.Planet;
            bool hasObserver = gm.TryGetMapObserver(out MapObserver observer);
            Vector3 localObserver = hasObserver ? planet.transform.InverseTransformDirection((observer.Position - planet.CenterExact).ToVector3()) : default;
            float range = Mathf.Max(0, cfg.nest.discoveryRange);
            bool scanRadar = bodyRadars.Count > 0;
            double cosine = scanRadar ? DetectionMath.CosOfZone(cfg.radar.zoneRadius, planet.Radius) : 0;
            for (int i = 0; i < Nest.Active.Count; i++)
            {
                Nest nest = Nest.Active[i];
                if (nest.IsDiscovered || nest.Body != planet) continue;
                Vector3 local = nest.LocalDirection;
                // 3D 거리에 비행 고도도 들어간다. 발견 기록은 이 둥지가 살아 있는 동안 유지한다.
                if ((hasObserver && (local * planet.Radius - localObserver).sqrMagnitude <= range * range) ||
                    (scanRadar && CoversSurface(planet, Normalize(local), cosine))) nest.Discover();
            }
        }

        public float DetectionAltitudeFor(InvasionShip ship)
        {
            if (ship == null || !ship.IsPresent || ship.Body == null) return 0f;
            IsDetected(ship);
            return shipCache[ship].Limit;
        }

        public int CopySoonestShips(List<InvasionShip> into, int max)
        {
            into.Clear();
            if (max <= 0) return 0;
            List<InvasionShip> active = InvasionShip.Active;
            for (int i = 0; i < active.Count; i++)
            {
                InvasionShip ship = active[i];
                if (!IsDetected(ship)) continue;
                float seconds = ship.SecondsToImpact;
                if (float.IsNaN(seconds)) seconds = float.PositiveInfinity;
                int at = into.Count;
                while (at > 0 && into[at - 1].SecondsToImpact > seconds) at--;
                if (at >= max) continue;
                into.Insert(at, ship);
                if (into.Count > max) into.RemoveAt(into.Count - 1);
            }
            return into.Count;
        }

        double ShipDetectionAltitude(CelestialBody body, Vector3d direction)
        {
            double cosine = DetectionMath.CosOfZone(cfg.radar.zoneRadius, body.Radius), contribution = 0;
            for (int i = 0; i < bodyRadars.Count; i++)
            {
                BodyRadarSnapshot radar = bodyRadars[i];
                if (radar.Body != body) continue;
                Vector3d u = radar.Direction;
                if (DetectionMath.InZoneByDot(direction.X * u.X + direction.Y * u.Y + direction.Z * u.Z, cosine))
                    contribution += cfg.radar.altitudeBonus * Mathf.Clamp01(radar.Efficiency);
            }
            return DetectionMath.Cap(cfg.detection.baseAltitude, cfg.detection.maxAltitude, contribution);
        }

        /// <summary>
        /// 행성 로컬 방향 location 이 떨어지는 구역의 탐지 고도 (m, 지표 위) = min(기본 + Σ(구역 안 레이더 증가량 x 효율), 최대).
        /// </summary>
        public double DetectionAltitudeAt(Vector3 location)
        {
            Prepare();
            return DetectionAltitudeUnit(Normalize(location), out _);
        }

        /// <summary>location 을 담당 구역에 두는 레이더 수 (전력 효율과 무관)</summary>
        public int RadarsCovering(Vector3 location)
        {
            Prepare();
            Vector3d u = Normalize(location);
            int count = 0;
            for (int i = 0; i < radars.Count; i++)
            {
                if (DetectionMath.InZoneByDot(u.X * radars[i].X + u.Y * radars[i].Y + u.Z * radars[i].Z, cosZone)) count++;
            }
            return count;
        }

        /// <summary>
        /// 탐지된 운석 중 지표에 닿을 시간이 짧은(낙하가 임박한) 순서로 최대 max 개를 into 에 채운다 (HUD 마커 · 낙하 지점 표시의 최대 개수 제한).
        /// 마지막 <see cref="Refresh"/> 기준이고, 그 뒤 죽은 운석은 건너뛴다. 정렬은 Refresh 뒤 처음 부를 때 한 번만 한다(키 = 남은 시간, 운석마다 한 번 계산). 채운 개수를 돌려준다.
        /// </summary>
        public int CopySoonest(List<Meteor> into, int max)
        {
            into.Clear();
            if (max <= 0) return 0;
            EnsureSorted();
            for (int i = 0; i < sortedCount && into.Count < max; i++)
            {
                Meteor m = sortedItems[i];
                if (m != null && m.IsAlive) into.Add(m);
            }
            return into.Count;
        }

        void EnsureSorted()
        {
            if (sortedValid) return;
            sortedValid = true;
            int n = detected.Count;
            if (sortedItems.Length < n)
            {
                int size = Mathf.NextPowerOfTwo(Mathf.Max(n, 16));
                sortedItems = new Meteor[size];
                sortedKeys = new float[size];
            }
            int count = 0;
            for (int i = 0; i < n; i++)
            {
                Meteor m = detected[i];
                if (m == null || !m.IsAlive) continue;
                float seconds = m.SecondsToImpact;
                sortedItems[count] = m;
                sortedKeys[count] = float.IsNaN(seconds) ? float.PositiveInfinity : seconds;
                count++;
            }
            Array.Sort(sortedKeys, sortedItems, 0, count);
            sortedCount = count;
        }

        // ── 내부 ────────────────────────────────────────────────

        struct Vector3d
        {
            public double X, Y, Z;
        }

        static Vector3d Normalize(Vector3 v)
        {
            double x = v.x, y = v.y, z = v.z;
            double length = Math.Sqrt(x * x + y * y + z * z);
            if (length < 1e-12) return new Vector3d { X = 0.0, Y = 1.0, Z = 0.0 };
            return new Vector3d { X = x / length, Y = y / length, Z = z / length };
        }

        /// <summary>현재 에포크를 돌려준다. 레이더 목록이나 전력망이 바뀌었으면 에포크를 올리고 스냅샷을 다시 만들 표시를 한다. 스냅샷이 없으면 만든다.</summary>
        int Prepare()
        {
            int powerVersion = gm.Power.Version;
            int radarVersion = Radar.Version;
            if (powerVersion != seenPowerVersion || radarVersion != seenRadarVersion)
            {
                seenPowerVersion = powerVersion;
                seenRadarVersion = radarVersion;
                epoch++;
                snapshotValid = false;
            }
            if (!snapshotValid) BuildSnapshot();
            return epoch;
        }

        void BuildSnapshot()
        {
            snapshotValid = true;
            SnapshotCount++;
            radars.Clear();
            bodyRadars.Clear();
            Planet planet = gm.Planet;
            IReadOnlyList<Radar> all = Radar.Radars;
            for (int i = 0; i < all.Count; i++)
            {
                Radar radar = all[i];
                if (radar == null || radar.IsDestroyed || radar.Body == null) continue;
                bodyRadars.Add(new BodyRadarSnapshot { Body = radar.Body,
                    Direction = Normalize(radar.Body.transform.InverseTransformPoint(radar.transform.position)), Efficiency = radar.Efficiency });
            }
            if (planet == null) return;

            cosZone = DetectionMath.CosOfZone(cfg.radar.zoneRadius, planet.Radius);
            IReadOnlyList<Radar> list = Radar.Radars;
            for (int i = 0; i < list.Count; i++)
            {
                Radar r = list[i];
                if (r == null || !r.TryGetPlanetDirection(planet, out Vector3 direction)) continue;
                Vector3d u = Normalize(direction);
                radars.Add(new RadarSnapshot { X = u.X, Y = u.Y, Z = u.Z, Efficiency = r.Efficiency });
            }
        }

        double DetectionAltitudeUnit(Vector3d u, out bool poweredCoverage)
        {
            double sum = 0.0;
            double bonus = cfg.radar.altitudeBonus;
            poweredCoverage = false;
            for (int i = 0; i < radars.Count; i++)
            {
                RadarSnapshot r = radars[i];
                if (!DetectionMath.InZoneByDot(u.X * r.X + u.Y * r.Y + u.Z * r.Z, cosZone)) continue;
                sum += bonus * Mathf.Clamp01(r.Efficiency);
                poweredCoverage |= r.Efficiency > 0f;
            }
            return DetectionMath.Cap(cfg.detection.baseAltitude, cfg.detection.maxAltitude, sum);
        }

        void Evaluate(Meteor meteor)
        {
            EvaluationCount++;
            if (gm.Planet == null)
            {
                meteor.DetectedCache = true;
                meteor.RadarWarningCache = false;
                meteor.DetectionAltitudeCache = float.PositiveInfinity;
                meteor.DetectionEpoch = epoch;
                return;
            }
            double detectionAltitude = DetectionAltitudeUnit(Normalize(meteor.ImpactLocalDirection), out bool poweredCoverage);
            meteor.DetectedCache = DetectionMath.IsDetected(meteor.AltitudeMeters, detectionAltitude);
            meteor.RadarWarningCache = poweredCoverage;
            meteor.DetectionAltitudeCache = (float)detectionAltitude;
            meteor.DetectionEpoch = epoch;
        }
    }
}
