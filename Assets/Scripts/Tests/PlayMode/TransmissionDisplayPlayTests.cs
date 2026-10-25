using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 송신기-수신기 연결선 표시 (2차 9단계): 연결된 쌍 사이에 가는 발광 선(전선 · 송전탑 연결선과 다른 재질) · 끊긴 쌍과 짝 없는 송수신기에는 선 없음 · 선은 풀링 ·
    /// 연결된 쌍의 집합이 바뀔 때만 다시 배정하고 끝점은 두 안테나의 지금 위치로 매 프레임(LateUpdate) 다시 쓴다 - 행성이 자전하고 소행성이 공전하므로.
    /// </summary>
    public class TransmissionDisplayPlayTests
    {
        TestWorld world;

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            world?.Dispose();
        }

        [Test]
        public void AConnectedPairIsDrawnBetweenTheAntennas_AnUnconnectedOrUnpairedOneHasNoLine_AndTheLinesArePooled()
        {
            world = TestWorld.Create(asteroids: true);
            TransmissionLinkView view = world.Gm.TransmissionLinks;
            Assert.AreEqual(0, view.ActiveCount, "처음에는 선이 없다");
            Assert.AreEqual(0, view.PoolSize);

            Vector3 home = TestWorld.Dir(60f, 20f);
            Transmitter t1 = world.SpawnTransmitter(home);
            Receiver r1 = world.SpawnReceiver(world.Offset(home, 200f, Vector3.right));
            Transmitter t2 = world.SpawnTransmitter(world.Offset(home, 300f, Vector3.right));
            Receiver r2 = world.SpawnReceiver(world.Offset(home, 450f, Vector3.right));
            Receiver lonely = world.SpawnReceiver(world.Offset(home, 100f, Vector3.right));

            Assert.AreEqual(0, view.ActiveCount, "짝이 없으면 선이 없다");
            world.Gm.Transmission.Pair(t1, r1);
            Assert.AreEqual(1, view.ActiveCount, "연결된 쌍 하나 = 선 하나");
            Assert.AreEqual(1, view.PoolSize);
            LineRenderer line = view.LineAt(0);
            Assert.IsTrue(line.gameObject.activeSelf);
            Assert.IsTrue(line.useWorldSpace, "월드 좌표 선 (양 끝 건물이 서로 다른 천체일 수 있다)");
            Assert.AreEqual(2, line.positionCount);
            Assert.AreEqual(world.Config.transmission.linkWidth, line.widthMultiplier, 1e-6f, "굵기는 설정 값");
            Assert.AreSame(world.Catalog.transmissionLinkMaterial, line.sharedMaterial, "연결선 재질");
            Assert.AreNotSame(world.Catalog.wireMaterial, line.sharedMaterial, "전선과 재질이 다르다");
            Assert.AreNotSame(world.Catalog.pylonLinkMaterial, line.sharedMaterial, "송전탑 연결선과 재질이 다르다");
            Assert.Less(Vector3.Distance(line.GetPosition(0), t1.AntennaPosition), 1e-3f, "한 끝 = 송신기 안테나 지점");
            Assert.Less(Vector3.Distance(line.GetPosition(1), r1.AntennaPosition), 1e-3f, "다른 끝 = 수신기 안테나 지점");
            Assert.AreEqual(world.Config.transmission.antennaHeight, Vector3.Distance(t1.AntennaPosition, t1.transform.position), 1e-4f, "안테나 지점 = 건물 위치 + 위쪽 x 안테나 높이");

            // 끊긴 쌍(지평선 너머 450m 이상)은 선이 없다
            world.Gm.Transmission.Pair(t2, r2);
            Assert.AreEqual(TransmissionState.Connected, t2.State, "150m: 같은 행성 위 연결");
            Assert.AreEqual(2, view.ActiveCount);
            Assert.AreEqual(2, view.PoolSize);
            world.Config.transmission.maxDistance = 100f;
            world.Gm.Transmission.Evaluate();
            Assert.AreEqual(0, view.ActiveCount, "거리 초과로 끊기면 선이 없다");
            Assert.IsFalse(view.LineAt(0).gameObject.activeSelf, "선 객체는 풀에 남고 꺼진다");
            Assert.AreEqual(2, view.PoolSize, "풀 크기는 그대로");
            world.Config.transmission.maxDistance = 9000f;
            world.Gm.Transmission.Evaluate();
            Assert.AreEqual(2, view.ActiveCount, "다시 연결되면 풀의 선을 다시 쓴다");
            Assert.AreEqual(2, view.PoolSize, "선 객체를 새로 만들지 않았다");

            // 짝 없는 수신기에는 선이 없고, 파괴하면 그 쌍의 선이 사라진다
            Assert.AreEqual(TransmissionState.NoPartner, lonely.State);
            t2.Break();
            Assert.AreEqual(1, view.ActiveCount);
            Assert.AreEqual(2, view.PoolSize);
            Metric.Log($"송수신기 연결선: 연결된 쌍 하나당 선 하나(풀 {view.PoolSize}개 재사용), 끊김 · 짝 없음 · 파괴 시 선 없음, 굵기 {line.widthMultiplier}m (전선 {world.Config.fx.wireWidth}m), 끝점은 두 안테나 지점과 {Mathf.Max(Vector3.Distance(line.GetPosition(0), t1.AntennaPosition), Vector3.Distance(line.GetPosition(1), r1.AntennaPosition)):E2}m 이내");
        }

        [Test]
        public void TheLinesAreRebuiltOnlyWhenTheConnectedSetChanges_ButTheEndpointsAreRewrittenEveryFrame()
        {
            world = TestWorld.Create(asteroids: true);
            Asteroid l1 = world.AsteroidNamed("L1");
            TransmissionLinkView view = world.Gm.TransmissionLinks;
            // 소행성이 행성 송신기 바로 위(가장 가까운 때)를 지나는 시각을 찾아 그 앞뒤로 움직인다: 독립 계산으로 가장 가까운 시각 t0
            PlanetConfig pc = world.Config.planet;
            V3d axis = RelayTruth.PlanetAxis(pc);
            double height = world.Config.transmission.antennaHeight;
            Vector3 dir = TestWorld.Dir(35f, 30f);
            double best = double.MaxValue, bestT = 0.0;
            for (double t = 60.0; t < 1200.0; t += 1.0)
            {
                double d = (RelayTruth.PlanetAntenna(dir, pc.rotationSpeedDeg * t, axis, pc.radius, height) - RelayTruth.AsteroidAntenna(l1, t, Vector3.up, height)).Length;
                if (d < best) { best = d; bestT = t; }
            }
            world.Gm.SetPlayTime(bestT - 30.0);
            world.Planet.Rotate((float)(pc.rotationSpeedDeg * (bestT - 30.0) - world.Planet.SpinDegrees));
            world.StepFrame(0.01f);   // 소행성을 그 시각으로

            Transmitter t0 = (Transmitter)world.SpawnBuildingLocal(world.Planet, BuildingKind.Transmitter, dir);
            Receiver r0 = (Receiver)world.SpawnBuildingLocal(l1, BuildingKind.Receiver, Vector3.up);
            world.Gm.Transmission.Pair(t0, r0);
            Assert.AreEqual(TransmissionState.Connected, t0.State, "가장 가까운 때 앞 30초: 연결 (거리 " + t0.PartnerDistance.ToString("F0") + "m)");
            int rebuilds = view.RebuildCount;
            long writes = view.EndpointWriteCount;
            Vector3 firstEnd = view.LineAt(0).GetPosition(1);

            float worst = 0f;
            const int frames = 600;   // 10초 (소행성 440m, 행성 지표 840m 이동)
            for (int f = 0; f < frames; f++)
            {
                world.StepFrame(1f / 60f);
                world.Gm.Transmission.Evaluate();
                view.RefreshEndpoints();    // LateUpdate 가 하는 일 (Update 가 안 도는 테스트는 직접 부른다)
                Assert.AreEqual(1, view.ActiveCount, "프레임 " + f);
                LineRenderer line = view.LineAt(0);
                worst = Mathf.Max(worst, Vector3.Distance(line.GetPosition(0), t0.AntennaPosition), Vector3.Distance(line.GetPosition(1), r0.AntennaPosition));
            }
            float moved = Vector3.Distance(firstEnd, view.LineAt(0).GetPosition(1));
            Assert.Greater(moved, 300f, "소행성 쪽 끝점은 10초 동안 월드에서 이만큼 움직였다 (갱신이 없었다면 이만큼 떨어져 있다)");
            Assert.Less(worst, 1e-3f, "매 프레임 두 끝점이 두 안테나 지점과 1mm 이내");
            Assert.AreEqual(rebuilds, view.RebuildCount, "연결된 쌍의 집합이 그대로라 선을 다시 배정하지 않았다");
            Assert.AreEqual(writes + frames, view.EndpointWriteCount, "끝점은 프레임마다 다시 썼다 (선 하나 x 프레임 수)");
            Metric.Log($"송수신기 연결선 갱신(행성 송신기 - 소행성 L1 수신기, 안테나 거리 {t0.PartnerDistance:F0}m, 10초 {frames}프레임): 매 프레임 끝점 오차 최대 {worst:E2}m (갱신이 없었다면 소행성 쪽 끝 {moved:F0}m 떨어짐), 선 다시 배정 0회(RebuildCount {view.RebuildCount} 그대로), 끝점 다시 쓰기 {view.EndpointWriteCount - writes}회");
        }

        // ── 실제 Update 루프 ────────────────────────────────────

        [UnityTest]
        public IEnumerator RealUpdateLoop_TheLineFollowsBothAntennasEveryFrame_AndAppearsAndVanishesWithTheConnection()
        {
            world = TestWorld.Create(asteroids: true);
            Time.captureDeltaTime = 0.25f;
            yield return null;
            Asteroid l1 = world.AsteroidNamed("L1");
            PlanetConfig pc = world.Config.planet;
            V3d axis = RelayTruth.PlanetAxis(pc);
            double height = world.Config.transmission.antennaHeight;
            Vector3 dir = TestWorld.Dir(35f, 30f);

            // 연결되기 시작하는 시각을 찾아 그 20초 전에서 시작한다
            double connectAt = -1.0;
            bool previous = true;   // 100초 이후의 첫 '연결 시작' (그 전에 이미 연결돼 있으면 끊긴 뒤 다시 연결되는 때)
            for (double t = 100.0; t < 2400.0; t += 0.1)
            {
                V3d a = RelayTruth.PlanetAntenna(dir, pc.rotationSpeedDeg * t, axis, pc.radius, height);
                V3d b = RelayTruth.AsteroidAntenna(l1, t, Vector3.up, height);
                bool connected = RelayTruth.Judge(a, b, world.Config.transmission.maxDistance, pc.radius, out _) == TruthState.Connected;
                if (connected && !previous) { connectAt = t; break; }
                previous = connected;
            }
            Assert.Greater(connectAt, 0.0, "한 궤도 안에 연결이 시작되는 때가 있다");
            double start = Math.Max(0.0, connectAt - 20.0);
            world.SetSky(start);
            world.Planet.Rotate((float)(pc.rotationSpeedDeg * start - world.Planet.SpinDegrees));

            Transmitter tx = (Transmitter)world.SpawnBuildingLocal(world.Planet, BuildingKind.Transmitter, dir);
            Receiver rx = (Receiver)world.SpawnBuildingLocal(l1, BuildingKind.Receiver, Vector3.up);
            world.Gm.Transmission.Pair(tx, rx);

            var probeObject = new GameObject("LinkProbe");
            world.Track(probeObject);
            LinkProbe probe = probeObject.AddComponent<LinkProbe>();
            probe.Gm = world.Gm;
            probe.T = tx;
            probe.R = rx;

            double end = connectAt + 40.0;
            int guard = 0;
            yield return null;
            while (world.Gm.PlayTime < end && guard++ < 1000) yield return null;
            Time.captureDeltaTime = 0f;

            int shown = 0, hidden = 0, wrongVisibility = 0;
            float worst = 0f;
            foreach (LinkProbe.Frame f in probe.Frames)
            {
                bool connected = f.State == TransmissionState.Connected;
                if (f.LineActive) shown++; else hidden++;
                if (f.LineActive != connected) wrongVisibility++;
                if (f.LineActive) worst = Mathf.Max(worst, f.EndpointError);
            }
            Assert.Greater(probe.Frames.Count, 100);
            Assert.Greater(shown, 0, "연결된 동안 선이 보인다");
            Assert.Greater(hidden, 0, "끊긴 동안 선이 없다");
            Assert.AreEqual(0, wrongVisibility, "선이 보이는 프레임 = 연결된 프레임 (한 프레임도 어긋나지 않는다)");
            Assert.Less(worst, 1e-3f, "연결된 프레임 끝마다 두 끝점이 같은 프레임의 두 안테나 지점과 1mm 이내");
            Metric.Log($"실제 Update 루프(프레임 0.25초 고정, 연결 시작 약 {connectAt:F1}초): 프레임 {probe.Frames.Count}개 중 선이 보인 프레임 {shown} / 없는 프레임 {hidden}, 선이 보이는 프레임 = 연결된 프레임 (불일치 {wrongVisibility}), 보이는 프레임의 끝점 오차 최대 {worst:E2}m");
        }
    }

    /// <summary>실제 Update 루프 검증용 관찰자: LateUpdate(순서 1000)에서 프레임 끝의 연결 상태 · 연결선 표시 · 끝점 오차를 기록한다</summary>
    [DefaultExecutionOrder(1000)]
    public sealed class LinkProbe : MonoBehaviour
    {
        public struct Frame
        {
            public TransmissionState State;
            public bool LineActive;
            public float EndpointError;
        }

        public GameManager Gm;
        public Transmitter T;
        public Receiver R;
        public readonly List<Frame> Frames = new List<Frame>();

        void LateUpdate()
        {
            if (Gm == null || T == null || R == null) return;
            TransmissionLinkView view = Gm.TransmissionLinks;
            bool active = view.ActiveCount > 0;
            float error = 0f;
            if (active)
            {
                LineRenderer line = view.LineAt(0);
                error = Mathf.Max(Vector3.Distance(line.GetPosition(0), T.AntennaPosition), Vector3.Distance(line.GetPosition(1), R.AntennaPosition));
            }
            Frames.Add(new Frame { State = T.State, LineActive = active, EndpointError = error });
        }
    }
}
