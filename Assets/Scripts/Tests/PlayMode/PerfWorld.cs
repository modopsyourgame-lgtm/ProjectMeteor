using System;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>천체 일반 구면 기하 (FinalPerformancePlayTests 의 부하 세계 배치용)</summary>
    public static class PerfGeometry
    {
        /// <summary>천체 body 의 지표에서 fromDir(중심에서 바깥쪽 월드 방향)로부터 tangentHint 쪽으로 지표를 따라 meters 만큼 간 곳의 단위 방향</summary>
        public static Vector3 Offset(CelestialBody body, Vector3 fromDir, float meters, Vector3 tangentHint)
        {
            Vector3 up = fromDir.normalized;
            Vector3 heading = Vector3.ProjectOnPlane(tangentHint, up);
            if (heading.sqrMagnitude < 1e-8f) heading = Vector3.ProjectOnPlane(Vector3.right, up);
            heading.Normalize();
            Vector3 axis = Vector3.Cross(up, heading).normalized;
            return Quaternion.AngleAxis(meters / body.Radius * Mathf.Rad2Deg, axis) * up;
        }
    }

    /// <summary>
    /// 부하 세계의 건물 40개 (2차 P단계): 추출기 3단 Lv.1 9 · 포탑 8 · 미사일 발사대 6 · 레이저 4 · 보호막 발생기 3 · 레이더 3 · 송전탑 3 · 송신기 2 · 수신기 2.
    /// 플레이어 앞에 5줄 x 8칸 격자(칸 간격 spacing)로 세운다. 배치 규칙(간격/자원)을 거치지 않고 프리팹을 바로 세운다(TestWorld.SpawnBuilding 과 같다).
    /// 송전탑 3개(2번째 줄 1 · 3 · 6열)가 반경 60m 안의 모든 건물을 하나의 전력망으로 잇는다. 송신기-수신기는 같은 열 이웃끼리 짝짓는다.
    /// </summary>
    public sealed class PerfCluster
    {
        // E 추출기 3단 Lv.1 / T 포탑 / M 미사일 발사대 / L 레이저 / S 보호막 발생기 / R 레이더 / P 송전탑 / X 송신기 / V 수신기
        public static readonly string[] Rows =
        {
            "TMETLEMS",
            "ERTMELEX",
            "MPTPESPV",
            "ETMLERTX",
            "TSLMETRV",
        };

        /// <summary>건물 50개 배치 (에셋 연결 6단계): 위 5줄 x 8칸에 칸 2개를 더한 5줄 x 10칸. 송신기 · 수신기는 그대로 2쌍이다.</summary>
        public static readonly string[] Rows50 =
        {
            "TMETLEMSTE",
            "ERTMELEXML",
            "MPTPESPVTE",
            "ETMLERTXST",
            "TSLMETRVME",
        };

        public const int ExpectedCount = 40;
        public const int ExpectedCount50 = 50;

        public readonly List<Building> Buildings = new List<Building>();
        public readonly List<Turret> Turrets = new List<Turret>();
        public readonly List<MissileLauncher> Launchers = new List<MissileLauncher>();
        public readonly List<Laser> Lasers = new List<Laser>();
        public readonly List<ShieldGenerator> Shields = new List<ShieldGenerator>();
        public readonly List<Radar> Radars = new List<Radar>();
        public readonly List<Extractor> Extractors = new List<Extractor>();
        public readonly List<Pylon> Pylons = new List<Pylon>();
        public readonly List<Transmitter> Transmitters = new List<Transmitter>();
        public readonly List<Receiver> Receivers = new List<Receiver>();
        public readonly Dictionary<BuildingKind, int> Counts = new Dictionary<BuildingKind, int>();
        public int PairsConnected;

        public static PerfCluster Build(GameManager gm, CelestialBody body, Vector3 up, Vector3 forward, Vector3 right, float spacing, float centerAhead, string[] layout = null)
        {
            var cluster = new PerfCluster();
            string[] rowsLayout = layout ?? Rows;
            int rows = rowsLayout.Length;
            int expectedCount = 0;
            foreach (string r in rowsLayout) expectedCount += r.Length;
            for (int row = 0; row < rows; row++)
            {
                string line = rowsLayout[row];
                for (int col = 0; col < line.Length; col++)
                {
                    float ahead = centerAhead + (row - (rows - 1) * 0.5f) * spacing;
                    float side = (col - (line.Length - 1) * 0.5f) * spacing;
                    Vector3 dir = PerfGeometry.Offset(body, PerfGeometry.Offset(body, up, ahead, forward), side, right);
                    BuildingKind kind;
                    int level = 1;
                    switch (line[col])
                    {
                        case 'E': kind = BuildingKind.ExtractorTier3; break;
                        case 'T': kind = BuildingKind.Turret; break;
                        case 'M': kind = BuildingKind.MissileLauncher; break;
                        case 'L': kind = BuildingKind.Laser; break;
                        case 'S': kind = BuildingKind.ShieldGenerator; break;
                        case 'R': kind = BuildingKind.Radar; break;
                        case 'P': kind = BuildingKind.Pylon; break;
                        case 'X': kind = BuildingKind.Transmitter; break;
                        case 'V': kind = BuildingKind.Receiver; break;
                        default: throw new InvalidOperationException("알 수 없는 건물 문자: " + line[col]);
                    }
                    GameObject prefab = gm.Catalog.GetBuildingPrefab(kind, level);
                    Assert.IsNotNull(prefab, kind + " 프리팹이 카탈로그에 없다");
                    GameObject go = Object.Instantiate(prefab, body.Center + dir * body.Radius, SphereMath.SurfaceRotation(dir, forward), body.transform);
                    Building b = go.GetComponent<Building>();
                    Assert.IsNotNull(b, kind + " 프리팹에 Building 이 없다");
                    cluster.Register(b);
                }
            }

            Assert.AreEqual(expectedCount, cluster.Buildings.Count, "부하 세계 건물 수");
            Assert.AreEqual(2, cluster.Transmitters.Count);
            Assert.AreEqual(2, cluster.Receivers.Count);
            for (int i = 0; i < 2; i++)
            {
                gm.Transmission.Pair(cluster.Transmitters[i], cluster.Receivers[i]);
            }
            gm.Transmission.Evaluate();
            gm.Power.MarkLinksDirty();
            gm.Power.Refresh();
            foreach (Transmitter t in cluster.Transmitters)
            {
                if (t.State == TransmissionState.Connected) cluster.PairsConnected++;
            }
            return cluster;
        }

        void Register(Building b)
        {
            Buildings.Add(b);
            Counts.TryGetValue(b.Kind, out int n);
            Counts[b.Kind] = n + 1;
            switch (b)
            {
                case Turret t: Turrets.Add(t); break;
                case MissileLauncher m: Launchers.Add(m); break;
                case Laser l: Lasers.Add(l); break;
                case ShieldGenerator s: Shields.Add(s); break;
                case Radar r: Radars.Add(r); break;
                case Extractor e: Extractors.Add(e); break;
                case Pylon p: Pylons.Add(p); break;
                case Transmitter x: Transmitters.Add(x); break;
                case Receiver v: Receivers.Add(v); break;
            }
        }

        public string Describe()
        {
            return $"추출기 3단 Lv.1 {Extractors.Count} · 포탑 {Turrets.Count} · 미사일 발사대 {Launchers.Count} · 레이저 {Lasers.Count} · 보호막 발생기 {Shields.Count} · 레이더 {Radars.Count} · 송전탑 {Pylons.Count} · 송신기 {Transmitters.Count} · 수신기 {Receivers.Count} = {Buildings.Count}개";
        }
    }

    /// <summary>
    /// 부하 세계의 비행 중 웨이브 운석 60개. 웨이브가 쓰는 같은 경로(WaveManager.SpawnMeteorAt)로 만들고, 측정 회차마다 같은 시드로 고도/목표를 다시 정한다(Reseed).
    /// 탐지되는 무리 40개(고도 450~1100m: 레이더 3개의 탐지 고도 3500m 안)와 탐지되지 않는 무리 20개(고도 3800~5300m)로 나눈다.
    /// 어느 무리도 측정 동안(최대 수 초, 낙하 45m/s 이하) 지표에 닿지 않고, 소행성 궤도 껍질(낮은 궤도 고도 2500m, 높은 궤도 6000m)을 지나지도 않는다.
    /// 월드 시간은 그대로 흐른다(운석은 매 프레임 낙하한다). 예상 낙하 지점(SetPredictedImpact)은 웨이브 운석처럼 정해 둔다.
    /// </summary>
    public sealed class PerfMeteors
    {
        public const int DetectedGroup = 40;
        public const int HiddenGroup = 20;
        public const float DetectedAltitudeMin = 450f, DetectedAltitudeMax = 1100f;
        public const float HiddenAltitudeMin = 3800f, HiddenAltitudeMax = 5300f;

        public readonly List<Meteor> Items = new List<Meteor>();
        int detectedCount = DetectedGroup;

        /// <summary>탐지되는 무리 / 탐지되지 않는 무리의 운석 수를 고른다 (기본 40 + 20 = 60, 에셋 연결 6단계의 비교용은 70 + 30 = 100)</summary>
        public static PerfMeteors Spawn(GameManager gm, int detected = DetectedGroup, int hidden = HiddenGroup)
        {
            var field = new PerfMeteors { detectedCount = detected };
            int total = detected + hidden;
            for (int i = 0; i < total; i++) field.Items.Add(SpawnOne(gm, i));
            return field;
        }

        static Meteor SpawnOne(GameManager gm, int index)
        {
            // 크기 구성: 대형 6 / 중형 18 / 소형 36
            MeteorSize size = index % 10 == 0 ? MeteorSize.Large : (index % 10 <= 3 ? MeteorSize.Medium : MeteorSize.Small);
            Meteor m = gm.Waves.SpawnMeteorAt(size, gm.Planet.Center + Vector3.up * (gm.Planet.Radius + 1500f));
            Assert.IsNotNull(m, "운석을 만들지 못했다: " + size);
            return m;
        }

        /// <summary>
        /// 앞 회차에서 지표/소행성에 닿거나 사라진 운석을 같은 크기로 다시 만든다 (에셋 연결 2단계: 모델이 무거워 프레임이 길어지면 같은 프레임 수 동안 월드 시간이 더 흘러
        /// 낮은 고도의 운석이 측정 도중 지표에 닿는다. 다음 회차는 다시 60개 부하로 시작해야 한다). 새로 만든 수를 돌려준다. 고도 · 목표는 이어서 Reseed 가 정한다.
        /// </summary>
        public int Replenish(GameManager gm)
        {
            int made = 0;
            for (int i = 0; i < Items.Count; i++)
            {
                if (Items[i] != null && Items[i].IsAlive) continue;
                Items[i] = SpawnOne(gm, i);
                made++;
            }
            return made;
        }

        public int AliveCount
        {
            get
            {
                int n = 0;
                foreach (Meteor m in Items)
                {
                    if (m != null && m.IsAlive) n++;
                }
                return n;
            }
        }

        /// <summary>
        /// 운석 60개의 고도와 목표를 다시 정한다. 목표(충돌 예정 지점)는 centerLocal(행성 로컬 단위 방향) 둘레 반경 radiusMeters 안의 지표 점(면적 균일)이다.
        /// 월드 생성 방향은 웨이브와 같이 그 고도에서 떨어지는 동안의 행성 자전만큼 미리 돌린 방향이다(DropZoneMath.SpawnDirection).
        /// </summary>
        public void Reseed(GameManager gm, Vector3 centerLocal, float radiusMeters, int seed)
        {
            Planet planet = gm.Planet;
            Replenish(gm);
            var rng = new System.Random(seed);
            Vector3 c = centerLocal.normalized;
            Vector3 e1 = Vector3.Cross(c, Mathf.Abs(c.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 e2 = Vector3.Cross(c, e1);
            for (int i = 0; i < Items.Count; i++)
            {
                Meteor m = Items[i];
                if (m == null || !m.IsAlive) continue;
                bool detectedGroup = i < detectedCount;
                float u = (float)rng.NextDouble();
                float phi = (float)(rng.NextDouble() * 2.0 * Math.PI);
                float alpha = Mathf.Sqrt(u) * radiusMeters / planet.Radius;
                Vector3 tangent = Mathf.Cos(phi) * e1 + Mathf.Sin(phi) * e2;
                Vector3 target = (c * Mathf.Cos(alpha) + tangent * Mathf.Sin(alpha)).normalized;

                float lo = detectedGroup ? DetectedAltitudeMin : HiddenAltitudeMin;
                float hi = detectedGroup ? DetectedAltitudeMax : HiddenAltitudeMax;
                float altitude = lo + (hi - lo) * (float)rng.NextDouble();
                float fallSeconds = DropZoneMath.FallSeconds(altitude, m.Settings.visualRadius, m.Settings.fallSpeed);
                float spinRate = planet.IsDead ? 0f : planet.RotationSpeedDeg;
                Vector3 worldDirection = DropZoneMath.SpawnDirection(target, planet.Axis, planet.SpinDegrees, spinRate, fallSeconds);
                m.transform.position = planet.Center + worldDirection.normalized * (planet.Radius + altitude);
                m.SetPredictedImpact(target);
            }
            gm.Detection.Invalidate();
        }
    }

    /// <summary>
    /// ProfilerRecorder 묶음. 측정 구간(Reset 뒤 프레임 수)의 프레임당 평균을 구한다. 시간 마커는 ms/프레임, 카운터는 프레임당 값.
    /// 이름이 이 Unity 에서 안 잡히면(Valid false) 해당 항목은 '사용 불가'로 기록한다. 에디터 PlayMode 의 값이다(빌드가 아님).
    /// </summary>
    public sealed class PerfCounters : IDisposable
    {
        public struct Reading
        {
            public bool Valid;
            public int Samples;
            public double PerFrameMean;
            public double Max;
        }

        sealed class Entry
        {
            public string Key;
            public bool IsTime;
            public ProfilerRecorder Recorder;
            public double Sum, Max;
            public int Seen;
        }

        readonly List<Entry> entries = new List<Entry>();

        public PerfCounters()
        {
            AddTime("MainThread", ProfilerCategory.Internal, "Main Thread");
            AddTime("ScriptUpdate", ProfilerCategory.Scripts, "Update.ScriptRunBehaviourUpdate");
            AddTime("ScriptLateUpdate", ProfilerCategory.Scripts, "PreLateUpdate.ScriptRunBehaviourLateUpdate");
            AddTime("PhysicsSync", ProfilerCategory.Physics, "Physics.SyncTransforms");
            AddTime("Culling", ProfilerCategory.Render, "Culling");
            AddTime("UpdateAllRenderers", ProfilerCategory.Render, "PostLateUpdate.UpdateAllRenderers");
            AddTime("UpdateCanvases", ProfilerCategory.Render, "PostLateUpdate.PlayerUpdateCanvases");
            AddTime("PresentFrame", ProfilerCategory.Render, "Gfx.PresentFrame");
            AddTime("WaitLastPresentation", ProfilerCategory.Render, "TimeUpdate.WaitForLastPresentationAndUpdateTime");
            AddTime("WaitForPresent", ProfilerCategory.Render, "Gfx.WaitForPresentOnGfxThread");
            AddTime("WaitForRenderThread", ProfilerCategory.Render, "Gfx.WaitForRenderThread");
            AddCount("GcBytes", ProfilerCategory.Memory, "GC Allocated In Frame");
            AddCount("GcAllocs", ProfilerCategory.Memory, "GC Allocation In Frame Count");
            AddCount("SetPass", ProfilerCategory.Render, "SetPass Calls Count");
            AddCount("DrawCalls", ProfilerCategory.Render, "Draw Calls Count");
            AddCount("Batches", ProfilerCategory.Render, "Batches Count");
            AddCount("Triangles", ProfilerCategory.Render, "Triangles Count");
            AddCount("Vertices", ProfilerCategory.Render, "Vertices Count");
            AddCount("ShadowCasters", ProfilerCategory.Render, "Shadow Casters Count");
        }

        void AddTime(string key, ProfilerCategory category, string name) => Add(key, category, name, true);

        void AddCount(string key, ProfilerCategory category, string name) => Add(key, category, name, false);

        void Add(string key, ProfilerCategory category, string name, bool isTime)
        {
            entries.Add(new Entry { Key = key, IsTime = isTime, Recorder = ProfilerRecorder.StartNew(category, name, 4) });
        }

        /// <summary>측정 구간을 시작한다 (합계를 비운다)</summary>
        public void Reset()
        {
            foreach (Entry e in entries)
            {
                e.Sum = 0.0;
                e.Max = 0.0;
                e.Seen = 0;
            }
        }

        /// <summary>
        /// 프레임마다 한 번 부른다(코루틴이 다음 프레임에 재개된 직후): 각 마커/카운터의 '마지막으로 끝난 표본'(= 바로 앞 프레임의 값)을 읽어 쌓는다.
        /// 한 프레임에 여러 번 불리는 마커는 마지막 호출의 값만 잡히므로 그런 마커의 합은 과소 추정일 수 있다(스레드 시간 항목은 모두 프레임당 한 번 도는 마커다).
        /// </summary>
        public void Sample()
        {
            foreach (Entry e in entries)
            {
                if (!e.Recorder.Valid || e.Recorder.Count <= 0) continue;
                double v = e.Recorder.LastValue;
                e.Sum += v;
                if (v > e.Max) e.Max = v;
                e.Seen++;
            }
        }

        public bool IsValid(string key)
        {
            foreach (Entry e in entries)
            {
                if (e.Key == key) return e.Recorder.Valid;
            }
            return false;
        }

        /// <summary>측정 구간(Reset 뒤 Sample 을 부른 프레임 수 frames)의 프레임당 평균. 시간 마커 = ms, 카운터 = 프레임당 값. Samples = 표본을 읽은 프레임 수.</summary>
        public Reading Read(string key, int frames)
        {
            foreach (Entry e in entries)
            {
                if (e.Key != key) continue;
                var reading = new Reading { Valid = e.Recorder.Valid };
                if (!reading.Valid) return reading;
                double scale = e.IsTime ? 1e-6 : 1.0; // ns -> ms
                reading.Samples = e.Seen;
                reading.PerFrameMean = frames > 0 ? e.Sum * scale / frames : 0.0;
                reading.Max = e.Max * scale;
                return reading;
            }
            return default;
        }

        public void Dispose()
        {
            foreach (Entry e in entries) e.Recorder.Dispose();
            entries.Clear();
        }
    }

    /// <summary>프레임 시간 표본의 통계 (ms)</summary>
    public sealed class FrameStats
    {
        public int Count;
        public double Mean, Median, P95, P99, Max, Min;

        public static FrameStats From(double[] times)
        {
            int n = times.Length;
            var sorted = (double[])times.Clone();
            Array.Sort(sorted);
            double sum = 0.0;
            foreach (double t in times) sum += t;
            return new FrameStats
            {
                Count = n,
                Mean = sum / n,
                Median = n % 2 == 1 ? sorted[n / 2] : 0.5 * (sorted[n / 2 - 1] + sorted[n / 2]),
                P95 = sorted[Math.Min(n - 1, (int)(n * 0.95))],
                P99 = sorted[Math.Min(n - 1, (int)(n * 0.99))],
                Max = sorted[n - 1],
                Min = sorted[0],
            };
        }

        public static double Fps(double ms) => ms > 0.0 ? 1000.0 / ms : 0.0;
    }
}
