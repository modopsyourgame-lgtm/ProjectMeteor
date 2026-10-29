# P5 map A - Simulation time architecture and the meteor impact timer (spec Step 1)

Path legend (all refs repo-relative once expanded): `R/` = `Assets/Scripts/Runtime/`, `T/` = `Assets/Scripts/Tests/`, `E/` = `Assets/Scripts/Editor/`, `D/` = `Docs/`.
Tags: [VERIFIED] = I read those lines in this session. [INFERRED] = deduced / Unity-behaviour knowledge not provable offline.
Baseline: HEAD `7c5c01f [4차-5단계]`, working tree clean, EditMode 400/400, PlayMode 682/682 (D/Phase4Log.md:58).

## TL;DR

1. There is NO central tick. Every world system owns an `Update()` that calls a public dt-taking method with `Time.deltaTime`: Planet (R/Planet/Planet.cs:113-116), Asteroid (R/Planet/Asteroid.cs:136), WaveManager (R/Meteors/WaveManager.cs:47-50), Meteor (R/Meteors/Meteor.cs:260-263), Turret/Laser/MissileLauncher/NukeSilo (Turret.cs:84, Laser.cs:85, MissileLauncher.cs:68, NukeSilo.cs:42), Missile (Missile.cs:105), ShieldGenerator (ShieldGenerator.cs:164), Debris (Debris.cs:87). `GameManager.Update` only does `AdvancePlayTime(Time.deltaTime)` (R/Game/GameManager.cs:334) + input/cursor. Order is fixed only by `[DefaultExecutionOrder]` (-200 GM, -100 Planet, -50 Asteroid, -40 Ship, 0 Meteor/Wave/Shield, 3 Transmission, 5 Detection, 10 Turret/Laser/Launcher/Silo, 20 Missile, 30 HUD; D/DevNotes.md:99-111). Tests assert those numbers by reflection - do not renumber.
2. Runtime contains no coroutines, Invoke, FixedUpdate, unscaledDeltaTime, maximumDeltaTime or captureDeltaTime (grep). Only `SettingsMenu` touches `Time.timeScale` (0 on open, restores `previousTimeScale` on close; R/UI/SettingsMenu.cs:44-55). TimeManager: maxAllowedTimestep 0.3333, timeScale 1.
3. Tests do not run Update in `[Test]`: they call `Tick/Step/Advance(dt)` by hand in Update order. `TestWorld.StepFrame(dt)` = `AdvancePlayTime` + `Planet.Rotate` + `Asteroid.UpdateOrbit` ONLY (T/PlayMode/TestWorld.cs:151-156). 116 `[UnityTest]` real-loop tests exist (53 files; 18 use `Time.captureDeltaTime`, up to 0.5 s frames, which evidently is NOT clamped by maximumDeltaTime: AsteroidOrbitPlayTests.cs:351-354 needs 0.5 s frames to reach 2401 s inside a 6000-frame guard and the suite passes, D/Phase4Log.md:58; DevNotes.md:209).
4. Step-size behaviour at one step dt~1.07 s (x64 @60fps without sub-stepping): NO tunnelling anywhere that matters - Meteor fall/planet contact/spin interpolation, meteor-vs-asteroid, meteor-vs-dome and Missile hit are analytic or swept, already unit-tested up to dt 4-10 s. What breaks is cadence/fidelity: Turret fires max 1 shot per Tick (DPS drops to ~8 %), Laser overkill/target switching, Missile homing turn cap vanishes, NukeSilo scan/warning quantised, WaveManager spawn quantised (+ `float elapsed` drift), Debris Euler ~5 % early, Transmission/Detection sampled per step, FX flood.
5. Orbit/PlayTime/DropZone/ShieldModel/NukeSilo.reload/PowerNetwork are step-size independent (analytic or double accumulators; PowerNetwork is dirty-flag based).
6. RECOMMENDATION: own multiplier (do NOT use `Time.timeScale`) + one central `SimulationLoop` (order -150) that runs an interleaved, fixed-substep copy of the Update-order pipeline (n = M sub-steps per rendered frame, h = frame dt capped at hMax 1/60..1/30), snapshotting meteors/missiles/debris before spawn so new objects do not step in their spawn step. Existing per-system methods (`Tick/Advance/Step/Evaluate/Refresh`) already have the right shape; only gating one-liners in ~12 `Update()`s are needed (+ `Planet.Step`, Debris split).
7. Keep legacy path untouched at x1 ("Option H"): the driver takes over only when M>1 (or a test forces it). The shipped game then behaves exactly like today and the 682 PlayMode tests are the x1 regression; new A/B tests prove driver(M=64) == driver(M=1) == legacy loop. Compile-gate the whole driver with `#if UNITY_EDITOR || DEVELOPMENT_BUILD` + `GameConfig.devTools.enabled`.
8. Player/camera/pistol/UI/FX stay on real `Time.deltaTime` automatically with an own multiplier (player clamps dt to 0.05, PlayerController.cs:278; ship clamps 0.3 and sub-steps itself, SpaceshipSystem.cs:20,267 / Spaceship.cs:29-30,301).
9. KEY CONFLICT: `[` and `]` are already the wire-pole Mk2/Mk3 build tools (`GameInput.NumberFromKeys` 13/14, R/Game/GameInput.cs:62-63; consumed only when the build menu is open, BuildController.cs:84-103; asserted by T/EditMode/RelayRulesAndTextTests.cs:167-168). Recommended: time keys act only while the build menu is closed, through a NEW `IInputSource` member (`int TimeScaleStepPressed`), leaving `NumberFromKeys` untouched. `FakeInput` (TestWorld.cs:10) must implement every new member.
10. HUD: the wave text is built inline in `HudView.RefreshTopBars` (R/UI/HudView.cs:410-421, label created :249-251) inside the fixed 430x92 TopRight panel; tests pin that size (HudLayoutTests.cs:60-62,85-88). Replace line 2 text, put the "x16" tag on line 1 (no new panel, no layout-test change). A 3rd line or new row breaks the 6 px slack between Status bottom (440) and Target top (446) at 1080p (HudLayout.cs:81-84).
11. ETA: soonest = min over `Meteor.Active` of `Meteor.SecondsToImpact` = max(0,(|p-c|-(R+r))/v) (Meteor.cs:174-182) - planet spin/atmosphere irrelevant; add pending (not yet spawned) meteors for exactness; fall times 177.75 / 266.58 / 399.75 s (small/medium/large, spawn alt 8000 m). Next-wave first impact = `TimeToNextWave` + fall(smallest eligible size) (+ E[min spawn offset] = spread/(count+1)); exact only when `spawnSpreadSeconds==0` and one eligible size, because size and offset are random draws made in `StartWave` (WaveManager.cs:80-85).
12. Cost at x64: per sub-step ~0.28 ms (60 meteors/40 buildings/5 asteroids) to ~0.4 ms (240 meteors) (D/Phase2Log.md:1265,270) => 64 steps = 18-26 ms/frame at hMax 1/60, half at 1/30. Needs a `maxStepsPerFrame` cap + effective-multiplier readout. `CelestialBody.MoveTo` does `Physics.SyncTransforms()` every call (CelestialBody.cs:86): 6 bodies x 64 = 384 syncs/frame - optional deferral.
13. Config: add `DevToolsConfig devTools` group + migration Step 23 (R/Config/GameConfig.cs, E/GameConfigMigrations.cs:158-161 is the current last step 22; asset schemaVersion is 22). Runtime has zero `#if` today and `unity-run.ps1` has no Standalone compile -> release-gate can only be proven by a new test (optional `PlayerBuildInterface.CompilePlayerScripts`).
14. Cross-lane traps: (a) DefenseScenarioPlayTests assumes 5 waves in 650 s (DefenseScenarioPlayTests.cs:26,153-157) - impossible with a 300 s wave interval; (b) tests freeze objects with `enabled=false` (VisualSmokePlayTests.cs:101,242,389; NukeModelVisualPlayTests.cs:39; FinalPerformancePlayTests.cs:1304,1409) so the driver MUST honour `isActiveAndEnabled`; (c) new 5차 timers should be PlayTime deadlines, not accumulators.

---

## 1. Inventory

### 1.1 Every Time.* use in Assets/Scripts/Runtime (A1)  [VERIFIED by grep `Time\.\w+` over R/, 40 hits]

