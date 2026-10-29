## TL;DR

Area C1: building lifecycle / HP / game over / player health / spawn + start state / placement pipeline. Repo HEAD 7c5c01f ([4차-5단계]), tree clean. Tags: [V]=read those lines, [I]=inferred.

1. **No HP exists for buildings or the player.** `Building` has only `IsDestroyed`, `Break()` (meteor/destroy path, fires `Destroyed`, `Stats.BuildingsDestroyed++`) and `Dismantle()` (silent removal, no event, no stat) `Assets/Scripts/Runtime/Buildings/Building.cs:36,149-180` [V].
2. **Only `Meteor` implements `IDamageable`** (`Meteor.cs:42`). `PistolWeapon.Fire` damages whatever `GetComponentInParent<IDamageable>()` finds (`PistolWeapon.cs:56-57`). So `Building`/player must NOT implement `IDamageable` (pistol friendly fire; `ShipyardPlayTests.cs:284-286` asserts player+ship have none). Use a separate interface (suggest `IHealthTarget`) for things enemies may hurt. [V]
3. **Name clash:** `ShieldGenerator` already has `Health/MaxHealth/HealthRatio/SetHealth` = dome HP (`ShieldGenerator.cs:74-76,179`). Building HP must be named differently (suggest `HitPoints/MaxHitPoints`) or CS0108 warning (spec requires 0 warnings). [V]
4. **운석 충돌 파괴 규칙 (keep as is):** `Meteor.Impact` -> `ImpactResolver.Resolve(body,point,damageRadius,planetDamage)`: every non-destroyed `Building` on the SAME body whose pivot is within surface distance `<= damageRadius` (inclusive; 8/16/30 m small/medium/large; footprint and HP ignored) gets `Break()`; planet loses 25/80/220 life only if body is `Planet`. Shield dome intercept happens earlier (`Meteor.cs:299-306`). `ImpactResolver.cs:16-38`, `Meteor.cs:403-420`, asset values `GameConfig.asset:74-94`. [V]
5. **Game over = planet death only:** `Planet.Died` -> private `GameManager.OnPlanetDied` (`GameManager.cs:322-330`): State=GameOver, `Waves.Running=false`, `Ships.Cancel()`, `UnlockCursor()`, `StateChanged`. R restarts only in GameOver (`GameManager.cs:337-341`) via `SceneManager.LoadScene` (`:383-387`). `Building.Destroyed` has ZERO subscribers anywhere (`Building.cs:104,163`). Turrets, meteors, planet spin keep running after game over (no State gate). [V]
6. **HQ game over:** register HQ with GameManager in `Headquarters.OnEnable`; GameManager subscribes `hq.Destroyed` (raised only by `Break()`, never by `Dismantle()`/teardown) and calls one new `EndGame(GameOverReason)` shared with `OnPlanetDied`. HUD text "행성이 파괴되었습니다" is hard-coded (`HudView.cs:1260`) -> needs reason. [V]
7. **R conflict is only a UX race:** repair `R` and restart `R` are the same key but restart is gated by State==GameOver and repair by `PlayerControlActive` (needs Playing) so they never both act. Risk: R pressed for repair on the first frame after HQ dies -> instant restart. Add separate `IInputSource.RepairPressed` + ~1 s unscaled grace before accepting restart. `IInputSource` has exactly one test implementer, `FakeInput` (`TestWorld.cs:10-37`). [V/I]
8. **Start state today:** nothing pre-built (`DefenseScenarioPlayTests.cs:92` asserts `Building.All.Count==0`), wallet 400 (`GameConfig.asset:342`), player at `ChooseSpawnDirection()` (sun direction pushed >=25 deg off spin poles), `DropZone` center = that same point. `CreateForTests` defaults spawnPlayer/runWaves/spawnAsteroids to false -> make HQ spawn opt-in the same way (`withHeadquarters`) or hundreds of TestWorld tests break. [V]
9. **Player stands exactly on the HQ point** unless offset: spawn the player at `hqFootprint + ~3 m` along a tangent. DropZone center must stay the HQ center. [I]
10. **Real build API for the starting base:** `Buildings.EvaluateAt(body, point, forwardHint, playerPosOrNull, kind)` -> `Buildings.Place(kind, placement)` (pays `CostOf`) -> `Wiring.TryConnect(a,b,out WireCheck)` (needs `WireCountOf<WireCapacity` both ends, anchor length<=100 m, cost ceil(len/25)). Worked example already exists: `DefenseScenarioPlayTests.ConstructBase` (`:172-253`). Current costs: 2 turret 160 + 2 extractor 120 + >=4 wires ~ 284-288 <= 400. [V]
11. **Placement has no slope, no player-overlap, no terrain/node check** (analytic sphere). `Place` (`BuildingService.cs:189-199`) is the single funnel (player, auto-pole, tests) -> put the Step-4 node-clearing hook + a `Placed` event there. `CostOf` / `FootprintConfig.RadiusOf` / `PrefabCatalog.GetBuildingPrefab` have `default:` fallbacks that silently alias an unknown kind to turret/turret/null; test helper `DefenseBuildPlayTests.ComponentOf` defaults to `Extractor`. Add explicit HQ cases everywhere. [V]
12. **Demolition guard** belongs in `BuildingService.TryDemolish` + a virtual `Building.DemolishBlockReason` (HQ: always; `NukeSilo`: State Warning/Launching), NOT inside `Dismantle()` (used by TryUpgrade, pole rollback, ~30 tests incl. `HudTargetCachePlayTests.cs:94` over every kind). `Dismantle()` already removes wires and refunds `Link.Cost` (`Building.cs:178`, `PowerNetwork.cs:347-362`); body refund is not done today. [V]
13. **HUD target panel:** zero-GC key `HudTargetKey` filled by `CaptureTargetKey` (`HudView.cs:590-717`), text rebuilt only when key changes (`:437-585`). HP must be added to the key BEFORE the LaunchPad early return (`:595`). Panel sizes 470x160 / 540x188 are pinned by `HudLayoutTests.cs:292-320`, `HudLayoutPlayTests.cs:241-243`, `VisualSmokePlayTests.cs:262-268`; big panel top (y=446) clears status panel bottom (440) by only 6 px -> fold HP into the title line, put `[R] 수리` / `[X] 철거` progress in the existing Prompt line. Free HUD band for a Vitals panel: y 148..223 under TopLeft (1080p canvas). [V]
14. **Pinned counts break when `BuildingKind.Headquarters` (value 14) is appended:** `BuildToolEnumTests.cs:24`, `RelayRulesAndTextTests.cs:44-49,122`, `TransmissionBuildPlayTests.cs:177-178`; loops over all kinds in `AsteroidBuildRulesPlayTests`, `AsteroidFacilitiesPlayTests.cs:131`, `FootprintPlayTests`, `DefenseBuildPlayTests.cs:168`, `HudTargetCachePlayTests.cs:84` stay green only if HQ behaves like a normal placeable building (prefab with exactly 1 root Collider, cost 0, footprint <= 5.9 m recommended). Game-scene tests with pinned building counts: `DefenseScenarioPlayTests.cs:92`, `PerfWorld.cs:52`/`FinalPerformancePlayTests.cs:744`, `Phase3PerformancePlayTests.cs:204,217,341`. [V]
15. **`TryUpgrade` destroys the old GameObject and instantiates a new one** (`BuildingService.cs:241-247`) -> HP would reset to full (free repair exploit); carry HP ratio over. [V]
16. **Meteor vs HQ risk:** DropZone center == HQ and impact targets are area-uniform in the zone (300 m at start) -> per meteor P(hit HQ pivot within r) = (r/R)^2 = 0.07 / 0.28 / 1.0 % (small/medium/large) at t=0, falling as the zone grows. Rule stays per spec; flag to the human. [I]

---

## 1. Inventory

Paths are repo-relative to `C:\Unity\ProjectMeteor`. "Test-only" marks test infrastructure.

