## TL;DR

Surveyed at HEAD 7c5c01f ([4차-5단계]), tree clean. Evidence = source reading + TestResults archive. Last full green gate = tag `phase4s5`: EditMode 400/400 (8.8 s), PlayMode 682/682 (386.6 s), C# error/warning 0/0 (Docs/Phase4Report.md:3; TestResults/phase4s5_*). [VERIFIED] Legend: a claim without a tag was read at the cited path:line (or in the cited log/xml) = [VERIFIED]; guesses are marked [INFERRED] or UNVERIFIED. Paths are repo-relative (Assets/Scripts/... shortened to Runtime/, Editor/, Tests/EditMode/, Tests/PlayMode/ where unambiguous).

1. One gate (compile -> build -> edit -> play) = 30-55 s + 38-78 s + 31-44 s + 400-450 s wall (play seen 312-688 s; +50% under load) = about 9-10 min per attempt. Every Unity launch has ~20-25 s fixed cost (filtered play runs: 10-40 s). [VERIFIED from log Date header vs mtime]
2. A DIFFERENT project's Unity batch (`ProjectMine-mirror`, EditMode, PID 26308) was running during this survey. `unity-run.ps1:38-40` only blocks Unity.exe whose command line contains THIS project path. Load-sensitive tests (section 5.3) can flake; run the play gate when no other Unity job runs.
3. PlayMode time: 577/682 tests <= 0.1 s (7.5 s total). 37 tests > 1 s = 357 s (92%). FinalPerformance 11 tests 176 s + DefenseScenario 73 s + VisualSmoke 8 tests 33 s + Phase3Perf 26 s + PlanetPerf 10 s = 82%. Fast `[Test]`s are almost free; slow tests need an explicit budget.
4. `TestWorld.Create(Action<GameConfig> tweak=null, bool withWaves=false, bool terrain=false, bool withPlayer=false, bool asteroids=false)` (TestWorld.cs:74): COPY of GameConfig.asset, wave seed forced 20240131, real GameManager with all services; NO HUD, NO camera, NO player/asteroids/waves/chunks by default. `Update` never runs in `[Test]` -> call `Tick/Advance/Step` by hand; `[UnityTest]` runs the real loop.
5. Add new TestWorld/GameManager.CreateForTests options as optional params at the END, default OFF (215 `Create` calls, 85 bare). HQ / nests / resource fields / invasion must not spawn by default. 12 tests load the real Game.unity; 11 of them set `Waves.Running=false` right after loading (DefenseScenarioPlayTests deliberately runs the waves): new systems need the same switch.
6. `IInputSource` is implemented by `FakeInput` in TestWorld.cs:10-37: every new input member breaks the test assembly until added there. `[` `]` are build tools 13/14 in `GameInput.NumberFromKeys` (GameInput.cs:62-63) and pinned by RelayRulesAndTextTests.cs:167-175.
7. Static registries (Building.All, Meteor.Active, Debris.All, Missile.Active are reset by TestWorld.ResetStatics:98). Any NEW static list needs `[RuntimeInitializeOnLoadMethod(SubsystemRegistration)] ResetStatics` + a line in TestWorld.ResetStatics/Dispose, and objects must be parented under GM/planet or tracked, or they leak across tests.
8. Real-loop speed: TestWorld loop without camera/HUD = 4801 frames in 1.7 s (0.35 ms/frame, AsteroidOrbitPlayTests metric). Game scene + HUD + RT = 2.2 ms/frame (543.5 s game time in 73.4 s, DefenseScenario). 30 min @60 Hz = 108,000 frames. Use `Time.captureDeltaTime` 0.05-0.25 s, `vSyncCount=0`, `targetFrameRate=-1`, `[Timeout]`, or a headless Sim harness.
9. `-Mode build` = PrototypeBuilder.BuildAll (PrototypeBuilder.cs:40-63): settings -> URP/bloom -> GameConfig (migrate) -> MaterialFactory.CreateAll -> ArtModels.EnsureReady -> PrefabFactory.Populate -> NukeAudio -> Game.unity rewritten. New primitive prefab = MeteorMaterials field + `Lit()` in CreateAll + builder with `Prims.Create` + `Save(root,name)` + public PrefabCatalog slot. `MaterialFactory.Lit/Transparent` are private (MaterialFactory.cs:211,269).
10. Build traps: `PrefabFactory.SetRef/SetInt` only LogError on a mistyped field (build still exits 0); enlarged PrefabCatalog arrays keep the serialized length (index-assign throws); a MonoBehaviour must live in its own same-named file; build rewrites Game.unity (fileID churn) and ~100 Combined meshes (byte-identical, no git diff).
11. GameConfigMigrations: 22 steps, asset schemaVersion 22. Patterns: old-default conditional replace (14,16,17,18), whole-group assign (15,16), null-guarded marker that only forces a re-save (19-22). Every step must be a no-op on a fresh config (GameConfigMigrationTests.cs:505-513). `EffectPreferencesTests.cs:40` hard-codes `Apply==1` from v21 and fails the moment step 23 exists.
12. YAML regex asserts on the asset (GameConfigMigrationTests.cs:709-745) pin key ORDER of turret/missileLauncher/laser/shield/asteroid/build+footprint/wire/spaceship groups. Append new fields at the END of a group and extend the regex; asset must be rebuilt first.
13. Enum-count tests: BuildToolEnumTests.cs:23-24, RelayRulesAndTextTests.cs:121-122, PylonLinkMathTests.cs:397 (16 tools / 14 kinds). `HudLayout.BuildMenuToolCount=15` (HudLayout.cs:91); layout math caps the menu at 19 tools (2*148 + 154 + 32N <= 1080). 9 test files enumerate `BuildingKind`/`BuildTool`: 7 loop over every kind (RelayRules, AsteroidBuildRules, AsteroidFacilities, DefenseBuild, FootprintPlay, HudTargetCache, TransmissionBuild), 3 assert the enum lengths.
14. Churn: Wallet is used in 37 test files (224 `.Amount`, 89 `.Add(`, 148 `build.*Cost`, 47 `CostOf(`); `SpawnExtractor` 120 uses/34 files; `Building.All.Count` 52 refs/18 files; ~50 asserts with literal power numbers; T-mode tests 9 files; Game-scene tests 12.
15. Compile gate: no analyzers/.editorconfig/warnaserror; `suppressCommonWarnings: 1`; C# 9; all 5 asmdefs incl. tests compile in `-Mode compile`; every non-play run recompiles (8-10 s) so `error CS/warning CS` counts in compile/build/edit logs are meaningful. Meteor.Runtime has no Unity.Mathematics/Burst/Collections reference.
16. Hazards: compile error -> unity-run.ps1 can hang ~10 min (VBCSCompiler); `WaitForEndOfFrame` hangs batch PlayMode; `Debug.LogError` fails PlayMode tests (runtime uses only LogWarning); killed runs leave `Assets/InitTestScene<guid>.unity`; allocation tests must use PerfCounters/`HudAllocationPlayTests.PrimeHeap`, never `GC.GetAllocatedBytesForCurrentThread`.
17. ProjectSettings/TimeManager.asset: Maximum Allowed Timestep 0.33333334. At 64x/60 fps the scaled step is 1.07 s; whether Unity clamps `Time.deltaTime` to 1/3 s, and how `captureDeltaTime` combines with `timeScale`, is UNVERIFIED (needs a 20-line probe, section 6 F7.6).

---

## 1. Inventory

### 1.1 Run tooling (Tools/, TestResults/)
| Item | Facts |
|---|---|
| `Tools/unity-run.ps1` (58 lines) | params `-Mode compile|build|edit|play` (mandatory), `-Tag` (default `run`), `-Filter`, `-NoGraphics`, `-ShotDir` (unity-run.ps1:18-24). Unity path from `ProjectSettings/ProjectVersion.txt` -> `C:\Program Files\Unity\Hub\Editor\6000.3.14f1\Editor\Unity.exe` (:27-30). Log `TestResults\<Tag>_<Mode>.log`, xml `<Tag>_<Mode>_results.xml`; same-tag old files deleted first (:32-36). Throws if a Unity.exe whose CommandLine contains the project path exists (:38-40). Args: `-batchmode -projectPath <p> -logFile <log> [-nographics]` + per mode (:44-49): compile=`-quit -executeMethod ProjectMeteor.EditorTools.BatchTools.Ping`, build=`... BatchTools.BuildPrototype`, edit/play=`-runTests -testPlatform EditMode|PlayMode -testResults <xml>`; `-testFilter` (:50); `-ShotDir` creates dir and sets env `METEOR_SHOT_DIR` (:51); `Start-Process -WindowStyle Hidden -PassThru` + `WaitForExit` (:53-56); prints `MODE=.. EXIT=.. elapsed=..s log=.. xml=..`, exit code = Unity's (edit/play: 0 all passed, 2 some failed). [VERIFIED]
| `Tools/unity-report.ps1` (60 lines) | `-Tag`, `-Metrics`, `-Errors`. Per mode edit/play: totals line + `FAIL: <fullname>` with first 5 message lines joined by ` | ` + per-class pass counts (:22-36); for logs build/edit/play/compile: `error CS=n, warning CS=n` counted by `Select-String "error CS"/"warning CS"` (:41-50, first 25 lines printed when -Errors or n>0); `-Metrics` prints unique lines matching `^\[METRIC\]` from `<tag>_edit.log` and `<tag>_play.log` (:52-60). [VERIFIED]
| `TestResults/` | git-ignored (`.gitignore`: `/TestResults/`, `*.log`). 1144 files, ~650 MB. Names `<tag>_<mode>.log/_results.xml`, screenshot dirs `shots_<tag>`, report dirs `phase3/`, `phase4/` (hard-coded by DefenseRangeVisibility/DefenseScenario/Nuke*/Settings tests). |
| Docs | Docs/DevNotes.md sections 4 (:123-139 run), 5 (:140-158 test rules), 6 (:160-234 pitfalls), 9 (:259-267 perf method), 10 (:269-286 art), tail (:347-357 4차). Phase4Report.md:3-15 (per-step test counts). No Phase5 docs exist yet. |

### 1.2 Assemblies (asmdef files, all under Assets/Scripts)
| asmdef | rootNamespace | references | platforms / constraints |
|---|---|---|---|
| `Meteor.Runtime` (Runtime/Meteor.Runtime.asmdef) | ProjectMeteor | Unity.InputSystem, Unity.RenderPipelines.Core.Runtime, Unity.RenderPipelines.Universal.Runtime, UnityEngine.UI | all platforms, autoReferenced true, allowUnsafe false |
| `Meteor.Editor` (Editor/) | ProjectMeteor.EditorTools | Meteor.Runtime, URP Core Runtime, URP Runtime | Editor only, autoReferenced false |
| `Meteor.Tests.Common` (Tests/Common/) | ProjectMeteor.Tests | Meteor.Runtime | defineConstraint `UNITY_INCLUDE_TESTS`; contains Metric.cs, ChunkTestUtil.cs (V3d). No nunit/TestRunner reference. |
| `Meteor.Tests.EditMode` (Tests/EditMode/) | ProjectMeteor.Tests | UnityEngine.TestRunner, UnityEditor.TestRunner, Meteor.Runtime, **Meteor.Editor**, Meteor.Tests.Common, Unity.InputSystem; nunit.framework.dll (overrideReferences) | Editor only |
| `Meteor.Tests.PlayMode` (Tests/PlayMode/) | ProjectMeteor.Tests | UnityEngine.TestRunner, UnityEditor.TestRunner, Meteor.Runtime, Meteor.Tests.Common, URP Runtime; nunit.framework.dll | all platforms; **no Meteor.Editor, no Unity.InputSystem** -> editor APIs only via `#if UNITY_EDITOR` + `UnityEditor.AssetDatabase` (TestWorld.cs:89-95) |
[VERIFIED: the five .asmdef files]. Packages: URP 17.3.0, inputsystem 1.19.0, test-framework 1.6.0, test-framework.performance 3.4.0 (present, unused), ugui 2.0.0; burst 1.8.29 / collections 2.6.5 / mathematics 1.3.3 are installed transitively but NOT referenced by any asmdef (Packages/packages-lock.json).

