using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    public sealed class Phase8ShotFeedbackPlayTests
    {
        TestWorld world;
        [TearDown] public void Cleanup() => world?.Dispose();

        static float Angle(Vector3 a, Vector3 b) =>
            Mathf.Atan2(Vector3.Cross(a, b).magnitude, Vector3.Dot(a, b)) * Mathf.Rad2Deg;

        static string Channels(Vector4 value) =>
            $"({value.x:G9},{value.y:G9},{value.z:G9},{value.w:G9})";

        static void AssertSameChannelBits(Vector4 expected, Vector4 actual, string step)
        {
            for (int channel = 0; channel < 4; channel++)
                Assert.AreEqual(BitConverter.SingleToInt32Bits(expected[channel]),
                    BitConverter.SingleToInt32Bits(actual[channel]), $"{step} channel {channel}");
        }

        static LineRenderer[] Tracers() => FxRunner.Instance.GetComponentsInChildren<LineRenderer>()
            .Where(line => line.name == "Tracer").ToArray();

        [TestCase(CombatTargetKind.GroundEnemy)]
        [TestCase(CombatTargetKind.Nest)]
        [TestCase(CombatTargetKind.Meteor)]
        [TestCase(CombatTargetKind.InvasionShip)]
        public void DamageToLivingTarget_SelectsHitThenKillClipAndRestoresMaterialOverride(CombatTargetKind kind)
        {
            world = TestWorld.Create();
            PistolWeapon gun = world.SpawnPlayer(Vector3.up).GetComponent<PistolWeapon>();
            Vector3 direction = Vector3.forward;
            ICombatTarget target;
            switch (kind)
            {
                case CombatTargetKind.GroundEnemy:
                    target = Enemy.Spawn(world.Gm, EnemyKind.Spider, world.Planet, direction); break;
                case CombatTargetKind.Nest:
                    target = Nest.Spawn(world.Gm, world.Planet, direction, 700); break;
                case CombatTargetKind.InvasionShip:
                    target = InvasionShip.Spawn(world.Gm, world.Planet, direction, 1, 0); break;
                default:
                    target = world.SpawnMeteor(MeteorSize.Small, world.SurfacePoint(direction) + direction * 50f); break;
            }
            Assert.IsNotNull(target);
            var actor = (Component)target;
            var renderer = actor.GetComponentInChildren<MeshRenderer>();
            Assert.IsNotNull(renderer);
            int property = Shader.PropertyToID("_BaseColor");
            var block = new MaterialPropertyBlock();
            Color original = new Color(.1f, .7f, .2f);
            block.SetColor(property, original);
            Vector4 fixtureColor = block.GetColor(property), fixtureRaw = block.GetVector(property);
            renderer.SetPropertyBlock(block);
            renderer.GetPropertyBlock(block);
            Vector4 beforeColor = block.GetColor(property), beforeRaw = block.GetVector(property);
            AssertSameChannelBits(fixtureColor, beforeColor, "setting the renderer property block");
            AssertSameChannelBits(fixtureRaw, beforeRaw, "setting the raw renderer property");
            Ray ray = new Ray(target.TargetPosition + direction * 50f, -direction);
            float before = target.Health;
            Assert.IsTrue(gun.Fire(ray));
            Assert.That(target.Health, Is.EqualTo(before - world.Config.pistol.damage).Within(.001f));
            Assert.IsTrue(gun.MarkerVisible); Assert.IsFalse(gun.LastHitKilled);
            AudioSource audio = gun.GetComponent<AudioSource>();
            Assert.IsNotNull(world.Catalog.pistolHit); Assert.IsNotNull(world.Catalog.pistolKill);
            Assert.AreNotSame(world.Catalog.pistolHit, world.Catalog.pistolKill);
            Assert.AreSame(world.Catalog.pistolHit, audio.clip);
            renderer.GetPropertyBlock(block);
            Assert.AreEqual(world.Config.shotFeedback.flashColor, block.GetColor(property));
            actor.GetComponent<ShotTargetFlash>().enabled = false;
            renderer.GetPropertyBlock(block);
            Vector4 afterColor = block.GetColor(property), afterRaw = block.GetVector(property);
            Metric.Log($"[P8SHOT_MPB] {kind} space={QualitySettings.activeColorSpace} input={Channels(original)} " +
                       $"blockColor={Channels(fixtureColor)} beforeColor={Channels(beforeColor)} afterColor={Channels(afterColor)} " +
                       $"blockRaw={Channels(fixtureRaw)} beforeRaw={Channels(beforeRaw)} afterRaw={Channels(afterRaw)}");
            AssertSameChannelBits(beforeColor, afterColor, "restoring the original renderer colour");
            AssertSameChannelBits(beforeRaw, afterRaw, "restoring the original raw renderer property");
            world.Config.pistol.damage = target.Health;
            Assert.IsTrue(gun.Fire(ray)); Assert.IsFalse(target.IsAlive);
            Assert.IsTrue(gun.LastHitKilled && gun.MarkerVisible);
            Assert.AreSame(world.Catalog.pistolKill, audio.clip);
        }

        [Test]
        public void EmptyRaySurfaceZeroDamageAndAlreadyKilledTarget_DoNotCreateFeedback()
        {
            world = TestWorld.Create();
            PlayerController player = world.SpawnPlayer(Vector3.up);
            PistolWeapon gun = player.GetComponent<PistolWeapon>();
            Vector3 eye = player.transform.position + player.transform.up * world.Config.player.eyeHeight;
            Ray upRay = new Ray(eye, player.transform.up);
            Assert.IsFalse(gun.Fire(upRay));
            Assert.IsTrue(gun.Fire(new Ray(eye, -player.transform.up)));
            Meteor meteor = world.SpawnMeteor(MeteorSize.Small, upRay.GetPoint(30));
            world.Config.pistol.damage = 0;
            Assert.IsTrue(gun.Fire(upRay)); Assert.IsTrue(meteor.IsAlive);
            world.Config.pistol.damage = 10;
            meteor.TakeDamage(meteor.Health);
            Assert.IsFalse(meteor.IsAlive);
            gun.Fire(upRay);
            Assert.IsFalse(gun.MarkerVisible); Assert.IsFalse(gun.LastHitKilled);
            Assert.IsNull(gun.GetComponent<AudioSource>());
        }

        [Test]
        public void LandedInvaderContactHasNoDamageOrFeedback()
        {
            world = TestWorld.Create();
            var ship = InvasionShip.Spawn(world.Gm, world.Planet, Vector3.forward, 1, 0);
            var gun = world.SpawnPlayer(Vector3.up).GetComponent<PistolWeapon>();
            ship.SimStep(world.Config.invasion.startAltitude / world.Config.invasion.descentSpeed);
            Assert.AreEqual(InvasionShipState.Landed, ship.State);
            Ray ray = new Ray(ship.TargetPosition + ship.transform.up * 40f, -ship.transform.up);
            Assert.IsTrue(Hitscan.Cast(ray, world.Config.pistol.range, gun.transform, out var hit));
            Assert.AreSame(ship, hit.collider.GetComponentInParent<InvasionShip>());
            float hp = ship.Health;
            Assert.IsTrue(gun.Fire(ray));
            Assert.AreEqual(hp, ship.Health); Assert.IsFalse(gun.MarkerVisible);
            Assert.IsNull(gun.GetComponent<AudioSource>());
        }

        [UnityTest]
        public IEnumerator SurvivingTargetFlashExpiresRestoresPropertiesAndReusesSameComponent()
        {
            world = TestWorld.Create(c => { c.planet.rotationSpeedDeg = 0; c.meteors[0].fallSpeed = 0; });
            var player = world.SpawnPlayer(Vector3.up);
            var gun = player.GetComponent<PistolWeapon>();
            Ray ray = new Ray(player.transform.position + player.transform.up * world.Config.player.eyeHeight, player.transform.up);
            var meteor = world.SpawnMeteor(MeteorSize.Small, ray.GetPoint(30));
            var renderer = meteor.GetComponentInChildren<MeshRenderer>();
            int unrelated = Shader.PropertyToID("_TestField");
            var block = new MaterialPropertyBlock();
            block.SetFloat(unrelated, .625f); renderer.SetPropertyBlock(block);
            Assert.IsTrue(gun.Fire(ray));
            var flash = meteor.GetComponent<ShotTargetFlash>(); Assert.IsTrue(flash.enabled);
            yield return new WaitForSecondsRealtime(world.Config.shotFeedback.flashSeconds + .02f);
            yield return null;
            Assert.IsTrue(meteor.IsAlive); Assert.IsFalse(flash.enabled);
            renderer.GetPropertyBlock(block);
            Assert.AreEqual(.625f, block.GetFloat(unrelated));
            Assert.IsFalse(block.HasColor(Shader.PropertyToID("_BaseColor")), "the original property block had no colour override");
            Assert.IsTrue(gun.Fire(ray));
            Assert.IsTrue(flash.enabled); Assert.AreEqual(1, meteor.GetComponents<ShotTargetFlash>().Length);
        }

        [TestCase(10f)]
        [TestCase(50f)]
        [TestCase(350f)]
        public void RotatingPlanet_ActualPistolTraceTracksCameraRayAndOffsetMuzzle(float distance)
        {
            world = TestWorld.Create(withPlayer: true);
            world.CreateCamera();
            Planet planet = world.Planet;
            PlayerController player = world.Gm.Player;
            Vector3 equator = Vector3.Cross(planet.Axis, Vector3.forward).normalized;
            player.EnterBody(planet, planet.transform.InverseTransformDirection(equator), 0f, planet.Axis);
            var rig = player.GetComponent<PlayerCameraRig>();
            var gun = player.GetComponent<PistolWeapon>();
            Ray fired = rig.AimRay;
            Meteor meteor = world.SpawnMeteor(MeteorSize.Small, fired.GetPoint(distance));
            float hp = meteor.Health;
            Assert.IsTrue(gun.Fire(fired)); Assert.Less(meteor.Health, hp);
            LineRenderer line = Tracers().Single();
            Vector3 oldEnd = line.GetPosition(1);
            Assert.That(Vector3.Distance(line.GetPosition(0), gun.TracerStart(fired)), Is.LessThan(.001f));
            for (int frame = 0; frame < 3; frame++)
            {
                planet.Step(1f / 60f);
                FxRunner.Instance.Tick(1f / 60f);
            }
            Ray now = rig.AimRay;
            Vector3 start = line.GetPosition(0), end = line.GetPosition(1);
            float fixedWorldError = Angle(now.direction, oldEnd - now.origin);
            float actualError = Angle(now.direction, end - now.origin);
            float parallax = Angle(now.direction, end - start);
            Assert.IsTrue(line.gameObject.activeSelf);
            Assert.Greater(fixedWorldError, .25f, "The same stored world endpoint visibly drifts");
            Assert.Less(actualError, .02f, "The endpoint stays on the reticle ray after spin");
            Assert.Less(Vector3.Distance(start, gun.TracerStart(now)), .002f, "The start stays at the offset muzzle");
            Assert.Greater(parallax, .005f, "The physical muzzle is offset from the eye");
            Metric.Log($"[P8TRACE] target={distance:F0}m sample=0.05s oldWorldError={fixedWorldError:F6}deg " +
                       $"bodyFrameError={actualError:F6}deg muzzleParallax={parallax:F6}deg");
        }

        [Test]
        public void ActualTurretTraceRotatesWithItsBody()
        {
            world = TestWorld.Create();
            Turret turret = world.SpawnTurret(TestWorld.Dir(0, 90));
            world.Gm.Power.Connect(world.SpawnExtractor(TestWorld.Dir(40, 80), 1, 1), turret);
            world.SpawnMeteor(MeteorSize.Small, turret.transform.position + turret.transform.up * 30);
            for (int i = 0; i < 250 && turret.ShotsFired == 0; i++) turret.Tick(.02f);
            Assert.AreEqual(1, turret.ShotsFired);
            LineRenderer line = Tracers().Single();
            Transform frame = world.Planet.transform;
            Vector3 a = frame.InverseTransformPoint(line.GetPosition(0)), b = frame.InverseTransformPoint(line.GetPosition(1));
            Vector3 oldEnd = line.GetPosition(1);
            world.Planet.Step(.1f);
            FxRunner.Instance.Tick(.1f);
            Assert.Greater(Vector3.Distance(line.GetPosition(1), oldEnd), .5f);
            Assert.Less(Vector3.Distance(frame.TransformPoint(a), line.GetPosition(0)), .002f);
            Assert.Less(Vector3.Distance(frame.TransformPoint(b), line.GetPosition(1)), .002f);
        }

        [Test]
        public void MovingBodyAndDestroyedOwner_TransientLineRecyclesBackToWorldSpace()
        {
            world = TestWorld.Create();
            var owner = new GameObject("Transit");
            world.Track(owner);
            var body = owner.AddComponent<TestBody>();
            body.StartOrbit(Vector3.zero, 1300, 17, 9);
            Vector3 a = new Vector3(3, 22, 11), b = new Vector3(4, 29, 13);
            Fx.Tracer(owner.transform.TransformPoint(a), owner.transform.TransformPoint(b), owner.transform);
            LineRenderer line = Tracers().Single();
            body.StepViaMoveTo(.01f); FxRunner.Instance.Tick(.01f);
            Assert.Less(Vector3.Distance(line.GetPosition(1), owner.transform.TransformPoint(b)), .002f);
            Vector3 last = line.GetPosition(1);
            Object.DestroyImmediate(owner);
            FxRunner.Instance.Tick(.001f);
            Assert.AreEqual(last, line.GetPosition(1));
            FxRunner.Instance.Tick(world.Config.fx.tracerSeconds + .01f);
            Fx.Tracer(a, b);
            Assert.AreSame(line, Tracers().Single());
            FxRunner.Instance.Tick(.001f);
            Assert.AreEqual(a, line.GetPosition(0)); Assert.AreEqual(b, line.GetPosition(1));
        }

        [UnityTest]
        public IEnumerator RealHudAndPistol_ShowHitAndKillGlyphsThenExpire_Screenshots()
        {
            world = TestWorld.Create(c => { c.planet.rotationSpeedDeg = 0; c.meteors[0].fallSpeed = 0; }, withPlayer: true);
            Camera camera = world.CreateCamera();
            GameObject ui = new GameObject("Shot HUD"); world.Track(ui);
            var hud = ui.AddComponent<HudView>();
            yield return null;
            hud.AttachToCamera(camera);
            var gun = world.Gm.Player.GetComponent<PistolWeapon>();
            var rig = gun.GetComponent<PlayerCameraRig>();
            Ray ray = rig.AimRay;
            Meteor meteor = world.SpawnMeteor(MeteorSize.Small, ray.GetPoint(15f));
            Transform marker = hud.Canvas.transform.Find("Crosshair/ShotMarker");
            Assert.IsNotNull(marker); Assert.IsFalse(marker.gameObject.activeSelf);
            var cameraTarget = new RenderTexture(1280, 720, 24);
            var destination = new RenderTexture(1280, 720, 24);
            RenderTexture oldTarget = camera.targetTexture;
            camera.targetTexture = cameraTarget;
            try
            {
                cameraTarget.Create(); destination.Create();
                Assert.IsTrue(gun.Fire(ray)); hud.RefreshNow();
                Assert.IsTrue(marker.gameObject.activeInHierarchy);
                Assert.IsFalse(marker.Find("KillDiamond").gameObject.activeSelf);
                Capture(camera, destination, marker.gameObject, hud, meteor, "p8s2_pistol_hit");
                world.Config.pistol.damage = meteor.Health;
                Assert.IsTrue(gun.Fire(ray)); hud.RefreshNow();
                Assert.IsTrue(marker.Find("KillDiamond").gameObject.activeInHierarchy);
                Capture(camera, destination, marker.gameObject, hud, null, "p8s2_pistol_kill");
                yield return new WaitForSecondsRealtime(world.Config.shotFeedback.killSeconds + .02f);
                hud.RefreshNow();
                Assert.IsFalse(marker.gameObject.activeSelf, "actual hit feedback has a limited lifetime");
            }
            finally
            {
                camera.targetTexture = oldTarget;
                Object.DestroyImmediate(cameraTarget); Object.DestroyImmediate(destination);
            }
        }

        static Rect ScreenBounds(Camera camera, RectTransform rect, Texture2D image)
        {
            var corners = new Vector3[4]; rect.GetWorldCorners(corners);
            Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity), max = -min;
            foreach (Vector3 corner in corners)
            {
                Vector3 viewport = camera.WorldToViewportPoint(corner);
                Vector2 pixel = new Vector2(viewport.x * image.width, viewport.y * image.height);
                min = Vector2.Min(min, pixel); max = Vector2.Max(max, pixel);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        static void CheckHealthPixels(Camera camera, Texture2D image, HudView hud, Action render, string name)
        {
            var panel = (RectTransform)hud.Canvas.transform.Find("TopCenter");
            var text = (RectTransform)panel.Find("LifeText");
            var bar = (RectTransform)panel.Find("LifeBarBg");
            Rect area = ScreenBounds(camera, panel, image);
            Rect textBox = ScreenBounds(camera, text, image), barBox = ScreenBounds(camera, bar, image);
            int x = Mathf.Clamp(Mathf.FloorToInt(area.xMin), 0, image.width - 1);
            int y = Mathf.Clamp(Mathf.FloorToInt(area.yMin), 0, image.height - 1);
            int w = Mathf.Clamp(Mathf.CeilToInt(area.xMax), x + 1, image.width) - x;
            int h = Mathf.Clamp(Mathf.CeilToInt(area.yMax), y + 1, image.height) - y;
            Assert.IsTrue(text.gameObject.activeInHierarchy && bar.gameObject.activeInHierarchy);
            Color[] firstRender = image.GetPixels(x, y, w, h);
            var textDraw = text.GetComponent<CanvasRenderer>();
            var barDraws = bar.GetComponentsInChildren<CanvasRenderer>();
            float textAlpha = textDraw.GetAlpha();
            float[] barAlphas = barDraws.Select(draw => draw.GetAlpha()).ToArray();
            void BarAlpha(bool show)
            {
                for (int i = 0; i < barDraws.Length; i++) barDraws[i].SetAlpha(show ? barAlphas[i] : 0f);
            }
            try
            {
                textDraw.SetAlpha(0); BarAlpha(false); render();
                Color[] alphaBackground = image.GetPixels(x, y, w, h);
                textDraw.SetAlpha(textAlpha); render();
                Color[] alphaText = image.GetPixels(x, y, w, h);
                textDraw.SetAlpha(0); BarAlpha(true); render();
                Color[] alphaBar = image.GetPixels(x, y, w, h);
                textDraw.SetAlpha(textAlpha); render();
                Color[] restored = image.GetPixels(x, y, w, h);
                int glyph = 0, fill = 0, common = 0, lostText = 0, lostFill = 0, restoredPixelDiff = 0;
                for (int i = 0; i < restored.Length; i++)
                {
                    bool ink = ((Vector4)(alphaText[i] - alphaBackground[i])).sqrMagnitude > .002f;
                    bool barInk = ((Vector4)(alphaBar[i] - alphaBackground[i])).sqrMagnitude > .002f;
                    if (ink) glyph++;
                    if (barInk) fill++;
                    if (ink && barInk) common++;
                    if (ink && ((Vector4)(firstRender[i] - alphaText[i])).sqrMagnitude > .002f) lostText++;
                    if (barInk && ((Vector4)(firstRender[i] - alphaBar[i])).sqrMagnitude > .002f) lostFill++;
                    if (!restored[i].Equals(firstRender[i])) restoredPixelDiff++;
                }
                int alphaBitsChanged = BitConverter.SingleToInt32Bits(textDraw.GetAlpha()) != BitConverter.SingleToInt32Bits(textAlpha) ? 1 : 0;
                for (int i = 0; i < barDraws.Length; i++)
                    if (BitConverter.SingleToInt32Bits(barDraws[i].GetAlpha()) != BitConverter.SingleToInt32Bits(barAlphas[i])) alphaBitsChanged++;
                Metric.Log($"[P8SHOT_HP_ALPHA] {name} glyph={glyph} bar={fill} overlap={common} lostGlyph={lostText} " +
                           $"lostBar={lostFill} restoredPixelDiff={restoredPixelDiff} restoredAlphaDiff={alphaBitsChanged}");
                Assert.Greater(glyph, 30, "The unchanged HP text geometry produces visible ink");
                Assert.Greater(fill, 30, "The unchanged HP bar geometry produces visible fill");
                Assert.AreEqual(0, common, "Text and bar masks do not intersect");
                Assert.AreEqual(0, lostText, "The saved first frame contains all isolated glyph pixels");
                Assert.AreEqual(0, lostFill, "The saved first frame contains all isolated bar pixels");
                Assert.AreEqual(0, restoredPixelDiff, "Restoring the alpha reproduces every first-frame HP pixel exactly");
                Assert.AreEqual(0, alphaBitsChanged, "Every renderer's original alpha is restored exactly");
            }
            finally { textDraw.SetAlpha(textAlpha); BarAlpha(true); }
            try
            {
                text.gameObject.SetActive(false); bar.gameObject.SetActive(false); render();
                Color[] background = image.GetPixels(x, y, w, h);
                text.gameObject.SetActive(true); render();
                Color[] textOnly = image.GetPixels(x, y, w, h);
                text.gameObject.SetActive(false); bar.gameObject.SetActive(true); render();
                Color[] barOnly = image.GetPixels(x, y, w, h);
                int glyphPixels = 0, barPixels = 0, overlapping = 0, lostGlyphs = 0, lostBar = 0;
                for (int i = 0; i < background.Length; i++)
                {
                    bool glyph = ((Vector4)(textOnly[i] - background[i])).sqrMagnitude > .002f;
                    bool fill = ((Vector4)(barOnly[i] - background[i])).sqrMagnitude > .002f;
                    if (glyph) glyphPixels++;
                    if (fill) barPixels++;
                    if (glyph && fill) overlapping++;
                    if (glyph && ((Vector4)(firstRender[i] - textOnly[i])).sqrMagnitude > .002f) lostGlyphs++;
                    if (fill && ((Vector4)(firstRender[i] - barOnly[i])).sqrMagnitude > .002f) lostBar++;
                }
                Metric.Log($"[P8SHOT_HP] {name} text={textBox:F3} bar={barBox:F3} " +
                           $"gap={barBox.xMin - textBox.xMax:F3}px glyphPixels={glyphPixels} barPixels={barPixels} " +
                           $"overlap={overlapping} firstRenderLostGlyph={lostGlyphs} firstRenderLostBar={lostBar}");
                Assert.Greater(glyphPixels, 30, "Visible HP text positive control");
                Assert.Greater(barPixels, 30, "Visible HP bar positive control");
                Assert.AreEqual(0, overlapping, "HP glyph ink is not covered by the bar");
                Assert.LessOrEqual(textBox.xMax, barBox.xMin, "The displayed HP label and bar occupy separate rectangles");
                Assert.AreEqual(0, lostGlyphs, "The saved first frame shows every visible HP glyph pixel");
                Assert.AreEqual(0, lostBar, "The saved first frame shows every visible HP bar pixel");
            }
            finally { text.gameObject.SetActive(true); bar.gameObject.SetActive(true); }
        }

        static void CheckFlashPixels(Camera camera, Texture2D image, Meteor target, Action render)
        {
            Vector3 center = camera.WorldToViewportPoint(target.TargetPosition);
            Vector3 edge = camera.WorldToViewportPoint(target.TargetPosition + camera.transform.right * target.HitRadius);
            int cx = Mathf.RoundToInt(center.x * image.width), cy = Mathf.RoundToInt(center.y * image.height);
            int radius = Mathf.CeilToInt(Mathf.Abs(edge.x - center.x) * image.width);
            Assert.Greater(radius, 12);
            int x = Mathf.Max(0, cx - radius), y = Mathf.Max(0, cy - radius);
            int w = Mathf.Min(image.width, cx + radius + 1) - x;
            int h = Mathf.Min(image.height, cy + radius + 1) - y;
            ShotTargetFlash flash = target.GetComponent<ShotTargetFlash>();
            Assert.IsTrue(flash != null && flash.enabled);
            // Only the surviving target's own material state changes. Hold the camera, HUD, tracer,
            // spark, lights and simulation tick constant, and omit the crosshair from the sample.
            render();
            Color[] lit = image.GetPixels(x, y, w, h);
            flash.enabled = false;
            try
            {
                render();
                Color[] original = image.GetPixels(x, y, w, h);
                int brighter = 0; float peak = 0;
                for (int row = 0; row < h; row++)
                for (int col = 0; col < w; col++)
                {
                    if (Mathf.Abs(x + col - cx) <= 12 && Mathf.Abs(y + row - cy) <= 12) continue;
                    int i = row * w + col;
                    Color difference = lit[i] - original[i];
                    float light = .2126f * difference.r + .7152f * difference.g + .0722f * difference.b;
                    if (light > .02f) brighter++;
                    peak = Mathf.Max(peak, light);
                }
                Metric.Log($"[P8SHOT_FLASH] region={w}x{h} reticleExcluded=25x25 brighterPixels={brighter} peakDelta={peak:F6}");
                Assert.Greater(brighter, 8, "The actual target brightens visibly away from the reticle");
            }
            finally { ShotTargetFlash.Show(target.gameObject, GameManager.Instance.Config.shotFeedback); }
        }

        static void Capture(Camera camera, RenderTexture destination, GameObject marker, HudView hud, Meteor target, string name)
        {
            RenderTexture previous = RenderTexture.active;
            var image = new Texture2D(destination.width, destination.height, TextureFormat.RGB24, false);
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = destination };
            void Render()
            {
                Canvas.ForceUpdateCanvases();
                RenderPipeline.SubmitRenderRequest(camera, request);
                RenderTexture.active = destination;
                image.ReadPixels(new Rect(0, 0, image.width, image.height), 0, 0); image.Apply();
            }
            try
            {
                // This is the first render after Fire + RefreshNow; no LateUpdate or fixture warm-up.
                Render();
                string folder = Environment.GetEnvironmentVariable("METEOR_SHOT_DIR");
                if (string.IsNullOrEmpty(folder)) folder = Path.Combine(Application.dataPath, "../TestResults/screenshots");
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), image.EncodeToPNG());
                const int box = 48;
                int x = (image.width - box) / 2, y = (image.height - box) / 2;
                Color[] visible = image.GetPixels(x, y, box, box);
                CheckHealthPixels(camera, image, hud, Render, name);
                marker.SetActive(false);
                Render();
                Color[] control = image.GetPixels(x, y, box, box);
                marker.SetActive(true);
                int changed = 0;
                for (int i = 0; i < control.Length; i++)
                    if (((Vector4)(control[i] - visible[i])).sqrMagnitude > .01f) changed++;
                Assert.Greater(changed, 8, "Visible hit marker must change actual pixels around the reticle");
                Metric.Log($"[SHOT] {Path.Combine(folder, name + ".png")} centerChanged={changed}");
                if (target != null) CheckFlashPixels(camera, image, target, Render);
            }
            finally { marker.SetActive(true); RenderTexture.active = previous; Object.DestroyImmediate(image); }
        }
    }
}
