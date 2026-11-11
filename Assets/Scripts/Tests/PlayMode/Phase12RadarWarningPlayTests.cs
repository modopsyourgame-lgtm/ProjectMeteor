using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ProjectMeteor.Tests
{
    public sealed partial class Phase6MapUiPlayTests
    {
        [UnityTest]
        public IEnumerator P12RadarWarning_TracksCoverageProjectionLifetimeAndAudio()
        {
            yield return Setup();
            gm.Player.GetComponent<PlayerCameraRig>().enabled = false;
            SetTargets(1280, 720);
            yield return null; yield return null;
            MapController map = gm.MapUi;
            map.Close();
            gm.Config.detection.baseAltitude = 100f;
            gm.Config.radar.zoneRadius = 800f;
            gm.Config.radar.altitudeBonus = 2000f;
            Vector3 local = gm.Planet.transform.InverseTransformPoint(gm.Player.transform.position).normalized;
            Vector3 direction = gm.Planet.transform.TransformDirection(local);
            Radar radar = world.SpawnRadar(direction);
            Extractor power = world.SpawnExtractor(world.Offset(direction, 25f, Vector3.forward));
            Meteor meteor = world.SpawnMeteor(MeteorSize.Small, world.SurfacePoint(direction) + direction * 1200f);
            meteor.SetPredictedImpact(local);
            CombatAudio audio = CombatAudio.Instance;
            Assert.IsNotNull(audio.ClipOf(CombatSound.MeteorWarning));
            audio.SetClock(100);
            int requested = audio.Requested(CombatSound.MeteorWarning), played = audio.Played(CombatSound.MeteorWarning);
            void RefreshWarning()
            {
                gm.Power.Refresh();
                gm.Detection.Refresh();
                hud.RefreshMarkersNow();
                hud.Compass.Refresh();
                map.RefreshNow();
            }
            RefreshWarning();
            Assert.IsFalse(gm.Detection.IsRadarWarning(meteor));
            Assert.IsFalse(hud.Compass.MeteorRow.gameObject.activeSelf);
            Assert.AreEqual(requested, audio.Requested(CombatSound.MeteorWarning));

            camera.farClipPlane = 4000f;
            camera.transform.position = gm.Player.transform.position + direction * gm.Config.player.eyeHeight;
            Vector3 line = (meteor.TargetPosition - camera.transform.position).normalized;
            camera.transform.rotation = Quaternion.LookRotation(line, Vector3.forward);
            Assert.IsTrue(gm.Power.Connect(power, radar));
            RefreshWarning();
            Assert.IsTrue(gm.Detection.IsRadarWarning(meteor));
            Assert.AreEqual(1, hud.VisibleDetectionMarkerCount);
            Assert.AreSame(meteor, hud.DetectionMarkerMeteor(0));
            Assert.IsTrue(gm.TryGetMapObserver(out MapObserver observer));
            string expected = "운석 " + Mathf.RoundToInt(Vector3.Distance(observer.Position.ToVector3(), meteor.TargetPosition))
                + "m · " + Mathf.CeilToInt(meteor.SecondsToImpact) + "초";
            Assert.AreEqual(expected, hud.DetectionMarkerLabel(0));
            var marker = hud.Canvas.transform.Find("DetectionMarkers/MeteorMarker0");
            Assert.IsNotNull(marker);
            var arrow = marker.Find("EdgeArrow").GetComponent<Text>();
            Assert.IsTrue(arrow.enabled);
            Assert.AreEqual("▼", arrow.text, "in-view warning differs from the invasion diamond");
            Assert.AreEqual(new Color(1f, .14f, .20f, 1f), arrow.color);
            Assert.IsFalse(marker.Find("Diamond").GetComponent<Image>().enabled);
            Assert.AreEqual(expected, hud.Compass.MeteorRow.Find("Meteor0Distance").GetComponent<Text>().text);
            Assert.IsTrue(hud.Compass.MeteorRow.Find("Meteor0Icon").gameObject.activeInHierarchy);
            Assert.AreEqual(requested + 1, audio.Requested(CombatSound.MeteorWarning));
            Assert.AreEqual(played + 1, audio.Played(CombatSound.MeteorWarning));
            yield return null; yield return null;
            Assert.AreEqual("▼", arrow.text, "the rendered marker is still in view");
            ReadAndSave("p12s3_meteor_warning_world");

            camera.transform.rotation = Quaternion.AngleAxis(120f, camera.transform.up) * camera.transform.rotation;
            RefreshWarning();
            Assert.IsTrue(arrow.enabled, "behind the camera becomes an edge arrow");
            Assert.AreEqual("▲", arrow.text);
            Assert.IsFalse(marker.Find("Diamond").GetComponent<Image>().enabled);
            Assert.IsTrue(hud.DetectionMarkerShown(0));
            yield return null; yield return null;
            Assert.AreEqual("▲", arrow.text, "the rendered marker is still off screen");
            ReadAndSave("p12s3_meteor_warning_edge");
            map.Open(); RefreshWarning();
            MapView view = map.View;
            Transform pin = view.ViewportRect.Find("Meteor warning");
            Assert.IsNotNull(pin);
            Assert.IsTrue(pin.gameObject.activeInHierarchy);
            Assert.AreEqual(expected, pin.Find("Distance").GetComponent<Text>().text);
            Assert.AreEqual(requested + 1, audio.Requested(CombatSound.MeteorWarning), "opening the map never replays the alert");
            yield return null; yield return null;
            ReadAndSave("p12s3_meteor_warning_map");

            meteor.SetPredictedImpact(-local); RefreshWarning();
            Assert.IsFalse(gm.Detection.IsRadarWarning(meteor));
            Assert.IsFalse(pin.gameObject.activeSelf);
            meteor.SetPredictedImpact(local); RefreshWarning();
            Assert.IsTrue(pin.gameObject.activeSelf);
            Assert.IsTrue(gm.Power.Disconnect(power, radar)); RefreshWarning();
            Assert.IsFalse(gm.Detection.IsRadarWarning(meteor));
            Assert.IsFalse(pin.gameObject.activeSelf);
            Assert.IsFalse(hud.Compass.MeteorRow.gameObject.activeSelf);
            Assert.IsTrue(gm.Power.Connect(power, radar)); RefreshWarning();
            Assert.IsTrue(pin.gameObject.activeSelf);
            Assert.AreEqual(requested + 1, audio.Requested(CombatSound.MeteorWarning), "reentry and restored power stay silent");

            Meteor concurrent = world.SpawnMeteor(MeteorSize.Small, world.SurfacePoint(direction) + direction * 1500f);
            concurrent.SetPredictedImpact(local); map.Close(); RefreshWarning();
            Assert.AreEqual(2, hud.VisibleDetectionMarkerCount);
            Assert.IsFalse(hud.DetectionMarkerBounds(0).Overlaps(hud.DetectionMarkerBounds(1)));
            Assert.AreEqual(requested + 2, audio.Requested(CombatSound.MeteorWarning));
            Assert.AreEqual(played + 1, audio.Played(CombatSound.MeteorWarning));
            Assert.AreEqual(1, audio.Cooldown(CombatSound.MeteorWarning));
            Assert.AreEqual(1, audio.ActiveOneShotsOf(CombatSound.MeteorWarning));
            audio.SetClock(100 + audio.Config.Get(CombatSound.MeteorWarning).minIntervalSeconds + .01);
            Meteor capped = world.SpawnMeteor(MeteorSize.Small, world.SurfacePoint(direction) + direction * 1700f);
            capped.SetPredictedImpact(local); RefreshWarning();
            Assert.AreEqual(requested + 3, audio.Requested(CombatSound.MeteorWarning));
            Assert.AreEqual(played + 1, audio.Played(CombatSound.MeteorWarning));
            Assert.AreEqual(1, audio.Dropped(CombatSound.MeteorWarning));
            Assert.AreEqual(1, audio.ActiveOneShotsOf(CombatSound.MeteorWarning));
            capped.TakeDamage(capped.Health);
            meteor.TakeDamage(meteor.Health); RefreshWarning();
            Assert.IsFalse(gm.Detection.IsRadarWarning(meteor));
            Assert.AreEqual(1, hud.VisibleDetectionMarkerCount);
            concurrent.Advance(concurrent.SecondsToImpact + 1f); RefreshWarning();
            Assert.IsFalse(gm.Detection.IsRadarWarning(concurrent));
            Assert.Zero(hud.VisibleDetectionMarkerCount);
            Assert.IsFalse(hud.Compass.MeteorRow.gameObject.activeSelf);
            Assert.AreEqual(requested + 3, audio.Requested(CombatSound.MeteorWarning));
        }
    }
}