### 1.1 Building lifecycle / placement (runtime)
| File | Role | Key lines |
|---|---|---|
| `Assets/Scripts/Runtime/Buildings/Building.cs` | abstract base; static `All`; `Break`, `Dismantle`, `Destroyed` event, `WireCapacity`, `FootprintRadius`, `Production/Consumption` | enum 11; All 17; IsDestroyed 36; WireCapacity 61; FootprintRadius 73-82; Destroyed 104; OnEnable/OnDisable 121-137; OnRemoved 144; Break 149-165; Dismantle 168-180 |
| `.../Buildings/BuildingService.cs` | `gm.Buildings`: CostOf, PrefabOf, Evaluate/EvaluateAt, HasClearance, Blocker, ShipBlocks, UpgradeBlocker, Place, TryUpgrade | 41-62, 64-68, 71-126, 138-175, 181-186, 189-199, 202-250 |
| `.../Buildings/BuildController.cs` | player input -> placement/wire/upgrade (B menu, digits, wheel, LMB place, RMB cancel, `U`) | Update 66-133; U at 83; UpdatePlacement 191-201; TryPlaceCurrent 204-223; TryUpgradeAimed 494-501 |
| `.../Buildings/WireService.cs` | `gm.Wiring`: Check/TryConnect/TryRemove/CheckNewPole/TryConnectNewPole/PickWire | 43-58, 61-77, 80-83, 107-154, 162-189 |
| `.../Buildings/PowerNetwork.cs` | `gm.Power`: Links, Connect/Disconnect/RemoveBuilding/Replace, grids, `ObserveSettings` | Link 18-37; WireCountOf 262-270; Connect 312-321; Disconnect 330-341; RemoveBuilding 347-362; Replace 365-374; ObserveSettings 156-183; Refresh 383-425 |
| `.../Meteors/ImpactResolver.cs` | meteor impact -> `Break()` buildings + planet damage | 16-38 |
| `.../Meteors/Meteor.cs` | only `IDamageable`; `Advance`, `Impact`, `ImpactAsteroid` | class 42; Advance 266-327; Impact 403-420; ImpactAsteroid 427-458 |
| `.../Planet/Planet.cs` | `Life/MaxLife`, `ApplyDamage`, `SetLife`, `LifeChanged`, `Died` | 31-32, 46-47, 139-153 |
| `.../Game/GameManager.cs` | singleton; `Awake` wires everything; `State`, `PlayTime`, `Toast`, `Restart`, `OnPlanetDied`, `SpawnPlayer`, `ChooseSpawnDirection`, `CreateForTests` | Awake 169-248; SpawnPlayer 295-308; ChooseSpawnDirection 311-315; OnPlanetDied 322-330; Update 332-352; Toast 377-381; Restart 383-387; CreateForTests 153-167 |
| `.../Game/Wallet.cs` | single int wallet: `Amount`, `Changed`, `CanAfford`, `Add`, `TrySpend` | 6-34 |
| `.../Game/IDamageable.cs` | `bool IsAlive; void TakeDamage(float)` | 4-8 |
| `.../Config/GameConfig.cs` | `PlayerConfig` 107-128, `PistolConfig` 130-136, `WaveConfig` 138-158, `DropZoneConfig` 164-170, `MeteorConfig` 172-194, `BuildConfig` 508-526, `FootprintConfig` 563-604, `EconomyConfig` 606-610, `FxConfig` 612-643 (`toastSeconds` 637), `HudConfig` 651-678 |
| `.../Config/PrefabCatalog.cs` | prefab slots; `GetBuildingPrefab(kind, extractorLevel)` | 12-13 (playerPrefab), 89-109 |
| `.../Buildings/BuildingRules.cs` | `AllowedOn` always true | 16-19 |
| `.../Core/BuildRules.cs` | `RequiredDistance`, `IsFarEnough` | 10-19 |
| `.../Buildings/Extractor.cs`, `Turret.cs`, `NukeSilo.cs`, `ShieldGenerator.cs`, `LaunchPad.cs` | subclasses relevant to HP/guards | NukeSilo `State` 32 (`NukeState` 5); ShieldGenerator Health 74-76; LaunchPad static list + `OnRemoved` 15-98 |

### 1.2 Player
| File | Role | Key lines |
|---|---|---|
| `.../Player/PlayerController.cs` | kinematic spherical controller; no HP; `PlaceOnSurface`, `EnterBody`, `BeginRide/EndRide`; building push-out `ResolveObstacles` | PlaceOnSurface 167-189; EnterBody 198-223; Update 262-279; ResolveObstacles 378-424 |
| `.../Player/PlayerInteractor.cs` | `AimedBuilding` (Hitscan, `interactRange` 14 m), E (ship/debris), T (turret mode / nuke auto) | 17, 28-46, 89-93 |
| `.../Player/PistolWeapon.cs` | `IDamageable` hit | 24-39, 42-59 |
| `.../Player/Hitscan.cs` | nearest collider ray, ignores shooter root | 11-32 |
| `.../Player/PlayerCameraRig.cs` | camera from `gm.MainCamera`; `AimRay` | 35-43, 125-138 |
| `.../Game/GameInput.cs` | `IInputSource` (R=`RestartPressed` line 21/120, X=`AssistTogglePressed` 33/141, U 19, T 20, digits 24) | 8-35, 68-90, 94-143 |
| `Assets/Scripts/Editor/ArtPrefabs.cs` | `BuildPlayer`: root Player + PlayerController, PlayerCameraRig, PistolWeapon, PlayerInteractor, BuildController, CapsuleCollider 0.4x1.8 + Model child | 477-517 |

### 1.3 HUD
| File | Role |
|---|---|
| `.../UI/HudView.cs` (1270 lines) | canvas built in code (`BuildUi` 212-310); `RefreshNow` 323-345; `RefreshTopBars` 371-435 (wallet 380-384, power 386-395, planet life 397-408, wave 410-421); `RefreshTarget` 437-585; `CaptureTargetKey` 590-717; `WireUsageLine` 723-734; `RefreshPrompts` 1012-1065 (toast 1061-1064); `RefreshGameOver` 1242-1264 |
| `.../UI/HudTargetKey.cs` | reusable char-buffer key (`Begin/Add*/Changed/Invalidate`), no alloc |
| `.../UI/HudText.cs` | pure string builders (integer inputs) |
| `.../UI/HudLayout.cs` | pure `UiBox` layout; `TargetSize` 470x160, `TargetSizeLarge` 540x188 (84-86); `BuildMenuToolCount=15` (91); `Panels(canvas,hud)` 214-229 (11 panels) |
| `.../UI/HudStatusPanel.cs` | per-row integer-keyed status panel (reference pattern) |

### 1.4 Editor / assets
`Assets/Scripts/Editor/PrefabFactory.cs` (`Populate` 15-78), `ArtPrefabs.cs`, `PrototypeBuilder.cs` (`BuildAll` 40-63, `BuildScene` 140-226), `GameConfigMigrations.cs` (22 steps; Steps 19-22 at 145-161 are the "new group, assign default" pattern), `Assets/Settings/GameConfig.asset` (schemaVersion 22), `Assets/Scenes/Game.unity` (GameManager spawnPlayer/runWaves/spawnAsteroids/lockCursor all 1, lines 354-357).

### 1.5 Test infrastructure (this area)
`Assets/Scripts/Tests/PlayMode/TestWorld.cs` (FakeInput 10-37, `Create` 74-85, `ResetStatics` 98-105, `SpawnBuilding` 202-225, `SpawnPlayer` 282-289, `CreateCamera` 291-297, `Dispose` 319-357), `GameSceneDecor.cs`, `PerfWorld.cs`.

---

## 2. Key APIs (exact signatures)

