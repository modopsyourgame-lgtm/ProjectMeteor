using System;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 9차 5단계: 미사일 발사대의 지상 규칙 - 발사대 바닥에서 지표를 따라 잰 거리가 groundDirectRange(300m) 안이고 사선이 트인 지상 적은 레이더 없이 쏘고, 밖은 전력이 들어간 레이더 구역 안일 때만 쏜다.
    /// 쏘지 않을 때의 이유(<see cref="FireBlock"/>)는 탐색이 이미 하는 판정의 결과를 적은 것이다 (레이더 구역 조회만 가장 가까운 걸린 후보 하나에 한 번 더).
    /// 기하: 발사대는 (0, 6000, 0) 지표 위, 적은 발사대에서 앞쪽(+Z)으로 지표를 따라 meters 만큼 떨어진 곳에 선다 (TestWorld.Offset).
    /// </summary>
    public sealed class Phase9GroundRulePlayTests
    {
        TestWorld world;

        [TearDown] public void Cleanup() { world?.Dispose(); world = null; }

        MissileLauncher Launcher(bool powered = true)
        {
            world = TestWorld.Create(c =>
            {
                c.planet.rotationSpeedDeg = 0f;
                foreach (EnemyKind kind in Enum.GetValues(typeof(EnemyKind))) c.enemy.Get(kind).hitPoints = 100000;
            });
            MissileLauncher launcher = world.SpawnMissileLauncher(Vector3.up);
            if (powered) world.PowerUp(launcher);
            return launcher;
        }

        Enemy EnemyAt(EnemyKind kind, float meters)
        {
            Enemy enemy = Enemy.Spawn(world.Gm, kind, world.Planet, world.Offset(Vector3.up, meters, Vector3.forward));
            Assert.IsNotNull(enemy, kind + " " + meters + "m"); world.Track(enemy.gameObject);
            Physics.SyncTransforms();
            return enemy;
        }

        Radar PoweredRadar(Vector3 direction, bool powered = true)
        {
            Radar radar = world.SpawnRadar(direction);
            if (powered) world.PowerUp(radar);
            world.Gm.Detection.Invalidate();
            return radar;
        }

        static double ArcFrom(MissileLauncher launcher, ICombatTarget target)
        {
            CelestialBody body = launcher.Body;
            Assert.IsTrue(TargetSelector.TryGetTroopSurface(target, out CelestialBody targetBody, out Vector3 local));
            Assert.AreSame(body, targetBody);
            return MapMath.SurfaceDistance(body.transform.InverseTransformPoint(launcher.transform.position), local, body.Radius);
        }

        // ── 직사 범위 경계 ─────────────────────────────────────

        [TestCase(EnemyKind.Spider)]
        [TestCase(EnemyKind.Drone)]
        public void WithoutAnyRadar_TheDirectRangeEndsExactlyAtTheConfiguredArcLength_MeasuredAlongTheSurface(EnemyKind kind)
        {
            MissileLauncher launcher = Launcher();
            Enemy enemy = EnemyAt(kind, 250f);
            Vector3 muzzle = launcher.MuzzleWorldPosition;
            double arc = ArcFrom(launcher, enemy);
            Assert.That(arc, Is.EqualTo(250.0).Within(.05), "시험의 전제: 지표 거리 250m");
            MissileLauncherConfig cfg = world.Config.missileLauncher;
            Assert.AreEqual(300f, cfg.groundDirectRange, "기본 직사 범위");

            cfg.groundDirectRange = (float)arc + .001f;
            Assert.IsTrue(TargetSelector.InDefenseRange(launcher, enemy, muzzle), "경계 바로 안쪽(+1mm): 포함");
            cfg.groundDirectRange = (float)arc;
            Assert.IsTrue(TargetSelector.InDefenseRange(launcher, enemy, muzzle) || arc > (float)arc, "경계는 포함한다 (float 반올림으로 double 거리가 조금 크면 그 차이만큼만 밖)");
            cfg.groundDirectRange = (float)arc - .002f;
            Assert.IsFalse(TargetSelector.InDefenseRange(launcher, enemy, muzzle), "경계 바로 바깥쪽(-2mm): 레이더가 없으면 사정 밖");
            cfg.groundDirectRange = 0f;
            Assert.IsFalse(TargetSelector.InDefenseRange(launcher, enemy, muzzle), "직사 범위 0: 예전처럼 레이더만");
        }

        [TestCase(299.9f, true)]
        [TestCase(300.1f, false)]
        public void TheDefaultThreeHundredMetres_SplitsTheTargetsWithoutRadar(float meters, bool inside)
        {
            MissileLauncher launcher = Launcher();
            Enemy enemy = EnemyAt(EnemyKind.Spider, meters);
            Assert.AreEqual(inside, TargetSelector.InDefenseRange(launcher, enemy, launcher.MuzzleWorldPosition), meters + "m");
        }

        [Test]
        public void BeyondTheDirectRange_ItNeedsAPoweredRadarZone_AndFliesTheArc()
        {
            MissileLauncher launcher = Launcher();
            Enemy enemy = EnemyAt(EnemyKind.Spider, 600f);
            Vector3 muzzle = launcher.MuzzleWorldPosition;
            Assert.IsFalse(TargetSelector.InDefenseRange(launcher, enemy, muzzle), "레이더 없음");
            Radar radar = PoweredRadar(world.Offset(Vector3.up, 600f, Vector3.forward), false);
            Assert.IsFalse(TargetSelector.InDefenseRange(launcher, enemy, muzzle), "구역을 덮지만 전력이 없는 레이더");
            world.PowerUp(radar); world.Gm.Detection.Invalidate();
            Assert.IsTrue(TargetSelector.InDefenseRange(launcher, enemy, muzzle), "전력이 들어간 레이더 구역 안");
            Assert.IsTrue(TargetSelector.UsesLoft(launcher, enemy), "300m 밖은 호 비행");
            launcher.Tick(0f);
            Assert.AreEqual(1, launcher.MissilesLaunched);
            Assert.IsTrue(Missile.Active[0].IsSurfaceFlight); Assert.AreEqual(world.Config.missileLauncher.groundFlightSpeed, Missile.Active[0].Speed);
        }

        [Test]
        public void InsideTheDirectRange_TheShotIsADirectOne_AndNeedsNoRadar()
        {
            MissileLauncher launcher = Launcher();
            Enemy enemy = EnemyAt(EnemyKind.Spider, 120f);
            Assert.IsFalse(TargetSelector.UsesLoft(launcher, enemy), "200m 안은 직사");
            Assert.IsTrue(TargetSelector.CanEngage(launcher, enemy, launcher.MuzzleWorldPosition));
            launcher.Tick(0f);
            Assert.AreEqual(1, launcher.MissilesLaunched, "레이더 없이 쏜다");
            Missile missile = Missile.Active[0];
            Assert.IsFalse(missile.IsSurfaceFlight, "직사"); Assert.AreEqual(world.Config.missileLauncher.missileSpeed, missile.Speed);
            Assert.AreSame(enemy, missile.CurrentTarget); Assert.AreEqual(FireBlock.None, launcher.FireBlock);
        }

        [Test]
        public void TheBandBetweenTwoAndThreeHundredMetres_IsDirectWithoutRadar_ButStaysAnArcWhenARadarCoversIt()
        {
            MissileLauncher launcher = Launcher();
            Enemy enemy = EnemyAt(EnemyKind.Spider, 250f);
            Assert.AreEqual(200f, world.Config.missileLauncher.groundLoftMinDistance);
            Assert.IsFalse(TargetSelector.UsesLoft(launcher, enemy), "레이더가 없으면 직사 (시야가 트여야 한다)");
            PoweredRadar(world.Offset(Vector3.up, 250f, Vector3.forward));
            Assert.IsTrue(TargetSelector.UsesLoft(launcher, enemy), "레이더가 덮으면 8차처럼 호 비행 (시야 불필요)");
        }

        // ── 사선 (실제 광선: 건물 · 나무 · 행성 곡률) ──────────────

        [Test]
        public void ABlockedLineWithinTheDirectRange_IsNotShot_UntilTheCoverIsGone()
        {
            MissileLauncher launcher = Launcher();
            Enemy enemy = EnemyAt(EnemyKind.Spider, 100f);
            var wall = new GameObject("Cover between the launcher and the enemy", typeof(BoxCollider));
            world.Track(wall);
            wall.transform.position = Vector3.Lerp(launcher.MuzzleWorldPosition, enemy.TargetPosition, .5f);
            wall.GetComponent<BoxCollider>().size = Vector3.one * 8f;
            Physics.SyncTransforms();
            launcher.Tick(.1f);
            Assert.AreEqual(0, launcher.MissilesLaunched, "엄폐 뒤는 쏘지 않는다");
            Assert.IsNull(launcher.CurrentTarget);
            Assert.AreEqual(FireBlock.LineBlocked, launcher.FireBlock, "이유: 시야 가림");
            wall.SetActive(false); Physics.SyncTransforms();
            launcher.Tick(.1f);
            Assert.AreEqual(1, launcher.MissilesLaunched, "가림이 없어지면 쏜다");
            Assert.AreEqual(FireBlock.None, launcher.FireBlock);
        }

        [Test]
        public void ThePlanetsCurvature_BlocksTheDirectLineAtItsHorizon_EvenInsideThreeHundredMetres()
        {
            MissileLauncher launcher = Launcher();
            float radius = world.Planet.Radius;
            Vector3 muzzle = launcher.MuzzleWorldPosition;
            float eye = (muzzle - world.Planet.Center).magnitude - radius;       // 소켓 높이
            const float spiderCentre = .5f;                                     // 병력 중심 높이 (nav.agentRadius)
            float horizon = Mathf.Sqrt(eye * (2f * radius + eye)) + Mathf.Sqrt(spiderCentre * (2f * radius + spiderCentre));
            Assert.Less(horizon * 1.1f, 300f, "시험의 전제: 지평선(" + horizon.ToString("F1") + "m)이 직사 범위 안쪽에 있다");
            Enemy near = EnemyAt(EnemyKind.Spider, horizon * .8f);
            launcher.Tick(0f);
            Assert.AreEqual(1, launcher.MissilesLaunched, "지평선 안(" + (horizon * .8f).ToString("F0") + "m)은 보인다");
            UnityEngine.Object.DestroyImmediate(near.gameObject);
            foreach (Missile m in Missile.Active.ToArray()) UnityEngine.Object.DestroyImmediate(m.gameObject);
            Enemy far = EnemyAt(EnemyKind.Spider, horizon * 1.1f);
            int launched = launcher.MissilesLaunched;
            launcher.Tick(1f);
            Assert.AreEqual(launched, launcher.MissilesLaunched, "지평선 밖(" + (horizon * 1.1f).ToString("F0") + "m)은 300m 안이어도 곡률에 가린다");
            Assert.AreEqual(FireBlock.LineBlocked, launcher.FireBlock);
            Assert.IsNotNull(far);
        }

        // ── 쏘지 않는 이유 ─────────────────────────────────────

        [Test]
        public void EveryReason_IsRecordedByTheTick_AndClearsWhenTheSituationChanges()
        {
            MissileLauncher launcher = Launcher();
            launcher.Tick(0f);
            Assert.AreEqual(FireBlock.NoTarget, launcher.FireBlock, "후보가 없다");

            Enemy far = EnemyAt(EnemyKind.Spider, 900f);
            launcher.Tick(0f);
            Assert.IsNull(launcher.CurrentTarget); Assert.AreEqual(FireBlock.OutsideRadarZone, launcher.FireBlock, "300m 밖 + 레이더 없음");

            Radar radar = PoweredRadar(world.Offset(Vector3.up, 900f, Vector3.forward), false);
            launcher.Tick(0f);
            Assert.AreEqual(FireBlock.RadarUnpowered, launcher.FireBlock, "구역은 덮지만 레이더에 전력이 없다");

            world.PowerUp(radar); world.Gm.Detection.Invalidate();
            launcher.Tick(0f);
            Assert.AreSame(far, launcher.CurrentTarget); Assert.AreEqual(1, launcher.MissilesLaunched);
            Assert.AreEqual(FireBlock.None, launcher.FireBlock);
        }

        [Test]
        public void NoPower_AndAnEmptyMagazine_AreReportedAheadOfTheOtherReasons()
        {
            MissileLauncher launcher = Launcher(false);
            Enemy near = EnemyAt(EnemyKind.Spider, 100f);
            launcher.Tick(0f);
            Assert.AreEqual(0, launcher.MissilesLaunched); Assert.AreEqual(FireBlock.NoPower, launcher.FireBlock, "전력이 없으면 표적이 있어도 전력 부족");
            Assert.AreSame(near, launcher.CurrentTarget);
            UnityEngine.Object.DestroyImmediate(near.gameObject);
            launcher.Tick(0f);
            Assert.AreEqual(FireBlock.NoPower, launcher.FireBlock, "표적이 없어도 전력 부족이 먼저");

            world.PowerUp(launcher);
            world.Config.missileLauncher.salvoIntervalSeconds = 0f;
            Enemy target = EnemyAt(EnemyKind.Spider, 100f);
            for (int i = 0; i < launcher.TubeCount; i++) launcher.Tick(0f);
            Assert.AreEqual(launcher.TubeCount, launcher.MissilesLaunched); Assert.AreEqual(0, launcher.LoadedTubes);
            launcher.Tick(0f);
            Assert.AreEqual(FireBlock.Reloading, launcher.FireBlock, "표적은 있는데 비었다");
            Assert.IsNotNull(target);
        }

        // ── 소켓별 사선 · 둥지 (독립 검토 반영) ───────────────────

        [Test]
        public void WhenOnlyTheLowSocketsAreHiddenByTheCurvature_TheNextVisibleTubeFires_InTheSameTick()
        {
            // 소켓 높이는 1.85~2.55m 로 달라서 지평선(병력 중심 0.5m)이 소켓마다 다르다. 표적은 소켓 네 개의 평균 위치에서 고르고 발사는 그 소켓에서 사선을 다시 본다.
            // 평균에서는 보이지만 낮은 소켓에서는 곡률에 가리는 거리에서, 막힌 발사관에 매여 발사대 전체가 멈추지 않고 보이는 소켓의 발사관이 쏘는지 본다.
            MissileLauncher launcher = Launcher();
            float radius = world.Planet.Radius;
            float Horizon(Vector3 p) { float h = (p - world.Planet.Center).magnitude - radius; return Mathf.Sqrt(h * (2f * radius + h)) + Mathf.Sqrt(.5f * (2f * radius + .5f)); }
            var horizons = new float[launcher.TubeCount];
            for (int i = 0; i < horizons.Length; i++) horizons[i] = Horizon(launcher.Sockets[i].position);
            float lowest = Mathf.Min(horizons), centre = Horizon(launcher.MuzzleWorldPosition);
            Metric.Log($"[P9S5HORIZON] 소켓별 지평선 {string.Join(" / ", System.Array.ConvertAll(horizons, v => v.ToString("F1")))}m, 평균 위치 {centre:F1}m");
            Assert.Less(lowest + 4f, centre, "시험의 전제: 평균 지평선(" + centre.ToString("F1") + "m)이 가장 낮은 소켓(" + lowest.ToString("F1") + "m)보다 멀다");
            float distance = (lowest + centre) / 2f;
            int expected = -1;
            for (int i = 0; i < horizons.Length; i++) if (horizons[i] > distance) { expected = i; break; }
            Assert.Greater(expected, 0, "시험의 전제: 첫 발사관(0)은 가려지고 그 뒤 어느 발사관은 보인다");
            Enemy enemy = EnemyAt(EnemyKind.Spider, distance);
            launcher.Tick(0f);
            Assert.AreSame(enemy, launcher.CurrentTarget, "평균 위치에서는 보여서 표적이 잡힌다");
            Assert.AreEqual(1, launcher.MissilesLaunched, "가려진 발사관에 매이지 않고 같은 틱에 보이는 발사관이 쏜다");
            Assert.AreEqual(FireBlock.None, launcher.FireBlock);
            Assert.IsFalse(launcher.IsTubeLoaded(expected), "쏜 것은 소켓에서 보이는 첫 발사관");
            for (int i = 0; i < expected; i++) Assert.IsTrue(launcher.IsTubeLoaded(i), "가려진 발사관 " + i + " 은 그대로 장전돼 있다");
            Assert.AreEqual((expected + 1) % launcher.TubeCount, launcher.NextTube, "순서는 쏜 발사관 다음으로 넘어간다");
            Assert.Less(Vector3.Distance(Missile.Active[0].transform.position, launcher.Sockets[expected].position), 1e-3f, "발사 위치 = 쏜 발사관의 소켓");
        }

        [TestCase(150f)]
        [TestCase(250f)]
        public void ANestInsideTheDirectRange_IsShotWithoutRadar_AsADirectShot(float meters)
        {
            // 병력은 소켓 높이에서 약 240m 부터 곡률에 가리지만 둥지는 높아서 200~300m 띠에서도 보인다 (병력 시험으로는 이 띠의 선정 경로를 볼 수 없다)
            MissileLauncher launcher = Launcher();
            Nest nest = Nest.Spawn(world.Gm, world.Planet, world.Offset(Vector3.up, meters, Vector3.forward), 62);
            Assert.IsNotNull(nest); world.Track(nest.gameObject);
            Physics.SyncTransforms();
            Assert.IsFalse(nest.IsDiscovered, "시험의 전제: 발견하지 못한 둥지도 직사 범위 안이면 쏜다");
            launcher.Tick(0f);
            Assert.AreSame(nest, launcher.CurrentTarget, meters + "m");
            Assert.AreEqual(1, launcher.MissilesLaunched, "레이더 없이 쏜다");
            Assert.IsFalse(Missile.Active[0].IsSurfaceFlight, "직사");
            Nest beyond = Nest.Spawn(world.Gm, world.Planet, world.Offset(Vector3.up, 300.1f, Vector3.forward), 63);
            Assert.IsNotNull(beyond); world.Track(beyond.gameObject);
            Assert.IsFalse(TargetSelector.InDefenseRange(launcher, beyond, launcher.MuzzleWorldPosition), "300m 바로 밖의 둥지는 레이더가 없으면 사정 밖");
        }

        [Test]
        public void AnUndiscoveredNestFarAway_MakesNoReason_ButADiscoveredOneDoes()
        {
            // 쏘지 못하는 이유 표시가 아직 발견하지 못한 둥지의 존재를 드러내면 안 된다: 후보가 그것뿐이면 '표적 없음'이다.
            MissileLauncher launcher = Launcher();
            Vector3 where = world.Offset(Vector3.up, 900f, Vector3.forward);
            Nest nest = Nest.Spawn(world.Gm, world.Planet, where, 61);
            Assert.IsNotNull(nest); world.Track(nest.gameObject);
            Assert.IsFalse(nest.IsDiscovered);
            launcher.Tick(0f);
            Assert.AreEqual(FireBlock.NoTarget, launcher.FireBlock, "발견하지 못한 둥지는 이유를 만들지 않는다");
            Radar radar = PoweredRadar(where);
            world.Gm.Detection.Refresh();
            Assert.IsTrue(nest.IsDiscovered, "시험의 전제: 전력이 든 레이더가 덮으면 둥지를 발견한다");
            radar.Break();
            world.Gm.Detection.Invalidate();
            launcher.Tick(0f);
            Assert.IsTrue(launcher.FireBlock == FireBlock.OutsideRadarZone || launcher.FireBlock == FireBlock.RadarUnpowered,
                "발견한 둥지가 구역 밖이면 이유가 보인다: " + launcher.FireBlock);
        }

        [Test]
        public void ARadarThatDoesNotCoverTheCandidate_GivesTheOutsideZoneReason_NotTheUnpoweredOne()
        {
            // 구역을 덮지 않는 레이더(전력 없음)는 '레이더 전력 없음' 이 아니라 '레이더 구역 밖' 이다.
            MissileLauncher launcher = Launcher();
            EnemyAt(EnemyKind.Spider, 900f);
            PoweredRadar(world.Offset(Vector3.up, 4000f, Vector3.back), false);   // 구역 반지름(1,500m)보다 훨씬 먼 곳의 전력 없는 레이더
            launcher.Tick(0f);
            Assert.AreEqual(FireBlock.OutsideRadarZone, launcher.FireBlock);
            PoweredRadar(world.Offset(Vector3.up, 900f, Vector3.forward), false);    // 이제 덮지만 전력이 없는 레이더
            launcher.Tick(0f);
            Assert.AreEqual(FireBlock.RadarUnpowered, launcher.FireBlock);
        }
    }
}
