using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    // 5차 1단계 시간 배속 검증 도구. 프레임이 없는 [Test] 가 '시나리오 세계'를 만들어 배율(1 · 8 · 64 ...)마다 구동기(SimulationLoop)로 돌리고, 게임 시각(PlayTime)으로 적은 사건 기록(SimTrace)을 남긴다.
    // 배율이 달라도 같은 게임 시간을 돌렸다면 기록이 같아야 한다 (총알 · 미사일 · 레이저가 표적을 건너뛰지 않고, 착탄 지점 · 궤도 · 재가동 시각이 1배와 같다).
    // 이 파일은 SimulationLoop 의 구현이 아니라 계약(공개 면: RunFrame / Step / Register / ForceDriver ...)만 보고 쓴 독립 검증이다.

    /// <summary>운석 하나가 끝난 방식 (기록용)</summary>
    public enum SimEndKind { ShotDown, Impact, Absorbed, Asteroid }

    /// <summary>끝난 운석 하나의 기록. <see cref="Time"/> 은 끝난 순간의 게임 진행 시간(PlayTime)이다.</summary>
    public struct SimEnd
    {
        public double Time;
        public MeteorSize Size;
        public SimEndKind Kind;
        /// <summary>끝난 곳의 지표 점 (행성 로컬, 소행성 충돌이면 그 소행성의 로컬)</summary>
        public Vector3 LocalPoint;
        public bool HasPrediction;
        /// <summary>지표 충돌 + 예측 방향이 있을 때: 예측 충돌 지점과 실제 충돌 지점의 호 길이 (m). 그 밖에는 0</summary>
        public double PredictionError;
        public string AsteroidName;
    }

    /// <summary>날았던 미사일 하나의 기록 (발사 시각 · 끝난 시각 · 결과 · 최근접 거리)</summary>
    public sealed class SimMissileRecord
    {
        public double LaunchTime;
        public double EndTime = double.NaN;
        public MissileOutcome Outcome = MissileOutcome.Flying;
        public float Age;
        public float ClosestApproach = float.PositiveInfinity;
        public Vector3 HitPoint;
        public bool HadTarget;
        public MeteorSize TargetSize;
        /// <summary>명중 판정 구의 반지름 = 표적 운석 반지름 + 여유 (표적이 있었을 때)</summary>
        public float HitRadius;
        public bool Done;
        internal Missile Missile;
        internal bool Destroyed;
    }

    /// <summary>포탑 하나의 기록: 총 발사 수와 발사한 게임 시각 목록 (하위 스텝마다 표본을 떠서 얻는다)</summary>
    public sealed class SimTurretRecord
    {
        public int Shots;
        public readonly List<double> ShotTimes = new List<double>();
    }

    /// <summary>레이저 하나의 기록: 누적 피해</summary>
    public sealed class SimLaserRecord
    {
        public double Damage;
    }

    /// <summary>미사일 발사대 하나의 기록</summary>
    public sealed class SimLauncherRecord
    {
        public int Launched;
        public readonly List<double> LaunchTimes = new List<double>();
    }

    public struct SimStateChange
    {
        public double Time;
        public NukeState State;
    }

    /// <summary>땅에 내려앉은 파편 하나의 기록: 착지를 본 게임 시각과 수량 (구동기 세션에서는 착지한 스텝의 다음 스텝 훅이 본다 - 모든 실행이 같은 규칙이라 견줄 수 있다)</summary>
    public struct SimDebrisLanding
    {
        public double Time;
        public int Amount;
    }

    /// <summary>핵 사일로 하나의 기록: 발사 시각과 상태 기계의 전이 시각 (경보 -> 발사 -> 재장전 -> 대기)</summary>
    public sealed class SimSiloRecord
    {
        public int Launches;
        public float ReloadRemaining;
        public NukeState FinalState;
        public readonly List<double> LaunchTimes = new List<double>();
        public readonly List<SimStateChange> States = new List<SimStateChange>();
    }

    /// <summary>보호막 발생기 하나의 기록: 꺼진 게임 시각과 다시 켜진 게임 시각 (NaN = 일어나지 않았다)</summary>
    public sealed class SimShieldRecord
    {
        public bool OfflineAtStart;
        public bool OfflineAtEnd;
        /// <summary>처음 꺼진 게임 시각. 꺼진 채 시작했으면 0, 운석에 맞아 꺼졌으면 그 스텝의 시각</summary>
        public double OfflineSince = double.NaN;
        public double BackOnlineTime = double.NaN;
        public float Health;
        public float RestartRemaining;
        public int Absorbed;
        public int Pierced;
    }

    /// <summary>소행성 하나의 기록: 끝 위치(해석 중심 double · transform float), 해석 위치와의 차이, 움직임 알림 수, 위치 표본으로 잰 공전 주기</summary>
    public sealed class SimAsteroidRecord
    {
        public string Name;
        public double X, Y, Z;
        public Vector3 Position;
        public double ExactError;
        public int MovedEvents;
        public double Period = double.NaN;
        public double SecondLapPeriod = double.NaN;
        public readonly OrbitTestUtil.Samples Samples = new OrbitTestUtil.Samples();
    }

    /// <summary>
    /// 한 번의 시험 실행이 남긴 기록. 배율 · 프레임 길이가 달라도 같은 게임 시간 동안 같은 시나리오를 돌렸다면 서로 견줄 수 있게
    /// '게임 시각(PlayTime)으로 적은 사건 목록'과 '끝 상태'만 담는다. 실행 방식(배율 · 프레임 수 · 스텝 수)은 따로 두고 견주지 않는다.
    /// </summary>
    public sealed class SimTrace
    {
        // ── 실행 방식 (견주지 않는다) ───────────────────────────
        public string Label = "";
        public int Multiplier = 1;
        public float RealDt;
        public int Frames;
        public int StepsPerFrame;
        public float StepSeconds;
        public float EffectiveMultiplier = 1f;
        public int LastStepCount;
        /// <summary>하위 스텝 훅이 센 스텝 수 (엔진 루프 세션에서는 <see cref="SimSession.SampleFrame"/> 을 부른 횟수 = 표본을 뜬 프레임 수)</summary>
        public long SubSteps;

        // ── 게임 시간 · 월드 ────────────────────────────────────
        public double PlayTime;
        public double SpinDegrees;
        public int PlanetMoves;
        public float PlanetLife;
        public int WaveNumber;
        public int PendingMeteors;
        public int LiveMeteors;
        public double FirstWaveTime = double.NaN;
        public readonly List<double> SpawnTimes = new List<double>();
        /// <summary>웨이브가 시작된 게임 시각 (웨이브 번호가 오른 스텝의 시각, 시작마다 하나). 웨이브 타이머 누적이 한 번이라도 어긋나면 이 목록이 달라진다</summary>
        public readonly List<double> WaveStarts = new List<double>();

        // ── 통계 · 지갑 · 파편 ──────────────────────────────────
        public int MeteorsSpawned, MeteorsShotDown, MeteorImpacts, MeteorsAbsorbed, AsteroidImpacts, BuildingsDestroyed;
        public int Wallet;
        public int WalletWood, WalletOre;
        public int DebrisCount, DebrisLanded, DebrisAmount;
        /// <summary>파편이 땅에 내려앉은 시각 (착지마다 하나, 관찰한 순서). 파편은 천체 중력으로 떨어지므로 스냅샷 · 스텝 길이가 어긋나면 착지 시각이 달라진다</summary>
        public readonly List<SimDebrisLanding> DebrisLandings = new List<SimDebrisLanding>();

        // ── 연출 (배속에서는 일부러 줄어든다 - 견주지 않는다) ────
        public int MuzzleFlashes, MeteorBursts;

        // ── 사건 ────────────────────────────────────────────────
        public readonly List<SimEnd> Ends = new List<SimEnd>();
        public readonly List<SimTurretRecord> Turrets = new List<SimTurretRecord>();
        public readonly List<SimLaserRecord> Lasers = new List<SimLaserRecord>();
        public readonly List<SimLauncherRecord> Launchers = new List<SimLauncherRecord>();
        public readonly List<SimMissileRecord> Missiles = new List<SimMissileRecord>();
        public readonly List<SimSiloRecord> Silos = new List<SimSiloRecord>();
        public readonly List<SimShieldRecord> Shields = new List<SimShieldRecord>();
        public readonly List<SimAsteroidRecord> Asteroids = new List<SimAsteroidRecord>();

        /// <summary>포탑 전체의 발사 수 합</summary>
        public int TotalShots
        {
            get
            {
                int n = 0;
                for (int i = 0; i < Turrets.Count; i++) n += Turrets[i].Shots;
                return n;
            }
        }

        /// <summary>레이저 전체의 누적 피해 합</summary>
        public double TotalLaserDamage
        {
            get
            {
                double sum = 0.0;
                for (int i = 0; i < Lasers.Count; i++) sum += Lasers[i].Damage;
                return sum;
            }
        }

        /// <summary>명중한 미사일 수</summary>
        public int MissileHits
        {
            get
            {
                int n = 0;
                for (int i = 0; i < Missiles.Count; i++)
                {
                    if (Missiles[i].Outcome == MissileOutcome.Hit) n++;
                }
                return n;
            }
        }

        public int CountEnds(SimEndKind kind)
        {
            int n = 0;
            for (int i = 0; i < Ends.Count; i++)
            {
                if (Ends[i].Kind == kind) n++;
            }
            return n;
        }

        /// <summary>지표 충돌 중 예측이 있는 것의 예측 오차 최댓값 (m). 없으면 0</summary>
        public double MaxPredictionError
        {
            get
            {
                double worst = 0.0;
                for (int i = 0; i < Ends.Count; i++)
                {
                    if (Ends[i].Kind == SimEndKind.Impact && Ends[i].HasPrediction && Ends[i].PredictionError > worst) worst = Ends[i].PredictionError;
                }
                return worst;
            }
        }

        /// <summary>끝난 운석이 하나도 없으면 NaN</summary>
        public double FirstEndTime => Ends.Count > 0 ? Ends[0].Time : double.NaN;

        /// <summary>시험 로그(Metric)에 쓸 한 줄 요약</summary>
        public string Describe()
        {
            var sb = new StringBuilder();
            sb.Append(Label).Append(": ");
            sb.Append(SubSteps.ToString(CultureInfo.InvariantCulture)).Append("스텝 PlayTime ").Append(PlayTime.ToString("F4", CultureInfo.InvariantCulture)).Append("s");
            sb.Append(" / 운석 끝 ").Append(Ends.Count);
            sb.Append(" (격추 ").Append(CountEnds(SimEndKind.ShotDown));
            sb.Append(" 충돌 ").Append(CountEnds(SimEndKind.Impact));
            sb.Append(" 흡수 ").Append(CountEnds(SimEndKind.Absorbed));
            sb.Append(" 소행성 ").Append(CountEnds(SimEndKind.Asteroid)).Append(")");
            if (Turrets.Count > 0) sb.Append(" / 포탑 ").Append(TotalShots).Append("발");
            if (Lasers.Count > 0) sb.Append(" / 레이저 피해 ").Append(TotalLaserDamage.ToString("F3", CultureInfo.InvariantCulture));
            if (Missiles.Count > 0) sb.Append(" / 미사일 ").Append(Missiles.Count).Append("발(명중 ").Append(MissileHits).Append(")");
            if (Silos.Count > 0) sb.Append(" / 핵 발사 ").Append(Silos[0].Launches).Append("회");
            if (WaveStarts.Count > 0) sb.Append(" / 웨이브 시작 ").Append(WaveStarts.Count).Append("회");
            if (DebrisCount > 0) sb.Append(" / 파편 ").Append(DebrisCount).Append("개(착지 ").Append(DebrisLanded).Append(")");
            if (Shields.Count > 0 && !double.IsNaN(Shields[0].BackOnlineTime)) sb.Append(" / 보호막 재가동 ").Append(Shields[0].BackOnlineTime.ToString("F4", CultureInfo.InvariantCulture)).Append("s");
            if (Asteroids.Count > 0 && !double.IsNaN(Asteroids[0].Period)) sb.Append(" / 공전 주기 ").Append(Asteroids[0].Period.ToString("F4", CultureInfo.InvariantCulture)).Append("s");
            double error = MaxPredictionError;
            if (error > 0.0) sb.Append(" / 착탄 예측 오차 최대 ").Append(error.ToString("E2", CultureInfo.InvariantCulture)).Append("m");
            return sb.ToString();
        }
    }

    /// <summary>시나리오 하나: 설정 조정 + 월드 구성 + (선택) 게임 시각에 맞춘 대본. 배율마다 같은 시나리오 객체를 새 세계에 다시 구성한다.</summary>
    public sealed class SimScenario
    {
        public string Name = "";
        /// <summary>돌릴 게임 시간 (초). 실제로는 <see cref="SimRunOptions.AlignSeconds"/> 의 배수로 올림해서 모든 배율이 같은 스텝에서 끝나게 한다</summary>
        public double Seconds = 10.0;
        public bool WithWaves;
        public bool WithAsteroids;
        /// <summary>소행성 위치 표본을 뜨는 하위 스텝 간격 (공전 주기 실측용)</summary>
        public int SampleEvery = 16;
        public Action<GameConfig> Tweak;
        public Action<SimContext> Build;
    }

    /// <summary>한 번의 실행 방식</summary>
    public sealed class SimRunOptions
    {
        public int Multiplier = 1;
        /// <summary>실제 프레임 길이 (초). 구동기는 이것을 최대 스텝 길이 이하로 잘게 나눈 하위 스텝으로 돌린다</summary>
        public float RealDt = 1f / 60f;
        public bool ForceDriver = true;
        /// <summary>0 이면 설정(devTools.maxSubstepSeconds) 그대로</summary>
        public float MaxSubstepSeconds;
        /// <summary>0 이면 설정(devTools.maxStepsPerFrame) 그대로</summary>
        public int MaxStepsPerFrame;
        /// <summary>null 이면 설정(devTools.timeMultipliers) 그대로. 사다리에 없는 배율(3 · 5 ...)을 시험할 때 쓴다</summary>
        public int[] Ladder;
        /// <summary>실행 길이를 올림하는 단위 (게임 초). 기본은 64배 프레임 하나 = 64/60초라서 1 · 2 · 4 ... 64배가 모두 같은 스텝에서 끝난다</summary>
        public double AlignSeconds = 64.0 / 60.0;
        /// <summary>구동기 대신 이 파일의 손으로 쓴 기준 루프(계약의 스텝 순서)로 돈다</summary>
        public bool ReferenceLoop;
        /// <summary>프레임을 이 하네스가 돌리지 않고 Unity 가 돌린다 ([UnityTest] 에서 실제 Update 루프와 견줄 때). 하위 스텝 훅은 달지 않는다 - 대신 시험이 프레임마다 <see cref="SimSession.SampleFrame"/> 을 불러 기록을 뜬다</summary>
        public bool EngineLoop;

        public static SimRunOptions X(int multiplier)
        {
            return new SimRunOptions { Multiplier = multiplier };
        }

        /// <summary>
        /// 음성 대조군: 64배 프레임(64/60초) 하나를 하위 스텝으로 나누지 않고 거친 스텝 '하나'로 돈다 (프레임 길이 1.0667초, 최대 스텝 길이를 크게 해서 쪼개지지 않는다).
        /// 구동기를 쓰지 않던 시절의 64배(한 프레임에 dt x 64)와 같다. 이 거친 스텝에서는 알려진 열화가 나와야 한다.
        /// </summary>
        public static SimRunOptions Coarse()
        {
            return new SimRunOptions { Multiplier = 1, RealDt = 64f / 60f, MaxSubstepSeconds = 10f };
        }

        public static SimRunOptions Reference()
        {
            return new SimRunOptions { ReferenceLoop = true };
        }

        public string Label
        {
            get
            {
                if (ReferenceLoop) return "기준 루프";
                string dt = RealDt.ToString("F4", CultureInfo.InvariantCulture);
                if (EngineLoop) return ForceDriver ? "엔진 루프 + 구동기 x" + Multiplier : "엔진 루프 (기존 Update)";
                return "구동기 x" + Multiplier + " (프레임 " + dt + "s)";
            }
        }
    }

    /// <summary>스텝 훅: 구동기에 등록해 하위 스텝마다 불리는 평범한 C# 객체 (<see cref="ISimStep"/>)</summary>
    sealed class SimProbe : ISimStep
    {
        readonly Action action;

        public SimProbe(Action action)
        {
            this.action = action;
        }

        public void SimStep(float h)
        {
            action();
        }
    }

    /// <summary>
    /// 시나리오가 세계를 구성하고 기록하는 데 쓰는 문맥. 시설은 Add... 로 만들어야 기록에 잡힌다. 대본(<see cref="At"/>)은 게임 시각이 되는 첫 하위 스텝에서
    /// 운석 낙하 · 보호막 틱 뒤(구동기의 World 단계)에 실행된다 - 프레임 길이 · 배율과 무관하게 같은 스텝이다.
    /// </summary>
    public sealed class SimContext
    {
        struct Scripted
        {
            public double Time;
            public int Order;
            public Action<SimContext> Action;
        }

        public readonly TestWorld World;
        public readonly SimTrace Trace;
        public readonly List<Turret> Turrets = new List<Turret>();
        public readonly List<Laser> Lasers = new List<Laser>();
        public readonly List<MissileLauncher> Launchers = new List<MissileLauncher>();
        public readonly List<NukeSilo> Silos = new List<NukeSilo>();
        public readonly List<ShieldGenerator> Shields = new List<ShieldGenerator>();

        readonly List<Scripted> scripts = new List<Scripted>();
        int nextScript;
        int lastSpawned;
        int lastWave;
        int sampleEvery = 16;
        // 이미 착지를 적은 파편 (착지한 파편은 수집될 때까지 Debris.All 에 남으므로 한 번만 적는다)
        readonly HashSet<Debris> landedSeen = new HashSet<Debris>();

        public GameManager Gm => World.Gm;

        /// <summary>등록한 대본 수 (엔진 루프 세션은 대본을 돌릴 수 없다)</summary>
        public int ScriptCount => scripts.Count;

        internal SimContext(TestWorld world, SimTrace trace, int sampleEvery)
        {
            World = world;
            Trace = trace;
            this.sampleEvery = sampleEvery;
        }

        // ── 시설 만들기 (기록에 잡힌다) ─────────────────────────

        public Turret AddTurret(Vector3 direction)
        {
            Turret turret = World.SpawnTurret(direction);
            Turrets.Add(turret);
            return turret;
        }

        public Laser AddLaser(Vector3 direction)
        {
            Laser laser = World.SpawnLaser(direction);
            Lasers.Add(laser);
            return laser;
        }

        public MissileLauncher AddLauncher(Vector3 direction)
        {
            MissileLauncher launcher = World.SpawnMissileLauncher(direction);
            Launchers.Add(launcher);
            return launcher;
        }

        public NukeSilo AddSilo(Vector3 direction)
        {
            var silo = (NukeSilo)World.SpawnBuilding(BuildingKind.NukeSilo, direction);
            Silos.Add(silo);
            return silo;
        }

        public ShieldGenerator AddShield(Vector3 direction)
        {
            ShieldGenerator shield = World.SpawnShield(direction);
            Shields.Add(shield);
            return shield;
        }

        public Meteor Spawn(MeteorSize size, Vector3 worldPosition)
        {
            return World.SpawnMeteor(size, worldPosition);
        }

        /// <summary>게임 진행 시간이 playTime 에 닿는 첫 하위 스텝에서 action 을 한 번 실행한다</summary>
        public void At(double playTime, Action<SimContext> action)
        {
            scripts.Add(new Scripted { Time = playTime, Order = scripts.Count, Action = action });
        }

        // ── 기록 ────────────────────────────────────────────────

        static int CompareScripts(Scripted a, Scripted b)
        {
            int c = a.Time.CompareTo(b.Time);
            return c != 0 ? c : a.Order.CompareTo(b.Order);
        }

        /// <summary>구성이 끝난 시점의 값을 기록 틀에 담는다 (시설별 기록 생성, 움직임 알림 구독)</summary>
        internal void CaptureInitial()
        {
            SimTrace t = Trace;
            scripts.Sort(CompareScripts);

            for (int i = 0; i < Turrets.Count; i++) t.Turrets.Add(new SimTurretRecord { Shots = Turrets[i].ShotsFired });
            for (int i = 0; i < Lasers.Count; i++) t.Lasers.Add(new SimLaserRecord { Damage = Lasers[i].TotalDamageDealt });
            for (int i = 0; i < Launchers.Count; i++) t.Launchers.Add(new SimLauncherRecord { Launched = Launchers[i].MissilesLaunched });
            for (int i = 0; i < Silos.Count; i++)
            {
                var record = new SimSiloRecord { Launches = Silos[i].LaunchCount, FinalState = Silos[i].State };
                record.States.Add(new SimStateChange { Time = 0.0, State = Silos[i].State });
                t.Silos.Add(record);
            }
            for (int i = 0; i < Shields.Count; i++)
            {
                bool offline = Shields[i].IsOffline;
                t.Shields.Add(new SimShieldRecord { OfflineAtStart = offline, OfflineSince = offline ? 0.0 : double.NaN });
            }

            IReadOnlyList<Asteroid> asteroids = Gm.Asteroids;
            for (int i = 0; i < asteroids.Count; i++)
            {
                var record = new SimAsteroidRecord { Name = asteroids[i].DisplayName };
                asteroids[i].Moved += _ => record.MovedEvents++;
                t.Asteroids.Add(record);
            }
            Gm.Planet.Moved += _ => Trace.PlanetMoves++;
            lastSpawned = Gm.Stats.MeteorsSpawned;
            lastWave = Gm.Waves != null ? Gm.Waves.WaveNumber : 0;
        }

        /// <summary>운석이 끝날 때마다 (Meteor.Ended) 그 순간의 게임 시각과 함께 기록한다</summary>
        internal void OnMeteorEnd(MeteorEnd e)
        {
            var record = new SimEnd { Time = Gm.PlayTime, Size = e.Size, LocalPoint = e.LocalPoint, HasPrediction = e.HasPrediction, AsteroidName = "" };
            if (e.AsteroidImpact)
            {
                record.Kind = SimEndKind.Asteroid;
                record.AsteroidName = e.Asteroid != null ? e.Asteroid.DisplayName : "";
            }
            else if (e.Absorbed)
            {
                record.Kind = SimEndKind.Absorbed;
            }
            else if (e.Impacted)
            {
                record.Kind = SimEndKind.Impact;
                if (e.HasPrediction) record.PredictionError = DropZoneMath.AngleRad(e.LocalPoint, e.PredictedLocalDirection) * Gm.Planet.Radius;
            }
            else
            {
                record.Kind = SimEndKind.ShotDown;
            }
            Trace.Ends.Add(record);
        }

        /// <summary>하위 스텝의 World 단계 훅: 때가 된 대본을 실행한다 (새로 생긴 운석은 이번 스텝에 움직이지 않는다)</summary>
        internal void WorldPhase()
        {
            double now = Gm.PlayTime;
            while (nextScript < scripts.Count && scripts[nextScript].Time <= now)
            {
                Scripted s = scripts[nextScript];
                nextScript++;
                s.Action(this);
            }
        }

        /// <summary>
        /// 하위 스텝의 끝(Projectile 단계 훅): 이 스텝에서 바뀐 값을 게임 시각과 함께 기록한다.
        /// 엔진 루프 세션에서는 하위 스텝 훅이 없으니 시험이 프레임마다 <see cref="SimSession.SampleFrame"/> 으로 같은 일을 시킨다 (프레임이 끝난 시점의 값을 적는다).
        /// </summary>
        internal void EndPhase()
        {
            SimTrace t = Trace;
            t.SubSteps++;
            double now = Gm.PlayTime;

            WaveManager waves = Gm.Waves;
            if (waves != null && double.IsNaN(t.FirstWaveTime) && waves.WaveNumber > 0) t.FirstWaveTime = now;
            if (waves != null)
            {
                while (lastWave < waves.WaveNumber)
                {
                    t.WaveStarts.Add(now);
                    lastWave++;
                }
            }
            int spawned = Gm.Stats.MeteorsSpawned;
            while (lastSpawned < spawned)
            {
                t.SpawnTimes.Add(now);
                lastSpawned++;
            }

            // 파편이 땅에 내려앉았는가: 착지는 스텝의 맨 끝(파편 낙하)에서 일어나므로 구동기 세션은 다음 스텝의 이 훅이 처음 본다
            List<Debris> debris = Debris.All;
            for (int i = 0; i < debris.Count; i++)
            {
                Debris piece = debris[i];
                if (piece == null || !piece.Landed || !landedSeen.Add(piece)) continue;
                t.DebrisLandings.Add(new SimDebrisLanding { Time = now, Amount = piece.Amount });
            }

            for (int i = 0; i < Turrets.Count; i++)
            {
                SimTurretRecord record = t.Turrets[i];
                int shots = Turrets[i].ShotsFired;
                for (int k = record.Shots; k < shots; k++) record.ShotTimes.Add(now);
                record.Shots = shots;
            }
            for (int i = 0; i < Lasers.Count; i++) t.Lasers[i].Damage = Lasers[i].TotalDamageDealt;
            for (int i = 0; i < Launchers.Count; i++)
            {
                SimLauncherRecord record = t.Launchers[i];
                int launched = Launchers[i].MissilesLaunched;
                for (int k = record.Launched; k < launched; k++) record.LaunchTimes.Add(now);
                record.Launched = launched;
            }
            for (int i = 0; i < Silos.Count; i++)
            {
                SimSiloRecord record = t.Silos[i];
                NukeSilo silo = Silos[i];
                int launches = silo.LaunchCount;
                for (int k = record.Launches; k < launches; k++) record.LaunchTimes.Add(now);
                record.Launches = launches;
                NukeState state = silo.State;
                if (state != record.States[record.States.Count - 1].State) record.States.Add(new SimStateChange { Time = now, State = state });
            }
            for (int i = 0; i < Shields.Count; i++)
            {
                SimShieldRecord record = t.Shields[i];
                bool offline = Shields[i].IsOffline;
                if (offline)
                {
                    if (double.IsNaN(record.OfflineSince)) record.OfflineSince = now;
                }
                else if (!double.IsNaN(record.OfflineSince) && double.IsNaN(record.BackOnlineTime))
                {
                    record.BackOnlineTime = now;
                }
            }

            TrackMissiles(now);

            if (sampleEvery > 0 && t.SubSteps % sampleEvery == 0 && t.Asteroids.Count > 0)
            {
                IReadOnlyList<Asteroid> asteroids = Gm.Asteroids;
                Vector3 center = Gm.Planet.Center;
                for (int i = 0; i < asteroids.Count; i++) t.Asteroids[i].Samples.Add(now, asteroids[i].transform.position, center);
            }
        }

        SimMissileRecord FindMissile(Missile missile)
        {
            List<SimMissileRecord> list = Trace.Missiles;
            for (int i = 0; i < list.Count; i++)
            {
                if (ReferenceEquals(list[i].Missile, missile)) return list[i];
            }
            return null;
        }

        /// <summary>날고 있는 미사일을 처음 본 스텝을 발사 시각으로 적고, 끝난(명중 · 소멸) 미사일은 끝난 스텝의 시각과 결과를 적는다</summary>
        void TrackMissiles(double now)
        {
            List<Missile> active = Missile.Active;
            for (int i = 0; i < active.Count; i++)
            {
                Missile missile = active[i];
                if (missile == null || FindMissile(missile) != null) continue;
                var record = new SimMissileRecord { LaunchTime = now, Missile = missile };
                Meteor target = missile.Target;
                if (target != null)
                {
                    record.HadTarget = true;
                    record.TargetSize = target.Size;
                    record.HitRadius = target.Settings.visualRadius + Gm.Config.missileLauncher.hitMargin;
                }
                Trace.Missiles.Add(record);
            }

            List<SimMissileRecord> records = Trace.Missiles;
            for (int i = 0; i < records.Count; i++)
            {
                SimMissileRecord record = records[i];
                if (record.Done) continue;
                Missile missile = record.Missile;
                if (missile.Outcome == MissileOutcome.Flying) continue;
                record.Done = true;
                record.EndTime = now;
                record.Outcome = missile.Outcome;
                record.Age = missile.Age;
                record.ClosestApproach = missile.ClosestApproach;
                record.HitPoint = missile.HitPoint;
            }
        }

        /// <summary>
        /// 프레임 끝: 끝난 미사일 객체를 지금 없앤다. 실제 게임에서는 Destroy 가 프레임 끝에 반영되는데 프레임이 없는 [Test] 에서는 반영되지 않아
        /// 핵 사일로가 '날아간 탄(Unity null)'을 기다리며 재장전 상태에 머물기 때문이다 (NukeWeaponPlayTests 가 DestroyImmediate 로 하는 것과 같다).
        /// </summary>
        internal void FrameEnd()
        {
            List<SimMissileRecord> records = Trace.Missiles;
            for (int i = 0; i < records.Count; i++)
            {
                SimMissileRecord record = records[i];
                if (!record.Done || record.Destroyed) continue;
                record.Destroyed = true;
                if (record.Missile != null) Object.DestroyImmediate(record.Missile.gameObject);
            }
        }

        /// <summary>실행이 끝났을 때 시설 · 소행성의 끝 값을 기록에 옮긴다</summary>
        internal void Complete()
        {
            SimTrace t = Trace;
            // 포탑의 발사 수도 끝 값을 옮긴다: 엔진 루프 세션에는 하위 스텝 훅이 없어서 (표본을 뜨지 않으면) 처음에 적은 값 그대로 남아 두 실행이 0 대 0 으로 '같아' 보이던 구멍이 있었다
            for (int i = 0; i < Turrets.Count; i++) t.Turrets[i].Shots = Turrets[i].ShotsFired;
            for (int i = 0; i < Lasers.Count; i++) t.Lasers[i].Damage = Lasers[i].TotalDamageDealt;
            for (int i = 0; i < Launchers.Count; i++) t.Launchers[i].Launched = Launchers[i].MissilesLaunched;
            for (int i = 0; i < Silos.Count; i++)
            {
                t.Silos[i].Launches = Silos[i].LaunchCount;
                t.Silos[i].ReloadRemaining = Silos[i].ReloadRemaining;
                t.Silos[i].FinalState = Silos[i].State;
            }
            for (int i = 0; i < Shields.Count; i++)
            {
                SimShieldRecord record = t.Shields[i];
                ShieldGenerator shield = Shields[i];
                record.OfflineAtEnd = shield.IsOffline;
                record.Health = shield.Health;
                record.RestartRemaining = shield.RestartRemaining;
                record.Absorbed = shield.AbsorbedCount;
                record.Pierced = shield.PiercedCount;
            }

            IReadOnlyList<Asteroid> asteroids = Gm.Asteroids;
            for (int i = 0; i < asteroids.Count; i++)
            {
                Asteroid asteroid = asteroids[i];
                SimAsteroidRecord record = t.Asteroids[i];
                DVec3 center = asteroid.CenterD;
                record.X = center.X;
                record.Y = center.Y;
                record.Z = center.Z;
                record.Position = asteroid.transform.position;
                record.ExactError = (V3d.From(record.Position) - OrbitTestUtil.D(asteroid.ExactCenterAt(Gm.PlayTime))).Length;
                record.Period = record.Samples.Period(out _);
                record.SecondLapPeriod = SecondLapPeriod(record.Samples, record.Period);
            }

            t.PlayTime = Gm.PlayTime;
            t.SpinDegrees = Gm.Planet.SpinDegrees;
            t.PlanetLife = Gm.Planet.Life;
            t.WaveNumber = Gm.Waves != null ? Gm.Waves.WaveNumber : 0;
            t.PendingMeteors = Gm.Waves != null ? Gm.Waves.PendingCount : 0;
            t.LiveMeteors = Meteor.Active.Count;
            GameStats stats = Gm.Stats;
            t.MeteorsSpawned = stats.MeteorsSpawned;
            t.MeteorsShotDown = stats.MeteorsShotDown;
            t.MeteorImpacts = stats.MeteorImpacts;
            t.MeteorsAbsorbed = stats.MeteorsAbsorbed;
            t.AsteroidImpacts = stats.AsteroidImpacts;
            t.BuildingsDestroyed = stats.BuildingsDestroyed;
            t.Wallet = Gm.Wallet.Amount;
            t.WalletWood = Gm.Wallet.Wood;
            t.WalletOre = Gm.Wallet.Ore;

            List<Debris> debris = Debris.All;
            t.DebrisCount = debris.Count;
            for (int i = 0; i < debris.Count; i++)
            {
                t.DebrisAmount += debris[i].Amount;
                if (debris[i].Landed) t.DebrisLanded++;
            }
            if (FxRunner.Instance != null)
            {
                t.MuzzleFlashes = FxRunner.Instance.MuzzleFlashesEmitted;
                t.MeteorBursts = FxRunner.Instance.MeteorBurstsEmitted;
            }
        }

        /// <summary>첫 바퀴가 끝난 뒤의 표본만으로 잰 둘째 바퀴 주기. 한 바퀴를 못 채우면 NaN</summary>
        static double SecondLapPeriod(OrbitTestUtil.Samples samples, double firstPeriod)
        {
            if (double.IsNaN(firstPeriod) || samples.Times.Count < 8) return double.NaN;
            double start = samples.Times[0] + firstPeriod;
            int first = samples.Times.FindIndex(time => time >= start);
            if (first < 0 || samples.Times.Count - first < 8) return double.NaN;
            List<double> times = samples.Times.GetRange(first, samples.Times.Count - first);
            List<V3d> relative = samples.Relative.GetRange(first, samples.Relative.Count - first);
            return OrbitTestUtil.MeasurePeriod(times, relative, out _);
        }
    }

    /// <summary>
    /// 시험 하나가 시나리오를 한 번 돌리는 동안의 세계 · 기록 · 구독을 쥔 객체. <c>using</c> 으로 쓴다 - 끝나면 구독을 풀고 세계를 정리한다.
    /// 프레임을 이 하네스가 돌리면 <see cref="RunFrames"/>, Unity 의 실제 루프에 맡기면 <see cref="Frames"/> 만큼 프레임을 지난 뒤 <see cref="Finish"/>.
    /// </summary>
    public sealed class SimSession : IDisposable
    {
        readonly SimRunOptions options;
        TestWorld world;
        SimContext context;
        SimStepPlan plan;
        bool subscribed;
        bool disposed;

        public TestWorld World => world;
        public GameManager Gm => world.Gm;
        public SimContext Context => context;
        public SimTrace Trace => context.Trace;
        /// <summary>돌릴 프레임 수</summary>
        public int Frames { get; private set; }

        internal SimSession(SimScenario scenario, SimRunOptions options)
        {
            this.options = options;
            SimRunOptions opt = options;
            Action<GameConfig> tweak = config =>
            {
                if (scenario.Tweak != null) scenario.Tweak(config);
                if (opt.MaxSubstepSeconds > 0f) config.devTools.maxSubstepSeconds = opt.MaxSubstepSeconds;
                if (opt.MaxStepsPerFrame > 0) config.devTools.maxStepsPerFrame = opt.MaxStepsPerFrame;
                if (opt.Ladder != null) config.devTools.timeMultipliers = opt.Ladder;
            };
            world = TestWorld.Create(tweak, scenario.WithWaves, false, false, scenario.WithAsteroids);
            try
            {
                var trace = new SimTrace { Label = scenario.Name + " / " + options.Label, Multiplier = options.Multiplier, RealDt = options.RealDt };
                context = new SimContext(world, trace, scenario.SampleEvery);
                Meteor.Ended += OnMeteorEnd;
                subscribed = true;
                scenario.Build(context);
                context.CaptureInitial();

                if (options.EngineLoop)
                {
                    Assert.AreEqual(0, context.ScriptCount, "엔진 루프 세션은 대본(At)을 돌릴 수 없다: 하위 스텝 훅이 없다");
                    GameInput.Source = new FakeInput();   // 월드를 만들면 입력이 장치로 되돌려지므로 그 뒤에 꽂는다
                }
                if (!options.ReferenceLoop)
                {
                    world.UseMultiplier(options.Multiplier, options.ForceDriver);
                    if (!options.EngineLoop)
                    {
                        world.Gm.Sim.Register(new SimProbe(context.WorldPhase), SimPhase.World);
                        world.Gm.Sim.Register(new SimProbe(context.EndPhase), SimPhase.Projectile);
                    }
                }
                else
                {
                    Assert.AreEqual(1, options.Multiplier, "기준 루프는 배율 1 만 안다");
                }

                DevToolsConfig dev = world.Config.devTools;
                int planned = options.ReferenceLoop ? 1 : options.Multiplier;
                plan = SimStepPlans.Compute(options.RealDt, planned, dev.maxSubstepSeconds, dev.maxStepsPerFrame, true);
                double perFrame = plan.Steps * (double)plan.StepSeconds;
                double aligned = Math.Ceiling(scenario.Seconds / options.AlignSeconds - 1e-9) * options.AlignSeconds;
                Frames = (int)Math.Round(aligned / perFrame);
                Assert.Greater(Frames, 0, "돌릴 프레임이 없다");
                trace.Frames = Frames;
                trace.StepsPerFrame = plan.Steps;
                trace.StepSeconds = plan.StepSeconds;
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        void OnMeteorEnd(MeteorEnd e)
        {
            context.OnMeteorEnd(e);
        }

        /// <summary>프레임을 이 하네스가 돈다: 프레임마다 구동기의 RunFrame(실제 프레임 길이) 또는 기준 루프의 스텝들. 프레임이 끝날 때마다 끝난 미사일 객체를 정리한다</summary>
        public void RunFrames()
        {
            Assert.IsFalse(options.EngineLoop, "엔진 루프 세션은 프레임을 Unity 가 돌린다");
            for (int frame = 0; frame < Frames; frame++)
            {
                if (options.ReferenceLoop)
                {
                    for (int k = 0; k < plan.Steps; k++) ReferenceStep(plan.StepSeconds);
                }
                else
                {
                    world.Gm.Sim.RunFrame(options.RealDt);
                }
                context.FrameEnd();
            }
        }

        /// <summary>
        /// 엔진 루프 세션 전용: Unity 가 프레임 하나를 돈 뒤(<c>yield return null</c> 바로 다음, 그 프레임의 모든 Update 가 끝난 시점)에 부른다. 하위 스텝 훅이 없는 대신 프레임이 끝난 시점의 값을
        /// 구동기 세션의 하위 스텝 훅과 같은 방식으로 적는다 - 포탑의 발사 수 · 발사 시각, 레이저 피해, 발사대 · 사일로의 발사, 날아간 미사일과 그 결과, 보호막 상태, 웨이브 시작 · 운석 생성 시각, 파편 착지.
        /// (이것을 부르지 않으면 두 실행의 기록에는 끝 상태만 남고, 중간에 일어난 일은 비어 있다)
        /// </summary>
        public void SampleFrame()
        {
            Assert.IsTrue(options.EngineLoop, "프레임 표본은 엔진 루프 세션에서만 쓴다 (구동기 세션은 하위 스텝 훅이 적는다)");
            context.EndPhase();
        }

        /// <summary>끝 상태를 기록에 옮기고 돌려준다</summary>
        public SimTrace Finish()
        {
            SimTrace t = context.Trace;
            SimulationLoop sim = world.Gm.Sim;
            t.EffectiveMultiplier = sim.EffectiveMultiplier;
            t.LastStepCount = sim.LastStepCount;
            context.Complete();
            return t;
        }

        /// <summary>
        /// 손으로 쓴 기준 하위 스텝: 계약(step1_contract.md)의 Step(h) 순서를 그대로 적었다 - 게임 진행 시간 -> 행성 자전 -> 소행성 -> 스냅샷(운석 · 미사일 · 낙하 중 파편) ->
        /// 웨이브 -> 운석 -> 보호막 -> [World 훅] -> 송수신 평가 -> 탐지 -> 포탑 · 레이저 · 발사대 · 사일로 -> 미사일 -> [끝 훅] -> 파편 낙하.
        /// 구동기(SimulationLoop.Step)의 결과가 이것과 같아야 한다. 할당은 신경 쓰지 않는다 (시험용).
        /// </summary>
        void ReferenceStep(float h)
        {
            GameManager gm = world.Gm;
            gm.AdvancePlayTime(h);
            if (gm.Planet.isActiveAndEnabled) gm.Planet.Step(h);
            IReadOnlyList<Asteroid> asteroids = gm.Asteroids;
            for (int i = 0; i < asteroids.Count; i++)
            {
                if (asteroids[i] != null && asteroids[i].isActiveAndEnabled) asteroids[i].UpdateOrbit();
            }

            var meteors = new List<Meteor>(Meteor.Active);
            var missiles = new List<Missile>(Missile.Active);
            var debris = new List<Debris>();
            for (int i = 0; i < Debris.All.Count; i++)
            {
                if (Debris.All[i] != null && !Debris.All[i].Landed) debris.Add(Debris.All[i]);
            }

            if (gm.Waves != null && gm.Waves.isActiveAndEnabled) gm.Waves.Tick(h);
            for (int i = 0; i < meteors.Count; i++)
            {
                Meteor meteor = meteors[i];
                if (meteor != null && meteor.IsAlive && meteor.isActiveAndEnabled) meteor.Advance(h);
            }
            var shields = new List<ShieldGenerator>(ShieldGenerator.Generators);
            for (int i = 0; i < shields.Count; i++)
            {
                ShieldGenerator shield = shields[i];
                if (shield != null && !shield.IsDestroyed && shield.isActiveAndEnabled) shield.Tick(h);
            }
            context.WorldPhase();

            if (gm.Transmission != null && gm.Transmission.isActiveAndEnabled) gm.Transmission.Evaluate();
            if (gm.Detection != null && gm.Detection.isActiveAndEnabled) gm.Detection.Refresh();

            var buildings = new List<Building>(Building.All);
            for (int i = 0; i < buildings.Count; i++)
            {
                Building building = buildings[i];
                if (building == null || building.IsDestroyed || !building.isActiveAndEnabled) continue;
                if (building is Turret turret) turret.Tick(h);
                else if (building is Laser laser) laser.Tick(h);
                else if (building is MissileLauncher launcher) launcher.Tick(h);
                else if (building is NukeSilo silo) silo.Tick(h);
            }
            for (int i = 0; i < missiles.Count; i++)
            {
                Missile missile = missiles[i];
                if (missile != null && missile.Outcome == MissileOutcome.Flying && missile.isActiveAndEnabled) missile.Step(h);
            }
            context.EndPhase();
            for (int i = 0; i < debris.Count; i++)
            {
                Debris piece = debris[i];
                if (piece != null && !piece.Landed && piece.isActiveAndEnabled) piece.Fall(h);
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (subscribed)
            {
                Meteor.Ended -= OnMeteorEnd;
                subscribed = false;
            }
            if (world != null)
            {
                world.Dispose();
                world = null;
            }
        }
    }

    /// <summary>시나리오를 배율 · 프레임 길이를 바꿔 돌리고 기록을 얻는 진입점</summary>
    public static class SimHarness
    {
        /// <summary>세션을 만든다 (세계 구성까지). 호출한 쪽이 <c>using</c> 으로 정리한다</summary>
        public static SimSession Begin(SimScenario scenario, SimRunOptions options)
        {
            return new SimSession(scenario, options);
        }

        /// <summary>시나리오를 처음부터 끝까지 이 하네스가 돌리고 기록을 돌려준다 (세계는 정리한다)</summary>
        public static SimTrace Run(SimScenario scenario, SimRunOptions options)
        {
            using (SimSession session = Begin(scenario, options))
            {
                session.RunFrames();
                return session.Finish();
            }
        }

        public static SimTrace Run(SimScenario scenario, int multiplier)
        {
            return Run(scenario, SimRunOptions.X(multiplier));
        }
    }

    /// <summary>두 기록을 견주는 허용 오차</summary>
    public sealed class SimCompareOptions
    {
        /// <summary>사건 시각 오차 (초)</summary>
        public double TimeTolerance = 1e-9;
        /// <summary>착탄 지점 · 위치 오차 (m)</summary>
        public double PositionTolerance = 1e-4;
        /// <summary>피해량 · 체력 같은 값의 오차</summary>
        public double ValueTolerance = 1e-6;
        /// <summary>행성 누적 자전 각도 오차 (도)</summary>
        public double SpinTolerance = 1e-6;
        /// <summary>하위 스텝 훅이 남긴 목록(발사 시각 · 상태 전이 · 스텝 수 · 움직임 알림 수)까지 견준다</summary>
        public bool PerStep = true;
        /// <summary>같은 프레임에 끝난 운석의 순서는 구분하지 않는다 (같은 시각 · 종류 · 지점으로 정렬해 견준다)</summary>
        public bool SortEnds;
        /// <summary>하위 스텝 길이가 같다 (false 면 스텝 길이에 따라 달라지는 값 - 파편 착지 수 · 소행성 끝 위치 - 은 견주지 않는다)</summary>
        public bool SameStepSize = true;

        /// <summary>2의 거듭제곱 배율끼리 같은 프레임 길이: 모든 것이 같아야 한다</summary>
        public static SimCompareOptions Exact => new SimCompareOptions();

        /// <summary>구동기와 실제 Update 루프 견주기: 사건 목록은 정렬해서 견주고 하위 스텝 훅 값은 견주지 않는다</summary>
        public static SimCompareOptions Engine => new SimCompareOptions { PerStep = false, SortEnds = true };

        /// <summary>
        /// 하위 스텝 길이가 다른 실행끼리: 사건 시각은 toleranceSeconds 이내 (보통 스텝 하나, 체력을 틱 수로 올림하는 사건이 이어지면 몇 스텝), 착탄 지점은 1mm, 피해 합 · 체력은 3 이내
        /// (틱 수가 하나 달라지면 0.7 정도 달라지고, 사건이 넷 이어지면 몇 틱이 더해질 수 있다).
        /// </summary>
        public static SimCompareOptions Loose(double toleranceSeconds)
        {
            return new SimCompareOptions
            {
                TimeTolerance = toleranceSeconds + 1e-6,
                PositionTolerance = 1e-3,
                ValueTolerance = 3.0,
                SpinTolerance = 1e-3,
                PerStep = false,
                SameStepSize = false,
            };
        }
    }

    /// <summary>두 <see cref="SimTrace"/> 비교: 같으면 null, 다르면 첫 차이를 설명하는 문장</summary>
    public static class SimCompare
    {
        public static void AssertSame(SimTrace expected, SimTrace actual, SimCompareOptions options, string what)
        {
            string diff = Diff(expected, actual, options);
            if (diff != null) Assert.Fail(what + ": [" + expected.Label + "] 와 [" + actual.Label + "] 가 다르다 - " + diff + "\n  기준: " + expected.Describe() + "\n  비교: " + actual.Describe());
        }

        public static string Diff(SimTrace e, SimTrace a, SimCompareOptions o)
        {
            string d;
            if ((d = DiffWorld(e, a, o)) != null) return d;
            if ((d = DiffEnds(e, a, o)) != null) return d;
            if ((d = DiffTurrets(e, a, o)) != null) return d;
            if ((d = DiffLasers(e, a, o)) != null) return d;
            if ((d = DiffLaunchers(e, a, o)) != null) return d;
            if ((d = DiffMissiles(e, a, o)) != null) return d;
            if ((d = DiffSilos(e, a, o)) != null) return d;
            if ((d = DiffShields(e, a, o)) != null) return d;
            if ((d = DiffAsteroids(e, a, o)) != null) return d;
            return null;
        }

        /// <summary>두 기록 사이 사건 시각 · 착탄 지점 · 예측 오차의 최대 편차를 한 줄로 (보고용). 사건 수가 다르면 그렇다고 알린다</summary>
        public static string Deviation(SimTrace e, SimTrace a)
        {
            if (e.Ends.Count != a.Ends.Count) return "사건 수가 다르다";
            double time = 0.0, position = 0.0, error = 0.0;
            for (int i = 0; i < e.Ends.Count; i++)
            {
                time = Math.Max(time, Math.Abs(e.Ends[i].Time - a.Ends[i].Time));
                position = Math.Max(position, Vector3.Distance(e.Ends[i].LocalPoint, a.Ends[i].LocalPoint));
                error = Math.Max(error, Math.Abs(e.Ends[i].PredictionError - a.Ends[i].PredictionError));
            }
            return "사건 시각 편차 최대 " + time.ToString("E1", CultureInfo.InvariantCulture) + "s, 착탄 지점 편차 최대 " + position.ToString("E1", CultureInfo.InvariantCulture) + "m, 예측 오차 편차 최대 " + error.ToString("E1", CultureInfo.InvariantCulture) + "m";
        }

        static bool Near(double x, double y, double tolerance)
        {
            if (double.IsNaN(x) || double.IsNaN(y)) return double.IsNaN(x) && double.IsNaN(y);
            if (double.IsInfinity(x) || double.IsInfinity(y)) return x == y; // 무한대끼리(예: 끝까지 표적에 다가가지 못한 미사일의 최근접 거리)는 같다. 무한대 - 무한대 는 NaN 이라 아래 뺄셈으로는 같다고 못 한다
            return Math.Abs(x - y) <= tolerance;
        }

        static string Num(double v)
        {
            return v.ToString("R", CultureInfo.InvariantCulture);
        }

        static string DiffWorld(SimTrace e, SimTrace a, SimCompareOptions o)
        {
            if (!Near(e.PlayTime, a.PlayTime, o.SameStepSize ? o.TimeTolerance : o.TimeTolerance * 4.0)) return "끝 게임 시각 " + Num(e.PlayTime) + " / " + Num(a.PlayTime);
            if (!Near(e.SpinDegrees, a.SpinDegrees, o.SpinTolerance)) return "행성 누적 자전 " + Num(e.SpinDegrees) + " / " + Num(a.SpinDegrees);
            if (!Near(e.PlanetLife, a.PlanetLife, o.ValueTolerance)) return "행성 생명력 " + Num(e.PlanetLife) + " / " + Num(a.PlanetLife);
            if (e.MeteorsSpawned != a.MeteorsSpawned) return "생성한 운석 수 " + e.MeteorsSpawned + " / " + a.MeteorsSpawned;
            if (e.MeteorsShotDown != a.MeteorsShotDown) return "격추 통계 " + e.MeteorsShotDown + " / " + a.MeteorsShotDown;
            if (e.MeteorImpacts != a.MeteorImpacts) return "충돌 통계 " + e.MeteorImpacts + " / " + a.MeteorImpacts;
            if (e.MeteorsAbsorbed != a.MeteorsAbsorbed) return "흡수 통계 " + e.MeteorsAbsorbed + " / " + a.MeteorsAbsorbed;
            if (e.AsteroidImpacts != a.AsteroidImpacts) return "소행성 충돌 통계 " + e.AsteroidImpacts + " / " + a.AsteroidImpacts;
            if (e.BuildingsDestroyed != a.BuildingsDestroyed) return "파괴된 건물 수 " + e.BuildingsDestroyed + " / " + a.BuildingsDestroyed;
            if (e.Wallet != a.Wallet) return "지갑 " + e.Wallet + " / " + a.Wallet;
            if (e.WalletWood != a.WalletWood || e.WalletOre != a.WalletOre) return "지갑 성분 나무 " + e.WalletWood + "/" + a.WalletWood + " 광석 " + e.WalletOre + "/" + a.WalletOre;
            if (e.WaveNumber != a.WaveNumber) return "웨이브 번호 " + e.WaveNumber + " / " + a.WaveNumber;
            if (e.PendingMeteors != a.PendingMeteors) return "대기 중인 운석 수 " + e.PendingMeteors + " / " + a.PendingMeteors;
            if (e.LiveMeteors != a.LiveMeteors) return "떠 있는 운석 수 " + e.LiveMeteors + " / " + a.LiveMeteors;
            if (e.DebrisCount != a.DebrisCount) return "파편 수 " + e.DebrisCount + " / " + a.DebrisCount;
            if (e.DebrisAmount != a.DebrisAmount) return "파편 수량 합 " + e.DebrisAmount + " / " + a.DebrisAmount;
            if (o.SameStepSize && e.DebrisLanded != a.DebrisLanded) return "착지한 파편 수 " + e.DebrisLanded + " / " + a.DebrisLanded;
            if (o.PerStep)
            {
                if (e.SubSteps != a.SubSteps) return "하위 스텝 수 " + e.SubSteps + " / " + a.SubSteps;
                if (e.PlanetMoves != a.PlanetMoves) return "행성 움직임 알림 수 " + e.PlanetMoves + " / " + a.PlanetMoves;
                if (!Near(e.FirstWaveTime, a.FirstWaveTime, o.TimeTolerance)) return "첫 웨이브 시각 " + Num(e.FirstWaveTime) + " / " + Num(a.FirstWaveTime);
                if (e.SpawnTimes.Count != a.SpawnTimes.Count) return "운석 생성 횟수 " + e.SpawnTimes.Count + " / " + a.SpawnTimes.Count;
                for (int i = 0; i < e.SpawnTimes.Count; i++)
                {
                    if (!Near(e.SpawnTimes[i], a.SpawnTimes[i], o.TimeTolerance)) return "운석 " + i + " 번째 생성 시각 " + Num(e.SpawnTimes[i]) + " / " + Num(a.SpawnTimes[i]);
                }
                if (e.WaveStarts.Count != a.WaveStarts.Count) return "웨이브 시작 횟수 " + e.WaveStarts.Count + " / " + a.WaveStarts.Count;
                for (int i = 0; i < e.WaveStarts.Count; i++)
                {
                    if (!Near(e.WaveStarts[i], a.WaveStarts[i], o.TimeTolerance)) return (i + 1) + "번째 웨이브 시작 시각 " + Num(e.WaveStarts[i]) + " / " + Num(a.WaveStarts[i]);
                }
                string landing = DiffLandings(e, a, o);
                if (landing != null) return landing;
            }
            return null;
        }

        static int CompareLandings(SimDebrisLanding x, SimDebrisLanding y)
        {
            int c = x.Time.CompareTo(y.Time);
            return c != 0 ? c : x.Amount.CompareTo(y.Amount);
        }

        /// <summary>파편 착지: 개수, 그리고 (시각 · 수량 순으로 정렬해) 하나하나의 착지 시각. 같은 스텝에 내려앉은 파편끼리의 순서는 구분하지 않는다</summary>
        static string DiffLandings(SimTrace e, SimTrace a, SimCompareOptions o)
        {
            if (e.DebrisLandings.Count != a.DebrisLandings.Count) return "파편 착지 횟수 " + e.DebrisLandings.Count + " / " + a.DebrisLandings.Count;
            var left = new List<SimDebrisLanding>(e.DebrisLandings);
            var right = new List<SimDebrisLanding>(a.DebrisLandings);
            left.Sort(CompareLandings);
            right.Sort(CompareLandings);
            for (int i = 0; i < left.Count; i++)
            {
                if (left[i].Amount != right[i].Amount) return "파편 " + i + " 번째 착지 수량 " + left[i].Amount + " / " + right[i].Amount;
                if (!Near(left[i].Time, right[i].Time, o.TimeTolerance)) return "파편 " + i + " 번째 착지 시각 " + Num(left[i].Time) + " / " + Num(right[i].Time);
            }
            return null;
        }

        static int CompareEnds(SimEnd x, SimEnd y)
        {
            int c = x.Time.CompareTo(y.Time);
            if (c != 0) return c;
            c = x.Kind.CompareTo(y.Kind);
            if (c != 0) return c;
            c = x.Size.CompareTo(y.Size);
            if (c != 0) return c;
            c = x.LocalPoint.x.CompareTo(y.LocalPoint.x);
            if (c != 0) return c;
            c = x.LocalPoint.y.CompareTo(y.LocalPoint.y);
            if (c != 0) return c;
            return x.LocalPoint.z.CompareTo(y.LocalPoint.z);
        }

        static string DiffEnds(SimTrace e, SimTrace a, SimCompareOptions o)
        {
            if (e.Ends.Count != a.Ends.Count) return "끝난 운석 수 " + e.Ends.Count + " / " + a.Ends.Count;
            var left = new List<SimEnd>(e.Ends);
            var right = new List<SimEnd>(a.Ends);
            if (o.SortEnds)
            {
                left.Sort(CompareEnds);
                right.Sort(CompareEnds);
            }
            for (int i = 0; i < left.Count; i++)
            {
                SimEnd x = left[i], y = right[i];
                string tag = "끝난 운석 " + i + "번째(" + x.Size + ")";
                if (x.Kind != y.Kind || x.Size != y.Size) return tag + " 종류 " + x.Size + "/" + x.Kind + " vs " + y.Size + "/" + y.Kind;
                if (!Near(x.Time, y.Time, o.TimeTolerance)) return tag + " 끝난 시각 " + Num(x.Time) + " / " + Num(y.Time);
                if (Vector3.Distance(x.LocalPoint, y.LocalPoint) > o.PositionTolerance) return tag + " 끝난 지점 " + x.LocalPoint + " / " + y.LocalPoint + " (차이 " + Vector3.Distance(x.LocalPoint, y.LocalPoint).ToString("E2", CultureInfo.InvariantCulture) + "m)";
                if (x.HasPrediction != y.HasPrediction) return tag + " 예측 유무";
                if (!Near(x.PredictionError, y.PredictionError, o.PositionTolerance)) return tag + " 예측 오차 " + Num(x.PredictionError) + " / " + Num(y.PredictionError);
                if (x.AsteroidName != y.AsteroidName) return tag + " 부딪힌 소행성 " + x.AsteroidName + " / " + y.AsteroidName;
            }
            return null;
        }

        static string DiffTurrets(SimTrace e, SimTrace a, SimCompareOptions o)
        {
            if (e.Turrets.Count != a.Turrets.Count) return "포탑 수";
            for (int i = 0; i < e.Turrets.Count; i++)
            {
                SimTurretRecord x = e.Turrets[i], y = a.Turrets[i];
                if (x.Shots != y.Shots) return "포탑 " + i + " 발사 수 " + x.Shots + " / " + y.Shots;
                if (!o.PerStep) continue;
                for (int k = 0; k < x.ShotTimes.Count; k++)
                {
                    if (!Near(x.ShotTimes[k], y.ShotTimes[k], o.TimeTolerance)) return "포탑 " + i + " 의 " + k + "번째 발사 시각 " + Num(x.ShotTimes[k]) + " / " + Num(y.ShotTimes[k]);
                }
            }
            return null;
        }

        static string DiffLasers(SimTrace e, SimTrace a, SimCompareOptions o)
        {
            if (e.Lasers.Count != a.Lasers.Count) return "레이저 수";
            for (int i = 0; i < e.Lasers.Count; i++)
            {
                if (!Near(e.Lasers[i].Damage, a.Lasers[i].Damage, o.ValueTolerance)) return "레이저 " + i + " 누적 피해 " + Num(e.Lasers[i].Damage) + " / " + Num(a.Lasers[i].Damage);
            }
            return null;
        }

        static string DiffLaunchers(SimTrace e, SimTrace a, SimCompareOptions o)
        {
            if (e.Launchers.Count != a.Launchers.Count) return "발사대 수";
            for (int i = 0; i < e.Launchers.Count; i++)
            {
                SimLauncherRecord x = e.Launchers[i], y = a.Launchers[i];
                if (x.Launched != y.Launched) return "발사대 " + i + " 발사 수 " + x.Launched + " / " + y.Launched;
                if (!o.PerStep) continue;
                for (int k = 0; k < x.LaunchTimes.Count; k++)
                {
                    if (!Near(x.LaunchTimes[k], y.LaunchTimes[k], o.TimeTolerance)) return "발사대 " + i + " 의 " + k + "번째 발사 시각 " + Num(x.LaunchTimes[k]) + " / " + Num(y.LaunchTimes[k]);
                }
            }
            return null;
        }

        static string DiffMissiles(SimTrace e, SimTrace a, SimCompareOptions o)
        {
            if (e.Missiles.Count != a.Missiles.Count) return "날았던 미사일 수 " + e.Missiles.Count + " / " + a.Missiles.Count;
            for (int i = 0; i < e.Missiles.Count; i++)
            {
                SimMissileRecord x = e.Missiles[i], y = a.Missiles[i];
                string tag = "미사일 " + i;
                if (x.Outcome != y.Outcome) return tag + " 결과 " + x.Outcome + " / " + y.Outcome;
                if (x.HadTarget != y.HadTarget || (x.HadTarget && x.TargetSize != y.TargetSize)) return tag + " 표적";
                if (!Near(x.LaunchTime, y.LaunchTime, o.TimeTolerance)) return tag + " 발사 시각 " + Num(x.LaunchTime) + " / " + Num(y.LaunchTime);
                if (!Near(x.EndTime, y.EndTime, o.TimeTolerance)) return tag + " 끝난 시각 " + Num(x.EndTime) + " / " + Num(y.EndTime);
                if (!Near(x.Age, y.Age, o.TimeTolerance + 1e-6)) return tag + " 비행 시간 " + Num(x.Age) + " / " + Num(y.Age);
                if (!Near(x.ClosestApproach, y.ClosestApproach, o.PositionTolerance)) return tag + " 최근접 거리 " + Num(x.ClosestApproach) + " / " + Num(y.ClosestApproach);
                if (x.Outcome == MissileOutcome.Hit && Vector3.Distance(x.HitPoint, y.HitPoint) > o.PositionTolerance) return tag + " 명중점 " + x.HitPoint + " / " + y.HitPoint;
            }
            return null;
        }

        static string DiffSilos(SimTrace e, SimTrace a, SimCompareOptions o)
        {
            if (e.Silos.Count != a.Silos.Count) return "핵 사일로 수";
            for (int i = 0; i < e.Silos.Count; i++)
            {
                SimSiloRecord x = e.Silos[i], y = a.Silos[i];
                if (x.Launches != y.Launches) return "사일로 " + i + " 발사 횟수 " + x.Launches + " / " + y.Launches;
                if (x.FinalState != y.FinalState) return "사일로 " + i + " 끝 상태 " + x.FinalState + " / " + y.FinalState;
                if (!Near(x.ReloadRemaining, y.ReloadRemaining, o.ValueTolerance)) return "사일로 " + i + " 남은 재장전 " + Num(x.ReloadRemaining) + " / " + Num(y.ReloadRemaining);
                if (!o.PerStep) continue;
                if (x.States.Count != y.States.Count) return "사일로 " + i + " 상태 전이 횟수 " + x.States.Count + " / " + y.States.Count;
                for (int k = 0; k < x.States.Count; k++)
                {
                    if (x.States[k].State != y.States[k].State) return "사일로 " + i + " 의 " + k + "번째 전이 상태 " + x.States[k].State + " / " + y.States[k].State;
                    if (!Near(x.States[k].Time, y.States[k].Time, o.TimeTolerance)) return "사일로 " + i + " 의 " + k + "번째 전이(" + x.States[k].State + ") 시각 " + Num(x.States[k].Time) + " / " + Num(y.States[k].Time);
                }
                for (int k = 0; k < x.LaunchTimes.Count; k++)
                {
                    if (!Near(x.LaunchTimes[k], y.LaunchTimes[k], o.TimeTolerance)) return "사일로 " + i + " 의 " + k + "번째 발사 시각 " + Num(x.LaunchTimes[k]) + " / " + Num(y.LaunchTimes[k]);
                }
            }
            return null;
        }

        static string DiffShields(SimTrace e, SimTrace a, SimCompareOptions o)
        {
            if (e.Shields.Count != a.Shields.Count) return "보호막 수";
            for (int i = 0; i < e.Shields.Count; i++)
            {
                SimShieldRecord x = e.Shields[i], y = a.Shields[i];
                if (x.OfflineAtEnd != y.OfflineAtEnd) return "보호막 " + i + " 끝에 꺼져 있는가 " + x.OfflineAtEnd + " / " + y.OfflineAtEnd;
                if (!Near(x.OfflineSince, y.OfflineSince, o.TimeTolerance)) return "보호막 " + i + " 꺼진 시각 " + Num(x.OfflineSince) + " / " + Num(y.OfflineSince);
                if (!Near(x.BackOnlineTime, y.BackOnlineTime, o.TimeTolerance)) return "보호막 " + i + " 재가동 시각 " + Num(x.BackOnlineTime) + " / " + Num(y.BackOnlineTime);
                if (!Near(x.Health, y.Health, o.ValueTolerance)) return "보호막 " + i + " 체력 " + Num(x.Health) + " / " + Num(y.Health);
                if (!Near(x.RestartRemaining, y.RestartRemaining, o.ValueTolerance)) return "보호막 " + i + " 남은 재가동 시간 " + Num(x.RestartRemaining) + " / " + Num(y.RestartRemaining);
                if (x.Absorbed != y.Absorbed || x.Pierced != y.Pierced) return "보호막 " + i + " 흡수 · 관통 횟수 " + x.Absorbed + "/" + x.Pierced + " vs " + y.Absorbed + "/" + y.Pierced;
            }
            return null;
        }

        static string DiffAsteroids(SimTrace e, SimTrace a, SimCompareOptions o)
        {
            if (e.Asteroids.Count != a.Asteroids.Count) return "소행성 수";
            for (int i = 0; i < e.Asteroids.Count; i++)
            {
                SimAsteroidRecord x = e.Asteroids[i], y = a.Asteroids[i];
                if (o.SameStepSize)
                {
                    double gap = Math.Sqrt((x.X - y.X) * (x.X - y.X) + (x.Y - y.Y) * (x.Y - y.Y) + (x.Z - y.Z) * (x.Z - y.Z));
                    if (gap > o.PositionTolerance) return "소행성 " + x.Name + " 끝 위치 차이 " + gap.ToString("E2", CultureInfo.InvariantCulture) + "m";
                }
                if (o.PerStep && x.MovedEvents != y.MovedEvents) return "소행성 " + x.Name + " 움직임 알림 수 " + x.MovedEvents + " / " + y.MovedEvents;
                if (!Near(x.Period, y.Period, o.SameStepSize ? 1e-6 : 0.05)) return "소행성 " + x.Name + " 실측 주기 " + Num(x.Period) + " / " + Num(y.Period);
            }
            return null;
        }
    }

    /// <summary>웨이브 흐름 시나리오(S4)의 구성</summary>
    public sealed class WaveFlowOptions
    {
        /// <summary>웨이브 하나의 운석 수 (웨이브는 한 번만 시작한다)</summary>
        public int Count = 24;
        /// <summary>웨이브 운석이 흩어져 생성되는 시간 (초)</summary>
        public float Spread = 10f;
        /// <summary>생성 고도 (m)</summary>
        public float Altitude = 600f;
        public double Seconds = 26.0;
        /// <summary>행성 자전 속도 (도/초)</summary>
        public float SpinDeg = 3f;
        /// <summary>낙하 구역 반경 (m): 구역 한가운데의 보호막 돔(반경 30m)이 자전으로 쓸고 지나가는 띠가 구역의 3분의 2쯤을 덮고 나머지 가장자리는 지표에 닿는다</summary>
        public float ZoneRadius = 60f;
        public bool Dome = true;
        /// <summary>소행성 하나(낮은 궤도 L1)를 둔다</summary>
        public bool Asteroid;
        /// <summary>2초에 그 소행성을 향해 곧장 떨어지는 운석 하나를 대본으로 만든다 (소행성 충돌이 반드시 생긴다)</summary>
        public bool ScriptedAsteroidHit;
        /// <summary>구역 가까이(15m)에 포탑 하나를 둔다 (사거리 120m)</summary>
        public bool Turret;
        /// <summary>첫 웨이브까지 (초)</summary>
        public float FirstWaveDelay = 1f;
        /// <summary>웨이브 간격 (초). 기본은 웨이브가 한 번만 시작하는 큰 값이다. 8~9 정도로 줄이면 두 번째 · 세 번째 웨이브가 이어진다 (웨이브 타이머 누적과 파편 낙하가 비교에 들어온다)</summary>
        public float WaveInterval = 1000f;
        /// <summary>0 보다 크면 포탑의 발당 피해를 이 값으로 정한다 (소형 체력 25 를 한 발에 죽이려면 25 - 운석이 거의 다 격추돼 파편이 많이 생긴다)</summary>
        public float TurretDamage;
        /// <summary>
        /// 방어 마당 (5차 1단계 검토 보강, 실제 루프 비교용): 자전축 위 지표 점(극)에 포탑 · 레이저 · 미사일 발사대를 두고 약 100m 비스듬히 위에 죽지 않는 대형 운석(낙하 속도 0, 체력 100만)을 걸어 셋이 계속 쏘게 하고,
        /// 극에서 1km 떨어진 곳에 핵 사일로와 300m 위의 중형 운석 구름 셋을 둔다. 대본(At)이 없어도 구동기 가드 하나하나가 기록에 드러난다:
        /// 포탑 발사 수, 레이저 누적 피해, 발사대 발사 수와 미사일 명중 · 시각, 사일로의 경보 → 발사 → 재장전 상태와 남은 재장전 시간, 구름이 증발한 시각.
        /// </summary>
        public bool Yard;
    }

    /// <summary>
    /// 시간 배속 검증 시나리오 모음 (명세 단계 1의 S1~S7). 모두 설정 에셋의 복사본에서 시작하고 필요한 값만 바꾼다. 행성 자전은 시나리오가 필요로 할 때만 둔다.
    /// 운석을 시각에 맞춰 만드는 대본(At)은 하위 스텝 훅으로만 돈다 - 실제 Update 루프(엔진 루프) 비교에는 대본 없는 시나리오를 쓴다.
    /// </summary>
    public static class SimScenarios
    {
        /// <summary>S1: 포탑 3대 곁에 작은 운석이 0.5초마다 하나씩 열 개 떨어진다 (탐지 고도 안 430m 이상에서 생겨 포탑 사거리 300m 안으로 들어온다)</summary>
        public static SimScenario TurretStream()
        {
            return new SimScenario
            {
                Name = "S1 포탑 3대 vs 작은 운석 10개",
                Seconds = 12.0,
                Build = c =>
                {
                    TestWorld w = c.World;
                    w.Planet.RotationSpeedDeg = 0f;
                    Turret a = c.AddTurret(Vector3.up);
                    Turret b = c.AddTurret(w.Offset(Vector3.up, 10f, Vector3.right));
                    Turret d = c.AddTurret(w.Offset(Vector3.up, 10f, Vector3.forward));
                    w.PowerUp(a, b, d);
                    for (int i = 0; i < 10; i++)
                    {
                        int k = i;
                        c.At(0.25 + 0.5 * k, cx => cx.Spawn(MeteorSize.Small, StreamPoint(a, k)));
                    }
                },
            };
        }

        /// <summary>스트림 운석 i 번의 생성 위치: 포탑 위 430m 이상, 수평으로 40~112m 떨어진 곳을 황금각으로 돌려 가며 (결정적)</summary>
        static Vector3 StreamPoint(Turret anchor, int i)
        {
            Transform t = anchor.transform;
            float angle = i * 2.3999631f;
            float radius = 40f + 12f * (i % 7);
            Vector3 around = t.right * Mathf.Cos(angle) + t.forward * Mathf.Sin(angle);
            return t.position + t.up * (430f + 3f * i) + around * radius;
        }

        /// <summary>
        /// S1d: 포탑 3대 곁 100m 위에 체력 100만의 대형 운석이 떠 있다 (죽지 않는 표적). 포탑은 전력 100%로 계속 쏘므로 발사 수 = 초당 12발 x 시간 x 3 - 거친 스텝 하나로 돌리면 틱당 한 발로 줄어드는 것이 보인다.
        /// </summary>
        public static SimScenario TurretDummy()
        {
            return new SimScenario
            {
                Name = "S1d 포탑 3대 vs 죽지 않는 표적",
                Seconds = 10.0,
                Tweak = c =>
                {
                    c.meteors[2].health = 1e6f;
                    c.meteors[2].fallSpeed = 0f;
                },
                Build = c => BuildTurretDummy(c, true),
            };
        }

        /// <summary>
        /// S1e: S1d 와 같은 포탑 3대인데 죽지 않는 표적을 A 포탑 바로 위가 아니라 비스듬히 위(고도각 45도)에 걸어 세 포탑이 모두 안정적으로 조준한다 (S1d 는 바로 위라 3대 중 2대만 쏜 것으로 보인다: 발사 253 = 2 x 12 x 10.67 - 조준 지연).
        /// 그리고 S1d 와 같은 장면인데 포탑의 발사 속도를 초당 600발로 올려, 조준이 맞은 뒤에는 <b>스텝마다</b> 한 발씩 쏜다 (틱당 최대 한 발이라 3대가 스텝마다 3발).
        /// 그러면 하위 스텝을 여러 개 도는 렌더 프레임은 항상 마지막 스텝에 발사가 있으므로, 연출 억제가 '마지막 스텝의 연출'을 지켰는지(섬광이 프레임마다 포탑 수만큼 있는가)를 하나하나 셀 수 있다.
        /// 발사 수가 많아 1배로 돌리면 섬광 객체가 수천 개 쌓이니 짧게(4초) 잡고 높은 배율에서만 쓴다.
        /// </summary>
        public static SimScenario TurretEveryTick()
        {
            return new SimScenario
            {
                Name = "S1e 포탑 3대 vs 죽지 않는 표적 (스텝마다 발사)",
                Seconds = 4.0,
                Tweak = c =>
                {
                    c.meteors[2].health = 1e6f;
                    c.meteors[2].fallSpeed = 0f;
                    c.turret.fireRate = 600f;
                },
                Build = c => BuildTurretDummy(c, false),
            };
        }

        /// <param name="overhead">true 면 표적이 A 포탑 바로 위 100m (S1d), false 면 위로 70m + 옆으로 70m (S1e)</param>
        static void BuildTurretDummy(SimContext c, bool overhead)
        {
            TestWorld w = c.World;
            w.Planet.RotationSpeedDeg = 0f;
            Turret a = c.AddTurret(Vector3.up);
            Turret b = c.AddTurret(w.Offset(Vector3.up, 10f, Vector3.right));
            Turret d = c.AddTurret(w.Offset(Vector3.up, 10f, Vector3.forward));
            w.PowerUp(a, b, d);
            Vector3 target = overhead
                ? a.transform.position + a.transform.up * 100f
                : a.transform.position + a.transform.up * 70f + a.transform.right * 70f;
            c.Spawn(MeteorSize.Large, target);
        }

        /// <summary>
        /// S2: 미사일 발사대 + 전력 공급 레이더 2대(Phase4MissilePlayTests 의 구성) 위로 고도 1250~1450m 에서 소 · 중 · 대 운석이 떨어진다.
        /// 필요한 명중은 소 1 + 중 2 + 대 4 = 7발이고 (미사일 한 발 피해 100), 발사는 3초 간격이다.
        /// </summary>
        public static SimScenario MissileDefense()
        {
            return new SimScenario
            {
                Name = "S2 미사일 발사대 + 레이더 vs 낙하 운석 3개",
                Seconds = 45.0,
                Build = c =>
                {
                    TestWorld w = c.World;
                    w.Planet.RotationSpeedDeg = 0f;
                    MissileLauncher launcher = c.AddLauncher(Vector3.up);
                    Radar first = w.SpawnRadar(w.Offset(Vector3.up, 20f, Vector3.forward));
                    Radar second = w.SpawnRadar(w.Offset(Vector3.up, 20f, Vector3.back));
                    w.PowerUp(launcher, first, second);
                    Vector3 muzzle = launcher.MuzzleWorldPosition;
                    c.Spawn(MeteorSize.Small, muzzle + Vector3.up * 1450f);
                    c.Spawn(MeteorSize.Medium, muzzle + Vector3.up * 1350f + Vector3.right * 250f);
                    c.Spawn(MeteorSize.Large, muzzle + Vector3.up * 1250f + Vector3.back * 300f);
                },
            };
        }

        /// <summary>
        /// S3: 레이저 한 대 곁에 크기가 다른 운석 네 개가 떠 있다 (낙하 속도 0, 가까운 순서 소 · 소 · 중 · 대). 소형 25 · 중형 120 · 대형 400 체력을 초당 40 으로 녹이므로
        /// 1/60초 틱에서는 38 · 38 · 약 180 · 약 600 틱에 차례로 죽는다 (약 14.27초).
        /// </summary>
        public static SimScenario LaserMixed()
        {
            return new SimScenario
            {
                Name = "S3 레이저 vs 크기가 다른 운석 4개",
                Seconds = 17.0,
                Tweak = c =>
                {
                    for (int i = 0; i < c.meteors.Length; i++) c.meteors[i].fallSpeed = 0f;
                },
                Build = c =>
                {
                    TestWorld w = c.World;
                    w.Planet.RotationSpeedDeg = 0f;
                    Laser laser = c.AddLaser(Vector3.up);
                    w.PowerUp(laser);
                    Transform t = laser.transform;
                    c.Spawn(MeteorSize.Small, t.position + t.up * 100f + t.right * 30f);
                    c.Spawn(MeteorSize.Small, t.position + t.up * 150f - t.right * 40f);
                    c.Spawn(MeteorSize.Medium, t.position + t.up * 200f + t.forward * 60f);
                    c.Spawn(MeteorSize.Large, t.position + t.up * 260f - t.forward * 80f);
                },
            };
        }

        /// <summary>
        /// S4: 웨이브 하나의 운석이 자전하는 행성 위 낙하 구역으로 떨어진다 (실제 DropZone 흐름: 웨이브 -> 흩어진 생성 -> 자전 보정된 낙하 -> 충돌 지점). 구역 한가운데에 보호막 돔이 있어
        /// 구역 운석의 절반쯤은 돔에 흡수되고 나머지는 지표에 닿는다. 소행성 옵션을 켜면 소행성 하나가 있고, 대본 옵션이면 그 소행성에 곧장 부딪히는 운석 하나가 더해진다.
        /// </summary>
        public static SimScenario WaveFlow(WaveFlowOptions o)
        {
            return new SimScenario
            {
                Name = "S4 웨이브 흐름" + (o.Dome ? " + 돔" : "") + (o.Asteroid || o.ScriptedAsteroidHit ? " + 소행성" : "") + (o.Turret ? " + 포탑" : "")
                    + (o.WaveInterval < 1000f ? " + 연속 웨이브(간격 " + o.WaveInterval.ToString("0.#", CultureInfo.InvariantCulture) + "초)" : "") + (o.Yard ? " + 방어 마당" : ""),
                Seconds = o.Seconds,
                WithWaves = true,
                WithAsteroids = o.Asteroid || o.ScriptedAsteroidHit,
                Tweak = c =>
                {
                    c.planet.rotationSpeedDeg = o.SpinDeg;
                    c.wave.firstEventDelayMin = c.wave.firstEventDelayMax = o.FirstWaveDelay;
                    c.wave.eventIntervalMin = c.wave.eventIntervalMax = o.WaveInterval;
                    c.wave.spawnSpreadSeconds = o.Spread;
                    c.wave.eventMeteorMin = c.wave.eventMeteorMax = o.Count;
                    c.wave.eventMeteorGrowth = 0;
                    c.wave.eventMeteorCap = o.Count;
                    c.wave.spawnAltitude = o.Altitude;
                    c.dropZone.startRadius = o.ZoneRadius;
                    c.meteors[1].spawnWeight = 0f;   // 소형만, 돔 체력도 넉넉히: 돔이 중간에 꺼지거나 파괴되지 않고 끝까지 흡수한다
                    c.meteors[2].spawnWeight = 0f;
                    c.shield.radius = 30f; // Preserve the original mixed dome-hit/miss geometry across every multiplier.
                    c.shield.maxHp = 1000f;
                    c.turret.range = 120f;
                    if (o.TurretDamage > 0f) c.turret.damage = o.TurretDamage;
                    if (o.Yard)
                    {
                        // 웨이브는 소형만 만든다 (위에서 중 · 대 가중치 0). 마당의 대형은 죽지 않는 표적, 중형은 핵 구름이라 둘 다 낙하 속도 0 으로 걸어 둔다
                        c.meteors[1].fallSpeed = 0f;
                        c.meteors[2].fallSpeed = 0f;
                        c.meteors[2].health = 1e6f;
                        c.economy.startingResources = 1000;   // 핵탄두 200
                        c.nuke.warheadCost = 200; // 배율별 동일한 입력/결제 파이프라인을 비교하는 고정 탄두 fixture
                    }
                    if (o.Asteroid || o.ScriptedAsteroidHit) c.asteroid.asteroids = new[] { new AsteroidSlotConfig { orbit = 0, phaseDeg = 0f } };
                },
                Build = c =>
                {
                    TestWorld w = c.World;
                    Vector3 center = DropZoneTestUtil.ZoneCenterFor(w.Planet, 0);
                    c.Gm.DropZone.SetCenterLocal(center);
                    var consumers = new List<Building>();
                    if (o.Dome) consumers.Add(c.AddShield(center));
                    if (o.Turret) consumers.Add(c.AddTurret(w.Offset(center, 15f, Vector3.right)));
                    if (consumers.Count > 0) w.PowerUp(consumers.ToArray());
                    if (o.ScriptedAsteroidHit)
                    {
                        c.At(2.0, cx =>
                        {
                            Asteroid target = cx.World.AsteroidNamed("L1");
                            MeteorConfig small = cx.Gm.Config.GetMeteor(MeteorSize.Small);
                            const double lead = 9.0;
                            Vector3 spawn = AsteroidCourse.PassingSpawn(cx.World.Planet.Center, target, small.fallSpeed, cx.Gm.PlayTime + lead, lead, 0.0, 0.0);
                            cx.Spawn(MeteorSize.Small, spawn);
                        });
                    }
                    if (o.Yard) BuildYard(c);
                },
            };
        }

        /// <summary>
        /// 방어 마당 (<see cref="WaveFlowOptions.Yard"/>): 극에 포탑 · 레이저(12m 옆) · 미사일 발사대(12m 옆)와 비스듬히 위(위로 70m + 옆으로 70m, 약 100m)에 걸린 죽지 않는 대형 운석 하나, 극에서 1km 떨어진 곳에 핵 사일로와 300m 위의 중형 운석 구름 셋.
        /// 극은 행성이 돌아도 제자리라서 월드에 걸어 둔 운석과 시설이 어긋나지 않는다 (1km 밖의 사일로는 자전으로 초속 14m 움직이지만 구름은 300m 위 3km 사거리 안이라 상관없다).
        /// 레이더는 두지 않는다: 표적이 모두 기본 탐지 고도(500m) 안이라 전력만 있으면 쏜다. 전력은 시설 넷에 추출기 하나(생산 90, 소비 12 + 18 + 14 + 30 = 74)로 효율 100%.
        /// 두 곳은 1km 이상 떨어져 있어 포탑(사거리 120m) · 레이저(600m)는 구름을 보지 못하고, 발사대(1500m)는 구름이 보여도 가장 가까운 대형 운석(100m)을 고른다.
        /// 사일로는 3초 경보 뒤 발사해 약 1초 만에 구름을 증발시키고 180초 재장전에 들어간다 (대형 운석은 증발 대상이 아니라 마당 쪽에는 영향이 없다).
        /// </summary>
        static void BuildYard(SimContext c)
        {
            TestWorld w = c.World;
            Vector3 pole = w.Planet.Axis;
            Turret turret = c.AddTurret(pole);
            Laser laser = c.AddLaser(w.Offset(pole, 12f, Vector3.right));
            MissileLauncher launcher = c.AddLauncher(w.Offset(pole, 12f, Vector3.forward));
            NukeSilo silo = c.AddSilo(w.Offset(pole, 1000f, Vector3.right));
            w.PowerUp(turret, laser, launcher, silo);
            silo.EnsureRound();

            // 죽지 않는 표적은 시설 바로 위가 아니라 비스듬히 위(고도각 45도, 약 100m)에 건다: 포탑이 바로 위의 표적은 조준이 어긋나 쏘지 않는 경우가 있다 (S1d 에서 3대 중 2대만 쏜 것으로 보인다)
            c.Spawn(MeteorSize.Large, turret.transform.position + turret.transform.up * 70f + turret.transform.right * 70f);
            OrderClusterStrike(c, silo, MeteorSize.Medium);
        }

        /// <summary>
        /// S5: 체력이 가득 찬 보호막(400)을 1초에 떨어뜨린 대형 운석(체력 400, 돔 곁 수평 20m)이 한 방에 꺼뜨린다 (흡수하고 체력 0 -> 오프라인, 재가동 카운트다운 600초, 전력 100%).
        /// 꺼져 있는 10초에 같은 곳으로 소형 운석이 떨어지면 막지 못하고(지표 충돌), 재가동(게임 시각으로 꺼진 뒤 600초 + 한 스텝)한 뒤 606초에 떨어지는 소형 운석은 다시 켜진 돔이 흡수한다.
        /// </summary>
        public static SimScenario ShieldRestart()
        {
            return new SimScenario
            {
                Name = "S5 보호막 10분 재가동",
                Seconds = 614.0,
                Tweak = c => c.shield.radius = 30f, // Preserve the original 3.5~6s contact-time fixture.
                Build = c =>
                {
                    TestWorld w = c.World;
                    w.Planet.RotationSpeedDeg = 0f;
                    ShieldGenerator shield = c.AddShield(Vector3.up);
                    w.PowerUp(shield);
                    Vector3 side = shield.Center + Vector3.right * 20f;
                    c.At(1.0, cx => cx.Spawn(MeteorSize.Large, side + Vector3.up * 100f));
                    c.At(10.0, cx => cx.Spawn(MeteorSize.Small, side + Vector3.up * 200f));
                    c.At(606.0, cx => cx.Spawn(MeteorSize.Small, side + Vector3.up * 200f));
                },
            };
        }

        /// <summary>
        /// S6: 핵 사일로(전력 100%, 자원 1000)가 300m 위에 떠 있는 작은 운석 3개를 보고 경보 3초 뒤 발사해 모두 증발시키고, 발사 때부터 180초 재장전한 뒤 대기로 돌아온다.
        /// 184초에 같은 구름이 다시 나타나면 두 번째 발사가 이어진다.
        /// </summary>
        public static SimScenario NukeReload()
        {
            return new SimScenario
            {
                Name = "S6 핵 사일로 재장전 180초",
                Seconds = 196.0,
                Tweak = c =>
                {
                    for (int i = 0; i < c.meteors.Length; i++) c.meteors[i].fallSpeed = 0f;
                    c.economy.startingResources = 1000;
                    c.nuke.warheadCost = 200; // 고정1000→800 결제 회귀; 새 기본2170 가격은 별도 검사
                },
                Build = c =>
                {
                    TestWorld w = c.World;
                    w.Planet.RotationSpeedDeg = 0f;
                    NukeSilo silo = c.AddSilo(Vector3.up);
                    w.PowerUp(silo);
                    silo.EnsureRound();
                    SpawnCluster(c, silo);
                    c.At(184.0, cx => SpawnCluster(cx, silo));
                },
            };
        }

        static void SpawnCluster(SimContext c, NukeSilo silo)
        {
            OrderClusterStrike(c, silo, MeteorSize.Small);
        }

        // A manual strike destroys buildings inside 400 m. Keep the measured silo and its
        // generator outside the footprint for both 180-second reload and mixed-yard traces.
        static void OrderClusterStrike(SimContext c, NukeSilo silo, MeteorSize size)
        {
            TestWorld w = c.World;
            Vector3 dir = w.Offset(silo.transform.up, 800f, silo.transform.right);
            Vector3 center = w.SurfacePoint(dir) + dir * 150f;
            for (int i = 0; i < 3; i++) c.Spawn(size, center + silo.transform.forward * ((i - 1) * 20f));
            Assert.IsTrue(silo.TryOrderStrike(w.Planet, w.Planet.transform.InverseTransformDirection(dir), out string reason), reason);
        }

        /// <summary>
        /// S7: 소행성 하나가 100초 주기로 두 바퀴 돈다 (실제 설정의 1200초 주기는 시험이 너무 길어지므로 줄였다 - 위치는 PlayTime 의 해석식이라 주기를 줄이면 오히려 스텝 크기에 더 민감하다).
        /// 위치 표본은 하위 스텝 16개마다 뜬다.
        /// </summary>
        public static SimScenario AsteroidOrbit()
        {
            return new SimScenario
            {
                Name = "S7 소행성 공전 2바퀴 (주기 100초)",
                Seconds = 200.0,
                WithAsteroids = true,
                Tweak = c =>
                {
                    c.planet.rotationSpeedDeg = 0f;
                    c.asteroid.orbits[0].periodSeconds = 100f;
                    c.asteroid.asteroids = new[] { new AsteroidSlotConfig { orbit = 0, phaseDeg = 0f } };
                },
                Build = c => { },
            };
        }
    }
}