```csharp
// Building.cs
public enum BuildingKind { Extractor, Turret, MissileLauncher, Laser, ShieldGenerator, Radar, Pylon, LaunchPad, Transmitter, Receiver, WirePoleMk1, WirePoleMk2, WirePoleMk3, NukeSilo }  // NukeSilo == 13; append only
public abstract class Building : MonoBehaviour {
  public static readonly List<Building> All;
  public abstract BuildingKind Kind { get; }  public abstract string DisplayName { get; }
  public virtual float Production => 0f;      public virtual float Consumption => 0f;
  public bool IsDestroyed { get; private set; }
  public CelestialBody Body { get; }          public int NodeId => GetInstanceID();
  public Vector3 WireAnchorPosition { get; }
  public virtual int WireCapacity => WireSettings().buildingCapacity;   // 1 by config wire.buildingCapacity
  protected virtual int FootprintLevel => 1;  public float FootprintRadius { get; }
  public PowerGrid Grid { get; }              public float PowerSatisfaction { get; }
  public event Action<Building> Destroyed;    // invoked ONLY in Break(); no subscribers today
  protected void NotifyPowerChanged();
  protected virtual void OnEnable();  protected virtual void OnDisable();  protected virtual void OnRemoved(); // OnRemoved called by BOTH Break and Dismantle
  public void Break();        // IsDestroyed=true; All.Remove; OnRemoved; Power.RemoveBuilding (refunds wires); Stats.BuildingsDestroyed++; Fx.Spark; Destroyed?.Invoke; Destroy(go)
  public void Dismantle();    // IsDestroyed=true; All.Remove; OnRemoved; Power.RemoveBuilding (refunds wires); Destroy(go). NO event, NO stat
  public void SetHighlight(Color? emission);
}

// BuildingService.cs (gm.Buildings)
public enum PlaceResult { NoSurface, NoPrefab, TooFar, TooClose, NotEnoughResources, NotAllowedOnBody, Ok }
public struct Placement { PlaceResult Result; Vector3 Point, Normal; Quaternion Rotation; CelestialBody Body; bool IsValid; }
public int CostOf(BuildingKind kind);                       // default: => cfg.turretCost  (!)
public GameObject PrefabOf(BuildingKind kind);              // => gm.Catalog.GetBuildingPrefab(kind, 1)
public Placement Evaluate(Ray aim, Vector3? playerPosition, Vector3 forwardHint, BuildingKind kind);
public Placement EvaluateAt(Vector3 point, Vector3 forwardHint, Vector3? playerPosition, BuildingKind kind);
public Placement EvaluateAt(CelestialBody body, Vector3 point, Vector3 forwardHint, Vector3? playerPosition, BuildingKind kind);
public float FootprintOf(BuildingKind kind, int extractorLevel = 1);
public bool HasClearance(CelestialBody body, Vector3 point, float radius, Building ignore = null);  // Blocker==null && !ShipBlocks
public Building Blocker(CelestialBody body, Vector3 point, float radius, Building ignore = null);
public bool ShipBlocks(CelestialBody body, Vector3 point, float radius);
public Building UpgradeBlocker(Extractor extractor);
public Building Place(BuildingKind kind, Placement placement);                  // null on any failure
public bool TryUpgrade(Extractor extractor, out string message);

// WireService.cs (gm.Wiring)
public WireCheck Check(Building a, Building b, out double length, out int cost);
public bool TryConnect(Building a, Building b, out WireCheck result);
public bool TryRemove(Building a, Building b, out int refund);
public WireCheck CheckNewPole(Building first, Placement placement, out double length, out int wireCost, out int totalCost);
public bool TryConnectNewPole(Building first, Placement placement, out WireCheck result, out Building pole);
public int CostOf(double length);   // ceil(length / wire.metersPerCost 25)

// PowerNetwork.cs (gm.Power)
public bool Connect(Building a, Building b, int cost = 0);                      // raw, no rules
public bool Disconnect(Building a, Building b, out int refund);                 // refunds Link.Cost via refundSink
public int  RemoveBuilding(Building b);                                         // removes all links, refunds sum, MarkLinksDirty
public void Replace(Building oldBuilding, Building newBuilding);
public int  WireCountOf(Building b);
public IReadOnlyList<Link> Links; public void MarkDirty(); public void MarkLinksDirty();

// GameManager.cs
public enum GameState { Playing, GameOver }
public GameState State { get; private set; }  public double PlayTime { get; }
public event Action<GameState> StateChanged;
public bool InputLive;  public bool PlayerControlActive => InputLive && !ModalOpen;
public Wallet Wallet; PowerNetwork Power; BuildingService Buildings; WireService Wiring; PlayerController Player; GameStats Stats; DropZone DropZone; Planet Planet; PrefabCatalog Catalog; GameConfig Config;
public void Toast(string message);  public string ToastText; public bool ToastVisible;   // ONE slot, last write wins, unscaled-time expiry (fx.toastSeconds 2.5)
public void Restart();   // Ships.Cancel(); SceneManager.LoadScene(activeScene.name)
public static GameManager CreateForTests(GameConfig, PrefabCatalog, bool withWaves=false, bool withPlayer=false, bool withAsteroids=false);
void OnPlanetDied();     // private
public sealed class GameStats { WavesStarted, MeteorsSpawned, MeteorsShotDown, MeteorImpacts, MeteorsAbsorbed, AsteroidImpacts, BuildingsDestroyed, ResourcesCollected }  // GameManager.cs:29-41

// Planet.cs
public float Life, MaxLife; float LifeRatio; bool IsDead;
public void ApplyDamage(float amount); public void SetLife(float life);
public event Action<float,float> LifeChanged; public event Action Died;

// IDamageable.cs
public interface IDamageable { bool IsAlive { get; } void TakeDamage(float amount); }

// PlayerController.cs
public void PlaceOnSurface(Vector3 direction);                                  // planet, world direction from center
public void PlaceOnSurface(CelestialBody target, Vector3 direction);
public void EnterBody(CelestialBody target, Vector3 localDirection, float altitude, Vector3 worldFacing);
public bool IsRiding; CelestialBody CurrentBody; float Altitude;

// PlayerInteractor.cs
public Building AimedBuilding { get; private set; }                             // Hitscan.Cast(rig.AimRay, player.interactRange=14, ...)

// GameInput.cs IInputSource (R/X/U/T members)
bool RestartPressed; bool AssistTogglePressed; bool UpgradePressed; bool TargetModePressed; int NumberPressed; ...

// HudView.cs
public void RefreshNow(); public int TargetRebuildCount; public bool LegacyTargetRefresh;
// HudTargetKey: Begin(); Add(bool|int|float,string fmt="0.#"|double,string fmt|string); bool Changed(); Invalidate();

// PrefabCatalog.cs
public GameObject GetBuildingPrefab(BuildingKind kind, int extractorLevel = 1);   // default: => null
// GameConfig.cs
public float FootprintConfig.RadiusOf(BuildingKind kind, int extractorLevel = 1); // default: => turret
```

Existing conventions to copy: `Tick(float dt)` public + `Update(){Tick(Time.deltaTime);}` so tests drive time directly (`Turret.cs:84-90`, `NukeSilo.cs:42,58`); static lists reset by `[RuntimeInitializeOnLoadMethod(SubsystemRegistration)]` (`Building.cs:116-117`, `LaunchPad.cs:37-38`); new config group = `[Serializable] class` + field on `GameConfig` with initializer + a `GameConfigMigrations.Step` that assigns the code default (`GameConfigMigrations.cs:145-161`) + update `GameConfigMigrationTests.cs:506-...`.

---

## 3. Control / data flow

### 3.1 Placement (player)
`BuildController.Update` (66-133): if `!gm.PlayerControlActive || player.IsRiding` -> hide preview, return. B toggles menu; `U` -> `TryUpgradeAimed()` runs even with menu closed (line 83); digits/wheel select tool; RMB cancels.
For a placement tool `UpdatePlacement(kind)` (191-201):
1. `gm.Buildings.Evaluate(rig.AimRay, player.position, player.forward, kind)` -> `CelestialBody.RaycastNearest` over all bodies else `NoSurface`; then `EvaluateAt(body, hitPoint, ...)` (`BuildingService.cs:71-126`).
2. `EvaluateAt` order: `Point=body.SurfacePointBelow`, `Normal=UpAt`, `Rotation=SurfaceRotation(normal, forwardHint)`; `PrefabOf==null` -> NoPrefab; `!BuildingRules.AllowedOn` -> NotAllowedOnBody (never); `playerPosition` given and `Distance(player, Point) > build.buildRange (30)` -> TooFar; `!HasClearance(body, Point, footprint.RadiusOf(kind,1))` -> TooClose (any `Building.All` on same body with centre distance < r1+r2+gap(1.0), or a LANDED ship within `spaceship.footprintRadius`); `!Wallet.CanAfford(CostOf(kind))` -> NotEnoughResources; else Ok. No slope, no player-overlap, no terrain height, no resource-node test.
3. Ghost: `preview.Show(prefab, placement, catalog)`.
4. LMB (`FirePressed`) -> `TryPlaceCurrent` (204-223): invalid -> `Toast(Describe(result))`; else `Buildings.Place(kind, LastPlacement)` (189-199): re-checks `IsValid`, `Body`, `AllowedOn`, `HasClearance`; `prefab!=null && Wallet.TrySpend(CostOf(kind))`; `Instantiate(prefab, Point, Rotation, Body.transform)`; `go.name=prefab.name`; returns `GetComponent<Building>()`. Then `Toast(name + " 건설 (-cost)")`.
5. Registration side effects: only `Building.OnEnable` (`All.Add`, `Power.MarkLinksDirty()`) and `Wallet.Changed`. No `Placed` event, no PowerNetwork registration call (a building is a graph node automatically through `Building.All`, `PowerNetwork.Refresh` 383-425), no wire hook (a new building is its own 1-node grid until wired).
6. Wires: `WireService.Check` (43-58): same body, not duplicate, length (anchor to anchor, `WireMath.Length`) <= 100 m (pylon-pylon 300), `WireCountOf(a) < a.WireCapacity`, same for b, `Wallet.CanAfford(ceil(len/25))`. `TryConnect` pays then `Power.Connect(a,b,cost)`; `Link.Cost` remembers the price.
7. Upgrade (`TryUpgrade`, 202-250): `Extractor` only; checks level/prefab/`UpgradeBlocker`/`TrySpend(NextUpgradeCost)`; `Instantiate(next-level prefab, old pos/rot/parent)`; `Power.Replace(old,new)` (moves links); `old.Dismantle()`. NEW GameObject -> any per-instance state (HP) is lost.

### 3.2 Destruction / removal (all callers)
| Caller | Method | Notes |
|---|---|---|
| `ImpactResolver.Resolve` (`:31`) <- `Meteor.Impact` (`Meteor.cs:414`) and `Meteor.ImpactAsteroid` (`:438`) | `Break()` | iterates a copy of `Building.All` |
| `BuildingService.TryUpgrade` (`:247`) | `Dismantle()` | old extractor, after `Power.Replace` so no wires to refund |
| `WireService.TryConnectNewPole` (`:147`) | `Dismantle()` + manual `Wallet.Add(poleCost)` | rollback |
| tests | both, plus `Object.DestroyImmediate` (`TestWorld.Dispose` 338-343) | external Destroy -> `OnDisable` only does `MarkLinksDirty` (`Building.cs:128-137`) |
Both methods: `IsDestroyed=true` first (idempotent guard), `All.Remove`, virtual `OnRemoved()` (Radar/LaunchPad/RelayNode clean static lists/ship), `Power.RemoveBuilding(this)` -> removes every link touching it and refunds the sum of `Link.Cost` through the `GameManager.Awake` lambda (`GameManager.cs:186-190`: `Wallet.Add(refund); Toast("전선 환불 +N")`); `Destroy(gameObject)` (applied at frame end). Only `Break()` increments `Stats.BuildingsDestroyed`, plays `Fx.Spark`, and raises `Destroyed`.