| # | file:line | API | purpose | accumulates dt vs compares stamps |
|---|---|---|---|---|
| 1 | R/Game/GameManager.cs:334 | `Time.deltaTime` | `AdvancePlayTime(Time.deltaTime)`; `PlayTime` is `double` (:104), only while `State==Playing` (:109) | accumulates (double += float) |
| 2 | R/Game/GameManager.cs:131, 380 | `Time.unscaledTime` | toast visibility: `ToastVisible => unscaledTime < toastUntil`; `Toast()` sets `toastUntil = unscaledTime + fx.toastSeconds` | stamp compare, real time (pause-proof) |
| 3 | R/Game/GameManager.cs:139, 367 | `Time.frameCount` | `InputLive` ignores the frame that locked the cursor | frame-id compare |
| 4 | R/Planet/Planet.cs:115 | `Time.deltaTime` | `Rotate(RotationSpeedDeg * Time.deltaTime)` if rate!=0 and not dead; `spinDegrees` is double (:25) | accumulates (double) |
| 5 | R/Meteors/Meteor.cs:262 | `Time.deltaTime` | `Advance(dt)`: `fallDistance -= fallSpeed*dt` (double, :277,:321); cosmetic spin :326 | closed-form along a ray, no float drift (state = dir + double distance, :57-63) |
| 6 | R/Meteors/WaveManager.cs:49 | `Time.deltaTime` | `Tick(dt)`: `elapsed += dt` (**float**, :24,:55), `TimeToNextWave -= dt` (float, :58), one `StartWave` per Tick (:59-62) | accumulates |
| 7 | R/Meteors/Debris.cs:89-90 | `Time.deltaTime` | `Fall(dt)` semi-implicit Euler `fallSpeed += g*dt; localRadius -= fallSpeed*dt` (:100-101); cosmetic spin :90 | accumulates |
| 8 | R/Buildings/Turret.cs:86 | `Time.deltaTime` | `Tick(dt)`: `fireTimer` (:112,:117), `Rig.Aim(..., turnSpeedDeg*dt)` (:108) | accumulates + carry-over; max 1 `Fire` per Tick |
| 9 | R/Buildings/Laser.cs:87 | `Time.deltaTime` | `Tick(dt)`: `damage = dps*dt*eff` (:136), `sparkTimer -= dt` (:129) | accumulates |
| 10 | R/Buildings/MissileLauncher.cs:70 | `Time.deltaTime` | `Tick(dt)`: `reloadRemaining -= dt*eff` (:81); max 1 launch per Tick (:91) | accumulates + carry-over |
| 11 | R/Buildings/NukeSilo.cs:42 | `Time.deltaTime` | `Tick(dt)`: `reload` (double, :65), `warning` (double, :84), `refresh -= dt` (:97), `notice` (:64), hatch close (:130) | accumulates; one state transition per Tick |
| 12 | R/Buildings/Missile.cs:107 | `Time.deltaTime` | `Step(dt)`: `Age += dt` (:120), `RotateTowards(.. turnSpeedDeg*dt)` (:131), `to = from + dir*speed*dt` (:134); `StepPoint` (:173-202) | Euler per step (hit test is swept) |
| 13 | R/Buildings/ShieldGenerator.cs:166 | `Time.deltaTime` | `Tick(dt)` -> `ShieldModel.Tick(double dt,double eff)` (R/Core/ShieldModel.cs:98-123); flash decay :174 | double accumulators |
| 14 | R/Buildings/Radar.cs:52 | `Time.deltaTime` | `SpinDish(dt)` cosmetic (:56-63) | cosmetic |
| 15 | R/Buildings/ExtractorMotion.cs:65 | `Time.deltaTime` | `Tick(dt, satisfaction)` cosmetic (:83-114) | cosmetic |
| 16 | R/Game/Fx.cs:256 | `Time.deltaTime` | `FxRunner.Tick(dt)` pooled item `Life -= dt` (:271) | accumulates, visual |
| 17 | R/Game/NukeEffects.cs:55, 67 | `Time.deltaTime`, `Time.time` | `Tick(dt)` pulse/cloud ages (:75,:92); `FirstSirenTime = Time.time` (test observable, NukeEffectsPlayTests.cs:54) | visual |
| 18 | R/Player/PlayerController.cs:278 | `Mathf.Min(Time.deltaTime, 0.05f)` | player `Step` (real time) | accumulates |
| 19 | R/Player/PistolWeapon.cs:29 | `Time.deltaTime` | `cooldown -= Time.deltaTime`, then `cooldown = 1/fireRate` (:37) | accumulates (real time) |
| 20 | R/Player/PlayerCameraRig.cs:73 | `Time.deltaTime` | `Place(dt)` camera blend | visual |
| 21 | R/Spaceship/SpaceshipSystem.cs:267, 315 | `Mathf.Min(Time.deltaTime, MaxFrameSeconds)`, `Time.deltaTime` | ship `Tick`; chase camera; `MaxFrameSeconds = 0.3f` (:20) | ship sub-steps itself (below) |
| 22 | R/Spaceship/SpaceshipSystem.cs:71,166,191,215,270 | `Time.frameCount` | E-key consumption stamp `consumedFrame` | frame-id compare |
| 23 | R/Buildings/PowerNetwork.cs:386-389 | `Time.frameCount` | only the perf-comparison flag `LegacyRefreshPerFrame` (:83) re-solves per frame; otherwise dirty-flag | n/a |
| 24 | R/UI/SettingsMenu.cs:44,45,55 | `Time.timeScale` | save, set 0, restore on Close | the only timeScale writer |

NOT present in R/ (grep): `unscaledDeltaTime`, `fixedDeltaTime`, `maximumDeltaTime`, `captureDeltaTime`, `WaitForSeconds*`, `StartCoroutine`, `Invoke*`, `FixedUpdate`, `OnGUI`. Tests use `Time.captureDeltaTime` in 18 PlayMode files (e.g. AsteroidOrbitPlayTests.cs:351, HudStatusPlayTests.cs:353, DefenseScenarioPlayTests.cs:81) and `Time.timeScale` in 5 (DefenseRangeVisibilityPlayTests.cs:59, DefenseScenarioPlayTests.cs:80, NukeEffectsVisualPlayTests.cs:65, Phase3PerformancePlayTests.cs:125, SettingsMenuPlayTests.cs:16-75).
Non-`Time` clocks: `GameManager.PlayTime` (double game clock; asteroids, DropZone, HUD stats read it), `Spaceship.Step` private sub-stepping (below).
ProjectSettings/TimeManager.asset: Fixed Timestep 0.02, Maximum Allowed Timestep 0.33333334, m_TimeScale 1, Maximum Particle Timestep 0.03 [VERIFIED].

### 1.2 Update / LateUpdate inventory with execution order  [VERIFIED: grep `void Update|LateUpdate|FixedUpdate` + `DefaultExecutionOrder`]

| order | component (Update) | does |
|---|---|---|
| -200 | GameManager (GameManager.cs:332-352) | PlayTime, Settings.HandleInput, GameOver R, cursor lock |
| -100 | Planet | spin |
| -50 | Asteroid x5 (`Active`/`gm.Asteroids`) | `UpdateOrbit()` from PlayTime |
| -40 | SpaceshipSystem (Update :254, LateUpdate :313) | ship step (only while piloting), camera |
| 0 (no attribute) | WaveManager, Meteor, ShieldGenerator, ExtractorMotion, Radar, PlayerController, PistolWeapon, PlayerInteractor, BuildController, PlayerCameraRig(LateUpdate), FxRunner, Debris, RelayNode, TransmissionLinkView(LateUpdate) | relative order among equals is Unity-defined |
| 3 | TransmissionSystem (:63) | `Evaluate()` link states |
| 5 | DetectionSystem (:98) | `Refresh()` |
| 10 | Turret, Laser, MissileLauncher, NukeSilo | `Tick(dt)` |
| 20 | Missile | `Step(dt)` |
| 25 | NukeEffects (:55) | `Tick(dt)` |
| 30 | HudView (Update :314 / LateUpdate :359), ImpactMarkerView (:32), PylonLinkView (:47) | read-only presentation |
| 100 | PlanetSurface (LateUpdate :131) | chunk LOD (camera based, no dt) |
Also no `Update`: Extractor, Building base, PowerNetwork, WireService, BuildingService. `DefaultExecutionOrder` hits: GameManager.cs:47, Asteroid.cs:20, DetectionSystem.cs:19, SpaceshipSystem.cs:16, NukeEffects.cs:23, Planet.cs:14, PlanetSurface.cs:49, Laser.cs:17, Missile.cs:17, MissileLauncher.cs:14, HudView.cs:27, NukeSilo.cs:7, ImpactMarkerView.cs:11, PylonLinkView.cs:12, TransmissionSystem.cs:43, Turret.cs:13. Tests that read these numbers by reflection: DetectionMathTests.cs:276, OrbitMathTests.cs:319, PylonLinkMathTests.cs:404-407, RelayRulesAndTextTests.cs:183, SpaceshipConfigTests.cs:16, MissileLauncherPlayTests.cs:630.

### 1.3 Static registries the driver can iterate (no new registration needed)
`Meteor.Active` (Meteor.cs:45), `Missile.Active` (Missile.cs:21), `Building.All` (Building.cs:17), `ShieldGenerator.Generators` (ShieldGenerator.cs:49), `Debris.All` (Debris.cs:14), `Asteroid.Active` (Asteroid.cs:26) / `gm.Asteroids` (GameManager.cs:71), `Radar.Radars`, `CelestialBody.All`. Test reset: `TestWorld.ResetStatics` clears Building.All/Meteor.Active/Debris.All/Missile.Active (TestWorld.cs:98-105) - a NEW static registry/flag would have to be added there.

### 1.4 Numbers that matter (GameConfig defaults == asset values; asset schemaVersion 22, Assets/Settings/GameConfig.asset:15)
- Wave: `firstWaveDelay 25`, `waveInterval 40` (-> 300 in Step 3), `baseMeteorCount 3`, growth 1, max 24, `spawnSpreadSeconds 12`, `beltHalfAngleDeg 25`, `spawnAltitude 8000` (GameConfig.cs:141-151). Sizes: small first wave 1 weight 6 / medium wave 2 weight 3 / large wave 4 weight 1 (GameConfig.cs:189-191).
- Meteor: fallSpeed 45/30/20, visualRadius 1.2/2.5/5, health 25/120/400, damageRadius 8/16/30 (GameConfig.cs:189-191). Fall time = (spawnAltitude - visualRadius)/fallSpeed (DropZoneMath.cs:166-169) = 177.751 / 266.583 / 399.750 s.
- Turret fireRate 12/s, turnSpeedDeg 540, aimToleranceDeg 5, range 300, damage 5 (GameConfig.cs:217-222). Laser 40 dps, range 600. Launcher reload 3 s, missileSpeed 250, turn 360 deg/s, lifetime 8 s, hitMargin 0.5 (GameConfig.cs:268-275). Nuke: speed 300, warning 3 s, reload 180 s, targetRefresh 0.25 s, lifetime 30 s (GameConfig.cs:232-263). Shield restart 600 s, regenDelay 3 s (GameConfig.cs:303-305).
- Planet spin 0.8 deg/s (equator 83.8 m/s, 1.4 m per 1/60 s; 89 m per rendered frame at x64). Orbit speeds: low 44.5 m/s (r 8500, 1200 s), high 31.4 m/s (r 12000, 2400 s) (GameConfig.cs:392-396).
- Measured costs: `UpdateOrbit` 5 asteroids 0.0470 ms/frame (D/Phase2Log.md:782); 240 flying meteors 0.2179 ms/frame total (planet 0.0109 + Advance 0.1343 + collider sync 0.0727; Phase2Log.md:270); per-system table with 60 meteors/40 buildings/5 asteroids (Phase2Log.md:1265): planet+clock 67.4 us, asteroids 30.3, meteors 91.4, transmission 2.2, detection 10.2, turrets(8) 31.9, lasers(4) 16.0, launchers(6) 24.1, shields(3) 1.7 => world-sim subset 275.2 us per step.

---

## 2. Key APIs (exact signatures the lead will call or extend)

