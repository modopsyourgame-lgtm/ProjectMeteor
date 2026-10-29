## TL;DR

Area C2 = defense targeting stack. All paths are repo-relative to `C:\Unity\ProjectMeteor`. Tags: [VERIFIED] = I read those lines, [INFERRED] = reasoning or engine behaviour I could not run.

1. The stack is Meteor-typed everywhere, but half-abstracted already: `ITargetCandidate { IsTargetable, TargetPosition, SecondsToImpact }` (`Assets/Scripts/Runtime/Core/TargetSelector.cs:9-22`) and `IDamageable { IsAlive, TakeDamage }` (`Assets/Scripts/Runtime/Game/IDamageable.cs:4-8`) exist; `Meteor : MonoBehaviour, IDamageable, ITargetCandidate` (`Meteor.cs:42`). `TargetSelector.Select<T>` is generic, stateless, re-selects every Tick (`TargetSelector.cs:54-89`). [VERIFIED]
2. Exhaustive Meteor-typed runtime sites: `Turret.cs:20,80,99`; `Laser.cs:25-26,50,98-101`; `MissileLauncher.cs:21,41,83`; `Missile.cs:23,38,65,144`; `NukeTargeting.cs:17,26-44`; `NukeWarhead.cs:57-73`; `DetectionSystem.cs` (Detected/CopySoonest/IsDetected/DetectionAltitudeFor/Evaluate); `HudView.cs:104-123,147,837-902`; `ImpactMarker.cs:20,38`; `ImpactMarkerView.cs:16,51`; `ShieldGenerator.cs:185,222` (meteor-only by design, leave). Only `HudView` reads `Turret/Laser/MissileLauncher.Target` (6 sites: `:478,502,514,631,642,651`). [VERIFIED]
3. SPEC CONFLICT: the code's default meteor rule is NEAREST for all three defenses (`Turret.cs:25`, `GameConfig.cs:224`; `Laser.cs:100` and `MissileLauncher.cs:83` hard-wired Nearest). "Soonest to hit the surface" (`TurretTargetMode.EarliestImpact`) exists only as the Turret's optional T-toggle. Laser/MissileLauncher have NO mode and a test pins that (`DefenseBuildPlayTests.cs:289-315`).
4. KEY TRICK [INFERRED, follows from pinned tests]: enemies return `SecondsToImpact = +inf`; existing `EarliestImpact` over a mixed list already == "운석 우선" (meteors first by soonest impact, enemies by distance after), existing `Nearest` == "가장 가까운 것". Only "적 우선" needs a new comparator. Recommend appending `EnemyFirst = 2` to `TurretTargetMode` (stored as int; `Nearest=0`, `EarliestImpact=1` pinned at `GameConfigMigrationTests.cs:639-640`). Landed/taking-off ships MUST return +inf (0 would rank first).
5. T key exists only in `PlayerInteractor.cs:41-45` (NukeSilo auto toggle first, else `CycleAimedTurretMode`). Aimed building = `Hitscan` ray, `interactRange` 14 m (`PlayerInteractor.cs:33,89-93`). There is NO save game (only flash/shake `PlayerPrefs`, `EffectPreferences.cs:24-37`) -> priority is per-instance runtime state initialised from GameConfig (`Turret.Awake` `Turret.cs:59-64`).
6. HUD traps: defense target panel is already full (6 lines in 540x188, `HudLayout.cs:79-86`); aimed-panel cache key must include the mode for Laser/Missile or T will not refresh the text (`HudView.cs:628-657`); width/height assertions at `VisualSmokePlayTests.cs:263-268`.
7. Test churn: 24 defense/detection test files = 238 test attributes (162 `[Test]/[UnityTest]`), 257 lines mention `Meteor`. `Meteor : ICombatTarget` (new, extends `ITargetCandidate` + `IDamageable`) is source-compatible for all of them IF: (a) `ITargetCandidate` gets no new member (`TargetSelectorTests.cs:21` `SimMeteor`), (b) `Turret/Laser/MissileLauncher/Missile.Target` stay `Meteor`-typed (retyping breaks ~9 test lines in 3 files and adds a CS0252 warning at `DetectionTargetingPlayTests.cs:439`), (c) Meteor-typed overloads of DetectionSystem/HudView/ImpactMarker stay. Existing tests that MUST change for the 3-mode T cycle: 3 (`TargetSelectorTests.ModeTexts_AndTheCycle_AreFixed`, `TurretTargetingPlayTests.PressingT_...`, `DefenseBuildPlayTests.MissileLauncherAndLaser_AlwaysPickTheNearestMeteor_...`).
8. Pistol: `Hitscan.Cast` (RaycastNonAlloc, mask `~0`, closest hit, buffer 64) + `GetComponentInParent<IDamageable>()` (`PistolWeapon.cs:50-57`) damages ANY `IDamageable` with a collider; only Meteor today. Enemies with `IDamageable` + collider need zero pistol code. Do NOT make `Building` an `IDamageable` (friendly fire).
9. Numbers: meteor HP 25/120/400; turret 5 dmg x 12/s = 60 dps, range 300; laser 40 dps, range 600; missile 100 dmg / 3 s, range 1500; nuke 400 m blast, small/medium vaporized, large -300 (floor 1), range 3000, min 3 targets; pistol 10 x 5/s = 50 dps, range 400 (`GameConfig.cs:131-136,173-194,215-263,266-290`).
10. Rewards: no wallet reward on kill; `Meteor.ShootDown(true)` spawns `Debris` (15/55/200) at the kill point (`Meteor.cs:391-396`); player picks up with E within 5 m (`PlayerInteractor.cs:111-136` -> `Debris.Collect` `Debris.cs:113-121`). `Vaporize`/shield/impact never drop debris. `Debris.All` is unbounded and scanned every frame (`PlayerInteractor.cs:95-108`).
11. Time-step: Turret fires at most ONE shot per Tick (`Turret.cs:110-118`) -> effective rate = min(12/s, 1/dt): 7.5/s at 8x@60fps, 0.94/s at 64x. Laser damage is linear in dt; Missile hit test, Shield intercept and Meteor.Advance are swept (safe). `Maximum Allowed Timestep` = 0.3333 s (`ProjectSettings/TimeManager.asset`) may clamp `Time.deltaTime` at high timeScale [INFERRED, verify in Editor].
12. Radar/detection is planet-centric altitude rule: detected iff meteor altitude <= min(500 + sum(1000 x eff over radars whose 1500 m arc zone contains the predicted impact point), 7500) (`DetectionSystem.cs:261-287`, `DetectionMath.cs`). Ships can reuse it (same numbers) but asteroid landings need a body-local variant (known limitation, DevNotes line 45). Marker kinds: HUD diamond+label (`HudView.cs:837-902`) and world ring+pillar (`ImpactMarkerView.cs:38-60`); both read `DetectionSystem.CopySoonest(List<Meteor>, max)`.

---

## 1. Inventory

Source sizes in lines. Everything under `Assets/Scripts/`.

### 1.1 Runtime files in this lane

| File | Lines | Role |
|---|---|---|
| `Runtime/Meteors/Meteor.cs` | 480 | Falling meteor: state, static `Active`, `Ended` event, health/TakeDamage/Vaporize/AbsorbedByShield, `Advance` (swept contact vs asteroid, shield domes, planet), `Impact`, `ImpactAsteroid`, `ShootDown` (debris). `sealed`. |
| `Runtime/Meteors/WaveManager.cs` | 160 | Wave timer + spawn queue; `SpawnMeteorAt` is the only meteor creation point. |
| `Runtime/Meteors/DetectionSystem.cs` | 289 | Radar snapshot, per-meteor detected flag (epoch cache), sorted list for markers. `[DefaultExecutionOrder(5)]`. |
| `Runtime/Meteors/DropZone.cs`, `Runtime/Core/DropZoneMath.cs` | 82 / 186 | Impact-zone sampling (not targeting). |
| `Runtime/Meteors/ImpactResolver.cs` | 40 | Meteor impact -> `Building.Break()` within damage radius + `Planet.ApplyDamage`. |
| `Runtime/Meteors/Debris.cs` | 123 | Falling/landed pickup; `Collect(Wallet)`. |
| `Runtime/Core/TargetSelector.cs` | 103 | `ITargetCandidate`, `TargetSelector` (Select/IsEligible/SecondsToImpact/Next/Label). |
| `Runtime/Core/DetectionMath.cs` | 126 | Pure detection math. |
| `Runtime/Core/NukeTargeting.cs` | 142 | Cluster search (`TrySelect`, `LargestCluster`, `Inside`, `InterceptSeconds`). |
| `Runtime/Core/ShieldMath.cs`, `ShieldModel.cs` | - | `SegmentSphereEntry` (shared by Missile hit + Shield + Asteroid); shield HP rule. |
| `Runtime/Buildings/Turret.cs` | 147 | Auto MG. Order 10. |
| `Runtime/Buildings/Laser.cs` | 157 | Beam + power reservation. Order 10. |
| `Runtime/Buildings/MissileLauncher.cs` | 146 | Reload + spawn `Missile`. Order 10. |
| `Runtime/Buildings/Missile.cs` | 204 | Pure-pursuit missile + point-flight mode for nuke. Order 20. |
| `Runtime/Buildings/NukeSilo.cs` | 168 | State machine Idle/Warning/Launching/Reloading. Order 10. |
| `Runtime/Buildings/NukeWarhead.cs` | 75 | Guidance policy + `Detonate`. |
| `Runtime/Buildings/ShieldGenerator.cs` | 274 | Dome; `Intercept(Meteor,...)` called from `Meteor.Advance`. |
| `Runtime/Buildings/Radar.cs` | 156 | Radar building: static `Radars`, `Version`, `TryGetPlanetDirection`. |
| `Runtime/Buildings/AimRig.cs` | 107 | Yaw/pitch solver for turret/laser/launcher/transmitters. |
| `Runtime/Buildings/Building.cs` | 203 | Base: static `All`, `Kind`, `Consumption`, `Break()`/`Dismantle()`; no health. |
| `Runtime/Player/PistolWeapon.cs`, `Hitscan.cs` | 67 / 49 | Player shot. |
| `Runtime/Player/PlayerInteractor.cs` | 138 | `AimedBuilding`, E pickup, T handler. |
| `Runtime/Game/IDamageable.cs`, `GameInput.cs`, `GameManager.cs`, `Wallet.cs` | 9 / 144 / 389 / 35 | Interfaces, input, services, single-int wallet. |
| `Runtime/UI/HudView.cs` | 1270 | Aimed-building panel, detection markers, wave text, prompts. |
| `Runtime/UI/ImpactMarker.cs`, `ImpactMarkerView.cs`, `HudMarkerLayout.cs` | 78 / 89 / 74 | World landing marker + HUD marker de-overlap. |
| `Runtime/UI/HudStatusPanel.cs`, `HudLayout.cs`, `HudTargetKey.cs` | - / 243 / 87 | Status rows, layout constants, cache key. |
| `Runtime/Config/GameConfig.cs`, `PrefabCatalog.cs` | 679 / 117 | All numbers / prefab slots. |
| `Editor/GameConfigMigrations.cs` | 194 | 22 steps (`LatestVersion` = 22). |

