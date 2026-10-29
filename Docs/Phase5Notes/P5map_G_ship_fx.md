# P5 map G - Spaceship, FX, asteroids, debris, primitive visuals, colliders/physics, audio

Scope: spec Steps 3, 6, 7, 8 (see phase5_spec.md). Read-only cartography; Unity was NOT run. Tags: [VERIFIED] = I read those lines; [INFERRED] = deduced / computed / proposal. Paths are repo-relative (`Assets/Scripts/...`). Line numbers are from HEAD 7c5c01f (clean tree).

## TL;DR

1. The player ship (`Spaceship`, `Spaceship.cs:27`) is a hand-integrated 6-DOF body: no Rigidbody, no collider, not `IDamageable`, exactly one instance owned by `SpaceshipSystem` (order -40). It is driven by `ShipInput` (`SpaceshipMath.cs:9`) and is married to the player cockpit/gear/boarding. [VERIFIED] -> Do NOT reuse it for the invasion ship. Build a new kinematic `InvasionShip` (body-local descent, analytic like `Debris`/`PlayerController`) and reuse only helpers: `SphereMath.SurfaceRotation/AlignRotation`, `CelestialBody.Moved/VelocityAt/UpAt/Nearest`, `Asteroid.ExactCenterAt(playTime)`, `DropZoneMath.SpawnDirection`, `SpaceshipMath.StepToward/GearTarget`, `TargetSelector.SecondsToImpact`.
2. Ship physics facts: gravity only from the single nearest body and only below 500 m (`nearAltitude`), speed measured against `body.VelocityAt` (spin/orbit), landing needs tilt <= 25 deg and rel. speed <= 10 m/s else bounce, `Land()` does `SetParent(body.transform,true)` (`Spaceship.cs:462`), `TakeOff()` unparents (`:349`). Ground = analytic sphere (+ `LaunchPad` deck 1.1 m). A scripted autopilot that lands on a spinning planet AND an orbiting asteroid already exists in tests (`SpaceshipScenarioPlayTests.cs:42-113`). [VERIFIED]
3. EVERY defense/targeting path is hard-typed to `Meteor`: `Turret.cs:20`, `Laser.cs:25-26`, `MissileLauncher.cs:21`, `Missile.cs:23`, `NukeTargeting.cs:17`, `NukeWarhead.cs:61`, `DetectionSystem.cs:36`, `HudView` markers. Defenses use NO physics (no raycast/LOS): `TargetSelector.Select<T>(Meteor.Active,...)` then direct `TakeDamage`. So a descending ship/enemy needs `ITargetCandidate`+`IDamageable` (+ hit radius), NOT a collider; a collider is only needed for the player's pistol. [VERIFIED]
4. `IDamageable` is implemented only by `Meteor` and used only at `PistolWeapon.cs:56`; `ITargetCandidate` only by `Meteor` + test double `TargetSelectorTests.cs:21`. Never add members to those interfaces (breaks the test double); add a new `IDefenseTarget : ITargetCandidate, IDamageable` instead. If Building/Player implement `IDamageable` the pistol hurts them and `ShipyardPlayTests.cs:284-286` fails. [VERIFIED]
5. Physics: no custom layers (`ProjectSettings/TagManager.asset`), every query uses mask `~0` + `QueryTriggerInteraction.Ignore`, `m_AutoSyncTransforms:0`. Colliders: Planet/Asteroid = ONE SphereCollider (chunks none), Building = one root Box/Capsule, Meteor = sphere, Player = capsule; Spaceship/Debris/Missile/shield dome/ImpactMarker = none. [VERIFIED]
6. TRAP: `Hitscan.CorrectForBigSphere` (`Hitscan.cs:38-47`) rewrites the hit of ANY non-Building collider that has a `CelestialBody` ancestor into the body-sphere intersection, and `PlayerCameraRig.ClampToWorld` (`:113`) treats any collider under a `CelestialBody` as a camera blocker. => hostile colliders (enemies, nests, ore/tree colliders) must NOT be parented under the planet/asteroid transform (or both places must be fixed). [VERIFIED]
7. FX: `Fx` (static) -> `FxRunner` pools Tracer/Spark/MuzzleFlash/MeteorBurst; `Impact` is NOT pooled (Destroy, `Fx.cs:317`). Tests count FX children exactly (`DefenseEffectsPlayTests.cs:43,45,56-57,77,90,103-105`) so never pre-warm pools in `Init`. Only `MeteorBurst` has configurable-by-config color/size; no dust/blast/enemy-tracer variants exist. Audio = only `NukeEffects` (two 2D AudioSources) with WAVs synthesized at editor time (`NukeAudioAssets`); nothing else in the game makes sound. [VERIFIED]
8. Debris: meteor `ShootDown` -> `Debris.Spawn(pos, Settings.debrisAmount)` (`Meteor.cs:394`), falls with body gravity, lands as child of body, is NOT auto-credited: E key picks up everything `Landed` within `player.pickupRadius` 5 m (`PlayerInteractor.cs:111-136`) -> `Wallet.Add(Amount)` (`Debris.cs:118`). No lifetime. Nuke/`Vaporize` give none. Step 3 "debris = ore" = change the credit line + toast/HUD text; enemy drops can reuse `Debris.Spawn`. [VERIFIED]
9. Primitive-visual pattern exists: `Prims.Create(name, Mesh, Material, parent, localPos, localScale)` (`Prims.cs:28`; Sphere/Cube/Cylinder only, no collider) + editor builders (`PrefabFactory.NewChild/SetRef/SetInt`) + `MaterialFactory.LitAt/Glow` + `ModelCombiner.Bake`. Full pre-art examples in git `5fc59da:Assets/Scripts/Editor/PrefabFactory.cs` (Turret/Radar/Rocket/LaunchPad). Prefab/material test lists are EXPLICIT (`ArtPrefabTests.cs:541-548`, `ModelPrefabChecks.cs:144-158` `AllBuildingPrefabs`), so new prefabs need new tests, and a primitive-built HQ Building must stay out of `AssertNoPrimitiveShapes` (`ModelPrefabChecks.cs:65-72`, also applied to the spaceship prefab `:113`). [VERIFIED]
10. Asteroid: R=150 sphere mesh `AsteroidSphere.asset` (256x128) + one SphereCollider, no chunks (`PrefabFactory.cs:127-143`); orbits: low 8500 m / 1200 s (44.5 m/s), high 12000 m / 2400 s (31.4 m/s) (`GameConfig.cs:392-405`). Eye horizon ~22 m [INFERRED sqrt(2*150*1.65)]; turret range 300 m > asteroid diameter, and Turret/Laser/Missile do no occlusion test => ground targets need a horizon/LOS test (`TransmissionMath.IsBlockedBySphere`, `TransmissionMath.cs:59`). Landing a hostile ship on an asteroid is easiest in the asteroid's own frame (body-local), no inertial path needed. [INFERRED]
11. Statics/tests: every new static registry needs `OnEnable/OnDisable` removal + `[RuntimeInitializeOnLoadMethod(SubsystemRegistration)] ResetStatics` + a line in `TestWorld.ResetStatics/Dispose` (`TestWorld.cs:98-105,329-357`); un-parented flying objects are not destroyed with the body (the player ship needs an explicit destroy at `:346`). `GameManager.CreateForTests` gates waves/player/asteroids by flags (`GameManager.cs:153-167`): enemies/nests/HQ/invasions must be gated the same way or ~700 existing tests change. [VERIFIED]
12. Time-scale traps for Step 1/8: `SpaceshipSystem` clamps dt to 0.3 s (`:267`), `PlayerController` to 0.05 s (`:278`), `Turret.Tick` fires at most one shot per tick (`Turret.cs:113-118`), `FxRunner` ages on scaled `Time.deltaTime`, `TimeManager` Maximum Particle Timestep 0.03: any new Tick must sub-step, FX on scaled time vanish at 64x. [VERIFIED]

## 1. Inventory

Legend: path (lines) - role. All under `Assets/Scripts/` unless noted.

### 1.1 Spaceship / flight
- `Runtime/Spaceship/Spaceship.cs` (577) - 6-DOF integrator, landing, gear, parking. [VERIFIED]
- `Runtime/Spaceship/SpaceshipSystem.cs` (377) - build/call (E at pad), board/disembark, input->`ShipInput`, camera, `Cancel()`. `[DefaultExecutionOrder(-40)]` (`:16`). [VERIFIED]
- `Runtime/Core/SpaceshipMath.cs` (137) - `ShipInput`, `LandingReadiness`, pure helpers. [VERIFIED]
- `Runtime/Buildings/LaunchPad.cs` (100) - "우주선 건조소" Building, deck `Covers()`, static `Pads`. [VERIFIED]
- `Runtime/Config/GameConfig.cs:454-506` `SpaceshipConfig` (10 spec values + 27 proposals). [VERIFIED]
- `Runtime/UI/HudShipPanel.cs`, `HudView.cs:1012-1060` - ship panel + E prompts (E-lane). [VERIFIED]
- Editor: `Editor/ArtPrefabs.cs:384-469` `BuildSpaceship` + `AddExhaust`; `PrefabFactory.cs:43-44`. [VERIFIED]

### 1.2 Bodies
- `Runtime/Planet/CelestialBody.cs` (146) - abstract base, `All`, `Nearest`, `Moved`, `VelocityAt`, `CenterExact`. [VERIFIED]
- `Runtime/Planet/Planet.cs` (155) - R=6000, chunk surface + ONE sphere collider (`:71`), order -100. [VERIFIED]
- `Runtime/Planet/Asteroid.cs` (183) - R=150, analytic orbit from `gm.PlayTime`, order -50, `Active`, `TryIntercept`. [VERIFIED]
- `Runtime/Core/OrbitMath.cs` (108) - `DVec3`, orbit position/speed. [VERIFIED]
- `Runtime/Core/SphereMath.cs` (119) - ray-sphere, `SurfaceRotation`, `SpinRotation`, `RandomUnitVector`. [VERIFIED]
- Asset: `Assets/Meshes/AsteroidSphere.asset`, `Assets/Prefabs/Asteroid.prefab` (primitive-style: `Surface` + `Collision`). [VERIFIED]

### 1.3 FX / audio
- `Runtime/Game/Fx.cs` (323) - static `Fx` + `FxRunner` (pools). [VERIFIED]
- `Runtime/Game/NukeEffects.cs` (136) - flash/shake/sirens/clouds, order 25, `Instance`. [VERIFIED]
- `Runtime/Game/NukeCloud.cs` (112) - billboard particle cloud + line shockwave. [VERIFIED]
- `Runtime/Config/NukeFxConfig.cs` (23) - plain class (siren Hz, cloud sizes, colors). [VERIFIED]
- `Runtime/Config/GameConfig.cs:613-643` `FxConfig`. [VERIFIED]
- `Runtime/Config/PrefabCatalog.cs` (117) - prefab/material/audio slots. [VERIFIED]
- Editor: `NukeAudioAssets.cs` (71) WAV synth; `NukeArtPrefabs.cs` (77); `Assets/Audio/NukeSiren.wav`, `NukeExplosion.wav`. [VERIFIED]
- `ProjectSettings/AudioManager.asset` defaults (32 real voices). `PrototypeBuilder.cs:164` adds the only `AudioListener`. [VERIFIED]