GameManager (R/Game/GameManager.cs)
- `public double PlayTime { get; private set; }` :104 ; `public void AdvancePlayTime(float dt)` :107 (`if (State == GameState.Playing && dt > 0f) PlayTime += dt;`) ; `public void SetPlayTime(double seconds)` :113
- `public bool ModalOpen { get; set; }` :145 ; `public bool InputLive` :136 ; `public bool PlayerControlActive => InputLive && !ModalOpen;` :150
- `public static GameManager CreateForTests(GameConfig testConfig, PrefabCatalog testCatalog, bool withWaves = false, bool withPlayer = false, bool withAsteroids = false)` :153 ; world components are added in `Awake` with `AddComponent` (:216-237) - a new `SimulationLoop` needs no scene change.
- `public void Toast(string message)` :377 ; `public WaveManager Waves`, `DropZone`, `Detection`, `Power`, `Wallet`, `Stats`, `State`, `Settings`, `Ships`, `Asteroids` properties.

Per-system step entry points that already exist (all public, dt injected, used by tests):
- `Planet.Rotate(float degrees)` :127 (guard lives in Update :115: `RotationSpeedDeg != 0f && !IsDead`) ; `Asteroid.UpdateOrbit()` Asteroid.cs:146 ; `WaveManager.Tick(float dt)` :52 ; `WaveManager.StartWave()` :67 ; `Meteor.Advance(float dt)` :266
- `Turret.Tick(float dt)` :90 ; `Laser.Tick(float dt)` :91 ; `MissileLauncher.Tick(float dt)` :74 ; `NukeSilo.Tick(float dt)` :58 ; `Missile.Step(float dt)` :111 ; `ShieldGenerator.Tick(float dt)` :170 ; `ShieldModel.Tick(double dt, double efficiency)` :98 ; `Debris.Fall(float dt)` :94
- `DetectionSystem.Refresh()` :107 ; `TransmissionSystem.Evaluate()` :72 ; `FxRunner.Tick(float dt)` Fx.cs:259 ; `NukeEffects.Tick(float dt)` :61 ; `Radar.SpinDish(float dt)` :56 ; `ExtractorMotion.Tick(float dt, float satisfaction)` :83
- `PlayerController.Step(float dt, Vector2 move, bool jump, float yawDeltaDeg)` :284 ; `SpaceshipSystem.Tick(float dt, in ShipInput input)` :274 ; `Spaceship.Step(float dt, in ShipInput input)` :294 ; `public const float MaxFrameSeconds = 0.3f` SpaceshipSystem.cs:20
- `CelestialBody.MoveTo(Vector3 position, Quaternion rotation)` (protected) CelestialBody.cs:76-87 -> `NotifyMoved` + `Physics.SyncTransforms()`

ETA building blocks
- `public float Meteor.SecondsToImpact` Meteor.cs:174-182 ; `public static float TargetSelector.SecondsToImpact(double distanceToBodyCenter, double bodyRadius, double sphereRadius, double fallSpeed)` TargetSelector.cs:45 ; `public static float DropZoneMath.FallSeconds(float spawnAltitude, float meteorRadius, float fallSpeed)` DropZoneMath.cs:166 ; `public float WaveManager.TimeToNextWave { get; private set; }` :30 ; `public int WaveNumber` :28 ; `public bool Running {get;set;}` :35 ; `public int PendingCount` :37 (the `Pending` struct/list are private, :14-25).
- `public static int HudText.Tenths(float seconds)` HudText.cs:30 (NaN/inf unsafe: casts `Math.Floor(inf)` to int) ; `public static string HudView.DetectedMeteorLabel(float altitudeMeters, float secondsToImpact)` HudView.cs:802 (existing per-marker ETA, whole seconds, "-" for inf).
- `public int DetectionSystem.CopySoonest(List<Meteor> into, int max)` :173 (detected meteors only, sorted by SecondsToImpact) - NOT suitable for the global timer (undetected meteors above 500 m must count).

Input
- `IInputSource` GameInput.cs:8-35 ; `GameInput.NumberFromKeys(Func<Key,bool>)` :53-66 ; `DeviceInputSource` :94-143 ; `FakeInput : IInputSource` T/PlayMode/TestWorld.cs:10-37 (the only other implementer).

Tests
- `TestWorld.Create(Action<GameConfig> tweak = null, bool withWaves = false, bool terrain = false, bool withPlayer = false, bool asteroids = false)` :74 ; `StepSky(float)` :134 ; `SetSky(double)` :141 ; `StepFrame(float)` :151 ; `LimitFrameRate(int)` :305 ; `ResetStatics()` :98 ; `Dispose()` :319.
- `DropZoneTestUtil.FastFall(Planet, float coarse = 1f, float margin = 1e-4f, int maxSteps = 400000)` / `FrameFall(Planet, Func<int,float> frameDt, int maxFrames)` / `EndRecorder` (T/PlayMode/DropZoneTestUtil.cs:44,75,124) - the existing "hand-written sim loop" precedent.

PROPOSED new APIs (section 7): `SimStepPlan`/`SimStepPlans.Compute`, `SimulationLoop`, `DevTools`, `DevToolsConfig`, `IInputSource.TimeScaleStepPressed`, `WaveManager.EstimateNextImpactSeconds`, `ImpactEta`.

---

## 3. Control / data flow

### 3.1 Today (x1), per rendered frame (Unity player loop, order ascending)
```
-200 GameManager.Update     AdvancePlayTime(Time.deltaTime) -> Settings.HandleInput (may set Time.timeScale=0) -> GameOver:R restart / cursor lock
-100 Planet.Update          Rotate(rate*dt) -> MoveTo -> Moved event (Player.OnBodyMoved->ApplyLocal, Debris.Place) + Physics.SyncTransforms
 -50 Asteroid.Update x5     previousCenterD=centerD; centerD=ExactCenterAt(PlayTime); MoveTo (+SyncTransforms)
 -40 SpaceshipSystem.Update only piloting: ship.Step(min(dt,0.3)) [ship sub-steps <=1/60, max 20]
   0 WaveManager.Update     Tick(dt): elapsed+=dt; FlushDue (spawn pending); TimeToNextWave-=dt; StartWave()
   0 Meteor.Update (each)   Advance(dt): asteroid sweep, dome sweep (ShieldGenerator.Intercept), planet contact (MarkContact interpolates spin), Impact/Absorb
   0 ShieldGenerator.Update Tick(dt); Player/Pistol/Build/Interactor (real time); ExtractorMotion/Radar (cosmetic); Debris.Update Fall(dt)
   3 TransmissionSystem     Evaluate()  (antenna positions -> link states -> Power.SetTransmissionPairs)
   5 DetectionSystem        Refresh()   (per-meteor detected cache; epoch++)
  10 Turret/Laser/Launcher/Silo Tick(dt)  (TargetSelector.Select over Meteor.Active; fire)
  20 Missile.Update         Step(dt)    (homing + swept hit; NukeWarhead.Arrived -> Detonate -> meteors Vaporize/TakeDamage)
  25 NukeEffects.Update ; 30 HudView/ImpactMarkerView/PylonLinkView (read only) ; 100 PlanetSurface.LateUpdate
```
New objects created during a frame (meteors in FlushDue, missiles in Launch, debris in ShootDown) run their first Update NEXT frame - asserted by DropZonePlayTests.cs:681-694 and ShieldGeneratorPlayTests.cs:804.

### 3.2 Tests
- `[Test]` (no frames): hand loops in Update order, e.g. `target.Advance(1/60); missile.Step(1/60)` (Phase4MissilePlayTests.cs:38-42), `Meteor.Advance(.05); silo.Tick(.05); Missile.Step(.05)` (NukeWeaponPlayTests.cs:198-203), `planet.Rotate(rate*dt); foreach Advance(dt)` (DropZoneTestUtil.cs:60-65). Sky helper `StepFrame` as in TL;DR 3.
- `[UnityTest]` real loop: frame length is forced by `Time.captureDeltaTime = x` (fast, exact; 0.5 s frames reach 2400 s in ~4800 frames: DevNotes.md:209, AsteroidOrbitPlayTests.cs:351-354) or by `world.LimitFrameRate(60)` (TestWorld.cs:305, vSync 0 + targetFrameRate). `Time.timeScale = 0` freezes the world for screenshots (DefenseRangeVisibilityPlayTests.cs:59).
- Real-scene scenario: DefenseScenarioPlayTests loads Game.unity with `captureDeltaTime=1/60`, `timeScale=1`, observer at order 6 (DefenseScenarioPlayTests.cs:74-84, 354).

### 3.3 Proposed driver flow ("Option H": takes over only when M>1 or forced)
```
-200 GameManager.Update   (AdvancePlayTime gated off while the driver drives; input/settings/cursor unchanged)
-150 SimulationLoop.Update: read time keys -> plan = SimStepPlans.Compute(Time.deltaTime, M, hMax, maxSteps) -> repeat plan.Steps x Step(plan.StepSeconds)
        Step(h): AdvancePlayTime(h) ; Planet.Step(h) ; foreach Asteroid(enabled).UpdateOrbit()
                 snapshot meteors ; Waves.Tick(h) ; foreach snapshot meteor(alive&&enabled) Advance(h) ; foreach Shield.Tick(h)
                 [5차 order-0 systems: enemies/nests/invasion/respawn/regrow]
                 Transmission.Evaluate() ; Detection.Refresh()
                 snapshot missiles ; foreach building snapshot: Turret/Laser/Launcher/Silo.Tick(h) ; foreach snapshot missile Step(h) ; Debris snapshot Fall(h)
 all gated Update()s return at once while driving; everything else (-40 ship, 0 player/camera/pistol/build, 25 NukeEffects, 30 HUD, 100 chunks) runs once per frame on real dt after the loop
```
At M==1 and not forced: `Drives == false`, Unity runs the legacy per-component Updates exactly as today.

---

## 4. Invariants & pitfalls