### 1.2 Update order (relevant slice) [VERIFIED `Docs/DevNotes.md:95-121`, attributes in code]

GameManager -200 -> Planet -100 -> Asteroid -50 -> SpaceshipSystem -40 -> default 0 (Meteor, WaveManager, PlayerInteractor, PistolWeapon, BuildController) -> TransmissionSystem 3 -> DetectionSystem 5 -> Turret/Laser/MissileLauncher/NukeSilo 10 -> Missile 20 -> HudView/ImpactMarkerView/PylonLinkView 30. LateUpdate: PlayerCameraRig 0 -> HudView markers 30. Pinned by `DetectionMathTests.cs:281-301` (planet < meteor < detection < turret = laser = launcher = 10 < missile < markers/hud).

### 1.3 Test files in this lane (counts = attribute lines, `[Test|UnityTest|TestCase]`)

EditMode: `TargetSelectorTests` (9), `NukeTargetingTests` (5), `DetectionMathTests` (12), `DefenseFacilityTextTests` (6), `GameConfigMigrationTests` (7 methods, 75 KB), `NukeConfigTests`, `Phase4BalanceTests` (7), `HudTargetKeyTests` (5).
PlayMode: `TurretTargetingPlayTests` (15), `LaserPlayTests` (6), `MissileLauncherPlayTests` (15), `Phase4MissilePlayTests` (7), `ShieldGeneratorPlayTests` (29), `RadarDetectionPlayTests` (10), `DetectionTargetingPlayTests` (10), `DetectionDisplayPlayTests` (9), `DefenseBuildPlayTests` (8), `DefenseScenarioPlayTests` (1), `DefenseEffectsPlayTests` (6), `CombatPlayTests` (10), `MachineAimPlayTests` (11), `NukeWeaponPlayTests` (21), `NukeInteractionPlayTests` (2), `HudTargetCachePlayTests` (6), `AsteroidFacilitiesPlayTests` (11), `AsteroidMeteorPlayTests` (17), `AsteroidSystemsPlayTests` (9), `AsteroidPlanetUnchangedPlayTests` (3).
Sum of these 24 files: 238 attribute lines (162 `[Test]/[UnityTest]`), 257 lines containing the identifier `Meteor`. All 38 test `.cs` files that mention `Meteor`: about 393 lines. [VERIFIED by shell count]

---

## 2. Key APIs (exact signatures)

```csharp
// Game/IDamageable.cs:4-8
public interface IDamageable { bool IsAlive { get; } void TakeDamage(float amount); }

// Core/TargetSelector.cs:9-22, 35, 45, 54, 92, 98
public interface ITargetCandidate { bool IsTargetable { get; } Vector3 TargetPosition { get; } float SecondsToImpact { get; } }
public static bool  IsEligible(ITargetCandidate candidate, Vector3 origin, float range)
public static float SecondsToImpact(double distanceToBodyCenter, double bodyRadius, double sphereRadius, double fallSpeed)
public static T     Select<T>(IReadOnlyList<T> candidates, Vector3 origin, float range, TurretTargetMode mode) where T : class, ITargetCandidate
public static TurretTargetMode Next(TurretTargetMode mode)      // Nearest <-> EarliestImpact only
public static string Label(TurretTargetMode mode)               // "가장 먼저 지표에 닿을 운석" / "가장 가까운 운석"

// Config/GameConfig.cs:13-19  (stored as int in GameConfig.asset)
public enum TurretTargetMode { Nearest = 0, EarliestImpact = 1 }

// Meteors/Meteor.cs
public sealed class Meteor : MonoBehaviour, IDamageable, ITargetCandidate            // :42
public static readonly List<Meteor> Active                                           // :45
public static event System.Action<MeteorEnd> Ended                                   // :51
public MeteorSize Size; MeteorConfig Settings; float Health; bool IsAlive            // :76-79
public bool  IsTargetable => IsAlive && IsDetected;                                  // :86
public bool  IsDetected / float DetectionAltitude / double AltitudeMeters            // :92,102,120
public Vector3 ImpactLocalDirection; bool HasPredictedImpact; Vector3 PredictedImpactLocal  // :134,185,188
public Vector3 TargetPosition => transform.position;                                 // :165
public Vector3 FallVelocity => planet != null ? -CurrentFallDirection() * Mathf.Max(0, Settings.fallSpeed) : Vector3.zero;  // :166
public float SecondsToImpact                                                         // :174-182 (+inf when dead/no planet/speed 0)
public void SetPredictedImpact(Vector3 localDirection)                               // :198
public void Init(MeteorSize size, GameManager gm)                                    // :205 (Active.Add at :221)
public void Advance(float dt)                                                        // :266
public void TakeDamage(float amount)                                                 // :347
public void AbsorbedByShield(Vector3 contactPoint) / SetHealthAfterShield(float) / Vaporize() / Impact()  // :359,372,379,403
// Meteors/WaveManager.cs:143  public Meteor SpawnMeteorAt(MeteorSize size, Vector3 worldPosition)

// Meteors/DetectionSystem.cs
public IReadOnlyList<Meteor> Detected                                  // :44
public int  DetectedCount                                              // :47
public void CountForHud(out int detectedAlive, out int totalAlive)     // :54
public void Init(GameManager manager)                                  // :92
public void Refresh()  /  public void Invalidate()                     // :107, :127
public bool IsDetected(Meteor meteor)                                  // :134
public float DetectionAltitudeFor(Meteor meteor)                       // :141
public double DetectionAltitudeAt(Vector3 planetLocalLocation)         // :150
public int  RadarsCovering(Vector3 location)                           // :157
public int  CopySoonest(List<Meteor> into, int max)                    // :173
// internal cache fields ON Meteor: DetectionEpoch, DetectedCache, DetectionAltitudeCache (Meteor.cs:112-114)

// Buildings/Turret.cs
public TurretTargetMode TargetMode { get; set; }   // :33   public Meteor Target => target;  // :80
public void Tick(float dt)                         // :90   ShotsFired, AimError, MuzzleWorldPosition, AimForward, AimPivotPosition
// Buildings/Laser.cs
public Meteor Target; bool IsEngaging; bool BeamActive; double TotalDamageDealt; void Tick(float dt)   // :50,53,56,59,91
// Buildings/MissileLauncher.cs
public Meteor Target; int MissilesLaunched; float ReloadRemaining; bool IsLoaded; void Tick(float dt)   // :41,44,47,49,74
// Buildings/Missile.cs
public static readonly List<Missile> Active;                                                    // :21
public Meteor Target; bool IsTracking => target != null && target.IsAlive;                      // :38,41
public void Init(Meteor targetMeteor, Vector3 launchDirection, MissileLauncherConfig cfg)       // :65
public void InitPointFlight(float metersPerSecond, float seconds, System.Func<Missile, Vector3> guidance, System.Func<Missile, bool> reached)  // :83
public void Step(float dt)                                                                      // :111
// Buildings/NukeSilo.cs
public bool Automatic; void ToggleAutomatic(); void Tick(float dt); NukeState State; int CandidateCount => aim.Count   // :35,51,58,32,37
// Core/NukeTargeting.cs
public bool TrySelect(Vector3 origin, NukeConfig c, float warning, out NukeAim aim)             // :21
public static bool Inside(Vector3 point, Vector3 center, float radius)                          // :64
public static int  LargestCluster(IReadOnlyList<Vector3> p, Vector3 origin, float range, float radius, out Vector3 center, Vector3 bodyCenter = default, float bodyRadius = 0)  // :73
public static float InterceptSeconds(Vector3 from, Vector3 target, Vector3 velocity, float speed)  // :130
// Buildings/NukeWarhead.cs
public static bool Vaporizes(MeteorSize size)                                                   // :19  (Small, Medium)
public static void Detonate(Vector3 center, NukeConfig config, out int vaporized, out int damaged)  // :57
// Buildings/AimRig.cs
public AimRig(Transform yaw, Transform pitch, Transform[] sockets); bool IsValid; Vector3 PivotPosition, Origin, Forward
public float Aim(Vector3 worldDirection, float maxStepDegrees)   // :78 returns remaining error (deg); 360 = instant
// Player
public Building AimedBuilding { get; private set; }                       // PlayerInteractor.cs:17
public bool CycleAimedTurretMode(); public bool ToggleAimedNukeAutomatic();  public static string TargetModeToast(TurretTargetMode mode)  // :63,73,84
public bool CollectNearby()  -> int                                       // :111
public static bool Hitscan.Cast(Ray ray, float range, Transform ignoreRoot, out RaycastHit best)   // Hitscan.cs:11
public bool PistolWeapon.Fire(Ray ray)                                    // PistolWeapon.cs:42
// Debris
public static Debris Spawn(Vector3 position, int amount)                  // Debris.cs:33 (needs gm.Catalog.debrisPrefab; amount>0)
public int Collect(Wallet wallet)                                         // :113
// UI
public static string HudView.DetectedMeteorLabel(float altitudeMeters, float secondsToImpact)    // HudView.cs:802
public Meteor HudView.DetectionMarkerMeteor(int index)                                           // :147
public static string HudView.TurretTargetModeText(TurretTargetMode mode)                         // :975
public void ImpactMarker.Show(Planet planet, Meteor meteor, Vector3 localDirection, float radius, DetectionConfig cfg)   // ImpactMarker.cs:38
public ImpactMarker ImpactMarkerView.ActiveMarker(int index)                                     // :25
```

---

## 3. Control / data flow

### 3.1 Spawn -> fall -> end [VERIFIED]

1. `WaveManager.Tick(dt)` (`WaveManager.cs:52-64`): `elapsed += dt; FlushDue(); TimeToNextWave -= dt; if <= 0 -> StartWave(); += waveInterval` (one wave per Tick).
2. `StartWave` (`:67-88`) queues `Pending{Time, Size, LocalTarget}`; `FlushDue` (`:90-98`) -> `SpawnMeteorToTarget` (`:124-134`) -> `SpawnMeteor` (`:137`) -> `SpawnMeteorAt` (`:143-158`): Instantiate catalog prefab, `meteor.Init(size, gm)` (`Meteor.cs:205`, adds to `Active`), `gm.Stats.MeteorsSpawned++`, `SetPredictedImpact(localTarget)`.
3. Each frame `Meteor.Update -> Advance(Time.deltaTime)` (`Meteor.cs:260-327`): state is (direction, double distance); swept test vs asteroid (`Asteroid.TryIntercept`), then shield domes (`ShieldGenerator.Intercept`), then planet contact (`MarkContact` interpolates spin for the exact contact point).
4. End paths (all `Active.Remove(this)` first, then `Destroy`): `ShootDown(true)` = turret/laser/missile/pistol kill (`:384-398`, stats `MeteorsShotDown++`, `Fx.MeteorBurst`, `Debris.Spawn`), `Vaporize()` = `ShootDown(false)` (nuke: stats +1, NO fx, NO debris), `AbsorbedByShield` (`:359`), `Impact` (`:403`: `Fx.Impact`, `ImpactResolver.Resolve`, `MeteorImpacts++`), `ImpactAsteroid` (`:427`). Every end path reports through the static event `Meteor.Ended(MeteorEnd)` (via `ReportEnd :461-478`, or directly in `ImpactAsteroid`); `ReportEnd` returns early when nobody subscribed or there is no planet.