### 3.3 Meteor -> buildings -> planet -> game over
`Meteor.Advance(dt)` (266-327): shield dome intercept first (`ShieldGenerator.Intercept`, 299-306), then asteroid hit (`ImpactAsteroid` -> `ImpactResolver.Resolve(asteroid, point, damageRadius, 0f)`), else `reachesGround` -> `MarkContact` + `Impact()` -> `ImpactResolver.Resolve(planet, contactPoint, Settings.damageRadius, Settings.planetDamage)`. `Resolve`: for each `Building b` in the copy: skip null/destroyed/other body; `SphereMath.SurfaceDistance(impactPoint, b.transform.position, body.Center, body.Radius) <= damageRadius` -> `b.Break()`; finally `if (body is Planet p) p.ApplyDamage(planetDamage)` -> `Life -= x`, `LifeChanged`, at 0 `Died` -> `GameManager.OnPlanetDied`.

### 3.4 Game over
`GameManager.OnPlanetDied` (322-330): guard `State==GameOver`; `State=GameOver`; `Waves.Running=false`; `Ships.Cancel()`; `UnlockCursor()`; `StateChanged?.Invoke`. Consequences: `AdvancePlayTime` stops (`PlayTime` frozen, asteroids frozen), `InputLive`/`PlayerControlActive` false (move/look/fire/build/interact/E/T/U all gated), HUD shows panel (`RefreshGameOver`), `GameManager.Update` only waits for R (`:337-341`). NOT stopped: `Turret.Tick`, `Meteor.Advance`, pending wave queue is frozen only because `WaveManager.Tick` returns when `!Running`, `Planet.Update` (keeps spinning unless `IsDead`, `Planet.cs:113-116`), gravity on the player. `Restart()` does not reset `Time.timeScale` (relevant to the 시간 배속 step).

### 3.5 Player spawn / camera
Scene: `PrototypeBuilder.BuildScene` creates Main Camera (156-167), Sun Euler(55,-35,0) (170-177), Planet, GameManager with serialized refs + `spawnAsteroids=true` (202-219), HUD (221-222). `GameManager.Awake` ends with `if (spawnPlayer) SpawnPlayer()` (246) and `LockCursor()` (247). `SpawnPlayer` (295-308): `Instantiate(catalog.playerPrefab)`, `Player.PlaceOnSurface(ChooseSpawnDirection())`, `DropZone.SetCenterFromWorldDirection(dir)`. `ChooseSpawnDirection` (311-315): `-sun.transform.forward` (or `Vector3.up` without a sun) -> `SphereMath.PushAwayFromPoles(dir, planet.Axis, planet.spawnPoleClearanceDeg=25)` (`SphereMath.cs:81-95`). With the real sun this is about 51.7 deg from the spin axis, so no push [I: computed from PrototypeBuilder.cs:176]. TestWorld: `Create(withPlayer:true)` -> same GameManager path; `SpawnPlayer(dir)` instantiates `Catalog.playerPrefab` directly (NOT `gm.Player`); `CreateCamera()` makes a "Test Camera" tagged MainCamera; HUD tests read `gm.Player`.

### 3.6 Target info panel
`PlayerInteractor.Update` sets `AimedBuilding` each frame -> `HudView.RefreshTarget(piloting)`: panel on/off; if `targetKeyBuilding != b` -> `targetKey.Invalidate()`; `targetKey.Begin(); CaptureTargetKey(b, grid); if (!targetKey.Changed()) return;` else `TargetRebuildCount++`, size = big if kind in {NukeSilo, Turret, MissileLauncher, Laser, ShieldGenerator, Radar, Pylon, RelayNode} (`:453-454`), then ONE branch per kind assigns `targetText.text` and returns (459-584). The key contains only displayed values formatted exactly like the text (`Add(float, "0.#")`), so float noise does not rebuild. `LegacyTargetRefresh=true` skips the key and rebuilds every frame (used as the equality control in `HudTargetCachePlayTests.Change` 63-78 and perf runs).

---

## 4. Invariants & pitfalls

1. **`Break()` is the only destruction path that counts**; HP->0 must funnel into it. `Dismantle()` stays the silent path (no event) so teardown/upgrade/tests never trigger game over. [V]
2. **`Building.All` mutates during destruction**: `ImpactResolver` copies it (`ImpactResolver.cs:20-21`). Any new loop that can call `Break()` (enemy attacks, HP damage) must iterate a snapshot or defer. [V]
3. **`Destroy` is deferred to frame end** (project rule, `Building.cs:140-143` doc of `OnRemoved`); code must check `IsDestroyed`, not `== null`. The `Destroyed` handler runs after `All.Remove` and `Power.RemoveBuilding` but before `Destroy` (`Building.cs:152-164`). [V]
4. `Building` subclasses define their own `Awake` without calling a base (`Turret.cs:59`, `ShieldGenerator.cs:131`) -> initialise HP lazily (`if (hp < 0) hp = MaxHitPoints`) or in `OnEnable`, not in a base `Awake`. [V]
5. `ShieldGenerator.Health` (dome) vs building HP; `HudView` shield branches use `shield.Health` (`HudView.cs:526,672-674`). Keep both and make the panel say 구조 체력 vs 보호막. [V]
6. `default:` fallbacks: `BuildingService.CostOf` (`:60` turret cost), `FootprintConfig.RadiusOf` (`GameConfig.cs:601` turret), `PrefabCatalog.GetBuildingPrefab` (`:107` null), `DefenseBuildPlayTests.ComponentOf` (`:42` Extractor). A forgotten HQ case silently charges turret cost / uses turret footprint / fails with NoPrefab. [V]
7. `PowerNetwork.ObserveSettings` (156-183) polls only: extractor `outputByLevel`, asteroid multiplier, turret/launcher/nuke/laser/shield/radar consumption, pylon radius. Tests mutate config at runtime, so a config-driven HQ `Production` needs a `seenHqProduction` observer too (or HQ reads a constant). [V]
8. `GameManager.CreateForTests` turns player/waves/asteroids/cursor off (`:159-163`); only 10 test files use `withPlayer:true` but ~60 call `world.SpawnPlayer`. Anything new that spawns in `Awake` (HQ) must default OFF for tests. The real scene keeps the flags true (Game.unity 354-357); a new serialized `bool` with initializer `true` is read as true from the old scene file [I: Unity keeps the field initializer when the key is absent; cf. test name `ConfigDataWithoutTheNewTurretField_UsesTheCodeDefault`]. Build mode rewrites Game.unity anyway. [V/I]
9. Execution order: `GameManager` -200, `Planet` -100, `Asteroid` -50, `SpaceshipSystem` -40, `Meteor` 0, `DetectionSystem` 5, `Turret`/`NukeSilo` 10, `HudView` 30. Starting-base `Place` calls in `GameManager.Awake` should run at the END of Awake (after `Ships.Init`, `DefenseRanges.Init`) so every system exists; `WireView.Init` rebuilds from `Power.Links` so wire visuals are order-safe (`WireView.cs:48-52`). [V]
10. `PlayerController.ResolveObstacles` pushes the capsule out of any `Building` collider using `ComputePenetration` (`:378-424`): spawning the player at the HQ centre would pop it out in an arbitrary direction (possibly onto a roof). Offset it. [I]
11. `PlayerInteractor.FindAimedBuilding` takes the FIRST collider hit within 14 m and requires it to be a `Building` (`:89-93`); future trees/ore/enemy colliders in front of a building hide it. (Cross-lane D/E.) [V]
12. Toast is a single slot with unscaled-time expiry; a wire-refund toast posted inside `Dismantle` is overwritten by the caller's own toast. Combine amounts into one message. [V]
13. Input holds under time acceleration: the 1 s hold of X must use unscaled time (human time), and the 5 s respawn must use scaled game time (so 64x test runs finish) - coordinate with lane A. `SettingsMenu` freezes `Time.timeScale=0` and restores the previous value (`SettingsMenu.cs:44-45,55`). [V/I]
14. `HudLayout.Panels` (214-229) lists the 11 worst-case panels; `HudLayoutTests` asserts no overlap at 4-6 resolutions; `HudLayoutPlayTests.cs:198-206` compares real panel rects by name to `HudLayout.Panels`. A new panel must be added to both and to `markerPanels` (`HudView.cs:294-298`) so meteor markers avoid it. [V]
15. The aimed panel's budget: normal 470x160 holds 5 lines (`10+5*27.6<=160`), big 540x188 holds 6 (`HudLayoutTests.cs:302-304`). Existing line counts already hit the limits (extractor 5, turret/missile/laser/shield/radar/pylon/relay 6). [V]
16. Test teardown: `TestWorld.Dispose` `DestroyImmediate`s planet and GameManager; any HQ static reference / event subscription must tolerate `GameManager.Instance == null` in `OnDisable` and must not raise game over when destroyed without `Break()`. [V]
17. `GameStats` is reset per GameManager (`Awake` creates a new one); the HUD game-over text caches 4 stat ints (`HudView.cs:66,1254-1258`): add new stats/reason to that cache key. [V]

