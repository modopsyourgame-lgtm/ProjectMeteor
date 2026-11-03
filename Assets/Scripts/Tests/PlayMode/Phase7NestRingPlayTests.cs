using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 7차 3단계 (6차 독립 검사 H2 · M4): 둥지는 본부 기준 거리 고리로 의도적으로 놓는다. 6차까지는 구 전체에 해시로 흩뿌려 317개를 만들었고, '첫 무리 3~5분'은 설정이 아니라
    /// StableId 316이 HQ에서 1215m 에 떨어진 배치 우연이었다 (도착 291.656초, 상한 300초와 여유 8초).
    /// 여기서는 씨앗 5개에서 고리마다 개수 · 거리 · 간격 · 결정성 · 첫 무리 도착 여유를 확인한다.
    /// 첫 무리 도착은 (가장 가까운 둥지까지의 지표 거리 - 50) / nav.groundSpeed + firstSpawnDelay 로 어림한 값이고, 실제 길찾기 도착 시간은 난이도 시험이 잰다.
    /// </summary>
    public sealed class Phase7NestRingPlayTests
    {
        const float ArrivalRadius = 50f, WindowBegin = 180f, WindowEnd = 300f;
        TestWorld world;

        [TearDown]
        public void Cleanup()
        {
            world?.Dispose();
            world = null;
        }

        TestWorld CreateWorld(int seedOffset = 0, Action<GameConfig> tweak = null)
        {
            return TestWorld.Create(c =>
            {
                c.planet.rotationSpeedDeg = 0;
                c.nest.seed += seedOffset;
                tweak?.Invoke(c);
            }, withResources: true, withHeadquarters: true, withEnemies: true);
        }

        static List<Nest> ByStableId()
        {
            var nests = new List<Nest>(Nest.Active);
            nests.Sort((a, b) => a.StableId.CompareTo(b.StableId));
            return nests;
        }

        Vector3 HqDirection() => world.Planet.transform.InverseTransformPoint(world.Gm.Headquarters.transform.position).normalized;

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        public void EveryRingSlotIsPlacedOnItsRing_SpacedAndWithAFirstGroupArrivalInsideTheWindow(int seedOffset)
        {
            world = CreateWorld(seedOffset);
            GameManager gm = world.Gm;
            NestConfig cfg = gm.Config.nest;
            Assert.Greater(cfg.rings.Length, 1, "the default layout is a set of rings");
            float radius = world.Planet.Radius;
            Vector3 hq = HqDirection();
            List<Nest> nests = ByStableId();

            int total = 0;
            foreach (NestRingConfig ring in cfg.rings) total += ring.count;
            Assert.AreEqual(total, nests.Count, "every ring slot found a free place (seed offset " + seedOffset + ")");
            Assert.AreEqual(total, gm.Enemies.NestCount);

            // each nest sits on its own ring: StableId order is ring order
            float tolerance = cfg.ringDistanceJitter + 1f;   // a blocked slot is retried with a wider bearing only: the distance always stays inside the ring's jitter
            int index = 0, withinBaseJitter = 0;
            double nearest = double.MaxValue;
            for (int r = 0; r < cfg.rings.Length; r++)
            {
                for (int slot = 0; slot < cfg.rings[r].count; slot++, index++)
                {
                    float arc = SurfaceNav.ArcDistance(hq, nests[index].LocalDirection, radius);
                    Assert.AreEqual(index, nests[index].StableId, "StableId follows placement order");
                    Assert.That(arc, Is.EqualTo(cfg.rings[r].distance).Within(tolerance), "ring " + r + " slot " + slot);
                    if (Math.Abs(arc - cfg.rings[r].distance) <= cfg.ringDistanceJitter + 1f) withinBaseJitter++;
                    nearest = Math.Min(nearest, arc);
                }
            }
            Assert.AreEqual(total, withinBaseJitter, "every nest sits within the ring distance jitter");

            // spacing and the closest nest belongs to the first ring
            double minPair = double.MaxValue;
            for (int i = 0; i < nests.Count; i++)
                for (int j = i + 1; j < nests.Count; j++)
                    minPair = Math.Min(minPair, SurfaceNav.ArcDistance(nests[i].LocalDirection, nests[j].LocalDirection, radius));
            Assert.GreaterOrEqual(minPair, cfg.minSpacing - .001, "minSpacing holds between ring nests");
            Assert.Less(Array.IndexOf(nests.ToArray(), NearestNest(nests, hq, radius)), cfg.rings[0].count, "the closest nest belongs to the first ring");

            // first-group arrival estimate (4 m/s, straight line): the window is 3..5 minutes; require 30 s of room on both sides.
            // (The real arrival can only be LATER than this: a group that chases the player is delayed - the difficulty runs measure that, this is only the layout's design value.)
            double arrival = (nearest - ArrivalRadius) / gm.Config.nav.groundSpeed + cfg.firstSpawnDelay;
            Assert.Greater(arrival, WindowBegin + 30, "first group does not arrive before 3:30");
            Assert.Less(arrival, WindowEnd - 30, "first group does not arrive after 4:30");
            Metric.Log("[P7RINGS] seedOffset=" + seedOffset + " nests=" + total + " nearestArc=" + nearest.ToString("F1") + "m firstArrivalEstimate=" + arrival.ToString("F1")
                + "s margins " + (arrival - WindowBegin).ToString("F1") + "s/" + (WindowEnd - arrival).ToString("F1") + "s minPairSpacing=" + minPair.ToString("F1")
                + "m withinBaseJitter=" + withinBaseJitter + "/" + total);
        }

        static Nest NearestNest(List<Nest> nests, Vector3 hq, float radius)
        {
            Nest best = null; float bestArc = float.MaxValue;
            foreach (Nest nest in nests)
            {
                float arc = SurfaceNav.ArcDistance(hq, nest.LocalDirection, radius);
                if (arc < bestArc) { bestArc = arc; best = nest; }
            }
            return best;
        }

        [Test]
        public void TheLayoutIsDeterministic_AndTheSeedChangesIt()
        {
            world = CreateWorld();
            var first = new List<Vector3>();
            foreach (Nest nest in ByStableId()) first.Add(nest.LocalDirection);
            world.Dispose();

            world = CreateWorld();
            List<Nest> again = ByStableId();
            Assert.AreEqual(first.Count, again.Count);
            for (int i = 0; i < first.Count; i++) Assert.AreEqual(first[i], again[i].LocalDirection, "same seed, same world: nest " + i + " is where it was");
            world.Dispose();

            world = CreateWorld(17);
            List<Nest> other = ByStableId();
            int moved = 0;
            for (int i = 0; i < Math.Min(first.Count, other.Count); i++) if (first[i] != other[i].LocalDirection) moved++;
            Assert.Greater(moved, first.Count / 2, "another seed gives another layout");
        }

        [Test]
        public void EmptyRings_UseTheOldScatteredLayout()
        {
            world = CreateWorld(0, c => { c.nest.rings = new NestRingConfig[0]; c.nest.count = 6; });
            Assert.AreEqual(6, Nest.Active.Count, "the old scattered layout places exactly count nests");
            Vector3 hq = HqDirection();
            foreach (Nest nest in Nest.Active)
                Assert.GreaterOrEqual(SurfaceNav.ArcDistance(hq, nest.LocalDirection, world.Planet.Radius), world.Config.nest.minHeadquartersDistance - .01f);
        }

        [Test]
        public void ARingWithoutRoom_SkipsItsSlotsInsteadOfPlacingOverlappingNests()
        {
            // 900 m ring with 40 slots cannot keep 500 m spacing: the first few fit, the rest are skipped, none overlaps.
            world = CreateWorld(0, c => { c.nest.rings = new[] { new NestRingConfig(900f, 40) }; c.nest.placementAttempts = 64; });
            List<Nest> nests = ByStableId();
            Assert.Greater(nests.Count, 0);
            Assert.Less(nests.Count, 40);
            for (int i = 0; i < nests.Count; i++)
                for (int j = i + 1; j < nests.Count; j++)
                    Assert.GreaterOrEqual(SurfaceNav.ArcDistance(nests[i].LocalDirection, nests[j].LocalDirection, world.Planet.Radius), world.Config.nest.minSpacing - .001f);
        }
    }
}