### 1.4 Meteor / debris / reward
- `Runtime/Meteors/Meteor.cs` (480), `WaveManager.cs` (160), `DropZone.cs` (82), `ImpactResolver.cs` (40), `DetectionSystem.cs` (289), `Debris.cs` (123). [VERIFIED]
- `Runtime/Player/PlayerInteractor.cs` (138) E handling; `Runtime/Game/Wallet.cs` (35); `Runtime/Game/IDamageable.cs` (9); `Runtime/Core/TargetSelector.cs` (103). [VERIFIED]

### 1.5 Primitive / procedural visuals
- `Runtime/Game/Prims.cs` (40), `VisualVariants.cs` (62), `StarField.cs` (72). [VERIFIED]
- Editor: `PrefabFactory.cs` (195), `MaterialFactory.cs` (748), `ModelCombiner.cs` (136), `PrototypeBuilder.cs` (241), `ArtPrefabs.cs` (581), `BatchTools.cs` (29). [VERIFIED]
- Git history reference for pure-primitive prefabs: `git show 5fc59da:Assets/Scripts/Editor/PrefabFactory.cs` (Turret l.~120, Radar, Pylon l.341, LaunchPad l.371, Rocket l.473, Debris l.565, Player l.578). [VERIFIED by reading]

### 1.6 Physics-facing code
- `Runtime/Player/Hitscan.cs` (49), `PistolWeapon.cs` (67), `PlayerCameraRig.cs:97-122`, `PlayerController.cs:377-424`, `BuildingService.cs` (clearance, analytic). [VERIFIED]
- Settings: `ProjectSettings/TagManager.asset` (layers: Default, TransparentFX, Ignore Raycast, Water, UI only), `DynamicsManager.asset` (`m_AutoSyncTransforms: 0`, `m_QueriesHitTriggers: 1`, all layers collide), `TimeManager.asset` (Max Allowed Timestep 0.3333, Max Particle Timestep 0.03). [VERIFIED]

## 2. Key APIs (exact signatures)

### 2.1 Spaceship (`Spaceship.cs`)
- `public enum ShipState { Landed = 0, Flying = 1 }` (`:7`)
- `public void PlaceLanded(CelestialBody body, Vector3 worldPosition, Quaternion worldRotation)` (`:197`) - sets parent to body.
- `public void BeginFlight(DVec3 worldPosition, Vector3 worldVelocity, Quaternion worldRotation)` (`:219`) - unparents.
- `public void Step(float dt, in ShipInput input)` (`:294`) - sub-steps <= 1/60 s, max 20 (`:29-30`).
- `public void Resettle()` (`:239`), `FinishLanding()` (`:253`), `StopEngines()` (`:266`).
- Read-outs: `State`, `IsLanded`, `LandedBody`, `NearestBody`, `Altitude`, `RelativeSpeed`, `Velocity`, `TiltDeg`, `Readiness`, `GearDeploy`, `ThrustLevel`, `LastMessage/MessageSerial`, `LandingCount/BounceCount`, `LastTouchTilt/LastTouchSpeed`, `DVec3 Position`, `LockRemaining` (`:59-111`).
- `static string LandingText(CelestialBody, float tilt, float speed)` / `BounceText(...)` (`:486,492`).
- private: `FindDominant(DVec3, out body, out double altitude, out Vector3 up)` (`:510`), `GroundHeight(CelestialBody, Vector3)` (`:536`), `TouchDown` (`:428`), `Land` (`:459`), `TakeOff` (`:343`), `ClampToWorld` (`:550`).

### 2.2 SpaceshipSystem (`SpaceshipSystem.cs`)
- `public const float MaxFrameSeconds = 0.3f` (`:20`); `Init(GameManager)` (`:36`); `Exists`, `Ship`, `IsPiloting`, `Pilot`, `CockpitView`, `BuildCost`, `LastMessage`, `BuildCount/CallCount`, `InteractConsumedThisFrame`.
- `public bool CanBoard(PlayerController player, out float distance)` (`:76`), `IsShipOn(LaunchPad)` (`:87`), `UseShipyard(LaunchPad pad, PlayerController player)` (`:109`, cost at `:117-120` `gm.Wallet.TrySpend(cost)`), `OnShipyardRemoved()` (`:146`), `TryInteract(PlayerController, Building aimed)` (`:162`), `Board(PlayerController)` (`:176`), `Disembark()` (`:201`), `Cancel()` (`:237`), `Tick(float dt, in ShipInput input)` (`:274`), `PlaceCamera(float dt)` (`:322`).

### 2.3 SpaceshipMath (`SpaceshipMath.cs`)
- `IsNear(float altitude, SpaceshipConfig c)` (`:51`), `MaxSpeed(float altitude, SpaceshipConfig c, bool boost)` (`:54`), `Evaluate(float tiltDeg, float relativeSpeed, SpaceshipConfig c)` -> `LandingReadiness` (`:63`), `Tilt(Vector3 shipUp, Vector3 surfaceUp)` (`:74`), `GearTarget(float altitude, float currentDeploy, SpaceshipConfig c)` (`:79`), `StepToward(float value, float target, float maxDelta)` (`:87`), `ApplyAssist(...)` (`:93`), `LimitSpeed(...)` (`:103,113`), `LevelRollDelta(...)` (`:126`).
- `public struct ShipInput { Vector3 Thrust; Vector2 LookDegrees; float Roll; bool Boost; bool ToggleAssist; bool ToggleLevel; }` (`:9-30`).

### 2.4 Bodies
- `CelestialBody`: `abstract string BodyName; abstract float Radius; abstract float Gravity; Vector3 Center; virtual DVec3 CenterExact; virtual Vector3 VelocityAt(DVec3 worldPoint); event Action<Matrix4x4> Moved; Vector3 UpAt(Vector3); Vector3 GravityAt(Vector3); Vector3 SurfacePointBelow(Vector3); float SurfaceDistance(Vector3,Vector3); float SignedDistanceToSurface(Vector3); static IReadOnlyList<CelestialBody> All; static CelestialBody Nearest(Vector3); static bool RaycastNearest(Ray, out CelestialBody, out float)` (`CelestialBody.cs:22-144`).
- `Asteroid`: `DVec3 ExactCenterAt(double playTime)` (`:128`), `CenterD`, `PreviousCenterD`, `static IReadOnlyList<Asteroid> Active` (`:26`), `static bool TryIntercept(...)` (`:161`), `OrbitIndex`, `Orbit`, `Radius` 150, `Gravity` 22.
- `Planet`: `Life/MaxLife/LifeRatio/IsDead`, `Axis`, `SpinDegrees`, `RotationAtSpin(double)` (`:134`), `ApplyDamage(float)` (`:139`), events `LifeChanged`, `Died`.
- `GameManager.SpawnAsteroid(int orbitIndex, float phaseDeg, string name)` (`GameManager.cs:285`); `GameManager.Asteroids`.
- `SphereMath`: `SurfaceRotation(Vector3 normal, Vector3 forwardHint)` (`:69`), `AlignRotation(from,to)` (`:60`), `SpinRotation(Vector3 axis, double degrees)` (`:101`), `RaySphere(Ray, Vector3 center, float radius, out float t)` (`:37`), `RandomUnitVector(System.Random)` (`:111`), `SurfaceDistance`, `AngleBetween`, `DirectionFromCenter`.
- `DropZoneMath.SpawnDirection(Vector3 localTarget, Vector3 spinAxis, double spinNowDeg, float spinRateDegPerSec, float fallSeconds)` (`DropZoneMath.cs:180`), `FallSeconds(float spawnAltitude, float meteorRadius, float fallSpeed)` (`:166`).
- `TargetSelector.SecondsToImpact(double distanceToBodyCenter, double bodyRadius, double sphereRadius, double fallSpeed)` (`TargetSelector.cs:45`).
- `TransmissionMath.IsBlockedBySphere(DVec3 a, DVec3 b, DVec3 center, double radius)` (`:59`, strict `<`), `ShieldMath.SegmentSphereEntry(Vector3 start, Vector3 end, float radius, out float t)` (`ShieldMath.cs:18`).

### 2.5 FX (`Fx.cs`)
- `Fx.NukeBurst(Vector3)`, `Fx.Tracer(Vector3 from, Vector3 to)`, `Fx.Spark(Vector3)`, `Fx.DefenseShot(Vector3 from, Vector3 to, Transform muzzle = null)`, `Fx.MeteorBurst(Vector3 point, float meteorRadius)`, `Fx.Impact(Vector3 center, float radius, Transform follow = null)` (`:7-40`). All no-op if `FxRunner.Instance == null`.
- `FxRunner : MonoBehaviour`: `static Instance`; `Init(GameConfig, PrefabCatalog)` (`:80`); `Tracer/DefenseShot/MeteorBurst/Spark/Impact` public instance methods; `public void Tick(float dt)` (`:259`); counters `MuzzleFlashesEmitted`, `MeteorBurstsEmitted` (`:77-78`). Private `enum Kind { Tracer, Spark, Impact, MuzzleFlash, MeteorBurst }` (`:45`), `Item` (`:47-60`), pools = `Stack<Item>` (`:71-74`), `CreateParticles(Kind, string, bool local)` (`:168`), `BeginBurst(Item, seconds, size, color, count)` (`:154`), `Recycle` (`:298`).
- `NukeEffects`: `static Instance`; `Init(GameManager)`; `Burst(Vector3)`; `static ApplyCamera(Camera)`; `FlashStrength/ShakeStrength` (user prefs); counters `SirenStarts`, `ExplosionSounds`, `WarningActive`.
- `NukeCloud`: `Init(NukeFxConfig, Material, Material lineMaterial)` (`:21`), `SetAge(float)` (`:50`), `Finished`.

