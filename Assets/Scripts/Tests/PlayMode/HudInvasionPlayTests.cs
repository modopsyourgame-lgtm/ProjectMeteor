using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    public sealed class HudInvasionPlayTests
    {
        TestWorld world;
        HudView hud;
        Camera camera;
        RenderTexture target;

        [UnitySetUp]
        public IEnumerator Setup()
        {
            world = TestWorld.Create(c => { c.radar.energyConsumption = 0; c.planet.rotationSpeedDeg = 0; }, withPlayer: true, asteroids: true);
            GameInput.Source = new FakeInput();
            camera = world.CreateCamera();
            var go = new GameObject("Invasion HUD regression"); world.Track(go);
            hud = go.AddComponent<HudView>();
            yield return null; yield return null;
            world.Gm.Player.enabled = false;
            world.Gm.Player.GetComponent<PlayerCameraRig>().enabled = false;
            world.Gm.Player.GetComponent<PlayerInteractor>().enabled = false;
        }

        [TearDown]
        public void Cleanup()
        {
            if (camera != null) camera.targetTexture = null;
            if (target != null) { target.Release(); Object.DestroyImmediate(target); }
            GameInput.ResetToDevice(); world?.Dispose();
        }

        InvasionShip Ship(CelestialBody body, float altitude, Vector3 direction)
        {
            world.Config.invasion.startAltitude = altitude;
            InvasionShip ship = InvasionShip.Spawn(world.Gm, body, direction, 0, 0);
            Assert.IsNotNull(ship); Assert.IsTrue(ship.IsPresent);
            Assert.AreEqual(altitude, ship.AltitudeMeters, .002);
            return ship;
        }

        void Refresh()
        {
            world.Gm.Detection.Refresh(); hud.RefreshNow(); hud.RefreshMarkersNow(); world.Gm.ImpactMarkers.Refresh();
        }

        void AimAt(InvasionShip ship)
        {
            Vector3 point = ship.TargetPosition;
            camera.transform.SetPositionAndRotation(point + Vector3.back * 100, Quaternion.LookRotation(Vector3.forward, Vector3.up));
            hud.AttachToCamera(camera); Canvas.ForceUpdateCanvases();
        }

        [Test]
        public void RadarDetectsTheActualDescendingShipTwentyFiveSecondsBeforeTheBaseThreshold_AndMovementInvalidatesItsOwnCache()
        {
            InvasionShip ship = Ship(world.Planet, 1600, Vector3.up);
            DetectionSystem detection = world.Gm.Detection;
            Assert.IsFalse(detection.IsDetected(ship));
            Assert.AreEqual(500, detection.DetectionAltitudeFor(ship));
            Radar radar = world.SpawnRadar(world.Offset(Vector3.up, 50, Vector3.forward));
            Vector3 radarLocal = world.Planet.transform.InverseTransformPoint(radar.transform.position).normalized;
            double radarDistance = NavTestTruth.Distance(ship.LandingLocalDirection, radarLocal, world.Planet.Radius);
            Assert.AreEqual(50, radarDistance, .002, "positive setup: the actual radar is fifty surface metres from the landing point");
            Assert.Greater(radarDistance, ship.FootprintRadius + radar.FootprintRadius, "the radar does not obstruct the actual descent");
            Assert.IsTrue(InvasionDirector.LandingIsClear(world.Planet, ship.LandingLocalDirection, ship.FootprintRadius, ship));
            world.Gm.Power.Refresh();
            Assert.AreEqual(1500, detection.DetectionAltitudeFor(ship));
            Assert.IsFalse(detection.IsDetected(ship));
            int evaluations = detection.ShipEvaluationCount;
            for (int i = 0; i < 100; i++) Assert.IsFalse(detection.IsDetected(ship));
            Assert.AreEqual(evaluations, detection.ShipEvaluationCount, "unchanged per-ship queries reuse their cached result");
            ship.SimStep(2.5f);
            Assert.IsTrue(ship.IsPresent); Assert.IsFalse(ship.LandingAborted);
            Assert.AreEqual(1500, ship.AltitudeMeters, .002);
            Assert.IsTrue(detection.IsDetected(ship), "same epoch: actual altitude movement invalidates this ship's cached result");
            Assert.Greater(detection.ShipEvaluationCount, evaluations);
            float earlyEta = ship.SecondsToImpact;
            radar.Dismantle();
            Assert.IsFalse(detection.IsDetected(ship), "removing the radar changes the limit in the same frame");
            ship.SimStep(25);
            Assert.IsTrue(ship.IsPresent); Assert.IsFalse(ship.LandingAborted);
            Assert.IsTrue(detection.IsDetected(ship));
            Assert.AreEqual(25, earlyEta - ship.SecondsToImpact, .002, "independent (1500-500)/40 seconds of earlier warning");
        }

        [Test]
        public void ShipRadarAltitudeUsesTheExistingCapAndActualPowerEfficiency()
        {
            world.Config.detection.maxAltitude = 1700;
            InvasionShip ship = Ship(world.Planet, 1600, Vector3.up);
            Radar first = world.SpawnRadar(Vector3.up), second = world.SpawnRadar(Vector3.up);
            world.Gm.Power.Refresh();
            Assert.AreEqual(1700, world.Gm.Detection.DetectionAltitudeFor(ship), "500+1000+1000 is capped at1700");
            Assert.IsTrue(world.Gm.Detection.IsDetected(ship));
            world.Config.radar.energyConsumption = 20;
            world.Gm.Power.MarkDirty(); world.Gm.Power.Refresh(); world.Gm.Detection.Invalidate();
            Assert.AreEqual(500, world.Gm.Detection.DetectionAltitudeFor(ship), "unpowered same-body radars add nothing");
            Assert.IsFalse(world.Gm.Detection.IsDetected(ship));
            world.Config.energy.outputByTier[0] = 20;
            Extractor source = world.SpawnExtractor(Vector3.up);
            world.Gm.Power.Connect(source, first); world.Gm.Power.Connect(source, second); world.Gm.Power.Refresh();
            Assert.AreEqual(.5f, first.Efficiency, .0001);
            Assert.AreEqual(1500, world.Gm.Detection.DetectionAltitudeFor(ship), "500+2*(1000*.5), below the cap");
            Assert.IsFalse(world.Gm.Detection.IsDetected(ship));
        }

        [Test]
        public void OnlyRadarsBoundToTheShipsBodyContribute_AndLocalCoverageSurvivesPlanetSpinAndAsteroidOrbit()
        {
            Asteroid asteroid = world.Gm.Asteroids[0];
            InvasionShip onPlanet = Ship(world.Planet, 1200, Vector3.up);
            InvasionShip onAsteroid = Ship(asteroid, 1200, Vector3.up);
            Radar radar = (Radar)world.SpawnBuildingLocal(asteroid, BuildingKind.Radar, Vector3.up);
            world.Gm.Power.Refresh();
            Assert.AreEqual(500, world.Gm.Detection.DetectionAltitudeFor(onPlanet), "asteroid radars are not projected onto the planet for ship detection");
            Assert.AreEqual(1500, world.Gm.Detection.DetectionAltitudeFor(onAsteroid));
            Assert.IsFalse(world.Gm.Detection.IsDetected(onPlanet)); Assert.IsTrue(world.Gm.Detection.IsDetected(onAsteroid));
            Vector3 first = radar.transform.position;
            world.Planet.Rotate(137); world.SetSky(2000);
            world.Gm.Detection.Refresh();
            Assert.Greater(Vector3.Distance(first, radar.transform.position), 1, "positive setup: the radar actually moved in world space");
            Assert.IsTrue(world.Gm.Detection.IsDetected(onAsteroid));
            Assert.AreEqual(1500, world.Gm.Detection.DetectionAltitudeFor(onAsteroid));
            world.Gm.ImpactMarkers.Refresh();
            Assert.AreEqual(1, world.Gm.ImpactMarkers.ShipActiveCount);
            ImpactMarker landing = world.Gm.ImpactMarkers.ActiveShipMarker(0);
            Assert.AreSame(asteroid.transform, landing.transform.parent);
            Assert.AreEqual(Vector3.up, landing.LocalDirection);
            Assert.Less(Vector3.Distance(landing.transform.localPosition, Vector3.up * (asteroid.Radius + world.Config.detection.impactMarkerLift)), .002);
            Assert.IsNotNull(world.Catalog.invasionMarkerMaterial);
            Assert.AreSame(world.Catalog.invasionMarkerMaterial, landing.Ring.sharedMaterial);
            radar.Dismantle();
            world.SpawnBuildingLocal(asteroid, BuildingKind.Radar, Vector3.down);
            world.Config.radar.zoneRadius = asteroid.Radius * .1f;
            world.Gm.Detection.Invalidate();
            Assert.IsFalse(world.Gm.Detection.IsDetected(onAsteroid), "opposite local landing point is outside the real small-body coverage");
        }

        [Test]
        public void SoonestLimitAndBothPoolsAreSeparateFromMeteors_AndHideLandedOrDestroyedShipsWithoutGrowingAgain()
        {
            world.Config.detection.baseAltitude = 3000;
            var ships = new List<InvasionShip>();
            for (int i = 0; i < 6; i++) ships.Add(Ship(world.Planet, 1000 + i * 40, Vector3.up));
            AimAt(ships[0]);
            Meteor meteor = world.SpawnMeteor(MeteorSize.Small, world.Planet.Center + Vector3.up * (world.Planet.Radius + 100));
            var sorted = new List<InvasionShip>();
            Assert.AreEqual(4, world.Gm.Detection.CopySoonestShips(sorted, 4));
            for (int i = 0; i < 4; i++) Assert.AreSame(ships[i], sorted[i]);
            Refresh();
            Assert.AreEqual(1, hud.DetectionMarkerCount); Assert.AreSame(meteor, hud.DetectionMarkerMeteor(0));
            Assert.AreEqual(4, hud.InvasionMarkerCount); Assert.AreEqual(4, hud.InvasionMarkerPoolSize);
            Assert.AreEqual(1, world.Gm.ImpactMarkers.ActiveCount);
            Assert.AreEqual(4, world.Gm.ImpactMarkers.ShipActiveCount);
            Assert.AreNotSame(world.Gm.ImpactMarkers.ActiveMarker(0), world.Gm.ImpactMarkers.ActiveShipMarker(0));
            Assert.AreEqual(world.Config.invasion.markerRadius, world.Gm.ImpactMarkers.ActiveShipMarker(0).RingRadius);
            ships[0].SimStep(25);
            Assert.IsFalse(ships[0].IsPresent, "actual descent reached the landing phase");
            Refresh(); Assert.AreSame(ships[1], hud.InvasionMarkerShip(0));
            foreach (InvasionShip ship in ships) ship.Despawn();
            Refresh(); Assert.AreEqual(0, hud.InvasionMarkerCount); Assert.AreEqual(0, world.Gm.ImpactMarkers.ShipActiveCount);
            Assert.AreEqual(4, hud.InvasionMarkerPoolSize); Assert.AreEqual(4, world.Gm.ImpactMarkers.ShipPoolSize);
            Assert.AreEqual(1, hud.DetectionMarkerCount, "ship state changes do not change meteor membership");
        }

        [UnityTest]
        public IEnumerator ActualWideCanvasHasTwoFittingAlertRowsAndNonOverlappingShipMarkers()
        {
            foreach (Vector2Int resolution in new[] { new Vector2Int(1920, 1080), new Vector2Int(3440, 1440) })
            {
                if (target != null) { camera.targetTexture = null; target.Release(); Object.DestroyImmediate(target); }
                target = new RenderTexture(resolution.x, resolution.y, 16); target.Create(); camera.targetTexture = target;
                hud.AttachToCamera(camera);
                yield return null; yield return null;
                world.Config.detection.baseAltitude = 3000;
                InvasionShip first = Ship(world.Planet, 1000, Vector3.up);
                InvasionShip second = Ship(world.Planet, 1000, Vector3.up);
                AimAt(first); world.Gm.Sim.SetMultiplierIndex(Array.IndexOf(world.Config.devTools.timeMultipliers, 64));
                Refresh(); Canvas.ForceUpdateCanvases();
                string[] lines = hud.WaveContent.Split('\n');
                Assert.AreEqual(2, lines.Length); StringAssert.Contains("침공 착륙", lines[0]);
                StringAssert.Contains("(+1)", lines[0]); StringAssert.Contains("<b>x64", lines[0]);
                StringAssert.StartsWith("운석 착탄까지 ", lines[1]);
                RectTransform panel = (RectTransform)hud.Canvas.transform.Find("TopRight");
                Text label = panel.Find("Wave").GetComponent<Text>();
                Assert.AreEqual(new Vector2(430, 92), panel.rect.size);
                Assert.LessOrEqual(label.preferredWidth, ((RectTransform)label.transform).rect.width);
                Assert.LessOrEqual(label.preferredHeight, ((RectTransform)label.transform).rect.height);
                Assert.AreEqual(2, hud.VisibleInvasionMarkerCount);
                Assert.AreEqual(hud.InvasionMarkerProjectedViewport(0), hud.InvasionMarkerProjectedViewport(1), "positive setup: two actual actors share the same screen projection");
                Assert.IsFalse(hud.InvasionMarkerBounds(0).Overlaps(hud.InvasionMarkerBounds(1)), "same projection must still produce two disjoint labels");
                Vector2 size = ((RectTransform)hud.Canvas.transform).rect.size;
                for (int i = 0; i < 2; i++)
                {
                    Rect bounds = hud.InvasionMarkerBounds(i);
                    Assert.That(bounds.xMin, Is.GreaterThanOrEqualTo(0)); Assert.That(bounds.yMin, Is.GreaterThanOrEqualTo(0));
                    Assert.LessOrEqual(bounds.xMax, size.x); Assert.LessOrEqual(bounds.yMax, size.y);
                    foreach (string name in new[] { "TopLeft", "TopCenter", "TopRight", "Crosshair" })
                    {
                        RectTransform occupied = (RectTransform)hud.Canvas.transform.Find(name);
                        var corners = new Vector3[4]; occupied.GetWorldCorners(corners);
                        RectTransform root = (RectTransform)hud.Canvas.transform;
                        Vector3 bottom = root.InverseTransformPoint(corners[0]), top = root.InverseTransformPoint(corners[2]);
                        Rect actualPanel = Rect.MinMaxRect(bottom.x - root.rect.xMin, root.rect.yMax - top.y,
                            top.x - root.rect.xMin, root.rect.yMax - bottom.y);
                        Assert.IsFalse(bounds.Overlaps(actualPanel), "actual ship marker avoids actual " + name);
                    }
                }
                first.Despawn(); second.Despawn(); Refresh();
                world.Gm.Sim.SetMultiplierIndex(0);
            }
        }

        [Test]
        public void ActualShipAlertMarkersAndLandingRingsAreAllocationFreeAfterWarmup_AndTheirStringsStayCached()
        {
            world.Config.detection.baseAltitude = 3000;
            InvasionShip ship = Ship(world.Planet, 1000, Vector3.up); AimAt(ship);
            for (int i = 0; i < 8; i++) Refresh();
            int waveWrites = hud.WaveWriteCount, labelWrites = hud.InvasionMarkerLabelWrites;
            string wave = hud.WaveContent, marker = hud.InvasionMarkerLabel(0);
            object keep = null;
            Assert.Greater(HudAllocationPlayTests.MeasureBytes(200, () => keep = new byte[2048]), 0, "allocation counter positive control");
            GC.KeepAlive(keep);
            Assert.AreEqual(0, HudAllocationPlayTests.MeasureMinBytes(1000, Refresh));
            Assert.AreEqual(waveWrites, hud.WaveWriteCount); Assert.AreEqual(labelWrites, hud.InvasionMarkerLabelWrites);
            Assert.AreSame(wave, hud.WaveContent); Assert.AreSame(marker, hud.InvasionMarkerLabel(0));
            ship.SimStep(1);
            Refresh(); Assert.Greater(hud.WaveWriteCount, waveWrites); Assert.Greater(hud.InvasionMarkerLabelWrites, labelWrites);
        }

        [Test]
        public void AllThreeDefensePanelsCachePriorityAndActualEnemyKind_WithinTheirSixRows()
        {
            var defenses = new Building[] { world.SpawnTurret(Vector3.up), world.SpawnMissileLauncher(Vector3.right), world.SpawnLaser(Vector3.forward) };
            // 9차 5단계: 전력이 없는 미사일 발사대는 표적 대신 쏘지 못하는 이유('전력 부족')를 보인다. 이 시험은 표적 종류 표시를 보므로 발사대에 전력을 준다
            // (전력 없음 글자는 HudTargetCachePlayTests 가 따로 확인한다). 포탑 · 레이저는 전력과 무관하게 표적을 보인다.
            world.PowerUp(defenses[1]);
            Enemy enemy = Enemy.Spawn(world.Gm, EnemyKind.Spider, world.Planet, Vector3.down);
            Assert.IsNotNull(enemy);
            Meteor meteor = world.SpawnMeteor(MeteorSize.Small, world.Planet.Center + Vector3.up * (world.Planet.Radius + 100));
            PlayerInteractor interactor = world.Gm.Player.GetComponent<PlayerInteractor>();
            PropertyInfo aim = typeof(PlayerInteractor).GetProperty("AimedBuilding");
            Text label = hud.Canvas.transform.Find("Target/TargetText").GetComponent<Text>();
            foreach (Building building in defenses)
            {
                aim.SetValue(interactor, building);
                FieldInfo targetField = building.GetType().GetField("target", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.IsNotNull(targetField);
                targetField.SetValue(building, meteor); hud.RefreshNow();
                int previous = hud.TargetRebuildCount;
                targetField.SetValue(building, enemy); hud.RefreshNow();
                Assert.AreEqual(previous + 1, hud.TargetRebuildCount, "two present target kinds must not share a stale boolean cache key");
                StringAssert.Contains("지상 적 조준 중", label.text);
                IPrioritizedDefense priority = (IPrioritizedDefense)building;
                foreach (string expected in new[] { "가장 가까운 것", "적 우선", "운석 우선" })
                {
                    hud.RefreshNow(); StringAssert.Contains(expected, label.text);
                    Assert.LessOrEqual(label.text.Split('\n').Length, 6);
                    Assert.AreEqual(new Vector2(540, 188), ((RectTransform)label.transform.parent).rect.size);
                    Assert.LessOrEqual(label.preferredWidth, ((RectTransform)label.transform).rect.width);
                    Assert.LessOrEqual(label.preferredHeight, ((RectTransform)label.transform).rect.height);
                    previous = hud.TargetRebuildCount; string saved = label.text;
                    for (int i = 0; i < 20; i++) hud.RefreshNow();
                    Assert.AreEqual(previous, hud.TargetRebuildCount); Assert.AreSame(saved, label.text);
                    priority.CycleTargetMode();
                }
                Assert.AreEqual(TurretTargetMode.Nearest, priority.TargetMode);
                targetField.SetValue(building, null); hud.RefreshNow(); StringAssert.Contains("없음", label.text);
            }
            enemy.Despawn();
        }
    }
}