### 3.2 Detection (per frame) [VERIFIED `DetectionSystem.cs`]

`DetectionSystem.Update` (order 5) -> `Refresh()` (`:107-124`): `epoch++`, rebuild radar snapshot (`BuildSnapshot` `:242-259`: for each `Radar.Radars` entry `TryGetPlanetDirection(planet, ...)`; `cosZone = CosOfZone(radar.zoneRadius, planet.Radius)`), then for each `Meteor.Active` -> `Evaluate(m)` (`:273-287`): `altitude = min(detection.baseAltitude + sum(radar.altitudeBonus x clamp01(eff) for radars whose zone contains normalize(m.ImpactLocalDirection)), detection.maxAltitude)`; `m.DetectedCache = m.AltitudeMeters <= altitude`; result cached on the meteor with `DetectionEpoch`. `Meteor.IsTargetable` (`Meteor.cs:86`) reads the cache via `IsDetected` -> `DetectionSystem.IsDetected(m)` which re-evaluates if the epoch is stale (epoch also bumps on `Radar.Version` or `PowerNetwork.Version` change, `Prepare` `:227-240`). `detected` list rebuilt each Refresh; `CopySoonest` sorts it by `SecondsToImpact` (`EnsureSorted` `:186-209`).

### 3.3 Targeting + fire per building [VERIFIED]

Common: every Tick re-selects from scratch (`TargetSelector.Select`, stateless); eligibility = `IsTargetable` && `|TargetPosition - origin| <= range` (`TargetSelector.cs:35-38`).

| Building | Select call | Holds? | Aim | Fire / damage | Power |
|---|---|---|---|---|---|
| Turret | `Select(Meteor.Active, MuzzleWorldPosition, 300, targetMode)` `Turret.cs:99` (`targetMode` per instance, default Nearest) | no hold | `Rig.Aim(aimPoint - pivot, 540 deg/s * dt)` `:108`; fire only if `aimError <= 5 deg` `:113` | one hitscan per Tick max: `fireTimer += 1/12` after shot, `-= dt*eff` before; `target.TakeDamage(5)` direct, no raycast `:144` | `Consumption` 12 constant; `Efficiency = PowerSatisfaction` scales cooldown |
| Laser | `Select(Meteor.Active, EmitterWorldPosition, 600, Nearest)` `Laser.cs:100` | `reservedTarget` holds ONLY the power reservation (`:98-101`) | `Rig.Aim(..., 360)` instant `:114` | `damagePerSecond x dt x eff` -> `TakeDamage` `:136-138`, requires `target.IsTargetable` after power solve `:113` | `Consumption` = 18 only while `engaging` (a target was acquired and still alive/in range/enabled); `NotifyPowerChanged()` on engage flips `:104-109` |
| MissileLauncher | `Select(Meteor.Active, MuzzleWorldPosition, 1500, Nearest)` `:83` | no hold; each Missile locks its target at `Init` and never retargets | `PointHeadAt` instant `:90,140` | launches if `eff>0 && reloadRemaining<=0`; `reloadRemaining += 3` (carry) `:91-95`; one missile per Tick | 14 constant; reload timer runs at `dt x eff` `:81` |
| Missile | n/a (locked) | `IsTracking = target alive` | `RotateTowards(direction, toTarget, 360 deg/s x dt)` `:131` | swept relative segment vs sphere radius `visualRadius + hitMargin(0.5)`, damage 100 `:136-154`; target dead -> straight until `lifetime` 8 s | none |
| NukeSilo | `targeting.TrySelect(LaunchSocket.position, cfg, warning, out aim)` in Idle every `targetRefreshSeconds` 0.25 s (`:97-100`) and every Tick in Warning (`:79-80`), re-validated at launch (`:88`) | after launch the warhead flies to a fixed predicted point; target loss does not matter | no aiming; vertical safe-exit waypoint then intercept point | `Warning` 3 s -> pay `warheadCost` 200 at launch (`:90`) -> `Missile.InitPointFlight(300 m/s, 30 s, Guidance, Arrived)` (`:118`) -> `NukeWarhead.Detonate` | 30 constant; reload 180 s runs at `dt x PowerSatisfaction` (`:65`) |
| Shield | passive | - | - | `Meteor.Advance` calls `ShieldGenerator.Intercept(meteor, from, to, undoSpin, frac)`; absorb or pierce with leftover HP | 15 constant |
| Radar | passive | - | dish spin only | contributes `altitudeBonus x eff` to `DetectionSystem` | 10 constant (0 => eff 1) |

### 3.4 T key and the aimed building [VERIFIED]

`PlayerInteractor.Update` (`:28-46`): `AimedBuilding = FindAimedBuilding(player.interactRange = 14)` (Hitscan from camera ray, `GetComponentInParent<Building>()`), then `if (!riding && gm.PlayerControlActive && GameInput.TargetModePressed) { if (!ToggleAimedNukeAutomatic()) CycleAimedTurretMode(); }`. `CycleAimedTurretMode` (`:63-71`) changes only `Turret.TargetMode = TargetSelector.Next(...)` and toasts `"포탑 조준 기준: " + Label`. For anything else (Laser, MissileLauncher, extractor, sky) nothing happens, no toast. `BuildController` reads the same `interactor.AimedBuilding` for U (`TryUpgradeAimed` `BuildController.cs:494-501`); its wire tool uses its own 30 m raycast (`:245,285`). `HudView.RefreshTarget` also reads `interactor.AimedBuilding` (`HudView.cs:439`). `GameInput.TargetModePressed` (`GameInput.cs:20,78,119`) has no other consumer. R is read only in GameOver (`GameManager.cs:339`), X only by the ship (`SpaceshipSystem.cs:298`).

### 3.5 Kill reward / debris [VERIFIED]

`ShootDown(true)` -> `Debris.Spawn(transform.position, Settings.debrisAmount)` -> `Init`: `body = CelestialBody.Nearest(position)`, subscribes `body.Moved`; `Update -> Fall(dt)` (semi-implicit gravity, `Landed` at `body.Radius + fx.debrisRestHeight(0.25)`, then `SetParent(body)`); pickup only by E (`CollectNearby`): all landed debris within `pickupRadius` 5 m -> `Debris.Collect(wallet)` -> `wallet.Add(Amount)`, `Stats.ResourcesCollected += total`, toast `"자원 +N"`. HUD prompt `"[E] 파편 줍기  (+N)"` (`HudView.cs:1051-1060`). No automatic collection, no lifetime, no cap.

---

## 4. Invariants and pitfalls