### 2.6 Debris / damage / targeting
- `public static Debris Debris.Spawn(Vector3 position, int amount)` (`Debris.cs:33`) -> null if no catalog/prefab or amount <= 0; `public void Fall(float dt)` (`:94`); `public int Collect(Wallet wallet)` (`:113`); `static List<Debris> All` (`:14`); props `Amount`, `Landed`, `Collected`, `Body`.
- `public interface IDamageable { bool IsAlive { get; } void TakeDamage(float amount); }` (`IDamageable.cs:4-8`).
- `public interface ITargetCandidate { bool IsTargetable {get;} Vector3 TargetPosition {get;} float SecondsToImpact {get;} }` (`TargetSelector.cs:9-22`); `TargetSelector.Select<T>(IReadOnlyList<T> candidates, Vector3 origin, float range, TurretTargetMode mode) where T : class, ITargetCandidate` (`:54`); `IsEligible(ITargetCandidate, Vector3, float)` (`:35`); `Next(TurretTargetMode)` (`:92`); `Label(TurretTargetMode)` (`:98`).
- `Meteor : MonoBehaviour, IDamageable, ITargetCandidate`: `static List<Meteor> Active` (`:45`), `static event Action<MeteorEnd> Ended` (`:51`), `Init(MeteorSize, GameManager)` (`:205`), `Advance(float dt)` (`:266`), `TakeDamage(float)` (`:347`), `Vaporize()` (`:379`), `Impact()` (`:403`), `SetPredictedImpact(Vector3)`, `Settings.visualRadius`, `FallVelocity`, `SecondsToImpact`, `IsTargetable = IsAlive && IsDetected` (`:86`).
- `Hitscan.Cast(Ray ray, float range, Transform ignoreRoot, out RaycastHit best)` (`Hitscan.cs:11`); `PistolWeapon.Fire(Ray)` (`:42`).

### 2.7 Procedural visuals
- `Prims.Sphere/Cube/Cylinder` (static Mesh, extracted from `GameObject.CreatePrimitive`, `:15-25`); `Prims.Create(string name, Mesh mesh, Material material, Transform parent, Vector3 localPosition, Vector3 localScale)` (`:28`). Cylinder mesh: radius 0.5, height 2 -> scale x = diameter, y = height/2 (`PrefabFactory.cs:9`).
- `VisualVariants` fields `variants[]`, `pivot`, `randomRotation`; own `System.Random(20261026)` (`VisualVariants.cs:12-17`); `Choose()` in `Awake`.
- `StarField.Create(int count, float radius, Material, int seed)` (`StarField.cs:13`) - seeded `System.Random`, single quad mesh, follows camera.
- Editor: `MaterialFactory.LitAt(string path, Color baseColor, Color emission, float smoothness, Texture2D baseMap = null, Texture2D emissionMap = null)` (internal, `:221`), `Glow(Color hue, float peak = 1.6f)` (internal, `:72`), `Lit(...)` private (`:211`), `Transparent(Material)` private (`:269`), `EnsureFolder(string)` public (`:739`); `PrefabFactory.NewChild(Transform parent, string name, Vector3 localPosition)` / `SetRef(Object,string,Object)` / `SetRefs(...)` / `SetInt(...)` (internal static, `:147-193`); `Save(GameObject, string)` private (`:80`); `ModelCombiner.Bake(GameObject root, IEnumerable<Transform> movingNodes)` (`:34`); `ArtPrefabs.AddBox/AddCapsule/AddDeckBox(GameObject root, Bounds ...)` (`:55-87`).

## 3. Control/data flow

### 3.1 Player ship frame (existing)
`GameManager.Update` (-200) advances `PlayTime` -> `Planet.Update` (-100) rotates (`MoveTo` -> `Moved` + `Physics.SyncTransforms`) -> `Asteroid.Update` (-50) moves to analytic orbit position -> `SpaceshipSystem.Update` (-40): `Tick(min(deltaTime,0.3), input)` -> `Spaceship.Step` sub-steps (`Spaceship.cs:301-309`): `StepFlying`: `FindDominant` (nearest body by altitude, `:358`) -> `near = altitude < 500` -> `frameVelocity = body.VelocityAt(position)` -> `relative = velocity - frameVelocity` -> rotation integration -> thrust + gravity (`relative += -up * body.Gravity*dt` only if near, `:389`) -> assist -> `LimitSpeed` -> `position += velocity*dt` -> ground test (`altitude <= GroundHeight && dot(rel, up) <= 0.05`, `:409`) -> `TouchDown` -> `SpaceshipMath.Evaluate` -> `Land` (parent + settle) or bounce (`bounceSpeed` 5 m/s up, 0.6 s input lock, no damage). `StepLanded` only watches `Thrust.y > 0.1` -> `TakeOff`. [VERIFIED]

### 3.2 Meteor kill -> reward (existing)
Turret/Laser/Missile/Pistol -> `Meteor.TakeDamage` -> `Health <= 0` -> `ShootDown()` (`Meteor.cs:384`): `IsAlive=false`, `Active.Remove`, `Stats.MeteorsShotDown++`, `Fx.MeteorBurst(pos, visualRadius)` (`:393`), `Debris.Spawn(pos, Settings.debrisAmount)` (`:394`), `ReportEnd(false)` -> `Ended` event, `Destroy`. `Vaporize()` (nuke) = `ShootDown(false)`: no Fx, no debris. `Debris.Init` picks `CelestialBody.Nearest(pos)` (so debris can land on an asteroid, `Debris.cs:47`), subscribes `Moved` while falling, `Fall(dt)` integrates `fallSpeed += g*dt` in body-local radius (`:100-101`) and on touching `radius + debrisRestHeight(0.25)` does `SetParent(body.transform,true)` (`:109`). `PlayerInteractor.Update` (`:28-46`): E (not riding, `PlayerControlActive`) -> `TryUseSpaceship()` else `CollectNearby()` -> for each `Landed && !Collected` Debris within `pickupRadius` -> `Collect(gm.Wallet)` -> `wallet.Add(Amount)`; `Stats.ResourcesCollected += total`; toast "자원 +N" (`:130-134`). HUD prompt "[E] 파편 줍기  (+N)" `HudView.cs:1051-1060`. [VERIFIED]

### 3.3 FX
Caller -> static `Fx.X` -> `FxRunner.Instance.X`: pop pooled `Item` (or `CreateX`), set transform/width/color, `SetActive(true)`, `active.Add`. `FxRunner.Update -> Tick(Time.deltaTime)` (scaled!) walks `active` backwards: follow transform, `Life -= dt`, when <= 0 `Recycle` (push to stack; `Impact` is `Destroy`ed). `NukeEffects` is a sibling component on the same "FX" GameObject (`GameManager.cs:203-206`); it scans `Building.All` each tick for `NukeSilo` Warning to loop the siren (`NukeEffects.cs:64`) and keeps pulses (flash/shake/delayed boom) and `NukeCloud` children (parented to the nearest body). [VERIFIED]

### 3.4 Pistol / hit detection
`PistolWeapon.Update` (`:24`): cooldown, `GameInput.FireHeld`, not riding, not `build.BlocksFire` -> `Fire(rig.AimRay)` -> `Hitscan.Cast` (`SyncTransforms`; `RaycastNonAlloc` buffer 64, mask `~0`, ignore triggers; nearest hit not under the player root; `CorrectForBigSphere`) -> `Fx.Tracer/Spark` -> `h.collider.GetComponentInParent<IDamageable>()` -> `TakeDamage(10)`. Planet blocks the pistol (`CombatPlayTests.cs:64-78`). Turret/Laser/Missile never raycast. [VERIFIED]

### 3.5 Prefab build pipeline
`Tools\unity-run.ps1 -Mode build` -> `BatchTools.BuildPrototype` -> `PrototypeBuilder.BuildAll` (`:40`): `GameConfigMigrations.MigrateAsset` -> `MaterialFactory.CreateAll` -> `ArtModels.EnsureReady` -> `PrefabFactory.Populate(catalog, mats, config)` (`:15`) -> `NukeAudioAssets.Build` -> `BuildScene` (rewrites `Assets/Scenes/Game.unity`: camera, sun, fill light, bloom volume, Planet, GameManager, HUD ONLY; every other system is created at runtime in `GameManager.Awake`, so new systems need no scene edit). Catalog slots are filled in `Populate`; runtime reads `gm.Catalog.xxxPrefab`. [VERIFIED]

### 3.6 Proposed invasion flow (design, [INFERRED])
Director (needs `gm.PlayTime`, `Building.All` per-body counts) -> picks body (weight = building count) + anchor building + landing local direction (clearance via `BuildingService.Blocker`/`ShipBlocks`) -> `Instantiate(catalog.invasionShipPrefab)` -> `ship.Init(body, localDir, ...)` -> Descending (altitude profile) [radar-detected -> marker + HUD alert] -> touchdown (`SetParent(body)`, dust FX) -> unload troops (ring spawn, interval) -> dwell -> take off -> leave altitude -> Destroy. Shot down while Descending: `Fx` burst + `Debris.Spawn(ore)` + `Ended` event, no troops.

## 4. Invariants & pitfalls

