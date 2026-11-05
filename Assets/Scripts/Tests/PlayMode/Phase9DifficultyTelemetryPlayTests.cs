using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 9차 7단계: 난이도 텔레메트리의 BuildingsKilledByEnemies. '기본 방어에서 건물 1개 이상 파괴' 는 운석이나 핵이 아니라 적이 한 일이어야 하므로,
    /// 적의 공격이 건물 HP 를 0 으로 만든 것만 세고 즉시 파괴(Break: 운석 · 핵)는 세지 않는다. 파괴마다 events.csv 에 building_killed 행이 남는다.
    /// </summary>
    public sealed class Phase9DifficultyTelemetryPlayTests
    {
        TestWorld world;
        Phase6DifficultyTelemetry observer;

        [TearDown]
        public void Cleanup()
        {
            observer?.Dispose(); observer = null;
            world?.Dispose(); world = null;
        }

        static void Fixture(GameConfig c)
        {
            c.planet.rotationSpeedDeg = 0;
            c.enemy.Get(EnemyKind.Spider).damage = 6; c.enemy.Get(EnemyKind.Spider).attackInterval = 1;
            c.enemy.Get(EnemyKind.Spider).attackRange = 1.5f;
            c.health.hitPointsByKind[(int)BuildingKind.WirePoleMk1] = 5;
        }

        [Test]
        public void AnEnemyAttackThatZeroesABuildingIsCounted_ButAnInstantBreakIsNot()
        {
            world = TestWorld.Create(Fixture, withEnemies: true, withInvasions: true);   // 관측기는 적 · 침공 감독의 추적 훅에 붙는다
            world.Gm.Enemies.Running = false; world.Gm.Invasions.Running = false;      // 둥지가 알아서 적을 낳지 않게 - 이 시험의 적은 아래의 한 마리뿐이다
            WirePole killedByEnemy = world.SpawnWirePole(Vector3.up);
            WirePole brokenOtherwise = world.SpawnWirePole(world.Offset(Vector3.up, 100, Vector3.right));
            observer = new Phase6DifficultyTelemetry(world.Gm);
            Vector3 direction = world.Planet.transform.InverseTransformPoint(killedByEnemy.transform.position).normalized;
            Enemy enemy = Enemy.Spawn(world.Gm, EnemyKind.Spider, world.Planet,
                world.Offset(direction, killedByEnemy.FootprintRadius + world.Config.nav.agentRadius + .5f, Vector3.forward));
            observer.ObserveFrame();   // 관측기가 새 적을 붙잡는다
            Assert.AreEqual(0, observer.BuildingsKilledByEnemies);
            enemy.SimStep(.0625f); enemy.SimStep(1);   // 5 HP 건물을 6 피해 한 번으로 부순다
            observer.ObserveFrame();
            Assert.AreEqual(1, world.Gm.Stats.BuildingsDestroyed, "the spider's hit destroyed the pole");
            Assert.AreEqual(1, observer.BuildingsKilledByEnemies, "an enemy attack took the building's HP to zero");

            brokenOtherwise.Break();   // 운석 · 핵처럼 HP 와 무관한 즉시 파괴
            observer.ObserveFrame();
            Assert.AreEqual(2, world.Gm.Stats.BuildingsDestroyed);
            Assert.AreEqual(1, observer.BuildingsKilledByEnemies, "an instant break is not an enemy kill");
        }
    }
}