1. `ITargetCandidate` has exactly 3 members and a test double implements it (`TargetSelectorTests.cs:21-38` `SimMeteor`). Adding a member breaks all 9 EditMode selector tests at compile time. Extend with a NEW interface instead.
2. `TargetSelector` tie rules are pinned: Nearest ties -> list order; EarliestImpact ties -> nearer to muzzle -> list order; `+inf` vs `+inf` -> nearer wins; finite < `+inf` (`TargetSelectorTests.cs:145-186`). The recommended "mixed list" design depends on exactly these.
3. Selection is stateless by design (no sticky target); stability against jitter comes from the muzzle feedback for Nearest (`DevNotes.md:197`) and uniform decay for EarliestImpact. Moving ground enemies have neither property -> flip-flop risk when two enemies are about equally close (see Risks).
4. `Meteor.IsTargetable` is the ONE detection gate; defenses contain no detection branches (`Meteor.cs:86`, `DetectionSystem.cs:10`). Preserve this: put any ship detection inside the ship's `IsTargetable`.
5. Static registries must drop an entry immediately and set `IsAlive`/`IsDestroyed` BEFORE `Destroy` (project rule, `DevNotes.md:190`). Any new `ICombatTarget` must set `IsAlive=false` first: `Missile.IsTracking`/`Laser` read `TargetPosition` of a destroyed object otherwise (Unity-destroyed object behind an interface reference is not `null`).
6. Interface-typed comparisons with Unity objects: `ICombatTarget == Meteor` compiles to reference equality but raises warning CS0252/CS0253 (UnityEngine.Object overloads `==`). Compile warnings must be 0. This happens at `DetectionTargetingPlayTests.cs:439` (`turret.Target == meteor`) if `Turret.Target` were retyped.
7. `Laser.Consumption` depends on `engaging` and calls `NotifyPowerChanged()` on every flip (`Laser.cs:104-109`). The 3차 4단계 reservation (`reservedTarget`) is the fix for the radar<->laser feedback loop (`Phase3Log.md:157`); keep it when generalising and keep the "re-check `IsTargetable` AFTER power solve" line (`Laser.cs:113`).
8. Missile hit = swept relative segment (`Missile.cs:136-154`); it needs the TARGET position at the END of the frame, i.e. targets must move BEFORE `Missile.Step` (order 20). New enemy/ship movers must run at order < 20, and < 10 if the turret must aim at this frame's position; place at order 0-4 (after Planet -100/Asteroid -50, before DetectionSystem 5).
9. `Meteor.Advance` is covered bit-for-bit by `AsteroidPlanetUnchangedPlayTests` (differential, 3 tests, 24 `Meteor` lines). Do not touch `Advance`, its spin interpolation, or the order of shield/asteroid/ground checks.
10. `Meteor.Active` is cleared by `TestWorld` (`TestWorld.cs:98-105,329-336,354-356`). Any new static registry (`Enemy.Active`, `InvasionShip.Active`) must have `[RuntimeInitializeOnLoadMethod(SubsystemRegistration)] ResetStatics` AND be cleared/destroyed in `TestWorld.ResetStatics/Dispose`, otherwise cross-test leakage (they are not children of GameManager).
11. `GameManager.CreateForTests` defaults `runWaves=false, spawnAsteroids=false, spawnPlayer=false` (`GameManager.cs:153-166`). Any new spawner (nests, invasions, HQ) MUST default OFF in the same way; otherwise every PlayMode test would get enemies that turrets then shoot.
12. The aimed-building text is cached by `HudTargetKey`; `CaptureTargetKey` (`HudView.cs:590-716`) lists exactly the displayed values (Turret: `(int)TargetMode`, `Target != null`; Missile/Laser have no mode in the key). `HudTargetCachePlayTests` verifies keys against the legacy uncached text. `HudAllocationPlayTests` requires 0 B in steady state (including with detected meteors). New HUD text must follow the "integer key -> rebuild only on change" pattern.
13. Defense target panel capacity: Turret/Missile/Laser panels use exactly 6 lines (name, power, grid, wires, mode-or-reload-or-beam, target) in `TargetSizeLarge` 540x188 (`HudLayout.cs:84-85`; the comment at `:79-83` says a taller panel collides with the status panel and forces the shield-list limit down). A new "priority" line for Laser/Missile does not fit: merge it into an existing line.
14. The assertion at `VisualSmokePlayTests.cs:263-268` requires the longest line to fit the panel width (and all lines the panel height); the current longest mode line is `"조준 기준  가장 먼저 지표에 닿을 운석  [T]"` (27 chars, label part 15 chars). Keep new labels <= 15 chars so the line is no longer.
15. Existing strings pinned by tests: `Label` ("가장 가까운 운석", "가장 먼저 지표에 닿을 운석"), `TurretTargetModeText` ("조준 기준  <label>  [T]"), `TargetModeToast` ("포탑 조준 기준: <label>") at `TargetSelectorTests.cs:270-285`, `TurretTargetingPlayTests.cs:426,435`; "표적  조준 중" at `HudTargetCachePlayTests.cs:142`.
16. `GameConfig` YAML pins (`GameConfigMigrationTests.cs:709-712`) match the turret/missile/laser groups field-by-field in order; append new fields at the END of a group, never in the middle. `LatestVersion` = 22 (`GameConfigMigrations.cs`); each new migration is appended and tests that count steps must be updated (shared with all steps).
17. `Hitscan.Cast` uses `RaycastNonAlloc` with a 64-entry buffer and picks the closest of the returned hits, but `RaycastNonAlloc` does not guarantee the 64 returned are the nearest 64 [INFERRED, Unity behaviour]. Dense forests/ore with colliders (Step 4) along a 400 m pistol ray could drop the nearest hit. It also calls `Physics.SyncTransforms()` every call (`Hitscan.cs:13`), once per frame from `PlayerInteractor` plus once per shot; `m_AutoSyncTransforms: 0` (`ProjectSettings/DynamicsManager.asset:22`).
18. Enemy colliders will intercept the aim ray: `FindAimedBuilding` takes the CLOSEST hit and returns null if it is not a Building, so an enemy standing between player and building hides the building from T/U/HUD. Probably acceptable; note for playtests.
19. Pistol/`IDamageable`: `PistolWeapon.Fire` damages the first `IDamageable` found by `GetComponentInParent` on the closest collider (`PistolWeapon.cs:56-57`). If `Building` ever implements `IDamageable`, the player's pistol will damage own buildings. No team/faction concept exists anywhere.
20. No line-of-sight/occlusion exists in any defense: Turret/Laser apply damage by distance only; Missile has no collision with world. With R = 6000 m the horizon limits real LOS for a ground target to roughly 265 m (muzzle 2 m + target 1 m: sqrt(2R x 2) + sqrt(2R x 1) = 155 + 110 m) [computed]. Turret range 300, laser 600, missile 1500 therefore hit ground enemies "through the planet" beyond that. Harmless but visible; optional fix: `ShieldMath.SegmentSphereEntry` against `CelestialBody.All` inside eligibility.
21. `Debris` is unbounded and `PlayerInteractor.CountNearbyDebris` is O(N) every frame (`PlayerInteractor.cs:95-108`); enemy drops (Step 7) and ore from every kill will grow `Debris.All`; consider merging or a cap. `Debris.Spawn` returns null if `amount <= 0` or no `debrisPrefab` (`Debris.cs:33-42`).
22. `Meteor.Vaporize()` still increments `MeteorsShotDown` and (by `Ended`) reports an end with `Impacted=false`; it only skips fx/debris (`Meteor.cs:379-397`).
23. Nuke clusters need `minimumTargets` (3) small/medium meteors; Large are excluded from selection entirely (`NukeTargeting.cs:26-32`). A lone descending ship would never trigger the silo unless the rule is changed (see Open questions).
24. `Missile.Init(null, ...)` is a supported call (`Phase4MissilePlayTests.cs:57`); a signature change to an interface type keeps it compiling.
25. Time: all runtime code uses scaled `Time.deltaTime` directly (grep list in 6.C2-7); `SettingsMenu` pauses with `Time.timeScale = 0` and restores the previous scale (`SettingsMenu.cs:44-55`), so a time-multiplier implemented via `Time.timeScale` must cooperate with that restore.

---

## 5. Tests touching this area (file -> what asserted -> 5차 effect)

Legend for effect: **KEEP** = unchanged and still valid; **EDIT** = must change for the new rule (record reason in `Docs/Phase5Log.md`); **WATCH** = risk only if the noted design choice is taken.

| File | What it asserts | Effect of recommended design |
|---|---|---|
| `EditMode/TargetSelectorTests.cs` (9) | Selector pure rules with `SimMeteor : ITargetCandidate`: modes pick different targets (`:49-73`), range boundary (`:78-100`), null/empty/untargetable (`:105-120`), tie rules (`:145-186`), `SecondsToImpact` formula (`:190-208`), no jitter (`:220-262`), labels + cycle + toast + HUD text (`:270-285`) | `ModeTexts_AndTheCycle_AreFixed` **EDIT** (3-cycle `Nearest -> EnemyFirst -> EarliestImpact -> Nearest`, labels). Rest **KEEP** provided `ITargetCandidate` and `Select<T>` semantics for Nearest/EarliestImpact are untouched. **WATCH**: adding a member to `ITargetCandidate` breaks the whole file. |
| `EditMode/NukeTargetingTests.cs` (5) | `LargestCluster`, `Inside` boundary, `InterceptSeconds`, `Vaporizes(MeteorSize)` (Large false, `(MeteorSize)3` false), `NumberFromKeys(N)=15` | **KEEP**; keep static signatures (add overloads only). |
| `EditMode/DetectionMathTests.cs` (12) | Pure detection math; `TheUpdateOrder_...` (`:281-301`) | **KEEP**. New movers at order 0-4 do not violate it. |
| `EditMode/DefenseFacilityTextTests.cs` (6) | `MinutesSeconds`, shield/missile/laser panel strings | **KEEP** unless those strings change. |
| `EditMode/GameConfigMigrationTests.cs` (7 methods) | `defaultTargetMode` numeric values (`:639-640`), per-group YAML order (`:709-712`), `LatestVersion` | **WATCH**: append-only fields; new migration entries bump `LatestVersion` (shared across all steps). |
| `PlayMode/TurretTargetingPlayTests.cs` (15) | Mode behaviour with real Turret/Meteor; re-selection each Tick; real firing; default config; T key `PressingT_CyclesTheModeOfTheAimedTurretOnly_...` (`:391-488`: Nearest -> EarliestImpact -> Nearest, toasts `"포탑 조준 기준: ..."`, other turret unchanged, menu/wire tool unaffected, extractor/sky no-op) | T test **EDIT** (3 presses to return; toast text; "Turret only" wording -> any prioritized defense). `Meteor first = turret.Target;` at `:169,174,281,282` **WATCH** (breaks if `Target` retyped). |
| `PlayMode/DefenseBuildPlayTests.cs` (8) | Costs/placement/previews; `MissileLauncherAndLaser_AlwaysPickTheNearestMeteor_EvenWhenTheTurretDefaultIsEarliestImpact` (`:289-315`) asserts `typeof(MissileLauncher/Laser).GetProperty("TargetMode") == null` and Nearest behaviour; `:293-300` turret default from config | **EDIT (intent)**: the "T only on turret" message becomes false. Still passes if Laser/Missile default = Nearest and the property is not literally named `TargetMode`; rewrite assertion to the new rule. |
| `PlayMode/LaserPlayTests.cs` (6) | Kill timing, reservation, `Laser.Target` = nearest (`:275,286` "T-key not applicable"), Debris count | **KEEP** (default Nearest); update comment at `:275`. |
| `PlayMode/MissileLauncherPlayTests.cs` (15) | Launch/reload/power; `Missile.Init(s.Meteor,...)` (`:533`); `Missile.Active[0].Target` (`:389`); swept `CrossingScene`; `RealUpdateLoop_...` `LastTargetSample` | **KEEP** with `Init(ICombatTarget,...)` (Meteor converts implicitly). |
| `PlayMode/Phase4MissilePlayTests.cs` (7) | 1500 m hits; `Init(null,...)` (`:57`) | **KEEP**. |
| `PlayMode/DetectionTargetingPlayTests.cs` (10) | Undetected meteors are not aimed/fired at by all three (`:77-125`), reservation feedback (`:170+`), `Meteor Target() => ...` (`:56`), `turret.Target == meteor` (`:439`) | **KEEP**; **WATCH** `:56,439` if `Target` retyped. |
| `PlayMode/DetectionDisplayPlayTests.cs` (9) | Markers: `view.ActiveMarker(i).Meteor` (`:188,283`), `hud.DetectionMarkerMeteor(i)` (`:360,397`), `DetectionMarkerCount == DetectedCount` (`:355,383-405,457`) | **KEEP** if ship markers use SEPARATE pool/counters. **WATCH**: sharing the meteor pool changes the counts. |
| `PlayMode/RadarDetectionPlayTests.cs` (10) | Thresholds, cache cost (`:390-405`), `det.DetectionAltitudeFor(meteor)` (`:77,78,84`) | **KEEP**; keep Meteor overloads. |
| `PlayMode/HudTargetCachePlayTests.cs` (6) | Key coverage; `TurretAndMissileKeysTrackModeTargetPowerAndOnlyDisplayedReloadChanges` (`:133-162`) uses `TargetSelector.Next` and `"표적  조준 중"` | **KEEP** + ADD Laser/Missile mode key assertions. |
| `PlayMode/HudAllocationPlayTests.cs` (7) | 0 B steady state with detected meteors (`:206`) | **KEEP**; new HUD rows must obey. |
| `PlayMode/HudStatusPlayTests.cs`, `HudLayoutPlayTests.cs`, `EditMode/HudLayoutTests.cs` | Status row texts, `DetectedCount`, panel overlap rules (`StatusFixedRows`, `ShieldListLimit`) | **WATCH**: a new top-right alert row changes `StatusMaxRows` (`HudLayout.cs:134-137`) and overlap limits (`GameConfig.cs:654-658`). Owner: E. |
| `PlayMode/VisualSmokePlayTests.cs` | Turret panel width/height (`:247-269`), HUD marker counts (`:531-534,592`) | **KEEP** if labels fit. |
| `PlayMode/NukeWeaponPlayTests.cs` (21) | Cluster condition (>=3 small/medium, `:49-60`), radar+range (`:62-79`), `Detonate` boundaries (`:81-106`), Large survives with 1 HP (`:108-118`), warning cancel conditions (`:120+`), `Debris.All.Count == 0` (`:103,206`) | **KEEP**; ship support must not change meteor-only outcomes (add overloads, keep `Vaporizes(MeteorSize)`, `Detonate` signature). |
| `PlayMode/NukeInteractionPlayTests.cs` (2) | T toggles only aimed silo (`:60-66`), HUD cache | **KEEP** (silo branch of T stays first). |
| `PlayMode/CombatPlayTests.cs` (10) | Pistol vs meteor shots-to-kill (`:19-43`), miss, cannot shoot through planet, turret behaviours, power shortage (`:155-189`, uses `energy.GetBaseOutput(1)`) | **KEEP** for pistol/turret; the energy test belongs to Step 2. |
| `PlayMode/ShieldGeneratorPlayTests.cs` (29), `Asteroid*PlayTests` (4 files, 40 attrs) | Meteor-only mechanics; `AsteroidPlanetUnchangedPlayTests` is the bit-exact differential guard | **KEEP**; do not touch `Meteor.Advance`. |
| `PlayMode/MeteorPlayTests.cs` (27) | `DebrisPlayTests` `PickingUp_AddsTheAmountToTheWallet_OnlyForDebrisInRange` (`:333-359`) | Step 3 (wallet) **EDIT**; also `AsteroidWalkPlayTests.cs:527-530`, `ShipyardPlayTests.cs:74-135`. |
| `PlayMode/DefenseScenarioPlayTests.cs` (1) | First-5-wave scenario, `turret.Target.Health/transform` (`:479-494`), `meteor.IsDetected` (`:525`) | **KEEP**; wave interval change (Step 3) will change it (owner A/B). **WATCH** if `Target` retyped. |
| `PlayMode/FinalPerformancePlayTests.cs`, `Phase3PerformancePlayTests.cs`, `PerfWorld.cs` | 40-100 meteor load worlds | **KEEP**; extra per-frame cost of the combined selector is small. |