### 4.1 Invariants the 5차 change must keep (each is asserted by an existing test)
- I1 `PlayTime` after N real frames == sum of that frame's `Time.deltaTime` within 1e-6; freezes at GameOver (DropZonePlayTests.cs:123-145).
- I2 A meteor created in frame N does not fall in frame N (DropZonePlayTests.cs:693-694; ShieldGeneratorPlayTests.cs:804). A missile created by a launcher steps from the next step (MissileLauncherPlayTests.cs:673-678 checks `LastTargetSample == meteor.position` every frame).
- I3 Order: planet < asteroid < meteors/shield < transmission < detection < defense < missile; attributes are reflected on (see 1.2). Do not renumber; put the driver at -150 (between GameManager -200 and Planet -100).
- I4 `Behaviour.enabled=false` freezes that component and (for lists with OnDisable removal) drops it from the static list: used by VisualSmokePlayTests.cs:101,242,389 (hold meteors in air), NukeModelVisualPlayTests.cs:39 (silo), NukeEffectsPlayTests.cs:19, ArtShowcasePlayTests.cs:107 (all MonoBehaviours of a prefab), CelestialBodyPlayTests.cs:110,148 (bodies), FinalPerformancePlayTests.cs:1304,1409 (GC-source test disables whole groups incl. `gm.GetComponents<Behaviour>()`). The driver must skip `!isActiveAndEnabled`.
- I5 `Time.timeScale` 0/restore must keep working (SettingsMenuPlayTests.cs:16-75). With an own multiplier it does for free (`Time.deltaTime==0` -> skip frame; guard `realDt<=0`).
- I6 HUD steady-state frames allocate 0 bytes (HudAllocationPlayTests.cs: `RefreshNow`+`RefreshMarkersNow` x1000 in one frame, meteors with fallSpeed 0.001). New HUD code: index loops, no LINQ, string only on key change.
- I7 `NumberFromKeys` mapping is asserted (RelayRulesAndTextTests.cs:159-175; NukeTargetingTests.cs:37): `[`=13 `]`=14 `=`=12 `N`=15.
- I8 Panels: TopRight 430x92, Status top = 24+92+8, all 11 panels inside the canvas and non-overlapping at 6 resolutions (HudLayoutTests.cs:16-20,60-62,85-95,131+; HudLayoutPlayTests.cs:185-222).
- I9 `GameConfig` fresh JSON == migrated JSON (GameConfigMigrationTests.cs:505-513) and the real asset's `schemaVersion == LatestVersion` (:649) -> after adding Step 23 the asset must be re-saved by `-Mode build`.

### 4.2 Pitfalls
- P1 `WaveManager.elapsed` is `float` (WaveManager.cs:24,55). At 1800 s the float ULP is 1.2e-4 s, and adding 1/60 s each tick rounds with a bias (0.34 % per add) -> `Pending.Time` flush drifts seconds against the double `PlayTime` in the 30-min Step-8 run. Make it `double` or derive from `gm.PlayTime`. (x1 and x64 drift identically, so A/B equality is not affected.)
- P2 `Turret.Tick` can fire only once per call and carries only overshoot (Turret.cs:112-118): at dt 1.0667 it yields 1 shot/1.0667 s instead of 12.8.
- P3 `Planet.Rotate` and every `Asteroid.UpdateOrbit` call `MoveTo` -> `Physics.SyncTransforms()` (CelestialBody.cs:86). 6 bodies x 64 sub-steps = 384 syncs per frame; also `Moved` -> `PlayerController.ApplyLocal` + `Debris.Place` for each falling debris, per rotation.
- P4 Planet MUST rotate per sub-step (not once per frame): `Meteor.MarkContact` interpolates with `planet.SpinDegrees - spinAtLastAdvance` (Meteor.cs:336-345) and domes use `undoSpin` from the same difference (Meteor.cs:303-305); a once-per-frame rotation would shift the contact by up to one frame of spin (89 m at x64).
- P5 `Asteroid.Update` resets `previousCenterD` on every call (Asteroid.cs:149); if the legacy Update ran after the driver it would zero `FrameDelta`. Gate it.
- P6 FX flood: each turret shot creates tracer + muzzle-flash particle system + spark (Fx.cs:114-132). At x64/h=1/60 a turret fires ~12.8 shots per rendered frame -> ~100 live items per turret (life 0.15 s real). Add an active-item cap or mute when M>4.
- P7 `HudText.Tenths(float.PositiveInfinity)` casts infinity to int (undefined) - guard before using it for a meteor with `fallSpeed==0` (SecondsToImpact returns +inf, TargetSelector.cs:49-50; tests set fallSpeed 0.001 or 0).
- P8 Release build: R/ contains no `#if` at all [VERIFIED grep]; `const bool` gates cause CS0162 unreachable-code warnings in the other configuration - prefer `#if` blocks or `[Conditional]` methods (project demands 0 warnings).
- P9 `Start()` ordering: the driver (-150) can step a freshly created component before its `Start`; current classes are safe (NukeSilo.Tick calls `Initialize()` itself, NukeSilo.cs:62) but new 5차 components should initialise in `Awake/OnEnable`.
- P10 `UnityEngine.Random` is used only for visuals (Fx.cs:127,143; Meteor.cs:215; WaveManager.cs:152; Debris.cs:38,50); gameplay RNG is `System.Random` seeded in `GameManager.Awake` (:178-179) and consumed only by `WaveManager` at `StartWave` (draw order: belt centre, then per meteor offset, size, target; WaveManager.cs:75-86). Keep new sim randomness off `UnityEngine.Random` so x1/x64 stay comparable.
- P11 Game over: only PlayTime/asteroid velocity/`Waves.Running`/planet spin (when life 0) react to `GameState` (grep `GameState`); meteors, turrets, missiles, debris keep running. HQ-destroyed game over (Step 5) will leave the planet spinning while PlayTime (hence asteroids) freezes - decide whether the driver stops the world on GameOver.
- P12 Pistol, build placement, gather/hold timers (Step 4) are player-driven: keep on real dt (own multiplier does this automatically).

### 4.3 Cross-area facts noticed (other cartographers)
- B: Extractor power is instantaneous (`Extractor.Production`, R/Buildings/Extractor.cs:45-55) - there is no time-integrated resource income; wallet only changes by debris pickup/spend/refund. Wire refund hook: `Power` ctor callback in GameManager.cs:186-190.
- C2/F: `DefenseScenarioPlayTests` hard-codes `MaximumSimulatedSeconds = 650f` and 5 waves/25 meteors (DefenseScenarioPlayTests.cs:26,153-158) -> breaks with Step-3 interval 300 s (5 waves need >=1225 s + 400 s fall); it will need the driver (x64) or a config override.
- C1: `Building.Break()`/`Dismantle()` remove from `Building.All` immediately and `Destroy` at frame end (Building.cs:149-180) - the driver must snapshot `Building.All` per loop and guard `IsDestroyed`.
- D: `PlanetSurface.LateUpdate` is camera-driven (order 100), unaffected by sub-steps; tree/ore streaming should key off the real camera/player, but regrowth deadlines off `PlayTime`.
- E: `PlayerInteractor` T: nuke auto-toggle wins over turret mode (PlayerInteractor.cs:42-45); `X` is `AssistTogglePressed` (wasPressed) only - demolition hold needs a new Held member.
- F: no Standalone/release compile in `unity-run.ps1` (modes compile/build/edit/play, Tools/unity-run.ps1); every edit run uses `-Mode build` to re-save GameConfig.asset.
- G: ship sub-steps itself (Spaceship.cs:29-30,301-309); FxRunner pools are unbounded (Fx.cs:70-74).

---

## 5. Tests touching this area (file -> what asserted -> effect of the 5차 time change)

Legend: "none" = unaffected if x1 stays the legacy path (Option H) and the new members default to false/1.

| file | asserts | effect |
|---|---|---|
| T/PlayMode/TestWorld.cs | `FakeInput` mirrors `IInputSource`; `StepFrame/StepSky/SetSky` sky helper; `ResetStatics`; `Create` | **must edit**: every new `IInputSource` member (time keys, demolish hold, weapon select...) needs a `FakeInput` property; optionally add `StepWorld(dt)`/`RunFrames` helpers calling the driver; add any new static to `ResetStatics` |
| DropZonePlayTests.cs:123-145, 634-713 | PlayTime == sum(deltaTime); freeze at game over; real loop wave meteors land within 0.1 m of prediction with 30 deg/s spin, spawn frame has no fall | none at x1 legacy; same assertions are the template for the x64 "prediction error" check; driver must snapshot-before-spawn |
| DropZonePlayTests/DropZoneTestUtil.cs (FastFall/FrameFall/EndRecorder) | hand loops: `planet.Rotate; clock+=dt; Advance`; `Ended` recorder | none; reuse as the harness pattern |
| AsteroidOrbitPlayTests.cs:341-396, 398+ | real loop 0.5 s frames x 4800: orbit period within 0.05 s, return distance <0.02 m, sky transform == analytic PlayTime position; 60 fps variant | none; proves captureDeltaTime 0.5 > maximumDeltaTime works; template for x64 period test (`OrbitTestUtil.NewSamples/Period`, AsteroidFrameProbe order 1000) |
| AsteroidMeteorPlayTests.cs:210-212, 443-444, 475-476 | meteor vs moving asteroid for dt in {1/60, 0.5, 10}, {1/60, 1}, {1, 5} | none; already the tunnelling proof for asteroids |
| ShieldGeneratorPlayTests.cs:284-323, 353-372, 801+ | 600 x `Tick(1f)` restart at 600 s exactly, HUD text; dome catches meteors at dt {1/60, .25, 1, 2, 4}; real loop absorb | none; x64 restart test = same flip time as x1 |
| ShieldModelTests.cs (EditMode) | pure model | none |
| HudStatusPlayTests.cs:346-394 | real loop 0.5 s frames: HUD restart countdown equals shield state every frame; one string write per changed text | none at x1; with driver at M>1 the same test could run with `captureDeltaTime=1/60` x64 |
| MissileLauncherPlayTests.cs:584-595, 625-692 | swept hit at dt 1 and 0.5; `Meteor < Launcher < Missile` order; real loop `LastTargetSample == meteor pos` each frame, 1 missile kills small meteor | none; keep order numbers |
| Phase4MissilePlayTests.cs | 1500 m hit for 3 sizes static/falling via 600 x (Advance+Step 1/60); expiry after 2000 m with 0.25 s steps | none; parameterise loop by multiplier for A/B |
| NukeWeaponPlayTests.cs:49-60, 142-165, 190-210 | Tick(0.25)+Tick(3) launch; reload 180 s (360 s at 50 %) via Tick(1) x N, 10 s no-power pause; guided flight loop 0.05 | none; shows NukeSilo tolerates 3 s steps; template for reload at x64 |
| CombatPlayTests.cs:82-105, 155-189 | turret kills small meteor in ceil(25/5)=5 shots with dt 0.02; shot count == fireRate*seconds +-3 (dt 0.002), shortage ratio | none; **a dt-sweep variant (dt 1.0667) demonstrates the single-shot-per-Tick problem** and is the negative control for the harness |
| LaserPlayTests.cs:71-142, 265+ | accumulated damage = dps*t*eff; melt time; switches target on death | none; negative control for overkill at coarse dt |
| TurretTargetingPlayTests.cs, DetectionTargetingPlayTests.cs, RadarDetectionPlayTests.cs, DetectionDisplayPlayTests.cs:131-225 | selection rules, detection gating, predicted impact point == actual (`TheImpactMarker_SitsOnTheActualImpactPoint...`) | none; the "prediction error" metric to compare at x64 |
| DefenseScenarioPlayTests.cs | real Game scene, 5 waves, seed 20261028, 1/60 s frames, observer at order 6 / LateUpdate; asserts counts (spawned 25, ended sums) | observer sees post-driver state when the driver drives (only metric semantics shift); **breaks on 300 s wave interval** (650 s cap, WaveNumber==5) |
| Phase3PerformancePlayTests.cs / FinalPerformancePlayTests.cs | A/B/A runs with identical trajectories (<=0.03 m), GC/frame stats, per-system hand-called CPU table (:254+), GC-source test disables groups (:1354-1370) | none at x1; GC-source group "GameManager 오브젝트의 모든 컴포넌트" would now also stop the driver (metric meaning changes, no assert) |
| HudLayoutTests.cs / HudLayoutPlayTests.cs / HudAllocationPlayTests.cs / HudStatusTextTests.cs:58-65 | panel geometry, zero-alloc steady state, `HudText.Tenths` rounding | none if no new panel and no per-frame allocation; add tests for new formatter |
| SettingsMenuPlayTests.cs:16-75 | F10 sets `timeScale` 0, restores previous, cursor | none (own multiplier does not touch timeScale) |
| RelayRulesAndTextTests.cs:159-175, NukeTargetingTests.cs:37, NukeInteractionPlayTests.cs:55 | `NumberFromKeys` mapping, `NumberPressed=15` | none if time keys are a separate input member |
| GameConfigMigrationTests.cs (:21, 119-120, 205-250, 505-513, 649) | relative `Latest`/`Steps.Count`, fresh==migrated JSON, asset at latest | none for old cases; new Step 23 test + asset re-save |
| DetectionMathTests.cs:276, OrbitMathTests.cs:319, PylonLinkMathTests.cs:404-407, RelayRulesAndTextTests.cs:183, SpaceshipConfigTests.cs:16 | `[DefaultExecutionOrder]` numbers | none; do not change existing attributes |
| PowerCachePlayTests.cs, PylonPowerPlayTests.cs | `Time.frameCount`, solve counters | none |
| ShipyardPlayTests.cs:257-268, VisualSmokePlayTests.cs:1399, SpaceshipPlayTests.cs | ship follows spinning planet with 0.2 s frames; `MaxFrameSeconds` | none (ship stays real-time) |
| TransmissionGrid/DisplayPlayTests.cs (0.25 s frames), CursorLockPlayTests.cs, Hud*PlayTests (captureDeltaTime 0) | real loops | none |

