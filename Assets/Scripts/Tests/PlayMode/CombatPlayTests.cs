using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>권총(히트스캔)과 자동 기관총 포탑</summary>
    public class CombatPlayTests
    {
        TestWorld world;

        [TearDown]
        public void TearDown() => world?.Dispose();

        // ── 권총 ────────────────────────────────────────────────

        [TestCase(MeteorSize.Small)]
        [TestCase(MeteorSize.Medium)]
        [TestCase(MeteorSize.Large)]
        public void Pistol_ShootsDownAMeteor_AfterTheExpectedNumberOfHits(MeteorSize size)
        {
            world = TestWorld.Create();
            PlayerController player = world.SpawnPlayer(Vector3.up);
            var pistol = player.GetComponent<PistolWeapon>();
            Vector3 up = player.transform.up;
            Vector3 eye = player.transform.position + up * world.Config.player.eyeHeight;
            MeteorConfig ms = world.Config.GetMeteor(size);
            Meteor meteor = world.SpawnMeteor(size, eye + up * 25f);

            int expected = Mathf.CeilToInt(ms.health / world.Config.pistol.damage);
            int shots = 0;
            while (meteor.IsAlive && shots < 500)
            {
                Assert.IsTrue(pistol.Fire(new Ray(eye, up)), "십자선 정중앙에 맞아야 한다");
                shots++;
                if (shots < expected) Assert.IsTrue(meteor.IsAlive);
            }

            Assert.AreEqual(expected, shots);
            Assert.IsFalse(meteor.IsAlive);
            Assert.AreEqual(1, world.Gm.Stats.MeteorsShotDown);
            Assert.AreEqual(1, Debris.All.Count, "격추하면 파편이 떨어진다");
            Metric.Log($"권총 vs 운석({size}): 체력 {ms.health} / 발당 {world.Config.pistol.damage} -> {shots}발에 격추 (기대 {expected}발), 파편 {Debris.All[0].Amount}");
        }

        [Test]
        public void Pistol_MissesWhenAimedAwayFromTheMeteor()
        {
            world = TestWorld.Create();
            PlayerController player = world.SpawnPlayer(Vector3.up);
            var pistol = player.GetComponent<PistolWeapon>();
            Vector3 up = player.transform.up;
            Vector3 eye = player.transform.position + up * world.Config.player.eyeHeight;
            Meteor meteor = world.SpawnMeteor(MeteorSize.Small, eye + up * 25f);
            float before = meteor.Health;

            bool hit = pistol.Fire(new Ray(eye, (up + player.transform.right).normalized));

            Assert.IsFalse(hit);
            Assert.AreEqual(before, meteor.Health);
            Assert.IsTrue(meteor.IsAlive);
        }

        [Test]
        public void Pistol_CannotShootThroughThePlanet()
        {
            world = TestWorld.Create();
            PlayerController player = world.SpawnPlayer(Vector3.up);
            var pistol = player.GetComponent<PistolWeapon>();
            Vector3 eye = player.transform.position + player.transform.up * world.Config.player.eyeHeight;
            // 행성 반대편 상공의 운석: 사이에 행성이 있다.
            Meteor behind = world.SpawnMeteor(MeteorSize.Small, world.Planet.Center + Vector3.down * (world.Planet.Radius + 20f));
            float before = behind.Health;

            pistol.Fire(new Ray(eye, Vector3.down));

            Assert.AreEqual(before, behind.Health, "행성이 막아 준다");
        }

        // ── 포탑 ────────────────────────────────────────────────

        [Test]
        public void Turret_AutoAimsAndShootsDownASmallMeteor()
        {
            world = TestWorld.Create(c => c.meteors[0].fallSpeed = 0f);
            Turret turret = world.SpawnTurret(TestWorld.Dir(0f, 90f));
            Extractor power = world.SpawnExtractor(TestWorld.Dir(40f, 80f), 1, 1);
            world.Gm.Power.Connect(power, turret);
            Meteor meteor = world.SpawnMeteor(MeteorSize.Small, turret.transform.position + turret.transform.up * 30f);
            MeteorConfig ms = world.Config.GetMeteor(MeteorSize.Small);

            float elapsed = 0f;
            const float dt = 0.02f;
            while (meteor.IsAlive && elapsed < 5f)
            {
                turret.Tick(dt);
                elapsed += dt;
            }

            int expectedShots = Mathf.CeilToInt(ms.health / world.Config.turret.damage);
            Assert.IsFalse(meteor.IsAlive);
            Assert.AreEqual(expectedShots, turret.ShotsFired);
            Assert.Less(elapsed, 1.5f);
            Assert.AreEqual(1, Debris.All.Count);
            Metric.Log($"포탑 자동 사격: 사거리 {world.Config.turret.range}m 안 소형 운석(체력 {ms.health}) -> {turret.ShotsFired}발 / {elapsed:F2}초에 격추 (조준 회전 포함)");
        }

        [Test]
        public void Turret_PicksTheNearestMeteorInRange()
        {
            world = TestWorld.Create(c => { c.meteors[2].fallSpeed = 0f; c.meteors[2].health = 1e9f; });
            Turret turret = world.SpawnTurret(TestWorld.Dir(0f, 90f));
            world.Gm.Power.Connect(world.SpawnExtractor(TestWorld.Dir(40f, 80f), 2, 1), turret);
            Vector3 up = turret.transform.up;
            Meteor far = world.SpawnMeteor(MeteorSize.Large, turret.transform.position + up * 50f);
            Meteor near = world.SpawnMeteor(MeteorSize.Large, turret.transform.position + up * 20f + turret.transform.right * 5f);

            turret.Tick(0.01f);

            Assert.AreSame(near, turret.Target);
            Assert.IsNotNull(far);
        }

        [Test]
        public void Turret_IgnoresMeteorsOutsideItsRange()
        {
            world = TestWorld.Create(c => { c.meteors[2].fallSpeed = 0f; c.meteors[2].health = 1e9f; });
            float range = world.Config.turret.range;
            Turret turret = world.SpawnTurret(TestWorld.Dir(0f, 90f));
            world.Gm.Power.Connect(world.SpawnExtractor(TestWorld.Dir(40f, 80f), 2, 1), turret);
            Meteor meteor = world.SpawnMeteor(MeteorSize.Large, turret.transform.position + turret.transform.up * (range + 15f));

            for (int i = 0; i < 200; i++) turret.Tick(0.02f);
            Assert.AreEqual(0, turret.ShotsFired);
            Assert.IsNull(turret.Target);

            meteor.transform.position = turret.transform.position + turret.transform.up * (range - 10f);
            for (int i = 0; i < 100; i++) turret.Tick(0.02f);
            Assert.Greater(turret.ShotsFired, 0, "사거리 안으로 들어오면 쏜다");
        }

        [Test]
        public void Turret_WithoutPower_DoesNotFire()
        {
            world = TestWorld.Create(c => { c.meteors[2].fallSpeed = 0f; c.meteors[2].health = 1e9f; });
            Turret turret = world.SpawnTurret(TestWorld.Dir(0f, 90f)); // 전선 없음
            world.SpawnMeteor(MeteorSize.Large, turret.transform.position + turret.transform.up * 20f);

            for (int i = 0; i < 500; i++) turret.Tick(0.02f);

            Assert.AreEqual(0f, turret.Efficiency);
            Assert.AreEqual(0, turret.ShotsFired);
        }

        [Test]
        public void PowerShortage_SlowsTheTurret_InProportionToTheSupply()
        {
            world = TestWorld.Create(c => { c.meteors[2].fallSpeed = 0f; c.meteors[2].health = 1e9f; });
            TurretConfig cfg = world.Config.turret;
            world.Config.energy.outputByTier[0] = 10f; // 부족/충분 발사속도 대조를 위한 시험 공급량.
            Turret turret = world.SpawnTurret(TestWorld.Dir(0f, 90f));
            Extractor e1 = world.SpawnExtractor(TestWorld.Dir(30f, 80f), 1, 1);
            Extractor e2 = world.SpawnExtractor(TestWorld.Dir(-30f, 80f), 1, 1);
            PowerNetwork net = world.Gm.Power;
            net.Connect(e1, turret);
            world.SpawnMeteor(MeteorSize.Large, turret.transform.position + turret.transform.up * 30f);

            const float seconds = 10f;
            const float dt = 0.002f;

            // 1) 부족: 생산 10 / 소비 12
            float shortage = turret.Efficiency;
            Assert.That(shortage, Is.EqualTo(world.Config.energy.GetBaseOutput(1, 1) / cfg.energyConsumption).Within(1e-4f));
            int start = turret.ShotsFired;
            for (float t = 0f; t < seconds; t += dt) turret.Tick(dt);
            int shortageShots = turret.ShotsFired - start;

            // 2) 충분: 추출기를 하나 더 연결 -> 생산 20 / 소비 12
            net.Connect(e2, turret);
            float full = turret.Efficiency;
            Assert.That(full, Is.EqualTo(1f).Within(1e-6f));
            start = turret.ShotsFired;
            for (float t = 0f; t < seconds; t += dt) turret.Tick(dt);
            int fullShots = turret.ShotsFired - start;

            float ratio = shortageShots / (float)fullShots;
            Assert.That(fullShots, Is.EqualTo(cfg.fireRate * seconds).Within(3f), "전력 충분: 초당 발사 수 × 시간");
            Assert.That(shortageShots, Is.EqualTo(cfg.fireRate * shortage * seconds).Within(4f), "전력 부족: 충족률만큼 느려짐");
            Assert.That(ratio, Is.EqualTo(shortage).Within(0.03f));
            Metric.Log($"전력 부족 시 포탑: 충족률 {shortage:P1} -> 10초간 {shortageShots}발 / 충족률 100% -> {fullShots}발 (비율 {ratio:P1}, 기대 {shortage:P1})");
        }
    }
}