Count of existing test METHODS that must change for Step 7 defense rules: 3 (listed above). Everything else compiles and passes unchanged under the recommended design.

---

## 6. Numbered answers

### C2-1. Chain from meteor spawn to kill

See 3.1-3.5 for the flow. Per-class details:

**Meteor** (`Meteor.cs`): state `fallDirection` (unit, constant) + `fallDistance` (double), world position rebuilt from them each `Advance` to avoid float drift (`:57-62,321-322`); registry `Active` (Add in `Init :221` and `OnEnable :252`; Remove in `OnDisable :257` and every end path). Health is a float, `TakeDamage` (`:347-352`) calls `ShootDown()` at <= 0. Size classes from `GameConfig.meteors[]` (`GameConfig.cs:173-194`): Small/Medium/Large. `SecondsToImpact = max(0, (distToPlanetCenter - (R + visualRadius)) / fallSpeed)` computed from the double state (`:174-182`, formula `TargetSelector.cs:45-51`), +inf if dead/no planet/speed 0. Descent is straight to the PLANET CENTER only; meteors ignore asteroid gravity and only collide with asteroids on their path (`:281-312`). Impact: `ImpactResolver.Resolve(planet, point, damageRadius, planetDamage)` breaks every `Building` within the surface radius (`ImpactResolver.cs:16-38`).

**DetectionSystem**: see 3.2. Numbers: base altitude 500 m, max 7500 m, radar +1000 m x efficiency, zone 1500 m arc radius, radar power 10 (`GameConfig.cs:321-322,338-340`). Detection depends on altitude AND the predicted impact point's coverage; a meteor high above is invisible. Marker data: `CopySoonest` list (<= `hudMarkerMax` 32 for HUD, <= `impactMarkerMax` 24 for world), per marker: `TargetPosition`, `AltitudeMeters`, `SecondsToImpact`, `ImpactLocalDirection`, `Settings.damageRadius`.

**TargetSelector**: rule in 4.2. Inputs: candidate list, origin (muzzle/emitter/socket centroid), range, mode.

**Turret / Laser / MissileLauncher / Missile / NukeSilo / Shield / Radar**: table in 3.3. Config fields (`GameConfig.cs`): turret `energyConsumption 12, range 300, damage 5, fireRate 12, turnSpeedDeg 540, aimToleranceDeg 5, defaultTargetMode 0` (`:215-225`); laser `energyConsumption 18, range 600, damagePerSecond 40, beamWidth 0.3, sparkIntervalSeconds 0.1` (`:283-290`); missileLauncher `energyConsumption 14, range 1500, reloadSeconds 3, damage 100, missileSpeed 250, turnSpeedDeg 360, missileLifetime 8, hitMargin 0.5` (`:266-276`); nuke see C2-5; shield `15 / radius 30 / maxHp 400 / regenDelay 3 / regen 20 / restart 600` (`:298-311`).

**Laser power reservation**: `engaging` is set from `reservedTarget != null` where `reservedTarget` = last acquired target while it is alive, enabled and within range (`Laser.cs:98-109`). Consumption 18 while engaging, even when detection is lost; beam/damage only if the current `target` is still `IsTargetable` AFTER `Efficiency` forced the power solve (`:111-116`). Purpose: break the laser <-> radar feedback loop (`Phase3Log.md:157,182`).

### C2-2. Meteor-specific types and the minimal abstraction

**Baked-in sites** (every one found by grep of `\bMeteor\b` over `Runtime`, excluding `Meteor.cs` itself):

| File:lines | What |
|---|---|
| `Turret.cs:20,80,99,107,144` | field `Meteor target`, `public Meteor Target`, `Select(Meteor.Active,...)`, `target.transform.position`, `target.TakeDamage` |
| `Laser.cs:25-26,50,98-101,113-120,138` | `Meteor target, reservedTarget`, `Target`, `Meteor.Active`, `reservedTarget.isActiveAndEnabled` (MonoBehaviour member), `IsTargetable`, `TargetPosition`, `TakeDamage` |
| `MissileLauncher.cs:21,41,83,118,130` | field, `Target`, `Select(Meteor.Active,...)`, `target.TargetPosition`, `missile.Init(target,...)` |
| `Missile.cs:23,38,41,65-76,127-151` | field, `Target`, `IsTracking`, `Init(Meteor,...)`, `target.Settings.visualRadius` (`:144`), `target.TakeDamage` |
| `NukeTargeting.cs:17,26-44` | `List<Meteor>`, `foreach (Meteor m in Meteor.Active)`, `m.Size`, `m.SecondsToImpact`, `m.FallVelocity` |
| `NukeWarhead.cs:19,57-73` | `Vaporizes(MeteorSize)`, `Detonate` loops `Meteor.Active`, `meteor.Size/Health/Vaporize()/TakeDamage()` |
| `DetectionSystem.cs:36,38,44,59-66,116-122,134,141,173-209,273` | `List<Meteor> detected`, `Meteor[] sortedItems`, `IReadOnlyList<Meteor> Detected`, `CountForHud`, `Refresh`, `IsDetected(Meteor)`, `DetectionAltitudeFor(Meteor)`, `CopySoonest(List<Meteor>,int)`, `Evaluate(Meteor)` |
| `HudView.cs:104-123,147,837-902` | `MeteorMarker` class holding `Meteor`, `List<Meteor> markerScratch`, `DetectionMarkerMeteor`, `RefreshDetectionMarkers` |
| `ImpactMarker.cs:20,38`, `ImpactMarkerView.cs:16,51` | `Meteor` property, `Show(Planet planet, Meteor meteor, ...)`, scratch list |
| `ShieldGenerator.cs:185,222` | `Absorb(Meteor,...)`, `Intercept(Meteor,...)` (meteor-only by design) |
| `WaveManager.cs:124-158` | meteor factory (leave) |
| `HudStatusPanel.cs:217` | `detection.CountForHud` |

**Minimal abstraction (recommended)**: leave `ITargetCandidate` and `IDamageable` untouched and add

```csharp
public enum CombatTargetKind { Meteor = 0, GroundEnemy = 1, AirEnemy = 2, InvasionShip = 3 }
public interface ICombatTarget : ITargetCandidate, IDamageable
{
    CombatTargetKind Kind { get; }
    float   HitRadius { get; }   // missile hit sphere (Meteor: Settings.visualRadius)
    Vector3 Velocity  { get; }   // world m/s (Meteor: FallVelocity); nuke prediction
    bool    IsPresent { get; }   // alive AND enabled in scene, independent of detection (Meteor: IsAlive && isActiveAndEnabled) - Laser reservation
}
```
`Meteor` gains `: ICombatTarget` and 4 one-line members. Contract notes: `SecondsToImpact` must be `+inf` for anything not currently falling to a surface (ground/air enemies, landed/taking-off ships); `TargetPosition` is the aim centre (centre of mass, not the pivot at the feet); `IsTargetable` for a ship must be false once it is no longer descending.

**What changes where**

- `TargetSelector.cs`: add `Select(IReadOnlyList<ICombatTarget>[] sources, Vector3 origin, float range, TurretTargetMode mode)` returning `ICombatTarget` (3 lists via covariance: `Meteor.Active`, `Enemy.Active`, `InvasionShip.Active`, no allocation, no registry mirror), `EnemyFirst` rank in the comparator, `Next/Label` 3-state. Keep the existing generic `Select<T>` as is (tests use it).
- `Turret/Laser/MissileLauncher/Missile`: field type -> `ICombatTarget`; keep `Target` (Meteor-typed, null when engaging a non-meteor) and add `CurrentTarget` (`ICombatTarget`); `Missile.Init(ICombatTarget,...)`; `radius = target.HitRadius + hitMargin`; `Laser` replaces `isActiveAndEnabled` with `IsPresent`.
- `NukeTargeting`/`NukeWarhead`: candidate set = `Meteor.Active` (as today) + `InvasionShip.Active` filtered to descending; `Kind != Meteor && != InvasionShip` is never considered, so ground/air enemies can neither trigger nor be hit. Add overload `NukeWarhead.Vaporizes(ICombatTarget)`; keep `Vaporizes(MeteorSize)` and `Detonate(...)` signatures.
- `DetectionSystem`: either (A) add parallel ship list + `Evaluate(InvasionShip)` + `CopySoonestShips(List<InvasionShip>, int)`, or (B) extract `IDetectable` (`AltitudeMeters`, `ImpactLocalDirection`, `SecondsToImpact` + cache triple). (A) leaves every existing signature and test untouched.
- `HudView`/`ImpactMarker(View)`: see C2-4.