### 1.3 Editor pipeline classes (Assets/Scripts/Editor, all in Meteor.Editor)
| File (lines) | Role |
|---|---|
| BatchTools.cs (29) | `Ping()` (compile check, logs `[BatchTools] Ping OK`), `BuildPrototype()` (calls `PrototypeBuilder.BuildAll`, catches -> `EditorApplication.Exit(1)`) |
| PrototypeBuilder.cs (241) | Menu `ProjectMeteor/Build Prototype`, `BuildAll()` :40, `BuildScene()` :140; consts `ConfigPath/CatalogPath/ScenePath/CameraFarClip 60000` |
| PrefabFactory.cs (195) | `Populate(catalog, MeteorMaterials, config)` :15-78; `Save(root,name)` :80; `BuildImpactMarker` :90; `BuildAsteroid` :127; internal helpers `NewChild` :147, `SetRef` :155, `SetRefs` :168, `SetInt` :182 (no SetFloat/SetBool) |
| ArtPrefabs.cs (581) | model-based builders (`BuildExtractor(int level)` :141 root name `"Extractor_L"+level`, Turret, MissileLauncher, Laser, ShieldGenerator, Radar, Pylon, WirePole(tier), LaunchPad, Transmitter, Receiver, Spaceship, Player, Missile, Meteor, Debris); helpers `Instantiate/AddVisual/BoundsOf/Node/AddCapsule/AddBox/AddDeckBox/PowerSocket` |
| NukeArtPrefabs.cs (77) | `BuildMissile(materials)`, `BuildSilo(config)` (4차 precedent of a new building with a model + moving hatches) |
| MaterialFactory.cs (748) | `MeteorMaterials` bag :9-36; `CreateAll(config)` :78-187; `Glow()` :72; `Lit()` :211 (private); `LitAt()` :221; `Transparent()` :269 (private); `PbrLitAt` :296; `ParticleAdditiveAt` :357; `EnsurePlanetMesh/EnsureAsteroidMesh`; `EnsureFolder` :739 (public) |
| ArtMaterials.cs (238) / ArtTextures.cs (179) / ArtModels.cs (213) / ArtModelInspector.cs (115) | FBX shared materials (Assets/Art/Materials, 21 mats), import rules (`ArtModelPostprocessor`), model list `ArtModels.All` (33 names), `Load/Inspect/FindNode` |
| ModelCombiner.cs (136) | `Bake(root, movingNodes)` merges enabled MeshRenderers per (moving group x material) into `Assets/Art/Combined/<root>__<group>__<mat>.asset`, disables originals |
| NukeAudioAssets.cs (71) | writes `Assets/Audio/NukeSiren.wav/NukeExplosion.wav` only if missing; creates NukeCloud.mat; sets catalog audio slots |
| GameConfigMigrations.cs (194) | `Steps` (22), `Apply`, `MigrateAsset`, `LatestVersion` |

### 1.4 PlayMode test infrastructure (Assets/Scripts/Tests/PlayMode, 11 helper files of 84)
| File | Contents |
|---|---|
| TestWorld.cs (359) | `FakeInput : IInputSource` (:10-37), `FakeCursor : ICursorControl` (:43-47), `TestWorld : IDisposable` (:55-358) |
| PerfWorld.cs (392) | `PerfGeometry.Offset`, `PerfCluster` (layout strings `Rows` 40 buildings / `Rows50` 50, letters E=Extractor Lv5 T M L S R P X V), `PerfMeteors` (60/100 flying meteors, Replenish, Reseed), `PerfCounters` (ProfilerRecorder bag), `FrameStats` |
| GameSceneDecor.cs (100) | `GameScenePath`, `UnloadGameScene()` (UnityTearDown helper), `Offset`, `Spawn<T>`, `Decorate(gm)` (extractor Lv1-5 row via `GetExtractorPrefab(i+1)`, turret, wires, 3 debris, `Wallet.Add(150)`) |
| ModelPrefabChecks.cs (296) | `DrawnMeshCount`, `Shape`, `AssertEmissionPeakAtMost(prefab,1.8f)`, `AssertNoPrimitiveShapes`, `AssertModelBuilding` (:79-100), `AssertSpaceshipPrefab`, `AllBuildingPrefabs` (:144-158 = Extractor L1-5 + 9), `WirePolePrefabs`, `AssertWirePolePrefabs` |
| DropZoneTestUtil.cs (152) | `FastFall`, `FrameFall(planet, Func<int,float> frameDt)`, `LocalImpactFromSpawn`, `AroundCenter`, `SurfaceSpeed`, `ZoneCenterFor`, `ManyMeteors`; `EndRecorder` |
| OrbitTestUtil.cs (224) | `OrbitTestUtil` (period/plane measurement), `AsteroidCourse` (Scan/PassingSpawn/ContactSpawn independent truth), `AsteroidFrameProbe` (LateUpdate 1000) |
| RelayTruth.cs (105) | independent transmitter/receiver connection truth (Rodrigues + quadratic) |
| TestBody.cs (80) | test-only orbiting/spinning `CelestialBody` (Step / StepViaMoveTo / Advance) |
| PerfViewRig.cs (85) | free camera in LateUpdate order 5 (SurfaceLooksAtAsteroid / OrbitBeside) |
| MarkerLateProbe.cs (71) | LateUpdate 1000 observer for HUD marker projection error |
| Phase3GcControl.cs (19) | known-allocation control component for GC counter validation |
Tests/Common: `Metric.Log(string)` (Metric.cs) and `V3d`/`ChunkTestUtil` (ChunkTestUtil.cs).

### 1.5 Suite statistics (phase4s5 xml/logs)
- EditMode: 44 files, 400 tests, run duration 8.79 s (slowest: AsteroidCollisionMathTests random scene 1.90 s, ChunkSeamTests 1.02 s, TransmissionMathTests 0.91 s). 252 `[METRIC]` lines.
- PlayMode: 73 test files + 11 helpers, 80 `TestFixture` suites (EditMode 46), 682 tests, 386.57 s; attribute counts `[Test]` 379, `[UnityTest]` 116, `[TestCase]` 172 (+ EditMode 331 / 0 / 69). 820 `[METRIC]` + 77 `[SHOT]` lines. Order = alphabetical by class then method (xml order starts ArtCombinedMeshPlayTests, ends WireViewPlayTests). No `[Order]/[Category]/[Retry]/[Explicit]/[Ignore]/[OneTimeSetUp]` anywhere (grep). Two `[TestCaseSource]`.
- Environment: i5-13500H 16 threads, 16 GB RAM, Intel Iris Xe (Direct3D11), Windows 11, Unity 6000.3.14f1, quality level Ultra in play mode (DevNotes.md:262).

### 1.6 Generated / committed assets
Assets/Prefabs: 29 prefabs (Asteroid, Debris, Extractor_L1..L5, ImpactMarker, Laser, LaunchPad, Meteor_Small/Medium/Large, Missile, MissileLauncher, NukeMissile, NukeSilo, Player, Pylon, Radar, Receiver, ShieldGenerator, Spaceship, Transmitter, Turret, WirePole_Mk1..3). Assets/Materials 52 .mat; Assets/Art: Models 33 FBX (13 MB), Materials 21, Combined 99 mesh assets (24 MB), Textures 7.5 MB. Assets/Settings: GameConfig.asset (schemaVersion 22), PrefabCatalog.asset, Meteor_URP/Renderer/BloomVolume. Assets/Scenes/Game.unity (754 lines). Meshes 2, Textures 5, Shaders 2 (DefenseRangeOverlay, NukeCloud), Audio 2 wav. `m_UseSRPBatcher: 1` (Settings/Meteor_URP.asset:72). No GPU instancing anywhere (`enableInstancing`/`RenderMeshInstanced`/`DrawMeshInstanced` have 0 hits; materials have `m_EnableInstancingVariants: 0`).

---

## 2. Key APIs (exact signatures)

```csharp
// Tests/PlayMode/TestWorld.cs
public static TestWorld Create(Action<GameConfig> tweak = null, bool withWaves = false, bool terrain = false, bool withPlayer = false, bool asteroids = false)   // :74
public static void ResetStatics()                         // :98  Building.All, Meteor.Active, Debris.All, Missile.Active, GameInput.ResetToDevice()
public GameConfig Config; PrefabCatalog Catalog; GameManager Gm; Planet Planet => Gm.Planet; Camera Camera   // :65-69 (Camera only after CreateCamera)
public Asteroid AsteroidNamed(string name)                // :120  "L1" or "소행성 L1"
public void StepSky(float dt)                             // :134  Gm.AdvancePlayTime(dt) + all asteroids UpdateOrbit
public void SetSky(double playTime)                       // :143
public void StepFrame(float dt)                           // :151  AdvancePlayTime + Planet.Rotate(RotationSpeedDeg*dt) + asteroids
public static Vector3 Dir(float lonDeg, float latDeg)     // :169
public Vector3 Offset(Vector3 fromDir, float meters, Vector3 tangentHint)   // :177
public Vector3 Ring(Vector3 fromDir, float meters, float headingDeg)        // :188
public Vector3 SurfacePoint(Vector3 direction)            // :197
public Building SpawnBuilding(BuildingKind kind, Vector3 direction, int extractorLevel = 1)                     // :202 (no cost/space rules)
public Building SpawnBuilding(CelestialBody body, BuildingKind kind, Vector3 direction, int extractorLevel = 1) // :218
public Building SpawnBuildingLocal(CelestialBody body, BuildingKind kind, Vector3 localDirection, int extractorLevel = 1) // :271
public Extractor SpawnExtractor(Vector3 direction, int level = 1)  // :227 ; SpawnTurret/MissileLauncher/Laser/Shield/Radar/Pylon(Vector3) :229-239
public WirePole SpawnWirePole(Vector3 direction, int tier = 1) // :242 ; (CelestialBody body, Vector3 direction, int tier = 1) :245
public LaunchPad SpawnLaunchPad(Vector3) :248 / (CelestialBody, Vector3 localDirection) :251 ; SpawnTransmitter :262 ; SpawnReceiver :265
public Meteor SpawnMeteor(MeteorSize size, Vector3 worldPosition)  // :280
public PlayerController SpawnPlayer(Vector3 direction)    // :282 (NOT gm.Player)
public Camera CreateCamera()                              // :291 tag MainCamera
public void Track(GameObject go)                          // :299
public void LimitFrameRate(int fps)                       // :305 (vSync 0 + targetFrameRate; Dispose restores)
public static MeshFilter AddProbeCube(Building b)         // :211
public void Dispose()                                     // :319

// Runtime/Game/GameManager.cs
public static GameManager CreateForTests(GameConfig testConfig, PrefabCatalog testCatalog, bool withWaves = false, bool withPlayer = false, bool withAsteroids = false)  // :153
public void AdvancePlayTime(float dt) // :107 (only while Playing)   public void SetPlayTime(double seconds) // :113
public bool CursorLockEnabled {get;set;} :119   public ICursorControl CursorControl {get;set;} :125   public bool ModalOpen {get;set;} :145
// NOTE: HudView is never created by TestWorld/GameManager; Game.unity has a "HUD" GameObject with HudView (PrototypeBuilder.cs:221-222)

// Runtime/Game/GameInput.cs
public interface IInputSource { Vector2 Move, Look; bool JumpPressed, FirePressed, FireHeld, CancelPressed, InteractPressed, CameraTogglePressed, BuildMenuPressed, UpgradePressed, TargetModePressed, RestartPressed, UnlockCursorPressed, SettingsPressed; int NumberPressed; float Scroll; bool AscendHeld, DescendHeld, BoostHeld, RollLeftHeld, RollRightHeld, AssistTogglePressed, LevelTogglePressed; }  // :8-34
public static int NumberFromKeys(Func<Key,bool> pressedThisFrame)   // :53 (1-9, 0->10, '-'->11, '='->12, '['->13, ']'->14, N->15)

// Tests/Common/Metric.cs
public static void Metric.Log(string message)  // Debug.Log("[METRIC] " + message)

// Tests/PlayMode/PerfWorld.cs
public static PerfCluster PerfCluster.Build(GameManager gm, CelestialBody body, Vector3 up, Vector3 forward, Vector3 right, float spacing, float centerAhead, string[] layout = null)  // :68
public static PerfMeteors PerfMeteors.Spawn(GameManager gm, int detected = 40, int hidden = 20) // :166 ; int Replenish(GameManager) :187 ; void Reseed(gm, Vector3 centerLocal, float radiusMeters, int seed) :216
public PerfCounters()  // keys: MainThread ScriptUpdate ScriptLateUpdate PhysicsSync Culling UpdateAllRenderers UpdateCanvases PresentFrame WaitLastPresentation WaitForPresent WaitForRenderThread GcBytes GcAllocs SetPass DrawCalls Batches Triangles Vertices ShadowCasters
   void Reset(); void Sample(); Reading Read(string key, int frames) /*Valid,Samples,PerFrameMean,Max*/; bool IsValid(string)
public static FrameStats FrameStats.From(double[] times) // Count Mean Median P95 P99 Max Min ; static double Fps(double ms)

// Tests/PlayMode/DropZoneTestUtil.cs
public static double FastFall(Planet planet, float coarse = 1f, float margin = 1e-4f, int maxSteps = 400000)
public static double FrameFall(Planet planet, Func<int,float> frameDt, int maxFrames = 400000)
public static Vector3 LocalImpactFromSpawn(Planet, Meteor)  /  AroundCenter(Vector3 centerLocal, double arcMeters, float planetRadius, float azimuthDeg)

// Tests/PlayMode/GameSceneDecor.cs
public const string GameScenePath = "Assets/Scenes/Game.unity"; public static IEnumerator UnloadGameScene(); public static Result Decorate(GameManager gm)

// Editor
PrototypeBuilder.BuildAll()                                   // :40
PrefabFactory.Populate(PrefabCatalog catalog, MeteorMaterials m, GameConfig config)   // :15
Prims.Create(string name, Mesh mesh, Material material, Transform parent, Vector3 localPosition, Vector3 localScale)  // Runtime/Game/Prims.cs:28 ; Prims.Sphere/Cube/Cylinder (cylinder mesh r=0.5,h=2)
internal static Color MaterialFactory.Glow(Color hue, float peak = 1.6f)   // :72
static Material MaterialFactory.Lit(string name, Color baseColor, Color emission, float smoothness, Texture2D baseMap = null, Texture2D emissionMap = null) // :211 (private)
ModelCombiner.Result ModelCombiner.Bake(GameObject root, IEnumerable<Transform> movingNodes)   // :34
GameConfigMigrations.Steps (IReadOnlyList<Step>), int Apply(GameConfig), int MigrateAsset(GameConfig), int LatestVersion  // :34,167,182,164
```

