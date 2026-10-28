using System.Collections.Generic;
using NUnit.Framework;
using ProjectMeteor.EditorTools;
using UnityEditor;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 에셋 연결 3단계: 건물별 점유 반경 (전역 최소 간격 8m 를 대신한다). 반경은 모델 바닥 크기에서 정한 설정값이고,
    /// 새 건물을 지으려면 기존 건물과의 중심 거리가 '두 반경의 합 + 여백' 이상이어야 한다.
    /// 3차 3단계: 건물 옆 자동 전선 기둥이 없어져 반경 규칙은 <b>모델 바닥 모서리까지의 거리를 0.1m 올림</b> 하나뿐이다 (예전에는 기둥 끝과 비교해 큰 값을 썼다).
    /// 전선 기둥 Mk1 · Mk2 · Mk3 (같은 모델)가 건물 종류로 더해졌다.
    /// </summary>
    public sealed class FootprintTests
    {
        /// <summary>점유 반경이 정해지는 건물 17종 (추출기는 레벨마다, 전선 기둥 3종은 같은 모델)과 그 모델</summary>
        static readonly (BuildingKind kind, int level, string model)[] Buildings =
        {
            (BuildingKind.Extractor, 1, "Extractor_Lv1"), (BuildingKind.Extractor, 2, "Extractor_Lv2"), (BuildingKind.Extractor, 3, "Extractor_Lv3"),
            (BuildingKind.Extractor, 4, "Extractor_Lv4"), (BuildingKind.Extractor, 5, "Extractor_Lv5"),
            (BuildingKind.NukeSilo, 1, "NukeSilo"), (BuildingKind.Turret, 1, "Turret"), (BuildingKind.MissileLauncher, 1, "MissileLauncher"), (BuildingKind.Laser, 1, "Laser"),
            (BuildingKind.ShieldGenerator, 1, "ShieldGenerator"), (BuildingKind.Radar, 1, "Radar"), (BuildingKind.Pylon, 1, "PowerTower"),
            (BuildingKind.LaunchPad, 1, "LaunchPad"), (BuildingKind.Transmitter, 1, "InterplanetaryTransmitter"), (BuildingKind.Receiver, 1, "InterplanetaryReceiver"),
            (BuildingKind.WirePoleMk1, 1, "WirePole"), (BuildingKind.WirePoleMk2, 1, "WirePole"), (BuildingKind.WirePoleMk3, 1, "WirePole"),
        };

        static float Hypot(float x, float y) => Mathf.Sqrt(x * x + y * y);

        [Test]
        public void EveryRadius_IsTheModelBaseCornerDistance_RoundedUpToATenthOfAMeter_WithNoWirePoleTerm()
        {
            var footprint = new FootprintConfig();
            var lines = new List<string>();
            foreach ((BuildingKind kind, int level, string model) in Buildings)
            {
                Bounds b = ArtModelInspector.Inspect(model).Bounds;
                float halfDiagonal = Mathf.Max(Mathf.Max(Hypot(b.min.x, b.min.z), Hypot(b.min.x, b.max.z)), Mathf.Max(Hypot(b.max.x, b.min.z), Hypot(b.max.x, b.max.z)));   // 모델 원점에서 바닥 네 모서리까지의 가장 먼 거리
                float radius = footprint.RadiusOf(kind, level);
                Assert.GreaterOrEqual(radius, halfDiagonal - 1e-3f, kind + " Lv" + level + ": 반경 " + radius + "m 가 모델 바닥 모서리 " + halfDiagonal + "m 를 덮는다");
                Assert.LessOrEqual(radius, halfDiagonal + 0.1f + 1e-3f, kind + " Lv" + level + ": 0.1m 단위로 올린 값 (모서리 " + halfDiagonal + "m)");
                lines.Add(kind + (kind == BuildingKind.Extractor ? " Lv" + level : "") + " " + radius.ToString("F1") + "m (바닥 " + b.size.x.ToString("F2") + "x" + b.size.z.ToString("F2") + ", 모서리 " + halfDiagonal.ToString("F2") + ")");
            }
            Metric.Log("점유 반경 (모델 원점에서 바닥 모서리까지를 0.1m 올림, 전선 기둥 끝 항 없음): " + string.Join(" / ", lines));
        }

        [Test]
        public void TheRadii_AreTheDocumentedValues_AfterTheAutomaticWirePoleWasRemoved_AndThePoleKindsShareOneRadius()
        {
            // 3차 3단계 설정 기본값: 기둥이 서 있던 여섯 종류(추출기 Lv1 / 미사일 발사대 / 레이저 / 보호막 / 송신기 / 수신기)만 줄고 나머지는 그대로 (포탑 2.6 은 3차 1단계 값)
            var f = new FootprintConfig();
            CollectionAssert.AreEqual(new[] { 5.0f, 6.9f, 8.8f, 11.2f, 15.0f }, f.extractorByLevel, "추출기 Lv1~5 (Lv1 만 5.4 -> 5.0)");
            Assert.AreEqual(2.6f, f.turret, "포탑 (그대로)");
            Assert.AreEqual(2.1f, f.missileLauncher, "미사일 발사대 (2.5 -> 2.1)");
            Assert.AreEqual(2.3f, f.laser, "레이저 (2.7 -> 2.3)");
            Assert.AreEqual(2.1f, f.shieldGenerator, "보호막 발생기 (2.8 -> 2.1)");
            Assert.AreEqual(5.7f, f.radar, "레이더 (그대로)");
            Assert.AreEqual(3.2f, f.pylon, "송전탑 (그대로)");
            Assert.AreEqual(10.7f, f.launchPad, "우주선 건조소 (그대로)");
            Assert.AreEqual(2.3f, f.transmitter, "송신기 (3.0 -> 2.3)");
            Assert.AreEqual(2.5f, f.receiver, "수신기 (3.2 -> 2.5)");
            Assert.AreEqual(0.5f, f.wirePole, "전선 기둥 (새 값: 모델 모서리 0.49 올림)");
            Assert.AreEqual(1.0f, f.gap, "여백 (그대로)");
            foreach (BuildingKind pole in new[] { BuildingKind.WirePoleMk1, BuildingKind.WirePoleMk2, BuildingKind.WirePoleMk3 })
            {
                Assert.AreEqual(f.wirePole, f.RadiusOf(pole), pole + ": 세 등급이 같은 모델이라 점유 반경 하나");
            }
            Metric.Log("점유 반경 기본값: 추출기 Lv1~5 5.0/6.9/8.8/11.2/15.0, 포탑 2.6, 미사일 발사대 2.1, 레이저 2.3, 보호막 2.1, 레이더 5.7, 송전탑 3.2, 건조소 10.7, 송신기 2.3, 수신기 2.5, 전선 기둥 Mk1~Mk3 0.5 (여백 1.0)");
        }

        [Test]
        public void EveryPowerSocket_IsInsideItsBuildingsFootprint_SoTheWireStartsOverTheBuilding()
        {
            // 3차 3단계: 전선은 건물 모델의 Socket_Power 에서 시작한다. 건물 옆 기둥과 달리 소켓은 모델 위에 있으므로 원점에서 소켓까지의 수평 거리가 점유 반경 안이다.
            var footprint = new FootprintConfig();
            var lines = new List<string>();
            int checkedModels = 0;
            foreach ((BuildingKind kind, int level, string model) in Buildings)
            {
                if (System.Array.IndexOf(ArtModels.PowerSocketModels, model) < 0) continue;
                Transform socket = ArtModelInspector.FindNode(ArtModelInspector.Load(model).transform, "Socket_Power");
                Assert.IsNotNull(socket, model + " 에 Socket_Power");
                float horizontal = Hypot(socket.position.x, socket.position.z);
                float radius = footprint.RadiusOf(kind, level);
                Assert.Less(horizontal, radius, kind + " Lv" + level + ": 전원 단자의 수평 거리 " + horizontal + "m 가 점유 반경 " + radius + "m 안");
                lines.Add(kind + (kind == BuildingKind.Extractor ? " Lv" + level : "") + " " + horizontal.ToString("F2") + " < " + radius.ToString("F1"));
                checkedModels++;
            }
            Assert.AreEqual(ArtModels.PowerSocketModels.Length, checkedModels, "전원 단자가 있는 13종을 모두 봤다");
            Metric.Log("전원 단자 수평 거리 < 점유 반경 (m): " + string.Join(" / ", lines));
        }

        [Test]
        public void TheRadii_GrowWithTheExtractorLevel_AndAreClampedOutsideOneToFive()
        {
            var footprint = new FootprintConfig();
            for (int level = 2; level <= 5; level++)
            {
                Assert.Greater(footprint.RadiusOf(BuildingKind.Extractor, level), footprint.RadiusOf(BuildingKind.Extractor, level - 1), "추출기 Lv" + level + " 는 Lv" + (level - 1) + " 보다 넓다");
            }
            Assert.AreEqual(footprint.RadiusOf(BuildingKind.Extractor, 1), footprint.RadiusOf(BuildingKind.Extractor, 0), "레벨 0 은 Lv1");
            Assert.AreEqual(footprint.RadiusOf(BuildingKind.Extractor, 5), footprint.RadiusOf(BuildingKind.Extractor, 9), "레벨 9 는 Lv5");
            foreach ((BuildingKind kind, int level, string model) in Buildings) Assert.Greater(footprint.RadiusOf(kind, level), 0f, kind + " Lv" + level);
            Assert.AreEqual(0f, new FootprintConfig { extractorByLevel = new float[0] }.RadiusOf(BuildingKind.Extractor, 3), "추출기 반경 목록이 비어 있어도 예외 없이 0");
        }

        [Test]
        public void TheRequiredDistance_IsTheSumOfTheTwoRadiiPlusTheGap_AndExactlyThatIsAllowed()
        {
            Assert.AreEqual(6f, BuildRules.RequiredDistance(2f, 3f, 1f));
            Assert.AreEqual(0f, BuildRules.RequiredDistance(0f, 0f, 0f));
            float need = BuildRules.RequiredDistance(2.5f, 5.5f, 1f);
            Assert.AreEqual(9f, need, "2.5 + 5.5 + 1.0 (float 로 정확히 나타낼 수 있는 값이라 경계 판정을 정확히 볼 수 있다)");
            Assert.IsTrue(BuildRules.IsFarEnough(new Vector3(need, 0f, 0f), Vector3.zero, need), "정확히 같은 거리는 허용");
            Assert.IsFalse(BuildRules.IsFarEnough(new Vector3(need - 0.01f, 0f, 0f), Vector3.zero, need), "조금이라도 가까우면 불가");

            // 가장 큰 쌍 / 가장 작은 쌍 (전역 8m 였을 때와 달리 건물에 따라 크게 다르다)
            var f = new FootprintConfig();
            float smallest = BuildRules.RequiredDistance(f.turret, f.turret, f.gap);
            float largest = BuildRules.RequiredDistance(f.RadiusOf(BuildingKind.Extractor, 5), f.RadiusOf(BuildingKind.Extractor, 5), f.gap);
            Assert.Less(smallest, 8f, "포탑 둘은 예전 8m 보다 가까이 지을 수 있다");
            Assert.Greater(largest, 8f * 3f, "추출기 Lv5 둘은 예전 8m 의 세 배 넘게 떨어져야 한다");
            Metric.Log($"건물 사이 필요 거리: 포탑-포탑 {smallest:F1}m (가장 가까운 쌍), 추출기 Lv5-Lv5 {largest:F1}m (가장 먼 쌍), 발사대-발사대 {BuildRules.RequiredDistance(f.launchPad, f.launchPad, f.gap):F1}m, 추출기 Lv1-포탑 {BuildRules.RequiredDistance(f.RadiusOf(BuildingKind.Extractor, 1), f.turret, f.gap):F1}m (전역 최소 간격은 8m 였다)");
        }

        [Test]
        public void TheParkedShip_FitsInsideTheShipyardDeckAndFootprint_AndTheBoardSocketLiesOnTheDeck()
        {
            // 3차 2단계: 예전에는 로켓이 플레이어를 건조소(발사대) 점유 반지름 밖에 내려놓았다. 이제 우주선은 건조소 갑판 위에 앉고 플레이어는 그 옆(탑승 소켓)에 내린다 -
            // 앉은 우주선(점유 반경 spaceship.footprintRadius)은 건조소 점유 반경 안에 들고, 모델은 갑판(15m x 15m) 안에 들며, 탑승 소켓은 플레이어가 갑판 위에 설 수 있을 만큼 갑판 안쪽에 있다.
            var footprint = new FootprintConfig();
            var ship = new SpaceshipConfig();
            Bounds shipBounds = ArtModelInspector.Inspect("Spaceship").Bounds;
            Bounds deckBounds = ArtModelInspector.Inspect("LaunchPad").Bounds;   // 갑판 = 건조소 모델의 바닥 (15m x 15m)

            float shipHalfX = Mathf.Max(Mathf.Abs(shipBounds.min.x), Mathf.Abs(shipBounds.max.x));
            float shipHalfZ = Mathf.Max(Mathf.Abs(shipBounds.min.z), Mathf.Abs(shipBounds.max.z));
            float corner = Hypot(shipHalfX, shipHalfZ);   // 원점에서 모델 모서리까지
            Assert.GreaterOrEqual(ship.footprintRadius, corner - 1e-3f, "우주선 점유 반경 " + ship.footprintRadius + "m 가 모델 모서리 " + corner + "m 를 덮는다");
            Assert.LessOrEqual(ship.footprintRadius, footprint.launchPad, "앉은 우주선의 점유 반경은 건조소 점유 반경 안이다 (건조소 위에 앉으면 건조소 밖 건물과 새로 겹치지 않는다)");
            Assert.LessOrEqual(shipHalfX, deckBounds.extents.x, "모델 폭의 절반이 갑판 안");
            Assert.LessOrEqual(shipHalfZ, deckBounds.extents.z, "모델 길이의 절반이 갑판 안");

            Transform board = ArtModelInspector.FindNode(ArtModelInspector.Load("Spaceship").transform, "Socket_Board");
            Assert.IsNotNull(board, "Socket_Board");
            float margin = Mathf.Min(deckBounds.extents.x - Mathf.Abs(board.position.x), deckBounds.extents.z - Mathf.Abs(board.position.z));
            Assert.Greater(margin, 1f, "탑승 소켓은 갑판 가장자리에서 1m 넘게 안쪽 (플레이어 캡슐 반지름 0.4m 가 갑판 밖으로 걸치지 않는다)");
            Metric.Log($"앉은 우주선과 건조소: 점유 반경 {ship.footprintRadius:F1}m (모델 모서리 {corner:F2}m) <= 건조소 점유 반경 {footprint.launchPad:F1}m, 모델 {shipBounds.size.x:F1} x {shipBounds.size.z:F1}m 는 갑판 {deckBounds.size.x:F1} x {deckBounds.size.z:F1}m 안, 탑승 소켓은 갑판 가장자리에서 {margin:F2}m 안쪽");
        }

        [Test]
        public void TheExtractorUpgradeLine_WarnsAboutNoRoom_OnlyWhenTheNextLevelDoesNotFit()
        {
            Assert.AreEqual("[U] 업그레이드  비용 <b>72</b>", HudView.ExtractorUpgradeLine(false, 72, false), "공간이 있으면 예전과 같은 줄");
            Assert.AreEqual("[U] 업그레이드  비용 <b>72</b>  (공간 부족)", HudView.ExtractorUpgradeLine(false, 72, true), "겹치는 이웃이 있으면 '공간 부족' 안내");
            Assert.AreEqual("최대 레벨", HudView.ExtractorUpgradeLine(true, 0, false));
            Assert.AreEqual("최대 레벨", HudView.ExtractorUpgradeLine(true, 0, true), "최대 레벨에서는 올릴 곳이 없으므로 공간 안내가 없다");
        }

        [Test]
        public void TheBuildingColliders_AndWireAnchors_FitInsideTheirFootprint_WithNoAutomaticWirePoleBesideAnyBuilding()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<PrefabCatalog>(PrototypeBuilder.CatalogPath);
            Assert.IsNotNull(catalog);
            var footprint = new FootprintConfig();
            foreach ((BuildingKind kind, int level, string model) in Buildings)
            {
                GameObject prefab = kind == BuildingKind.Extractor ? catalog.GetExtractorPrefab(level) : catalog.GetBuildingPrefab(kind);
                Assert.IsNotNull(prefab, kind + " Lv" + level + " 프리팹");
                float radius = footprint.RadiusOf(kind, level);
                Collider col = prefab.GetComponent<Collider>();
                Assert.IsNotNull(col, prefab.name);
                float reach;   // (3차 2단계: 건조소의 콜라이더는 갑판 높이까지만이지만 가로 · 세로는 모델 그대로라 수평으로 닿는 거리는 같다)
                if (col is BoxCollider box)
                {
                    reach = Hypot(Mathf.Abs(box.center.x) + box.size.x * 0.5f, Mathf.Abs(box.center.z) + box.size.z * 0.5f);
                }
                else
                {
                    var capsule = (CapsuleCollider)col;
                    reach = capsule.radius + new Vector2(capsule.center.x, capsule.center.z).magnitude;
                }
                Assert.LessOrEqual(reach, radius + 1e-3f, prefab.name + ": 콜라이더(모서리까지 " + reach + "m)가 점유 반경 " + radius + "m 안");

                // 3차 3단계: 건물 옆에 자동으로 서 있던 전선 기둥은 없다 - 점유 반경에 넣을 기둥 끝이 없고, 전선 고정점(모델의 소켓)은 반경 안에 있다
                Assert.IsNull(prefab.transform.Find("WirePole"), prefab.name + ": 건물 옆 자동 전선 기둥은 없다");
                var anchor = (Transform)new SerializedObject(prefab.GetComponent<Building>()).FindProperty("wireAnchor").objectReferenceValue;
                Assert.IsNotNull(anchor, prefab.name + ": wireAnchor");
                Vector3 local = prefab.transform.InverseTransformPoint(anchor.position);
                Assert.Less(Hypot(local.x, local.z), radius, prefab.name + ": 전선 고정점(" + anchor.name + ")의 수평 거리가 점유 반경 " + radius + "m 안");
            }
        }
    }
}