P1. The player ship has no collider, no health, is excluded from `IDamageable`, and "nothing can damage the rider or ship" is a test (`ShipyardPlayTests.cs:281-302`). Keep invasion damage away from the rider/ship unless that test is updated with a reason. [VERIFIED]
P2. Ship position is double (`DVec3 position`) and world transform writes go through `WriteTransform` (`Spaceship.cs:273`); `worldLimit` 40 km clamp. Any ship flying > ~12 km from origin (asteroid H orbit 12 km) must not use float accumulation; body-local (dir, altitude) state avoids it. [VERIFIED/INFERRED]
P3. `Land()` leaves `State=Landed` + parented to body: `BuildingService.ShipBlocks` only knows `gm.Ships.Ship` (`BuildingService.cs:147-153`): a landed invasion ship does NOT block building placement unless added. [VERIFIED]
P4. `FindDominant`/`near` use the nearest body only; `CelestialBody.All` includes asteroids only if `spawnAsteroids` (default off in `CreateForTests`, `GameManager.cs:162`). [VERIFIED]
P5. `Destroy` is deferred; static lists must drop members immediately and use an explicit alive bool, never `!= null` on Unity objects (DevNotes `:186,190,213`; `Spaceship*`: `Exists` bool). Scene reload (`Restart()` -> `SceneManager.LoadScene`) does NOT rerun `ResetStatics` (SubsystemRegistration) - lists must self-clean in `OnDisable`. [VERIFIED/INFERRED]
P6. Hitscan/camera parent-under-body trap (TL;DR 6). Also `Hitscan.Buffer` is 64 hits (`:8`) and `RaycastNonAlloc` does not guarantee the nearest 64 [INFERRED from Unity API]: a dense collider field (forest with colliders, enemy crowd) can drop the true nearest hit.
P7. `Physics.SyncTransforms()` is called by `CelestialBody.MoveTo` (`:86`) every frame the body moves (planet spins every frame), by `Hitscan.Cast`, camera clamp. Everything with a collider parented under a moving body is resynced every frame; measured: 240 un-parented meteor sphere colliders cost 0.1767 ms CPU/frame (+0.521 ms frame) (DevNotes `:169`). [VERIFIED]
P8. `PlayerController.ResolveObstacles` pushes the player out of **Building** colliders only (`:402`); enemies' colliders never block the player and the camera ignores them unless under a body (P6). An HQ Building with a root collider placed exactly on the player's spawn point would depenetrate the player at the first `Step` [INFERRED] - place the player beside it. [VERIFIED for the Building-only filter]
P9. `FxRunner` rules: `particleMaterial` is borrowed from `catalog.spaceshipPrefab`'s exhaust renderer, fallback `sparkMaterial` (`Fx.cs:86-88`); each pooled burst is a GameObject named "MeteorBurst"/"MuzzleFlash" and tests use `.Single(p => p.name == ...)` (`DefenseEffectsPlayTests.cs:45,77,90,105`): do not create extra same-named PS and do not pre-create pooled items. `Impact` creates and destroys a GameObject per call (garbage if used per hit). `active` list is unbounded. [VERIFIED]
P10. `Fx.MeteorBurst` uses ONE color (`fx.meteorBurstColor`), size 2.5, speed 18, 24 particles, 0.8 s: too big for small enemies; there is no per-call preset. `Fx.Tracer/DefenseShot` use ONE material `catalog.tracerMaterial` (amber): enemy fire would look like friendly fire. [VERIFIED]
P11. Audio: all game audio is 2D (`spatialBlend = 0`, `NukeEffects.cs:52-53`); `NukeAudioAssets.WriteIfMissing` never overwrites an existing WAV (user replacement safe, `:36`) - keep that rule for new clips. FX flash/shake honour `EffectPreferences` only for nuke; new shake/flash must read the same strengths. [VERIFIED]
P12. `UnityEngine.Random` is used for visuals (FxRunner spread, debris/meteor spin/rotation); deterministic gameplay placement must use its own `System.Random` (see `VisualVariants.cs:8,17` and `ArtPrefabPlayTests.cs:83-97` which asserts `VisualVariants` does not consume the UnityEngine sequence; `Phase3PerformancePlayTests.cs:193` seeds `Random.InitState`). [VERIFIED]
P13. `Debris` has no despawn timer and a per-instance `Update` (`Debris.cs:87-91`): 100+ enemy drops = 100+ live FBX instances until picked. [VERIFIED]
P14. `ImpactMarker.Show(Planet planet, Meteor meteor, Vector3 localDirection, float radius, DetectionConfig cfg)` is planet-only (`ImpactMarker.cs:38-45`) and `ImpactMarkerView` pulls from `DetectionSystem.CopySoonest` (meteors, planet frame). Reuse needs `CelestialBody` + generic owner. [VERIFIED]
P15. `DetectionSystem` is Meteor-only and measures altitude above the PLANET with radars projected to the planet (`DetectionSystem.cs:116,255`, `Radar.TryGetPlanetDirection` `Radar.cs:112-134`): an asteroid-bound ship at >= 2500 m planet-altitude is detected late/never under that rule (DevNotes `:45` states this limit for meteors). [VERIFIED]
P16. Defense occlusion: no LOS test in `Turret/Laser/MissileLauncher`. [INFERRED numbers] Ground-level segment dips below the sphere by d^2/(8R): 300 m on the planet = 1.9 m; muzzle 2 m / target 1 m horizon distance = sqrt(2R*2)+sqrt(2R*1) = ~264 m (planet R=6000), ~42 m (asteroid R=150). On an asteroid every turret (range 300 m = asteroid diameter) would shoot through the rock at any ground target.
P17. `AimRig.Aim` has no pitch limits (`AimRig.cs:78-105`) - turrets can aim down at ground targets. [VERIFIED]
P18. `TurretTargetMode` ints are serialized: `Nearest=0`, `EarliestImpact=1`; "append only" (`GameConfig.cs:13-19`). `TargetSelector.Next` is a 2-state toggle (`:92-95`); `PlayerInteractor` T: nuke auto-toggle first, else turret cycle (`:42-45`). Laser/MissileLauncher have no per-building mode (hard-coded `Nearest`: `Laser.cs:100`, `MissileLauncher.cs:83`). [VERIFIED]
P19. Prefab test lists are explicit (not reflective): `ArtPrefabTests.cs:541-548` (render/pink check), `ModelPrefabChecks.AllBuildingPrefabs` (`ModelPrefabChecks.cs:144-158`, 14 prefabs = Extractor Lv1-5 + 9 kinds; NukeSilo is NOT in it), `AsteroidAssetTests.cs:190-200` (old slots). Nothing enumerates `Assets/Prefabs` or all PrefabCatalog fields. `AssertModelBuilding` (`:79-98`) demands exactly 1 root Box/Capsule collider, no primitive meshes (`AssertNoPrimitiveShapes` `:65-72`, which ALSO runs on the spaceship prefab `:113` and wire poles `:246`), emission peak <= 1.8, distinct `Shape()` per prefab, wire anchor != (0,1.5,0). [VERIFIED]
P20. `MaterialFactory.Lit` is private; `LitAt` and `Glow` are internal (same Editor assembly OK). Emission rule: peak <= 1.8 (no tonemap, bloom threshold 0.9); stylistic precedents: tracer 1.8, spark 1.8, glows 1.35-1.5 (`MaterialFactory.cs:96-183`). [VERIFIED]
P21. `Building.Break()` is the only destruction path used by meteors (`ImpactResolver.cs:30`); `Building` has no health, no `IDamageable` (`Building.cs`). [VERIFIED]
P22. Time: `SpaceshipSystem.Tick(min(deltaTime, 0.3))` (`:267`), `PlayerController` 0.05 (`:278`), `Spaceship.Step` 20 x 1/60 sub-steps max (`:29-30`), `Turret.Tick` 1 shot/tick, `Planet.Rotate(RotationSpeedDeg*Time.deltaTime)` (`Planet.cs:115`), `GameManager.AdvancePlayTime(Time.deltaTime)` (`GameManager.cs:334`), `FxRunner.Tick(Time.deltaTime)`, SettingsMenu saves/restores `Time.timeScale` (`SettingsMenu.cs:44-55`); Toast uses `unscaledTime`. [VERIFIED]
P23. Execution order table (DevNotes `:99-111`): -200 GM, -100 Planet, -50 Asteroid, -40 Ships, 0 Meteor/Wave/Extractor/Shield/Player/PlayerInteractor/FxRunner(default), 3 Transmission, 5 Detection, 10 Turret/Laser/MissileLauncher, 20 Missile, 25 NukeEffects, 30 HUD/markers/links, 100 PlanetSurface. A new Enemy tick must be before 10 (defenses read positions); invasion ship after -50 (asteroid pose current). [VERIFIED/INFERRED]
P24. `GameManager.CreateForTests(config, catalog, withWaves, withPlayer, withAsteroids)` (`:153`) gates features; `TestWorld.Create(...)` sets `planetSurface.enabled = terrain` (false by default). New autostart features (HQ, nests, director) must be gated (flag defaults OFF in tests). [VERIFIED]
P25. Number keys: `NumberFromKeys` returns 1-9,10(0),11(-),12(=),13([),14(]),15(N) (`GameInput.cs:53-66`) but `BuildController` consumes them only while the build menu is open (`BuildController.cs:84-86`); `BlocksFire = MenuOpen && Tool != None` (`:35`); R = restart (`GameManager.cs:339`) / X = ship assist toggle (`GameInput.cs:141`, `SpaceshipSystem` via `ShipInput.ToggleAssist`). [VERIFIED]
P26. Asteroids host everything: `BuildingRules.AllowedOn` always true (`BuildingRules.cs:16-19`). Wires/power are same-body only (DevNotes `:36`). Meteors that hit an asteroid destroy buildings in damageRadius but do not hurt planet life (`Meteor.cs:427-458`). [VERIFIED]

### 4.1 Cross-area facts I tripped over (for the other cartographers / the lead)

- C2 (defense stack): the T key already does two things (`PlayerInteractor.cs:42-45`: aimed NukeSilo -> `ToggleAutomatic`, else aimed Turret -> `TargetSelector.Next` 2-state toggle `TargetSelector.cs:92-95`); only `Turret` has a per-building mode (`Turret.cs:25,33`), Laser/MissileLauncher hard-code `Nearest` (`Laser.cs:100`, `MissileLauncher.cs:83`); `TurretTargetingPlayTests.cs:392` asserts the T cycle; `Turret.Tick` shoots once per tick; `AimRig` has no pitch limit; no occlusion test anywhere; `Missile` is single-target `Meteor`-typed with `Settings.visualRadius` hit sphere.
- C1 (buildings): `Building` has no health and is not `IDamageable`; destruction = `Break()` (`Building.cs:149-165`) via `ImpactResolver` only; `Building.All` is the single registry; HQ/nests/director must be gated in `CreateForTests`; `ShipBlocks` only knows the player's ship.
- B (economy): `Wallet` is a single int (`Wallet.cs:8-33`); ship cost `spaceship.buildCost` (int 250) is read at `SpaceshipSystem.cs:61,117` and `HudView.cs:1036` and pinned in 7 test files; `Debris.Collect` is the only meteor-kill credit; `GameStats.ResourcesCollected` pinned by 2 tests.
- A (time): see P22; `GameManager.PlayTime` advances by scaled `Time.deltaTime` (`GameManager.cs:334`), asteroids are analytic in `PlayTime`.
- D (terrain): ground truth = analytic sphere (`Planet.cs:12` comment; `Hitscan.CorrectForBigSphere` re-solves hits against it in double); chunks have no colliders; `PlanetSurface` order 100.
- E (HUD/input): number keys only consumed while the build menu is open (`BuildController.cs:84-86`); `BlocksFire` gating of the pistol (`PistolWeapon.cs:32`) must also cover a gather tool; E has 3 consumers with strict priority (board > pad > debris) and `consumedFrame` (`SpaceshipSystem.cs:166`); HUD marker/alert code is Meteor-typed.
- F (tests/build): `TestWorld.ResetStatics/Dispose` only know Building/Meteor/Debris/Missile (`:98-105,329-357`); prefab/material test lists are explicit; migrations end at 22; `-Mode build` rewrites `Game.unity` (the scene contains no gameplay systems, so new systems need no scene change); `ModelCombiner.Bake` can bake primitive composites (it only requires `mesh.isReadable`, true for editor-time built-in primitives [INFERRED]).

## 5. Tests touching this area (file -> what asserted -> how the 5차 change would affect it)