---

## 5. Tests touching this area (file -> what asserted -> effect of the 5차 change)

### 5.1 Meteor destruction / planet life / game over / restart (rule unchanged -> should stay green)
| Test (file:line) | Asserts | Effect |
|---|---|---|
| `MeteorPlayTests.cs:21-53` `Impact_DestroysOnlyBuildingsInsideTheDamageRadius` (x3 sizes) | in-radius buildings `IsDestroyed`, outside not; `Building.All.Count==3`; planet life -planetDamage | Green as long as `ImpactResolver` still `Break()`s regardless of HP. Do NOT make meteors only damage HP. |
| `MeteorPlayTests.cs:55-83` surface-distance, rotated planet | same rule | green |
| `MeteorPlayTests.cs:85-96` GameObjects removed after frame | `victim==null` after `yield return null` | green |
| `MeteorPlayTests.cs:98-129` falling meteor wipes below | time-of-flight, `MeteorImpacts==1`, life | green |
| `MeteorPlayTests.cs:131-231` Ended event / impact-frame interpolation | local point, contact interpolation | green |
| `MeteorPlayTests.cs:233-250` `ThePlanetDying_EndsTheGame` | `State==GameOver`, `StateChanged` seen, `Waves.Running==false` | green if `OnPlanetDied` keeps those effects (keep via shared `EndGame`) |
| `CelestialBodyPlayTests.cs:683-693` | `Resolve(null,...)==0`; planet vs TestBody rock: no planet damage on non-Planet | green |
| `EnergyPlayTests.cs:80` | Large impact lowers life -> extractor output | green |
| `AsteroidMeteorPlayTests.cs:335,470`, `AsteroidFacilitiesPlayTests.cs:349` | `BuildingsDestroyed` counts (3 / 0 under dome) | green (stat only in `Break`) |
| `AsteroidFacilitiesPlayTests.cs:66`, `AsteroidOrbitPlayTests.cs:330` (`:319-337`), `DropZonePlayTests.cs:117-120`, `ShipyardPlayTests.cs:157-170`, `VisualSmokePlayTests.cs:282-285` | `planet.SetLife(0)` -> GameOver; PlayTime/asteroids freeze; rider set down; ship build/call/board refused | green if planet-death path unchanged |
| `ShipyardPlayTests.cs:281-302` `NothingCanDamageTheRiderOrTheShip_...` | `player.GetComponent<IDamageable>()==null` (and in children), ship none; pad destroyed by `Resolve`, `BuildingsDestroyed+1`, game stays Playing | **breaks if player/building implements `IDamageable`**. Keep player HP on a different interface. If riding must stay invulnerable, keep it that way. |
| `PylonPowerPlayTests.cs:250`, `TransmissionPairingPlayTests.cs:432-439` | `Resolve` + stat | green |
| `DefenseScenarioPlayTests.cs:70-170` (Game scene, real loop) | **`Building.All.Count==0` at start (:92)**, `startingResources==400` (:95), 5 waves / 25 meteors (:156-157) | **breaks** with pre-built HQ / new start resources / 5-min waves: update with reason in Phase5Log |
| `DefenseScenarioPlayTests.cs:172-253` `ConstructBase` | base of 4 extractors + 3 turrets + Mk2 pole costs 529; 400 start cannot afford; builds around player at +-18/12/24 m | HQ footprint must not collide with these offsets, or offsets must move; costs change with Step 2/3 |

### 5.2 Placement / footprint / kinds (break only if HQ added or costs changed)
| Test | Asserts | Effect |
|---|---|---|
| `BuildToolEnumTests.cs:23-25` | `BuildTool` count 16; `BuildingKind` count 14; `NukeSilo==13` | HQ -> 15 (update line 24). `BuildTool` unchanged if HQ is not a tool. |
| `RelayRulesAndTextTests.cs:44-49` (`TheClickRule_CoversEveryPairOfKinds`) | total 196, pair 2, sameKind 2, relayWithOrdinary 48, ordinaryOnly 144 | with 15 kinds: 225 / 2 / 2 / 52 / 169. `:122` 14 -> 15. |
| `TransmissionBuildPlayTests.cs:176-178` | 14 prefabs, all distinct | 15; HQ prefab must be its own asset |
| `DefenseBuildPlayTests.cs:162-178` | cost array of 13 config fields (explicit), each kind: prefab not null, `ComponentOf(kind)` present, `Kind` matches, exactly 1 Collider on root, no MeshCollider, prefabs distinct | add `case Headquarters: typeof(Headquarters)` to `ComponentOf` (default is Extractor!) |
| `DefenseBuildPlayTests.cs:192-224` | NewKinds only | none |
| `AsteroidBuildRulesPlayTests.cs:52-88` and `:128-148` | every kind Evaluate Ok on asteroid, Place non-null, `Building.All.Count==enum length`, cost==`CostOf` at 24 m spacing | passes if HQ is a normal placeable kind: `CostOf(HQ)` any, prefab present, footprint <= ~12.3 m (24 - 10.7 - 1) |
| `AsteroidFacilitiesPlayTests.cs:131-144` | same, 24 m spacing | same |
| `FootprintPlayTests.cs:26-33,47-77,80-113,116-159` | all pairs: refused below r1+r2+gap, allowed above; `existing.FootprintRadius==config`; root Collider per prefab (`GetComponent<Collider>()` :127); 9.5 m beside turret is Ok for everything except LaunchPad/NukeSilo (:108-111); colliders do not overlap at required distance in 8x8x8 poses | HQ variant joins every loop. Keep `turret 2.6 + R_hq + 1.0 <= 9.5` (R_hq <= 5.9) or add HQ to the TooClose list; HQ BoxCollider corner distance must be <= `footprint.headquarters`. |
| `HudTargetCachePlayTests.cs:80-98` | for EVERY kind: spawn, aim, text contains `DisplayName`, stable, 1 rebuild per change, cached==legacy text, "전선 연결 1/" after raw `Power.Connect`, `Dismantle()` works | HQ panel must show `DisplayName`; `Dismantle` must remain callable on HQ |
| `BuildPlayTests.cs:30-52, 106-135, 170-240, 242-305, 306-...` | footprint refusal, Place charges cost, B-1-click flow, wire tool, `U` upgrade | green unless keys 1/2 (pistol/gather) change menu digit handling (lane E) or costs change (Step 3) |
| `PlayerPlayTests.cs:170` `TheBuildingBlocksThePlayer` | player is pushed out of a building | green |
| `GameConfigMigrationTests.cs:500-506,632-645` | steps consecutive; fresh JSON == migrated JSON; asset file contains values | every new config group needs a Step + default consistency; extend the asset-contains assertions |

### 5.3 HUD
| Test | Asserts | Effect |
|---|---|---|
| `HudLayoutTests.cs:292-320` | `TargetSize` exactly 470x160, `TargetSizeLarge` 540x188; big top 446 > status bottom 440 | any added row/height edits these asserts |
| `HudLayoutTests.cs:198-215`, `HudLayout.Panels` | status list limit 5 is the largest that clears the aimed panel | do not grow the aimed panel |
| `HudLayoutPlayTests.cs:130-143, 241-243` | all panels inside and disjoint at 6 resolutions; aimed text fits (`16+preferredWidth<=width`, `10+preferredHeight<=height`) | new Vitals panel must be in `HudLayout.Panels` + the test's rect list |
| `VisualSmokePlayTests.cs:262-269` | turret panel text fits panel | adding a line fails it |
| `HudAllocationPlayTests.cs:206-,493-530` | steady-state HUD refresh allocates 0 bytes incl. aimed panel; probe control | new strings (HP, prompt, vitals) must be keyed |
| `HudStatusPlayTests.cs`, `HudShipPanelPlayTests.cs:611` | status/ship panels and target text hidden while piloting | unaffected unless layout changes |

### 5.4 Start state / scene tests
`DefenseScenarioPlayTests` (above), `FinalPerformancePlayTests.cs:744` (`PerfCluster.ExpectedCount==40`, `PerfWorld.cs:52`), `Phase3PerformancePlayTests.cs:204,217,341,391-392` (50 / 1 buildings), `VisualSmokePlayTests`, `DefenseEffectsPlayTests`, `DefenseRangeVisibilityPlayTests`, `NukeEffectsVisualPlayTests`, `NukeModelVisualPlayTests`, `PlanetPerformancePlayTests`, `Art*PlayTests` all `LoadSceneAsyncInPlayMode(Game.unity)`. A pre-built HQ shifts the pinned counts by +1 and appears in screenshots; no test enumerates `Building` globally in the visual ones (grep found none).