**Churn estimate** (defense tests that use `Meteor`): 24 files / 238 attribute lines / 257 `Meteor` lines. `Meteor : ICombatTarget` keeps all source-compatible. Compile breaks only occur under these alternative choices: extend `ITargetCandidate` (whole `TargetSelectorTests`, 9 tests) or retype `.Target` (about 9 lines: `TurretTargetingPlayTests.cs:169,174,281,282`; `DefenseScenarioPlayTests.cs:481,484,494`; `DetectionTargetingPlayTests.cs:56`, plus CS0252 at `:439`).

### C2-3. Priority toggle

- **Current T handlers**: single site `PlayerInteractor.cs:41-45`; NukeSilo branch first (`ToggleAimedNukeAutomatic`, toast `"핵 자동 발사 켬/끔"`), else `CycleAimedTurretMode` (Turret only). No other consumer of `TargetModePressed`. Laser/MissileLauncher ignore T today.
- **Aimed building exposure**: `PlayerInteractor.AimedBuilding` (public get, updated each frame, 14 m, closest Hitscan hit, `GetComponentInParent<Building>()`); `BuildController` and `HudView` reuse it.
- **Storage**: per-instance field. `Turret.targetMode` (private) exposed as `TargetMode` get/set (`Turret.cs:25,33-37`), initialised in `Awake` from `GameConfig.turret.defaultTargetMode` (`:59-64`; same for scene-placed and `BuildingService.Place` turrets). Recommended: same pattern for Laser/MissileLauncher via an interface (e.g. `IPrioritizedDefense { TurretTargetMode TargetMode { get; set; } }`, explicit implementation on Laser/MissileLauncher keeps `GetProperty("TargetMode")` null for the stale test), defaults from new `laser.defaultTargetMode` / `missileLauncher.defaultTargetMode` fields appended to the END of those config groups (default `Nearest`; one migration entry to serialize them, following Step 3 pattern at `GameConfigMigrations.cs:45-48`).
- **Serialization**: nothing is saved. There is no save game; the only persisted user data is flash/shake in `PlayerPrefs` (`EffectPreferences.cs:24-37`). `SceneManager.LoadScene` restart (`GameManager.cs:383-387`) resets priority to config defaults. The enum value is stored as an integer in `GameConfig.asset` (`defaultTargetMode: 0`, `GameConfigMigrationTests.cs:709`), so never renumber; append.
- **HUD text**: Turret panel line 5 `"조준 기준  <label>  [T]"` (`HudView.cs:477`, builder `TurretTargetModeText :975`) and line 6 `"표적  조준 중/없음"` (`:478`). Laser/Missile have no mode line and their panels are full (6 lines). Recommended: put the mode into the existing "표적" line for those two (e.g. `"표적  조준 중   우선 적 우선 [T]"`), add `(int)mode` to their `CaptureTargetKey` branches (`:640-657`), and switch the six `*.Target != null` sites to `CurrentTarget != null` so "조준 중" is shown while shooting enemies. Toast: `TargetModeToast` currently says "포탑 조준 기준:"; generalise the prefix with the building's `DisplayName`.
- **TargetSelector integration preserving the meteor rule**: map 3 priorities onto the existing comparator without a new axis: `Nearest(0)` = "가장 가까운 것" (all classes, nearest); `EarliestImpact(1)` = "운석 우선" (finite `SecondsToImpact` first = meteors and descending ships by soonest impact, then `+inf` candidates by distance, exactly as the pinned tie rules `TargetSelectorTests.cs:172-183` already behave); new `EnemyFirst(2)` = "적 우선" (rank 0 = `Kind != Meteor` nearest; rank 1 = remaining by the EarliestImpact rule, i.e. fallback "운석의 기존 가장 먼저 닿는" rule). Cycle order per spec: Nearest -> EnemyFirst -> EarliestImpact -> Nearest. Enemy-ness test inside `Select`: `c is ICombatTarget t && t.Kind != CombatTargetKind.Meteor` (type test, no allocation). Old results are bit-identical for meteor-only lists in modes 0 and 1.

### C2-4. Radar / DetectionSystem for invasion ships; marker kinds

- **Today** (all meteors): `HudView.RefreshDetectionMarkers` (`:837-902`, from `LateUpdate :359-369` after the camera is placed): `detection.CopySoonest(markerScratch, hudMarkerMax)`, per meteor a pooled `MeteorMarker` (diamond + label + leader, colour `(1,0.82,0.30,0.95)`), `cam.WorldToViewportPoint(m.TargetPosition)`, off-screen skipped, `HudMarkerLayout.Place(...)` moves it clear of panels (`HudMarkerLayout.cs:35-72`, generic), label `DetectedMeteorLabel(altitude, seconds)` = `"3200m · 71초"` rebuilt only when rounded values change. World marker: `ImpactMarkerView.Refresh` (`:38-60`, order 30) shows ring (radius = `Settings.damageRadius`) + pillar (60 m) at `m.ImpactLocalDirection` as a child of the PLANET (`ImpactMarker.Show :38-70`), pooled from `PrefabCatalog.impactMarkerPrefab` (built in `PrefabFactory.cs:34,90-120`, material red-orange `MaterialFactory.cs:153`). Status panel row 3 `"탐지 운석 n / 전체 m"` (`HudStatusPanel.cs:213-225`). The top-right panel is `HudLayout.TopRight` 430x92 with the 2-line `waveText` (`HudView.cs:250-251,410-421`).
- **Generalisation needed for ships**:
  1. Source: ships need `AltitudeMeters`, a predicted landing point (body + local direction, known at spawn like `PredictedImpactLocal`), `SecondsToImpact` = time to touchdown, and a cache triple like `Meteor.DetectionEpoch/DetectedCache/DetectionAltitudeCache`.
  2. Rule: reuse `DetectionAltitudeUnit` (same 500/+1000/7500 numbers) evaluated at the landing point, so radars extend warning time and `radar early-detection seconds = detectionAltitude / descentSpeed` (e.g. 500 m -> 1500 m with one powered radar covering the zone). Works for planet landings with today's planet-local snapshot. Asteroid landings: the snapshot is planet-centric (`BuildSnapshot :242-259`, `cosZone` from planet radius `:250`), exactly the existing limitation for meteors-on-asteroids (`DevNotes.md:45`); minimal fix: for a ship whose target body is an asteroid, sum `bonus x eff` over radars with `radar.Body == thatAsteroid` (the 1500 m zone already covers the whole 150 m-radius asteroid: `CosOfZone` clamps to -1, `DetectionMath.cs:54-59`).
  3. HUD markers: a second pool with its own class (colour, label e.g. `"침공선 · N초"`), its own counters (keep `DetectionMarkerCount` = meteors only, many tests assert equality with `DetectedCount`), same `HudMarkerLayout`, same LateUpdate placement.
  4. World marker: parameterise `ImpactMarker.Show` on `CelestialBody` instead of `Planet` (parent = body transform, `body.Radius`), ring radius = landing-zone radius, second prefab/material (`PrefabCatalog` slot + `PrefabFactory` builder) for a distinguishable colour; `ImpactMarkerView` gets a second pool or a kind field.
  5. Alert: top-right. Options: third line in the `TopRight` wave panel (needs a taller panel and shifts the status panel; `HudLayout.Status` is anchored below `TopRight.Size.y`, `:121-124`) or a conditional 4th fixed row in `HudStatusPanel` (`StatusFixedRows` 3 -> 4 raises `StatusMaxRows`; the target panel top is at y 446 and the status panel bottom at 440 with 10 rows, so `HudConfig.ShieldListLimit` 5 would have to drop to 4, `GameConfig.cs:654-658`; default `shieldListMaxLines` is already 4). Owner E decides; must keep the 0 B allocation rule.
  6. `CountForHud`/status row: add a ship count separately; do not change the existing meteor row text (pinned by `HudStatusTextTests`).
- **Alternative** (not recommended): a separate distance-based "ship radar range" duplicates the detection system, which the spec forbids ("중복 시스템을 만들지 말 것").

### C2-5. Combat numbers (all from `GameConfig` code defaults == asset values; migrations 17/18 already applied)

| Item | Value | Source |
|---|---|---|
| Meteor HP Small / Medium / Large | 25 / 120 / 400 | `GameConfig.cs:189-191` |
| Meteor fall speed (m/s) | 45 / 30 / 20 | same |
| Meteor visualRadius (m) / damageRadius (m) | 1.2/2.5/5 ; 8/16/30 | same |
| Meteor planetDamage / debrisAmount | 25/80/220 ; 15/55/200 | same |
| Spawn weight / first wave | 6/3/1 ; 1/2/4 | same |
| Turret | 5 dmg/shot, 12 shots/s (= 60 dps), range 300 m, turn 540 deg/s, aim tolerance 5 deg, power 12 | `:217-222` |
| Laser | 40 dps (x efficiency), range 600 m, power 18 only while engaging, beam width 0.3 | `:285-289` |
| MissileLauncher | 100 dmg per hit, reload 3 s (= 33 dps), range 1500 m, missile 250 m/s, turn 360 deg/s, life 8 s, hitMargin 0.5, power 14 | `:268-275` |
| Nuke | build 600, power 30, range 3000 m, blast radius 400 m, min 3 targets, warhead 200, missile 300 m/s, Small/Medium vaporized, Large `min(300, hp-1)`, warning 3 s, reload 180 s (at `dt x eff`), flight life 30 s | `:234-253` |
| Shield | HP 400, radius 30, regen 20/s after 3 s, restart 600 s, power 15 | `:300-305` |
| Radar | power 10, zone 1500 m (arc), +1000 m altitude per radar x eff; base detection altitude 500 m, max 7500 m | `:321-322,338-340` |
| Pistol | 10 dmg, 5 shots/s (= 50 dps), range 400 m | `:133-135` |
| Build costs | turret 80, missile 120, laser 100, shield 150, radar 90, nuke 600 (+200 per warhead) | `GameConfig.cs:514-519,234,242`, `BuildingService.CostOf :41-60` |
| Player HP / building HP | do not exist yet | - |

Derived time-to-kill (single weapon, full power; turret shot k fires at (k-1)/12 s):

| Enemy HP | Turret | Laser | Missile (hits, 3 s reload) | Pistol |
|---|---|---|---|---|
| 25 | 5 shots, 0.33 s | 0.63 s | 1 hit | 3 shots, 0.4 s |
| 120 | 24 shots, 1.92 s | 3.0 s | 2 hits, 3 s apart | 12 shots, 2.2 s |
| 400 | 80 shots, 6.58 s | 10 s | 4 hits, 9 s apart | 40 shots, 7.8 s |

Sizing hint: a single powered turret out-damages the pistol (60 vs 50 dps); every defense is instant-hit or fast homing, so enemy HP in the 25-120 range dies in under 2 s to one turret.

