using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 송신기-수신기 연결이 전력망에 미치는 영향 (2차 9단계, 검증 (c)): 연결되면 두 전력망이 하나로 합쳐지고 끊기면 둘로 갈라져 각 망의 생산/소비/충족률이 따로 계산된다 -
    /// 연결 전 두 망 / 연결 후 한 망 / 끊김 뒤 다시 두 망의 수치, 전력망을 다시 푸는 횟수는 연결 상태가 바뀔 때만(카운터), 지평선 가림 · 거리 초과,
    /// 그리고 실제 Update 루프(PlayTime 진행)에서 궤도 이동에 따라 전환이 저절로 일어나고 분리/합류가 같은 프레임에 반영되는지.
    /// </summary>
    public class TransmissionGridPlayTests
    {
        TestWorld world;

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            world?.Dispose();
        }

        // ── 배치: 행성 위 한 직선 위의 두 건물 무리 ─────────────

        sealed class Layout
        {
            public Extractor EA, EB;
            public Turret TA;
            public MissileLauncher MB;
            public Pylon PA, PB;
            public Transmitter T;
            public Receiver R;
        }

        /// <summary>
        /// 행성 위에서 home 에서 오른쪽으로 한 직선: 무리 A [추출기 Lv3 0m, 포탑 12m, 송전탑 24m, 송신기 36m] 와 무리 B [수신기 gapMeters, 송전탑 +12, 미사일 발사대 +24, 추출기 Lv1 +36].
        /// 각 무리는 송전탑 반경(60m) 안이라 송전탑으로 한 망이 되고, 두 무리는 gapMeters 만큼 떨어져 서로 연결되지 않는다. 송신기와 수신기는 아직 짝지어지지 않았다.
        /// </summary>
        Layout PlanetLayout(Vector3 home, float gapMeters)
        {
            // 연결 전 B 망은 부족하고 합류하면 충분한 정확 수치 대조용 시험 공급표.
            world.Config.energy.outputByTier[0] = 10f;
            world.Config.energy.outputByTier[2] = 38f;
            Vector3 At(float s) => world.Offset(home, s, Vector3.right);
            return new Layout
            {
                EA = world.SpawnExtractor(At(0f), 1, 3),
                TA = world.SpawnTurret(At(12f)),
                PA = world.SpawnPylon(At(24f)),
                T = world.SpawnTransmitter(At(36f)),
                R = world.SpawnReceiver(At(gapMeters)),
                PB = world.SpawnPylon(At(gapMeters + 12f)),
                MB = world.SpawnMissileLauncher(At(gapMeters + 24f)),
                EB = world.SpawnExtractor(At(gapMeters + 36f), 1, 1),
            };
        }

        static void AssertGrid(PowerGrid g, float production, float consumption, float satisfaction, int nodes, string label)
        {
            Assert.IsNotNull(g, label);
            Assert.AreEqual(production, g.Production, 1e-4f, label + " 생산");
            Assert.AreEqual(consumption, g.Consumption, 1e-4f, label + " 소비");
            Assert.AreEqual(satisfaction, g.Satisfaction, 1e-5f, label + " 충족률");
            Assert.AreEqual(nodes, g.NodeIds.Count, label + " 시설 수");
        }

        [Test]
        public void TwoGrids_MergeWhileTheRelaysAreConnected_AndSplitAgainWithTheExactNumbers_AndTheGridIsOnlyResolvedWhenTheStateChanges()
        {
            world = TestWorld.Create();
            Layout l = PlanetLayout(TestWorld.Dir(40f, 25f), 336f);
            PowerNetwork power = world.Gm.Power;
            TransmissionSystem sys = world.Gm.Transmission;

            // 연결 전: 송전탑 근접 연결로 이루어진 두 망 (송신기/수신기는 각자 무리의 망에 든다)
            PowerGrid a0 = power.GetGrid(l.EA), b0 = power.GetGrid(l.MB);
            Assert.AreNotSame(a0, b0);
            Assert.AreEqual(2, power.Grids.Count, "연결 전 망 2개");
            Assert.AreSame(a0, power.GetGrid(l.T), "송신기는 A 무리의 송전탑 반경 안이라 A 망");
            Assert.AreSame(b0, power.GetGrid(l.R), "수신기는 B 망");
            AssertGrid(a0, 38f, 12f, 1f, 4, "연결 전 A 망(추출기 Lv3 38 / 포탑 12)");
            AssertGrid(b0, 10f, 14f, 10f / 14f, 4, "연결 전 B 망(추출기 Lv1 10 / 미사일 발사대 14)");
            Assert.AreEqual(0, power.TransmissionRecomputeCount);
            int pylonRecomputes = power.PylonRecomputeCount;

            // 짝지으면 같은 프레임에 평가되어 연결됨 -> 두 망이 하나로
            Assert.AreEqual(PairResult.Paired, sys.ClickPair(l.T, l.R, out _));
            Assert.AreEqual(TransmissionState.Connected, l.T.State);
            Assert.AreEqual(TransmissionState.Connected, l.R.State);
            Assert.IsTrue(power.IsTransmissionLinked(l.T, l.R));
            PowerGrid merged = power.GetGrid(l.EA);
            Assert.AreSame(merged, power.GetGrid(l.MB), "연결되면 두 건물이 같은 망");
            Assert.AreSame(merged, power.GetGrid(l.EB));
            Assert.AreEqual(1, power.Grids.Count, "연결 후 망 1개");
            AssertGrid(merged, 48f, 26f, 1f, 8, "연결 후 합친 망");
            Assert.AreEqual(1, power.TransmissionRecomputeCount, "전력망을 다시 푼 횟수: 연결되면서 1");
            Assert.AreEqual(1f, l.MB.PowerSatisfaction, "미사일 발사대는 합쳐진 망의 충족률 100% (연결 전 71%)");
            float totalAfter = power.TotalProduction;

            // 상태가 그대로면 몇 번을 평가해도 다시 풀지 않는다 (프레임마다 재계산 금지)
            int version = power.Version;
            int evaluations = sys.EvaluationCount;
            for (int i = 0; i < 200; i++) sys.Evaluate();
            Assert.AreEqual(evaluations + 200, sys.EvaluationCount, "평가는 매번 한다 (싸다)");
            Assert.AreEqual(1, power.TransmissionRecomputeCount, "연결 상태가 그대로면 전력망 재계산 횟수는 그대로");
            Assert.AreEqual(version, power.Version, "전력망 버전도 그대로 (탐지 캐시 등을 무효화하지 않는다)");
            Assert.AreEqual(pylonRecomputes, power.PylonRecomputeCount, "송전탑 근접 간선 재계산과는 별개");

            // 끊김: 최대 거리를 100m 로 줄이면 336m 떨어진 쌍은 거리 초과 -> 그 순간 정확히 두 망으로 갈라진다
            world.Config.transmission.maxDistance = 100f;
            sys.Evaluate();
            Assert.AreEqual(TransmissionState.OutOfRange, l.T.State);
            Assert.IsFalse(power.IsTransmissionLinked(l.T, l.R));
            Assert.AreEqual(2, power.Grids.Count, "끊긴 뒤 망 2개");
            PowerGrid a1 = power.GetGrid(l.EA), b1 = power.GetGrid(l.MB);
            Assert.AreNotSame(a1, b1);
            AssertGrid(a1, 38f, 12f, 1f, 4, "끊긴 뒤 A 망 (연결 전과 같은 수치)");
            AssertGrid(b1, 10f, 14f, 10f / 14f, 4, "끊긴 뒤 B 망 (연결 전과 같은 수치)");
            Assert.AreEqual(2, power.TransmissionRecomputeCount, "끊기면서 +1");
            Assert.AreEqual(10f / 14f, l.MB.PowerSatisfaction, 1e-6f, "미사일 발사대의 충족률이 다시 71%");

            // 다시 연결: 최대 거리 9000m
            world.Config.transmission.maxDistance = 9000f;
            sys.Evaluate();
            Assert.AreEqual(TransmissionState.Connected, l.T.State);
            Assert.AreEqual(1, power.Grids.Count);
            AssertGrid(power.GetGrid(l.EA), 48f, 26f, 1f, 8, "다시 연결된 망");
            Assert.AreEqual(3, power.TransmissionRecomputeCount, "다시 연결되면서 +1");

            // 짝을 풀어도 갈라진다 (연결된 쌍이 사라지므로 +1)
            Assert.AreEqual(PairResult.Unpaired, sys.ClickPair(l.R, l.T, out _));
            Assert.AreEqual(2, power.Grids.Count);
            AssertGrid(power.GetGrid(l.EA), 38f, 12f, 1f, 4, "짝을 푼 뒤 A 망");
            Assert.AreEqual(4, power.TransmissionRecomputeCount);

            // 연결이 끊긴 채로 짝지으면(거리 초과) 합쳐지지 않고 재계산도 안 한다
            world.Config.transmission.maxDistance = 100f;
            Assert.AreEqual(PairResult.Paired, sys.ClickPair(l.T, l.R, out _));
            Assert.AreEqual(TransmissionState.OutOfRange, l.T.State);
            Assert.AreEqual(2, power.Grids.Count);
            Assert.AreEqual(4, power.TransmissionRecomputeCount, "끊긴 채 짝지으면 연결된 쌍의 집합이 그대로라 다시 풀지 않는다");
            Metric.Log($"송수신기 망 합류/분리(행성 위 336m): 연결 전 A 망 [생산 38 / 소비 12 / 충족률 1, 시설 4개] · B 망 [생산 10 / 소비 14 / 충족률 {10f / 14f}, 시설 4개] (망 2개) -> 짝지어 연결되면 한 망 [생산 {merged.Production} / 소비 {merged.Consumption} / 충족률 {merged.Satisfaction}, 시설 {merged.NodeIds.Count}개] (전체 생산 {totalAfter}) -> 거리 초과로 끊기는 순간 다시 두 망 (A [38/12/1], B [10/14/{b1.Satisfaction}]) -> 재연결 한 망 -> 짝 해제 두 망, 전력망 재계산 횟수 1(연결) / 2(끊김) / 3(재연결) / 4(해제), 같은 상태로 평가 200번 더해도 4 그대로(평가 횟수 +200, 전력망 버전 불변)");
        }

        [Test]
        public void ThePlanetsHorizon_BlocksTwoRelaysOnItsSurface_AtTheDistanceTheAntennaHeightGives()
        {
            world = TestWorld.Create();
            double planetR = world.Planet.Radius;
            double h = world.Config.transmission.antennaHeight;
            // 두 안테나(높이 h)를 잇는 선분이 지표에 접하는 지표 호 길이 = R x 2 x acos(R / (R + h))
            double horizonArc = planetR * 2.0 * Math.Acos(planetR / (planetR + h));
            Assert.That(horizonArc, Is.InRange(530.0, 545.0), "안테나 6m 두 개: 약 536m");

            Vector3 home = TestWorld.Dir(200f, 15f);
            Transmitter t = world.SpawnTransmitter(home);
            var states = new List<string>();
            foreach (double arc in new[] { 100.0, 300.0, horizonArc - 6.0, horizonArc + 6.0, 800.0, 2000.0 })
            {
                Receiver r = world.SpawnReceiver(world.Offset(home, (float)arc, Vector3.right));
                Assert.AreEqual(PairResult.Paired, world.Gm.Transmission.ClickPair(t, r, out _));
                bool visible = arc < horizonArc;
                Assert.AreEqual(visible ? TransmissionState.Connected : TransmissionState.Blocked, t.State, $"지표 호 {arc:F0}m");
                Assert.AreEqual(t.State, r.State);
                // 독립 계산과도 같다
                V3d a = V3d.From(t.AntennaPosition), b = V3d.From(r.AntennaPosition);
                TruthState truth = RelayTruth.Judge(a, b, world.Config.transmission.maxDistance, planetR, out double margin);
                Assert.AreEqual(visible ? TruthState.Connected : TruthState.Blocked, truth, $"독립 계산 {arc:F0}m (여유 {margin:F2}m)");
                states.Add($"{arc:F0}m {TransmissionMath.Label(t.State)}(안테나 직선거리 {t.PartnerDistance:F1}m)");
                world.Gm.Transmission.Unpair(t);
                r.Dismantle();
            }
            // 거리가 최대치(9000)보다 훨씬 짧아도 지평선 너머면 끊긴다: 가림은 거리와 무관하게 행성 곡률이 정한다
            Metric.Log($"행성 지평선 가림(안테나 높이 {h}m x2, 지표 호 한계 {horizonArc:F1}m): " + string.Join(" / ", states) + " - 거리 9000m 이내여도 지평선 너머면 '끊김: 행성에 가림'");
        }

        [Test]
        public void TheRangeBoundary_WithRealBuildings_FollowsTheConfiguredMaximumToTheMeter()
        {
            world = TestWorld.Create();
            Vector3 home = TestWorld.Dir(100f, 30f);
            Transmitter t = world.SpawnTransmitter(home);
            Receiver r = world.SpawnReceiver(world.Offset(home, 300f, Vector3.right));
            world.Gm.Transmission.ClickPair(t, r, out _);
            double d = (r.AntennaPositionD - t.AntennaPositionD).Length;   // 지금 안테나 직선거리 (약 300m)
            Assert.That(d, Is.InRange(299.0, 301.0));

            var lines = new List<string>();
            foreach (double offset in new[] { 1.0, 0.01, -0.01, -1.0 })
            {
                world.Config.transmission.maxDistance = (float)(d + offset);
                world.Gm.Transmission.Evaluate();
                bool expectConnected = offset > 0.0;
                Assert.AreEqual(expectConnected ? TransmissionState.Connected : TransmissionState.OutOfRange, t.State, $"최대 거리 = 안테나 거리 {offset:+0.##;-0.##}m");
                lines.Add($"{offset:+0.##;-0.##}m {TransmissionMath.Label(t.State)}");
            }
            // 정확히 같은 값: float 최대 거리를 안테나 거리(double)에 맞추면 경계 포함이라 연결 (float 반올림으로 d 보다 작아질 수 있어 한 칸 위로)
            world.Config.transmission.maxDistance = Mathf.Ceil((float)d);
            world.Gm.Transmission.Evaluate();
            Assert.AreEqual(TransmissionState.Connected, t.State);
            Metric.Log($"송수신기 거리 경계(실제 건물, 안테나 직선거리 {d:F3}m): 최대 거리 = 거리 " + string.Join(" / ", lines));
        }

        // ── 실제 Update 루프 ────────────────────────────────────

        [UnityTest]
        public IEnumerator RealUpdateLoop_AnOrbitingAsteroidConnectsAndDisconnectsTheRelays_AndTheGridsMergeAndSplitInTheSameFrame()
        {
            world = TestWorld.Create(c =>
            {
                // 소행성 쪽 11/14 부분 충족률과 합류 후 100%를 비교한다.
                c.energy.outputByTier[0] = 10f;
                c.energy.outputByTier[1] = 22f;
                c.energy.outputByTier[2] = 38f;
            }, asteroids: true);
            Time.captureDeltaTime = 0.25f;
            yield return null;

            Asteroid l1 = world.AsteroidNamed("L1");
            PlanetConfig pc = world.Config.planet;
            V3d axis = RelayTruth.PlanetAxis(pc);
            double rate = pc.rotationSpeedDeg;
            double height = world.Config.transmission.antennaHeight;
            double maxDistance = world.Config.transmission.maxDistance;
            Vector3 transmitterDir = TestWorld.Dir(35f, 30f);
            Vector3 receiverUp = Vector3.up;

            // 독립 계산으로 첫 전환 시각을 찾는다 (0.05초 간격으로 훑고 이분법으로 다듬는다). 행성 자전각은 PlayTime x 속도로 맞춘다.
            Func<double, (TruthState state, double margin)> truthAt = t =>
            {
                V3d a = RelayTruth.PlanetAntenna(transmitterDir, rate * t, axis, pc.radius, height);
                V3d b = RelayTruth.AsteroidAntenna(l1, t, receiverUp, height);
                TruthState s = RelayTruth.Judge(a, b, maxDistance, pc.radius, out double m);
                return (s, m);
            };
            // PlayTime 100초 이후의 첫 전환을 찾는다: 전환 앞 40초(합친 쪽 또는 갈라진 쪽)와 뒤 40초를 모두 실제 루프로 돌려 양쪽 프레임이 충분히 있게 한다
            const double scanStart = 100.0;
            double flip = -1.0;
            TruthState previous = truthAt(scanStart).state;
            for (double t = scanStart + 0.05; t < 2400.0; t += 0.05)
            {
                TruthState s = truthAt(t).state;
                if ((s == TruthState.Connected) != (previous == TruthState.Connected))
                {
                    double lo = t - 0.05, hi = t;
                    for (int k = 0; k < 40; k++)
                    {
                        double mid = 0.5 * (lo + hi);
                        if ((truthAt(mid).state == TruthState.Connected) == (previous == TruthState.Connected)) lo = mid; else hi = mid;
                    }
                    flip = hi;
                    break;
                }
                previous = s;
            }
            Assert.Greater(flip, 0.0, "한 궤도 안에 연결/끊김 전환이 있어야 한다");

            // 전환 40초 전에서 시작한다: PlayTime 과 행성 자전각을 맞추고 건물을 짓는다
            double start = Math.Max(0.0, flip - 40.0);
            world.SetSky(start);   // PlayTime 을 정하고 소행성을 그 시각 위치로 옮긴다 (짝지을 때의 평가가 시작 시각의 위치로 이뤄지게)
            world.Planet.Rotate((float)(rate * start - world.Planet.SpinDegrees));

            // 건물 배치: 송신기는 transmitterDir 그대로(PlanetAntenna 의 정의와 같은 로컬 방향), 무리 A 의 나머지는 그 둘레 12/24/36m 에 (송전탑 반경 60m 안).
            // 수신기는 소행성 로컬 receiverUp 그대로, 무리 B 의 나머지는 소행성 지표를 따라 12/24/36m 에. 전력망 합류는 송전탑 근접 연결로 각 무리를 한 망으로 만든 위에 송수신기 연결이 더해진다.
            Vector3 Up(float arcMeters) => Quaternion.AngleAxis(arcMeters / l1.Radius * Mathf.Rad2Deg, Vector3.right) * receiverUp;
            Transmitter tx = (Transmitter)world.SpawnBuildingLocal(world.Planet, BuildingKind.Transmitter, transmitterDir);
            Extractor ea = (Extractor)world.SpawnExtractor(world.Planet, world.Planet.transform.TransformDirection(world.Offset(transmitterDir, -36f, Vector3.right)), 1, 3);
            world.SpawnBuildingLocal(world.Planet, BuildingKind.Turret, world.Offset(transmitterDir, -24f, Vector3.right));
            world.SpawnBuildingLocal(world.Planet, BuildingKind.Pylon, world.Offset(transmitterDir, -12f, Vector3.right));
            Receiver rx = (Receiver)world.SpawnBuildingLocal(l1, BuildingKind.Receiver, receiverUp);
            world.SpawnBuildingLocal(l1, BuildingKind.Pylon, Up(12f));
            MissileLauncher mb = (MissileLauncher)world.SpawnBuildingLocal(l1, BuildingKind.MissileLauncher, Up(24f));
            world.SpawnExtractor(l1, l1.transform.TransformDirection(Up(36f)), 1, 2);
            Assert.AreEqual(PairResult.Paired, world.Gm.Transmission.ClickPair(tx, rx, out _));

            var probeObject = new GameObject("GridProbe");
            world.Track(probeObject);
            GridProbe probe = probeObject.AddComponent<GridProbe>();
            probe.Gm = world.Gm;
            probe.InA = ea;
            probe.InB = mb;
            probe.Relay = tx;
            int recomputeAtStart = world.Gm.Power.TransmissionRecomputeCount;

            double end = flip + 40.0;
            int guard = 0;
            yield return null;
            while (world.Gm.PlayTime < end && guard++ < 1000) yield return null;
            Time.captureDeltaTime = 0f;

            // 프레임마다: 상태 = 독립 계산(모호한 표본 제외), 합쳐진 망 <-> 연결됨, 수치는 정확히
            int frames = 0, connectedFrames = 0, splitFrames = 0, ambiguous = 0, mismatches = 0, lagged = 0, flips = 0;
            int expectedFlips = 0;
            bool? lastTruthConnected = null, lastGameConnected = null;
            float worstSplit = 0f;
            foreach (GridProbe.Frame f in probe.Frames)
            {
                if (f.PlayTime < start + 1.0) continue;   // 설정 직후 프레임(첫 프레임 dt 가 다를 수 있다)은 건너뛴다
                frames++;
                V3d a = RelayTruth.PlanetAntenna(transmitterDir, f.Spin, axis, pc.radius, height);
                V3d b = RelayTruth.AsteroidAntenna(l1, f.PlayTime, receiverUp, height);
                TruthState truth = RelayTruth.Judge(a, b, maxDistance, pc.radius, out double margin);
                bool gameConnected = f.State == TransmissionState.Connected;
                if (lastGameConnected.HasValue && lastGameConnected.Value != gameConnected) flips++;
                lastGameConnected = gameConnected;
                // 분리/합류는 같은 프레임에 반영돼야 한다 (한 프레임 늦으면 합쳐진 망 여부가 상태와 어긋난다)
                if (f.Merged != gameConnected) lagged++;
                if (f.Merged) { connectedFrames++; Assert.AreEqual(1, f.GridCount); } else { splitFrames++; Assert.AreEqual(2, f.GridCount); }
                if (margin < RelayTruth.AmbiguousMargin) { ambiguous++; continue; }
                bool truthConnected = truth == TruthState.Connected;
                if (lastTruthConnected.HasValue && lastTruthConnected.Value != truthConnected) expectedFlips++;
                lastTruthConnected = truthConnected;
                if (truthConnected != gameConnected) mismatches++;
                if (gameConnected)
                {
                    Assert.AreEqual(49f, f.ProdA, 1e-4f, "연결된 프레임 합친 망 생산 (추출기 Lv3 38 + 소행성 추출기 Lv2 11)");
                    Assert.AreEqual(26f, f.ConsA, 1e-4f, "합친 망 소비 (포탑 12 + 미사일 발사대 14)");
                    Assert.AreEqual(1f, f.SatA, 1e-5f);
                    Assert.AreEqual(8, f.NodesA);
                }
                else
                {
                    Assert.AreEqual(38f, f.ProdA, 1e-4f, "끊긴 프레임 A 망 생산");
                    Assert.AreEqual(12f, f.ConsA, 1e-4f);
                    Assert.AreEqual(1f, f.SatA, 1e-5f);
                    Assert.AreEqual(11f, f.ProdB, 1e-4f, "끊긴 프레임 B 망 생산 (소행성 추출기 Lv2 22 x 0.5)");
                    Assert.AreEqual(14f, f.ConsB, 1e-4f);
                    Assert.AreEqual(11f / 14f, f.SatB, 1e-5f);
                    worstSplit = Math.Max(worstSplit, Math.Abs(f.SatB - 11f / 14f));
                    Assert.AreEqual(4, f.NodesA);
                    Assert.AreEqual(4, f.NodesB);
                }
            }
            int recomputes = world.Gm.Power.TransmissionRecomputeCount - recomputeAtStart;
            Assert.Greater(frames, 100, "프레임 수");
            Assert.AreEqual(0, mismatches, "독립 계산과 다른 프레임");
            Assert.AreEqual(0, lagged, "합쳐진 망과 연결 상태가 어긋난 프레임 (분리/합류가 한 프레임 늦음)");
            Assert.GreaterOrEqual(flips, 1, "전환이 실제 Update 루프에서 저절로 일어났다");
            Assert.AreEqual(expectedFlips, flips, "독립 계산의 전환 횟수와 같다");
            Assert.AreEqual(flips, recomputes, "전력망 재계산 횟수 = 연결 상태가 바뀐 횟수 (프레임 수가 아니다)");
            Assert.Greater(connectedFrames, 0);
            Assert.Greater(splitFrames, 0);
            Assert.Less(recomputes, 5);
            Metric.Log($"실제 Update 루프(프레임 0.25초 고정, 행성 송신기 - 소행성 L1 수신기, PlayTime {start:F1} ~ {world.Gm.PlayTime:F1}초): 독립 계산의 첫 전환 {flip:F2}초, 프레임 {frames}개 중 합친 망 {connectedFrames} / 갈라진 망 {splitFrames} (경계 {RelayTruth.AmbiguousMargin}m 이내라 건너뜀 {ambiguous}), 전환 {flips}회(독립 계산 {expectedFlips}회), 독립 계산과 다른 프레임 {mismatches}, 합류/분리가 한 프레임 늦은 프레임 {lagged}, 전력망 재계산 {recomputes}회 (평가 {world.Gm.Transmission.EvaluationCount}회와 무관), 합친 망 [생산 49 / 소비 26 / 충족률 1, 시설 8개] 대 갈라진 망 A [38 / 12 / 1, 4개] · B [11 / 14 / {11f / 14f}, 4개]");
        }
    }

    /// <summary>프레임 끝(LateUpdate 순서 1000)의 연결 상태 · 두 무리의 전력망 수치를 프레임마다 기록한다</summary>
    [DefaultExecutionOrder(1000)]
    public sealed class GridProbe : MonoBehaviour
    {
        public struct Frame
        {
            public int Number;
            public double PlayTime, Spin;
            public TransmissionState State;
            public bool Merged;
            public int GridCount;
            public float ProdA, ConsA, SatA, ProdB, ConsB, SatB;
            public int NodesA, NodesB;
            public int RecomputeCount;
        }

        public GameManager Gm;
        public Building InA, InB;
        public RelayNode Relay;
        public readonly List<Frame> Frames = new List<Frame>();

        void LateUpdate()
        {
            if (Gm == null || InA == null || InB == null) return;
            PowerGrid a = Gm.Power.GetGrid(InA), b = Gm.Power.GetGrid(InB);
            Frames.Add(new Frame
            {
                Number = Time.frameCount,
                PlayTime = Gm.PlayTime,
                Spin = Gm.Planet.SpinDegrees,
                State = Relay.State,
                Merged = ReferenceEquals(a, b),
                GridCount = Gm.Power.Grids.Count,
                ProdA = a.Production, ConsA = a.Consumption, SatA = a.Satisfaction, NodesA = a.NodeIds.Count,
                ProdB = b.Production, ConsB = b.Consumption, SatB = b.Satisfaction, NodesB = b.NodeIds.Count,
                RecomputeCount = Gm.Power.TransmissionRecomputeCount,
            });
        }
    }
}