### 5.5 Pistol / IDamageable consumers
`CombatPlayTests.cs:19-79` (pistol vs meteor; cannot shoot through planet) - unaffected as long as buildings/player are not `IDamageable`. `Turret/Laser/Missile` tests call `Meteor.TakeDamage` directly.

---

## 6. Numbered answers to the questions

### C1-1 Building HP, IDamageable, meteor rule, planet life, game over
**(a) HP today:** none on `Building` (only `IsDestroyed`, `Building.cs:36`). Related but distinct: `Meteor.Health` (Meteor.cs:78), `ShieldGenerator.Health/MaxHealth/HealthRatio` = dome HP (`ShieldGenerator.cs:74-76`), `Planet.Life/MaxLife` (`Planet.cs:31-32`). [V]
**(b) `IDamageable` implementers:** only `Meteor` (grep over Assets: `Meteor.cs:42`; the only other hits are the interface file, `PistolWeapon.cs:41,56`, and the negative asserts `ShipyardPlayTests.cs:284-286`). Consumers: pistol via `GetComponentInParent<IDamageable>()`; turret/laser/missile/nuke call `Meteor.TakeDamage` on `Meteor`-typed targets (`Turret.cs:144`, `Laser.cs:138`, `Missile.cs:151`, `NukeWarhead.cs:68`). [V]
**(c) 운석 충돌 파괴 규칙 (exact):**
1. A meteor falls straight to the planet centre; shield domes get first chance each frame (`Meteor.cs:299-306`): absorbed meteors do nothing, pierced ones continue with reduced health.
2. Asteroid hit (`Meteor.cs:308-312` -> `ImpactAsteroid` 427-458) -> `ImpactResolver.Resolve(asteroid, point, damageRadius, 0f)`: same destruction rule on that asteroid's buildings, no planet damage, no debris.
3. Ground contact (`reachesGround`, `Meteor.cs:314-319`) -> `Impact()` -> `ImpactResolver.Resolve(planet, contactPoint, Settings.damageRadius, Settings.planetDamage)`.
4. `Resolve`: for every building in a snapshot of `Building.All`, not destroyed and with `b.Body == body`: `d = SphereMath.SurfaceDistance(impactPoint, b.transform.position, body.Center, body.Radius)` (great-circle distance along the surface from the building PIVOT); `d <= damageRadius` (inclusive) -> `b.Break()`. No HP, no threshold, no footprint radius, no kind exception, no shield cover for buildings under a dome that did not intercept. Returns count.
5. Values: small 8 m / planet -25, medium 16 m / -80, large 30 m / -220 (code defaults `GameConfig.cs:189-191`, asset `GameConfig.asset:74-94` equal); planet max life 1000 (`:21`).
6. `body is Planet` -> `planet.ApplyDamage(planetDamage)`; asteroids have no life.
**(d) Planet life model:** `Life` starts at `MaxLife` (1000) in `Planet.Configure` (`Planet.cs:80-81`); `ApplyDamage` clamps at 0 and fires `LifeChanged` then `Died` (139-145); `SetLife` also fires (148-153). `Planet.Update` stops spinning when dead (`:115`). Life scales extractor output via `EnergyMath.ExtractorOutput` (`Extractor.cs:51-53`); `GameManager.OnPlanetLifeChanged` marks power dirty (`:317-320`). HUD: top-centre bar (`HudView.cs:397-408`).
**(e) Game over:** sole trigger today = `Planet.Died`. Flow in 3.4. `GameManager.State` public getter, `StateChanged` event, `Restart()` public, `OnPlanetDied` private. R restarts (`GameInput.RestartPressed`, R key, `GameInput.cs:21,79,120`) only inside `Update` while `State==GameOver` (`GameManager.cs:337-341`), after `Settings.HandleInput()` (settings modal wins). HUD text fixed "행성이 파괴되었습니다 ... [R] 다시 시작" (`HudView.cs:1259-1263`).
**(f) Tests:** 5.1.

### C1-2 Player
- Health/death/respawn: none. Meteors never touch the player (`ImpactResolver` iterates only `Building.All`). Only collisions: building push-out. `PlayerController` has no damage hook. [V]
- Spawn: `GameManager.SpawnPlayer`/`ChooseSpawnDirection` (3.5). "Near the pole": `spawnPoleClearanceDeg=25` (`GameConfig.cs:75-76`) only matters when the sun direction is within 25 deg of either pole; tested by `PolesAndSpawnTests` (EditMode). `spawnAsteroids` (Game.unity 356) only controls the 5 asteroids; `spawnPlayer`/`runWaves`/`lockCursor` likewise (`GameManager.cs:56-59`).
- Player prefab: `ArtPrefabs.BuildPlayer` (`:477-517`), registered `PrefabFactory.cs:19`. Components on root: `PlayerController`, `PlayerCameraRig`, `PistolWeapon`, `PlayerInteractor`, `BuildController`, `CapsuleCollider`; child `Model` has `PlayerAvatar`.
- Camera: scene "Main Camera" (`PrototypeBuilder.cs:156-167`, far clip 60000), driven by `PlayerCameraRig.Place` in `LateUpdate`; TestWorld creates its own camera only on request (`TestWorld.cs:291-297`).

### C1-3 Start state and pre-building through the real API
- Creation order in `GameManager.Awake` (169-248): Instance; config fallback; RNG (`wave.randomSeed`); `Stats`; State=Playing; `Wallet(config.economy.startingResources=400)`; `Power(refund lambda)`; `Buildings`, `Wiring`; Planet configure + events; `DropZone`; asteroids; FX; SettingsMenu; stars; `Waves`; `Detection`; `ImpactMarkers`; `Wires`, `PylonLinks`, `Transmission`, `TransmissionLinks`, `Ships`, `DefenseRanges`; camera post-process; `SpawnPlayer()`; `LockCursor()`. No scene buildings; `Building.All` empty (asserted at `DefenseScenarioPlayTests.cs:92`).
- Yes, buildings can be created at start through `BuildingService.Place`: it only needs `gm.Catalog` prefab, `gm.Wallet`, an Ok `Placement`; `gm.Ships` may be null (`ShipBlocks` handles it, `BuildingService.cs:149`). Run it at the end of `Awake` or in `Start`.
- Exact sequence (mirrors `DefenseScenarioPlayTests.ConstructBase:191-246`):
  1. `Placement p = gm.Buildings.EvaluateAt(planet, planet.Center + dir * planet.Radius, forwardHint, playerPosOrNull, kind)`; require `p.Result == Ok` (NotEnoughResources only for a dry run). `playerPosOrNull = null` skips the 30 m range test.
  2. `Building b = gm.Buildings.Place(kind, p)` (null on failure; pays `CostOf(kind)`).
  3. `gm.Wiring.TryConnect(a, b, out WireCheck r)` for each wire (`Check` order in 3.1 step 6). To read an anchor before building use `prefab.transform.InverseTransformPoint(prefab.GetComponent<Building>().WireAnchorPosition)` then `placement.Point + placement.Rotation * local` (`DefenseScenarioPlayTests.cs:198-199`).
- Requirements for HQ + 2 turret + 2 extractor(1단) + wires:
  * Footprint spacing (centre distance >= r1 + r2 + 1.0 gap): turret 2.6, extractor Lv1 5.0 (`FootprintConfig`, `GameConfig.cs:567-568`), HQ footprint = new field. Example with R_hq = 5.7: HQ-turret >= 9.3, HQ-extractor >= 11.7, turret-extractor >= 8.6, extractor-extractor >= 11.0.
  * Range: if a player position is supplied, every spot within 30 m (`build.buildRange`) of it.
  * Wires: ordinary building capacity 1 (`wire.buildingCapacity`), HQ 3 (new), extractor 3 (Step 2). A minimal tree using 4 wires: HQ-T1, HQ-T2, HQ-E1, E1-E2 (HQ uses 3, E1 uses 2). Each anchor-to-anchor length <= 100 m, cost `ceil(len/25)`.
  * Power: HQ 20 + 2 x 30 (1단 base output at 100 % planet life) = 80 vs turrets 2 x 12 = 24 (`turret.energyConsumption 12`). HQ alone gives 20/24 = 83 % efficiency.
  * Money (current costs, before Step 3): 2x80 + 2x60 + wires(>=4) = 284-288 <= 400. After the wood/ore split the starting wallet must be re-derived (cross-lane B).
- Pre-built HQ itself must be placed WITHOUT paying and without a range test: give `Place` a `free` flag (or `CostOf(HQ)=0`).