**What the pistol / Hitscan can hit today**: `Physics.RaycastNonAlloc(ray, buffer[64], range, ~0, Ignore triggers)` after `Physics.SyncTransforms()` (`Hitscan.cs:11-31`), skipping colliders under the player root, closest hit wins, big-sphere hits are re-solved analytically (`CorrectForBigSphere :38-47`). Colliders present: planet `Collision` sphere, asteroid `Collision` spheres, building colliders, `Meteor` `SphereCollider` (radius 0.5 x root scale = diameter, `ArtPrefabs.cs:551-552`), launch pad deck box. Damage is applied only if the closest collider has an `IDamageable` ancestor with `IsAlive` (`PistolWeapon.cs:54-58`); the only implementer in the codebase is `Meteor` (also `ShipyardPlayTests.cs:284-286` asserts player and ship have none). It ignores detection (`IsTargetable`). Buildings, debris (no collider), ships, shield domes (no collider) are not damaged; a building collider in front of a meteor blocks the shot. `Pistol_CannotShootThroughThePlanet` (`CombatPlayTests.cs:63-77`).

### C2-6. Debris and kill rewards

See 3.5. Summary: kill reward = `Debris` pickup only. `ShootDown(true)` (turret/laser/missile/pistol) spawns one `Debris` of `debrisAmount`; nuke `Vaporize`, shield absorb, planet impact, asteroid impact spawn none. `Debris.Collect(Wallet)` -> `wallet.Add(int)` (single currency) -> `Stats.ResourcesCollected`.

