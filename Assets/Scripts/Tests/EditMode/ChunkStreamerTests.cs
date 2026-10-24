using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 청크 스트리밍 계획(ChunkStreamer): 카메라가 걷고, 날고, 순간이동하는 동안 활성 청크가 보이는 영역을 빈틈없이 덮는지,
    /// 프레임당 새로 만드는 청크 수가 예산을 지키는지, 결국 목표 집합으로 수렴하는지를 프레임 단위로 시뮬레이션한다.
    /// (PlanetSurface 의 갱신 루프와 같은 순서: 선택 -> 계획 -> 생성 -> 내림)
    /// </summary>
    public class ChunkStreamerTests
    {
        const double R = ChunkTestUtil.R;

        sealed class Sim
        {
            public readonly ChunkStreamer Streamer = new ChunkStreamer();
            public LodSettings Lod = ChunkTestUtil.DefaultLod();
            public int Budget = 4;
            /// <summary>0 보다 크면 PlanetSurface 처럼 마지막 선택 위치에서 이만큼(m) 움직였을 때만 다시 선택한다. 0 이면 매 프레임 선택</summary>
            public double RefreshMeters;
            public int Frames, TotalBuilt, TotalUrgent, MaxBuilt, MaxNonUrgent, MaxUrgentAfterFirst, MaxActive, HoleSamples, Holes, Reselects;
            Vector3 lastSelect;
            bool hasSelect;
            readonly List<ChunkId> leaves = new List<ChunkId>();
            readonly List<ChunkId> build = new List<ChunkId>();
            readonly List<ChunkId> retire = new List<ChunkId>();
            readonly System.Random rng = new System.Random(99);

            /// <summary>coverageMargin: 보이는 방향 표본을 지금 카메라의 실제 지평선에서 얼마나 안쪽(라디안)으로 뽑는가. 0 이면 지평선 경계까지</summary>
            public void Frame(Vector3 camera, int samples = 40, bool unlimited = false, double coverageMargin = 1e-3)
            {
                if (RefreshMeters <= 0.0 || !hasSelect || (camera - lastSelect).magnitude >= RefreshMeters)
                {
                    ChunkLod.Select(camera, Lod, leaves);
                    Streamer.SetDesired(leaves);
                    lastSelect = camera;
                    hasSelect = true;
                    Reselects++;
                }
                Streamer.PlanBuilds(camera, R, unlimited ? int.MaxValue : Budget, build, out int urgent);
                foreach (ChunkId id in build) Streamer.MarkBuilt(id);
                Streamer.CollectRetirable(retire);
                foreach (ChunkId id in retire) Streamer.MarkRetired(id);

                Frames++;
                TotalBuilt += build.Count;
                TotalUrgent += urgent;
                MaxBuilt = Math.Max(MaxBuilt, build.Count);
                MaxNonUrgent = Math.Max(MaxNonUrgent, build.Count - urgent);
                if (Frames > 1) MaxUrgentAfterFirst = Math.Max(MaxUrgentAfterFirst, urgent);
                MaxActive = Math.Max(MaxActive, Streamer.ActiveCount);
                if (samples > 0) CheckCoverage(camera, samples, coverageMargin);
            }

            public void CheckCoverage(Vector3 camera, int samples, double margin = 1e-3)
            {
                for (int i = 0; i < samples; i++)
                {
                    Vector3 d = ChunkTestUtil.RandomVisibleDirection(rng, camera, margin);
                    bool covered = false;
                    for (int depth = 0; depth <= Lod.MaxDepth && !covered; depth++) covered = Streamer.IsActive(CubeSphere.FromDirection(d, depth));
                    HoleSamples++;
                    if (!covered) Holes++;
                }
            }

            /// <summary>목표와 활성이 같아질 때까지 (카메라 고정) 돌린다. 걸린 프레임 수를 돌려준다.</summary>
            public int Settle(Vector3 camera, int maxFrames = 2000)
            {
                for (int f = 1; f <= maxFrames; f++)
                {
                    Frame(camera, 20);
                    if (Streamer.ActiveCount == Streamer.DesiredCount && Streamer.MissingCount == 0)
                    {
                        bool same = true;
                        foreach (ChunkId id in Streamer.Desired) same &= Streamer.IsActive(id);
                        if (same) return f;
                    }
                }
                return maxFrames;
            }
        }

        static Vector3 AlongGreatCircle(Vector3 startDir, Vector3 heading, double meters, double altitude)
        {
            Vector3 axis = Vector3.Cross(startDir, heading).normalized;
            Quaternion q = Quaternion.AngleAxis((float)(meters / R * 180.0 / Math.PI), axis);
            return ChunkTestUtil.CameraAt(q * startDir, altitude);
        }

        [Test]
        public void FirstFrame_BuildsEverythingAtOnce_WithoutHoles()
        {
            var sim = new Sim();
            Vector3 cam = ChunkTestUtil.CameraAt(ChunkTestUtil.InterestingDirections[0], 1.65);
            sim.Frame(cam, 400);
            Assert.AreEqual(0, sim.Holes, "첫 프레임부터 구멍이 없다 (덮이지 않은 청크는 예산과 무관하게 즉시 만든다)");
            int urgent = sim.TotalUrgent;
            Assert.Greater(urgent, 20, "처음엔 실제로 보이는 청크가 전부 구멍을 메우는 청크");
            Assert.LessOrEqual(sim.TotalBuilt - urgent, sim.Budget, "아직 안 보이는 지평선 여유 구간의 청크는 예산 안에서만");
            int missing = sim.Streamer.DesiredCount - sim.Streamer.ActiveCount;
            int settle = sim.Settle(cam);
            Assert.AreEqual(sim.Streamer.DesiredCount, sim.Streamer.ActiveCount);
            Metric.Log($"청크 스트리밍 첫 프레임: 보이는 청크 {urgent}개를 예산(프레임당 {sim.Budget})과 무관하게 한 번에 생성 (+ 지평선 여유 구간 {sim.TotalBuilt - urgent}개), 남은 {missing}개는 {settle}프레임 안에 마저 생성, 구멍 표본 {sim.HoleSamples}개 중 {sim.Holes}개");
        }

        [Test]
        public void WalkingOnTheSurface_NeverLeavesAHole_AndRespectsTheBuildBudget()
        {
            var sim = new Sim();
            Vector3 start = ChunkTestUtil.InterestingDirections[1]; // 큐브 코너 근처에서 출발해 면 경계를 건넌다
            Vector3 heading = Vector3.Cross(start, Vector3.up).normalized;
            sim.Frame(AlongGreatCircle(start, heading, 0, 1.65), 100);
            int afterFirst = sim.TotalBuilt;

            const double step = 2.0;     // 프레임당 2m (실제 걷기 0.13m 보다 15배 빠른 보수적 조건)
            const int frames = 1500;     // 3km
            for (int f = 1; f <= frames; f++) sim.Frame(AlongGreatCircle(start, heading, f * step, 1.65), 30);

            Assert.AreEqual(0, sim.Holes, "걷는 내내 구멍 없음");
            Assert.LessOrEqual(sim.MaxNonUrgent, sim.Budget, "구멍을 메우는 청크가 아닌 청크는 프레임당 예산 이하");
            Assert.AreEqual(0, sim.MaxUrgentAfterFirst, "걸어 다니는 동안은 구멍이 새로 생기지 않는다 (즉시 생성이 필요 없다)");
            int settle = sim.Settle(AlongGreatCircle(start, heading, frames * step, 1.65));
            Assert.Less(settle, 200, "멈추면 목표 집합으로 수렴");
            Assert.AreEqual(sim.Streamer.DesiredCount, sim.Streamer.ActiveCount, "수렴 뒤에는 쓸모없는 청크가 남지 않는다");
            Metric.Log($"청크 스트리밍 걷기(3km, 프레임당 {step}m): 첫 프레임 {afterFirst}개 + 이후 {sim.TotalBuilt - afterFirst}개 생성, 프레임당 최대 생성(구멍 아님) {sim.MaxNonUrgent}개(예산 {sim.Budget}), 구멍 표본 {sim.HoleSamples}개 중 {sim.Holes}개, 최대 동시 활성 {sim.MaxActive}개, 멈춘 뒤 {settle}프레임에 수렴");
        }

        [Test]
        public void Teleporting_ToTheOppositeSideOfThePlanet_FillsTheNewViewImmediately()
        {
            var sim = new Sim();
            Vector3 a = ChunkTestUtil.CameraAt(ChunkTestUtil.InterestingDirections[0], 1.65);
            sim.Frame(a, 100);
            int before = sim.TotalBuilt;
            Vector3 b = ChunkTestUtil.CameraAt(-ChunkTestUtil.InterestingDirections[0], 1.65);
            sim.Frame(b, 400);
            Assert.AreEqual(0, sim.Holes, "순간이동한 프레임에서도 새 시야에 구멍이 없다");
            Assert.Greater(sim.MaxUrgentAfterFirst, 0, "구멍을 메우는 즉시 생성이 일어났다");
            // 이전 시야의 청크는 새 목표와 겹치지 않으므로 즉시 내려간다: 활성에는 새 시야의 것만 남는다
            foreach (ChunkId id in sim.Streamer.Active) Assert.IsTrue(System.Linq.Enumerable.Contains(sim.Streamer.Desired, id), "이전 시야 청크가 남아 있다: " + id);
            int builtThatFrame = sim.TotalBuilt - before;
            sim.Settle(b);
            Assert.AreEqual(sim.Streamer.DesiredCount, sim.Streamer.ActiveCount);
            Metric.Log($"청크 순간이동(행성 반대편으로): 그 프레임에 {builtThatFrame}개 즉시 생성, 구멍 표본 {sim.HoleSamples}개 중 {sim.Holes}개, 활성 청크 {sim.Streamer.ActiveCount}개");
        }

        [Test]
        public void AscendingToSpaceAndComingBack_KeepsTheVisibleAreaCovered()
        {
            var sim = new Sim();
            Vector3 dir = ChunkTestUtil.InterestingDirections[0];
            sim.Frame(ChunkTestUtil.CameraAt(dir, 1.65), 100);
            int maxActive = 0;
            // 고도 0 -> 20000m (프레임당 40m) -> 다시 0
            for (int f = 1; f <= 500; f++)
            {
                sim.Frame(ChunkTestUtil.CameraAt(dir, f * 40.0), 40);
                maxActive = Math.Max(maxActive, sim.Streamer.ActiveCount);
            }
            for (int f = 500; f >= 0; f--) sim.Frame(ChunkTestUtil.CameraAt(dir, f * 40.0 + 1.65), 40);
            int settle = sim.Settle(ChunkTestUtil.CameraAt(dir, 1.65));

            Assert.AreEqual(0, sim.Holes, "올라가고 내려오는 내내 구멍 없음");
            Assert.LessOrEqual(sim.MaxNonUrgent, sim.Budget);
            Assert.AreEqual(sim.Streamer.DesiredCount, sim.Streamer.ActiveCount);
            Metric.Log($"청크 스트리밍 상승/하강(고도 0 -> 20000m -> 0, 프레임당 40m): 구멍 표본 {sim.HoleSamples}개 중 {sim.Holes}개, 프레임당 최대 생성(구멍 아님) {sim.MaxNonUrgent}개, 최대 동시 활성 {sim.MaxActive}개, 수렴 {settle}프레임");
        }

        /// <summary>눈높이 카메라 위치에서 반지름 방향(hv)과 접선 방향(hl)으로 (hv, hl) 만큼 움직인 위치</summary>
        static Vector3 Moved(Vector3 direction, double hv, double hl)
        {
            Vector3 up = direction.normalized;
            Vector3 tangent = Vector3.Cross(up, Vector3.up).normalized;
            return ChunkTestUtil.CameraAt(up, 1.65 + hv) + tangent * (float)hl;
        }

        /// <summary>
        /// 눈높이에서 한 번 선택한 뒤 PlanetSurface 와 같은 2m 갱신 제한(재선택 없음) 안에서 카메라를 위로/옆으로 움직이며,
        /// 지금 카메라의 실제 지평선 안쪽(여유 0)을 활성 청크가 빈틈없이 덮는지 센다. 낮은 고도의 지평선은 높이에 가파르게 늘어
        /// (눈높이 1.65m 의 141m -> 1.99m 올라가면 209m) 옆으로 움직이는 몫만 감안한 여유로는 지평선 바로 아래 띠가 빈다.
        /// </summary>
        static void RunVerticalMotion(Sim sim, Vector3 dir)
        {
            sim.RefreshMeters = 2.0;
            sim.Frame(Moved(dir, 0, 0), 0, true);          // 시작: 한 번에 채움
            sim.Settle(Moved(dir, 0, 0));
            int reselectsAfterSettle = sim.Reselects;
            sim.Holes = sim.HoleSamples = 0;

            // 위로 0 -> 1.99m, 다시 내려옴 (점프 높이 2m, 약 1.9m 건물 위, 3인칭 카메라에 해당)
            for (int step = 0; step <= 40; step++) sim.Frame(Moved(dir, 1.99 * step / 40.0, 0), 150, false, 0.0);
            for (int step = 40; step >= 0; step--) sim.Frame(Moved(dir, 1.99 * step / 40.0, 0), 150, false, 0.0);
            // 위와 옆을 섞은 대각선 이동 (3차원 거리는 항상 2m 미만)
            double[,] mix = { { 1.40, 1.40 }, { 1.0, 1.7 }, { 1.7, 1.0 }, { 0.0, 1.99 }, { 1.99, 0.0 } };
            for (int k = 0; k < mix.GetLength(0); k++) sim.Frame(Moved(dir, mix[k, 0], mix[k, 1]), 300, false, 0.0);

            Assert.AreEqual(reselectsAfterSettle, sim.Reselects, "2m 안의 움직임에서는 쿼드트리를 다시 선택하지 않는다 (PlanetSurface 와 같은 갱신 제한)");
        }

        [Test]
        public void MovingUpToTheReselectDistance_NeverLeavesAHoleAtTheCurrentHorizon()
        {
            var sim = new Sim();
            RunVerticalMotion(sim, ChunkTestUtil.InterestingDirections[0]);
            int holes = sim.Holes, samples = sim.HoleSamples;
            RunVerticalMotion(sim = new Sim(), ChunkTestUtil.InterestingDirections[1]); // 큐브 코너 근처
            holes += sim.Holes;
            samples += sim.HoleSamples;
            Assert.AreEqual(0, holes, "선택 고도보다 0~2m 올라가도 현재 지평선 안쪽에 구멍이 없다");
            Metric.Log($"지평선 여유(수직 이동): 눈높이 1.65m 에서 선택한 뒤 재선택 없이(2m 제한) 위로 1.99m, 위+옆 혼합 이동까지 지금 지평선 안쪽(여유 0) 구멍 표본 {samples}개 중 {holes}개, 활성 청크 {sim.Streamer.ActiveCount}개");
        }

        [Test]
        public void TheOldFixedHorizonMargin_LeavesHolesWhenMovingUp_SoTheTestCanSeeTheProblem()
        {
            // 대조군: 옆으로 2m 만 감안한 이전 여유(0.002 + 2/R 라디안, 수직 이동 무시)로 같은 움직임을 돌리면 구멍이 생겨야 한다.
            var sim = new Sim();
            sim.Lod.RefreshMeters = 0.0;
            sim.Lod.HorizonMarginRad = 0.002 + 2.0 / R;
            RunVerticalMotion(sim, ChunkTestUtil.InterestingDirections[0]);
            Assert.Greater(sim.Holes, 0, "이전 고정 여유에서는 위로 올라가면 지평선 바로 아래가 빈다");
            Metric.Log($"지평선 여유 대조군(이전 고정 여유 {sim.Lod.HorizonMarginRad:E2}rad, 수직 이동 무시): 같은 움직임에서 구멍 표본 {sim.HoleSamples}개 중 {sim.Holes}개 ({100.0 * sim.Holes / sim.HoleSamples:F1}%)");
        }

        [Test]
        public void CoveredCheck_UsesAncestorsAndDescendants()
        {
            var streamer = new ChunkStreamer();
            var parent = new ChunkId(1, 3, 2, 2);
            Assert.IsFalse(streamer.IsCovered(parent));
            streamer.MarkBuilt(parent.Child(1));
            Assert.IsTrue(streamer.IsCovered(parent), "자손이 활성이면 덮인 것");
            Assert.IsTrue(streamer.IsCovered(parent.Child(1)));
            Assert.IsFalse(streamer.IsCovered(parent.Child(2)));
            streamer.MarkRetired(parent.Child(1));
            Assert.IsFalse(streamer.IsCovered(parent));
            streamer.MarkBuilt(parent);
            Assert.IsTrue(streamer.IsCovered(parent.Child(3)), "조상이 활성이면 덮인 것");
            Assert.IsTrue(streamer.IsCovered(parent.Child(3).Child(0)));
        }
    }
}