Counts: PlayMode 379 `[Test]` + 116 `[UnityTest]` + 172 `[TestCase]`, EditMode 331 + 69 (grep).

---

## 6. Numbered answers

### A1 - Inventory of time use
See table 1.1 (24 rows, file:line, purpose, accumulate vs stamp). Summary: dt accumulators = #1,4-13,16-20; analytic/absolute-time = Asteroid (PlayTime), DropZone (PlayTime), Meteor fall state; stamps = Toast (unscaledTime), `frameCount` ids; cosmetic = Radar dish, ExtractorMotion, Fx, NukeCloud; no coroutines/Invoke/FixedUpdate anywhere in R/.

### A2 - Frame loop organisation and how tests drive it
- Organisation: no tick hub; Unity Updates ordered by `DefaultExecutionOrder` (table 1.2; DevNotes.md:99-121). `GameManager.Update` (GameManager.cs:332-352) = `AdvancePlayTime(Time.deltaTime)`, then `Settings.HandleInput()` (early return if the F10 modal is open), GameOver `R` restart, Esc/click cursor lock. LateUpdate order: Ship -40, Player camera 0, TransmissionLinkView 0, HudView markers 30 (DevNotes.md:113-121).
- `TestWorld.StepFrame(dt)` (TestWorld.cs:151-156) injects dt itself: `Gm.AdvancePlayTime(dt); if (Planet.RotationSpeedDeg != 0f) Planet.Rotate(Planet.RotationSpeedDeg * dt); UpdateAsteroids()` (= `a.UpdateOrbit()` per asteroid). It deliberately omits WaveManager, Meteor, Turret, Laser, Launcher, Silo, Missile, Shield, Debris, ship ("우주선 스텝은 여기 들어 있지 않다", :149). `StepSky` (:134) is the same minus planet spin. Tests then call `Tick/Advance/Step` themselves.
- Faking dt: (a) avoided - dt is a parameter of every `Tick/Step/Advance`; `[Test]` never runs Update. (b) real loops: `Time.captureDeltaTime` (exact per-frame dt, batch-fast) - the value 0.5 exceeds maximumDeltaTime 1/3 yet `Time.deltaTime` was 0.5 [VERIFIED indirectly: AsteroidOrbitPlayTests.cs:354 needs 4800 frames for 2401 s with a 6000-frame guard, and passes]; `LimitFrameRate(60)` gives natural ~16.7 ms jitter; `Time.timeScale=0` freezes. (c) `GameManager.CreateForTests` disables cursor lock, player, waves, asteroids by default (:153-167) so real-loop worlds contain only what the test spawns.
- Consequence for a global multiplier: any change that keeps the public dt-taking methods and keeps the ~x1 Unity Update path intact keeps the 682 tests valid; anything that changes `Time.deltaTime` semantics or the order of Updates at x1 does not.

### A3 - Existing time-scale concepts
- `SettingsMenu.Open()` stores `previousTimeScale = Time.timeScale`, sets `IsOpen = gm.ModalOpen = true; Time.timeScale = 0; gm.UnlockCursor()` (SettingsMenu.cs:44-45), `Close()` restores (:55). Phase4Report.md:112 documents "이전 시간 배율" restore. GM.Update processes the menu before game input (GameManager.cs:335).
- `ModalOpen` (GameManager.cs:145) only gates player input (`PlayerControlActive` :150); it does not stop the sim - the sim stops because `Time.timeScale==0` -> `deltaTime==0` (PlayTime `dt>0f` guard :109).
- No other `timeScale` field/property exists in game code. Game over: `OnPlanetDied` (GameManager.cs:322-330) sets `State=GameOver`, `Waves.Running=false`, cancels ship, unlocks cursor; effects: PlayTime freezes (:109), asteroids freeze (they follow PlayTime) and `Asteroid.VelocityAt` returns 0 unless Playing (Asteroid.cs:70), planet stops spinning only if life==0 (Planet.cs:115); meteors/turrets/missiles/debris are not gated (P11).
- Tests that write `Time.timeScale`: DefenseRangeVisibilityPlayTests.cs:34,47,59; DefenseScenarioPlayTests.cs:61,75,80; NukeEffectsVisualPlayTests.cs:25,33,65; Phase3PerformancePlayTests.cs:90,118,125; SettingsMenuPlayTests.cs:16,21,34,44,75 (save/restore pattern). An own multiplier needs none of them to change.

### A4 - Integration method per system and behaviour at one step dt~1.07 s (x64 @60 fps) or larger

| System | integration | one 1.07 s step | verdict |
|---|---|---|---|
| Meteor fall | closed form, double distance along fixed ray (Meteor.cs:277,321) | exact | independent |
| Meteor vs planet | `fallDistance - step <= contact` (Meteor.cs:278-279) distance test | cannot tunnel | independent |
| Planet spin vs impact point | `MarkContact` interpolates spin at contact fraction f (Meteor.cs:336-345) | exact (error mm) | independent (needs per-step Rotate, P4) |
| Meteor vs asteroid | swept relative segment, asteroid path chord (Asteroid.cs:161-181, AsteroidCollisionMath.cs:20-28) | no tunnel; chord sagitta 0.033 m @1.07 s, 0.73 m @5 s | robust (tests dt up to 10 s) |
| Meteor vs shield dome | swept segment vs dome moving linearly (ShieldGenerator.cs:222-272) | no tunnel (tests dt up to 4 s) | robust |
| Meteor spawn time | pending flushed at Tick granularity (WaveManager.cs:90-98) | up to dt late -> impact ETA error up to 1.07 s | quantised |
| WaveManager timers | float accumulators, one `StartWave` per Tick (:58-62) | fine while dt << interval; `float elapsed` drift (P1) | quantised |
| Missile homing | Euler: `RotateTowards(turn*dt)` then straight `speed*dt` (Missile.cs:131-134) | turn cap 360 deg/s * 1.07 = 384 deg => effectively unlimited; moves 267 m per step aimed at end-of-frame target position | different trajectory (more agile), not a tunnel |
| Missile hit test | swept segment vs target sphere in relative coordinates (Missile.cs:139-153; ShieldMath.cs:18-38) | no tunnel (tests dt 1 and 0.5, MissileLauncherPlayTests.cs:584-595) | robust |
| Missile lifetime | `Age += dt; Age >= lifetime` | expiry quantised to step | quantised |
| NukeWarhead / `StepPoint` | piecewise waypoints inside one step, up to 4, carries leftover time (Missile.cs:173-202); guidance recomputed per waypoint (NukeWarhead.cs:30-36) | near-independent; meteors move up to 48 m between arrival and blast check (blast radius 400 m) | robust |
| NukeSilo state machine | one transition per Tick; `reload`/`warning` double (NukeSilo.cs:63-104) | reload exact +-dt; warning 3 s = 3 ticks; target scan every Tick instead of 0.25 s; hatch close 1 s | quantised, reload independent |
| Turret | per-Tick target select; `Aim` clamps to turnSpeed*dt (AimRig.cs:78-105) -> slew becomes instant at dt>=0.17 s; `fireTimer` carries only overshoot, 1 `Fire` per Tick (Turret.cs:112-118) | 1 shot per 1.07 s vs 12.8 -> DPS 8 % of x1 | **MISSES (cadence)** |
| Laser | dmg = dps*dt*eff per Tick; target chosen per Tick (Laser.cs:98-138) | total damage per time ok, overkill + target switch cost: small meteor 0.625 s at x1 vs 1.07 s | degraded throughput |
| MissileLauncher | reload `-= dt*eff`, carry-over, 1 launch per Tick (MissileLauncher.cs:81-94) | reload 3 s >> dt: ok +-dt | mostly independent |
| Pistol / Hitscan | single raycast per shot, cooldown real time (PistolWeapon.cs:29-37) | instant | n/a (real-time) |
| Tracer/spark VFX | pooled, `Life -= dt` (Fx.cs:271) | lifetimes shorter than a step vanish; flood at sub-step (P6) | cosmetic |
| DetectionSystem / Radar | per-frame `Refresh` (epoch cache), altitude threshold (DetectionSystem.cs:107-124) | state is a function of positions; transitions sampled per step (48 m of altitude) | sampled |
| TransmissionSystem | per-frame link evaluation | link flips quantised to step (asteroid moves 47 m/step) | sampled |
| DropZone growth | analytic in `PlayTime` (DropZone.cs:48-51, DropZoneMath.cs:32-39) | exact | independent |
| ShieldGenerator / ShieldModel | double accumulators, regen window boundary handled exactly (ShieldModel.cs:98-123) | restart at first tick with remaining<=0: 600..600+dt s | independent (+-dt) |
| OrbitMath / Asteroid | analytic from absolute `PlayTime` (OrbitMath.cs:61-67, Asteroid.cs:128-155) | exact for any dt | independent |
| Planet spin | integrated double (Planet.cs:127-131) | exact angle; pose updated per call | independent |
| Spaceship | own sub-steps `n=Clamp(ceil(dt/(1/60)),1,20)` (Spaceship.cs:301-309), frame cap 0.3 s | n/a | self-contained |
| PowerNetwork | dirty-flag, no time (PowerNetwork.cs:383-425) | none | independent |
| Fx / NukeEffects / NukeCloud | visual ages | cosmetic | cosmetic |
| Debris | semi-implicit Euler (Debris.cs:100-101) | from 500 m: analytic 6.74 s, 1.07 s steps land at 6.4 s (~5 % early) | dt-dependent, minor |