### C1-4 Placement pipeline, removal pipeline, hook points
See 3.1 and 3.2 (steps with line refs). Exact method list: section 2. Events fired: `Wallet.Changed(int)`; `Building.OnEnable` -> `Power.MarkLinksDirty`; `Power.Changed` on connect/disconnect/replace/RemoveBuilding(if removed>0); `Building.Destroyed` (Break only). No slope rule, no player overlap rule; ship overlap only for a landed ship.
**Hook points:**
* "cannot demolish" guard: new `BuildingService.CanDemolish(Building b, out string reason)` / `TryDemolish(Building b, out string message)`, asking a new `public virtual string DemolishBlockReason => string.Empty` on `Building` (override: `Headquarters` always; `NukeSilo` when `State == NukeState.Warning || State == NukeState.Launching`, `NukeSilo.cs:5,32`). Entry point: `PlayerInteractor.Update` after `AimedBuilding` is computed (`PlayerInteractor.cs:33`) with a hold timer; X is read by new `IInputSource.DemolishHeld` (X is only consumed by `SpaceshipSystem` as a press while piloting, `SpaceshipSystem.cs:298`, and `PlayerInteractor` already skips riding at `:36`). Do not put the guard in `Building.Dismantle()`.
* Demolition body: `refund = baseCost + 0.5 * upgradeSpent` (needs per-instance upgrade tracking, lane B) -> `b.Dismantle()` (already removes wires and refunds their `Link.Cost` via the lambda at `GameManager.cs:186-190`) -> `Wallet.Add(refund)` -> one combined `Toast`.
* Node clearing at placement (Step 4): inside `BuildingService.Place` right after `Instantiate` and the component fetch (between `:196-198`): `gm.Resources?.ClearFootprint(placement.Body, placement.Point, FootprintOf(kind, 1))` (null-safe because most tests have no resource system) and raise a new `public event Action<Building> Placed`. `Place` is the only funnel for player placement, `TryConnectNewPole`, tests and the starting base. Extractor level change needs no hook (same footprint, Step 2). The streaming/regrowth code (lane D) must also skip spots inside `Building.All` footprints, otherwise regrown trees reappear inside buildings.

### C1-5 Info panel
Build/cache: 3.6. Insert HP: (1) key: right after `targetKey.Add(b.WireCapacity)` (`HudView.cs:594`), before `if (b is LaunchPad) return;` (`:595`), add `Add((int)ceil(b.HitPoints))`, `Add((int)ceil(b.MaxHitPoints))` (+ repair cost int if shown). (2) text: all 11 branches build `targetText.text` separately (459-584) -> replace each `"<b>" + X.DisplayName + "</b>"` with a helper that appends a cached `" 체력 80/150"` suffix on the TITLE line (avoids growing the panel; pylon title is already long: measure it against 540-16). The generic fallback line `targetText.text = b.DisplayName + "\n" + wires` (`:584`) should get the same suffix. (3) cache the suffix string by the two ints exactly like `WireUsageLine` (723-734). Repair/demolish prompts: use `RefreshPrompts` (`:1012-1065`) which already prioritises ship/debris prompts; add `"[R] 수리  비용 N"` and `"[X] 길게 눌러 철거  환불 N  [####   ]"` branches with int-keyed cached strings (see `debrisPromptAmount` pattern, `:1051-1060`). HQ / player HP: new `Vitals` panel (below), integer-keyed like `RefreshTopBars`.
**Notification API:** only `GameManager.Toast(string)` (one slot, `toastSeconds=2.5`, unscaled); HUD shows `toastText` green, or red "핵 발사 경보" while a nuke warning is active (`HudView.cs:1061-1064`). No levels, no queue, no colour parameter -> use dedicated HUD elements for persistent alarms (HQ under attack, invasion alert).

### C1-6 Existing tests / impact if every building gets HP and "meteor impact destroys" stays
Section 5. Short form: all meteor/planet/game-over tests stay valid as long as (1) `ImpactResolver` keeps calling `Break()` unconditionally, (2) HP defaults are lazy and never decrease on their own, (3) planet death keeps the same State/StateChanged/Waves/Ships effects, (4) neither `Building` nor the player implements `IDamageable`. What WILL need edits: kind-count pins (3 files), `ComponentOf` default, `FootprintPlayTests` 9.5 m line if R_hq > 5.9, the zero-building Game-scene start (`DefenseScenarioPlayTests`, `FinalPerformance`, `Phase3Performance`), HUD panel-size/fit tests if rows are added, `GameConfigMigrationTests` for new groups.

### C1-7 Recommended design
See section 7.

---

## 7. Recommended design, risks, files to modify

### 7.1 (a) Per-building HP
* `Building`: `public float MaxHitPoints` (from config by kind/level), `public float HitPoints` (lazy init to max), `HitPointRatio`, `IsDamaged`, `public virtual void TakeHit(float amount, DamageSource source)` -> reduce, clamp, if `<= 0` call `Break()`; `public void Restore(float hp)` / `Repair()`; `public virtual string DemolishBlockReason`. Keep `Break()` semantics untouched (meteors call it directly).
* Interface (new file next to `IDamageable.cs`): `IHealthTarget { bool IsAlive; float HitPoints; float MaxHitPoints; Vector3 HitPosition; void TakeHit(float, DamageSource); }` implemented by `Building` and `PlayerHealth`. `IDamageable` stays "hostile things the pistol/turrets may shoot" (Meteor, later enemies, nests, invasion ships). This prevents pistol friendly fire (the pistol raycast simply blocks on a building, as today) and keeps `ShipyardPlayTests.cs:284-286` valid. Enemy target selection iterates `Building.All` + player, not colliders.
* Config (new group `GameConfig.buildingHealth`, class `BuildingHealthConfig`): per-kind max HP with `HitPointsOf(BuildingKind kind, int level = 1)`, same shape as `FootprintConfig.RadiusOf`. Proposed temporary defaults (all "정한 방식"): HQ 1000, Extractor 1단/2단/3단 150/300/600, Turret 150, MissileLauncher 150, Laser 150, ShieldGenerator 200, Radar 120, Pylon 100, LaunchPad 400, Transmitter/Receiver 100, WirePoleMk1/2/3 40/60/80, NukeSilo 500 (about 2x build cost, floor 40). Add a `GameConfigMigrations` Step (23+) that assigns `new BuildingHealthConfig()` and extend `GameConfigMigrationTests`.
* `TryUpgrade`: after instantiating the new object copy the ratio: `next.SetHitPointRatio(old.HitPointRatio)` (new max HP applies). If Step 2 upgrades in place (level field) nothing to copy.
* Stats: add `GameStats` counters (PlayerDeaths, BuildingsRepaired, RepairSpent...) for the Step 8 table.

### 7.2 (b) Headquarters
* `BuildingKind.Headquarters = 14` appended (coordinate numbering with lane B if extractor kinds are added). `Headquarters : Building`: `Kind`, `DisplayName "본부"`, `Production => config.headquarters.production (20)`, `WireCapacity => config.headquarters.wireCapacity (3)`, `DemolishBlockReason => "본부는 철거할 수 없습니다"`, `Consumption 0`. Static `Headquarters.Current` (reset like `LaunchPad.PadList`, `LaunchPad.cs:37-38`) and registration with `GameManager` in `OnEnable`/`OnDisable` (null-safe).
* Config: `HeadquartersConfig { production=20, wireCapacity=3, repairBasisCost, ... }`, `FootprintConfig.headquarters` + `RadiusOf` case (suggest R <= 5.7: an 8 x 8 m base, corner 5.66), `BuildConfig.headquartersCost = 0` (so kind-enumerating tests pass and `Place` is free) plus a separate `repairBasisCost` used by repair; `CostOf` case; `PrefabCatalog.headquartersPrefab` + `GetBuildingPrefab` case; `PowerNetwork.ObserveSettings` watches HQ production.
* Prefab (Unity primitives + colour, per spec): `PrefabFactory.Populate` adds `catalog.headquartersPrefab = Save(BuildHeadquarters(m), "Headquarters")` (new `ArtPrefabs.BuildHeadquarters` or a small `HeadquartersPrefab` builder): root `Headquarters` + single `BoxCollider` on root (tests demand exactly one, no MeshCollider), `Visual` child with `Prims.Create` cubes/cylinder/sphere and new `MeteorMaterials.HeadquartersBase/Glow` (`MaterialFactory.cs:9-35`), child `Socket_Power` assigned to `wireAnchor` via `PrefabFactory.SetRef`. Needs `-Mode build` (rewrites Game.unity; commit intentionally).
* Start: `GameManager` gets `[SerializeField] bool spawnHeadquarters = true`, `public Headquarters Headquarters`, and in `Awake`: compute `spawnDirection` once if `spawnPlayer || spawnHeadquarters`; place the HQ with `Buildings.EvaluateAt(planet, ...)` + `Place(BuildingKind.Headquarters, placement)` (free because `CostOf(HQ)==0`, no extra `free` flag needed; `playerPosition=null` skips the range test); place the player offset by `hqFootprint + 3 m` along the tangent; `DropZone.SetCenterFromWorldDirection(spawnDirection)` = HQ centre. `CreateForTests(..., bool withHeadquarters = false)` and `TestWorld.Create(..., bool headquarters = false)` as new trailing optional params.
* Game over from HQ: `GameManager` subscribes to `hq.Destroyed` when registering, handler calls new `EndGame(GameOverReason.HeadquartersDestroyed)`; `OnPlanetDied` -> `EndGame(PlanetDestroyed)`; `EndGame` holds the existing body (State, Waves.Running=false, Ships.Cancel, UnlockCursor, StateChanged) and sets `GameOverReason` + records time for the restart grace. HUD `RefreshGameOver` picks the text by reason ("본부가 파괴되었습니다" vs "행성이 파괴되었습니다") and adds the reason to its cache key. Because `Destroyed` fires only from `Break()`, `Dismantle()`/scene teardown/tests that dismantle the HQ never end the game. Optional extra: `static event Action<Building> Building.AnyBroken` (reset in `ResetStatics`) for stats/UI.
* Freeze rules after HQ game over (planet stays alive): gate enemy systems and, if desired, `Planet.Update` on `GameManager.State` (planet currently keeps spinning, turrets keep firing).
* Meteor risk: keep the rule (spec). Offer the human the option `headquarters.meteorImmune`/reduced damage; default = rule unchanged.