Where "debris = ore" (Step 3) lands: `Debris.Collect` (`Debris.cs:113-121`; becomes the ore call on the new two-resource wallet), `PlayerInteractor.CollectNearby` toast/stat (`:130-134`), HUD prompt (`HudView.cs:1051-1060`) and resource HUD (`:383`), `MeteorConfig.debrisAmount` tooltip (`GameConfig.cs:181`) and values (cost redistribution is B's table), debris colour (`MaterialFactory.cs:183`) optional. Enemy drops (Step 7 "소량 광석") should reuse `Debris.Spawn(position, amount)` with a new per-enemy config amount; `Debris.Init` picks the nearest body itself.

Tests affected by the currency change (Step 3, not Step 7): `MeteorPlayTests.cs:333-359` (`before + 25`), `AsteroidWalkPlayTests.cs:527-531`, `ShipyardPlayTests.cs:74-135` (E priority + wallet deltas), plus nothing that only counts `Debris.All` (`CombatPlayTests:41,103`, `LaserPlayTests:127`, `MissileLauncherPlayTests:231`, `NukeWeaponPlayTests:103,206`, `ShieldGeneratorPlayTests:101`, `DefenseEffectsPlayTests:75`).

### C2-7. Time-step sensitivity (facts only; A designs the multiplier)

All of these read scaled `Time.deltaTime`; `dt` below = game seconds per frame (64x at 60 fps -> 1.067 s; 8x -> 0.133 s).

| Component | Per-Tick/frame limit | dt dependence | Swept? | Consequence at coarse dt |
|---|---|---|---|---|
| `Turret.Tick` (`Turret.cs:110-118`) | at most ONE shot per Tick (`fireTimer += 1/12` after shot, `-= dt x eff` only while `fireTimer > 0`) | cooldown linear; carry only fixes overshoot < one interval | n/a (hitscan, no raycast) | effective rate = min(12, 1/dt) shots/game-second: 8x -> 7.5/s, 16x -> 3.75/s, 64x -> 0.94/s. Aim step `540 x dt` snaps at large dt. Never "skips" a target. |
| `Laser.Tick` (`Laser.cs:136-138`) | none; damage = `40 x dt x eff` | linear | n/a | exact DPS at any dt; target chosen once per Tick, so range/death boundaries are quantised to dt; overkill past death is wasted |
| `MissileLauncher.Tick` (`:81,91-99`) | one missile per Tick | reload `-= dt x eff`, carry `+= 3` | n/a | rate preserved while dt < 3 s (3-frame quantisation at 64x averages out) |
| `Missile.Step` (`Missile.cs:111-165`) | 1 step per frame | `speed x dt` move, `Age += dt`, turn `360 x dt` | YES: relative segment vs sphere (`ShieldMath.SegmentSphereEntry`), target positions at start and end of frame | no tunnelling; at 64x only ~7 guidance steps in the 8 s life; point-flight (nuke) loops up to 4 waypoints per step (`StepPoint :173-202`) |
| `NukeSilo.Tick` (`NukeSilo.cs:58-104`) | one state transition chain per Tick; `refresh -= dt` so selection at most once per Tick; warning 3 s can finish and launch in the same Tick | `reload -= dt x PowerSatisfaction`, `warning -= dt` | detonation is a snapshot at the arrival frame | blast 400 m vs 48 m meteor movement per 64x frame: fine |
| `NukeWarhead.Guidance/Arrived` | uses `missile.Age` for the predicted target | - | - | prediction consistent in game time |
| `ShieldGenerator.Intercept` (`ShieldGenerator.cs:222-272`) | per meteor per frame, loops all domes | `model.Tick(dt, eff)` linear (600 s restart) | YES (segment vs dome sphere incl. dome motion) | no tunnelling |
| `Meteor.Advance` (`Meteor.cs:266-345`) | exact | `step = fallSpeed x dt` | YES: asteroid, dome, planet contact time interpolated incl. spin | exact (covered by `AsteroidPlanetUnchangedPlayTests`, `DropZonePlayTests` hitch cases) |
| `DetectionSystem.Update` | once per frame, caches by epoch | none | no | detection flips at frame granularity: up to `fallSpeed x dt` m late (48 m for small meteors at 64x) |
| `PistolWeapon.Update` (`PistolWeapon.cs:29-38`) | one shot per frame, `cooldown = 1/5` assigned (no carry) | `cooldown -= deltaTime` | n/a hitscan | per game-second rate falls once dt > 0.2 s |
| `WaveManager.Tick` | one wave per Tick | `TimeToNextWave -= dt` | n/a | harmless (interval 40 s, becomes 300 s) |
| `Debris.Fall` | Euler | `v += g dt; r -= v dt` | clamped at rest radius | fine |
| `PlayerController` (`PlayerController.cs:278`) / `SpaceshipSystem` (`SpaceshipSystem.cs:20,267`) | dt clamped to 0.05 s / 0.3 s | - | - | at high scale the player/ship advance less game time than the world (cross-lane A/E/G) |
| Engine | `ProjectSettings/TimeManager.asset`: Maximum Allowed Timestep 0.33333334, Fixed 0.02 (141120000/2822399), timeScale 1 | - | - | [INFERRED] Unity clamps frame delta by this value; whether scaled `Time.deltaTime` can reach 1.067 s at `timeScale = 64` must be checked in the Editor (A) |

No `FixedUpdate`, `Rigidbody`, `OnCollision*`, `OnTrigger*` in `Runtime` (grep): every combat interaction is analytic, so a central sub-stepping driver is feasible: every wrapper is `void Update() => Tick(Time.deltaTime)` (`Turret.cs:84`, `Laser.cs:85`, `MissileLauncher.cs:68`, `Missile.cs:105`, `NukeSilo.cs:42`, `ShieldGenerator.cs:164`, `Meteor.cs:260`, `Debris.cs:87`, `WaveManager.cs:47`, `Radar.cs:50`).

### C2-8. Recommended design for Step 7 defense changes (details in section 7)

Summary: add `ICombatTarget` (new), append `TurretTargetMode.EnemyFirst = 2`, add one multi-source `Select` overload and the 3-cycle `Next/Label`, give Laser/MissileLauncher a per-instance `TargetMode` through a small interface, generalise `Missile`/`Turret`/`Laser`/`MissileLauncher` to `ICombatTarget` while keeping Meteor-typed `Target` properties, restrict nuke to meteors + descending ships by `Kind`, add a ship detection list to `DetectionSystem` (same altitude rule), add a second HUD/world marker pool. Existing tests that must change: 3 methods. New tests: about 25-35.

---

## 7. Recommended design, risks, files to modify

### 7.1 Design (ordered)

1. `Core/CombatTarget.cs` (new): `CombatTargetKind`, `ICombatTarget`, `static class CombatTargets { public static readonly IReadOnlyList<ICombatTarget>[] Sources = { Meteor.Active, Enemy.Active, InvasionShip.Active }; }` (covariant `IReadOnlyList<out T>`; lists keep identity because `ResetStatics` clears instead of replacing; build lazily or in a static ctor after the enemy types exist).
2. `GameConfig.cs`: `TurretTargetMode { Nearest = 0, EarliestImpact = 1, EnemyFirst = 2 }`; fields `laser.defaultTargetMode`, `missileLauncher.defaultTargetMode` appended at group end; one migration entry (serialize new fields, preserve user values).
3. `TargetSelector.cs`: new overload over `IReadOnlyList<ICombatTarget>[]` sharing one comparator with the old `Select<T>` (extract a private `Better(...)`): Nearest -> distance; EarliestImpact -> (seconds, distance); EnemyFirst -> (enemy ? 0 : 1, then enemy: distance / non-enemy: (seconds, distance)). `Next` = Nearest -> EnemyFirst -> EarliestImpact -> Nearest. `Label` strings: keep each label <= 15 chars so the panel line `조준 기준  <label>  [T]` stays <= 27 chars: e.g. `"가장 가까운 것"`, `"적 우선 (운석은 그다음)"`, `"운석 우선 (먼저 닿는 순)"`.
4. `Meteor.cs`: `: ICombatTarget` + `Kind`, `HitRadius`, `Velocity => FallVelocity`, `IsPresent`.
5. `Turret/Laser/MissileLauncher`: `ICombatTarget` field, `CurrentTarget`, keep `Meteor Target => CurrentTarget as Meteor`; `Select(CombatTargets.Sources, ...)` with `targetMode`; Laser: replace the three `Meteor` uses (`reservedTarget`, `isActiveAndEnabled` -> `IsPresent`); `aimPoint = target.TargetPosition`. Defaults from config in `Awake` (Turret already; add for the other two).
6. `Missile.cs`: `ICombatTarget target`, `Init(ICombatTarget, ...)`, `radius = target.HitRadius + hitMargin`, `Target => target as Meteor`, add `CombatTarget`. `Step` math untouched.
7. `PlayerInteractor.cs`: `CycleAimedTurretMode` -> `CycleAimedPriority` over `AimedBuilding as IPrioritizedDefense` (Turret, Laser, MissileLauncher); silo branch stays first; keep a thin `CycleAimedTurretMode` alias only if a test needs it. Toast `"<DisplayName> 우선순위: <label>"`.
8. `HudView.cs`: mode text for Laser/Missile merged into their "표적" line, `CaptureTargetKey` gets `(int)mode` for them, `*.Target != null` -> `CurrentTarget != null` (6 sites).
9. `NukeTargeting/NukeWarhead`: candidates = `Meteor.Active` + descending `InvasionShip.Active`; internal list `List<ICombatTarget>`; `Vaporizes(ICombatTarget)` overload; ship damage policy via new `NukeConfig` fields appended at the end.
10. Pistol: no code change (enemy = `IDamageable` + collider on the root). Guard friendly fire: never put `IDamageable` on `Building`.
11. Debris: enemy kill -> `Debris.Spawn(TargetPosition, cfg.oreDrop)`; consider a pickup merge/cap.
12. Detection/markers: option (A) in C2-4; second HUD pool; `ImpactMarker.Show(CelestialBody, ...)`; ship `IsTargetable = IsAlive && descending && detected` (decide detection requirement).
13. Execution order for new movers: Enemy/InvasionShip `Update` at `[DefaultExecutionOrder(0..4)]`; their `Tick` must be callable directly (project convention: tests call `Tick/Step/Advance`).
14. TestWorld/F: add resets for new statics; keep spawners off in `CreateForTests`.

### 7.2 Files to modify (anchors)

| File | Change |
|---|---|
| `Runtime/Core/CombatTarget.cs` | NEW |
| `Runtime/Core/TargetSelector.cs` | overload + `EnemyFirst` + `Next/Label` (`:54-102`) |
| `Runtime/Config/GameConfig.cs` | enum `:13-19`; `LaserConfig :283-290`, `MissileLauncherConfig :266-276` (append); NukeConfig ship policy (append) |
| `Editor/GameConfigMigrations.cs` | new Step 23+ (serialize new fields) |
| `Runtime/Meteors/Meteor.cs` | interface + 4 members (`:42` and near `:165-166`) |
| `Runtime/Buildings/Turret.cs` | `:20,80,99,107` |
| `Runtime/Buildings/Laser.cs` | `:25-26,50,98-101,113-120` |
| `Runtime/Buildings/MissileLauncher.cs` | `:21,41,83,118,130` + Awake default |
| `Runtime/Buildings/Missile.cs` | `:23,38,41,65-76,127-151` |
| `Runtime/Core/NukeTargeting.cs` | `:17,26-44` |
| `Runtime/Buildings/NukeWarhead.cs` | `:19,57-73` |
| `Runtime/Meteors/DetectionSystem.cs` | ship list/evaluate/CopySoonest (additive) |
| `Runtime/Player/PlayerInteractor.cs` | `:41-45,63-71,84-87` |
| `Runtime/UI/HudView.cs` | `:470-516,628-657,837-902,975-978` (+ marker pool) |
| `Runtime/UI/ImpactMarker.cs`, `ImpactMarkerView.cs`, `Runtime/Config/PrefabCatalog.cs`, `Editor/PrefabFactory.cs`, `Editor/MaterialFactory.cs` | landing marker for ships |
| `Runtime/UI/HudStatusPanel.cs`, `HudLayout.cs`, `HudConfig` (E) | alert row / layout limits |
| `Tests/PlayMode/TestWorld.cs` | reset/dispose new registries; `FakeInput` only if new input keys are added |

### 7.3 Tests

Edit (3): `TargetSelectorTests.ModeTexts_AndTheCycle_AreFixed` (`:268-286`), `TurretTargetingPlayTests.PressingT_CyclesTheModeOfTheAimedTurretOnly_...` (`:391-488`), `DefenseBuildPlayTests.MissileLauncherAndLaser_AlwaysPickTheNearestMeteor_...` (`:289-315`). Add (EditMode, with a `SimEnemy : ICombatTarget` double): mixed-list Nearest / EarliestImpact / EnemyFirst, fallback when no enemy, landed ship `+inf` never preferred, enemy ties, 3-cycle labels, meteor-only parity of the new overload vs the old `Select<T>` (randomised cross-check). Add (PlayMode): each of Turret/Laser/MissileLauncher kills an enemy; the 3 modes on one scene per building; T cycles all three buildings and refreshes the cached HUD text; nuke ignores a ground enemy cluster and includes a descending ship; pistol damages an enemy and not a building; ship detected at `altitude <= 500 + 1000 N` with early-warning seconds = altitude / speed; marker pool counts; enemy kill drops debris.

### 7.4 Risks (with mitigation)

1. **Spec ambiguity on the default rule** (item 3 of TL;DR): if "soonest to hit the surface" is meant as the new default for all three, then ~12 tests that pin Nearest for Laser/Missile/Turret defaults change (`LaserPlayTests`, `MissileLauncherPlayTests`, `DefenseBuildPlayTests`, `CombatPlayTests`, `Phase4MissilePlayTests` setups). Recommend keeping Nearest as default.
2. **Target flip-flop for moving enemies** (stateless selector). Mitigation: optional hysteresis parameter (keep current target if still eligible and `dist <= best * 1.1`), default off so `TargetSelectorTests` jitter tests stay valid; enable for the enemy class only.
3. **Occlusion**: turrets/lasers/missiles reach ground targets beyond the geometric horizon (~265 m). Optional eligibility check.
4. **Performance**: O(turrets x enemies) per frame (20 x 100 = 2000 evaluations) is negligible; `Physics.SyncTransforms` per Hitscan with ~100 moving enemy colliders and `Debris.All` O(N) scan are the real costs; measure in Step 8.
5. **Laser power reservation with enemies**: enemies are not detection-gated, so there is no radar feedback for them, but a laser permanently engaged on a siege draws 18 continuously. Expected.
6. **Test isolation**: new static registries and spawners (TestWorld, default-off flags).
7. **HUD capacity**: defense panel is full; priority text must be merged, alert row affects layout tests owned by E.
8. **Time scale**: turret throughput collapses above ~5x unless sub-stepped; any x64 plan must either sub-step defense Ticks or accept reduced DPS (A).
9. **Friendly fire** if `Building : IDamageable` (C1).
10. **Nuke vs ships**: `minimumTargets 3` blocks single-ship engagement.

### 7.5 Cross-area facts noticed

- (A) `Maximum Allowed Timestep` 0.333 s; `SettingsMenu` pauses with `Time.timeScale` and restores `previousTimeScale`; player clamps dt to 0.05 s, ship to 0.3 s.
- (B/C1) `GameConfigMigrations` pins YAML order per group; `Building` has no health and `Break()` is the only damage path (`Building.cs:149-165`); `ImpactResolver` destroys buildings outright.
- (D) `Hitscan` buffer 64 and `SyncTransforms` per call; trees/ore with colliders interplay.
- (E) `IInputSource` has 23 members (`GameInput.cs:8-35`) and `FakeInput` (`TestWorld.cs:10`) implements it; number keys 1-9,0,-,=,[,],N are the build menu (`GameInput.cs:53-66`) and `NumberPressed` is also read while the menu is open only (`BuildController.cs:84-103`); R is GameOver-only today; X is ship-assist only.
- (G) The invasion ship needs its own descent toward a landing point on planet or asteroid; `Meteor` only falls to the planet centre. `Fx.MeteorBurst/Impact/Spark/DefenseShot/Tracer/NukeBurst` are the only combat FX entry points (`Fx.cs:9-36`).

### 7.6 Where the spec and the code disagree (for the lead)

1. "운석의 기존 '가장 먼저 지표에 닿을' 규칙 유지": the code default for ALL three defenses is Nearest; EarliestImpact is only the Turret's optional T-toggle (`Turret.cs:25`, `GameConfig.cs:224`, `Laser.cs:100`, `MissileLauncher.cs:83`). Nothing is "currently soonest-impact" by default.
2. "포탑·레이저·미사일 ... T키로 우선순위 전환": today T switches only the Turret, and `DefenseBuildPlayTests.cs:289-315` explicitly pins "T only on the turret; laser/missile fixed to nearest meteor". Needs a deliberate test update.
3. T cycle today is 2-state (`TargetSelector.Next`, test "두 번 누르면 제자리" `TargetSelectorTests.cs:283`); spec wants 3 modes.
4. "핵은 운석과 하강 중인 침공 우주선만 표적": the nuke requires >= 3 small/medium meteors (`minimumTargets`, `NukeTargeting.cs:32`), excludes Large entirely, and `Detonate` only affects meteors. A lone ship cannot trigger it and nothing defines ship damage.
5. "레이더: 침공 우주선을 탐지 범위에 따라 미리 탐지": radar range today is an altitude/zone rule keyed to a PLANET-local predicted impact point; asteroid landings are not covered (known limitation, `DevNotes.md:45`), and there is no 3D "detection range".
6. "하강 중인 침공 우주선은 방어시설로 격추 가능": no ship exists; `TargetSelector` treats `SecondsToImpact` 0 as "already landed", so a landed ship returning 0 would become the most urgent target; a ship must return +inf when not descending.
7. "우측 위 HUD에 침공 경보 표시 추가": the top-right area (wave panel 430x92 + status panel) is layout-pinned by tests (`HudLayout.cs:73,111-137`, `GameConfig.cs:654-658`); adding a row forces `ShieldListLimit` 5 -> 4 (owner E).
8. "플레이어 권총도 적에게 피해": already true for any `IDamageable` with a collider; needs no pistol change, but `Building` must not become `IDamageable`.
9. "격추한 운석 파편 = 광석": debris is picked up by pressing E, not auto-credited; nuke kills give no debris.

### 7.7 Open questions for the lead

1. Is "운석 우선" = soonest-impact meteor (my reading, = existing EarliestImpact) or nearest meteor? Is "적 우선" a priority (fall back to meteors when no enemy in range, my reading) or exclusive?
2. Should T cycle the SAME 3 modes on Turret, Laser and MissileLauncher, and should the Laser/Missile default stay Nearest (recommended; keeps about 12 existing tests valid)?
3. Do ground/air enemies need detection (radar) to be targetable? (Recommendation: no, `IsTargetable = IsAlive`.) Do descending ships need detection? (Recommendation: yes, same altitude rule, otherwise no early warning.)
4. Nuke vs ships: does a ship count as N meteors for `minimumTargets 3`? Is a ship vaporized, or damaged like Large (`min(300, hp-1)`)? Does the blast hurt ground enemies/buildings (today: only meteors)?
5. Keep `Turret/Laser/MissileLauncher/Missile.Target` Meteor-typed plus new `CurrentTarget` (zero test churn) or retype (about 9 test lines + CS0252 warning)?
6. Should defenses require line of sight against the planet horizon for ground targets (optional; today none)?
7. Where does the "침공 경보" HUD live (third line in the wave panel vs conditional status row)? Owner E.
8. Do enemy kill drops use `Debris` (needs a pickup cap/merge) or an immediate wallet credit?
9. Enemy target stickiness: accept stateless flip-flop, or add optional hysteresis for the enemy class?
10. Will `Time.timeScale` be the multiplier mechanism? If so does `Time.maximumDeltaTime` need raising, and will defense Ticks be sub-stepped (turret fires one shot per Tick)? Owner A.
