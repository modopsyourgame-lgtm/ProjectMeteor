using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    public sealed class PlayerHealthPlayTests
    {
        TestWorld world;
        GameManager Gm => world.Gm;
        PlayerHealth Health => Gm.PlayerHealth;

        [TearDown] public void Cleanup() => world?.Dispose();

        void Create(bool headquarters = true, bool asteroids = false)
        {
            world = TestWorld.Create(withPlayer: true, withHeadquarters: headquarters, asteroids: asteroids);
            world.Planet.RotationSpeedDeg = 0;
            GameInput.Source = new FakeInput();
            Assert.IsNotNull(Health, "실제 플레이어 프리팹에 체력 컴포넌트가 있다");
        }

        [Test]
        public void DamageIsCappedToActualHp_DeathLosesEachComponentByFloor_AndHappensOnce()
        {
            Create();
            Assert.AreEqual(100, Health.MaxHitPoints);
            Assert.IsFalse((object)Health is IDamageable, "권총의 아군 표적이 아니다");
            world.SetFunds(17, 29);
            Health.TakeHit(25.5f);
            Assert.AreEqual(74.5f, Health.HitPoints);
            Assert.AreEqual(new ResourceCost(17, 29), Gm.Wallet.Balance, "손실은 사망할 때만");
            Health.TakeHit(10000);
            Assert.AreEqual(0, Health.HitPoints);
            Assert.IsTrue(Health.IsDead); Assert.IsFalse(Health.IsAlive);
            Assert.AreEqual(new ResourceCost(14, 24), Gm.Wallet.Balance, "17x20%=3, 29x20%=5를 각각 내린다");
            Assert.AreEqual(100, Gm.Stats.PlayerDamageTaken);
            Assert.AreEqual(1, Gm.Stats.PlayerDeaths);
            Health.TakeHit(10000);
            Assert.AreEqual(new ResourceCost(14, 24), Gm.Wallet.Balance);
            Assert.AreEqual(1, Gm.Stats.PlayerDeaths);
        }

        [Test]
        public void ManySmallHits_RecordTheActualHpLoss()
        {
            Create();
            double actualLoss = 0; int hits = 0;
            while (!Health.IsDead)
            {
                float before = Health.HitPoints;
                Health.TakeHit(.1f);
                actualLoss += before - Health.HitPoints;
                Assert.Less(++hits, 2000);
            }
            Assert.AreEqual(1001, hits);
            Assert.AreEqual(100d, actualLoss);
            Assert.AreEqual(actualLoss, Gm.Stats.PlayerDamageTaken, "요청 피해가 아니라 실제로 줄어든 HP를 누적한다");
        }

        [Test]
        public void ReducingMaximumClampsCurrentHp_WhileIncreasingItDoesNotHeal_AndDamageUsesTheClampedValue()
        {
            Create();
            Gm.Config.health.playerHitPoints = 50;
            Assert.AreEqual(50, Health.MaxHitPoints);
            Assert.AreEqual(50, Health.HitPoints);
            Gm.Config.health.playerHitPoints = 100;
            Assert.AreEqual(50, Health.HitPoints);
            Health.TakeHit(50);
            Assert.IsTrue(Health.IsDead);
            Assert.AreEqual(50, Gm.Stats.PlayerDamageTaken);
        }

        [Test]
        public void InvalidDamageAndRidingDamageAreIgnored_AndHpDoesNotRegenerate()
        {
            Create();
            foreach (float invalid in new[] { -10f, 0, float.NaN, float.PositiveInfinity, float.NegativeInfinity }) Health.TakeHit(invalid);
            Assert.AreEqual(Health.MaxHitPoints, Health.HitPoints);
            Gm.Player.BeginRide();
            Health.TakeHit(10000);
            Assert.AreEqual(Health.MaxHitPoints, Health.HitPoints);
            Assert.AreEqual(0, Gm.Stats.PlayerDamageTaken);
            Gm.Player.EndRide(world.Planet, Vector3.up);
            Health.TakeHit(20);
            world.StepWorld(100);
            Assert.AreEqual(80, Health.HitPoints, "살아 있는 플레이어는 자동 재생하지 않는다");
        }

        [Test]
        public void DeathStopsActualMomentumAndInputs_HidesTheBodyCapsuleAndBothTools_AndKeepsTheCamera()
        {
            Create();
            Camera camera = world.CreateCamera();
            PlayerController player = Gm.Player;
            var rig = player.GetComponent<PlayerCameraRig>();
            var gather = player.GetComponent<GatheringController>();
            var build = player.GetComponent<BuildController>();
            var interactor = player.GetComponent<PlayerInteractor>();
            Turret target = world.SpawnTurret(Vector3.down);
            target.TakeHit(30);
            typeof(PlayerInteractor).GetProperty("AimedBuilding").SetValue(interactor, target);
            interactor.StepDemolish(0, true, true, target);
            interactor.StepDemolish(.4f, true, true, target);
            gather.SelectTool(HeldTool.Gather);
            Assert.IsTrue(gather.ToolVisual.activeSelf);
            build.OpenMenu();
            for (int i = 0; i < 10; i++) player.Step(.05f, Vector2.up, false, 0);
            Assert.Greater(player.Velocity.sqrMagnitude, 0, "구성: 죽기 전 실제 관성이 있다");
            Health.TakeHit(Health.MaxHitPoints);
            Vector3 frozen = player.transform.position;
            Quaternion frozenRotation = player.transform.rotation;
            player.Step(1, Vector2.one, true, 90);
            Assert.AreEqual(frozen, player.transform.position);
            Assert.AreEqual(frozenRotation, player.transform.rotation);
            Assert.AreEqual(Vector3.zero, player.Velocity);
            Assert.IsFalse(player.GetComponent<CapsuleCollider>().enabled);
            Assert.IsFalse(build.MenuOpen);
            Assert.IsFalse(interactor.DemolishHolding);
            Assert.IsFalse(interactor.TryRepairAimed());
            Assert.IsFalse(interactor.StepDemolish(10, true, true, target), "직접 이음매도 사망 상태에서 철거하지 않는다");
            Assert.IsFalse(target.IsDestroyed);
            Assert.AreEqual(HeldTool.Pistol, gather.Tool);
            Assert.IsFalse(gather.Holding); Assert.IsFalse(gather.ToolVisual.activeSelf);
            rig.SetMode(CameraMode.ThirdPerson); rig.Place(1);
            rig.Avatar.Apply(true, camera.transform);
            Assert.IsFalse(rig.Avatar.BodyVisible);
            foreach (Renderer renderer in rig.Avatar.BodyRenderers) Assert.IsFalse(renderer.gameObject.activeInHierarchy);
            Assert.IsFalse(rig.Avatar.Pistol.gameObject.activeInHierarchy);
            Assert.IsTrue(camera.gameObject.activeInHierarchy);
            Assert.IsFalse(Gm.PlayerControlActive);
        }

        [Test]
        public void FiveGameSecondsRespawnTheSamePlayerOutsideTheCurrentHeadquarters_WithFullHp()
        {
            Create();
            PlayerController same = Gm.Player;
            Headquarters hq = Gm.Headquarters;
            Health.TakeHit(100);
            Assert.AreEqual(5, Health.RespawnRemaining);
            for (int i = 0; i < 4; i++) world.StepWorld(1);
            Assert.IsTrue(Health.IsDead); Assert.AreEqual(1, Health.RespawnRemaining);
            world.StepWorld(1);
            Assert.IsFalse(Health.IsDead); Assert.IsTrue(Health.IsAlive);
            Assert.AreSame(same, Gm.Player);
            Assert.AreSame(hq.Body, same.CurrentBody);
            Assert.AreEqual(Health.MaxHitPoints, Health.HitPoints);
            Assert.IsTrue(same.GetComponent<CapsuleCollider>().enabled);
            PlayerAvatar avatar = same.GetComponent<PlayerCameraRig>().Avatar;
            Assert.IsTrue(avatar.BodyVisible);
            Assert.IsTrue(avatar.Pistol.gameObject.activeInHierarchy);
            double meters = DropZoneMath.AngleRad(same.transform.position - hq.Body.Center, hq.transform.position - hq.Body.Center) * hq.Body.Radius;
            Assert.AreEqual(hq.FootprintRadius + Gm.Config.health.respawnClearance, meters, .02);
            Assert.AreEqual(1, Gm.Stats.PlayerRespawns);
            Health.SimStep(10);
            Assert.AreEqual(1, Gm.Stats.PlayerRespawns);
        }

        [Test]
        public void RespawnUsesTheLiveHqsBodyAndRotation_InsteadOfTheOriginalDeathPoint()
        {
            Create(asteroids: true);
            Gm.Headquarters.Dismantle();
            CelestialBody rock = world.AsteroidNamed("L1");
            var hq = (Headquarters)world.SpawnBuilding(rock, BuildingKind.Headquarters, Vector3.right);
            Health.TakeHit(100);
            world.SetSky(3);
            Gm.SetPlayTime(5);
            Health.SimStep(0);
            Assert.IsFalse(Health.IsDead);
            Assert.AreSame(rock, Gm.Player.CurrentBody);
            Assert.AreEqual(0, Gm.Player.Altitude, .003);
            Assert.Less(SphereMath.AngleBetween(Gm.HeadquartersExitDirection(), Gm.Player.transform.position - rock.Center), .01);
            Assert.AreSame(hq, Gm.Headquarters);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void NoHeadquartersOrGameOverPreventsRespawn(bool gameOver)
        {
            Create(gameOver);
            Health.TakeHit(100);
            if (gameOver) Gm.EndGame(GameOverReason.PlanetDestroyed);
            Gm.SetPlayTime(100);
            Health.SimStep(100);
            Assert.IsTrue(Health.IsDead);
            Assert.AreEqual(0, Gm.Stats.PlayerRespawns);
            Assert.AreEqual(0, Health.RespawnRemaining);
        }

        [Test]
        public void DeveloperMultiplierAdvancesTheWorldRespawnClock_AndDisabledHealthUnregisters()
        {
            Create();
            world.UseMultiplier(64);
            Health.TakeHit(100);
            for (int i = 0; i < 4; i++) world.RunSimFrames(1, 1f / 64);
            Assert.IsTrue(Health.IsDead);
            world.RunSimFrames(1, 1f / 64);
            // 60개의 float 하위 스텝의 합은 정확한 1초와 몇 us 차이일 수 있다.
            world.RunSimFrames(1, .001f);
            Assert.IsFalse(Health.IsDead);
            Assert.AreEqual(1, Gm.Stats.PlayerRespawns);
            Health.TakeHit(100);
            Health.enabled = false;
            world.StepWorld(6);
            Assert.IsTrue(Health.IsDead);
            Health.enabled = true;
            world.StepWorld(.01f);
            Assert.IsFalse(Health.IsDead, "재활성화 시 같은 게임 시계 마감으로 돌아온다");
        }

        [UnityTest]
        public IEnumerator RealUpdatesIgnoreDeathMovementFireAndToolInput()
        {
            Create(headquarters: false);
            world.CreateCamera();
            var input = new FakeInput(); GameInput.Source = input;
            yield return null; yield return null;
            var pistol = Gm.Player.GetComponent<PistolWeapon>();
            var gather = Gm.Player.GetComponent<GatheringController>();
            var build = Gm.Player.GetComponent<BuildController>();
            Health.TakeHit(100);
            Vector3 position = Gm.Player.transform.position;
            Quaternion rotation = Gm.Player.transform.rotation;
            int shots = pistol.ShotsFired;
            input.Move = Vector2.one; input.Look = Vector2.one;
            input.JumpPressed = true; input.FireHeld = true; input.NumberPressed = 2;
            input.BuildMenuPressed = true; input.RepairPressed = true; input.InteractPressed = true;
            yield return null; yield return null;
            Assert.AreEqual(position, Gm.Player.transform.position);
            Assert.AreEqual(rotation, Gm.Player.transform.rotation);
            Assert.AreEqual(shots, pistol.ShotsFired);
            Assert.AreEqual(HeldTool.Pistol, gather.Tool);
            Assert.IsFalse(build.MenuOpen); Assert.IsFalse(gather.Holding);
        }

        [UnityTest]
        public IEnumerator RRepairsTheAimedBuilding_AndCannotRepairWhileRidingOrDead()
        {
            Create();
            world.CreateCamera();
            var input = new FakeInput(); GameInput.Source = input;
            var interactor = Gm.Player.GetComponent<PlayerInteractor>();
            var rig = Gm.Player.GetComponent<PlayerCameraRig>();
            Turret target = world.SpawnTurret(Vector3.down);
            yield return null; yield return null;
            Gm.Player.enabled = false;
            rig.enabled = false;
            Vector3 near = world.Ring(Vector3.down, 8, 0);
            Gm.Player.EnterBody(world.Planet, near, 0, target.HitPosition - world.SurfacePoint(near));
            rig.SetMode(CameraMode.FirstPerson); rig.Place(1);
            world.Camera.transform.rotation = Quaternion.LookRotation(target.HitPosition - world.Camera.transform.position, Gm.Player.Up);
            Physics.SyncTransforms();
            Assert.IsTrue(Hitscan.Cast(rig.AimRay, Gm.Config.player.interactRange, Gm.Player.transform, out RaycastHit aimed));
            Assert.AreSame(target, aimed.collider.GetComponentInParent<Building>(), "구성: 실제 R 입력이 수리할 대상을 조준한다");
            target.TakeHit(60);
            ResourceCost price = Gm.Buildings.RepairCostOf(target);
            world.SetFunds(price.Wood, price.Ore);
            input.RepairPressed = true;
            yield return null;
            input.RepairPressed = false;
            Assert.AreSame(target, interactor.AimedBuilding);
            Assert.AreEqual(target.MaxHitPoints, target.HitPoints);
            Assert.AreEqual(ResourceCost.Zero, Gm.Wallet.Balance);
            interactor.enabled = false;
            target.TakeHit(60); world.Fund(1000, 1000);
            Gm.Player.BeginRide();
            Assert.IsFalse(interactor.TryRepairAimed());
            Gm.Player.EndRide(world.Planet, Vector3.up);
            Health.TakeHit(100);
            Assert.IsFalse(interactor.TryRepairAimed());
            Assert.AreEqual(target.MaxHitPoints - 60, target.HitPoints);
            Assert.IsNotNull(rig.Cam);
        }
    }
}