### 7.3 (c) Repair and the R conflict
* Formula: `repairCost = ceil(lostRatio * basisCost * 0.5)` with `lostRatio = (MaxHitPoints - HitPoints) / MaxHitPoints`, `basisCost = BuildingService.CostOf(kind)` for normal buildings (install cost only; decision to record) and `headquarters.repairBasisCost` for HQ. After the wood/ore split apply per resource. `ceil` with a minimum of 1 whenever damaged. Example: Turret (80, hp 150 -> 60): lost 0.6 -> 0.6*80*0.5 = 24 -> 24.
* Pure helper `Core/HitPointMath.RepairCost(...)` (EditMode-testable) + `BuildingService.RepairCostOf(Building)` + `TryRepair(Building, out string message)` (all-or-nothing, full heal, one toast).
* Input: new `IInputSource.RepairPressed` (R, `wasPressedThisFrame`) and `DemolishHeld` (X, `isPressed`); add both to `DeviceInputSource`, the `GameInput` static wrappers and `FakeInput`. Handle repair next to `U` (`BuildController.Update:83`) or in `PlayerInteractor`; both already require `PlayerControlActive`.
* Conflict handling: `RestartPressed` stays in `GameManager.Update` GameOver branch only; add `float gameOverUnscaledTime` and ignore restart for the first ~1 s (`GameOverRestartDelaySeconds` in config) so a repair press at the moment of death cannot restart. While `GameOver`, repair/demolish are already dead (`InputLive` false). HUD game-over text already says `[R] 다시 시작`; show it dimmed during the grace.

### 7.4 (d) Player HP, death, respawn
* `PlayerHealth : MonoBehaviour, IHealthTarget` on the player prefab (add in `ArtPrefabs.BuildPlayer`, or lazily `AddComponent` in `PlayerController.EnsureInit` so old prefab assets work in tests): `Health/MaxHealth` from new `PlayerConfig.maxHealth`, `IsDead`, `RespawnRemaining`, `Tick(float dt)` (public, tests drive it), events `Died`, `Respawned`. Riding (`PlayerController.IsRiding`) = invulnerable (record as 정한 방식; keeps `ShipyardPlayTests` semantics).
* Death: set dead, count `Stats.PlayerDeaths`, apply `PlayerConfig.deathResourceLossRatio` (0.2) to the wallet at the moment of death (add `Wallet` method returning the lost amounts; becomes per-resource after Step 3), disable input via `GameManager.PlayerControlActive` (`... && !PlayerDead`), enemies skip dead targets. After `PlayerConfig.respawnSeconds` (5, scaled game time): `Player.PlaceOnSurface(planet, hqRespawnDirection)` (resets planar speed/vertical speed, `PlayerController.cs:175-189`), full health, input back. No HQ (tests) -> fall back to `gm.DropZone.CenterWorldDirection`. HQ destroyed -> game over so no respawn.
* HUD: `Vitals` panel under TopLeft: `UiBox(anchor 0,1 pivot 0,1, x 24, y -156, 460 x 60)` = y 156..216 at 1080p, clear of TopLeft bottom (148) and the 15-tool BuildMenu top (223); add to `HudLayout.Panels`, `HudView.markerPanels`, `HudLayoutPlayTests` rect list; two integer-keyed bars (player / 본부) built like `RefreshTopBars`. Aimed building HP: title-line suffix (5.2 C1-5). Death countdown: use the Prompt line.
* Keep tests valid: new interface instead of `IDamageable`; HQ and PlayerHealth opt-in for TestWorld; `PlayerControlActive` extension is false-safe when `gm.Player == null`.

### 7.5 Files to modify (summary)
Runtime: `Buildings/Building.cs`, `Buildings/BuildingService.cs`, new `Buildings/Headquarters.cs`, new `Core/HitPointMath.cs`, new `Game/IHealthTarget.cs` (+ `DamageSource`), `Game/GameManager.cs`, `Game/GameInput.cs`, `Player/PlayerInteractor.cs` (R, X hold), `Player/PlayerController.cs` (respawn helper), new `Player/PlayerHealth.cs`, `Buildings/PowerNetwork.cs` (observe HQ production), `Config/GameConfig.cs` (HeadquartersConfig, BuildingHealthConfig, PlayerConfig fields, BuildConfig/FootprintConfig HQ entries, game-over delay), `Config/PrefabCatalog.cs`, `UI/HudView.cs`, `UI/HudText.cs`, `UI/HudLayout.cs`.
Editor: `PrefabFactory.cs`, `ArtPrefabs.cs` (HQ + player health), `MaterialFactory.cs` (HQ materials), `GameConfigMigrations.cs` (new steps).
Tests to update (with Phase5Log reasons): `BuildToolEnumTests.cs:24`, `RelayRulesAndTextTests.cs:44-49,122`, `TransmissionBuildPlayTests.cs:177-178`, `DefenseBuildPlayTests.cs:25-44`, `FootprintPlayTests.cs:108-111` (only if R_hq > 5.9), `DefenseScenarioPlayTests.cs:92,95,156-157,172-253`, `FinalPerformancePlayTests.cs:744` + `PerfWorld.cs:52`, `Phase3PerformancePlayTests.cs:204,217`, `HudLayoutTests.cs`/`HudLayoutPlayTests.cs` (new panel), `GameConfigMigrationTests.cs`, `TestWorld.cs` (`FakeInput` new members, `Create` param). New tests: `HitPointMathTests` (EditMode), `BuildingHealthPlayTests`, `HeadquartersPlayTests`, `StartingBasePlayTests`, `PlayerHealthPlayTests`, HUD key/prompt tests.

### 7.6 Risks (ranked)
1. HUD space: the aimed panel has 6 px of slack; any row addition cascades into 4 test files. Mitigation: title-line suffix + Prompt line.
2. Kind-enumerating tests (7 files) interact with every new `BuildingKind`; extractor split (lane B) multiplies this. Mitigation: HQ as a normal placeable kind at service level, cost 0, root BoxCollider, R <= 5.7.
3. Game-scene tests pinned to an empty start; solve with an explicit documented decision per test (update expectation vs. opt-out flag) - an opt-out static flag set before `LoadSceneAsyncInPlayMode` is the least invasive for perf/visual tests.
4. `IDamageable` misuse (friendly fire) and `ShieldGenerator.Health` name clash (warnings).
5. Accidental restart on R at death; timer bases (scaled vs unscaled).
6. HQ one-shot by meteor (low probability, high impact) and meteor kill zone around the starting base.
7. Wallet becomes two-resource in Step 3: repair/death-penalty/demolition code must be written against whatever lane B defines.

### 7.7 Conflicts with the spec
* "모든 건물에 체력" vs existing `ShieldGenerator.Health` naming and `IDamageable` semantics (pistol) - needs distinct names/interface.
* "본부 ... 플레이어 스폰 지점에 이미 지어진" vs `SpawnPlayer` putting the player at the same point and `DropZone` centre - needs offset; HQ sits at the centre of the meteor zone.
* "기본 시작 상태" tests assume 0 buildings and 400 resources (`DefenseScenarioPlayTests.cs:92,95`).
* "게임오버 화면의 R 재시작과 충돌하지 않게": no functional clash today (R unused outside GameOver) but a same-frame accident is possible and `IInputSource` needs a separate member.
* Game-over text/stat cache assume planet death (`HudView.cs:1259-1263`).
* Step 4 digit keys 1/2 (pistol/gather) vs `BuildController` digit tool selection while the menu is open (`BuildController.cs:86-103`) - lane E.
* Spec "건설비" for repair/refund is ambiguous for upgraded extractors and for the free HQ.

### 7.8 Open questions
1. Should the HQ be immune/reduced vs the meteor rule? (spec says keep the rule; probability computed above.)
2. Player HP regen between deaths (none specified)? Proposed: configurable slow regen, default off or small.
3. Player invulnerable while riding the spaceship (proposed yes)?
4. Death penalty timing (at death vs at respawn) and rounding per resource.
5. Repair basis for upgraded extractors (install cost only vs installed + upgrades) and for the HQ.
6. Restart grace length (proposed 1 s unscaled).
7. After HQ game over: freeze turrets/planet spin/enemies, or leave the sim running behind the overlay?
8. HQ size/colour/footprint (proposed 8x8x5 m box + tower + glow sphere, R 5.7) and whether the starting base is pre-built or only affordable (spec text says verify affordability; the lead's question implies pre-built is possible).
