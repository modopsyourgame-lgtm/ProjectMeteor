using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 9차 4단계: 무기마다 소리가 제자리에서 나는가 - 포탑 · 레이저 · 미사일(발사 · 비행 · 폭발) · 핵(폭심) · 권총 · 적 사격 x 표적 5종(운석 · 지상 적 · 공중 적 · 둥지 · 침공 우주선),
    /// 그리고 소리가 게임 규칙을 바꾸지 않는가(같은 시드의 두 세계가 소리 켬/끔에서 비트 단위로 같은 결과) · 시간 배속에서의 억제.
    /// 소리는 장치 없이도 판정되도록 재생기의 카운터 · 보이스 필드로 본다 (<see cref="Phase9CombatAudioPlayTests"/> 와 같은 방식).
    /// </summary>
    public sealed class Phase9CombatAudioWeaponPlayTests
    {
        TestWorld world;
        CombatAudio audio;
        Transform listener;
        double clock;

        [TearDown]
        public void Cleanup()
        {
            Time.timeScale = 1f;
            world?.Dispose(); world = null; audio = null; listener = null;
        }

        void Create(Action<GameConfig> tweak = null, bool withPlayer = false)
        {
            world = TestWorld.Create(c =>
            {
                c.planet.rotationSpeedDeg = 0;
                c.detection.baseAltitude = 5000; c.detection.maxAltitude = 7500;
                foreach (EnemyKind kind in Enum.GetValues(typeof(EnemyKind))) c.enemy.Get(kind).hitPoints = 10000;
                c.meteors[0].health = c.meteors[1].health = c.meteors[2].health = 10000;
                c.meteors[0].fallSpeed = c.meteors[1].fallSpeed = c.meteors[2].fallSpeed = 0;
                c.invasion.startAltitude = 800; c.invasion.descentSpeed = 1;
                // 간격 제한은 시험이 직접 보는 곳(별도 시험)에서만 켠다: 여기서는 요청 한 번이 소리 한 번이 되도록 끈다
                foreach (CombatSoundConfig s in c.combatAudio.sounds) s.minIntervalSeconds = 0f;
                tweak?.Invoke(c);
            }, withPlayer: withPlayer);
            audio = CombatAudio.Instance;
            Assert.IsNotNull(audio);
            clock = 5000d; audio.SetClock(clock);
            var go = new GameObject("Test AudioListener"); AudioListener component = go.AddComponent<AudioListener>(); world.Track(go);
            go.transform.position = world.SurfacePoint(Vector3.up) + Vector3.up * 30f;
            listener = go.transform;
            audio.UseListener(component);   // 다른 시험이 남긴 리스너가 섞여 있어도 이 리스너가 기준이다
            Assert.IsTrue(audio.HasListener);
        }

        void Advance(double seconds) { clock += seconds; audio.SetClock(clock); }

        Building Defense(BuildingKind kind)
        {
            Building building = world.SpawnBuilding(kind, Vector3.up);
            world.PowerUp(building);
            if (kind == BuildingKind.MissileLauncher) world.PowerUp(world.SpawnRadar(world.Offset(Vector3.up, 100, Vector3.left)));
            return building;
        }

        static Vector3 Origin(Building building) => building is Turret turret ? turret.MuzzleWorldPosition :
            building is Laser laser ? laser.EmitterWorldPosition : ((MissileLauncher)building).MuzzleWorldPosition;

        void Center(ICombatTarget target, Vector3 point)
        {
            Physics.SyncTransforms();
            ((Component)target).transform.position += point - target.TargetPosition;
            Physics.SyncTransforms();
            Assert.Less(Vector3.Distance(point, target.TargetPosition), .002f);
        }

        ICombatTarget Place(CombatTargetKind kind, Vector3 point)
        {
            ICombatTarget target;
            switch (kind)
            {
                case CombatTargetKind.Meteor: return world.SpawnMeteor(MeteorSize.Large, point);
                case CombatTargetKind.GroundEnemy: target = Enemy.Spawn(world.Gm, EnemyKind.Spider, world.Planet, Vector3.up); break;
                case CombatTargetKind.AirEnemy: target = Enemy.Spawn(world.Gm, EnemyKind.Drone, world.Planet, Vector3.up); break;
                case CombatTargetKind.Nest: target = Nest.Spawn(world.Gm, world.Planet, Vector3.up, 7); break;
                default: target = InvasionShip.Spawn(world.Gm, world.Planet, world.Offset(Vector3.up, 200, Vector3.right), 0, 0); break;
            }
            Assert.IsNotNull(target, kind.ToString());
            world.Track(((Component)target).gameObject);
            Center(target, point);
            return target;
        }

        Vector3 SpotFor(Building defense, CombatTargetKind kind)
        {
            Vector3 origin = Origin(defense);
            switch (kind)
            {
                case CombatTargetKind.Meteor: return origin + Vector3.forward * 10 + Vector3.up * 40;
                case CombatTargetKind.GroundEnemy: return origin + Vector3.forward * 30 + Vector3.up * 20;
                case CombatTargetKind.AirEnemy: return origin + Vector3.forward * 30 + Vector3.up * 30;
                case CombatTargetKind.Nest: return origin + Vector3.forward * 60 + Vector3.up * 10;
                default: return origin + Vector3.forward * 50 + Vector3.up * 100;
            }
        }

        static readonly CombatTargetKind[] Kinds = { CombatTargetKind.Meteor, CombatTargetKind.GroundEnemy, CombatTargetKind.AirEnemy, CombatTargetKind.Nest, CombatTargetKind.InvasionShip };

        // ── 포탑 ────────────────────────────────────────

        [TestCase(CombatTargetKind.Meteor)]
        [TestCase(CombatTargetKind.GroundEnemy)]
        [TestCase(CombatTargetKind.AirEnemy)]
        [TestCase(CombatTargetKind.Nest)]
        [TestCase(CombatTargetKind.InvasionShip)]
        public void ATurretHit_PlaysTheBulletHitAtTheStruckPlace_OnlyWhenTheTargetReallyLostHealth(CombatTargetKind kind)
        {
            Create();
            Turret turret = (Turret)Defense(BuildingKind.Turret);
            ICombatTarget target = Place(kind, SpotFor(turret, kind));
            listener.position = target.TargetPosition + Vector3.right * 12f;
            float before = target.Health;
            turret.Tick(1f);
            Assert.AreSame(target, turret.CurrentTarget, "시험의 전제: 이 표적을 골랐다");
            Assert.AreEqual(1, turret.ShotsFired, "시험의 전제: 한 발 쐈다");
            bool lostHealth = target.Health < before;
            Assert.IsTrue(lostHealth, kind + ": 시험의 전제 - 포탑 피해가 들어갔다 (하강 중인 침공선 포함)");
            Assert.AreEqual(1, audio.Played(CombatSound.BulletHit), kind + ": 체력이 줄었으니 명중음 한 번");
            AudioSource voice = audio.LastOneShot(CombatSound.BulletHit);
            Assert.AreSame(world.Catalog.bulletHit, voice.clip);
            Assert.AreEqual(0f, Vector3.Distance(target.TargetPosition, voice.transform.position), .01f, kind + ": 맞은 자리(표적 위치)에서 난다");
            Assert.AreEqual(1f, voice.spatialBlend); Assert.AreEqual(0f, voice.dopplerLevel);
            Assert.AreEqual(0, audio.Requested(CombatSound.BulletWhiz), "탄의 끝에서 12m 떨어진 리스너에는 스침 소리가 없다 (스침 판정은 아래 별도 시험)");
        }

        [Test]
        public void ATurretShotThatDoesNoDamage_PlaysNoHitSound_WhileTheFiringLoopStillStarts()
        {
            Create(c => c.turret.damage = 0f);
            Turret turret = (Turret)Defense(BuildingKind.Turret);
            ICombatTarget target = Place(CombatTargetKind.GroundEnemy, SpotFor(turret, CombatTargetKind.GroundEnemy));
            listener.position = target.TargetPosition + Vector3.right * 12f;
            float before = target.Health;
            turret.Tick(1f);
            Assert.AreEqual(1, turret.ShotsFired); Assert.AreEqual(before, target.Health);
            Assert.AreEqual(0, audio.Requested(CombatSound.BulletHit), "피해 0 이면 명중음을 요청하지도 않는다");
            Assert.Greater(turret.AudioBurstUntil, clock, "쏜 것은 쐈으니 연사 루프는 켜진다");
            audio.Tick(.016f);
            Assert.AreEqual(1, audio.ActiveLoops(CombatSound.TurretBurst));
        }

        [Test]
        public void ATurretShotThatPassesNearTheListener_WhizzesAtThePassingPoint_ButNotOneFiredRightNextToIt()
        {
            Create();
            Turret turret = (Turret)Defense(BuildingKind.Turret);
            Vector3 origin = Origin(turret);
            ICombatTarget target = Place(CombatTargetKind.GroundEnemy, origin + Vector3.forward * 100f + Vector3.up * 5f);
            // 리스너를 탄 경로 곁(포구에서 50m 앞, 경로에서 4m 옆)에 둔다
            listener.position = origin + Vector3.forward * 50f + Vector3.up * 2.5f + Vector3.right * 2f;   // 조준 오차(최대 5도 = 50m 앞에서 4m)를 감안해 경로에서 2m 옆
            turret.Tick(1f);
            Assert.AreEqual(1, turret.ShotsFired);
            Assert.AreEqual(1, audio.Played(CombatSound.BulletWhiz), "경로에서 6m 안, 쏜 자리에서 8m 이상 떨어진 리스너");
            Assert.Less(Vector3.Distance(audio.LastOneShot(CombatSound.BulletWhiz).transform.position, listener.position), 6f);
            // 쏜 자리 바로 곁에 서 있으면(8m 미만) 울리지 않는다
            Advance(1);
            listener.position = origin + Vector3.forward * 3f + Vector3.up * .5f;
            int before = audio.Requested(CombatSound.BulletWhiz);
            turret.Tick(1f); turret.Tick(1f);
            Assert.GreaterOrEqual(turret.ShotsFired, 2);
            Assert.AreEqual(before, audio.Requested(CombatSound.BulletWhiz), "쏜 사람 곁에서는 매 발 울리지 않는다");
        }

        // ── 레이저 ──────────────────────────────────────

        [TestCase(CombatTargetKind.Meteor)]
        [TestCase(CombatTargetKind.GroundEnemy)]
        [TestCase(CombatTargetKind.AirEnemy)]
        [TestCase(CombatTargetKind.Nest)]
        [TestCase(CombatTargetKind.InvasionShip)]
        public void ALaserHit_PlaysTheCrackleAtTheBeamEnd_AtTheSparkInterval_ForEveryTargetKind(CombatTargetKind kind)
        {
            Create(c => c.laser.range = 2000);
            Laser laser = (Laser)Defense(BuildingKind.Laser);
            ICombatTarget target = Place(kind, SpotFor(laser, kind));
            listener.position = target.TargetPosition + Vector3.right * 15f;
            laser.Tick(.01f);
            Assert.IsTrue(laser.BeamActive, kind + ": 시험의 전제 - 빔이 켜졌다");
            Assert.AreEqual(1, audio.Played(CombatSound.LaserHit), kind + ": 첫 틱에 지직 한 번 (스파크 간격이 0 에서 시작)");
            AudioSource voice = audio.LastOneShot(CombatSound.LaserHit);
            Assert.AreEqual(0f, Vector3.Distance(target.TargetPosition, voice.transform.position), .01f, "빔 끝(맞은 자리)에서 난다");
            Assert.IsTrue(voice.clip == world.Catalog.laserHit || voice.clip == world.Catalog.laserHitB, "소리-1단계: 레이저 명중은 두 소리(LaserHit · LaserHitB) 중 하나가 무작위로 난다");
            // 스파크 간격(0.1초) 안의 틱에서는 더 나지 않고, 간격이 지나면 다시 난다
            laser.Tick(.04f); laser.Tick(.04f);
            Assert.AreEqual(1, audio.Played(CombatSound.LaserHit), "0.08초: 아직 간격 안");
            Advance(1);
            laser.Tick(.05f);
            Assert.AreEqual(2, audio.Played(CombatSound.LaserHit), "간격이 지난 틱에서 한 번 더");
        }

        [Test]
        public void ALaserThatDoesNoDamage_PlaysNoCrackle_ButItsBeamHumLoopStillRuns()
        {
            Create(c => { c.laser.range = 2000; c.laser.damagePerSecond = 0f; });
            Laser laser = (Laser)Defense(BuildingKind.Laser);
            ICombatTarget target = Place(CombatTargetKind.Meteor, SpotFor(laser, CombatTargetKind.Meteor));
            listener.position = target.TargetPosition + Vector3.right * 15f;
            laser.Tick(.1f);
            Assert.IsTrue(laser.BeamActive);
            Assert.AreEqual(0, audio.Requested(CombatSound.LaserHit));
            for (int i = 0; i < 8; i++) audio.Tick(.016f);
            Assert.AreEqual(1, audio.ActiveLoops(CombatSound.LaserBeam), "빔이 켜져 있는 동안은 웅웅 루프");
        }

        // ── 미사일 ──────────────────────────────────────

        [Test]
        public void AMissileLaunch_PlaysTheLaunchSoundAtTheSocket_AndTheFlightLoopFollowsTheMissile_UntilItBursts()
        {
            Create();
            MissileLauncher launcher = (MissileLauncher)Defense(BuildingKind.MissileLauncher);
            ICombatTarget target = Place(CombatTargetKind.Meteor, SpotFor(launcher, CombatTargetKind.Meteor));
            listener.position = Origin(launcher) + Vector3.right * 20f;
            launcher.Tick(1f);
            Assert.AreEqual(1, launcher.MissilesLaunched); Assert.AreEqual(1, Missile.Active.Count);
            Missile missile = Missile.Active[0];
            Assert.AreEqual(1, audio.Played(CombatSound.MissileLaunch));
            AudioSource launch = audio.LastOneShot(CombatSound.MissileLaunch);
            Assert.AreSame(world.Catalog.missileLaunch, launch.clip);
            Assert.AreEqual(0f, Vector3.Distance(missile.transform.position, launch.transform.position), .01f, "발사음은 미사일이 나온 소켓 위치");
            Assert.That(launch.pitch, Is.InRange(.9f, 1.1f), "미사일 발사는 보통 음높이");
            for (int i = 0; i < 8; i++) audio.Tick(.016f);
            Assert.AreEqual(1, audio.ActiveLoops(CombatSound.MissileFlight), "나는 동안 비행 루프");
            // 날려서 맞히면 맞은 자리의 폭발음 한 번, 루프는 끝난다
            for (int i = 0; i < 300 && missile != null && missile.Outcome == MissileOutcome.Flying; i++) missile.Step(.02f);
            Assert.AreEqual(MissileOutcome.Hit, missile.Outcome);
            Assert.AreEqual(1, audio.Played(CombatSound.MissileExplosion), "명중 폭발음 한 번");
            Assert.AreEqual(0f, Vector3.Distance(missile.HitPoint, audio.LastOneShot(CombatSound.MissileExplosion).transform.position), .01f, "맞은 자리(HitPoint)에서 난다");
            for (int i = 0; i < 10; i++) audio.Tick(.016f);
            Assert.AreEqual(0, audio.ActiveLoops(CombatSound.MissileFlight), "맞고 나면 비행 루프는 줄어 끝난다");
        }

        [Test]
        public void ABlockedMissileStillBurstsWithItsSoundAtTheObstruction_AndDoesNoDamage()
        {
            Create(c => { c.missileLauncher.missileSpeed = 1000; c.missileLauncher.damage = 5; });
            Turret owner = world.SpawnTurret(Vector3.up);
            Vector3 origin = owner.transform.position + Vector3.up * 30;
            ICombatTarget target = Place(CombatTargetKind.GroundEnemy, origin + Vector3.forward * 50);
            var wall = new GameObject("Physical test wall"); world.Track(wall);
            wall.transform.SetParent(owner.transform, false); wall.transform.position = origin + Vector3.forward * 5;
            wall.AddComponent<BoxCollider>().size = Vector3.one * 3;
            listener.position = origin + Vector3.right * 10f;
            var go = new GameObject("Blocked test missile"); world.Track(go); go.transform.position = origin;
            Missile blocked = go.AddComponent<Missile>();
            blocked.InitCombat(target, (target.TargetPosition - origin).normalized, world.Config.missileLauncher, null);
            float health = target.Health;
            blocked.Step(.1f);
            Assert.AreEqual(MissileOutcome.Blocked, blocked.Outcome);
            Assert.AreEqual(health, target.Health, "막힌 미사일은 피해가 없다 (규칙 그대로)");
            Assert.AreEqual(1, audio.Played(CombatSound.MissileExplosion), "그래도 부딪혀 터지는 소리는 난다");
            Assert.AreEqual(0f, Vector3.Distance(blocked.HitPoint, audio.LastOneShot(CombatSound.MissileExplosion).transform.position), .01f);
        }

        [TestCase(CombatTargetKind.Meteor)]
        [TestCase(CombatTargetKind.GroundEnemy)]
        [TestCase(CombatTargetKind.AirEnemy)]
        [TestCase(CombatTargetKind.Nest)]
        [TestCase(CombatTargetKind.InvasionShip)]
        public void AMissileThatReachesAnyTargetKind_BurstsWithItsSoundWhereItLanded(CombatTargetKind kind)
        {
            Create(c => { c.missileLauncher.missileSpeed = 1000; c.missileLauncher.damage = 5; });
            Turret owner = world.SpawnTurret(Vector3.up);
            Vector3 origin = owner.transform.position + Vector3.up * 40;
            ICombatTarget target = Place(kind, origin + Vector3.forward * 60 + Vector3.up * 10);
            listener.position = origin + Vector3.right * 15f;
            var go = new GameObject("Test missile"); world.Track(go); go.transform.position = origin;
            Missile missile = go.AddComponent<Missile>();
            missile.InitCombat(target, (target.TargetPosition - origin).normalized, world.Config.missileLauncher, owner.transform);
            for (int i = 0; i < 100 && missile.Outcome == MissileOutcome.Flying; i++) missile.Step(.02f);
            Assert.AreEqual(MissileOutcome.Hit, missile.Outcome, kind.ToString());
            Assert.AreEqual(1, audio.Played(CombatSound.MissileExplosion), kind + ": 폭발음 한 번");
            Assert.AreEqual(0f, Vector3.Distance(missile.HitPoint, audio.LastOneShot(CombatSound.MissileExplosion).transform.position), .01f);
        }

        [Test]
        public void ANuclearSilosLaunch_UsesTheMissileLaunchSoundAtALowerPitch()
        {
            Create();
            world.SetFunds(0, 5000);
            NukeSilo silo = (NukeSilo)world.SpawnBuilding(BuildingKind.NukeSilo, Vector3.up);
            world.PowerUp(silo);
            listener.position = silo.transform.position + Vector3.up * 20f + Vector3.right * 10f;
            Assert.IsTrue(silo.TryOrderStrike(world.Planet, Vector3.forward, out string reason), reason);
            silo.Tick(world.Config.nuke.warningSeconds + 1f);
            Assert.AreEqual(1, silo.LaunchCount, "시험의 전제: 발사됐다");
            Assert.AreEqual(1, audio.Played(CombatSound.MissileLaunch), "핵 사일로도 발사음");
            float pitch = world.Config.combatAudio.siloLaunchPitch;
            Assert.AreEqual(.6f, pitch, "기본값");
            Assert.That(audio.LastOneShot(CombatSound.MissileLaunch).pitch, Is.InRange(pitch * .95f - .001f, pitch * 1.05f + .001f), "낮은 음높이(설정값 배, 지터 포함)");
        }

        [TestCase(CombatTargetKind.GroundEnemy)]
        [TestCase(CombatTargetKind.AirEnemy)]
        [TestCase(CombatTargetKind.Nest)]
        public void AMissileArrivingOverTheSurface_BurstsWithItsSoundAtTheTarget(CombatTargetKind kind)
        {
            Create(c => c.missileLauncher.damage = 5);
            Turret owner = world.SpawnTurret(Vector3.up);
            Vector3 direction = world.Offset(Vector3.up, 300, Vector3.forward);
            ICombatTarget target = Place(kind, world.SurfacePoint(direction) + direction.normalized * 1.5f);
            listener.position = target.TargetPosition + Vector3.right * 15f;
            var go = new GameObject("Test missile"); world.Track(go); go.transform.position = owner.transform.position + owner.transform.up * 3f;
            Missile missile = go.AddComponent<Missile>();
            missile.InitCombat(target, owner.transform.up, world.Config.missileLauncher, owner.transform);
            missile.BeginGroundApproach(world.Planet, world.Config.missileLauncher);
            Assert.IsTrue(missile.IsSurfaceFlight, "시험의 전제: 지표를 따라 날아가는 경로");
            for (int i = 0; i < 2000 && missile.Outcome == MissileOutcome.Flying; i++) missile.Step(.02f);
            Assert.AreEqual(MissileOutcome.Hit, missile.Outcome, kind.ToString());
            Assert.AreEqual(1, audio.Played(CombatSound.MissileExplosion), kind + ": 도착 폭발음 한 번");
            Assert.AreEqual(0f, Vector3.Distance(missile.HitPoint, audio.LastOneShot(CombatSound.MissileExplosion).transform.position), .01f, "도착한 자리에서 난다");
        }

        // ── 핵 폭심 ─────────────────────────────────────

        [Test]
        public void TheNuclearBlast_IsAThreeDimensionalSoundAtTheBurstCenter_DelayedByDistance_AndKeepsTheOldCounters()
        {
            Create();
            NukeEffects fx = NukeEffects.Instance;
            Assert.IsNotNull(fx);
            Camera cam = world.CreateCamera(); cam.transform.position = listener.position;   // 소리 지연은 주 카메라까지의 거리로 정한다 (기존 규칙)
            Vector3 center = listener.position + Vector3.forward * 1020f;   // 340m/s 로 3초 늦게 닿는 거리
            fx.Burst(center);
            Assert.AreEqual(0, fx.ExplosionSounds); Assert.AreEqual(0, audio.Requested(CombatSound.NukeBlast), "아직 소리가 닿지 않았다");
            fx.Tick(2.9f);
            Assert.AreEqual(0, fx.ExplosionSounds, "2.9초: 아직");
            fx.Tick(.2f);
            Assert.AreEqual(1, fx.ExplosionSounds, "3초 뒤에 한 번 (기존 카운터와 지연이 그대로)"); Assert.AreEqual(3.1f, fx.LastSoundAge, .01f);
            Assert.AreEqual(1, audio.Played(CombatSound.NukeBlast));
            AudioSource voice = audio.LastOneShot(CombatSound.NukeBlast);
            Assert.AreSame(world.Catalog.nukeExplosion, voice.clip);
            Assert.AreEqual(0f, Vector3.Distance(center, voice.transform.position), .01f, "폭심에서 난다");
            Assert.AreEqual(1f, voice.spatialBlend, "3D 로 바뀌었다 (예전에는 2D)"); Assert.AreEqual(0f, voice.dopplerLevel);
            Assert.AreEqual(world.Config.nukeFx.explosionVolume, voice.volume, 1e-5f, "음량 = 기존 explosionVolume (설정 음량 1 x 사용자 음량 1)");
            Assert.AreEqual(300f, voice.minDistance); Assert.AreEqual(3200f, voice.maxDistance);
            Assert.IsNotNull(fx.Siren); Assert.AreEqual(0f, fx.Siren.spatialBlend, "사이렌은 예전처럼 2D 전역");
        }

        /// <summary>본부를 파괴하는 핵: 폭발은 게임 중에 일어났고 소리만 전달 지연 뒤에 닿는다. 예전 2D 소리는 게임이 끝나도 났으므로 3D 로 바꾸면서 잃으면 안 된다. 다른 소리는 끝난 게임에서 나지 않는다.</summary>
        [Test]
        public void TheNuclearBlast_StillSounds_WhenTheGameEndsBeforeItsSoundArrives()
        {
            Create();
            NukeEffects fx = NukeEffects.Instance;
            Camera cam = world.CreateCamera(); cam.transform.position = listener.position;
            fx.Burst(listener.position + Vector3.forward * 300f);
            Assert.AreEqual(0, audio.Requested(CombatSound.NukeBlast), "시험의 전제: 소리가 아직 닿지 않았다");
            world.Gm.EndGame(GameOverReason.HeadquartersDestroyed);
            fx.Tick(1f);
            Assert.AreEqual(1, audio.Played(CombatSound.NukeBlast), "게임 중에 터진 폭발의 소리는 끝난 뒤에도 닿는다");
            Assert.AreEqual(0, audio.Ignored(CombatSound.NukeBlast));
            Assert.IsFalse(audio.Play(CombatSound.MissileExplosion, listener.position + Vector3.right * 10f), "다른 소리는 끝난 게임에서 나지 않는다");
            Assert.AreEqual(1, audio.Ignored(CombatSound.MissileExplosion));
        }

        [Test]
        public void TheNuclearBlastSound_ComesFromTheTurnedBurstCenter_WhenThePlanetTurnsDuringTheDelay()
        {
            Create(c => c.planet.rotationSpeedDeg = .8f);
            NukeEffects fx = NukeEffects.Instance;
            Camera cam = world.CreateCamera(); cam.transform.position = listener.position;
            Vector3 center = listener.position + Vector3.forward * 1020f;   // 3초 늦게 닿는 거리
            Vector3 local = world.Planet.transform.InverseTransformPoint(center);
            fx.Burst(center);
            world.Planet.Step(3f);
            Vector3 turned = world.Planet.transform.TransformPoint(local);
            Assert.Greater(Vector3.Distance(center, turned), 50f, "시험의 전제: 지연 동안 폭심 자리가 움직였다");
            fx.Tick(3.1f);
            Assert.AreEqual(1, audio.Played(CombatSound.NukeBlast)); Assert.AreEqual(0, audio.CulledFar(CombatSound.NukeBlast));
            Assert.AreEqual(0f, Vector3.Distance(turned, audio.LastOneShot(CombatSound.NukeBlast).transform.position), .01f, "구름처럼 천체를 따라간 폭심에서 난다");
        }

        [Test]
        public void TheNuclearBlast_BeyondItsMaximumAudibleDistance_IsStillCountedButMakesNoSound()
        {
            Create();
            NukeEffects fx = NukeEffects.Instance;
            Camera cam = world.CreateCamera(); cam.transform.position = listener.position;
            fx.Burst(listener.position + Vector3.forward * 3300f);   // 3200m 밖
            fx.Tick(9f);
            Assert.AreEqual(1, fx.ExplosionSounds, "규칙(기존 카운터)은 그대로"); Assert.AreEqual(1, audio.Requested(CombatSound.NukeBlast));
            Assert.AreEqual(1, audio.CulledFar(CombatSound.NukeBlast)); Assert.AreEqual(0, audio.Played(CombatSound.NukeBlast));
        }

        [Test]
        public void TheNuclearBlast_FallsBackToTheOldTwoDimensionalSound_WhenTheCombatAudioPlayerIsMissing()
        {
            Create();
            NukeEffects fx = NukeEffects.Instance;
            // 재생기가 없는 환경(에디터 도구 등)을 흉내: 컴포넌트를 지우면 예전 2D 경로가 소리를 만든다 (카운터와 지연은 같다)
            UnityEngine.Object.DestroyImmediate(audio);
            Assert.IsNull(CombatAudio.Instance);
            Camera cam = world.CreateCamera(); cam.transform.position = listener.position;
            fx.Burst(listener.position + Vector3.forward * 340f);
            Assert.DoesNotThrow(() => fx.Tick(1.2f));
            Assert.AreEqual(1, fx.ExplosionSounds, "재생기가 없어도 기존 카운터와 지연(1초)은 그대로");
            LogAssert.NoUnexpectedReceived();
        }

        // ── 권총 ────────────────────────────────────────

        [Test]
        public void ThePistolShot_PlaysFromThePoolAtTheMuzzle_AndAddsNoAudioSourceToThePlayer()
        {
            Create(withPlayer: false);
            PlayerController player = world.SpawnPlayer(Vector3.up);
            PistolWeapon gun = player.GetComponent<PistolWeapon>();
            listener.position = player.transform.position + Vector3.up * 2f;
            Assert.IsNull(gun.GetComponent<AudioSource>());
            Vector3 eye = player.transform.position + player.transform.up * world.Config.player.eyeHeight;
            Ray ray = new Ray(eye, player.transform.forward);
            gun.Fire(ray);
            Assert.AreEqual(1, audio.Played(CombatSound.PistolShot), "발사음 한 번");
            AudioSource voice = audio.LastOneShot(CombatSound.PistolShot);
            Assert.AreSame(world.Catalog.pistolShot, voice.clip);
            Assert.AreEqual(0f, Vector3.Distance(gun.TracerStart(ray), voice.transform.position), .01f, "총구(예광 시작점)에서 난다");
            Assert.IsNull(gun.GetComponent<AudioSource>(), "발사음 때문에 플레이어 오브젝트에 AudioSource 를 붙이지 않는다 (기존 명중 · 처치음 규칙 그대로)");
            Assert.AreEqual(0, audio.Requested(CombatSound.BulletWhiz), "내 총알은 스침 소리를 만들지 않는다");
        }

        [Test]
        public void ThePistolsOwnHitAndKillSounds_StayAsTheyWere_ScaledOnlyByTheEffectsVolume()
        {
            Create(withPlayer: false);
            PlayerController player = world.SpawnPlayer(Vector3.up);
            PistolWeapon gun = player.GetComponent<PistolWeapon>();
            Enemy spider = Enemy.Spawn(world.Gm, EnemyKind.Spider, world.Planet, Vector3.forward);
            Ray ray = new Ray(spider.TargetPosition + Vector3.forward * 30f, -Vector3.forward);
            Assert.IsTrue(gun.Fire(ray));
            AudioSource own = gun.GetComponent<AudioSource>();
            Assert.IsNotNull(own, "체력이 줄면 기존처럼 플레이어에 명중음 소스가 생긴다");
            Assert.AreSame(world.Catalog.pistolHit, own.clip); Assert.AreEqual(0f, own.spatialBlend, "기존 소리는 2D 그대로");
            Assert.AreEqual(world.Config.shotFeedback.soundVolume, own.volume, 1e-5f);
            CombatAudio.SetUserVolume(.5f);
            Assert.IsTrue(gun.Fire(ray));
            Assert.AreEqual(world.Config.shotFeedback.soundVolume * .5f, own.volume, 1e-5f, "효과음 음량이 기존 명중음에도 곱해진다");
        }

        // ── 적 사격 ─────────────────────────────────────

        [TestCase(EnemyKind.Robot, true)]
        [TestCase(EnemyKind.Drone, true)]
        [TestCase(EnemyKind.Spider, false)]
        [TestCase(EnemyKind.Insect, false)]
        public void OnlyTheRangedEnemies_ShootWithASoundAtTheirOwnPlace(EnemyKind kind, bool ranged)
        {
            Create();
            Headquarters hq = world.SpawnHeadquarters(Vector3.up);
            Enemy enemy = Enemy.Spawn(world.Gm, kind, world.Planet, world.Offset(Vector3.up, 25, Vector3.forward));
            Assert.IsNotNull(enemy); world.Track(enemy.gameObject);
            listener.position = enemy.TargetPosition + Vector3.right * 10f;
            for (int i = 0; i < 400 && enemy.AttackCount == 0; i++) enemy.SimStep(.1f);
            Assert.Greater(enemy.AttackCount, 0, "시험의 전제: 공격했다 (" + kind + ")");
            if (ranged)
            {
                Assert.GreaterOrEqual(audio.Played(CombatSound.EnemyShot), 1, kind + ": 원거리는 사격음");
                AudioSource shot = audio.LastOneShot(CombatSound.EnemyShot);
                Assert.AreSame(world.Catalog.enemyShot, shot.clip);
                Assert.AreEqual(0f, Vector3.Distance(enemy.TargetPosition, shot.transform.position), .01f, kind + ": 쏜 자리에서 난다 (맞은 쪽이 아니라)");
            }
            else Assert.AreEqual(0, audio.Requested(CombatSound.EnemyShot), kind + ": 근접은 사격음 요청도 없다");
            Assert.IsNotNull(hq);
        }

        [TestCase(EnemyKind.Robot)]
        [TestCase(EnemyKind.Drone)]
        public void ARangedEnemysShot_WhizzesPastAListenerBesideItsPath_AndNotOneFarAway(EnemyKind kind)
        {
            Create();
            Headquarters hq = world.SpawnHeadquarters(Vector3.up);
            Enemy enemy = Enemy.Spawn(world.Gm, kind, world.Planet, world.Offset(Vector3.up, 60, Vector3.forward));
            Assert.IsNotNull(enemy); world.Track(enemy.gameObject);
            listener.position = world.SurfacePoint(Vector3.down);   // 멀리: 사격음도 스침도 없다
            for (int i = 0; i < 1000 && enemy.AttackCount == 0; i++) enemy.SimStep(.1f);
            Assert.Greater(enemy.AttackCount, 0, "시험의 전제: 공격했다");
            Assert.AreEqual(0, audio.Requested(CombatSound.BulletWhiz), "곁에 없으면 스침 소리 없음");
            // 궤적 곁으로 옮겨 다음 발을 기다린다. 쏜 자리에서 whizMinTravel 이상 떨어진 곳이라야 한다.
            Vector3 from = enemy.TargetPosition, to = hq.GetComponentInChildren<Collider>().bounds.center;
            Assert.Greater(Vector3.Distance(from, to), 14f, "시험의 전제: 지나간 점이 쏜 자리에서 8m 이상");
            listener.position = Vector3.Lerp(from, to, .6f) + hq.transform.up * 3f;
            int attacks = enemy.AttackCount;
            for (int i = 0; i < 400 && enemy.AttackCount == attacks; i++) enemy.SimStep(.1f);
            Assert.Greater(enemy.AttackCount, attacks, "시험의 전제: 다음 발을 쐈다");
            Assert.GreaterOrEqual(audio.Played(CombatSound.BulletWhiz), 1, kind + ": 궤적 곁에서는 스침 소리");
            Assert.AreSame(world.Catalog.bulletWhiz, audio.LastOneShot(CombatSound.BulletWhiz).clip);
            Assert.LessOrEqual(Vector3.Distance(listener.position, audio.LastOneShot(CombatSound.BulletWhiz).transform.position), world.Config.combatAudio.whizDistance, "지나간 점은 판정 거리 안");
        }

        // ── 소리가 규칙을 바꾸지 않는다 ────────────────────

        string RunScenario(bool soundEnabled, out int shots, out float meteorHealth, out string randomState)
        {
            UnityEngine.Random.InitState(20261105);
            Create(c => { c.combatAudio.enabled = soundEnabled; c.turret.fireRate = 20f; });
            Turret a = world.SpawnTurret(Vector3.up);
            Laser laser = world.SpawnLaser(world.Offset(Vector3.up, 30, Vector3.right));
            MissileLauncher launcher = world.SpawnMissileLauncher(world.Offset(Vector3.up, 30, Vector3.left));
            world.PowerUp(a, laser, launcher);
            world.PowerUp((Radar)world.SpawnBuilding(BuildingKind.Radar, world.Offset(Vector3.up, 65, Vector3.left)));
            Meteor meteor = world.SpawnMeteor(MeteorSize.Large, Origin(a) + Vector3.forward * 20 + Vector3.up * 60);
            Enemy spider = Enemy.Spawn(world.Gm, EnemyKind.Spider, world.Planet, Vector3.up); world.Track(spider.gameObject); Center(spider, Origin(a) + Vector3.forward * 40 + Vector3.up * 5);
            listener.position = Origin(a) + Vector3.right * 15f;
            for (int i = 0; i < 240; i++)
            {
                a.Tick(1f / 60f); laser.Tick(1f / 60f); launcher.Tick(1f / 60f);
                for (int m = Missile.Active.Count - 1; m >= 0; m--) Missile.Active[m].Step(1f / 60f);
                audio.Tick(1f / 60f);
                Advance(1f / 60f);
            }
            shots = a.ShotsFired;
            meteorHealth = meteor.Health;
            randomState = JsonUtility.ToJson(UnityEngine.Random.state);
            string summary = a.ShotsFired + "|" + laser.TotalDamageDealt.ToString("R") + "|" + launcher.MissilesLaunched + "|" + meteor.Health.ToString("R") + "|" + spider.Health.ToString("R");
            if (soundEnabled) Assert.Greater(audio.Played(CombatSound.BulletHit) + audio.Played(CombatSound.LaserHit) + audio.Played(CombatSound.MissileLaunch), 0, "시험의 전제: 소리 켠 쪽은 실제로 소리를 냈다");
            else Assert.AreEqual(0, audio.Played(CombatSound.BulletHit) + audio.Played(CombatSound.LaserHit) + audio.Played(CombatSound.MissileLaunch) + audio.ActiveLoops(), "소리 끈 쪽은 아무것도 내지 않는다");
            return summary;
        }

        [Test]
        public void TheSoundNeverChangesTheRules_SameSeedGivesTheSameOutcomeAndTheSameUnityRandomState_WithSoundOnOrOff()
        {
            string on = RunScenario(true, out int shotsOn, out float healthOn, out string randomOn);
            world.Dispose(); world = null;
            string off = RunScenario(false, out int shotsOff, out float healthOff, out string randomOff);
            Assert.Greater(shotsOn, 20, "시험의 전제: 포탑이 충분히 쏘았다");
            Assert.AreEqual(off, on, "발사 수 · 레이저 누적 피해 · 발사대 · 운석과 적의 체력이 소리 켬/끔에서 비트 단위로 같다");
            Assert.AreEqual(randomOff, randomOn, "소리는 UnityEngine.Random 의 수열을 한 번도 건드리지 않는다 (게임 무작위가 달라지면 같은 시드의 두 세계 비교 시험이 깨진다)");
            Assert.AreEqual(shotsOff, shotsOn); Assert.AreEqual(healthOff, healthOn);
        }

        // ── 시간 배속 ───────────────────────────────────

        [TestCase(1)]
        [TestCase(8)]
        [TestCase(64)]
        public void UnderTimeMultipliers_OneShotSoundsFollowTheCosmeticRule_WhileTheFiringLoopNeverFlickers(int multiplier)
        {
            Create(c => { c.turret.fireRate = 600f; c.meteors[2].health = 1e6f; c.meteors[2].fallSpeed = 0f; });
            Turret a = (Turret)Defense(BuildingKind.Turret);
            Turret b = (Turret)world.SpawnBuilding(BuildingKind.Turret, world.Offset(Vector3.up, 10f, Vector3.right));
            Turret d = (Turret)world.SpawnBuilding(BuildingKind.Turret, world.Offset(Vector3.up, 10f, Vector3.forward));
            world.PowerUp(b, d);
            world.SpawnMeteor(MeteorSize.Large, a.transform.position + a.transform.up * 70f + a.transform.right * 70f);
            listener.position = a.transform.position + a.transform.up * 20f + a.transform.right * 5f;
            world.UseMultiplier(multiplier);
            const float realDt = 1f / 60f;
            // 조준이 맞는 데 게임 시간 1초(60스텝)가 걸린다: 그 프레임들(+여유 6)이 지난 뒤부터 30프레임을 본다
            int warmup = Mathf.CeilToInt(60f / multiplier) + 6, frames = warmup + 30, loopFrames = 0, framesAfterWarmup = 0;
            double t = 8000d; audio.SetClock(t);   // 시계는 프레임마다 직접 앞으로 보낸다 (연사 유지 시간 0.25초는 실시간이라 이 시험의 짧은 프레임으로는 흐르지 않는다)
            for (int f = 0; f < frames; f++)
            {
                world.RunSimFrames(1, realDt);
                t += realDt; audio.SetClock(t);
                audio.Tick(realDt);
                if (f >= warmup) { framesAfterWarmup++; if (audio.ActiveLoops(CombatSound.TurretBurst) > 0) loopFrames++; }
            }
            int shots = a.ShotsFired + b.ShotsFired + d.ShotsFired;
            Assert.Greater(shots, 30, "시험의 전제: 포탑이 스텝마다 쏜다 (발사 " + shots + "회)");
            int hits = audio.Requested(CombatSound.BulletHit);
            Assert.Greater(hits, 0, "x" + multiplier + ": 마지막 하위 스텝의 명중음 요청은 남는다");
            if (multiplier == 1) Assert.AreEqual(shots, hits, "x1: 프레임마다 스텝이 하나라 모든 발사가 마지막 스텝 = 발사마다 명중음 요청");
            else
            {
                Assert.Less(hits * (multiplier / 2), shots, "x" + multiplier + ": 순간 소리 요청은 연출처럼 줄어든다 (발사 " + shots + "회에 요청 " + hits + "회)");
                Assert.LessOrEqual(hits, 3 * frames, "x" + multiplier + ": 프레임마다 마지막 스텝의 발사(포탑 3대, 틱당 한 발)만");
            }
            Assert.AreEqual(framesAfterWarmup, loopFrames, "x" + multiplier + ": 연사 루프는 상태(마지막 발사 시각)를 읽어 켜므로 배속과 무관하게 한 프레임도 끊기지 않는다");
            Assert.LessOrEqual(audio.ActiveLoops(CombatSound.TurretBurst), 3);
            Metric.Log("전투 소리 x" + multiplier + ": 프레임 " + frames + "개, 발사 " + shots + "회, 명중음 요청 " + hits + "회, 연사 루프가 켜져 있던 프레임 " + loopFrames + "/" + framesAfterWarmup);
        }
    }
}
