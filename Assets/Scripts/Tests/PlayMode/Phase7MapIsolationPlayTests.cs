using System.Collections;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 7차 1단계 (H1): 지도 UI를 만들지 못해도 HUD 의 나머지(핫바 · 가방 · 게임오버 패널)는 만들어지고, 지도만 꺼진 채 오류 로그가 한 번만 남는다.
    /// 출시 플레이어에서는 지도 재질의 셰이더가 없어 MapView 생성자가 예외를 던졌고, 그 예외가 HudView.BuildUi 를 중간에 멈춰 가방 · 게임오버 패널이 만들어지지 않았다
    /// (이후 RefreshGameOver 가 매 프레임 NullReferenceException). 여기서는 같은 실패를 모형 재질 슬롯을 비운 카탈로그 복사본으로 만든다 (실제 에셋은 건드리지 않는다).
    /// </summary>
    public sealed class Phase7MapIsolationPlayTests
    {
        TestWorld world;

        [TearDown]
        public void TearDown()
        {
            world?.Dispose();
            world = null;
        }

        [UnityTest]
        public IEnumerator MapCreationFailure_DisablesOnlyTheMap_AndLogsOnce()
        {
            world = TestWorld.Create(withPlayer: true, tweakCatalog: c => c.mapMaterial = null);
            GameManager gm = world.Gm;
            var go = new GameObject("Map failure HUD");
            world.Track(go);
            LogAssert.Expect(LogType.Error, new Regex(@"^\[Map\]"));
            HudView hud = go.AddComponent<HudView>();
            yield return null;
            yield return null;   // Start -> BuildUi, then the Update refreshes (RefreshGameOver used to throw here every frame)

            Assert.IsTrue(gm.MapUi.Failed, "the map reports that it failed to build");
            Assert.IsNull(gm.MapUi.View, "no map view without a model material");
            Assert.IsNull(gm.MapUi.Canvas);
            Assert.IsNotNull(gm.InventoryUi.HotbarRect, "the hotbar is still built after the map failed");
            Assert.IsNotNull(gm.InventoryUi.StorageRect, "the inventory panel is still built");
            Assert.IsNotNull(go.transform.Find("HUD Canvas/GameOver"), "BuildUi ran to the end: the GameOver panel exists");
            Assert.IsNotNull(hud.Compass);

            // The M key is dead, not a trap: the player is not left in a modal state without a window.
            gm.MapUi.Open();
            Assert.IsFalse(gm.MapUi.IsOpen);
            Assert.IsFalse(gm.ModalOpen);

            // Attaching again (same failure) logs nothing more: one error for the controller's lifetime. An unexpected second LogError fails this test.
            gm.MapUi.AttachToHud(go.GetComponentInChildren<Canvas>());
            yield return null;
            Assert.IsTrue(gm.MapUi.Failed);
        }
    }
}