EditMode:
- `EditMode/SpaceshipConfigTests.cs` -> SpaceshipConfig defaults (`buildCost` 250 `:53`, > launchPadCost `:70`), partial JSON `:117`, SpaceshipMath purity, update order -40 -> Step 3 cost split touches `:53,70,117`.
- `EditMode/GameConfigMigrationTests.cs` -> chain 1..22, `buildCost` preserved (many lines `:104-740`), "new asset == code defaults" -> every new config group (invasion/fx/enemy) needs migration 23+ and updated "latest version" asserts; ship cost field change must keep migrated values.
- `EditMode/TargetSelectorTests.cs` -> `SimMeteor : ITargetCandidate` (`:21`) + Select/Next/Label semantics -> do not change `ITargetCandidate` members; `Next()` 2-state toggle changes if T becomes 3-way.
- `EditMode/ArtPrefabTests.cs` -> prefab list pink check `:541-577`, spaceship prefab no colliders, launch pad deck collider `:583+`, stored path `:918` -> add new prefabs to a new test; spaceship tests unaffected unless prefab edited.
- `EditMode/AsteroidAssetTests.cs` -> asteroid prefab = unit-scale root + visual sphere + SphereCollider (`:115`), old slots non-null (`:190`) -> unaffected if untouched; do not add enemy children to asteroid prefab.
- `EditMode/FootprintTests.cs`, `BuildToolEnumTests.cs` -> all BuildingKind pairs / enum numbers -> HQ as new BuildingKind (append only) changes counts (C1).
- `EditMode/NukeEffectsMathTests.cs`, `NukeConfigTests.cs`, `NukeTargetingTests.cs` -> nuke FX/targeting math -> unaffected unless ship-targeting added to `NukeTargeting`.

PlayMode:
- `PlayMode/SpaceshipPlayTests.cs` (24 tests: build/call/board/controls/gravity/limits/landing/bounce/gear/asteroid parking/ShipBlocks/camera/Cancel) -> only Step 3 (cost, `:85-95`) and Step 5 (death/respawn while piloting -> `Cancel`) affect it.
- `PlayMode/ShipyardPlayTests.cs` -> `PressingE_BoardsFirst_ThenUsesTheAimedShipyard_ThenPicksUpDebris...` (`:52`, wallet delta `:96` "debris +25"), game over/restart cancel (`:151-218`), `NothingCanDamageTheRiderOrTheShip` (`:281-302`: no `IDamageable` on player/ship), deck destroyed (`:305`) -> Step 3 (wallet kinds, ore from debris), Step 5 (player health: keep it out of `IDamageable` or update `:284-285` with a reason), HQ-destroyed game over must still `Cancel`.
- `PlayMode/SpaceshipScenarioPlayTests.cs` -> planet -> asteroid L1 -> back by input-only autopilot (`:153`); `Wallet.Add(1000)` `:162` -> unaffected except Step 3 wallet API; useful template for an invasion-ship autopilot test.
- `PlayMode/LaunchPadBuildPlayTests.cs`, `HudShipPanelPlayTests.cs`, `HudAllocationPlayTests.cs:238`, `Phase3PerformancePlayTests.cs:211` -> `Ships.BuildCost`/wallet usage -> Step 3.
- `PlayMode/MeteorPlayTests.cs` `DebrisPlayTests` (`:254-370`) -> kill drops 1 Debris of `debrisAmount`, falls 2000 steps, `PickingUp_AddsTheAmountToTheWallet...` (`:333-359`: `CollectNearby()` returns 25 and `Wallet.Amount` +25, `Stats.ResourcesCollected` 25) -> Step 3: Wallet becomes 2 kinds; update asserts to ore, keep semantics.
- `PlayMode/AsteroidWalkPlayTests.cs:486-540` -> debris near an asteroid falls to it, follows orbit, collectable; `:531` `ResourcesCollected == 25` -> Step 3 same.
- `PlayMode/CombatPlayTests.cs:41,103`, `LaserPlayTests.cs:127`, `MissileLauncherPlayTests.cs:231`, `DefenseEffectsPlayTests.cs:75`, `NukeWeaponPlayTests.cs:103,206`, `ShieldGeneratorPlayTests.cs` -> `Debris.All.Count == 1` after kill (0 for nuke/shield) -> keep `Debris` objects for meteor kills (do not switch to auto-credit without updating ~10 asserts).
- `PlayMode/DefenseEffectsPlayTests.cs` -> `FxRunner` child counts: 2 LineRenderers after 2 tracers (`:43`), exactly one "MuzzleFlash"/"MeteorBurst" PS and reuse (`:45,56-57,77,90,103-105`), flash follows muzzle; shared soft-particle material equals the spaceship exhaust material (`:48`) -> new FX must not break pool naming/counts/material source.
- `PlayMode/NukeEffectsPlayTests.cs`, `NukeEffectsVisualPlayTests.cs`, `NukeInteractionPlayTests.cs` -> siren/flash/shake/cloud -> unaffected if `NukeEffects` untouched.
- `PlayMode/TurretTargetingPlayTests.cs` (`:392` `PressingT_CyclesTheModeOfTheAimedTurretOnly...`), `MissileLauncherPlayTests.cs`, `LaserPlayTests.cs`, `DetectionTargetingPlayTests.cs`, `DefenseScenarioPlayTests.cs` -> Meteor-typed targeting and T cycling -> directly affected by the Meteor -> `IDefenseTarget` refactor and 3-way T (C2 lane).
- `PlayMode/AsteroidSystemsPlayTests.cs:95` (`Hitscan_HitsTheAsteroidCollider_WithTheAnalyticDistance_AndAMeteorInFrontOfItFirst`), `:169` waves spawn outside orbits -> Hitscan behavior must stay; fixing `CorrectForBigSphere` must keep this.
- `PlayMode/AsteroidBuildRulesPlayTests.cs`, `AsteroidFacilitiesPlayTests.cs` (asteroid builds cost same, move with orbit, facility shoots meteor in world coords `:252`, dome absorbs `:280`, radar zone follows `:356,467,587`) -> unaffected unless costs/targeting types change; they are the regression net for "forward base".
- `PlayMode/TestWorld.cs:98-105,329-357` -> ResetStatics/Dispose must learn new statics (enemies, ships, nests, resource caches).
- `PlayMode/ArtPrefabPlayTests.cs:62-98` -> debris variant choice, no UnityEngine.Random consumption; `ModelPrefabChecks.cs` -> building prefab checks; `FinalPerformancePlayTests.cs`, `VisualSmokePlayTests.cs`, `ArtShowcasePlayTests.cs` -> perf budgets and screenshot lists (Step 8 will add scenarios).

## 6. Numbered answers to the questions

### G1. Spaceship / SpaceshipSystem; invasion-ship reuse

G1.1 APIs: see 2.1-2.3. State enum Landed/Flying; position `DVec3`, velocity/rotation world floats; `ShipInput` -> `Step`. Player ship is created only by `SpaceshipSystem.UseShipyard` (`Instantiate(prefab)`, `go.name="Spaceship"`, `PlaceOnShipyard` -> `PlaceLanded`, `SpaceshipSystem.cs:122-130,152-156`). [VERIFIED]

G1.2 Flight model: no Rigidbody; per sub-step (<= 1/60 s): look-rate -> angular velocity lerp (`turnResponse` 9), auto-level roll, local acceleration (`forwardAccel` 70 / `strafeAccel` 45 / `verticalAccel` 55, boost x2), gravity, decel assist (60 m/s^2 on input-free axes), speed limit (150 near / 600 far, boost x3), integrate position, ground test. `Spaceship.cs:356-422`; config `GameConfig.cs:454-506`. [VERIFIED]

G1.3 Gravity handling: `FindDominant` picks the body with the smallest `|p - CenterExact| - Radius` (`Spaceship.cs:510-530`); gravity vector `-up * body.Gravity * dt` is applied only when `altitude < nearAltitude (500)` (`:360,389`); beyond 500 m nothing pulls. Velocity is stored in the world frame but, near a body, stepped in `relative = velocity - body.VelocityAt(position)` (planet: `Cross(axis*omega, r)`, `Planet.cs:119-124`; asteroid: finite difference of analytic center over 0.05 s, `Asteroid.cs:68-75`; both 0 after game over / dead planet). Planet and asteroid g are both 22 m/s^2 (`GameConfig.cs:71,390`). [VERIFIED]

G1.4 Landing detection: after integrating, `FindDominant` again; if `altitude <= GroundHeight(ground, pos)` and `dot(velocity - groundFrame, groundUp) <= 0.05` -> `TouchDown` (`:402-417`). `GroundHeight` = 0 or `shipyardDeckHeight` 1.1 if over a live `LaunchPad.Covers` (`:536-547`; `LaunchPad.cs:31-35`: +-7.5 m, local y > -1). `SpaceshipMath.Evaluate`: Ready iff tilt <= 25 and speed <= 10 (inclusive). Not ready -> bounce (`velocity = up*5 + frame`, lock 0.6 s, `BounceCount++`, toast with reason). Ready -> `Land` (`:459-477`): `SetPositionAndRotation`, `SetParent(body.transform,true)`, `State=Landed`, settle rotation target = `SurfaceRotation(up, forward)` over `settleSeconds` 0.5. [VERIFIED]

G1.5 Parenting / parking: `PlaceLanded` (`:197-214`) and `Land` parent to the body so spin/orbit carries the ship with zero per-frame cost (verified by `SpaceshipPlayTests.cs:596` 20 s on an orbiting asteroid). `TakeOff` (`:343-354`) unparents, copies `body.VelocityAt`. A landed ship's `Position` getter reads `transform.position` (`:108`). [VERIFIED]

G1.6 LaunchPad: Building with `Covers`, static `Pads` (build order), `OnRemoved -> Ships.OnShipyardRemoved -> Resettle`; root collider is a 15 x 1.1 x 15 deck box only (`ArtPrefabs.cs:80-87,326-336`). [VERIFIED]

G1.7 What an invasion ship could reuse:
- `Spaceship.Step` + a scripted pilot: technically possible (the test autopilot `SpaceshipScenarioPlayTests.cs:42-113` lands on a spinning planet deck and an orbiting asteroid with touchdown 0.2-0.4 m/s), but it drags in: the PBR model prefab (`CalibrateGear` uses mesh bounds, exhaust particles), `GameManager.Instance.Config.spaceship` (shared tuning), 1-ship assumptions (`gm.Ships.Ship`, `ShipBlocks`, HUD), no health/collider, bounce-lock logic, and `Step` sub-stepping cost. NOT recommended. [INFERRED]
- Reusable pieces: `SphereMath.SurfaceRotation/AlignRotation/SpinRotation/RaySphere/RandomUnitVector`; `CelestialBody.UpAt/GravityAt/SurfacePointBelow/Moved/VelocityAt/Nearest/All`; `Asteroid.ExactCenterAt(double)` for predicted landing points on a moving asteroid; `OrbitMath.Speed`; `DropZoneMath.SpawnDirection/FallSeconds` if an inertial straight fall is wanted for the planet; `SpaceshipMath.StepToward` (smooth gear/hatch/exhaust), `GearTarget`, `Tilt`; `TargetSelector.SecondsToImpact` for time-to-touchdown; `BuildingService.Blocker/ShipBlocks` for site clearance; `Debris.Spawn` for wreck loot; `Fx.*`. [VERIFIED APIs / INFERRED reuse]