---

## 3. Control/data flow

### 3.1 Per-step gate (what the 4차 steps did; Phase4Report.md:5-15)
`-Mode compile` (optional, 30-55 s) -> `-Mode build` (only if prefab/material/config/scene changed) -> `-Mode edit` -> (optional filtered `-Mode play -Filter ...` probe, 10-40 s) -> full `-Mode play` -> `unity-report.ps1 -Tag t -Errors` -> `git status` (check Game.unity, `Assets/InitTestScene*`, new `.meta`) -> commit. Real chain for phase4s5: build 12:18:37Z (43 s) -> edit 12:21:37Z (37 s wall, tests 8.8 s) -> probe 12:23:16Z (23 s) -> play 12:24:50Z..12:31:34Z (404 s wall, tests 386.6 s). [VERIFIED from log Date vs mtime]

### 3.2 `-Mode build` order (PrototypeBuilder.BuildAll, :40-63)
EnsureFolder(Settings, Scenes) -> `ConfigureProjectSettings` (Linear color space, product name, 1600x900 windowed, runInBackground) -> `EnsureRenderPipeline` (URP asset: HDR on, MSAA 2, shadowDistance 120; assigned to GraphicsSettings + every quality level) -> `EnsureBloomProfile` (threshold 0.9, intensity 1.3, scatter 0.7) -> `LoadOrCreate<GameConfig>` + `GameConfigMigrations.MigrateAsset` (SetDirty only when a step applied) -> `MaterialFactory.CreateAll` (Assets/Materials/*.mat, Assets/Textures, Assets/Meshes) -> `ArtModels.EnsureReady` (shared art mats, reimport all FBX, Player Chest mapping) -> `LoadOrCreate<PrefabCatalog>` -> `PrefabFactory.Populate` (Assets/Prefabs, Assets/Art/Combined) -> `NukeAudioAssets.Build` -> `AssetDatabase.SaveAssets` -> `BuildScene` (NewScene Empty; reload assets by path; Main Camera(+AudioListener, URP data), Sun, Fill Light, Global Volume(bloom), `Planet.Create`, GameManager with serialized refs config/catalog/planet/mainCamera + `spawnAsteroids=true` set through SerializedObject and read back, HUD(HudView); `EditorBuildSettings.scenes`) -> SaveAssets/Refresh. Clean log signals: `[GameConfigMigrations] GameConfig 스키마 21 -> 22 (1개 항목 적용)`, `[PrototypeBuilder] 완료: Assets/Scenes/Game.unity`, `[BatchTools] BuildPrototype OK` (TestResults/phase4s5_build.log:427,951,963). [VERIFIED]

### 3.3 `TestWorld.Create` -> `GameManager.CreateForTests` -> `Awake` (GameManager.cs:153-248)
`ResetStatics()` -> `Object.Instantiate(GameConfig.asset)` -> `wave.randomSeed = 20240131`, `planetSurface.enabled = terrain`, `tweak(config)` -> load PrefabCatalog -> inactive GO "GameManager (Test)" with fields config/catalog/spawnPlayer=withPlayer/runWaves=withWaves/spawnAsteroids/lockCursor=false/unique `settingsPrefix` (PlayerPrefs isolation) -> `SetActive(true)` -> Awake: `Instance`, `Rng = new System.Random(seed)`, Stats, `PlayTime=0`, `Wallet(economy.startingResources)`, PowerNetwork, BuildingService, WireService, `Planet.Create(...)`+Configure (analytic collision sphere; PlanetSurface chunks only when `terrain:true` and a camera drives `Surface.Rebuild/UpdateSurface`), DropZone, optional 5 asteroids, "FX" child (FxRunner, NukeEffects), SettingsMenu, StarField (900 stars, seed 20240131), WaveManager (Running = withWaves), DetectionSystem, ImpactMarkerView, WireView, PylonLinkView, TransmissionSystem, TransmissionLinkView, SpaceshipSystem, DefenseRangeView, optional Player (`PlaceOnSurface(ChooseSpawnDirection)`, DropZone center). [VERIFIED]

### 3.4 Real-loop execution order (DefaultExecutionOrder grep; Update/LateUpdate grep)
GameManager -200 (`AdvancePlayTime(Time.deltaTime)`, settings, cursor) -> Planet -100 (Rotate) -> Asteroid -50 -> SpaceshipSystem -40 -> default 0 (Meteor.Update->Advance, WaveManager.Update->Tick, PlayerController, PlayerCameraRig, PistolWeapon, PlayerInteractor, BuildController, ExtractorMotion, Debris, RelayNode, Radar) -> TransmissionSystem 3 -> DetectionSystem 5 -> Turret/Laser/MissileLauncher/NukeSilo 10 -> Missile 20 -> NukeEffects 25 -> HudView/ImpactMarkerView/PylonLinkView 30 -> PlanetSurface.LateUpdate 100 -> test probes 1000. A manual-step harness must reproduce this order. Each system exposes `Tick(dt)`/`Advance(dt)`/`Step(dt)` (WaveManager.Tick :52, Meteor.Advance :266, Turret.Tick :90, Laser.Tick :91, MissileLauncher.Tick :74, Missile.Step :111, ShieldGenerator.Tick :170, NukeSilo.Tick :58, Spaceship.Step :294, PlayerController.Step :284, HudView.RefreshNow :323). [VERIFIED]

### 3.5 Migration flow
`GameConfigMigrations.Apply` runs steps with `Version > config.schemaVersion` in order, sets `schemaVersion`, returns the count (also counts no-op steps) (:167-179). `MigrateAsset` -> `EditorUtility.SetDirty` when count>0 (:182-192). A fresh `ScriptableObject.CreateInstance<GameConfig>()` has schemaVersion 0 and runs all steps, so every step must leave the code-default config unchanged (test: `JsonUtility.ToJson(fresh) == ToJson(migrated)`, GameConfigMigrationTests.cs:505-513).

### 3.6 Screenshot flow
`unity-run -ShotDir D` -> `$env:METEOR_SHOT_DIR = D` (inherited by Unity) -> each screenshot test reads `Environment.GetEnvironmentVariable("METEOR_SHOT_DIR")`, default `<project>/TestResults/screenshots` -> RenderTexture 1280x720 ARGB32 sRGB, `cam.targetTexture = rt`, two `yield return null`, `ReadPixels`, `EncodeToPNG`, log `[SHOT] name: path (...)` or `[METRIC] name: path (평균 밝기 .., 분홍색 픽셀 .., 흰색 ..)`, assert not black/white/pink. The helper is **copy-pasted per class** (private `Shot`/`OutputDir` in VisualSmokePlayTests.cs:25-34,1445-1483; ArtShowcasePlayTests.cs:31-87; ArtModelLineupPlayTests.cs:29; DefenseEffectsPlayTests.cs:186; FinalPerformancePlayTests.cs:835; HudLayoutPlayTests.cs:322). HUD must be attached with `hud.AttachToCamera(cam)`. Null graphics device -> `Assert.Ignore` (ArtShowcase :126-129).

---

## 4. Invariants & pitfalls

P1. Gate rule (spec + DevNotes.md:137): per step compile error/warning 0 -> full EditMode+PlayMode pass -> commit. Never mark unrun checks complete.
P2. One Unity per project; machine has 16 GB and an unrelated Unity batch may be running (survey). Licensing client orphan can block `Start-Process -Wait` (DevNotes.md:278).
P3. Compile error -> `unity-run.ps1` may hang ~10 min because a `dotnet.exe ... VBCSCompiler` outlives Unity (DevNotes.md:179,210). Run `-Mode compile` first after creating files; for a risky run use `run_in_background` and poll the log for `error CS` / `Exiting batchmode successfully`.
P4. PowerShell 5.1: no `&&`; `.ps1` must be ASCII (no Korean literals); read logs/xml with `-Encoding UTF8`; `python` not `python3`; write script files with the Write tool, not bash heredocs (DevNotes.md:138,180,211).
P5. Git: `core.autocrlf=true` -> any test that regex-matches a project text file must normalise CRLF (`GameConfigMigrationTests.ReadYaml` :27). Commit new `.meta` files (`.gitignore` keeps `Assets/**/*.meta`). Author `SUL`, message `[5차-N단계] ...`.
P6. `Assets/InitTestScene<guid>.unity` (+.meta): created at the start of each PlayMode run (log line `Start importing Assets/InitTestScene…unity`, phase4s5_play.log:364), removal on normal exit is INFERRED (none exists now after normal runs); a killed run leaves it (Phase2Log.md:491 deleted one). Check `git status` after any aborted play run; never commit it.
P7. `-Mode build` rewrites Assets/Scenes/Game.unity (fileIDs) and ~100 `Assets/Art/Combined/*.asset` (mtime changes, byte-identical -> no git diff). At HEAD a build leaves the tree clean except intentionally changed assets (4차-5 commit touched GameConfig.asset only). If the scene changed unintentionally: `git checkout -- Assets/Scenes/Game.unity`. Spec requires checking that a Game.unity diff is intended.
P8. `PrefabFactory.SetRef/SetRefs/SetInt` log `Debug.LogError("직렬화 필드를 찾지 못했습니다: ...")` on a wrong field name and continue (PrefabFactory.cs:155-193); build exit code stays 0 and `unity-report` counts only `error CS`. Grep the build log for `직렬화 필드를 찾지 못했습니다|Exception` and `BuildPrototype OK`. Field names are private `[SerializeField]` names.
P9. MonoBehaviours that go on prefabs must be in a file named like the class (DevNotes.md:184: otherwise `m_Script` becomes `{fileID: 0}`).
P10. `PrefabCatalog` arrays: existing assets keep their serialized length; enlarging the initializer does not resize them. `Populate` writes `catalog.extractorLevelPrefabs[level-1]` (PrefabFactory.cs:22) and `catalog.meteorPrefabs[i]` (:62) -> reassign `new GameObject[n]` first when growing. New public fields are null in the asset until Populate runs, so run build before edit/play.
P11. `ModelCombiner.Bake` names merged meshes `<root.name>__<group>__<material>` (:83): two prefabs with the same root name overwrite each other's meshes; prefab builders must give distinct root names (ArtPrefabs.cs:301-303 explains this for WirePole). Moving nodes must be passed to `Bake` (DevNotes.md:284).
P12. `Building.SetHighlight(null)` calls `SetPropertyBlock(null)` on every renderer (Building.cs:196-198): a per-renderer MaterialPropertyBlock used for persistent emission levels would be wiped by hover/selection.
P13. Tests run in Editor PlayMode, not a player; `TestWorld` returns null assets outside the editor (TestWorld.cs:93-95). `[UnityTest]` body can start a frame after `[SetUp]` (DevNotes.md:149).
P14. Unity's default per-test timeout applies to `[UnityTest]`; long tests carry `[Timeout(ms)]` (grep: 17 tests, 120 s ... 1,800 s; DefenseScenarioPlayTests.cs:70 uses `[UnityTest, Timeout(1800000)]`). A real-loop scenario must set it.
P15. `Time.captureDeltaTime`, `Time.timeScale`, `QualitySettings.vSyncCount`, `Application.targetFrameRate`, `GameInput.Source` are global: tests that touch them restore in TearDown/`[UnityTearDown]` (18 files use captureDeltaTime; many SetUp lines reset `Time.captureDeltaTime = 0f`). `TestWorld.Dispose` restores only vSync/targetFrameRate when `LimitFrameRate` was used and `GameInput`. SettingsMenu sets `Time.timeScale = 0` while open and restores the previous scale (SettingsMenu.cs:44-55).
P16. `WaitForEndOfFrame` never returned in batch PlayMode (DevNotes.md:187). Coroutines resume after Update and before LateUpdate; observers at LateUpdate order 1000 (`MarkerLateProbe`, `AsteroidFrameProbe`) read end-of-frame state.
P17. `GC.GetAllocatedBytesForCurrentThread` returns 0 in Unity Mono; `GC.GetTotalMemory` needs `HudAllocationPlayTests.PrimeHeap/MeasureBytes` (:68,106,124) or `PerfCounters` "GcBytes". Any 0-byte assert needs a known-allocation control.
P18. Randomness: gameplay uses `gm.Rng` (seed 20240131 in tests) or own `System.Random`; cosmetic uses `UnityEngine.Random` (Meteor spin, Debris, Fx) and `VisualVariants`' own static `System.Random(20261026)` (process-wide, reset only at SubsystemRegistration -> its sequence depends on test order, harmless for logic). Rule in code (VisualVariants.cs:8): do not consume `UnityEngine.Random`/`gm.Rng` from new code that differs between compared worlds; AsteroidPlanetUnchangedPlayTests compares same-seed waves bit-for-bit.
P19. `Debug.LogError`/exceptions fail PlayMode tests; Runtime has 0 `LogError` calls (warnings only). New code must follow (`LogAssert.Expect(LogType.Warning, …)` exists once: AsteroidOrbitPlayTests.cs:87).
P20. Tests that read committed assets (ArtPrefabTests, AsteroidAssetTests, GameConfigMigrationTests asset/YAML, DefenseMigrationTests scene, FootprintTests) fail if `-Mode build` was not run after the change.
P21. `Physics.SyncTransforms()` is required after moving colliders by transform (autoSync off, DevNotes.md:189); 240 moving meteor colliders cost 0.062 ms/frame in SyncTransforms (DevNotes.md:169).
P22. Layout tests are rigid: HudLayoutPlayTests indexes panels by position (`rects[3]` = Status; lists at :185,302,385) -> append new panels at the END of `HudLayout.Panels()` or update.

---

## 5. Tests touching this area (file -> what asserted -> how the 5차 change would affect it)

### 5.1 By 5차 step (F4 table). "Fix" = the project's established way (Phase4Log.md:14: pin the old value explicitly in the test and add new-default tests; update expectations + log the reason in Docs/Phase5Log.md; never delete/weaken).

**Step 1 (time scale, impact-time HUD, demolition)**
| File:line | Asserted | Effect |
|---|---|---|
| EditMode/RelayRulesAndTextTests.cs:159-175 ; GameInput.cs:62-63 | `NumberFromKeys`: `[`=13, `]`=14 and chord priorities | spec's `[ ]` time keys collide with build tools 13/14 (only active while menu open, BuildController.cs:84-86). Keep mapping, gate time keys on `!MenuOpen`, else rewrite these 15 asserts |
| PlayMode/TestWorld.cs:10-37 | FakeInput implements every `IInputSource` member | compile break when X-hold / repair / weapon-slot / time-scale inputs are added to the interface |
| EditMode/HudLayoutTests.cs:60,88,116,244 ; HudLayout.cs:73 | TopRight wave panel 430x92; Status panel starts at 24+92+8 | changing wave panel size or adding the invasion-alert line (step 7) shifts every dependent rect |
| PlayMode/HudLayoutPlayTests.cs:185,211,302,385,407 | exact panel-name list/order | new HUD panels (player HP, HQ HP, time scale, alert) -> append at end or update |
| PlayMode/MeteorPlayTests.cs:473-480 | `TimeToNextWave == 10` with explicit firstWaveDelay/waveInterval | unaffected if `WaveManager.TimeToNextWave` stays (new HUD value derives from it) |
| PlayMode/SettingsMenuPlayTests.cs:34,44,75 ; DefenseRangeVisibilityPlayTests.cs:34,47,59 | pause sets `Time.timeScale 0`, close restores previous | time scale state must live in `Time.timeScale` (or be re-applied) or the menu restore breaks |
| PlayMode/WireToolPlayTests.cs:496-527 ; WireServicePlayTests.cs:336,371 ; BuildPlayTests/PylonPowerPlayTests/TransmissionPairingPlayTests (4/4/6 refund refs) | pole `Break()` and `Dismantle()` refund wires only, "기둥 자체는 환불 없음" | spec flips pole-body refund for DEMOLITION only. Implement demolition as a new service call (full refund) and keep `Building.Dismantle()` (also used by upgrade `Replace`, BuildingService.cs:246-247) unchanged, or update :522,:371 + Metric text |
| PlayMode/MachineMotionPlayTests.cs:205 | waits on scaled `Time.time` 0.5 s | not load-sensitive but timeScale-sensitive (leak = hang/short wait) |

**Step 2 (extractor 3 types, outputs, upgrade, capacity 3)**
| File:line | Asserted | Effect |
|---|---|---|
| PlayMode/PowerCachePlayTests.cs:96,101,110 ; PylonPowerPlayTests.cs:311,349 ; AsteroidFacilitiesPlayTests.cs:323 ; VisualSmokePlayTests.cs:1005 (PylonPowerPlayTests.cs:171 asserts consumption 22 = turret 12 + radar 10 and is unaffected) | literal production 22/38/90, 10+22=32, Lv5 90x0.5=45, Lv3 38x0.5=19 | old default outputs 10/22/38/60/90 change. ~50 asserts carry literal power numbers (grep). Fix: helper that pins `energy.outputByLevel={10,22,38,60,90}` in the tweak for legacy tests |
| PlayMode/EnergyPlayTests.cs:32-52,62-85,149,223 ; EditMode/EnergyMathTests.cs | read `energy.outputByLevel[i]`, `GetBaseOutput(n)`, `maxLevel` | survive if `outputByLevel` (5 entries, model-level indexed) and `maxLevel` keep meaning |
| EditMode/FootprintTests.cs:18-26,48-69,94-105,161-192 ; PlayMode/FootprintPlayTests.cs:29,59,108 ; GameConfigMigrationTests.cs:567,725 | 5 extractor radii `{5.0,6.9,8.8,11.2,15.0}`, growth with level, YAML `extractorByLevel` 5 entries | untouched if types map onto model levels 1/3/5 (spec: 1단=Lv1, 2단=Lv3, 3단=Lv5 model); else rewrite |
| EditMode/ArtPrefabTests.cs:28-46,163-210,219-225,538-578 ; PlayMode/ModelPrefabChecks.cs:79-100,144-158 | 18 building prefabs (`:222`), 14 power sockets, `AssertModelBuilding`: every building prefab's `Shape` differs from all others | new prefabs of the SAME model (Lv1/Lv3/Lv5) collide with the Shape-uniqueness check; reusing the existing `Extractor_L1/L3/L5` prefabs avoids new assets and keeps these green |
| PlayMode/BuildPlayTests (U upgrade), FootprintPlayTests (UpgradeBlocker), EnergyPlayTests:149, HudTargetCachePlayTests, PowerCachePlayTests, TurretTargetingPlayTests (36 hits in 10 files for `TryUpgrade|UpgradePressed|NextUpgradeCost|UpgradeCost`) ; FootprintTests.cs:151-158 (`HudView.ExtractorUpgradeLine`) | upgrade replaces the prefab with level+1, cost `40*1.8^lvl`, "공간 부족" line | same-model levels (spec) need an in-place upgrade -> these flows change |
| PlayMode/WireToolPlayTests (5 SpawnExtractor), PylonPowerPlayTests (12), HudStatusPlayTests (4), TransmissionPairingPlayTests (2) ; GameConfig `wire.buildingCapacity = 1` | extractors as 1-connection endpoints | extractor capacity 3 changes "full" expectations where an extractor is the full endpoint |
| `SpawnExtractor(` | 120 uses / 34 files (default level 1) | semantic of default level 1 must stay meaningful or add a legacy helper |

**Step 3 (wood/ore wallet, costs, wave interval)**
| File:line | Asserted | Effect |
|---|---|---|
| Wallet users: 37 test files (WireToolPlayTests 59, WireServicePlayTests 39, PylonPowerPlayTests 18, NukeWeaponPlayTests 18, AsteroidBuildRulesPlayTests 17, ShipyardPlayTests 16, SpaceshipPlayTests 13, ...) ; 224 `Wallet.Amount`, 89 `Wallet.Add(`, 21 `TrySpend`, 47 `CostOf(`, 148 `build.*Cost`, 33 `buildCost|warheadCost` | single int balance, int costs, refund amounts | the largest churn of the task. Provide ONE test helper (e.g. `world.Fund(wood, ore)` / `world.Gm.Wallet` adapter) before touching tests, then mechanical rewrite |
| PlayMode/DefenseBuildPlayTests.cs:145-185 (literal cost array `{60,80,120,100,150,90,70,100,200,200,20,40,70}` :162-163; per-kind prefab/collider loop :168-178; cost ratio vs turret :183-) | costs | redistributed costs break literals; `ComponentOf(kind)` helper needs HQ |
| PlayMode/BuildPlayTests.cs:106-134 ; EditMode/Phase4BalanceTests.cs:12-36 ; DefenseScenarioPlayTests.cs:95,203-229 ; AsteroidSystemsPlayTests.cs:140-153 | `startingResources` 400 (migration 18 from v17 applies ALL later steps), placement deducts `extractorCost`, 529 cost / 129 grant | a later step that changes startingResources changes Phase4BalanceTests' expected 400; DefenseScenario's 529 grant assumes int costs |
| PlayMode/MeteorPlayTests.cs:271,352-364 ; AsteroidWalkPlayTests.cs:495-534 ; ShipyardPlayTests.cs:67-122 ; GameSceneDecor.cs:89,94 ; Runtime Debris.cs:113 `Collect(Wallet)` | debris amount (`debrisAmount`) -> `Stats.ResourcesCollected` 25, wallet +25 | debris = ore only |
| HudStatusTextTests.cs:282-283 ; HudAllocationPlayTests.cs:401 ; HudStatusPlayTests.cs:701,763 ; WireToolPlayTests.cs:436 ; ShipyardPlayTests.cs:96 ; HudView.cs:383 ("자원  <b>N</b>") | strings "자원 부족 (필요 N)", "자원이 부족합니다", HUD resource text | new wood/ore wording |
| PlayMode/DefenseScenarioPlayTests.cs:91-95,128-165,389 (real Game.unity asset; default `waveInterval 40`, 25 meteors in <= 650 s) | first 5 waves at 40 s | waveInterval 300 -> 5 waves need 1225 s. Pin `waveInterval=40` on the loaded asset (restore in UnityTearDown: it mutates the shared in-memory asset) |
| MeteorPlayTests.cs:473-474 ; DropZonePlayTests.cs:643-644 ; AsteroidPlanetUnchangedPlayTests.cs:549-550 | set firstWaveDelay/waveInterval explicitly | safe |

**Step 4 (resource fields / gathering / streaming)**
| File | Asserted | Effect |
|---|---|---|
| (new) | none exists for gathering/streaming | pure plan class + EditMode tests (pattern ChunkStreamerTests.cs:17-60 `Sim`), PlayMode integration; GPU instancing has no precedent |
| PlayMode/BuildPlayTests.cs, FootprintPlayTests.cs, AsteroidBuildRulesPlayTests.cs | placement uses `HasClearance` over `Building.All` only (BuildingService.cs:138-175) | auto-clearing trees/ores on placement hooks `Place`; `TestWorld.SpawnBuilding` bypasses it |

**Step 5 (HQ, health, repair, player HP, respawn)**
| File:line | Asserted | Effect |
|---|---|---|
| EditMode/BuildToolEnumTests.cs:23-28 ; RelayRulesAndTextTests.cs:121-122 ; PylonLinkMathTests.cs:397 | `BuildTool` 16, `BuildingKind` 14, `NukeSilo`=13 | HQ = new `BuildingKind` (append -> 14). Update counts (+reason) |
| Loops over every kind: AsteroidBuildRulesPlayTests.cs:52,68,86,128,143 ; FootprintPlayTests.cs:29,59,108 ; DefenseBuildPlayTests.cs:168 ; HudTargetCachePlayTests.cs:84 ; TransmissionBuildPlayTests.cs:176 ; AsteroidFacilitiesPlayTests.cs:131 ; RelayRulesAndTextTests.cs:21-23,140 | each kind has a catalog prefab with one box/capsule collider, can be placed on an asteroid, costs deducted, `Building.All.Count == enum length` | HQ is not player-buildable/ has no cost: add a "buildable kinds" predicate and use it in these loops |
| PlayMode/DefenseScenarioPlayTests.cs:92 (`Building.All.Count == 0` at start) ; 172-240 `ConstructBase` placements within 30 m of spawn ; GameSceneDecor.Decorate (row 16 m ahead) ; 11 `withPlayer:true` tests | no buildings at spawn | an HQ spawned in `Awake`/`SpawnPlayer` breaks all of them (TooClose, power 40->60, counts). Spawn HQ behind a serialized flag, default false in CreateForTests |
| PlayMode/ImpactResolver/meteor tests (MeteorPlayTests MeteorImpactPlayTests) | meteor impact destroys buildings in `damageRadius` | spec keeps this rule: keep `Break()` semantics (health only for enemy damage) |
| EditMode/HudLayoutTests.cs:72-76,265-289,323-346 ; HudLayout.cs:91-106 | `BuildMenuToolCount 15`, row 32 px, frame 154, heights 602/634, `neededHeight 930` | each new build tool: +32 px; max 19 tools at 1080-high canvas (menu centered, top-left panel bottom 148). Update literals when the count changes |
| HudAllocationPlayTests (7), HudTargetCachePlayTests (6) | steady-state HUD allocates 0 bytes; target panel text cached | new HP lines must cache strings |
| GameInput R = Restart only in GameOver (GameManager.cs:337-341) | none | R repair in play does not collide |

**Step 6/7 (movement, enemies, invasion, targeting)**
| File:line | Asserted | Effect |
|---|---|---|
| TurretTargetingPlayTests.cs (61 refs), EditMode/TargetSelectorTests.cs (58), DefenseBuildPlayTests (5), DetectionTargetingPlayTests (5), VisualSmokePlayTests (3), HudTargetCachePlayTests (1) ; GameConfig `TurretTargetMode {Nearest=0, EarliestImpact=1}` (GameConfig.cs:13-19, "append new values") | T toggles between two modes; `TargetSelector.Describe` text (TargetSelector.cs:100) | 3 priorities: append enum values 2,3; T cycling order changes -> update; Laser/MissileLauncher currently fixed Nearest (no TargetMode field) |
| GameConfigMigrationTests.cs:709,711-713 (turret/missileLauncher/laser YAML key order) | `defaultTargetMode: 0\n` is the last turret key, missile/laser key lists | adding fields to those groups must append and extend the regex |
| Static registry resets, DefaultExecutionOrder tests | `Meteor.Active` etc. | enemy registry must follow ResetStatics convention |
| Hostile systems in Game scene tests (11 of 12 scene loaders set `gm.Waves.Running=false`; DefenseScenario runs the real waves) | none for hostiles | natives spawning from t=0 would attack test scenes: add `Running=false` equivalents; DefenseScenario's own "5 waves" report must tolerate or disable natives |

**Step 8 (scenario, perf, screenshots)**
| File | Asserted | Effect |
|---|---|---|
| FinalPerformancePlayTests (11 tests, 176 s), Phase3PerformancePlayTests (26 s), PlanetPerformancePlayTests, MeteorLoadPlayTests | METRIC logs, only a few hard thresholds | do not edit; add a separate `Phase5PerformancePlayTests` reusing `PerfCluster.Rows50`, `PerfCounters`, `FrameStats`, `GameSceneDecor` |
| VisualSmokePlayTests.cs / ArtShowcasePlayTests.cs | screenshots, pink-pixel guard (`c.r>200 && c.b>200 && c.g<90`) | copy pattern into a new showcase class + shared shot helper |

**Config groups/migrations (every step with numbers)**
| File:line | Asserted | Effect |
|---|---|---|
| EditMode/EffectPreferencesTests.cs:40 | `Assert.AreEqual(1, GameConfigMigrations.Apply(c))` from v21 | **fails as soon as step 23 exists** -> `LatestVersion - 21` |
| GameConfigMigrationTests.cs:21,119-120,211-475 | counts via `Latest - N`, `Steps.Count` | auto-adapts; add a v22 block per new step |
| :505-629 | fresh == migrated; ~110 literal default asserts (costs :538-555, footprint :566-575, spaceship :585-623) | update literals for every changed default |
| :644-766 | asset schemaVersion == Latest; group JSON equals code defaults; YAML regexes (turret :709, missileLauncher :711, laser :712, shield :713, detection :715, radar :716, pylon :718, asteroid :720, transmission :722, hud :724, build :725, wire :727, motion :729, avatar :731, spaceship :734-745) | pinned key order; extend per step; asset rebuilt first |
| EditMode/NukeConfigTests.cs, NukeEffectsMathTests.cs:62-65, Phase4BalanceTests.cs, DefenseMigrationTests.cs:18-41 | per-version blocks; all later steps are applied on top | any 5차 step touching `startingResources`, ranges, `nuke*`, `missileSpeed` changes their expected end state |
| DefenseMigrationTests.cs:9-14 ; GameConfigMigrationTests.cs:768-777 | Game.unity YAML contains `spawnAsteroids: 1`; camera clip planes | pattern for new scene flags: set via SerializedObject in `BuildScene` (PrototypeBuilder.cs:208-212) and add a YAML test |

### 5.2 Order dependence
No `[Order]`; alphabetical execution. Cross-test globals listed in P15/P18. Statics reset by `TestWorld.ResetStatics` only for 4 lists; others self-clean in `OnDisable` when their GameObjects are destroyed with the planet. Game-scene tests must unload the scene in `[UnityTearDown]` (`GameSceneDecor.UnloadGameScene`; all 12 loaders call it) or `CelestialBody.All`, `Camera.main`, `GameManager.Instance` stay polluted (DevNotes.md:172). Scene tests that mutate `gm.Config` mutate the shared in-memory asset (restore it). One static cache: AsteroidPlanetUnchangedPlayTests.cs:311-312 (deterministic).

### 5.3 Flaky / load-sensitive tests
No archived failure disappeared without a code/test change in the 226 result files scanned (failures are either deliberate mutation runs `*mut*` or genuine regressions fixed next run). Real load sensitivity exists where wall-clock thresholds exist:
- Absolute ms thresholds (all `Assert.Less(ms…)`): EditMode AsteroidCollisionMathTests.cs:223 (<2 ms), ChunkLodTests.cs:265 (<5 ms), PylonLinkMathTests.cs:359 (<5 ms); PlayMode AsteroidMeteorPlayTests.cs:551 (<3 ms), AsteroidOrbitPlayTests.cs:312 (<1 ms), MeteorPlayTests.cs:764 (<2 ms) and :818 (<3 ms), PlanetPerformancePlayTests.cs:360 (mean <50 ms), PylonPowerPlayTests.cs:730 (<5 ms), RadarDetectionPlayTests.cs:425 (<5 ms), ShieldGeneratorPlayTests.cs:624 (<1.5 ms), TransmissionOrbitPlayTests.cs:283 (<1 ms), TurretTargetingPlayTests.cs:218-219 (<5 ms).
- `FinalPerformancePlayTests.SystemCpuCosts_FiveAsteroids_FortyBuildings_SixtyMeteors` asserts 60 meteors still alive after manual stepping (FinalPerformancePlayTests.cs:1220); failed twice during development (a2c: 35 alive, codex4: 54 alive) and passed on quiet machine.
- Frame-time tests log METRICs and only warn above 33.3 ms by design (DevNotes.md:264).
- Run-to-run frame time varies 40%+ (DevNotes.md:231); play wall time varied 312-688 s across 17 full runs (e.g. codex5 688 s vs codex5fix 454 s).

### 5.4 -NoGraphics behaviour
Fail under Null device (`Assert.AreNotEqual(Null, graphicsDeviceType)`): MeteorPlayTests.cs:780 (`MeteorLoadPlayTests.HundredsOfFlyingMeteors_RealFrameTime_IsMeasured`), PlanetPerformancePlayTests.cs:160,279. Skip via `Assert.Ignore`: ArtShowcase :126-129, ArtCombinedMesh :80-83, DefenseEffects :114, DefenseRangeVisibility :45-46 (+ :131 non-editor), FinalPerformance (:167,374,1049,1323), Phase3Performance :114. ArtModelLineupPlayTests has no graphics guard (0 hits) and DefenseScenarioPlayTests branches on `canRender` (:114) instead of ignoring. Play gate = graphics ON (no `-nographics`): 682 passed, 0 skipped.

---

## 6. Numbered answers to the questions

### F1. TestWorld and helpers
F1.1 Signature: `TestWorld.Create(Action<GameConfig> tweak = null, bool withWaves = false, bool terrain = false, bool withPlayer = false, bool asteroids = false)` (TestWorld.cs:74). Call shapes in tests (215 calls): `Create()` x85, `Create(tweak)` x~60, `Create(asteroids: true)` x27, `Create(withPlayer: true)` x6, a few `(tweak, withPlayer:, asteroids:)`, `terrain:` x3. All named/optional -> appending parameters at the end is safe. [VERIFIED by grep]
F1.2 Constructs: copy of `Assets/Settings/GameConfig.asset` (`Object.Instantiate`, never saved), the real PrefabCatalog asset, `GameManager` (+Wallet(startingResources), PowerNetwork, BuildingService, WireService, Planet 6000 m with analytic Collision sphere, DropZone, FxRunner/NukeEffects, SettingsMenu with unique PlayerPrefs prefix, StarField, WaveManager (Running=withWaves), DetectionSystem, ImpactMarkerView, WireView, PylonLinkView, TransmissionSystem/LinkView, SpaceshipSystem, DefenseRangeView). Chunk streamer: not unless `terrain:true` (then add `world.CreateCamera()` and call `planet.Surface.Rebuild(cameraPos)`); 5 asteroids only with `asteroids:true`; player only with `withPlayer:true` (via GameManager.SpawnPlayer, which also sets the DropZone center) or `SpawnPlayer(dir)` (separate object, not `gm.Player`); no HUD, no camera, no cursor lock (`lockCursor=false`).
F1.3 `StepFrame(dt)` = `Gm.AdvancePlayTime(dt)` -> `Planet.Rotate(Planet.RotationSpeedDeg*dt)` if non-zero -> every asteroid `UpdateOrbit()` (execution order -200, -100, -50). It does NOT tick ships, meteors, waves, buildings or players: tests call `meteor.Advance(dt)`, `turret.Tick(dt)`, `waves.Tick(dt)`, `player.Step(...)` themselves. `StepSky` = clock+asteroids only; `SetSky(t)` jumps. Game over freezes PlayTime.
F1.4 Determinism: wave seed forced to 20240131 -> `gm.Rng`; StarField seed 20240131; `VisualVariants` static rng 20261026 (per process); Meteor/Debris/Fx spin/jitter use unseeded `UnityEngine.Random`. Planet spin 0.8 deg/s is NOT zero in TestWorld (tests that need fixed world positions set `RotationSpeedDeg = 0` or use `world.StepFrame`).
F1.5 Teardown `Dispose()` (:319-357): `GameInput.ResetToDevice`, restore vSync/targetFrameRate if `LimitFrameRate` was called, `DestroyImmediate` all meteors/debris/missiles/extras, flying ship, `gm.Player`, GM GameObject, planet GameObject, config copy, clear the 3 static lists. Everything else must be a child of GM/planet or `world.Track(go)`.
F1.6 Helpers: see 1.4. Key behaviours: `SpawnBuilding` bypasses cost/footprint/range; `GameSceneDecor.Decorate` needs a loaded Game scene with player; `PerfCluster` = 40/50 mixed buildings powered by 3 pylons + 2 transmitter/receiver pairs; `PerfMeteors` keeps 60/100 meteors alive and re-seeds each round; `DropZoneTestUtil.FrameFall(planet, frameDt)` is the established way to run falling meteors with arbitrary frame lengths including hitch frames; `RelayTruth`/`AsteroidCourse`/`LocalImpactFromSpawn` are "independent truth" oracles (project style: compute the expected value with different code).
 - `ChunkTestUtil` (Tests/Common, EditMode+PlayMode): `R = 6000.0`, `DefaultLod(cull)`, `CameraAt(dir, altitude)`, double-precision `RayTriangle/RayCell` against chunk meshes, `AbsolutePosition(origin, relative)`, `RandomVisibleDirection(rng, cameraLocal)`, `CountCovering(leaves, dir, maxDepth, out id)`, `DepthHistogram`, `InterestingDirections` (6 fixed probe directions); `V3d` double vector (`+ - * Length Dot Cross Normalized From ToFloat`). Template for a pure resource-chunk plan test.
 - `TestBody : CelestialBody` (PlayMode): `StartOrbit(center, radius, orbitDegPerSecond, spinDegPerSecond)`, `Step(dt)` (matrix delta -> `NotifyMoved`), `StepViaMoveTo(dt)` (same path as `Planet.Rotate`), `Advance(dt, viaMoveTo)`; defaults radius 80, gravity 10. Use it for "second body" tests (e.g. an asteroid outpost) without the 5 real asteroids.
 - `OrbitTestUtil` (period/plane measurement from position samples, `FloatUlp`, `ToAsteroidLocal`, `UlpSum`), `AsteroidCourse.Scan/PassingSpawn/ContactSpawn` (2 ms time-sampled truth), `AsteroidFrameProbe` (LateUpdate 1000, records PlayTime/positions per frame) -> relevant if invasion ships orbit/land on asteroids.
 - `PerfViewRig` (free camera at LateUpdate order 5, `Kind.SurfaceLooksAtAsteroid | OrbitBeside`, analytic asteroid position so views work with asteroid objects disabled); `MarkerLateProbe` (per-frame HUD marker vs final camera projection error); `Phase3GcControl` (64 KB per Update when `Allocate`, proves the GC probe sees allocations).
F1.7 Screenshots: section 3.6. Names used: `Shot(Camera,string)`, `OutputDir`, `FrameAndShot`, env `METEOR_SHOT_DIR`; extra metric `[METRIC] <name>: <path> (평균 밝기 .., 분홍색 픽셀 .., 흰색으로 날아간 픽셀 ..)`. Directories used in practice: `-ShotDir TestResults\shots_<tag>`; some tests write fixed dirs `TestResults/phase3|phase4/...`.
F1.8 `Metric.Log(msg)` = `Debug.Log("[METRIC] " + msg)` (Metric.cs:8-11) -> in the Unity log the message is a line starting `[METRIC]` followed by stack-trace lines. `unity-report.ps1 -Metrics` = `Select-String -Pattern "^\[METRIC\]"` on `<tag>_edit.log` and `<tag>_play.log`, trimmed, `Select-Object -Unique` (:52-60). Messages must be single-line. Volume: 252 (edit) + 820 (play) lines.

### F2. Run scripts and durations
F2.1 Modes/args: section 1.1. Example commands in DevNotes.md:127-133.
F2.2 Observed wall times (Date header vs mtime, 14 build / 4 compile / 21 edit / 17 full-play logs): compile 30-55 s (avg 44; script compilation 8-10 s of that, incl. Licensing handshake ~6 s); build 38-78 s typical (110-171 s when FBX reimports/other load); edit 25-71 s (typical 31-44; tests 8.8 s); full play 312-688 s (typical 400-450; xml duration 386.6 s); filtered play 10-76 s (probe of 4-9 tests: 20-30 s wall for 1-3 s of tests).
F2.3 Slowest PlayMode tests (phase4s5): 73.4 DefenseScenarioPlayTests.DefaultGame_FirstFiveWaves_ThreePoweredTurrets_ReportActualInterceptions; 31.4 FinalPerformance.ViewA_PlanetSurface_PlayerLookingAtTheHorizon; 30.9 FinalPerformance.GcAllocationSources_LoadWorld_ByDisablingOneSystemAtATime; 27.9 FinalPerformance.ViewA_FiftyBuildingsAndHundredMeteors_ComparedWithThePStageLoad; 25.8 Phase3Performance.SameExecution_Base_Load50And100_AndPilotedFlight_LegacyVersusCached; 17.4 FinalPerformance.ViewC_StandingOnTheLowOrbitAsteroidL1; 17.4 ViewD_LowOrbit8500m; 17.2 ViewE_HighOrbit12000m; 15.8 ViewB_PlanetSurface_LookingUpAtALowOrbitAsteroid; 13.5 ViewR_Reference_Altitude6000; 9.5 VisualSmoke.Capture_Asteroids_Screenshots; 6.8 VisualSmoke.Capture_Spaceship_Screenshots; 6.4 ShieldGeneratorPlayTests.RealUpdateLoop_AWaveMeteorOnTheSpinningPlanet; 6.0 PlanetPerformance.FrameTimes_AtEyeLevel_AndAtAltitude6000; 5.1 AsteroidPlanetUnchanged.MeteorsThatMissEveryAsteroid. Per class: FinalPerformance 176.3 s (11), DefenseScenario 73.4 (1), VisualSmoke 32.6 (8), Phase3Perf 25.8 (1), PlanetPerf 9.7 (2). Sum of test durations 386.3 s of 386.6 s. EditMode slowest 1.9 s.
F2.4 Subsets: `-Filter` -> `-testFilter` (applies to the chosen platform). Used forms: prefix `ProjectMeteor.Tests.Nuke`, `ProjectMeteor.Tests.SettingsMenu` (matches `SettingsMenuPlayTests`), regex alternation `Phase3PerformancePlayTests|PowerCachePlayTests`, semicolon list `ProjectMeteor.Tests.A;ProjectMeteor.Tests.B`, full method `ProjectMeteor.Tests.VisualSmokePlayTests.Capture_Spaceship_Screenshots` (phase4s*/p2*/codex5focus logs). Semantics (substring/regex on full name) INFERRED from these runs.
F2.5 Diagnosis: `unity-report.ps1 -Tag t -Errors` (totals, FAIL lines with 5 message lines, per-class counts, CS counts); for full message/stack use the xml:
`[xml]$x=Get-Content TestResults\t_play_results.xml -Encoding UTF8; $x.SelectNodes("//test-case[@result='Failed']") | % { $_.fullname; $_.failure.message.'#cdata-section'; $_.failure.'stack-trace'.'#cdata-section' }`
Slowest tests: `$x.SelectNodes("//test-case") | Sort-Object { [double]$_.duration } -Descending | Select -First 15`. Build log checks: `Select-String TestResults\t_build.log -Pattern 'BuildPrototype OK|스키마|직렬화 필드를 찾지|Exception'`.
F2.6 Graphics: build/edit/compile gates run with `-NoGraphics` (Null device); play gate runs WITHOUT it (Direct3D11) because screenshot/perf tests need a GPU and three tests fail on Null (5.4). `unity-report` shows 0 skipped in the graphics run.
F2.7 InitTestScene: Unity Test Framework creates `Assets/InitTestScene<guid>.unity` when a PlayMode run starts (imported at phase4s5_play.log:364) and deletes it on normal exit [INFERRED: none present after normal runs]; an interrupted run leaves it. Currently none exists (checked). EditMode runs do not create it (phase4s5_edit.log has no hit).
F2.8 Build mode effects: section 3.2. Files it writes: ProjectSettings (PlayerSettings, quality/graphics pipeline assignment), Assets/Settings/{Meteor_URP,Meteor_Renderer,Meteor_BloomVolume,GameConfig,PrefabCatalog}.asset, Assets/Materials/*.mat (52), Assets/Textures/*.png (generated once), Assets/Meshes, Assets/Art/Materials (21), Assets/Art/Combined (99 meshes), Assets/Prefabs/*.prefab (29), Assets/Audio (only if missing), Assets/Scenes/Game.unity. Idempotent: same-path assets keep GUID (`LitAt`, `CopySerialized`, `SaveAsPrefabAsset`).

### F3. Editor pipeline
F3.1 Game.unity composition (PrototypeBuilder.BuildScene :140-226; scene file 754 lines): Main Camera (SolidColor (0.004,0.007,0.016), near 0.1, far 60000, fov = player.firstPersonFov, HDR, AudioListener, `renderPostProcessing`), Sun (directional, intensity 2.4, soft shadows, rotation (55,-35,0)), Fill Light, Global Volume (bloom profile), Planet (Surface + Collision), GameManager (serialized: config, catalog, planet, mainCamera, spawnPlayer 1, runWaves 1, spawnAsteroids 1 (set explicitly :210-212), lockCursor 1), HUD (HudView). Everything else (Wallet, services, waves, detection, views, ships, asteroids, FX, StarField, settings) is created at runtime in `GameManager.Awake`. Adding a runtime system = `gameObject.AddComponent` in Awake (no scene change); adding a serialized flag = add `[SerializeField]` + set in `BuildScene` through `SerializedObject` + YAML test (pattern DefenseMigrationTests.cs:9-14).
F3.2 Materials: all through `MaterialFactory.LitAt`: shader `Universal Render Pipeline/Lit`, `_Metallic 0`, `_SpecularHighlights 0`, `_EnvironmentReflections 0` (+ OFF keywords), `_BaseColor` gamma value, `_EmissionColor` HDR with `_EMISSION` keyword only when max channel > 0, `RealtimeEmissive` GI flag (MaterialFactory.cs:221-260). `Glow(hue, peak)` scales so the max channel = peak. No tone mapping, bloom threshold 0.9 -> rule: emission peak <= 1.8 (enforced for art/known prefabs by ArtModelImportTests.cs:178,207,660, ArtPrefabTests.cs:875,1008, DefenseBuildPlayTests.cs:259, ModelPrefabChecks.cs:59,89,120); project palette uses 1.35-1.5 for coloured glow (blooms toward white above), 1.6-1.8 only for thin lines/meteors, orange green-channel <= 0.55, thin lines <= 0.15 m wide and one channel > 1 (DevNotes.md:181-182,228). Unlit: only particle additive (`ParticleAdditiveAt`), `DefenseRange` overlay shader and `NukeCloud` shader. Transparent = `Transparent(Lit(...))` premultiplied (emission is NOT reduced by alpha -> keep 0.08-0.3).
F3.3 Recipes
(i) Primitive-composite prefab with colour + emission
 1. `MeteorMaterials` (MaterialFactory.cs:9-36): add `public Material TreeTrunk, TreeCanopy, OreRock, OreGlow ...`.
 2. `MaterialFactory.CreateAll` (:78-187): `m.OreGlow = Lit("OreGlow", new Color(0.05f,0.07f,0.08f), Glow(new Color(0.1f,0.8f,1f), 1.35f), 0.15f);` (base colours are sRGB-gamma inspector values; use smoothness <= 0.3). Add a `bool instancing` parameter (or set `m.enableInstancing = true`) ONLY for materials used by instanced rendering (today none; flipping it for all would dirty ~50 .mat files).
 3. Builder in `PrefabFactory` (or a new Editor file) modelled on `BuildAsteroid`/old BuildExtractor: `var root = new GameObject("X"); root.AddComponent<XComponent>(); Prims.Create("Trunk", Prims.Cylinder, m.TreeTrunk, root.transform, localPos, localScale)` (cylinder: scale x,z = diameter, y = height/2), `Prims.Create(.., Prims.Sphere/Cube ..)`; `Prims.Create` adds NO collider -> `root.AddComponent<CapsuleCollider|BoxCollider>()`; anchors via `NewChild`; references via `SetRef/SetRefs/SetInt` (add `SetFloat/SetBool` helpers: none exist); return root.
 4. Optional: `ModelCombiner.Bake(root, new Transform[0])` to merge parts per material (needs readable meshes; built-in primitives are readable [INFERRED]; originals get disabled, ghosts and renderer-count tests only count enabled ones). Give the root a unique name.
 5. `catalog.xPrefab = Save(BuildX(m), "X");` in `Populate` before `EditorUtility.SetDirty(catalog)` (:77). Run build; commit `Assets/Prefabs/X.prefab(.meta)`, `.mat(.meta)`.
(ii) PrefabCatalog slot: add `[Tooltip] public GameObject xPrefab;` (PrefabCatalog.cs; public field = serialized). Building kinds also need a `case` in `GetBuildingPrefab` (:91-108). Arrays: reassign a new array in Populate. Add the slot to ArtPrefabTests' `EveryGamePrefab_HasRenderers…` list (:541-548) and write a structure test like AsteroidAssetTests.cs:115-157 (loads `Assets/Prefabs/X.prefab`, compares `catalog.xPrefab`). Do NOT put primitive prefabs into `ArtPrefabTests.Replaced()` (its test :77-103 forbids primitives) nor into `ModelPrefabChecks.AllBuildingPrefabs` (forces `AssertNoPrimitiveShapes`); write `AssertPrimitiveBuilding` instead.
(iii) GameConfig group + migration: (1) `[Serializable] public class XConfig { ... defaults ... }` (suffix `Config`, never `Settings`) + field on `GameConfig` (append after the last field, GameConfig.cs:60) or append at the END of an existing group; (2) append `new Step(23, "5차 N단계: ...", c => { ... })` at the end of `Steps` (GameConfigMigrations.cs:162); body = `if (c.x == null) c.x = new XConfig();` as a re-save marker (steps 19-22), or `if (c.group.field == oldDefault) c.group.field = newDefault;` for a changed default (steps 14,17,18; floats via `Mathf.Approximately`/exact compare), or whole-group assign only when the group is new (15,16); (3) keep code default == step value; (4) tests: new per-step test (pattern NukeConfigTests.cs:35-57: default config, `schemaVersion = N-1`, set custom values, `Apply`, assert custom kept + new defaults, second `Apply == 0`, JSON identical; use `Latest - N` counts), fix `EffectPreferencesTests.cs:40`, extend GameConfigMigrationTests default asserts + YAML regex, v22 block; (5) run build (asset re-saved, schemaVersion bump) and commit `GameConfig.asset`. For restructured fields (cost int -> wood/ore, `outputByLevel` -> tables) the old serialized value is lost on re-save (comment of step 15); to preserve user edits read the legacy field inside the step while it still exists in code, then remove it in a later step.
(iv) New `BuildingKind` (cross-reference Area B): edit `Building.cs:11` (append), `BuildController.cs:6` (`BuildTool` append), `BuildController.TryKindOf` :140-154, key mapping `GameInput.cs:53-66` (+ `IInputSource.NumberPressed` doc), `HudView.cs:1136-1150` (menu lines) and :1167-1181 (cost per tool index), `HudLayout.BuildMenuToolCount` :91, `BuildingService.CostOf` :41-61, `PrefabCatalog.GetBuildingPrefab` :91-108, `FootprintConfig.RadiusOf` GameConfig.cs:583-602 + field, `BuildConfig` cost field, `DefenseRangeView.cs:28-31` if it shoots, `PowerNetwork` kind rules, a `Building` subclass in its own file (`Kind`, `DisplayName`, `Production/Consumption`, `WireCapacity`), builder + `Populate`, `TestWorld.Spawn*`, tests listed in 5.1 (enum counts, kind loops, menu height).
(v) Non-building prefab with MonoBehaviour (enemy, tree, nest): `new GameObject(name)` + `AddComponent<X>()` (file X.cs) + visuals via `Prims.Create` + collider + `SetRef` for private `[SerializeField]` fields; catalog slot; runtime `Instantiate(gm.Catalog.xPrefab, pos, rot, parent)` then `Init(...)` (Meteor pattern WaveManager.cs:143-157); registry list with `OnEnable/OnDisable` + `[RuntimeInitializeOnLoadMethod(SubsystemRegistration)] ResetStatics` (Building.cs:17,116-123); parent under planet/asteroid (moves with spin) or GM; add to `TestWorld.ResetStatics/Dispose`. Instanced trees/ores: prefab is only a template (mesh + material read by the streamer), no per-instance MonoBehaviour.
F3.4 Traps: P8-P12. Also `Prims.Sphere/Cube/Cylinder` are shared built-in meshes (do not modify); `MaterialFactory.CreateAll` still creates the primitive-era materials (ExtractorBase, ExtractorLv1-5 hues, TurretBase, LauncherGlow ...) that no prefab uses any more - a reusable palette (LevelHues Lv1 green .. Lv5 gold, MaterialFactory.cs:51-58; per-level emission peak 1.35 at :61).

### F4. Test-suite maintenance
See 5.1 (table), 5.2, 5.3, 5.4. Counts to plan with: kind-enumerating tests 9 files (7 loops + 3 length asserts, section TL;DR 13); Game-scene tests 12 (ArtCombinedMesh, ArtModelLineup, ArtShowcase, DefenseEffects, DefenseRangeVisibility, DefenseScenario, FinalPerformance, NukeEffectsVisual, NukeModelVisual, Phase3Performance, PlanetPerformance, VisualSmoke); `Building.All.Count` 52 refs/18 files; Wallet 37 files; `TestWorld.Create` 215 calls/62 files; `withPlayer:true` 11; `asteroids:true` 42.

### F5. GameConfigMigrations steps 14-22
| # | Description / pattern | Body |
|---|---|---|
| 14 | 3차 1단계 turret footprint 2.5 -> 2.6 ; conditional old default | `if (Mathf.Approximately(c.build.footprint.turret, 2.5f)) = new FootprintConfig().turret` (:102-105) |
| 15 | 3차 2단계 new group `spaceship` ; whole-group assign | `c.spaceship = new SpaceshipConfig()` (:106-109) |
| 16 | 3차 3단계 new group `wire`, pole costs 20/40/70, pole radius, six footprints updated if still old default (extractor Lv1 5.4->5.0 with array/length guard, missile 2.5->2.1, laser 2.7->2.3, shield 2.8->2.1, transmitter 3.0->2.3, receiver 3.2->2.5) ; group assign + copy new fields from `new BuildConfig()` + conditional | :110-128 |
| 17 | 3차 4단계 ranges turret 60->300, laser 70->600, missile 90->1500, transmission 9000->15000 ; conditional float equality ; `if (c.defenseRange == null) = new DefenseRangeConfig()` | :129-137 |
| 18 | 4차 1단계 missileSpeed 80->250, missileLifetime 4->8, startingResources 150->400 ; conditional old default only ; comment: dropZone.exponent new field serialized by re-save | :138-144 |
| 19 | 4차 2단계 `nuke` group + `footprint.nukeSilo` ; null-guarded marker | `if (c.nuke == null) c.nuke = new NukeConfig()` (:145-149) |
| 20 | 4차 3단계 nuke fields ; same marker (no-op duplicate, just a version bump to force re-save) | :150-153 |
| 21 | 4차 4단계 `nukeFx` ; marker | :154-157 |
| 22 | 4차 5단계 `accessibility` ; marker | :158-161 |
Note: for a deserialized ScriptableObject the group is never null (field initializer), so 19-22 change no data; their only effect is `schemaVersion++` -> `MigrateAsset` -> SetDirty -> asset re-saved so the new fields appear in YAML.
GameConfigMigrationTests structure (7 tests, 780 lines): `Latest => GameConfigMigrations.LatestVersion` (:21); `ReadYaml` CRLF normaliser (:27); big v0->latest test (:47-497) with per-version blocks v1..v15w asserting `Apply(vN) == Latest - N` and `schemaVersion == Latest`, user values preserved, second Apply == 0; `StepNumbersAreConsecutiveFromOne` (:499-503); `NewAssetAndCodeDefaults_Agree…` (:505-629); `ConfigDataWithoutTheNewTurretField…` (:631-642); `TheAssetFile_ActuallyContainsTheNewValues` (:644-766: `asset.schemaVersion == Latest` :649, YAML `schemaVersion: <Latest>\b` :702, `GreaterOrEqual(Latest,16)` :654); `TheGameScene_HasTheNewCameraClipPlanes` (:768-778). Per-step tests for 4차 live elsewhere: NukeConfigTests (19,20), NukeEffectsMathTests.cs:55-70 (21, `LatestVersion - 20`), EffectPreferencesTests.cs:33-45 (22, hard-coded 1), Phase4BalanceTests (18), DefenseMigrationTests (17).

### F6. Compile health
F6.1 asmdefs/refs: section 1.2. C# 9 (DevNotes.md:162: no file-scoped namespaces). No `csc.rsp`, `Directory.Build.*`, `.editorconfig`, `.ruleset`, analyzers or warnings-as-errors anywhere (find over Assets + root). `ProjectSettings.asset`: `suppressCommonWarnings: 1` (:688), `additionalCompilerArguments: {}`, `scriptingDefineSymbols: {}`, `allowUnsafeCode: 0`, `activeInputHandler: 1` (new Input System only), `playModeTestRunnerEnabled: 0`.
F6.2 Reporting: compile mode compiles ALL five asmdefs (log lists Meteor.Runtime/Editor/Tests.* dll) then runs `BatchTools.Ping` -> `[BatchTools] Ping OK - 스크립트 컴파일 성공`; on error Unity prints `Assets/...cs(l,c): error CSxxxx` and never reaches Ping. `unity-report` prints `[compile] compile: error CS=n, warning CS=n` per existing log (build/edit/play/compile). Build and edit runs also recompile (8-10 s, log line `script compilation time:`), play run only reloads (0.8 s), so assert 0/0 on the compile, build and edit logs, and require `Ping OK`/`BuildPrototype OK` presence. Packages' warnings do not appear (package asmdefs suppress them).
F6.3 Gotchas: `Meteor.Tests.PlayMode` cannot reference `Meteor.Editor`; EditMode can. New asmdef references needed for Burst/Collections/Mathematics/Jobs if used (not recommended: project style is plain C# `Core/*Math.cs` classes in doubles).

### F7. Test strategy for the 5차 task
F7.1 Layers (project convention): (a) pure rules as static classes in `Runtime/Core` (`DropZoneMath`, `DetectionMath`, `WireMath`, `NukeTargeting`, `TargetSelector`...) with EditMode tests (ms): invasion/spawn curves, nest placement, resource placement plan by (seed, chunk), refund/repair/respawn formulas, priority selection, on-sphere steering, cost tables; (b) `[Test]` + TestWorld + manual `Tick` (13 ms each incl. world creation); (c) a handful of `[UnityTest]` real-loop checks of execution order (`Time.captureDeltaTime`); (d) one long scenario; (e) one perf class; (f) one screenshot class.
F7.2 Fast scenarios: world = `TestWorld.Create(...)` without camera/HUD (no rendering): 0.35 ms/frame measured. Recipe: save globals, `Time.captureDeltaTime = dt`, `QualitySettings.vSyncCount = 0`, `Application.targetFrameRate = -1`, `[UnityTest, Timeout(…)]`, loop `yield return null`, restore in `[UnityTearDown]`. Expected cost model [INFERRED]: 30 min at dt 0.1 s = 18,000 frames = ~6 s empty world; budget 1-3 ms/frame for 100 enemies + 50 buildings -> 20-55 s. dt 1/60 -> 108,000 frames (~40-160 s). Use dt 0.05-0.1 for the table and keep 1/60 for short fidelity tests; spec allows time scale for step 8 only after step 1 proves 64x fidelity.
F7.3 Headless alternative: a test-side `Sim.Step(world, dt)` that calls `Gm.AdvancePlayTime`, `Planet.Rotate`, asteroid `UpdateOrbit`, waves/enemy/meteor/turret ticks in the order of 3.4, no Unity frames (precedent: TestWorld.StepFrame :151, FinalPerformancePlayTests.MeasureSystems). Cheaper but duplicates the order; keep ONE real-loop scenario for order bugs.
F7.4 Keep PlayMode total near today's: baseline 386.6 s. Suggested budget for 5차: <= +130 s: ~200 new fast tests (~6 s) + <= 6 `[UnityTest]` x <= 5 s + one scenario <= 60 s + one perf class <= 40 s. Do not touch FinalPerformance (176 s). Iterate with `-Filter ProjectMeteor.Tests.Phase5`; full play once per step.
F7.5 Determinism rules for tests: own seeded `System.Random` per new system (derive from a config seed), never `UnityEngine.Random`/`gm.Rng` for placement/spawn; stable tie-breaks; compare pure plans (EditMode) for "same seed same layout"; expected values from independent code (RelayTruth style); avoid `Time.time`/wall-clock in assertions; use `FrameStats`/`PerfCounters` for frame/GC numbers and log them with `Metric.Log`.
F7.6 Time-scale tests (step 1): (a) EditMode/PlayMode sweep tests with frame dt = k/60 for k in 1,2,4..64 (1.07 s) using `DropZoneTestUtil.FrameFall`, `CrossingScene`-style missile tests (MissileLauncherPlayTests) and `AsteroidCollisionMathTests` big-dt cases as precedent; assert same end state/time as dt=1/60 (bit-equal where the code is dt-independent, tolerance otherwise); (b) one probe `[UnityTest]` that sets `Time.timeScale=64`, `Time.captureDeltaTime=1/60`, records `Time.deltaTime` over 5 frames, and repeats without capture while stalling >1/3 s - settles the two UNVERIFIED facts (clamp by `Maximum Allowed Timestep`, capture x scale); (c) shield 600 s restart and nuke 180 s reload: `Tick(1f)` x600 vs one `Tick(600f)`.
F7.7 Where files live: EditMode `Assets/Scripts/Tests/EditMode/Phase5<Topic>Tests.cs`; PlayMode `Assets/Scripts/Tests/PlayMode/Phase5<Topic>PlayTests.cs`; helpers needed by both in `Tests/Common` (no nunit), PlayMode-only helpers beside `TestWorld.cs`. Multiple test classes per file are allowed (MeteorPlayTests.cs has 5), MonoBehaviours are not. New shared `ShotUtil` instead of a 7th copy of `Shot`. Remember `.meta` files and a `-Mode compile` run right after creating files.
F7.8 Perf template for "enemies 100 + buildings 50 + tree streaming": copy the structure of `Phase3PerformancePlayTests` (Warmup 90, Samples 360, Pairs 3, `Time.captureDeltaTime = 1/120`, base vs load alternated in the same run, expected counts asserted `ExpectedBuildings=50`/`ExpectedMeteors=100` at :204-205,341-342) with `PerfCluster.Build(..., PerfCluster.Rows50)`, a new `PerfEnemies.Spawn(gm, n)` next to `PerfMeteors`, `PerfCounters` ("GcBytes", "GcAllocs", "DrawCalls", "ScriptUpdate"), `FrameStats.From`, load-validity WARNING instead of assert when the machine is slow (FinalPerformancePlayTests `LoadValidityWarning`, DevNotes.md:264), `[Timeout]`, `Assert.Ignore` on Null device. Baselines (this PC, Phase2Log P-stage via DevNotes.md:267): bare ground 1.19 ms, 40 buildings + 60 meteors 2.73 ms, 50 buildings + 100 meteors median 6.5-7.6 ms vs 2.3-3.0 ms base in the same run; compare only within one run (run-to-run drift 40%+).
F7.9 Real-loop harness skeleton (suggested, not existing code):
```csharp
static IEnumerator RunLoop(TestWorld w, double seconds, float dt, Action<GameManager> perFrame = null)
{
    float cap = Time.captureDeltaTime, scale = Time.timeScale; int vs = QualitySettings.vSyncCount, fps = Application.targetFrameRate;
    Time.captureDeltaTime = dt; Time.timeScale = 1f; QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;   // DefenseScenarioPlayTests.cs:80-83
    try {
        yield return null;                                   // capture applies from the next frame (DevNotes.md:209)
        double end = w.Gm.PlayTime + seconds;
        while (w.Gm.PlayTime < end && w.Gm.State == GameState.Playing) { perFrame?.Invoke(w.Gm); yield return null; }
    } finally { Time.captureDeltaTime = cap; Time.timeScale = scale; QualitySettings.vSyncCount = vs; Application.targetFrameRate = fps; }
}
```
Use it inside `[UnityTest, Timeout(…)]`; keep the world free of camera/HUD (no rendering) unless the test is a screenshot test.
F7.10 Step-specific designs (all derived from existing precedents):
 - Step 1 demolition/hold-X: `FakeInput` gets `DemolishHeld`; drive the hold with `BuildController`/service `Tick(dt)` in a `[Test]` (1.0 s hold = 60 ticks of 1/60; 0.99 s -> cancel); refund math in EditMode; wire refund reuses `WireServicePlayTests` helpers (`Power.Links.Sum(l => l.Cost)`).
 - Step 4 streaming: pure `ResourceChunkPlan(seed, chunkId)` in `Runtime/Core` (like `ChunkStreamer`, ChunkStreamerTests.cs:17-60) -> EditMode: same seed same layout (compare hashes), generation/removal counts while a camera path walks 3 km (`Sim.Frame` style), budget per frame; PlayMode: instanced draw-call count + frame time via `PerfCounters` ("DrawCalls","Batches") with `Assert.Ignore` on Null device. Never build all 6000 m at once in a test (TestWorld keeps chunks off by default for the same reason, TestWorld.cs:52).
 - Step 5/7 health, repair, respawn, spawn curves, invasion probability, nest placement: pure functions in `Core` + EditMode tables (project style: DropZoneMathTests table of minutes -> radius, Phase4Report.md:41-53); PlayMode only for wiring (`Tick(dt)` by hand, TestWorld with `withPlayer:true`).
 - Step 6 pathing: headless fixed-dt loop (dt 0.1 s) with 100 seeded start points; per-step invariants computed analytically (distance to each `Building.FootprintRadius` / tree / ore >= radius - eps, no NaN, altitude constant for fliers); stuck = no progress > 0.5 m over 10 s window; report reach rate / mean time / stuck rate with `Metric.Log`; 100-enemy frame time with `PerfCounters` (F7.8). Use `TestWorld.Offset/Ring` for start rings and `world.SurfacePoint`.
 - Step 7 targeting priorities (T): extend `TargetSelector` tests (EditMode `SimMeteor` stand-ins, TargetSelectorTests.cs) with an `IsEnemy` dimension; nuke target restriction is a pure `NukeTargeting` predicate (NukeTargetingTests.cs).
 - Step 8: one scenario `[UnityTest]` (RunLoop) + table via `Metric.Log` per 5 game minutes; screenshots by a new `Phase5ShowcasePlayTests` (Game scene load as VisualSmoke/ArtShowcase do: `EditorSceneManager.LoadSceneAsyncInPlayMode(GameSceneDecor.GameScenePath, …)`, two frames, `hud.AttachToCamera(cam)`, `[UnityTearDown] GameSceneDecor.UnloadGameScene()`).

---

## 7. Recommended design, risks, files to modify

### 7.1 Recommended (F-lane) design
1. Gate script per step (PowerShell, ASCII): compile -> build (if assets/config changed) -> edit -> `-Filter` probes while iterating -> full play with `-ShotDir TestResults\shots_p5sN` -> `unity-report -Errors` -> `git status`. Run edit before play (9 s of tests, fail fast). Never reuse a tag you still need (old logs deleted).
2. Test-infra changes FIRST (inside step 1's commit, before any rule change - the project has no separate prep commit convention; each step commit must be green): FakeInput members; `TestWorld.Create/CreateForTests` new options at the end, default off; `ResetStatics/Dispose` for new registries and `Time.timeScale`/`captureDeltaTime` reset; `world.Fund(...)` style wallet helper; a "legacy balance" tweak that pins pre-5차 numbers (extractor outputs, costs, wave interval 40, startingResources 400) so old tests keep their meaning; shared `ShotUtil`; `GameSceneDecor.PrepareScene(gm)` that switches every simulation system off for the 12 scene tests.
3. Low-churn design choices to propose to the lead: keep `BuildingKind.Extractor` and the five `Extractor_L*` prefabs; map spec types to model levels 1/3/5 (spec's own mapping) so ArtPrefabTests/FootprintTests/ModelPrefabChecks/`extractorByLevel` stay valid; add type+level fields set after Instantiate; in-place upgrade. Append-only enums (`BuildingKind.Hq`, new `BuildTool`s, `TurretTargetMode` values 2,3). New wood/ore fields appended at the END of `BuildConfig` (and extend YAML regex) rather than changing existing int cost types.
4. One migration step per 5차 step (23..30), each with a per-version test (NukeConfigTests pattern), `LatestVersion - N` counts only.
5. Primitive prefabs: new Editor file for builders (keep PrefabFactory small), `AssertPrimitiveBuilding` in ModelPrefabChecks, distinct root names, catalog slots, EveryGamePrefab list extended (not weakened).
6. Scenario harness: one real-loop `[UnityTest]` with TestWorld (no camera/HUD) and the bot acting only through service APIs (`BuildingService.Evaluate/Place`, `WireService`, `Wallet`), results written with `Metric.Log` (one line per time bucket) so `unity-report -Metrics` can be pasted into Phase5Report.

7. Gate commands (ASCII, same tag across modes is fine - files differ by mode; tag reuse per mode deletes the old log):
```powershell
$t='p5s1'
powershell -NoProfile -File Tools\unity-run.ps1 -Mode compile -Tag $t -NoGraphics
powershell -NoProfile -File Tools\unity-run.ps1 -Mode build   -Tag $t -NoGraphics     # only when prefab/material/config/scene changed
powershell -NoProfile -File Tools\unity-run.ps1 -Mode edit    -Tag $t -NoGraphics
powershell -NoProfile -File Tools\unity-run.ps1 -Mode play    -Tag $t -ShotDir TestResults\shots_$t      # graphics ON; full gate
powershell -NoProfile -File Tools\unity-report.ps1 -Tag $t -Errors
git status --short                                                                    # Game.unity? InitTestScene*? new .meta?
```
Probe a subset while iterating: `-Mode play -Tag p5s1x -Filter "ProjectMeteor.Tests.Phase5"` (10-40 s). If a compile error is possible, run the long mode with `run_in_background` and poll the log for `error CS` / `Exiting batchmode successfully` (P3).

### 7.2 Risks
R1 Wallet rewrite touches ~37 test files + HUD strings: highest regression risk; do it behind helpers.
R2 Machine load/another Unity process -> timing asserts (5.3) flake; re-run before concluding failure; do not loosen thresholds.
R3 Full play gate ~7-11 min x up to 3 attempts x 8 steps: plan the work so probes catch most failures.
R4 Hidden coupling: HudLayoutPlayTests panel order; YAML key-order regexes; hard-coded `Apply==1` in EffectPreferencesTests.
R5 Unverified Unity time semantics (clamp, capture x timeScale) could invalidate the 64x design late: probe first.
R6 HQ/natives default-on in Game.unity changes 12 scene tests' start state.
R7 Static registries and non-parented objects leak between tests (alphabetical order hides it until a new test runs earlier).
R8 Build log errors do not fail the build (SetRef typos) -> null prefab refs found only by tests.
R9 Disk/repo growth: each new model-based prefab adds Combined meshes (Extractor_L5 sets ~1.2 MB); primitive composites add little.

### 7.3 Files to modify (F-lane view; others belong to areas A-E, G)
- Tests: `Tests/PlayMode/TestWorld.cs` (FakeInput, Create options, ResetStatics/Dispose, Spawn helpers, wallet helper, legacy-balance tweak), `GameSceneDecor.cs` (Decorate wallet/extractor, PrepareScene), `PerfWorld.cs` (new `PerfEnemies`, extractor letters), `ModelPrefabChecks.cs` (AllBuildingPrefabs/primitive checks), new `Tests/PlayMode/ShotUtil.cs`, new `Phase5*` tests; update listed legacy tests (5.1) with reasons in Docs/Phase5Log.md.
- Editor: `GameConfigMigrations.cs` (steps 23+), `MaterialFactory.cs` (`MeteorMaterials` fields + `CreateAll`, instancing flag), `PrefabFactory.cs` (Populate + builders, SetFloat/SetBool helpers), `PrototypeBuilder.cs` (scene flags), `ArtPrefabs.cs` only if extractor builder is generalized.
- Runtime (shared with other areas): `PrefabCatalog.cs` (slots), `GameConfig.cs` (groups), `GameInput.cs` (+ FakeInput), `GameManager.cs` (CreateForTests options), `HudLayout.cs`.
- Tools (optional): `unity-run.ps1` `-Category`/`-Retry`-free passthrough is possible (`-testCategory`) but no test uses `[Category]` today; `unity-report.ps1` `-Slowest N` (ASCII only).
