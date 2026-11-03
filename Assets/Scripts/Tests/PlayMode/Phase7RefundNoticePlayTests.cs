using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 7차 5단계 (6차 독립 검사 L2): 철거 환불이 가방에 들어가지 못해 바닥에 떨어지면 철거 알림이 그 사실을 적는다.
    /// 예전에는 가방이 가득 차도 "철거: 건물 +나무 217 · 광석 651" 처럼 받은 것처럼 보였다. 가방에 자리가 있으면 문구는 그대로다.
    /// </summary>
    public sealed class Phase7RefundNoticePlayTests
    {
        const string FloorText = "바닥에 떨어졌습니다";
        static readonly Vector3 Home = TestWorld.Dir(30, 20);
        TestWorld world;
        GameManager Gm => world.Gm;

        [SetUp]
        public void Create()
        {
            world = TestWorld.Create(c => { foreach (MeteorConfig meteor in c.meteors) meteor.fallSpeed = 0; });
            world.Planet.RotationSpeedDeg = 0;
            GameInput.Source = new FakeInput();
            world.Drain();
        }

        [TearDown]
        public void Cleanup()
        {
            GameInput.ResetToDevice();
            world?.Dispose(); world = null;
        }

        void FillTheBag()
        {
            // 나무 한 가지로 모든 칸(저장 칸 + 핫바 빈칸)을 최대 묶음까지 채운다: 나무도 광석도 더 들어가지 않는다
            while (Gm.Inventory.TryAdd(ItemId.Wood, 500)) { }
            while (Gm.Inventory.TryAdd(ItemId.Wood, 1)) { }
            Assert.IsFalse(Gm.Wallet.CanAdd(new ResourceCost(1, 0))); Assert.IsFalse(Gm.Wallet.CanAdd(new ResourceCost(0, 1)));
        }

        [Test]
        public void ADemolitionRefundThatCannotEnterTheBag_SaysItFellOnTheGround()
        {
            Building turret = world.SpawnTurret(Home);
            ResourceCost refund = Gm.Buildings.RefundOf(turret);
            Assert.Greater(refund.Total, 0);
            FillTheBag();
            int debrisBefore = Debris.All.Count;
            Assert.IsTrue(Gm.Buildings.TryDemolish(turret, out string message));
            StringAssert.Contains(FloorText, message);
            StringAssert.Contains("철거", message);
            Assert.Greater(Debris.All.Count, debrisBefore, "the refund really is on the ground");
        }

        [Test]
        public void ADemolitionRefundThatFitsTheBag_KeepsTheOrdinaryMessage()
        {
            Building turret = world.SpawnTurret(Home);
            ResourceCost refund = Gm.Buildings.RefundOf(turret);
            world.Drain();
            Assert.IsTrue(Gm.Wallet.CanAdd(refund));
            Assert.IsTrue(Gm.Buildings.TryDemolish(turret, out string message));
            StringAssert.DoesNotContain(FloorText, message);
            Assert.AreEqual("철거: 건물 +" + refund, message);
        }
    }
}