G1.8 Minimal non-player automated descent needs (kinematic design):
 1. State machine `Descending -> Landed(unloading) -> Departing -> Done` (+ `ShotDown`).
 2. Body-local state `(Vector3 localDir, float altitude)` (like `Debris.localDir/localRadius` `Debris.cs:20-21` and `PlayerController` `upX/upY/upZ + localAlt` `:24-27`); world pose rebuilt each frame as `body.transform.TransformPoint(localDir*(R+alt))` + `SurfaceRotation(up, heading)` -> immune to planet spin (`Moved`) and asteroid orbit (no integration drift, works at 12 km from origin).
 3. Altitude profile with closed-form time-to-touchdown: cruise `vc` until `hb = (vc^2 - vt^2)/(2a)`, then `v = sqrt(vt^2 + 2a*h)`; `T(h) = (h-hb)/vc + (vc-vt)/a` for `h > hb`. Example (proposal): vc 100 m/s, a 12 m/s^2, vt 3 m/s -> hb 416 m, brake 8.1 s; from 2000 m: 23.9 s. Touchdown speed <= `landingMaxSpeed` (10) to look like the player's rule. [INFERRED]
 4. Touchdown: `SetParent(body.transform,true)`, `Fx` dust, state change; take-off: reverse profile with `a_up`, `Destroy` above `leaveAltitude`.
 5. Registry `InvasionShip.Active` + `IDefenseTarget` + `Ended` event; `Tick(dt)` public for tests; sub-step `dt` (P22).
 6. Spawn helper + `TestWorld` hooks.

G1.9 Targeting a descending ship from defenses: defenses use no physics, so no collider is required; required = `IsAlive`, `IsTargetable` (alive && Descending && detected), `TargetPosition` (world), `SecondsToImpact` (= time to touchdown), `TakeDamage(float)`, `HitRadius` (for `Missile`: `Missile.cs:144` uses `target.Settings.visualRadius + hitMargin`), `Velocity` (nuke lead prediction `NukeTargeting.cs:43-44`). Health: new config (e.g. 600 vs turret 60 dps, laser 40 dps, missile 100/3 s - proposal). A SphereCollider on the ship root is only needed for the player's pistol (`PistolWeapon.cs:56`) and would also block player shots while landed (acceptable). Shield domes are meteor-only (`Meteor.Advance:299-306`); a ship simply ignores them. Nuke: current selection needs >= `minimumTargets` (3) small/medium meteors within a 400 m blast (`NukeTargeting.cs:32,48-50`, `NukeWarhead.Vaporizes` `:19`), detonation only scans `Meteor.Active` (`NukeWarhead.cs:61-71`) -> ships need a special path (single high-value target counts as `minimumTargets`, detonation loop over `InvasionShip.Active` applying `largeDamage`-like damage). [VERIFIED code / INFERRED design]

### G2. Fx.cs, NukeEffects/NukeCloud, audio: what to reuse

G2.1 Particle/pool API: see 2.5 and 3.3. Pooled kinds: Tracer (LineRenderer, 2 points, world space, `catalog.tracerMaterial`), Spark (Prims sphere scaled down over `sparkSeconds`), MuzzleFlash (local-space PS following the muzzle), MeteorBurst (world-space PS, radial emit). Non-pooled: Impact (translucent growing sphere, `impactMaterial`, can `follow` a body). Config values: `FxConfig` (`GameConfig.cs:613-643`): tracer 0.06 s / 0.07 m, defense tracer 0.15 s / 0.35 m, flash 8 particles 0.1 s size 0.8 speed 5 color (1,0.65,0.15), burst 24 particles 0.8 s size 2.5 speed 18 color (1,0.35,0.06), spark 0.15 s size 0.5, impact 0.7 s. [VERIFIED]

G2.2 Mapping for 5차 (reuse / extend):
| Need | Reuse as is | Needs extension |
|---|---|---|
| Enemy melee hit | `Fx.Spark(point)` (pooled) | maybe tint |
| Enemy ranged shot (robot/drone) | `Fx.Tracer` / `Fx.DefenseShot(from,to,muzzle)` | separate enemy material (red/magenta): add material param in `EmitTracer` (set `Line.sharedMaterial` at pop, no alloc) + `catalog.enemyTracerMaterial` |
| Enemy death | `Fx.MeteorBurst(point, radius)` | too big/orange: add preset overload (count, size, speed, color, seconds) reading new `FxConfig` fields; keep default overload unchanged for tests |
| Nest explosion | `MeteorBurst` + `Fx.Impact(center, radius)` | larger preset; do NOT use `Fx.NukeBurst` (screen flash + shake pulses, `NukeEffects.cs:96-113`) |
| Ship landing dust / take-off | none | new pooled Kind (e.g. "Dust", `CreateParticles(Kind.Dust,"Dust",false)`): emit ring on tangent plane; config in `FxConfig`; or reuse `Fx.Impact` with `follow = body.transform` (orange, unpooled) |
| Ship exhaust | `ShipExhaust.mat` soft additive via `FxRunner.particleMaterial`; or copy the `ArtPrefabs.AddExhaust` recipe (`:415-469`) onto the primitive ship prefab | |
| Invasion alert sound | nuke siren must not be reused (it is the nuke-warning signal, `NukeEffects.cs:64-71`) | new WAV via a `NukeAudioAssets`-style generator + `PrefabCatalog` slot + a small 2D AudioSource component |
| Big dust plume | `NukeCloud.Init(cfg,mat,lineMat)` is public: a scaled-down `NukeFxConfig` instance + own driver would work | `NukeEffects` ages clouds only for its own list |

G2.3 Material / color sources: `PrefabCatalog` materials (`tracerMaterial` amber peak 1.8, `sparkMaterial` orange 1.8, `impactMaterial` translucent orange, `nukeCloudMaterial` custom shader, `starMaterial`); particle base material = spaceship exhaust additive soft-dot material (`Fx.cs:86-88`); colors in `FxConfig`/`NukeFxConfig` (`NukeFxConfig.cs:9-21`). Tint of Building highlight via `MaterialPropertyBlock` `_EmissionColor` (`Building.cs:183-201`), FX impact via property block (`Fx.cs:288-293`). [VERIFIED]

G2.4 Audio: `NukeEffects.Init` (`:48-54`): `siren` (loop, 2D, volume `sirenVolume` .45, clip from `catalog.nukeSiren`) and `boom` (`PlayOneShot(clip, explosionVolume * attenuation)`); play logic is driven by `Tick` pulses with distance delay `min(8, d/340)`. Clips are generated by `NukeAudioAssets.WriteIfMissing(path, NukeFxConfig, siren)` (22050 Hz mono PCM16, seeded noise) into `Assets/Audio` at `-Mode build` and assigned in `NukeAudioAssets.Build` (`:13-31`). No SFX for pistol/turret/UI exist. Spec does not require audio except the invasion alert HUD; any new sound should follow this recipe and stay optional. [VERIFIED]

### G3. Asteroid hosting buildings / forward-base / outpost raid

G3.1 Placement rule: `BuildingRules.AllowedOn` returns true for every kind/body (`BuildingRules.cs:16-19`); `BuildingService.Evaluate` ray-picks the nearest body with `CelestialBody.RaycastNearest` and the building becomes a child of that body (`BuildingService.cs:71-77,196`); spacing = footprint radii sum + 1 m gap, only same-body buildings, plus a landed player ship (8.7 m) (`:138-175`). Costs equal planet costs (`AsteroidBuildRulesPlayTests.cs:39`). Extractor on asteroid = 0.5x planet output regardless of life (`GameConfig.cs:408`). Radar on asteroid contributes to planet detection through the planet-surface point below it (`Radar.cs:112-134`). Wires only same-body; transmitter/receiver bridge bodies. [VERIFIED]

G3.2 Asteroid surface: `AsteroidSphere.asset` mesh (256 x 128 segments, centimeter-accurate), `Surface` child scaled to diameter, ONE `SphereCollider` radius R, no chunks (`PrefabFactory.cs:127-143`, `Asteroid.cs:101-125`). Ground height = analytic R. [VERIFIED]

G3.3 Orbits: low `altitude 2500, period 1200 s, incl 25 deg` (3 asteroids at phase 0/120/240) -> orbit radius 8500 m, speed 44.5 m/s; high `altitude 6000, period 2400 s, incl 65, node 90` (2 asteroids at 0/180) -> 12000 m, 31.4 m/s (`GameConfig.cs:392-405`; speeds computed [INFERRED]). Position is the analytic function of `gm.PlayTime` (`Asteroid.cs:128-155`), no spin. Geometry: circumference 942 m, area 282,743 m^2 [INFERRED]. The asteroid moves 0.74 m per 60-fps frame (44.5/60) [INFERRED arithmetic]; at 64x it would be ~47 m per frame unless Unity's Maximum Allowed Timestep (0.333 s) clamps `Time.deltaTime` first (A-lane question) [INFERRED].

G3.4 Forward-base implications: (a) the player's ship needs to land there; flight planet->L1 measured ~19 s + landing ~22 s (`Docs/Phase3Log.md:80-82`); (b) turret range 300 m covers the whole asteroid (see P16), so occlusion is needed to avoid shooting through the rock; (c) eye horizon ~22 m; enemies beyond ~40 m are invisible to the player; (d) a raid must pick landing points that clear buildings (`Blocker`) and the parked player ship (`ShipBlocks`); on a 150 m sphere a 25 m landing radius is 9.5 deg of arc, dense bases leave little room -> need fallback tries/other body; (e) enemies move in body-local great circles (R+alt is small: `angle = speed*dt/(R+alt)` `PlayerController.cs:335`), max arc to anywhere 471 m (78 s at 6 m/s); (f) buildings/enemies parented to the asteroid follow its orbit for free, un-parented ones need the `Moved` pattern; (g) meteors still hit asteroid buildings (`Meteor.cs:427-458`). [VERIFIED/INFERRED]

G3.5 What an outpost raid needs: landing clearance logic; body-local ground AI (PlayerController pattern); flying enemies = same with fixed `localAlt`; weighting of body choice by `Building.All` per `Body`; radar detection redefined per target body (P15); marker generalization (P14); per-asteroid `InvasionShip` approach in the asteroid frame; nests planet-only (spec). Tests to copy: `AsteroidFacilitiesPlayTests.cs` (world setup `TestWorld.Create(asteroids:true)`, `SetSky`, `StepFrame`). [INFERRED]

### G4. Meteor debris and kill rewards