Nothing in the list TUNNELS at dt~1 s; the failures are fire cadence (Turret, Laser, Launcher quantisation), homing fidelity, and sampling of spawn/detect/link events.

### A5 - Design for a global x1..x64 multiplier
Options compared:

| option | what | pros | cons | verdict |
|---|---|---|---|---|
| (a) `Time.timeScale=M` + `maximumDeltaTime` raised + sub-steps from GameManager | Unity scales `Time.deltaTime` | one flag; particles/UI timers scale | player (PlayerController clamps 0.05), pistol cooldown (PistolWeapon.cs:29), camera blend, Toast stays unscaled, Fx all scale 64x; `maximumDeltaTime` 1/3 must be raised and restored (deltaTime is clamped by it [INFERRED, Unity docs]); a driver is still needed for sub-steps, so it only adds side effects; SettingsMenu pause/restore chain still works but couples to dev tool | not recommended |
| (b) per-system internal sub-stepping | each `Tick(dt)` loops | no driver | interleaving lost: Planet would finish its whole-frame rotation before meteors' first sub-step (P4), turrets would shoot at stale meteor positions, missile re-aim needs target position at sub-time; touches every class | rejected |
| (c1) central interleaved fixed-substep driver, own multiplier | **recommended** | exact A/B equality (same h, same order), no tunnelling, player/camera/FX stay real-time, no `timeScale` side effects, works headless in `[Test]` loops, deterministic RNG order | needs ~12 gating one-liners, snapshot discipline, cost N x per frame | **choose** |
| (c2) Unity FixedUpdate (`fixedDeltaTime=1/60`, timeScale=M) | Unity runs up to maxAllowedTimestep/fixed steps per frame | no custom driver | changes x1 behaviour (fixed step vs frame step -> visual judder, breaks per-frame assertions and captureDeltaTime tests: a 0.5 s frame would exceed Maximum Allowed Timestep 0.333 s so the surplus fixed time would be dropped [INFERRED, Unity FixedUpdate semantics]) | rejected |
| (c3) event-driven skip-ahead / idle fast-forward | jump to next event | cheap | every system needs event times | later optimisation only: when no meteor/missile/enemy exists a single coarse step is identical (wave/shield/nuke/orbit are analytic or double accumulators) |

Concrete design (c1, "Option H"):
1. Step plan (pure, EditMode-testable): `n = M * k`, `k = (M>1) ? max(1, ceil(realDt/hMax - 1e-3)) : 1`, `h = realDt/k`; at M==1 and not forced => driver off. `maxStepsPerFrame` cap (e.g. 128): if `n` exceeds it, clip and drop the remainder (never accumulate backlog -> no spiral of death) and report `EffectiveMultiplier = simulatedSeconds/realDt`. `realDt<=0` => nothing. For power-of-two M and `realDt<=hMax` the plan is exactly M steps of exactly `realDt` (float exact), which makes A/B equality bit-exact in tests with fixed dt.
2. Sub-step size: hMax = 1/60 s default (identical to x1 @60 fps; this is what the equality tests compare); 1/30 is acceptable. Constraints by system: Turret needs h <= 1/12 s = 0.0833 to keep average 12 shots/s with at most one per Tick; Missile at 250 m/s moves 4.2 m (1/60) / 8.3 m (1/30) per step vs hit radius 1.7 m (small) with swept test, turn 6 / 12 deg per step; Turret slew 540 deg/s = 9 / 18 deg per step vs aimTolerance 5 deg (Aim clamps, cannot overshoot); meteors 0.33-0.75 m/step; Nuke scan 0.25 s; planet spin 1.4 m/step at 1/60 (exact via MarkContact).
3. Cost: x64 @60 fps = 64 steps/frame at 1/60 (32 at 1/30). Measured world-sim ~0.28 ms/step (60 meteors) to ~0.4 ms (240 meteors) => 18-26 ms script time per frame at 1/60, 9-13 ms at 1/30 (Phase2Log.md:1265,270). Larger 5차 worlds (100 enemies) will raise it: add the cap + stride for heavy systems (e.g. AI decisions every 0.25 s, movement every step).
4. Files to change (minimum): new `R/Game/SimulationLoop.cs` (+ pure `SimStepPlan`), new `R/Game/DevTools.cs`; gate one line in `GameManager.Update` (:334), `Planet.Update` (:115), `Asteroid.Update` (:138), `WaveManager.Update` (:49), `Meteor.Update` (:262), `DetectionSystem.Update` (:100), `TransmissionSystem.Update` (:65), `Turret.Update` (:86), `Laser.Update` (:87), `MissileLauncher.Update` (:70), `NukeSilo.Update` (:42), `Missile.Update` (:107), `ShieldGenerator.Update` (:166), `Debris.Update` (:89, keep cosmetic spin :90 running); `GameManager.Awake` adds the component + `Sim` property; `GameConfig.cs`; `GameInput.cs`; `HudView.cs`/`HudText.cs`; `WaveManager.cs` (ETA accessor); `E/GameConfigMigrations.cs`; `T/PlayMode/TestWorld.cs`.
5. Which Update bodies must become Step(dt)-style methods: only three need work - `Planet` (guard+rotate is inline at :115; add `public void Step(float dt)` and reuse it from `TestWorld.StepFrame` :154), `Debris` (split `Fall` from cosmetic spin), `GameManager` (`AdvancePlayTime` already exists). Everything else already exposes the dt method the driver needs (list in section 2). Optional: split `ShieldGenerator.Tick` so `RefreshDomeVisual` (SetPropertyBlock) runs once per frame, not 64x.
6. Keeping tests valid: x1 path is bit-for-bit today's (driver off). `StepFrame(dt)` keeps meaning "sky only"; add `TestWorld.StepWorld(dt)` = one `SimulationLoop.Step(dt)` for new tests. Existing hand-loop tests are unchanged. Each gated `Update()` checks `gm.Sim.DrivesThisFrame` through an instance property (not a static flag - a stale static would silence Updates in later tests).
7. Honour `isActiveAndEnabled` for every driven component (I4), index loops over snapshots (reused scratch lists, zero GC), spawn-after-snapshot ordering (I2).
8. Player/ship: real dt (own multiplier). While piloting, either force M=1 or accept the desync (open question 1). Pause (`timeScale 0`) works automatically.
9. FX: add an active-item cap in `FxRunner` or mute defense tracers/sparks when M>4 (P6). Optional `CelestialBody` physics-sync deferral flag set by the driver (sync once per frame).

### A6 - Dev-tool gating
- Structure: `GameConfig` is a `ScriptableObject` of public `[Serializable] *Config` groups with field initialisers, `[Tooltip]`, `[Min]`/`[Range]` on fields (GameConfig.cs:26-60 root; groups e.g. WaveConfig :138-158, ShieldConfig :297-311, HudConfig :651-678). Name groups `*Config` (DevNotes.md section 6: `*Settings` collides with `UnityEditor.PlayerSettings`). `PrototypeBuilder` never overwrites an existing asset (`GameConfig.asset`, schemaVersion 22); defaults change via `E/GameConfigMigrations.cs` `Steps` (append, version+1, rule in header :9-16; latest is Step 22 at :158-161; `Apply` :167, `MigrateAsset` :182). New groups need only `if (c.x == null) c.x = new XConfig();` to be serialized (pattern of Steps 19-22). Tests: relative `Latest` everywhere; fresh==migrated JSON (GameConfigMigrationTests.cs:505-513); asset at latest (:649) -> run `-Mode build` after adding Step 23.
- Proposed group (new file or in GameConfig.cs):
  ```csharp
  [Serializable] public class DevToolsConfig {
      [Tooltip("개발 도구(시간 배속 등) 사용. 에디터·개발 빌드에서만 의미가 있고 출시 빌드에서는 이 값과 무관하게 꺼진다")] public bool enabled = true;
      [Tooltip("시간 배속 단계")] public int[] timeMultipliers = { 1, 2, 4, 8, 16, 32, 64 };
      [Tooltip("하위 스텝 최대 길이(게임 초). 1/60 = 1배속 60fps 와 같은 스텝")] [Min(0.001f)] public float maxSubstepSeconds = 1f / 60f;
      [Tooltip("렌더 프레임 하나에서 돌리는 하위 스텝 상한. 넘으면 남은 시간은 버리고 실제 배속이 낮아진다")] [Min(1)] public int maxStepsPerFrame = 128;
  }
  ```
  `GameConfig`: `[Tooltip("개발 도구 (5차 1단계)")] public DevToolsConfig devTools = new DevToolsConfig();` ; Migration Step 23: `if (c.devTools == null) c.devTools = new DevToolsConfig();`.
