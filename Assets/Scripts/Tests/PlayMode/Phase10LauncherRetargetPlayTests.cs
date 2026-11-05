using System;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 10차 1단계: 미사일 발사대 표적 고르기 최적화 (9차 8단계 측정: 발사대 50기 + 지상 적 300마리에서 프레임 +20ms).
    /// ① 탐색 순서를 바꾼 빠른 길(후보 위치를 한 번만 읽고, 이미 표적이 있으면 거리에서 밀리는 후보는 Plan · 사선을 건너뛴다)이 예전 규칙과 같은 표적을 고르는지 -
    ///    무작위 장면에서 '쏠 수 있는(CanEngage) 후보 중 가장 가까운 것'이라는 기준과 견준다.
    /// ② 후보가 retargetMinCandidates 보다 많을 때만 재탐색을 retargetIntervalSeconds 로 나누고, 적을 때는 매 틱 예전처럼 고르는지, 표적이 사라지거나 발사가 거부되면 바로 다시 고르는지.
    /// 기하: 발사대는 (0, 6000, 0) 지표 위, 적은 발사대에서 지표를 따라 떨어진 곳에 선다 (<see cref="Phase9GroundRulePlayTests"/> 와 같다).
    /// </summary>
    public sealed class Phase10LauncherRetargetPlayTests
    {
        TestWorld world;

        [TearDown] public void Cleanup() { world?.Dispose(); world = null; }

        MissileLauncher Launcher(Action<MissileLauncherConfig> tweak = null)
        {
            world = TestWorld.Create(c =>
            {
                c.planet.rotationSpeedDeg = 0f;
                foreach (EnemyKind kind in Enum.GetValues(typeof(EnemyKind))) c.enemy.Get(kind).hitPoints = 100000;
                tweak?.Invoke(c.missileLauncher);
            });
            MissileLauncher launcher = world.SpawnMissileLauncher(Vector3.up);
            world.PowerUp(launcher);
            return launcher;
        }

        Enemy EnemyAt(float meters, float side = 0f, EnemyKind kind = EnemyKind.Spider)
        {
            Vector3 direction = world.Offset(Vector3.up, meters, Vector3.forward);
            if (side != 0f) direction = world.Offset(direction, side, Vector3.right);
            Enemy enemy = Enemy.Spawn(world.Gm, kind, world.Planet, direction);
            Assert.IsNotNull(enemy, kind + " " + meters + "m"); world.Track(enemy.gameObject);
            Physics.SyncTransforms();
            return enemy;
        }

        static float Sqr(MissileLauncher launcher, ICombatTarget t) => (t.TargetPosition - launcher.MuzzleWorldPosition).sqrMagnitude;

        /// <summary>기준: 지상 후보 중 쏠 수 있는(CanEngage) 것 가운데 가장 가까운 것 (동률은 목록 앞쪽)</summary>
        static ICombatTarget Reference(MissileLauncher launcher)
        {
            Vector3 muzzle = launcher.MuzzleWorldPosition;
            ICombatTarget best = null; float bestSqr = 0f;
            foreach (Enemy e in Enemy.Active)
            {
                if (!CombatTargets.Present(e) || !e.IsTargetable || !TargetSelector.CanEngage(launcher, e, muzzle)) continue;
                float sqr = Sqr(launcher, e);
                if (best == null || sqr < bestSqr) { best = e; bestSqr = sqr; }
            }
            return best;
        }

        // ── ① 같은 표적을 고른다 ───────────────────────────────

        [TestCase(1)] [TestCase(2)] [TestCase(3)] [TestCase(4)] [TestCase(5)] [TestCase(6)] [TestCase(7)] [TestCase(8)]
        [TestCase(9)] [TestCase(10)] [TestCase(11)] [TestCase(12)] [TestCase(13)] [TestCase(14)] [TestCase(15)] [TestCase(16)]
        public void TheSelection_IsTheNearestEngageableCandidate_OnRandomScenesWithCoverAndFarEnemies(int seed)
        {
            MissileLauncher launcher = Launcher();
            var random = new System.Random(seed);
            int count = 10 + random.Next(40);
            for (int i = 0; i < count; i++)
            {
                float distance = 20f + (float)random.NextDouble() * 430f;   // 300m 밖은 레이더가 없어 쏠 수 없다
                float bearing = (float)(random.NextDouble() * Math.PI * 2);
                EnemyAt(distance * Mathf.Cos(bearing), distance * Mathf.Sin(bearing), i % 2 == 0 ? EnemyKind.Spider : EnemyKind.Insect);
            }
            // 가림막: 무작위 적 몇 마리와 발사대 사이 중간에 큰 상자
            int covers = 2 + random.Next(6);
            for (int i = 0; i < covers; i++)
            {
                Enemy enemy = Enemy.Active[random.Next(Enemy.Active.Count)];
                var wall = new GameObject("Cover " + i, typeof(BoxCollider)); world.Track(wall);
                wall.transform.position = Vector3.Lerp(launcher.MuzzleWorldPosition, enemy.TargetPosition, .3f + .5f * (float)random.NextDouble());
                wall.GetComponent<BoxCollider>().size = Vector3.one * (6f + 10f * (float)random.NextDouble());
            }
            Physics.SyncTransforms();
            ICombatTarget expected = Reference(launcher);
            ICombatTarget actual = TargetSelector.SelectForDefense(launcher, launcher.MuzzleWorldPosition, TurretTargetMode.Nearest, new DefenseScan());
            Assert.AreSame(expected, actual, "seed " + seed + ", enemies " + count + ", covers " + covers + ": " + (expected != null ? "reference found a target" : "reference found none"));
        }

        [Test]
        public void WhenNothingIsEngageable_TheReasonStillNamesTheNearestBlockedCandidate()
        {
            MissileLauncher launcher = Launcher();
            Enemy near = EnemyAt(100f), far = EnemyAt(220f, 30f);
            foreach (Enemy e in new[] { near, far })
            {
                var wall = new GameObject("Cover", typeof(BoxCollider)); world.Track(wall);
                wall.transform.position = Vector3.Lerp(launcher.MuzzleWorldPosition, e.TargetPosition, .5f);
                wall.GetComponent<BoxCollider>().size = Vector3.one * 10f;
            }
            Physics.SyncTransforms();
            var scan = new DefenseScan();
            Assert.IsNull(TargetSelector.SelectForDefense(launcher, launcher.MuzzleWorldPosition, TurretTargetMode.Nearest, scan));
            Assert.AreEqual(FireBlock.LineBlocked, scan.Reason);
        }

        // ── ② 후보가 많을 때만 재탐색을 나눈다 ───────────────────

        [Test]
        public void FewCandidates_AreRescannedEveryTick_LikeBefore()
        {
            MissileLauncher launcher = Launcher(c => { c.retargetMinCandidates = 64; c.retargetIntervalSeconds = .5f; });
            for (int i = 0; i < 6; i++) EnemyAt(80f + 20f * i);
            for (int tick = 1; tick <= 12; tick++)
            {
                launcher.Tick(.05f);
                Assert.AreEqual(tick, launcher.ScanCount, "후보 6 <= 64: 매 틱 고른다");
            }
        }

        [Test]
        public void ManyCandidates_AreRescannedOnlyOncePerInterval_AndTheHeldTargetIsKept()
        {
            MissileLauncher launcher = Launcher(c => { c.retargetMinCandidates = 5; c.retargetIntervalSeconds = .5f; });
            for (int i = 0; i < 8; i++) EnemyAt(80f + 20f * i);
            launcher.Tick(.05f);
            Assert.AreEqual(1, launcher.ScanCount);
            ICombatTarget held = launcher.CurrentTarget;
            Assert.IsNotNull(held);
            for (int i = 0; i < 6; i++)   // 0.30초: 가장 짧은 간격(0.375초)보다 짧다
            {
                launcher.Tick(.05f);
                Assert.AreEqual(1, launcher.ScanCount, "간격 안에서는 다시 고르지 않는다 (틱 " + (i + 2) + ")");
                Assert.AreSame(held, launcher.CurrentTarget);
            }
            for (int i = 0; i < 8; i++) launcher.Tick(.05f);   // 합계 0.75초: 가장 긴 간격(0.625초)을 넘었다
            Assert.GreaterOrEqual(launcher.ScanCount, 2, "간격이 지나면 다시 고른다");
            Assert.LessOrEqual(launcher.ScanCount, 3);
        }

        [Test]
        public void ACloserNewcomer_IsPickedWhenTheIntervalPasses_NotBefore()
        {
            MissileLauncher launcher = Launcher(c => { c.retargetMinCandidates = 5; c.retargetIntervalSeconds = .5f; });
            for (int i = 0; i < 8; i++) EnemyAt(150f + 10f * i);
            launcher.Tick(.05f);
            ICombatTarget first = launcher.CurrentTarget;
            Assert.IsNotNull(first);
            Enemy closer = EnemyAt(60f);
            launcher.Tick(.05f);
            Assert.AreSame(first, launcher.CurrentTarget, "간격 안: 잡고 있는 표적을 그대로 쓴다");
            for (int i = 0; i < 14; i++) launcher.Tick(.05f);   // 0.75초 넘게
            Assert.AreSame(closer, launcher.CurrentTarget, "간격이 지나면 더 가까운 적을 고른다");
        }

        [Test]
        public void WhenTheHeldTargetIsGone_TheNextTickPicksAgainAtOnce()
        {
            MissileLauncher launcher = Launcher(c => { c.retargetMinCandidates = 5; c.retargetIntervalSeconds = 10f; });
            for (int i = 0; i < 8; i++) EnemyAt(80f + 20f * i);
            launcher.Tick(.05f);
            var held = (Enemy)launcher.CurrentTarget;
            Assert.IsNotNull(held);
            held.Despawn();
            launcher.Tick(.05f);
            Assert.AreEqual(2, launcher.ScanCount, "표적이 사라지면 간격과 상관없이 그 틱에 다시 고른다");
            Assert.IsNotNull(launcher.CurrentTarget);
            Assert.AreNotSame(held, launcher.CurrentTarget);
        }

        [Test]
        public void WhenTheShotIsRefused_TheNextTickScansFromScratch_AndFindsTheVisibleEnemy()
        {
            MissileLauncher launcher = Launcher(c => { c.retargetMinCandidates = 5; c.retargetIntervalSeconds = 10f; c.salvoIntervalSeconds = .1f; });
            for (int i = 0; i < 5; i++) EnemyAt(120f + 10f * i, 80f);   // 옆으로 떨어진 무리
            Enemy nearest = EnemyAt(60f);
            Enemy visibleSpare = EnemyAt(140f, -60f);
            launcher.Tick(0f);
            Assert.AreSame(nearest, launcher.CurrentTarget);
            Assert.AreEqual(1, launcher.MissilesLaunched, "처음 틱에 쏜다");
            var wall = new GameObject("Cover appears", typeof(BoxCollider)); world.Track(wall);
            wall.transform.position = Vector3.Lerp(launcher.MuzzleWorldPosition, nearest.TargetPosition, .5f);
            wall.GetComponent<BoxCollider>().size = Vector3.one * 12f;
            Physics.SyncTransforms();
            launcher.Tick(.2f);   // 간격 안이라 표적을 그대로 잡고 있다가 발사 직전 검사가 막힌 사선을 거부한다
            Assert.AreEqual(1, launcher.MissilesLaunched, "막힌 사선으로는 쏘지 않는다");
            Assert.AreEqual(1, launcher.ScanCount, "이 틱은 잡고 있던 표적을 썼다");
            Assert.AreEqual(FireBlock.LineBlocked, launcher.FireBlock);
            launcher.Tick(.2f);
            Assert.AreEqual(2, launcher.ScanCount, "거부된 다음 틱에 처음부터 다시 고른다");
            Assert.AreNotSame(nearest, launcher.CurrentTarget);
            Assert.IsNotNull(launcher.CurrentTarget, "가려지지 않은 다른 적을 고른다");
            GC.KeepAlive(visibleSpare);
        }

        [Test]
        public void AnIntervalOfZero_TurnsTheThrottleOff_EvenWithManyCandidates()
        {
            MissileLauncher launcher = Launcher(c => { c.retargetMinCandidates = 0; c.retargetIntervalSeconds = 0f; });
            for (int i = 0; i < 8; i++) EnemyAt(80f + 20f * i);
            for (int tick = 1; tick <= 6; tick++) { launcher.Tick(.05f); Assert.AreEqual(tick, launcher.ScanCount); }
        }

        [Test]
        public void TheDefaults_AreSixtyFourCandidatesAndTwoTenthsOfASecond()
        {
            var cfg = new MissileLauncherConfig();
            Assert.AreEqual(64, cfg.retargetMinCandidates);
            Assert.AreEqual(.2f, cfg.retargetIntervalSeconds);
        }
    }
}