G4.1 Only reward: `Debris.Spawn(transform.position, Settings.debrisAmount)` in `Meteor.ShootDown(fragments:true)` (`Meteor.cs:394`); `debrisAmount` 15/55/200 (`GameConfig.cs:189-191`); no reward for impact, shield absorb, asteroid impact, nuke `Vaporize` (`Meteor.cs:359-369,427-458,379-382`). [VERIFIED]

G4.2 Pick-up vs auto-credit: picked up manually with E, only `Landed` debris within `player.pickupRadius` 5 m, all at once; HUD prompt shows count amount; `Stats.ResourcesCollected` accumulates (`PlayerInteractor.cs:95-136`, `HudView.cs:1051-1060`, `GameManager.cs:40`). `Debris.Collect(Wallet)` is the single credit point (`Debris.cs:113-121`). Debris falls from the kill point to the NEAREST body, so asteroid-hosted turrets drop ore on the asteroid. [VERIFIED]

G4.3 Mapping to Step 3 "debris = ore": minimal change = `Debris.Collect` credits ore (`wallet.Add...` -> ore API), `CollectNearby` toast/stat names, HUD prompt text, `MeteorConfig.debrisAmount` rebalanced for the ore economy (tests read it dynamically: `MeteorPlayTests.cs:271`). Keep physical drop + E pickup (10+ tests count `Debris.All`, see section 5). If auto-credit is wanted later (enemy drops), add an `autoCollect` flag on `Debris.Spawn` rather than removing the objects. Enemy "소량 광석 드롭" can call `Debris.Spawn(pos, amount)` unchanged (works with `Nearest` body, lands immediately at `rest height 0.25`). With `wave.waveInterval` 40 -> 300 s (`GameConfig.cs:142`, ticked in `WaveManager.Tick` `:52-64`) meteor debris arrives ~7.5x less often, so rebalancing `debrisAmount` (15/55/200) belongs to the Step 3 cost table. HUD text sites to rename: `PlayerInteractor.cs:133` toast "자원 +N", `HudView.cs:1057` "[E] 파편 줍기  (+N)"; GameStats name `ResourcesCollected` is pinned by `MeteorPlayTests.cs:352` and `AsteroidWalkPlayTests.cs:531`. [INFERRED]

### G5. Procedural primitive visuals

G5.1 Existing ways: (1) pre-art prefab builders from `Prims.Create` (git `5fc59da`): root GameObject + gameplay component + several `Prims.Create` children (scale = diameter for sphere/cube, cylinder y = height/2) + `PrefabFactory.NewChild(root,"WireAnchor"/"Muzzle"...)` sockets + ONE root `CapsuleCollider`/`BoxCollider` + `SetRef(component,"field",obj)` serialized wiring, saved by `PrefabUtility.SaveAsPrefabAsset`; (2) still-live primitive builders: `BuildImpactMarker` (`PrefabFactory.cs:90-123`), `BuildAsteroid` (`:127-143`), `FxRunner` runtime primitives (`Fx.cs:218,251`); (3) materials: `MaterialFactory.LitAt/Glow`: matte URP Lit (no specular/reflection), base color + HDR emission with `Glow(hue, peak)`; (4) `VisualVariants` picks one of N child variants at `Awake` with a private `System.Random` and random rotation; (5) `StarField` procedural single-mesh with seeded `System.Random` and `SphereMath.RandomUnitVector`; (6) `ModelCombiner.Bake` merges all primitive renderers per material into `Combined_*` meshes (original renderers disabled) - reduces draw calls (buildings: 15k -> manageable). [VERIFIED]

G5.2 Recommended pattern for temp enemy/nest/tree/ore/HQ/invasion-ship/gather-tool visuals:
 - New Editor file (e.g. `Editor/Phase5Prefabs.cs`) with one `BuildXxx(materials)` per object + new material set (`PrimMaterials.EnsureAll()` using `MaterialFactory.LitAt("Assets/Materials/P5_*.mat", ...)`), called from `PrefabFactory.Populate` after the existing entries; each saved as its own prefab (`Save(root,"Enemy_Spider")`) and registered in NEW `PrefabCatalog` fields under a `[Header("5차 임시 도형")]` (append-only; names in Korean tooltips like existing).
 - Root: gameplay component + ONE collider (capsule for creatures, sphere for ship/nest; none for flyers if only math hit-tests are used) + named child sockets (`Socket_Muzzle`, `Socket_Anchor`) so the later FBX swap only replaces the visual child (same convention as ArtPrefabs: root > `Visual` > model).
 - Colors: matte base + emission by faction: natives = organic green/amber, invaders = red/magenta (distinct from existing hues: meteors orange-red, extractors Lv1-5 green/cyan/blue/violet/gold, missile orange, laser teal, shield blue, radar lime, pylon magenta, transmitter lemon, receiver rose - `MaterialFactory.cs:51-58,117-177`), peak <= 1.5 (rule <= 1.8).
 - Add `Capsule` to `Prims` (currently only Sphere/Cube/Cylinder `Prims.cs:11-17`) - tiny change, extend `ModelPrefabChecks.AssertNoPrimitiveShapes` name list only if a building uses it.
 - For instanced trees/ore (Step 4) bake the primitive composition into ONE shared mesh asset + material(s) (`ModelCombiner`-style `CombineMeshes`, saved under `Assets/Meshes` or `Assets/Art/Combined`), expose `Mesh`/`Material` pair fields in the catalog; GameObject prefab (for pistol/gather hit tests and for later model swap) separate.
 - `ModelCombiner.Bake(root, new Transform[0])` on each enemy prefab; no animation needed (spec).
 - Variants (spiders colors/sizes): `VisualVariants` or per-spawn `MaterialPropertyBlock`.
 - HQ = Building: append `BuildingKind` + `PrefabCatalog.GetBuildingPrefab` case + `FootprintConfig` radius; its test exposure: keep out of `AllBuildingPrefabs`/`AssertModelBuilding` or give them an explicit primitive exception (document in Phase5Log). Provide a `Socket_Power` child (wire anchor) via `NewChild`.
 [INFERRED recommendation based on VERIFIED patterns]

### G6. Colliders / physics layers / queries

G6.1 Layers: none custom (only Default, TransparentFX, Ignore Raycast, Water, UI; `TagManager.asset`). All queries `~0`; matrix all-collide. No `LayerMask` in code (grep). [VERIFIED]

G6.2 Colliders table:
| Object | Collider | Source |
|---|---|---|
| Planet | one SphereCollider R=6000 child "Collision"; chunks none | `Planet.cs:67-72` |
| Asteroid | one SphereCollider R=150 child "Collision" | `PrefabFactory.cs:135-138`, `Asteroid.cs:114-118` |
| Building (all kinds) | exactly one root Box/Capsule (deck box for LaunchPad) | `ArtPrefabs.cs:55-87,148-336`, `ModelPrefabChecks.cs:79-98` |
| WirePole | root box | `ArtPrefabs.cs:313` |
| Meteor | SphereCollider r=0.5 on root; root scale = diameter | `ArtPrefabs.cs:551-552`, `Meteor.cs:214` |
| Player | CapsuleCollider r 0.4 h 1.8 (disabled while riding) | `ArtPrefabs.cs:486-490`, `PlayerController.cs:241` |
| Spaceship, Debris, Missile, NukeMissile, shield dome, ImpactMarker, FX | none | `ArtPrefabs.cs:384-408,521-568`, `ModelPrefabChecks.cs:106-114` (spaceship: no Collider/Rigidbody) |

G6.3 Physics queries in use - COMPLETE list (grep of `Assets/Scripts/Runtime` for `Hitscan.Cast|Physics.(Raycast|Overlap|SphereCast|CapsuleCast|ComputePenetration|CheckSphere)`): (1) `Hitscan.Cast` -> `Physics.RaycastNonAlloc(ray, Buffer[64], range, ~0, Ignore)` after `Physics.SyncTransforms()` (`Hitscan.cs:11-32`), called from `PistolWeapon.cs:50`, `PlayerInteractor.cs:91` (aimed building), `BuildController.cs:285` (wire tool aimed building), `HudView.cs:1238` (wire preview); (2) `PlayerCameraRig.cs:106` `SphereCastNonAlloc` filtered to CelestialBody/Building (`:113`); (3) `PlayerController.cs:396,404` `OverlapCapsuleNonAlloc` + `ComputePenetration` filtered to Building (`:402`). There are NO physics queries in Turret/Laser/MissileLauncher/Missile/NukeTargeting/NukeWarhead/Radar/ShieldGenerator/ImpactResolver: targets come from `Meteor.Active` and damage/hit tests are math (`Turret.cs:99-144`, `Laser.cs:100-138`, `Missile.cs:122-165`, `Meteor.cs:299-306`). Aimed-building lookups (`PlayerInteractor.FindAimedBuilding`) take the NEAREST collider of any kind, so an enemy/tree collider in front of a building hides it from E/U/X-style building interaction (acceptable occlusion, but remember it for demolition/repair tests). [VERIFIED]