- Compile gate: `#if UNITY_EDITOR || DEVELOPMENT_BUILD` around the key reading, HUD tag, multiplier setter and the whole driver body; in release `Multiplier` is a constant 1 and `Drives` constant false so gated `Update()`s run exactly the legacy code. Prefer `#if` blocks or `[Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]` void methods over `const bool` (CS0162 warnings, P8). The config data class stays compiled in all builds (serialization must match). Tests run in the Editor (UNITY_EDITOR defined for both EditMode and the PlayMode assembly) so they see the tools; `devTools.enabled=false` test via `DevTools.IsAvailable(config)`.
- Proof for release: R/ has zero `#if` today and `unity-run.ps1` has no player-compile mode; add an EditMode test that compiles player scripts without `DEVELOPMENT_BUILD` (e.g. `UnityEditor.Build.Player.PlayerBuildInterface.CompilePlayerScripts` with `ScriptCompilationOptions.None` - [INFERRED] API/behaviour, must be probed) or accept an editor-only check of `IsAvailable`.

### A7 - Keys
All keyboard/mouse reads are centralised in `DeviceInputSource` (R/Game/GameInput.cs:94-143); grep finds no `Keyboard.current` elsewhere in R/.

| binding | IInputSource member | consumers (condition) |
|---|---|---|
| W A S D | `Move` | PlayerController.cs:274 ; ship `ReadInput` SpaceshipSystem.cs:290 |
| mouse delta | `Look` | PlayerController.cs:276 (yaw) ; PlayerCameraRig.cs:67 (pitch) ; ship :291 |
| Space press | `JumpPressed` | PlayerController.cs:275 |
| Space held / LeftCtrl held | `AscendHeld` / `DescendHeld` | ship thrust SpaceshipSystem.cs:294 |
| LeftShift held | `BoostHeld` | ship boost :297 ; BuildController wire pairing (BuildController.cs:261,277,418) ; HudView.cs:1226 hint |
| Q held / E held | `RollLeftHeld` / `RollRightHeld` | ship roll :296 (E press is also `InteractPressed`) |
| X press | `AssistTogglePressed` | ship :298 |
| H press | `LevelTogglePressed` | ship :299 |
| E press | `InteractPressed` | PlayerInteractor.cs:37 (ship board/shipyard, then pick up debris) ; ship disembark SpaceshipSystem.cs:270 |
| V press | `CameraTogglePressed` | PlayerCameraRig.cs:68 ; cockpit view SpaceshipSystem.cs:264 |
| B press | `BuildMenuPressed` | BuildController.cs:78 |
| U press | `UpgradePressed` | BuildController.cs:83 (`TryUpgradeAimed`) |
| T press | `TargetModePressed` | PlayerInteractor.cs:42-45 (nuke auto-toggle first, else turret mode) |
| R press | `RestartPressed` | GameManager.cs:339 only in GameOver |
| Esc | `UnlockCursorPressed` | GameManager.cs:346 ; SettingsMenu.cs:37 |
| F10 | `SettingsPressed` | SettingsMenu.cs:31 |
| LMB press / held | `FirePressed` / `FireHeld` | BuildController.cs:200,259,275 ; GameManager.cs:348 (re-lock) ; PistolWeapon.cs:34 |
| RMB press | `CancelPressed` | BuildController.cs:108 |
| wheel | `Scroll` | BuildController.cs:104-106 (menu open) |
| 1..9 / 0 / - / = / [ / ] / N | `NumberPressed` 1..9 / 10 / 11 / 12 / 13 / 14 / 15 | BuildController.cs:86-103, ONLY when `MenuOpen` (:84) ; HUD lists them (HudView.cs:1136-1150) ; priority order 1-9,0,-,=,[,],N (GameInput.cs:53-66) |
`FakeInput` mirrors each member as a settable property (TestWorld.cs:10-37). Unbound: C F G I J K L M O P Y Z, Tab, Backquote, Comma, Period, Slash, Semicolon, Quote, Backslash, F1-F9 F11 F12, arrows, PageUp/Down, Home/End, Insert/Delete, numpad, mouse middle/side, gamepad.

Conflict analysis for 5차 keys: (1) `[` `]` = wire pole Mk2/Mk3 tools (Phase3Log.md:140; HUD menu rows) - only live while the build menu is open. (2) Step 1 demolish `X` hold: `X` is `AssistTogglePressed` while riding - gate demolish on `!player.IsRiding` and add a new Held member. (3) Step 4 digits `1`/`2` weapon switch collide with build-menu tools 1/2 while `MenuOpen`. (4) Step 5 `R` repair vs GameOver restart: `PlayerControlActive` is false in GameOver (InputLive needs Playing, GameManager.cs:136-139) so repair is naturally disabled there. (5) `T` priority cycle reuses T (TurretTargetMode enum values are stored in assets: append only, GameConfig.cs:13-19). (6) `U` upgrade unchanged.
Recommended conflict-free binding: keep spec keys `[`/`]` for time but ignore them while the build menu is open (driver checks `BuildController.MenuOpen` via `gm.Player.GetComponent<BuildController>()`, cached); new member `int TimeScaleStepPressed` (-1 for `[`, +1 for `]`, 0 for none/both) so `NumberFromKeys` and its tests are untouched. Fallback if the user dislikes the modal behaviour: `,` and `.` (unbound), or `PageUp/PageDown`.