G6.4 Consequences for 5차:
 - Enemies need hit detection only for the pistol and gather-tool ray: one capsule/sphere collider + `IDamageable` via `GetComponentInParent` is enough; facilities need none.
 - Do not parent hostile colliders under a body (P6) or fix `Hitscan.CorrectForBigSphere` (condition to apply only when the hit collider is the body's own sphere collider, e.g. `hit.collider is SphereCollider && hit.collider.transform.parent == body.transform` or an `ICelestialCollision` marker) and `ClampToWorld` (require `GetComponentInParent<Enemy/...>() == null`).
 - Instanced trees/ore have no colliders: gather/obstacle queries must be analytic (ray-vs-sphere/capsule per streamed cell) and compared against the nearest `Hitscan` hit for occlusion.
 - Step 6 obstacle queries: analytic over `Building.All` (same body, `FootprintRadius` is a conservative base-circle: `FootprintConfig` comment `GameConfig.cs:558-562`), nests list, landed ships, HQ (a Building), resource field cells, other enemies; this mirrors `BuildingService.Blocker` (`:156-175`) and avoids per-enemy `GetComponentInParent`. Physics alternative: `Physics.OverlapSphereNonAlloc` + `GetComponentInParent<Building>` filter like `PlayerController.cs:396-404` (pays SyncTransforms + per-hit GetComponent cost).
 - Performance reference: moving 240 un-parented sphere colliders by transform each frame = +0.52 ms/frame (DevNotes `:169`).
 - A movable collider must be moved before `Physics.SyncTransforms()` consumers run; `Hitscan.Cast` syncs itself each call.

### G7. Meteor structure vs hostile flyer

G7.1 Table (Meteor -> what an invasion ship needs):
| Meteor feature | Where | Invasion ship |
|---|---|---|
| Spawn by `WaveManager.SpawnMeteorAt` -> `Instantiate(prefab,pos,Random.rotation)` -> `Init(size, gm)`; `Init` hard-wires `planet = gm.Planet`, `config.GetMeteor(size)` | `WaveManager.cs:143-158`, `Meteor.cs:205-222` | director spawns `Instantiate(catalog.invasionShipPrefab)` -> `Init(body, localDir, cfg)`; any body |
| Straight analytic fall to planet center; state `(fallDirection, double fallDistance)`, rebuilt each frame; teleport detection `IsFallStateStale` | `Meteor.cs:57-68,245-248,321-326` | body-local `(localDir, altitude)`, no teleport detection needed |
| Contact: planet, asteroid (`Asteroid.TryIntercept`), shield (`ShieldGenerator.Intercept`) | `Meteor.cs:281-319` | none (lands at chosen point) |
| Health/Damage/`ShootDown` -> Fx, Debris, Stats, `Ended` | `Meteor.cs:347-398,460-478` | same pattern with own stats/event |
| Registry `Meteor.Active`; detection cache fields on the Meteor (`internal` epoch/cache) | `Meteor.cs:45,111-114` | `InvasionShip.Active`; new detection path |
| `ITargetCandidate`: `IsTargetable = IsAlive && IsDetected`, `SecondsToImpact` via `TargetSelector.SecondsToImpact` | `Meteor.cs:86,174-182` | alive && Descending (&& detected); time to touchdown |
| Markers: `HudView` + `ImpactMarkerView` (planet) | `ImpactMarkerView.cs`, `ImpactMarker.cs:38` | generalized marker for landing site |
Decision: separate class, do not subclass/reuse Meteor (sealed, hard-wired planet and `MeteorSize`). Share only via new `IDefenseTarget`. [INFERRED from VERIFIED structure]

### G8. Recommended designs and risks (see also section 7)

G8.1 Invasion ship (descent/landing/takeoff): kinematic body-local design in 7.1.
G8.2 Enemy visuals via primitives: pattern in G5.2.
G8.3 FX reuse: table G2.2; keep `Fx` static API source-compatible, add overloads.
G8.4 Systems that must exist before Step 7 can be tested (dependency order): (1) Step 3 wallet kinds + ore `Debris` (drops need a target currency); (2) Step 5 building health + HQ + player health (enemy targets/fallback "본부", game-over rules; keep `IDamageable` semantics decided); (3) Step 6 `BodyMover` (ground great-circle + flyer) with analytic obstacle queries; (4) Step 4 resource-field obstacle query API (can be stubbed with an interface returning none); (5) `IDefenseTarget` + unified registry + Turret/Laser/Missile/Nuke refactor (C2); (6) `TestWorld` helpers + statics reset + feature flags in `CreateForTests`; (7) Fx presets/materials + prefabs/catalog slots + migration; (8) HUD hooks (E): alert line + marker; (9) Step 1 time scale (sub-stepping) for Step 8 long simulation. Without (5) the "defenses attack enemies" and "descending ship shot down" tests cannot be written.

## 7. Recommended design, risks, files to modify

### 7.1 Design: `InvasionShip` (new, `Runtime/Invasion/InvasionShip.cs`)
- `[DefaultExecutionOrder(-30)]`-style order between Ships (-40) and 0; or driven by a director tick. Body-local state; `Advance(float dt)` public (tests), `Update` calls it with sub-steps `dt <= 0.05`.
- Fields from new `GameConfig.invasion`: health, spawnAltitude, cruise speed, brake decel, touchdown speed, unload count/interval, dwell seconds, take-off accel, leave altitude, landing radius, troop ring radius, detection params. Add migration 23+ (and update "latest version" asserts).
- Landing site: pick body by weight `count(Building.All where Body==b)`, anchor = random building of that body, bearing/arc distance, accept if `BuildingService.Blocker(body, p, shipRadius+ring, null)==null` and not blocked by the player's parked ship; 16 attempts then fallback.
- Predicted marker: local direction is fixed for the body frame (co-moving), so the marker is stable; time-to-touchdown closed form.
- On touchdown: `SetParent(body.transform, true)`, `Fx` dust, register as landed obstacle (radius), start unloading (spawn enemies on a ring; skip ring points blocked by buildings).
- Statics: `InvasionShip.Active` (OnEnable/OnDisable + ResetStatics), `Ended` event (like `Meteor.Ended`), counters in `GameStats`.
- Prefab: primitives (disc/ellipsoid hull from Sphere scaled flat, 3 cylinder legs, glowing underside), root SphereCollider, `Socket_Troop` children, catalog slot `invasionShipPrefab`.
- Targeting: implement `IDefenseTarget` (below). Not shield-interactive (decision), not meteor-damaged (decision).
- Alternatives considered: (a) drive `Spaceship.Step` with an autopilot - rejected (coupling, cost, tuning); (b) inertial straight fall like meteors using `DropZoneMath.SpawnDirection` - works on the planet (spin compensation) but misses a moving asteroid unless aimed at `ExactCenterAt(t+T)`; body-local is simpler and identical for both.

### 7.2 Design: unified defense target (C2 owns details; these are G-lane hooks)
- New `public interface IDefenseTarget : ITargetCandidate, IDamageable { DefenseTargetKind Kind {get;} float HitRadius {get;} Vector3 Velocity {get;} }`; `Meteor` implements (`HitRadius=Settings.visualRadius`, `Velocity=FallVelocity`). Do NOT edit `ITargetCandidate` (test double).
- Registry `DefenseTargets.All` (`List<IDefenseTarget>`, add/remove in OnEnable/OnDisable of Meteor/Enemy/InvasionShip/Nest) feeding `TargetSelector.Select<IDefenseTarget>`; ground targets filtered by occlusion `TransmissionMath.IsBlockedBySphere(muzzle, target+lift, body.CenterExact, body.Radius - eps)` (needs target body; Enemy knows it).
- Replace `Meteor target` with `IDefenseTarget` in Turret/Laser/MissileLauncher/Missile (hit radius via `HitRadius`); nuke gets a ship path.

### 7.3 Design: enemies' physical representation (hand-off to Step 6/7 owners)
- Un-parented, body-local `(upDir, alt, rot)` + `Moved` subscription exactly like `PlayerController` (`CaptureLocal/ApplyLocal/OnBodyMoved`), single capsule collider, `IDamageable`; central `EnemySystem` tick (order 1..9) with sub-stepping; pooled instances optional; `Enemy.All` registry.
- Never parent colliders under the body unless P6 fixed.

### 7.4 FX / audio additions
- `FxConfig` new fields (append) for burst presets/dust/enemy tracer; `FxRunner` overloads: `Burst(point, radius, preset)`, `Tracer(from,to,material)`, `Dust(center, up, radius)`; counters for tests; no pre-warm; cap concurrent bursts (e.g. 64).
- Prefer `Time.unscaledDeltaTime`? Decision for lead: at 64x scaled FX last <1 frame; either age FX on unscaled time (game feel) or accept.
- Audio (optional): `Editor/Phase5AudioAssets.cs` mirroring `NukeAudioAssets` (write-if-missing WAV, catalog slot) + runtime `AlertAudio` 2D source; read `EffectPreferences` volume if relevant.

### 7.5 Risks (ranked)
R1 Meteor-typed defense stack refactor touches 8 runtime files + ~12 test files (C2).
R2 Hitscan/camera body-parent trap (P6) - silent wrong hit points.
R3 IDamageable semantics: friendly fire from pistol if buildings/player implement it; `ShipyardPlayTests.cs:284-286`.
R4 No occlusion on defenses (P16) - visible bug on asteroids.
R5 Time-scale: clamps/one-shot-per-tick (P22) break Step 1/8 expectations.
R6 Static-registry leaks across tests (`TestWorld`), un-parented objects (flying ships, drones).
R7 `DefenseEffectsPlayTests` FX count asserts vs new FX pools.
R8 Debris pile-up (100+ enemy drops; per-object Update, no timer).
R9 Prefab/material test lists explicit - new objects silently untested unless added; primitive ban for buildings (HQ).
R10 Detection redefinition for invasions (planet-only, meteor-only `DetectionSystem`).
R11 Performance: 100 enemies x (collider + renderers) + 50 buildings; bake meshes; budget reference baseline 0.811 ms avg / GC ~506 B per frame (Phase4Log `:49`, editor, 1280x720).
R12 Config/migration: next schema step is 23 (`GameConfigMigrations.cs` last = 22); tests assert "new asset == code defaults".

### 7.6 Files to modify / add (G-lane view)
Runtime modify: `Game/Fx.cs`, `Config/GameConfig.cs` (FxConfig + new groups), `Config/PrefabCatalog.cs` (+slots + `GetBuildingPrefab` for HQ), `Meteors/Debris.cs` (ore credit, optional auto-collect), `Meteors/Meteor.cs` (implement `IDefenseTarget`), `Buildings/Turret.cs`, `Laser.cs`, `MissileLauncher.cs`, `Missile.cs`, `NukeSilo.cs`/`Core/NukeTargeting.cs`/`Buildings/NukeWarhead.cs`, `Player/Hitscan.cs` (P6), `Player/PlayerCameraRig.cs` (P6), `Player/PlayerInteractor.cs` (ore toast/T cycle), `UI/ImpactMarker.cs` + `ImpactMarkerView.cs` (body-generic), `UI/HudView.cs` (prompt text), `Game/Prims.cs` (+Capsule), `Game/GameManager.cs` (create systems, gate flags, `CreateForTests` params, `Stats`), `Buildings/BuildingService.cs` (landed invasion ship blocks placement).
Runtime add: `Invasion/InvasionShip.cs`, `Invasion/InvasionDirector.cs` (or in C/E lane), `Game/DefenseTargets.cs` (`IDefenseTarget`, registry), enemy/nest classes (Step 7 owner).
Editor modify: `PrefabFactory.cs` (Populate), `MaterialFactory.cs` (materials, optional), `GameConfigMigrations.cs` (23+), `PrototypeBuilder.cs` (only if new asset creation steps). Editor add: `Phase5Prefabs.cs` (primitive builders), optional `Phase5AudioAssets.cs`.
Tests modify: `TestWorld.cs` (ResetStatics/Dispose/spawn helpers), `ShipyardPlayTests.cs:284-286` (only if player gets `IDamageable`), `TargetSelectorTests`/`TurretTargetingPlayTests` (T 3-way), `MeteorPlayTests.cs`/`AsteroidWalkPlayTests.cs` (ore), `SpaceshipPlayTests.cs`/`ShipyardPlayTests.cs`/`HudShipPanelPlayTests.cs` (ship cost kinds), `ArtPrefabTests.cs` (+new prefab checks), `GameConfigMigrationTests.cs`. Add: `Phase5PrefabTests` (EditMode), `InvasionShipPlayTests`, `FxPresetPlayTests`.
Docs: `Docs/Phase5Log.md` entries for each updated existing test (reason), "정한 방식" entries for ship profile, landing site rule, drop rule, occlusion rule.