### A8 - Right-top HUD timer
- Where: `HudView.RefreshTopBars` (HudView.cs:371-435), wave block :410-421; label created at :249-251 (`UiKit.Label(tr, "Wave", 26, UpperRight, TextMain, 10, 8, 404, 80)` inside `HudLayout.TopRight` 430x92, HudLayout.cs:73). String pipeline: key = `(WaveNumber, over, HudText.Tenths(TimeToNextWave))` cached in `lastWaveNumber/lastWaveOver/lastWaveTenths` (:61-62); text rebuilt only on key change: `"웨이브 N\n다음 웨이브까지 <b>" + tenths/10 + "." + tenths%10 + "</b>초"` or `"웨이브 N\n종료"` when GameOver. It is inline concatenation (about 10 allocations/s, none on unchanged frames) - not in `HudText`. `UiKit.Label` has overflow Wrap off and rich text on (UiKit.cs:66-68). No test asserts the literal wave text (grep: only `HudText.Tenths` is tested, HudStatusTextTests.cs:58-65; `TimeToNextWave` asserted at MeteorPlayTests.cs:480).
- `ImpactMarker` has no ETA (ImpactMarker.cs: only Meteor, LocalDirection, ring radius). The only existing ETA UI is the per-marker label `DetectedMeteorLabel(altitude, seconds)` for detected + on-screen meteors (HudView.cs:802-808, :877-885).
- Meteor model: spawn at `Planet.Center + dir*(R + 8000)` (WaveManager.cs:139), radial fall at constant `fallSpeed`, state = fixed direction + double distance (Meteor.cs:57-63); target = `DropZone.SampleTarget` in planet-local coordinates; world spawn direction pre-rotated by spin x fall time (DropZoneMath.SpawnDirection :180-184, WaveManager.cs:124-134).
- (a) Soonest among live meteors: `ETA_live = min over m in Meteor.Active, m.IsAlive of m.SecondsToImpact`, with `SecondsToImpact = max(0, (|p - c| - (R + r)) / v)` (Meteor.cs:174-182, same formula as `Advance`'s contact test :276-279). Spin does not enter (the collision body is a perfect sphere of radius R, no terrain height; spin only moves the landing point, never the time); no atmosphere model (detection altitude is only a visibility threshold); meteors that will hit an asteroid or be absorbed by a dome vanish earlier - not predicted (acceptable: "착탄" = planet surface; asteroid impacts could be added by a swept test but are out of scope). Use `Meteor.Active` (O(N) index loop, N<=250, zero GC), NOT `DetectionSystem.Detected` (undetected meteors above 500 m must count). `fallSpeed==0` => +inf -> skip.
- Exact pending part: meteors of the running wave that are not spawned yet: `ETA_pending = min over pending of ((p.Time - elapsed) + FallSeconds(spawnAltitude, r[p.Size], v[p.Size]))` - needs a small accessor on `WaveManager` (the list is private, WaveManager.cs:14-25). Include it: during the 0-12 s spread a pending small meteor can land before a live medium/large one.
- (b) Next wave when nothing is live or pending: `ETA_next = TimeToNextWave + fall(s*)` where `s*` = size with minimum fall time among sizes with `firstWave <= WaveNumber+1` and `spawnWeight>0` (small is always eligible => 177.751 s with defaults), optionally `+ E[min spawn offset] = spawnSpreadSeconds/(count+1)` (count = `CountForWave(WaveNumber+1)`; 3 s for wave 1). Randomness: offset `U(0,spread)` per meteor and size by weight are drawn inside `StartWave` (WaveManager.cs:80-85) from the private seeded `System.Random`; fall speed is deterministic per size and altitude constant, so only offset and size are random. The estimate is therefore a LOWER BOUND (+ expectation), exact only if `spawnSpreadSeconds==0` and a single size is eligible (wave 1 with defaults: sizes = small only, so only the offset is random: first impact in [25+177.75, 25+12+177.75] s = [202.75, 214.75] s). Exactness alternative: pre-roll the next wave plan right after the previous `StartWave` and consume it in the next one (RNG draw order must stay identical; `SampleBeltCenter` uses PlayTime at start so keep that draw late). Label the estimate (e.g. "약") and switch to exact when the wave starts (jump 0..+12 s).
- Final text rule: `if (live finite or pending finite) -> exact min; else if Waves.Running -> estimate; else "-"`. Keep whole seconds when >=10 s else tenths (existing `Tenths` rounding). Guard NaN/inf before `Tenths` (P7).
- Step 3 changes `waveInterval` 40 -> 300 s: gaps between waves (300 s) are longer than the fall (178 s) so the display alternates between exact live ETA and next-wave estimate; nothing in the formulas depends on the interval.

### A9 - Where an "x16" indicator can go
Constraints: TopRight 430x92 and Status top 124 fixed by tests (HudLayoutTests.cs:60-62,85-95); worst case Status bottom 440 (10 rows x30 + 16) vs Target(large) top 446 at 1080p (HudLayout.cs:81-84, 134-139) - 6 px slack; panel list for the overlap check = 11 rects (HudLayout.cs:214-229) at 6 resolutions incl. 1024x768 (HudLayoutTests.cs:16-20); HudLayoutPlayTests compare real RectTransforms to those rects by name (:185-211); detection markers avoid panels listed in `markerPanels` (HudView.cs:294-298); HudAllocationPlayTests demand 0 B in steady state.
Free space: none for a new panel (gap between TopCenter and TopRight is 186 px at 1080p but 58 px at 4:3 canvas; BottomLeft to Prompt gap 27 px at 4:3).
Recommendation: no new rect. Put the tag in line 1 of the existing wave label, e.g. `"웨이브 3  <b><color=#..>x16</color></b>"`, only when M!=1 (or dimmed "x1" when dev tools are on); include the multiplier index in the wave-text key so unchanged frames stay allocation-free; show effective multiplier when clipped ("x16 (실제 x9.8)"). Optional transient confirmation via `gm.Toast("시간 배속 x16")` (Toast uses unscaled time, GameManager.cs:380). Alternative slot: BottomLeft hint line "[F10] 설정" (HudView.cs:259) - small. A third text line or Status row requires changing the 92 px / StatusFixedRows contract and the Target margin; Step 7's "침공 경보" row will hit the same wall - plan both together (e.g. shrink `ShieldListLimit` or move Target).

### A10 - Verification plan for Step 1
Existing tests to reuse (all hand loops, parameterisable by dt/multiplier):
- projectile hits: Phase4MissilePlayTests (600 x Advance+Step 1/60; 1500 m, 3 sizes), MissileLauncherPlayTests.cs:584-595 (dt 1 / 0.5 swept), CombatPlayTests.cs:82-189 (turret shots = 5, shots == fireRate*seconds), LaserPlayTests, DefenseScenarioPlayTests (first 5 waves, real scene), NukeWeaponPlayTests.cs:190-210.
- impact prediction: DropZonePlayTests (FrameFall/FastFall + EndRecorder, error < 0.02-0.1 m), DetectionDisplayPlayTests.cs:131-225, MeteorPlayTests (belt cone), AsteroidMeteorPlayTests.
- asteroid period: AsteroidOrbitPlayTests.cs:341-396 (+ OrbitTestUtil `Period`), OrbitMathTests.
- shield 10-min restart: ShieldGeneratorPlayTests.cs:284-323 ; HudStatusPlayTests.cs:346-394.
- nuke reload: NukeWeaponPlayTests.cs:142-165.
New harness (PlayMode `[Test]`, no Unity frames, fast and deterministic):
1. `SimHarness.Run(Func<TestWorld> build, int multiplier, double gameSeconds, float realDt = 1f/60f, bool forceDriver = true)`: builds a fresh world (same seeds, `WaveConfig.randomSeed` already 20240131 in `TestWorld.Create`), subscribes `Meteor.Ended`, then loops `world.Gm.Sim.RunFrame(realDt)` until `PlayTime >= gameSeconds`. Returns a `Trace`: ordered `MeteorEnd` (+ PlayTime at event, `LocalPoint`, `PredictedLocalDirection`, outcome), `Turret.ShotsFired`, `Laser.TotalDamageDealt` (Laser.cs:59), `MissileLauncher.MissilesLaunched`, `Missile.Outcome/ClosestApproach/Age`, `NukeSilo.LaunchCount/ReloadRemaining`, `ShieldGenerator.IsOffline` flip PlayTime, asteroid `CenterD` samples + measured period, `Planet.SpinDegrees`, `Stats`, `Wallet`.
2. For each scenario run multiplier 1 and 64 (and 2, 8, 32) and assert: identical event lists (counts, order, outcomes), event times equal to the step, impact points equal within 1e-3 m (bit-equal expected for power-of-two multipliers), shots/damage equal, predicted-vs-actual impact error equal and <= the x1 bound, period within 0.05 s, shield restart within one step of 600 s, nuke reload ends at 180 s +- one step.
3. Scenarios: S1 3 turrets vs 10 small meteors through range; S2 launcher + radar vs falling meteor from 1500 m (Phase4 setup); S3 laser vs mixed sizes; S4 wave-driven meteors on a spinning planet with shield + asteroid in the path (DropZone real flow, Waves.Running); S5 shield offline -> 600 s; S6 nuke cluster, reload 180 s; S7 asteroid orbit 2 laps; S8 compressed DefenseScenario (5 waves with the Step-3 interval) using `RunFrame`.
4. Negative controls (prove the test has teeth): same scenarios with the plan forced to ONE coarse step (`maxSubstepSeconds=huge`, M=64) must FAIL on turret shot count (~1/12.8), laser kill time, wave spawn time; this documents why sub-stepping exists.
5. Driver-vs-legacy equivalence (order replication): `[UnityTest]` with `Time.captureDeltaTime=1/60`, short scenario (30-60 s game time, ~2000-3600 frames): run once with the legacy Updates (M=1), once with the driver forced at M=1 (and once at M=64 for 1/64 of the frames); compare the same Trace. Needs `Sim.ForceDriver` test hook.
6. Pure EditMode: `SimStepPlans.Compute` table (x1 pass-through at dt 0.5; x64 @1/60 => 64 x 1/60 exactly; cap/clip; dt 0; non-power-of-two M), multiplier ladder clamp, `DevTools` availability, `ImpactEta` (live min, pending, next-wave formula for sizes/firstWave/weights, inf/NaN, rounding), `HudText` formatting, migration Step 23 defaults, `IInputSource` mapping for the time keys.
7. Real-frame sanity (`[UnityTest]`, captureDeltaTime 1/60, x64): after 60 frames `PlayTime` advanced 64.0 +- one step, `EffectiveMultiplier` ~64, zero errors in log, HUD tag shows "x64", Settings pause yields no advance.
8. Release gate: `DevTools.IsAvailable(cfg)` false when `enabled=false`; optional player-script compile test.

---

## 7. Recommended design, risks, files to modify

### 7.1 Design summary
1. `SimStepPlan` (pure) + `SimulationLoop : MonoBehaviour` `[DefaultExecutionOrder(-150)]`, created in `GameManager.Awake` (`Sim` property). Public: `Multiplier`, `MultiplierIndex`, `EffectiveMultiplier`, `DrivesThisFrame`, `ForceDriver` (test hook), `SetMultiplierIndex(int)` (no-op if `!DevTools.IsAvailable`), `RunFrame(float realDt)`, `Step(float h)`.
2. `Step(h)` order exactly as 3.3; snapshots in reused `List<T>`; skips `!isActiveAndEnabled`/`IsDestroyed`; no allocations.
3. Gating pattern in each existing `Update()`: `GameManager gm = GameManager.Instance; if (gm != null && gm.Sim != null && gm.Sim.DrivesThisFrame) return;` (wrap in a static helper `SimulationLoop.Drives()` to keep it one line). Release build: helper is a constant `false`.
4. Input: `IInputSource.TimeScaleStepPressed` (+ DeviceInputSource: `]`=+1 `[`=-1; FakeInput property). Driver applies it only when `gm.PlayerControlActive` and the build menu is closed.
5. HUD: wave block rewritten (live/pending/next-wave ETA + multiplier tag on line 1), new pure `ImpactEta`/`HudText` helpers; no new panel.
6. Config: `DevToolsConfig` + Step 23.
7. 5차 rules for new systems: world timers = `PlayTime` deadlines or `SimStep(h)` registered in the driver (give each a phase number in the -100..30 scheme); player-input timers (gather hold, demolish hold, pistol cooldown, respawn countdown if player-facing) = real dt. Do not use `UnityEngine.Random` for sim state. Initialise in `Awake/OnEnable`, not `Start`.

### 7.2 Risks
- R1 Order replication mistakes (mitigated by A/B tests 5, step 5 in A10). R2 Cost at x64 with 5차 enemies (cap + stride). R3 FX flood (cap). R4 `Physics.SyncTransforms` per MoveTo (optional deferral). R5 `float elapsed` drift (convert). R6 GC-source and DefenseScenario observer semantics shift when the driver drives (metrics only). R7 modal `[`/`]` behaviour may surprise; fallback keys listed. R8 If lead picks "unified driver at x1" instead of Option H, the order-6 observer, MissileLauncher real-loop test and 0.2-0.5 s-frame tests change behaviour (k sub-steps per long frame) - re-run whole suite and expect edits. R9 Release gating cannot be proven by existing scripts. R10 `Time.maximumDeltaTime` still caps `Time.deltaTime` at 1/3 s in real play: at x64 a 3 fps hitch becomes 21 s of sim (clipped by `maxStepsPerFrame`).

### 7.3 Files to modify
Runtime (new): `R/Game/SimulationLoop.cs` (+`SimStepPlan` in `R/Core/`), `R/Game/DevTools.cs`.
Runtime (edit): `R/Game/GameManager.cs` (Sim property, Awake AddComponent, gate :334), `R/Planet/Planet.cs` (Step + gate :115), `R/Planet/Asteroid.cs` (gate :138), `R/Meteors/WaveManager.cs` (gate :49, `float elapsed`->double, ETA accessors), `R/Meteors/Meteor.cs` (gate :262), `R/Meteors/DetectionSystem.cs` (gate :100), `R/Buildings/TransmissionSystem.cs` (gate :65), `R/Buildings/Turret.cs`, `Laser.cs`, `MissileLauncher.cs`, `NukeSilo.cs`, `Missile.cs`, `ShieldGenerator.cs`, `R/Meteors/Debris.cs` (gates), `R/Config/GameConfig.cs` (DevToolsConfig), `R/Game/GameInput.cs` (IInputSource member + device mapping), `R/UI/HudView.cs` (wave block :410-421), `R/UI/HudText.cs` (ETA/tag helpers), optional `R/Game/Fx.cs` (cap), optional `R/Planet/CelestialBody.cs` (sync deferral).
Editor: `E/GameConfigMigrations.cs` (Step 23); run `-Mode build` to re-save `Assets/Settings/GameConfig.asset`.
Tests: `T/PlayMode/TestWorld.cs` (FakeInput members, `StepWorld`, statics), new `T/EditMode/SimStepPlanTests.cs`, `DevToolsTests.cs`, `ImpactEtaTests.cs`, new `T/PlayMode/TimeMultiplierPlayTests.cs` + `SimHarness.cs`; update `GameConfigMigrationTests.cs` (add Step 23 assertions); Docs: `D/DevNotes.md` Update-order table (+ -150 SimulationLoop), `D/Phase5Log.md`.

### 7.4 Open decisions for the lead
Option H (recommended) vs unified; hMax 1/60 vs 1/30; key policy for `[`/`]`; ship at M>1 (force x1?); freeze sim on GameOver; ETA label wording and pre-roll; FX policy; whether multiplier resets on `Restart()` (it does if kept as a GameManager instance field).
