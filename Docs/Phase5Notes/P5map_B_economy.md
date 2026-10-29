## TL;DR
(P5 map B - economy / costs / extractor / demolition / power numbers / GameConfig + migrations. Conventions are in section 0.)

1. The economy is ONE `int`: `Wallet` (Assets/Scripts/Runtime/Game/Wallet.cs:6-34) = `Amount`, `Changed`, `Add(int)`, `CanAfford(int)`, `TrySpend(int)`. Runtime call sites: Add x4 (GameManager.cs:188, WireService.cs:72/148, Debris.cs:118), TrySpend x5 (BuildingService.cs:193/235, WireService.cs:65, SpaceshipSystem.cs:120, NukeSilo.cs:90), CanAfford x7, Amount x1 (HudView.cs:378), `new Wallet` x1 (GameManager.cs:184). Tests: 345 "wallet" mentions in 38 PlayMode files (Add 89, Amount 224, TrySpend 20, CanAfford 2). [V]
2. Every cost is an `int` too: 13 `BuildConfig.*Cost` (GameConfig.cs:513-525), `nuke.buildCost` 600 / `nuke.warheadCost` 200, `spaceship.buildCost` 250, `economy.startingResources` 400, upgrade = `round(40*1.8^level)` (EnergyMath.cs:15-18), wire = `ceil(len/25)` (WireMath.cs:43-47), stored per wire in `PowerNetwork.Link.Cost` (int) and refunded through `Action<int>` sink (GameManager.cs:186-190). HUD formatters/caches are int-typed in ~9 places. 32 test files mention cost fields/`CostOf` (~370 mentions). [V]
3. NOTHING refunds a building body today. Only wires (paid `Link.Cost`) are refunded, via `PowerNetwork.Disconnect`/`RemoveBuilding`, plus two rollbacks (WireService.cs:72, 147-148). There is NO player-driven building removal at all: only `Building.Break()` (meteor, ImpactResolver.cs:31) and `Building.Dismantle()` (upgrade swap BuildingService.cs:247, pole rollback WireService.cs:147). [V]
4. The "pole body: no refund" rule lives in: PowerNetwork.cs:344-345 comment, Docs/Phase3Log.md:150, Docs/Phase3Report.md:82, and test WireToolPlayTests.cs:498-522 (asserts `start - poleCost` after Break/Dismantle). `Dismantle()`/`Break()` are called as test setup/cleanup in 24 PlayMode files (list in B4) -> put the 100% body refund in a NEW `BuildingService.TryDemolish`, NOT inside `Dismantle()/Break()`.
5. "Looking at a building" = `PlayerInteractor.AimedBuilding` (PlayerInteractor.cs:17,33,89-93): `Hitscan.Cast(rig.AimRay, player.interactRange=14m)` + `collider.GetComponentInParent<Building>()`. Each building prefab has exactly ONE root collider (asserted for every BuildingKind in DefenseBuildPlayTests.cs:~172) -> an HQ prefab built from primitives must get one root BoxCollider/CapsuleCollider (Prims.Create makes collider-less shapes).
6. Input: no hold timers exist. `IInputSource` (GameInput.cs:8-35) has `*Held` bools via `isPressed` (FireHeld/AscendHeld/...). X = `AssistTogglePressed` (xKey.wasPressedThisFrame, GameInput.cs:141) consumed ONLY in `SpaceshipSystem.ReadInput` (SpaceshipSystem.cs:298) while piloting. R = `RestartPressed` (GameInput.cs:120) consumed ONLY in `GameManager.Update` GameOver branch (GameManager.cs:339; HUD text "[R] 다시 시작" HudView.cs:1263). `FakeInput` (TestWorld.cs:10-37) is the only other `IInputSource` -> adding members = 2 edits (DeviceInputSource + FakeInput).
7. Extractor today: ONE class `Extractor` (Extractor.cs), 5 prefabs `Extractor_L1..L5` each with BAKED `level` 1..5, upgrade = prefab SWAP (BuildingService.cs:241-247: Instantiate next-level prefab, `Power.Replace`, `old.Dismantle()`), outputs `energy.outputByLevel {10,22,38,60,90}` (GameConfig.cs:201), footprint `extractorByLevel {5.0,6.9,8.8,11.2,15.0}` (:567), wire capacity 1 (not overridden). 120 `SpawnExtractor` matches in tests (119 calls + the helper definition TestWorld.cs:227; level arg 5 x40, 1 x38, default x15, 3 x11, 2 x9, variable x7). New outputs coincide with old ones at two points: old Lv5 = 90 = new 2단 Lv1; old Lv4 = 60 = new 1단 Lv3.
8. In-repo precedent for "one class, N kinds, tier baked per prefab" = `WirePole` Mk1/2/3 (WirePole.cs:12-65: `tier` field, `Kind` switch, `KindOfTier`, 3 BuildingKinds, 3 BuildTools, 3 cost fields, 3 prefabs). Recommend design (i) = 2 new BuildingKinds appended (Extractor stays 1단 = value 0).
9. Migrations: `LatestVersion` = 22 (GameConfigMigrations.cs:158-164, asset `schemaVersion: 22`). New steps = 23+ appended. The asset YAML is rewritten ONLY by `-Mode build` (PrototypeBuilder.cs:49-50), and PlayMode tests read the ASSET (TestWorld.cs:78) -> after any default change run build BEFORE tests. YAML-regex tests (GameConfigMigrationTests.cs:702-745) pin field ORDER inside `build:`/`wire:`/`turret:`/... -> append new fields at the END of each group; `build:` regex (:725) lists every cost key by name and must be edited if cost fields change.
10. A serialized field whose TYPE changes under the same name loses its old YAML scalar on load [I] -> "replace only if still equal to old default" is impossible for it. Keep legacy int fields (new fields get new names) or accept loss. Old steps 4/5/6/8/9/16 only compile if cost field names stay and both sides keep the same type; tests such as Migration20/19 (NukeConfigTests), Migration18 (Phase4BalanceTests:20-27), GameConfigMigrationTests:48-497 assign int literals to legacy fields and assert they survive ALL later steps.
11. Power: `Building.Production/Consumption` virtuals -> `PowerGraph` connected components, `Satisfaction=min(1,prod/cons)`; only `Extractor` overrides `Production`. Consumption: turret 12 (GameConfig.cs:217), radar 10 (:338), missile 14 (:268), laser 18 only while engaging (:285, Laser.cs:37-45), shield 15 (:300), nuke 30 (:235). HQ = new Building subclass overriding `Production` (20) and `WireCapacity` (3); add its config to `PowerNetwork.ObserveSettings` (PowerNetwork.cs:155-183) like NukeSilo did (`seenNukeUse`).
12. Wire capacity: `Building.WireCapacity` default `wire.buildingCapacity`=1 (Building.cs:61); overrides only in Pylon (:19) and WirePole (:37). Extractor -> 3 needs an override + new `wire.extractorCapacity` (append after `aimRange` so the `wire:` YAML regex :727 stays valid). Existing test that will break: HudStatusPlayTests.cs:865.
13. KEY CONFLICT (cross-area): spec Step 1 time-scale keys `[` / `]` collide with the build menu: `[` = tool 13 (WirePoleMk2), `]` = tool 14 (WirePoleMk3), `=` = tool 12 (GameInput.cs:61-63; BuildController.cs:99-102, active while the menu is open). Step 4 digits 1/2 (weapons) collide with menu digits too.
14. ORDER TRAP: spec Step 1 (refund) and Step 2 (upgrade/refund costs) precede Step 3 (wood/ore). Code written in Steps 1-2 that touches cost types is small (`RefundOf`/`TryDemolish`, `Extractor.NextUpgradeCost/UpgradeSpent`, HUD upgrade line) -> keep ints in Steps 1-2 and convert in Step 3 (the 345-line wallet refactor belongs in Step 3 anyway). Also: WOOD HAS NO SOURCE until Step 4 (debris = ore only), so Step 3 must give the wallet a starting wood amount large enough for the tests/build flow.
15. `waveInterval` 40 -> 300 (WaveConfig GameConfig.cs:142) breaks DefenseScenarioPlayTests (5 real waves under a 650 s cap, lines 26/128/153): needs an explicit interval in that test.
16. Use `Time.unscaledDeltaTime` for the 1 s X hold (Step 1 time scale up to 64x; F10 settings already toggles timeScale, Phase4Log 5단계). Tests: drive a pure hold object with explicit dt (repo pattern: `Tick(dt, ...)` methods, e.g. ExtractorMotion.Tick, NukeSilo.Tick).
17. 4차 NukeSilo precedent: adding one BuildingKind touched 12 runtime/editor files + ~14 test files (checklist in 6/B8).

---

## 0. Scope and conventions
Scope: spec Step 1 (demolition), Step 2 (extractor x3), Step 3 (wood/ore), Step 5 (repair). Repo HEAD = 7c5c01f ([4차-5단계]), tree clean, Unity 6000.3.14f1, C# 9, URP 17.3.
Tags: [V] = I read those lines, [I] = inferred (not executed). Unless a claim carries [I], it was read in the cited lines (code, tests, docs). All paths repo-relative (C:\Unity\ProjectMeteor). Line numbers are for HEAD (`~` before a line number = approximate range). Nothing was compiled or run (read-only task). Test counts come from grep/regex scans of Assets/Scripts/Tests (EditMode + PlayMode).
Effect codes in section 5: S1 demolition, S2 extractor x3, S3 wood/ore, S5 repair.

## 1. Inventory

### 1.1 Runtime (Assets/Scripts/Runtime)
- Game/Wallet.cs - single-int wallet (35 lines).
- Game/GameManager.cs - owns `Wallet` (:73, created :184 from `config.economy.startingResources`), `Power` with refund sink (:186-190: `Wallet.Add(refund); Toast("전선 환불 +" + refund)`), `Buildings` (:192), `Wiring` (:193), `Toast(string)` (:377-381, shown `fx.toastSeconds`=2.5s, single string slot), `PlayerControlActive` (:150) = `InputLive && !ModalOpen`, `InputLive` (:136-139) needs `State==Playing`, `Update` (:332-352; GameOver branch reads `GameInput.RestartPressed` :339), `OnPlanetLifeChanged -> Power.MarkDirty()` (:317-320), `CreateForTests` (:153-167).
- Game/GameInput.cs - `IInputSource` (:8-35), `GameInput` statics (:37-91), `DeviceInputSource` (:94-143), `NumberFromKeys` (:53-66, keys 1-9,0,-,=,[,],N -> 1..15).
- Game/IDamageable.cs - `IsAlive`, `TakeDamage(float)`; only `Meteor` implements it (buildings are NOT damageable today).
- Buildings/Building.cs - `BuildingKind` enum (:11), static `All` (:17), `Break()` (:149-165), `Dismantle()` (:168-180), `OnRemoved()` hook (:144), `WireCapacity` (:61), `FootprintRadius` (:74-82), `FootprintLevel` (:71), `SetHighlight(Color?)` (:183-201), `Destroyed` event (:104, no subscribers).
- Buildings/BuildingService.cs - `CostOf` (:41-62), `PrefabOf` (:64), `Evaluate/EvaluateAt` (:71-126), `FootprintOf` (:129), `HasClearance/Blocker/ShipBlocks` (:138-175), `UpgradeBlocker` (:181-186), `Place` (:189-199), `TryUpgrade` (:202-250).
- Buildings/BuildController.cs - `BuildTool` enum (:6), tool keys (:86-103), `TryKindOf` (:136-156), U upgrade (:83, :494-501), wire tool + right-click wire removal (:108-118, :376-389).
- Buildings/WireService.cs, PowerNetwork.cs (+ Link/refund), WirePole.cs (tier precedent), Pylon.cs (capacity override), Extractor.cs, ExtractorMotion.cs, NukeSilo.cs (`NukeState`, warhead spend), LaunchPad.cs / RelayNode.cs / Radar.cs (`OnRemoved` overrides), Turret/MissileLauncher/Laser/ShieldGenerator (Consumption reads).
- Core/EnergyMath.cs (:6-39), Core/PowerGraph.cs, Core/WireMath.cs (:43 `Cost`), Core/RelayRules.cs.
- Config/GameConfig.cs (679 lines; see 2.7), Config/PrefabCatalog.cs (117 lines), Config/NukeFxConfig.cs, Config/DefenseRangeConfig.cs, UI/EffectPreferences.cs (`AccessibilityConfig`, serialized group #22).
- Meteors/Debris.cs (`Spawn` :33, `Collect(Wallet)` :113-121), Meteors/Meteor.cs (`ShootDown` :384-398 is the ONLY `Debris.Spawn` caller), Meteors/ImpactResolver.cs (:16-38 `Break()` loop), Meteors/WaveManager.cs (:44, :62 uses `wave.firstWaveDelay/waveInterval`).
- Player/PlayerInteractor.cs (AimedBuilding, E pickup, T mode), Player/Hitscan.cs, Player/PistolWeapon.cs (hold pattern: FireHeld + cooldown, gated by PlayerControlActive/IsRiding/BlocksFire :30-32), Spaceship/SpaceshipSystem.cs (:61 BuildCost, :109-143 UseShipyard, :287-301 ReadInput).
- UI/HudView.cs (wallet label :57/:378-384; target panel :437-588; target key :590-621; menu :1067-1205; ship prompt :995-1009; game over :1242-1264), UI/HudText.cs (:290-303 WirePreviewLine), UI/HudLayout.cs (:91 BuildMenuToolCount=15, :94-106 menu height 154+32*N).

### 1.2 Editor (Assets/Scripts/Editor)
- GameConfigMigrations.cs (194 lines; Steps 1..22), PrototypeBuilder.cs (build pipeline; `LoadOrCreate<GameConfig>` :49, `MigrateAsset` :50), PrefabFactory.cs (:15-78 `Populate`; extractor loop :20-23), ArtPrefabs.cs (:141-187 `BuildExtractor`/`ExtractorMovingNodes`/`AddExtractorMotion`; :106-137 `ApplyPoleAccent` = tier-by-material precedent; :477-500 `BuildPlayer` adds PlayerController/PlayerCameraRig/PistolWeapon/PlayerInteractor/BuildController), NukeArtPrefabs.cs (4차 builder precedent), ArtModels.cs (:24 `ExtractorPistonStroke`, :29 `PowerSocketModels`, :42 `All`), MaterialFactory.cs (:17,:51-61,:114-118 `ExtractorLevel[5]`/`LevelHues` = DEAD leftover, no users), ModelCombiner.cs (Bake: per-prefab combined meshes in Assets/Art/Combined, 24 MB folder), ArtMaterials.cs (shared `Art_Emissive`, peak 1.45), BatchTools.cs.

### 1.3 Assets touched by this area
- Assets/Settings/GameConfig.asset (schemaVersion 22; groups in YAML follow `GameConfig` field order: planet, planetSurface, player, pistol, wave, dropZone, meteors, energy, turret, missileLauncher, nuke, nukeFx, accessibility, laser, defenseRange, shield, detection, radar, pylon, asteroid, spaceship, transmission, build, economy, fx, hud, motion, avatar, wire).
- Assets/Settings/PrefabCatalog.asset, Assets/Prefabs/Extractor_L1..L5.prefab (baked `level:` 1..5 at lines 1347/987/1135/145/235), Assets/Art/Combined/Extractor_L*__* (each prefab ~0.9 MB of combined meshes), Assets/Scenes/Game.unity (rewritten by build mode).

### 1.4 Tests (Assets/Scripts/Tests)
See section 5 (by theme).

---

## 2. Key APIs (exact)

### 2.1 Wallet (Game/Wallet.cs)
```csharp
public sealed class Wallet {
  public int Amount { get; private set; }
  public event Action<int> Changed;            // no subscribers anywhere [V]
  public Wallet(int startAmount)
  public bool CanAfford(int cost) => Amount >= cost;
  public void Add(int amount)                  // 0 -> no event
  public bool TrySpend(int cost)               // false if cost<0 or Amount<cost; no change on false
}
```

### 2.2 BuildingService (Buildings/BuildingService.cs)
```csharp
public int CostOf(BuildingKind kind)                                       // :41  (default -> turretCost)
public GameObject PrefabOf(BuildingKind kind)                              // :64  -> Catalog.GetBuildingPrefab(kind, 1)
public Placement Evaluate(Ray aim, Vector3? playerPosition, Vector3 forwardHint, BuildingKind kind)          // :71
public Placement EvaluateAt(Vector3 point, Vector3 forwardHint, Vector3? playerPosition, BuildingKind kind)  // :81
public Placement EvaluateAt(CelestialBody body, Vector3 point, Vector3 forwardHint, Vector3? playerPosition, BuildingKind kind) // :89
public float FootprintOf(BuildingKind kind, int extractorLevel = 1)        // :129
public bool HasClearance(CelestialBody body, Vector3 point, float radius, Building ignore = null)            // :138
public Building Blocker(CelestialBody body, Vector3 point, float radius, Building ignore = null)             // :156
public Building UpgradeBlocker(Extractor extractor)                        // :181 (null if max level)
public Building Place(BuildingKind kind, Placement placement)              // :189  checks IsValid, AllowedOn, HasClearance, prefab, TrySpend(CostOf)
public bool TryUpgrade(Extractor extractor, out string message)            // :202
enum PlaceResult { NoSurface, NoPrefab, TooFar, TooClose, NotEnoughResources, NotAllowedOnBody, Ok }       // :6-16
```
`EvaluateAt` order of checks (:101-124): NoPrefab -> NotAllowedOnBody -> TooFar (`build.buildRange`=30) -> TooClose (`HasClearance` with `footprint.RadiusOf(kind,1)`) -> NotEnoughResources (`CanAfford(CostOf(kind))`) -> Ok.

### 2.3 Building (Buildings/Building.cs)
```csharp
public enum BuildingKind { Extractor, Turret, MissileLauncher, Laser, ShieldGenerator, Radar, Pylon, LaunchPad, Transmitter, Receiver, WirePoleMk1, WirePoleMk2, WirePoleMk3, NukeSilo }  // :11 (NukeSilo = 13; "append, never renumber")
public abstract BuildingKind Kind { get; }  public abstract string DisplayName { get; }
public virtual float Production => 0f;  public virtual float Consumption => 0f;
public virtual int WireCapacity => WireSettings().buildingCapacity;   // :61
protected virtual int FootprintLevel => 1;                             // :71 (Extractor overrides => level)
public float FootprintRadius                                           // :74 -> footprint.RadiusOf(Kind, FootprintLevel)
public bool IsDestroyed { get; }  public CelestialBody Body  public int NodeId => GetInstanceID();
public Vector3 WireAnchorPosition => wireAnchor != null ? wireAnchor.position : transform.position + transform.up * 1.5f;
public void Break()       // :149 meteor destruction: IsDestroyed=true; All.Remove; OnRemoved(); Power.RemoveBuilding; Stats.BuildingsDestroyed++; Fx.Spark; Destroyed?.Invoke; Destroy(gameObject)
public void Dismantle()   // :168 quiet: IsDestroyed=true; All.Remove; OnRemoved(); Power.RemoveBuilding(this) (wires removed + refunded); Destroy(gameObject). NO Stats change, NO event, NO body refund
protected virtual void OnRemoved() {}                                  // overrides: LaunchPad.cs:93, Radar.cs:150, RelayNode.cs:112
public void SetHighlight(Color? emission)  // :183 MaterialPropertyBlock on ALL renderers; null -> SetPropertyBlock(null) (wipes any other MPB!)
```

### 2.4 PowerNetwork (Buildings/PowerNetwork.cs)
```csharp
public sealed class Link { public Building A, B; public int Cost; public Link(Building a, Building b, int cost = 0); public bool Involves(Building b); }   // :18-37
public PowerNetwork(Func<float> pylonRadiusSource = null, Action<int> refund = null, Func<GameConfig> settingsSource = null)  // :75
public bool Connect(Building a, Building b, int cost = 0)               // :312 raw (no rules); Mathf.Max(0,cost)
public bool Disconnect(Building a, Building b)  /  Disconnect(a, b, out int refund)   // :324/:330  -> refundSink(refund) if >0
public int RemoveBuilding(Building b)                                    // :347 removes every wire touching b, sums Link.Cost, MarkLinksDirty, Changed, refundSink(sum) once; returns #wires
public void Replace(Building oldBuilding, Building newBuilding)          // :365 moves wires to the new object
public int WireCountOf(Building b)  public bool IsLinked(Building a, Building b)  public Link LinkBetween(Building a, Building b)
public PowerGrid GetGrid(Building b)  public IReadOnlyList<PowerGrid> Grids  public float TotalProduction/TotalConsumption
public void MarkDirty()  public void MarkLinksDirty()  public int Version  public int SolveCount
```
`Refresh` (:383-425): `graph.SetNode(b.NodeId, b.Production, b.Consumption)` for every `Building.All`, wires + pylon proximity + transmission pairs -> `graph.Solve()`.

### 2.5 WireService (Buildings/WireService.cs)
```csharp
public int CostOf(double length) => WireMath.Cost(length, Cfg.metersPerCost);                                   // :37
public WireCheck Check(Building a, Building b, out double length, out int cost)                                  // :43  order: Self, DifferentBody, Duplicate, TooLong, CapacityA, CapacityB, Funds, Ok
public bool TryConnect(Building a, Building b, out WireCheck result)                                             // :61  TrySpend(cost) then Power.Connect(a,b,cost); rollback Wallet.Add(cost) if Connect fails
public bool TryRemove(Building a, Building b, out int refund)                                                    // :80  -> Power.Disconnect
public int PoleCost(int tier) => gm.Buildings.CostOf(WirePole.KindOfTier(tier));                                // :88
public WireCheck CheckNewPole(Building first, Placement placement, out double length, out int wireCost, out int totalCost)  // :107 totalCost = CostOf(Mk1)+wireCost
public bool TryConnectNewPole(Building first, Placement placement, out WireCheck result, out Building pole)      // :130 Place(Mk1) then TryConnect; rollback: built.Dismantle(); Wallet.Add(poleCost)
public bool PickWire(Ray ray, float maxDistance, float pickRadius, out PowerNetwork.Link picked)                 // :162
public string Describe(WireCheck check, Building a, Building b, double length, int cost)                         // :196 Funds -> "자원이 부족합니다 (필요 N)"
```
WireMath.Cost (Core/WireMath.cs:43): `ceil(length / metersPerCost)`, exact multiples not rounded up, 0 for non-positive/NaN.

### 2.6 Extractor (Buildings/Extractor.cs) - whole file is 78 lines
`[SerializeField, Min(1)] int level = 1` (:12, baked per prefab) / `Level` (:14) / `FootprintLevel => level` (:16) / `Kind => BuildingKind.Extractor` (:18) / `DisplayName => "추출기 Lv." + level` (:20) / `BaseOutput => energy.GetBaseOutput(level)` (:23-30) / `OnAsteroid => Body is Asteroid` (:33) / `AsteroidMultiplier` (:36-43) / `Production` (:45-55): `OnAsteroid ? EnergyMath.AsteroidExtractorOutput(BaseOutput, AsteroidMultiplier) : EnergyMath.ExtractorOutput(BaseOutput, planet.Life, planet.MaxLife)` / `IsMaxLevel => level >= energy.maxLevel` (:57-64) / `NextUpgradeCost` (:67-76) = `EnergyMath.UpgradeCostInt(upgradeBaseCost, upgradeCostMultiplier, level)` (0 at max).
`EnergyMath` (Core/EnergyMath.cs): `UpgradeCost(base,mult,lvl)=base*pow(mult,lvl)`, `UpgradeCostInt` = RoundToInt, `LifeRatio`, `ExtractorOutput(base,life,maxLife)=base*LifeRatio`, `AsteroidExtractorOutput(base,mult)=base*max(0,mult)`.
`EnergyConfig` (GameConfig.cs:197-212): `maxLevel=5`, `float[] outputByLevel={10,22,38,60,90}`, `upgradeBaseCost=40`, `upgradeCostMultiplier=1.8`, `GetBaseOutput(level)` clamps index to array (empty/null -> 0), `UpgradeCost(level)`.
`PrefabCatalog` (:15-17,:82-109): `GameObject[] extractorLevelPrefabs = new GameObject[5]`, `GetExtractorPrefab(int level)` (clamp 1..len), `GetBuildingPrefab(BuildingKind kind, int extractorLevel = 1)` (switch; default null).

### 2.7 GameConfig groups relevant to the economy (GameConfig.cs)
- `WaveConfig` :139-158 (`firstWaveDelay=25`, `waveInterval=40`, ...); `MeteorConfig` :173-194 (`debrisAmount` 15/55/200); `EnergyConfig` :197-212; `TurretConfig` :215-225; `NukeConfig` :232-263 (`buildCost=600` :234, `energyConsumption=30` :235, `warheadCost=200` :242); `MissileLauncherConfig` :266-276; `LaserConfig` :283-290; `ShieldConfig` :298-311; `RadarConfig` :336-341; `WireConfig` :423-437; `SpaceshipConfig` :454-506 (`buildCost=250` :457); `BuildConfig` :509-526; `FootprintConfig` :564-604 (`RadiusOf(kind, extractorLevel=1)` :581); `EconomyConfig` :607-610 (`startingResources=400`); `PlayerConfig.interactRange=14`, `pickupRadius=5` (:126-127).

### 2.8 Migrations (Editor/GameConfigMigrations.cs)
```csharp
public sealed class Step { int Version; string Description; Action<GameConfig> Apply; Step(int, string, Action<GameConfig>) }   // :19-31
public static readonly IReadOnlyList<Step> Steps = new[] { new Step(1,...), ... new Step(22,...) };                          // :34-162
public static int LatestVersion => Steps[Steps.Count - 1].Version;                                                           // :164
public static int Apply(GameConfig config)        // :167 applies Steps with Version > config.schemaVersion in order; throws if numbering not consecutive from 1; sets schemaVersion
public static int MigrateAsset(GameConfig config) // :182 Apply + EditorUtility.SetDirty only if applied>0
```

### 2.9 Input / aim / test input
```csharp
IInputSource: Vector2 Move, Look; bool JumpPressed, FirePressed, FireHeld, CancelPressed, InteractPressed, CameraTogglePressed, BuildMenuPressed, UpgradePressed, TargetModePressed, RestartPressed, UnlockCursorPressed, SettingsPressed; int NumberPressed; float Scroll;
          bool AscendHeld, DescendHeld, BoostHeld, RollLeftHeld, RollRightHeld, AssistTogglePressed, LevelTogglePressed;   // GameInput.cs:8-35
GameInput.Source { get; set; }  GameInput.ResetToDevice()  GameInput.NumberFromKeys(Func<Key,bool>)   // :41-66
PlayerInteractor.AimedBuilding { get; }  // :17, refreshed every Update :33 via FindAimedBuilding :89-93
Hitscan.Cast(Ray ray, float range, Transform ignoreRoot, out RaycastHit best)     // Hitscan.cs:11
FakeInput (Tests/PlayMode/TestWorld.cs:10-37): every member = settable auto-property; Held/Pressed are NOT auto-cleared (test must reset)
TestWorld.Create(Action<GameConfig> tweak=null, bool withWaves=false, bool terrain=false, bool withPlayer=false, bool asteroids=false)   // :74 config = Object.Instantiate(asset)
TestWorld.SpawnBuilding(BuildingKind kind, Vector3 direction, int extractorLevel = 1) :202 ; SpawnBuilding(CelestialBody, kind, dir, level) :218 ; SpawnBuildingLocal(...) :271 ; SpawnExtractor(Vector3 direction, int level = 1) :227
TestWorld.LimitFrameRate(int fps) :305
```

---

## 3. Control / data flow

### 3.1 Spend
Build: `BuildController.UpdatePlacement` (:191-201) -> `gm.Buildings.Evaluate(rig.AimRay,...)` -> left click `TryPlaceCurrent` (:204-223) -> `BuildingService.Place` (:189-199: `TrySpend(CostOf(kind))` then `Object.Instantiate(prefab, point, rotation, body.transform)`; no per-instance paid-cost record) -> toast `b.DisplayName + " 건설 (-" + CostOf(kind) + ")"` (:221).
Wire: `WireService.Check` (afford at :56) -> `TryConnect` (:61-77) `TrySpend(cost)` -> `Power.Connect(a,b,cost)` stores `Link.Cost`. Auto-pole: `TryConnectNewPole` (:130-154) `Place(Mk1)` then `TryConnect`.
Upgrade: `BuildController.Update` :83 `GameInput.UpgradePressed` -> `TryUpgradeAimed` (:494) -> `interactor.AimedBuilding as Extractor` -> `BuildingService.TryUpgrade` (:202-250): checks max level (`energy.maxLevel`) -> next prefab exists -> `UpgradeBlocker` (footprint of level+1 vs neighbours) -> `TrySpend(extractor.NextUpgradeCost)` -> `Instantiate(nextPrefab, old.position, old.rotation, old.parent)` -> `Power.Replace(extractor, next)` -> `extractor.Dismantle()`. Only wires survive the swap; any other runtime state would be lost.
Ship: E on a pad -> `PlayerInteractor.TryUseSpaceship` -> `SpaceshipSystem.TryInteract` -> `UseShipyard` (:109-143) `TrySpend(spaceship.buildCost)`; calling an existing ship is free.
Nuke: `NukeSilo.Tick` (:58-104): `CanAfford(warheadCost)` before `Warning` (:101), `TrySpend` at the launch instant (:90); cancelled warning costs nothing; toast "핵탄두 자원 부족 (필요 N)" every `resourceNoticeInterval`=5s (:132-137).
Income: meteor shot down -> `Meteor.ShootDown` (:384-398) `Debris.Spawn(pos, debrisAmount)` (vaporized by nuke: no debris) -> debris falls to the ground -> E (`PlayerInteractor.CollectNearby` :111-136, radius `pickupRadius`=5) -> `Debris.Collect(wallet)` -> `wallet.Add(Amount)`; `Stats.ResourcesCollected += total`; toast "자원 +N" (:133); HUD prompt "[E] 파편 줍기  (+N)" (HudView.cs:1057).

### 3.2 Refund (complete list today)
1. Wire removed by right-click: `BuildController.HandleWireCancel` (:376-389) -> `WireService.PickWire` -> `TryRemove` -> `PowerNetwork.Disconnect` (:330-341) -> `refundSink(link.Cost)`.
2. Building removed (Break or Dismantle): `PowerNetwork.RemoveBuilding` (:347-362) sums the `Link.Cost` of every wire touching it, ONE sink call.
3. Sink (GameManager.cs:186-190): `Wallet.Add(refund); Toast("전선 환불 +" + refund)`.
4. Rollbacks: `WireService.TryConnect` :70-75; `TryConnectNewPole` :144-151.
5. Wires removed WITHOUT refund: external `Destroy` of a building (Building.OnDisable :128-137 only marks dirty; `PowerNetwork.Refresh` :392 prunes links with dead endpoints silently), proximity/transmission links (Cost 0 by construction).
6. Never refunded: building bodies (incl. poles), extractor upgrades, ship, warheads.

### 3.3 Removal / cleanup order (Dismantle; Break is the same plus stats/FX/event)
`IsDestroyed=true` -> `All.Remove(this)` -> `OnRemoved()` (LaunchPad: `gm.Ships.OnShipyardRemoved()` -> landed ship `Resettle()`; Radar: `RadarList.Remove`, `Version++`; RelayNode: `Detach()` = unpair partner + `gm.Transmission.Evaluate()`) -> `gm.Power.RemoveBuilding(this)` (remove wires, `MarkLinksDirty()`, `Changed?.Invoke()` [WireView.Rebuild], refund sink [toast]) -> (Break only: `Stats.BuildingsDestroyed++`, `Fx.Spark`, `Destroyed?.Invoke`) -> `Destroy(gameObject)` (applied at frame end; `OnDisable` then only `MarkDirty` because IsDestroyed). A later `gm.Toast(...)` overrides the sink toast (single slot).

### 3.4 Power
`Extractor.Production` is read inside `PowerNetwork.Refresh` (dirty-driven). Dirty sources: `MarkDirty/MarkLinksDirty` (structure), planet life change (GameManager.cs:317-320), `ObserveSettings` (:156-183) comparing a snapshot of `energy.outputByLevel` (length + each element), `asteroid.extractorOutputMultiplier`, `turret/missileLauncher/nuke/laser/shield/radar` consumption and pylon radius. Output formula: planet = `BaseOutput * clamp01(Life/MaxLife)`; asteroid = `BaseOutput * asteroid.extractorOutputMultiplier` (0.5, no life factor).

### 3.5 Input
`PlayerInteractor.Update` (:28-46) every frame: `AimedBuilding = FindAimedBuilding(interactRange)`; E (`InteractPressed`) = ship/pad else debris; T (`TargetModePressed`) = nuke auto toggle else turret mode. `BuildController.Update` (:66-133): returns early (hides preview) if `!gm.PlayerControlActive || player.IsRiding` (:71); B menu; U upgrade; number keys only when menu open (:84); wheel cycle; right click. `PistolWeapon.Update` (:24-39): `FireHeld` + cooldown; skips when `!PlayerControlActive`, riding, or `build.BlocksFire`.

### 3.6 Migration / build
code change -> `Tools\unity-run.ps1 -Mode compile` -> `-Mode build` (`BatchTools.BuildPrototype` -> `PrototypeBuilder.BuildAll`: `LoadOrCreate<GameConfig>` + `GameConfigMigrations.MigrateAsset` (:49-50) -> `MaterialFactory.CreateAll` -> `ArtModels.EnsureReady` -> `LoadOrCreate<PrefabCatalog>` + `PrefabFactory.Populate` -> `NukeAudioAssets.Build` -> `SaveAssets` -> `BuildScene` rewrites Assets/Scenes/Game.unity) -> `-Mode edit` / `-Mode play`. EditMode `TheAssetFile_ActuallyContainsTheNewValues` and every PlayMode `TestWorld.Create` read the saved asset.

---

## 4. Invariants & pitfalls

1. `BuildingKind` values: append only; tests pin `Extractor=0` (DefenseFacilityTextTests.cs:86), `NukeSilo=13`, `Length==14` (BuildToolEnumTests.cs:24-25, RelayRulesAndTextTests.cs:122), `BuildTool` count 16 (BuildToolEnumTests.cs:23; PylonLinkMathTests.cs:397; RelayRulesAndTextTests.cs:121).
2. `Dismantle()` must stay refund-free for bodies (setup/cleanup in 24 PlayMode files, list in B4; WireToolPlayTests.cs:522 asserts it). `Break()` must stay refund-free (meteor/enemy destruction).
3. `AimedBuilding` is refreshed in `PlayerInteractor.Update` only; after a Dismantle in frame N the reference still points at the dying object until next frame (Destroy is end-of-frame). Guard with `IsDestroyed` / clear it (Unity-null caution: DevNotes §6 "Destroy 된 Unity 오브젝트를 필드로 들고 != null ...").
4. HUD target panel and build menu are zero-allocation cached (int-key arrays `menuKey`, `targetKey`; HudAllocationPlayTests asserts 0 bytes in steady state, e.g. :404). Any new per-frame HUD element (demolition bar, wood/ore label, pair costs) must be keyed by ints and rebuilt only when the key changes. Menu cache: `MenuKeyCosts + i` one int per tool (HudView.cs:73-77, :1097-1103); `cannotAfford` is a bitmask `1<<i` (31 tools max).
5. `Building.SetHighlight(null)` calls `SetPropertyBlock(null)` on all renderers (Building.cs:196-198): any per-instance MaterialPropertyBlock used for extractor level glow is wiped by hover/selection clearing (BuildController.ClearHover/ClearSelection) -> re-apply after clear (or put glow in a material variant).
6. `ModelPrefabChecks.AllBuildingPrefabs` (PlayMode/ModelPrefabChecks.cs:~140-155) is a HAND-MAINTAINED list (extractors L1..L5 + 9 kinds, poles excluded on purpose) and `AssertModelBuilding` requires every listed prefab to have a DIFFERENT model composition. Nine extractor prefabs sharing three models would fail it (poles had to be carved out for the same reason). Three tier prefabs on models Lv1/Lv3/Lv5 stay distinct.
7. Each `BuildingKind` prefab: exactly one root collider (no MeshCollider), `wireAnchor` set, `Building` component of the kind, distinct asset (DefenseBuildPlayTests.cs `CostsAndPrefabs_AreWiredForAllKinds`; TransmissionBuildPlayTests.cs:176-178 counts distinct prefabs per kind; ArtPrefabTests `EveryBuildingKind_HasItsOwnPrefabAsset_SeventeenInAll` counts 18).
8. Loops over `Enum.GetValues(typeof(BuildingKind))` that call `Evaluate/Place/SpawnBuilding` on EVERY kind (expect `PlaceResult.Ok`, building count == kind count): AsteroidBuildRulesPlayTests.cs:52/68/86/128/143, AsteroidFacilitiesPlayTests.cs:131, FootprintPlayTests.cs:29/59/108, HudTargetCachePlayTests.cs:84 (spawns each kind, connects to a helper extractor, expects "전선 연결 1/" in the HUD label), DefenseBuildPlayTests.cs:168, TransmissionBuildPlayTests.cs:176, RelayRulesAndTextTests.cs:21-23 (all ordered pairs). A new "HQ" kind must either be placeable through the normal service path (prefab + cost + footprint + one collider; no BuildTool needed) or those loops need a filter helper.
9. YAML regex tests pin key ORDER: `build:` (GameConfigMigrationTests.cs:725) = buildRange, footprint{gap, extractorByLevel x5, turret, missileLauncher, laser, shieldGenerator, radar, pylon, launchPad, transmitter, receiver, wirePole, nukeSilo}, extractorCost ... wirePoleMk3Cost; `wire:` (:727) ends at `aimRange: 30\n`; `turret:` (:709) ends at `defaultTargetMode: 0\n`; ship (:734) starts `buildCost: 250`. Appending after the last key is safe; inserting is not.
10. A fresh asset path must equal code defaults: `NewAssetAndCodeDefaults_Agree...` (GameConfigMigrationTests.cs:506-629) applies ALL steps to `CreateInstance<GameConfig>()` and compares `JsonUtility.ToJson` with an untouched instance -> every step must be a no-op on defaults, and steps that copy `new XConfig()` copy the CURRENT defaults (so historic group copies silently pick up 5차 defaults - fine, but literal asserts like `Assert.AreEqual(100, v5.build.launchPadCost)` (:280) then fail if the cost default/type changes; they keep passing under cost option B (legacy ints untouched)).
11. Tests mutate config arrays at runtime to drive power (`energy.outputByLevel[4]=...`: NukeWeaponPlayTests.cs:131-159, HudTargetCachePlayTests.cs:105-109/179-184/215, PowerCachePlayTests.cs:112-126/237). PowerCachePlayTests.cs:104-128 pins `GetBaseOutput` clamping semantics (shorter array -> last value, empty/null -> 0, grown array detected). Keep a flat clamped `float[]` as the output table (ObserveSettings code is already generic over it) to keep these semantics.
12. `TestWorld.SpawnBuilding(kind, dir, extractorLevel)` -> `Catalog.GetBuildingPrefab(kind, level)` (TestWorld.cs:218-225); `SpawnExtractor(dir, level)` passes `level` as PREFAB level. If prefab level and upgrade level are decoupled this helper silently changes meaning for 120 call sites.
13. Real-time vs game-time: `Time.deltaTime` is scaled by the Step-1 dev time scale; use `Time.unscaledDeltaTime` for the 1 s hold; DefenseScenarioPlayTests uses `Time.captureDeltaTime = 1/60` (:80-81).
14. `PlayerControlActive` (GameManager.cs:150) is false in GameOver, in the F10 settings menu (`ModalOpen`) and while the cursor is unlocked -> gating demolition/repair on it automatically avoids the GameOver-R conflict and F10.
15. `GameStats.ResourcesCollected` is asserted == 25 in MeteorPlayTests.cs:352 and AsteroidWalkPlayTests.cs:531 (collected amount of a 25-unit debris).
16. `HudLayout.BuildMenuToolCount` (:91) drives menu height 154+32*N (634 for 15); EditMode HudLayoutTests pin 634/930 (lines ~71-75, 264-290, 323-345).
17. Phase4BalanceTests.cs:20-27 and GameConfigMigrationTests.cs:48-497 reference `c.economy.startingResources` / `c.build.xxxCost` as ints.
18. Scene-based tests (DefenseScenarioPlayTests, VisualSmokePlayTests) load Assets/Scenes/Game.unity and its real asset config (waves running with real `waveInterval`).

---

## 5. Tests touching this area (file -> what asserted -> effect of the 5차 change)
Effect codes: S1 demolition, S2 extractor x3, S3 wood/ore, S5 repair.

### 5.1 Wallet API (S3): 38 PlayMode files (+1 EditMode name-only)
Counts of "Wallet|wallet" mentions per file: WireToolPlayTests 59, WireServicePlayTests 39, NukeWeaponPlayTests 18, PylonPowerPlayTests 18, AsteroidBuildRulesPlayTests 17, ShipyardPlayTests 16, SpaceshipPlayTests 13, BuildPlayTests 12, TransmissionBuildPlayTests 12, LaunchPadBuildPlayTests 11, TransmissionPairingPlayTests 11, DefenseBuildPlayTests 10, HudAllocationPlayTests 10, HudStatusPlayTests 10, PylonBuildPlayTests 10, RadarBuildPlayTests 10, DefenseScenarioPlayTests 9, FootprintPlayTests 9, EnergyPlayTests 8, AsteroidSystemsPlayTests 5, MeteorPlayTests 5, NukeInteractionPlayTests 5, HudShipPanelPlayTests 4, VisualSmokePlayTests 4, AsteroidFacilitiesPlayTests 3, TurretTargetingPlayTests 3, AsteroidWalkPlayTests 2, CelestialBodyPlayTests 2, and 1 each: ArtPrefabPlayTests, GameSceneDecor, HudTargetCachePlayTests, NukeEffectsPlayTests, NukeEffectsVisualPlayTests, Phase3PerformancePlayTests, PlanetSurfacePlayTests, PowerCachePlayTests, SpaceshipScenarioPlayTests; EditMode HudShipTextTests.cs:238 (test name only).
By member: `Wallet.Add` 89 (funding: `Add(1000)`, `Add(10000)`...), `Wallet.Amount` 224 (+9 lowercase local var `wallet.Amount`) = ~121 asserts / ~79 read-into-local / 14 Metric.Log / 12 drain-or-leave / 7 other, `TrySpend` 20, `CanAfford` 2.
Drain / boundary patterns that need REAL pair logic (cannot be satisfied by a total-based shim): `TrySpend(Wallet.Amount)` (drain all): EnergyPlayTests.cs:126, HudAllocationPlayTests.cs:304/371/394, HudStatusPlayTests.cs:695/732/756/982, NukeWeaponPlayTests.cs:27, SpaceshipPlayTests.cs:84, WireServicePlayTests.cs:37, WireToolPlayTests.cs:42; "leave cost-1" boundaries: AsteroidBuildRulesPlayTests.cs:188, DefenseBuildPlayTests.cs:204, HudShipPanelPlayTests.cs:600, LaunchPadBuildPlayTests.cs:92, PylonBuildPlayTests.cs:104, RadarBuildPlayTests.cs:98, TransmissionBuildPlayTests.cs:119, BuildPlayTests.cs:125-126 (+ `SetWallet(n)` helpers in WireServicePlayTests.cs:35 / WireToolPlayTests.cs:40 with exact amounts at :261/270/394/401 and :235/244/435/438/876/882). Funding helpers `if (!CanAfford(cost)) Add(cost)`: HudShipPanelPlayTests.cs:27, Phase3PerformancePlayTests.cs:211.

### 5.2 Cost fields / CostOf (S3): 32 files, ~370 mentions
GameConfigMigrationTests 129, DefenseBuildPlayTests 52, SpaceshipConfigTests 14, HudStatusPlayTests 13, BuildPlayTests 12, PylonLinkMathTests 11, RelayRulesAndTextTests 11, PylonPowerPlayTests 11, HudAllocationPlayTests 7, WireMathTests 6, ArtPrefabPlayTests 6, EnergyPlayTests 6, DetectionMathTests 5, EnergyMathTests 4, NukeConfigTests 4, AsteroidBuildRulesPlayTests 4, AsteroidSystemsPlayTests 4, DefenseScenarioPlayTests 4, LaunchPadBuildPlayTests 4, PylonBuildPlayTests 4, RadarBuildPlayTests 4, SpaceshipPlayTests 4, WireToolPlayTests 4, TransmissionBuildPlayTests 3, Phase4BalanceTests 2, CelestialBodyPlayTests 2, HudShipPanelPlayTests 2, HudTargetCachePlayTests 2, WireServicePlayTests 2, NukeModelPlayTests 1, ShipyardPlayTests 1, VisualSmokePlayTests 1.
Hard-coded numeric cost asserts (will change with redistribution): DetectionMathTests.cs:55 (radar 90) and :53 (radar/turret ratio 0.5..2); NukeConfigTests.cs:25/50 (custom 247/777 preserved - must stay valid); PylonLinkMathTests.cs:382-388 (pylon 70; `pylonCost > extractorCost`; `< turretCost`; longest wire 12; 100 m = 4); RelayRulesAndTextTests.cs:97-98 (200/200); SpaceshipConfigTests.cs:53,65-68 (ship 250; pad 100; `launchPad == laser`; `>= extractor`; `<= shield`; ship > pad), :118 (custom 300); DefenseBuildPlayTests.cs:149-163 (CostOf == cfg fields; exact array `{60,80,120,100,150,90,70,100,200,200,20,40,70}`; Mk1<Mk2<Mk3), :~178-183 (new defence kinds cost / turretCost in [0.5,2]); NukeModelPlayTests.cs:135 (silo 600); NukeInteractionPlayTests.cs:15-31 (silo 600 + wallet); TransmissionBuildPlayTests.cs:116 (200); PylonPowerPlayTests.cs:423/451 (pylon 70), :466 (280 m = 12); BuildPlayTests.cs:116-133,203-214,257; DefenseScenarioPlayTests.cs:95 (400), :205-216 (529 = 520 + 9, grant 129, `400 - spent`), :~176-180 (4 extractors + 3 turrets + Mk2 pole + 7 wires), :109-110 (production 40, consumption 36).
GameConfigMigrationTests.cs (EditMode) cost lines: sets `c.build.laserCost=1` (:61), radar 5 (:66), pylon 8 (:69), launchPad 3 (:76), transmitter 4/receiver 5 (:80-81), `spaceship.buildCost=1` (:104), asserts vs `new BuildConfig()` (:130,135,138,142,145,146), literal asserts :152 (250), :274-281 (v5: 77/55/70/100/250), :288-313, :322-336 (200/200), :344-355, :367-377, :432-440, :447, :458, :475-477 (20/40/70), :489-493, :538/541/549/554-555/585-586/625-626 (fresh defaults), :661-698 (asset == code defaults), :725 (YAML), :734 (ship YAML buildCost 250).

### 5.3 Extractor levels / outputs / prefabs (S2)
- `SpawnExtractor` calls (120): EnergyPlayTests 12, PylonPowerPlayTests 12, PowerCachePlayTests 11, ShieldGeneratorPlayTests 9 (8x level 5), DetectionTargetingPlayTests 6, HudTargetCachePlayTests 6, CombatPlayTests 5, LaserPlayTests 5, PylonDisplayPlayTests 5, WireToolPlayTests 5 (all Lv1), FootprintPlayTests 4, HudStatusPlayTests 4, MachineMotionPlayTests 4, MachineAimPlayTests 3, MissileLauncherPlayTests 3, BuildPlayTests 2, HudAllocationPlayTests 2, HudLayoutPlayTests 2, RadarDetectionPlayTests 2, TransmissionGridPlayTests 2, TransmissionPairingPlayTests 2, TurretTargetingPlayTests 2, and 1 each in AsteroidFacilitiesPlayTests, AsteroidPlanetUnchangedPlayTests, DefenseEffectsPlayTests, LaunchPadBuildPlayTests, NukeEffectsPlayTests, NukeModelPlayTests, NukeWeaponPlayTests, Phase4MissilePlayTests, PylonBuildPlayTests, RadarBuildPlayTests, TransmissionBuildPlayTests (+ the definition TestWorld.cs:227). Level argument: 5 x40, 1 x38, default x15, 3 x11, 2 x9, variable x7 (`level`, `radarPowerLevel`, `extractorLevel`, `1 + i % 5`).
- `SpawnBuilding/SpawnBuildingLocal(…BuildingKind.Extractor…, level)`: AsteroidFacilitiesPlayTests.cs:46,47,87,212,314; AsteroidMeteorPlayTests.cs:311,458,519; AsteroidSystemsPlayTests.cs:248,293; AsteroidWalkPlayTests.cs:553; CelestialBodyPlayTests.cs:674,730,788,790; HudStatusPlayTests.cs:326; HudTargetCachePlayTests.cs:125; MeteorPlayTests.cs:39; PowerCachePlayTests.cs:167; PylonPowerPlayTests.cs:130,378,380; TransmissionGridPlayTests.cs:261,267; TransmissionPairingPlayTests.cs:338; PerfWorld.cs:87 (`case 'E'`: level 5).
- Direct prefab spawns `GetExtractorPrefab(n)`: GameSceneDecor.cs:83 (levels 1..5 row), VisualSmokePlayTests.cs:344,495,645,649,832,879,995,1018,1042,1219,1351, DefenseEffectsPlayTests.cs:137, NukeEffectsVisualPlayTests.cs:68, PlanetPerformancePlayTests.cs:322, ArtCombinedMeshPlayTests.cs:136-137, ArtShowcasePlayTests.cs:188-192,239, ModelPrefabChecks.cs:147, EnergyPlayTests.cs:158-190, FootprintPlayTests.cs:124, FootprintTests.cs:168, ArtPrefabTests.cs:30,155,363,390,506,547.
- Output / config: EnergyPlayTests.cs:25-52 (every level `outputByLevel[i]`, half life), :61-76, :93-117 (upgrade chain cost `round(base*mult^level)`, `IsMaxLevel`), :123-128 (insufficient funds), :138-149 (upgrade keeps wire/grid), :158-190 (catalog length == `energy.maxLevel`, 5 distinct prefabs, component level), :211-269; EnergyMathTests.cs:47-52,72-88; SphereMathAndRulesTests.cs:139-142 (`maxLevel == outputByLevel.Length`, strictly increasing); RelayRulesAndTextTests.cs:220-259 (asteroid x0.5 per level 10->5 ... 90->45; `ExtractorOutputText` strings); AsteroidFacilitiesPlayTests.cs:46-116,314-325 (per-level asteroid outputs, upgrade chain on asteroid, `IsMaxLevel`); PowerCachePlayTests.cs:87-128,167,237 (numbers 22/38/90/81/5); PylonPowerPlayTests.cs:72-98 (90/22), :170-237 (10/22), :378-404 (90/38), :502-527 (38); VisualSmokePlayTests.cs:657 (grid 90); CombatPlayTests.cs:171 (shortage = `GetBaseOutput(1)/turret use`); HudTargetCachePlayTests.cs:103-127 (`outputByLevel[0]`, `upgradeBaseCost`, `maxLevel=4/2`, `extractorOutputMultiplier`), :135-215; NukeWeaponPlayTests.cs:131-159 (`outputByLevel[4]`); BuildPlayTests.cs:310-330 (U key, `NextUpgradeCost`, Level 2); TurretTargetingPlayTests.cs:447-475 (U on a turret does nothing; extractor Level stays 1).
- Footprint (S2): FootprintTests.cs:18-26 (table kind/level/model incl. Extractor_Lv1..5), :52 (`extractorByLevel` == {5,6.9,8.8,11.2,15}), :94-104 (monotonic, clamp 0->Lv1, 9->Lv5, empty array -> 0), :118-123, :152-157 (`ExtractorUpgradeLine` strings incl. "(공간 부족)"), :165-170; FootprintPlayTests.cs:28-35 (cases per level), :102, :124, :160-250 (`UpgradeBlocker`/"공간 부족"/Lv1..5 chain/self & other-body ignore) - these upgrade-space tests contradict the spec ("same model and footprint -> no space check") and must be rewritten as "never blocked"; PylonLinkMathTests.cs:378 (`RadiusOf(Extractor,5)*2+gap < pylon.radius`); ArtShowcasePlayTests.cs:188; GameConfigMigrationTests.cs:94,465-480,567 (`extractorByLevel`).
- Art / model tests: ArtPrefabTests.cs:30 (`Extractor_L1..5`), :155,363,390,506,547; ArtModelImportTests.cs:30-31,69-82,302,329-336 (model dimensions/nodes; unaffected if models stay); MachineMotionPlayTests.cs:43,92 (drill/gear/aux/piston per level 1..5), ArtCombinedMeshPlayTests.cs:136-137; ModelPrefabChecks.cs:147; EnergyPlayTests.cs:158-190; TransmissionBuildPlayTests.cs:176-178.
- Wire capacity (S2): HudStatusPlayTests.cs:865 (`(Extractor, wire.buildingCapacity, false)` -> must become 3); WireServicePlayTests.cs:125,242-243 and WireToolPlayTests.cs:175 (use Turrets/relays - unaffected); WireMathTests.cs:93-97 (defaults; extend); HudStatusPlayTests.cs:910, HudShipPanelPlayTests.cs:613 (pad uses buildingCapacity).

### 5.4 Kind / tool enumeration (S2 tier kinds, S5 HQ kind, any new tool)
BuildToolEnumTests.cs:23-28 (BuildTool Length 16, BuildingKind Length 14, NukeSilo 13), RelayRulesAndTextTests.cs:21-60 (pair totals 196/2/2/48/144 - formula for N kinds: total N^2, pair 2, same-kind 2, relay+ordinary 2*(N-2)*2, ordinary-only (N-2)^2; N=17 -> 289/2/2/60/225), :121-122, :150-165 (number-key map), PylonLinkMathTests.cs:397, NukeTargetingTests.cs:37 (N key = 15), DefenseBuildPlayTests.cs:27-45 (`ComponentOf` default -> Extractor: tier kinds OK, HQ needs a case), :110-140 (wheel cycle 16 steps, expected list, last tool), :168-186 (all kinds: prefab, component, 1 collider, no MeshCollider, distinct), HudStatusPlayTests.cs:~943-980 (menu lines, key/name arrays, line indices), HudLayoutTests.cs:71-75,264-290,323-345 (menu 634/930), TransmissionBuildPlayTests.cs:176-178, FootprintPlayTests.cs:107-111 (9.5 m rule: only LaunchPad & NukeSilo TooClose), AsteroidBuildRulesPlayTests.cs:44-92,120-150, AsteroidFacilitiesPlayTests.cs:131, HudTargetCachePlayTests.cs:82-97, FootprintTests.cs:18-26,72-91 (`PowerSocketModels.Length == checked`), ArtPrefabTests (`Replaced()` list; counts 18 etc.).

### 5.5 Wire / pole / refund (S1)
WireToolPlayTests.cs:498-527 (pole Break/Dismantle: wires refunded once, NOT the pole body), WireServicePlayTests.cs:300-345 (building/turret break/dismantle: wire refunds exact, once; pole spawned free via `world.SpawnBuilding`), :278-297 (`RemovingAWire_RefundsWhatWasPaid_EvenAfterTheCostSettingChanged`: refund = stored `Link.Cost`, toast contains "환불" - the "paid price is stored" semantic), :255-276 (exact-cost boundary via `SetWallet`), PowerNetwork refund tests in PylonPowerPlayTests; EnergyPlayTests.cs:287-323 (Break/Dismantle of extractors); 24 PlayMode files call `Dismantle()`/`Break()` as setup/cleanup (list in B4).

### 5.6 HUD strings with cost/resource (S3)
HudStatusTextTests.cs:264-283 (`HudText.WirePreviewLine(check, lenM, maxM, int cost, toGround)` exact strings "비용 3", "기둥 포함 비용 23", "자원 부족 (필요 3)"), HudShipTextTests.cs:238-246 (`ShipBuildPromptText(int, bool)` exact string), FootprintTests.cs:152-157 (`ExtractorUpgradeLine(bool,int,bool)`), RelayRulesAndTextTests.cs:253-259 (`ExtractorOutputText`), HudStatusPlayTests.cs:532,659,701,763 (menu "최대 100m · 비용 1", warn-colored "자원 부족 (필요 N)"), HudAllocationPlayTests.cs:401-404, HudLayoutTests (TopLeft panel rect only; the resource label text is NOT asserted anywhere).

### 5.7 Migration / default-value tests (S2, S3, waves)
GameConfigMigrationTests.cs (5 tests: :35 CRLF, :48-497 pending-steps + user-edit preservation for every historic version, :500 step numbering, :506-629 fresh == migrated + hard-coded defaults, :645-766 asset file YAML, :769 scene camera), Phase4BalanceTests.cs:12-36 (Migration18), NukeConfigTests.cs:10-56 (Migration19/20 preservation of 247/777/123/5/105/8), DefenseMigrationTests.cs:16-37 (range migration; `GameScene_ExplicitlyStoresAsteroidSpawning`), SpaceshipConfigTests.cs:52-118, WireMathTests.cs:87-110 (defaults), DetectionMathTests.cs:46-60, PylonLinkMathTests.cs:365-398, RelayRulesAndTextTests.cs:85-107.

### 5.8 Waves (S3: interval 40 -> 300)
DefenseScenarioPlayTests.cs:26 (`MaximumSimulatedSeconds = 650`), :128-153 (5 waves must finish under the cap: 25 + 4*40 = 185 s today, 25 + 4*300 = 1225 s after), :319/389 (reads `waveInterval`). Tests that set an explicit interval and are safe: AsteroidPlanetUnchangedPlayTests.cs:549-551, DropZonePlayTests.cs:643-650, MeteorPlayTests.cs:473-478.

### 5.9 Input (S1, S5)
FakeInput (TestWorld.cs:10-37) is the only fake. `FakeInput.AssistTogglePressed` is never set by any test (grep): ship tests drive `ShipInput.ToggleAssist = true` straight into `Spaceship.Step` (HudShipPanelPlayTests.cs:281,303,354,449; SpaceshipPlayTests.cs:65,72,291; SpaceshipScenarioPlayTests.cs:109), so the real X path (`SpaceshipSystem.ReadInput` :298 -> `Spaceship.cs:298 if (input.ToggleAssist) AssistOn = !AssistOn`) is not exercised with FakeInput at all. No test uses `RestartPressed`/`Restart()` (grep) -> S5 R repair breaks no test. `FireHeld` is never driven by tests (PistolWeapon.Fire(Ray) is called directly).

---

## 6. Numbered answers to the questions (B1 - B9)

### B1. Wallet
- Full API: section 2.1. Event `Changed` has no subscribers; HUD polls `Amount` every frame (HudView.cs:378, cache `lastWallet` :57).
- Runtime call sites (file:line): `new Wallet(config.economy.startingResources)` GameManager.cs:184; `Wallet.Add(refund)` GameManager.cs:188 (wire refund sink); `CanAfford`: BuildingService.cs:117 (placement), WireService.cs:56 (`Check`), :122 (`CheckNewPole`), NukeSilo.cs:101, HudView.cs:1037 (ship prompt), :1101 (menu bitmask), :1201 (`MenuLine`); `TrySpend`: BuildingService.cs:193 (`Place`), :235 (`TryUpgrade`), WireService.cs:65 (`TryConnect`), SpaceshipSystem.cs:120, NukeSilo.cs:90; `Add`: WireService.cs:72, :148, Debris.cs:118 (`wallet.Add(Amount)` via `Collect(Wallet)`; Debris.cs:113 called from PlayerInteractor.cs:127); `Amount`: HudView.cs:378. Wallet type mentions elsewhere: GameManager.cs:73.
- Tests: counts in 5.1 (345 mentions / 38 files; member split 89/224/20/2).
- HUD display & names: label object "Resources" (HudView.cs:233 `UiKit.Label(tl, "Resources", 32, TextAnchor.UpperLeft, UiKit.Accent, 18, 8, 420, 44)`), text `"자원  <b>" + wallet + "</b>"` (HudView.cs:383), updated in `RefreshTopBars` (:371) only when the int changes. Other literals: "자원이 부족합니다" (BuildController.cs:233 `Describe(PlaceResult.NotEnoughResources)`), "자원이 부족합니다 (필요 N)" (BuildingService.cs:237 upgrade; WireService.cs:211 `WireCheck.Funds`), "자원이 부족합니다 (우주선 건조 비용 N)" (SpaceshipSystem.cs:120), "핵탄두 자원 부족 (필요 N)" (NukeSilo.cs:135), "자원 부족 (필요 N)" (HudText.cs:303 wire preview line), "자원 +N" (PlayerInteractor.cs:133), "전선 환불 +N" (GameManager.cs:189), "[E] 파편 줍기  (+N)" (HudView.cs:1057), "비용 N" in build menu (HudView.cs:1204), "[U] 업그레이드  비용 <b>N</b>" (HudView.cs:1009), "탄두 비용 N" (HudView.cs:490), "[E] 우주선 건조 (비용 N)" (HudView.cs:997-1000), "건설 (-N)" toast (BuildController.cs:221), "전선을 연결했습니다 (-N)" (:330), "전선 기둥을 세우고 연결했습니다 (-N)" (:362), "추출기 Lv.N 업그레이드 (-N)" (BuildingService.cs:248), "우주선을 건조했습니다 (-N)" (SpaceshipSystem.cs:130).
- Insufficient funds are reported by: `PlaceResult.NotEnoughResources` (tinted red preview via `BuildPreview` invalid material + hint line "자원이 부족합니다"), `WireCheck.Funds` (wire preview line in warn color + toast), toasts (single-slot, 2.5 s), build-menu cost numbers turn `UiKit.Warn` colour when `!CanAfford` (HudView.cs:1202-1204), ship prompt cost in warn colour (:997-1000), nuke notice toast throttled 5 s. No sound/animation.

### B2. Cost table (every number today) and representation
Representation: plain `int` everywhere (no struct). Not float; the only float is the upgrade formula rounded to int (`Mathf.RoundToInt`, EnergyMath.cs:17).

| Item | Config field (file:line) | Default | Spend path | Refund path |
|---|---|---|---|---|
| Starting wallet | `economy.startingResources` GameConfig.cs:609 | 400 | grant: GameManager.cs:184 | - |
| 추출기 (Lv1) | `build.extractorCost` :513 | 60 | BuildingService.Place :193 | none |
| 기관총 포탑 | `build.turretCost` :514 | 80 | same | none |
| 미사일 발사대 | `build.missileLauncherCost` :515 | 120 | same | none |
| 레이저 | `build.laserCost` :516 | 100 | same | none |
| 보호막 발생기 | `build.shieldGeneratorCost` :517 | 150 | same | none |
| 레이더 | `build.radarCost` :518 | 90 | same | none |
| 송전탑 | `build.pylonCost` :519 | 70 | same | none |
| 우주선 건조소 | `build.launchPadCost` :520 | 100 | same | none |
| 송신기 / 수신기 | `build.transmitterCost` :521 / `receiverCost` :522 | 200 / 200 | same | none |
| 전선 기둥 Mk1/Mk2/Mk3 | `build.wirePoleMk1Cost..3` :523-525 | 20 / 40 / 70 | Place :193; auto Mk1: WireService.TryConnectNewPole :138 | none for body (only rollback WireService.cs:147-148) |
| 핵 사일로 | `nuke.buildCost` :234 (CostOf case BuildingService.cs:47) | 600 | Place :193 | none |
| 핵탄두 (per launch) | `nuke.warheadCost` :242 | 200 | NukeSilo.cs:90 | none (cancelled warning free) |
| 우주선 건조 | `spaceship.buildCost` :457 | 250 | SpaceshipSystem.cs:120 | none; 호출 free (:134-141) |
| 전선 | `wire.metersPerCost` :427 -> `WireMath.Cost` | ceil(len/25): 25 m=1, 100 m=4, pylon-pylon 300 m=12 | WireService.TryConnect :65 | Disconnect/RemoveBuilding via sink; TryConnect rollback :72 |
| 추출기 업그레이드 | `energy.upgradeBaseCost` :202=40, `upgradeCostMultiplier` :203=1.8 | round(40*1.8^L): Lv1->2 72, 2->3 130, 3->4 233, 4->5 420 | BuildingService.TryUpgrade :235 | none |
| 파편 보상 | `meteors[].debrisAmount` :181 | Small 15 / Medium 55 / Large 200 | income: Debris.Collect :118 | n/a |
No ammo/consumable costs exist for turret, missile launcher, laser, pistol (verified: no Wallet use in their files). No kill rewards other than debris. Nuke vaporized meteors leave no debris.
Refund policies today: wires 100% of what was paid (stored in `Link.Cost`, immune to later config edits); rollbacks 100%; bodies/upgrades/ship/warheads 0%.

Sites that CONSTRUCT a cost: BuildingService.cs:41-62; Extractor.cs:67-76 + EnergyMath.cs:9-18 + GameConfig.cs:211; WireMath.cs:43-47; WireService.cs:37,52,88,119-120; SpaceshipSystem.cs:61,117; NukeSilo.cs:90,101,135 + HudView.cs:490,638; PowerNetwork.cs:27-33,312-317 (`Math.Max(0,cost)`); GameManager.cs:184,186-190; Debris.cs:23,118; PlayerInteractor.cs:127-133; BuildController.cs:49,221,326-333,356-362,440-450,463-480; HudView.cs:57,65,378-383,995-1009,1036-1042,1085-1109,1162-1181,1198-1215; HudText.cs:290-303.
Sites that COMPARE: Wallet.cs:17,29; BuildingService.cs:117; WireService.cs:56,122; NukeSilo.cs:101; HudView.cs:1037,1101,1201.
Minimal-churn representation options (see section 7 for the pick):
 (A) `[Serializable] struct ResourceCost { int wood; int ore; }` replaces `int` in `CostOf`, `NextUpgradeCost`, `Link.Cost`, refund sink, HUD formatters; wallet gets `Add/CanAfford/TrySpend(ResourceCost)`. Churn: 13+3 config field types, ~9 runtime signatures, ~370 test cost mentions, ~335 wallet test lines.
 (B) Keep every legacy `int xxxCost` field untouched (they stay readable by old steps and old tests) and ADD new pair fields; game reads only the pair. Old config/migration tests keep compiling and passing; dead fields remain in the asset.
 (C) Keep the ints as TOTAL cost points and add a per-item wood share (`CostOf` returns a pair = split). Existing config tests, ratios (e.g. pylon between extractor and turret), user-edit preservation and the 1:4:12 rule survive; only code that needs the pair changes. Rounding rule must be defined (wood = round(total*share), ore = total - wood).
 Wire cost special case: it is `ceil(len/25)` units; keeping `WireMath.Cost` (+ all WireMathTests) returning int UNITS and pricing a unit with a pair avoids touching ~40 wire-test asserts; `Link.Cost` must still store what was PAID (pair) for exact refunds.

### B3. Extractor
- Files: Buildings/Extractor.cs, ExtractorMotion.cs (animation only: drill/gear/aux/pistons driven by `building.PowerSatisfaction` through `Tick(dt, satisfaction)` :63-114; nodes baked per prefab), Editor/ArtPrefabs.cs:141-187, PrefabFactory.cs:20-23, ArtModels.cs:24,29,42, Assets/Prefabs/Extractor_L1..L5.
- Config group: `EnergyConfig` (outputs `{10,22,38,60,90}`, `maxLevel`=5, upgrade formula), `build.extractorCost`=60 (Lv1 only; no per-level build cost), `footprint.extractorByLevel`, `asteroid.extractorOutputMultiplier`=0.5 (GameConfig.cs:408), `motion.*` speeds, `wire.buildingCapacity`=1.
- Output flow: `Extractor.Production` (see 3.4) is read per grid solve; planet: `BaseOutput * LifeRatio`; asteroid (`Body is Asteroid`): `BaseOutput * 0.5`, life ignored. Level 5 on a planet at life 50% = 45.
- 'U' flow: input `GameInput.UpgradePressed` read in `BuildController.Update` :83 (works with menu closed; blocked while `!PlayerControlActive` or riding); target = `PlayerInteractor.AimedBuilding as Extractor` (14 m); `TryUpgrade` order: destroyed? -> max level? -> next prefab exists? -> `UpgradeBlocker` (space) -> `TrySpend(NextUpgradeCost)` -> swap (Instantiate next prefab at `old.position, old.rotation, old.parent`; `gm.Power.Replace`; `old.Dismantle()`). Messages: "추출기 Lv.N 업그레이드 (-C)" / "이미 최대 레벨입니다" / "공간 부족 (Lv.N 점유 반경 R m 가 X 와 겹칩니다)" / "자원이 부족합니다 (필요 C)". Space check: `Blocker(body, pos, FootprintOf(Extractor, level+1), ignore: self)` using `footprint.extractorByLevel` (5.0/6.9/8.8/11.2/15.0). The spec makes this check moot (same model per tier).
- Build menu: ONE line `MenuLine(tool == BuildTool.Extractor, "1", "추출기      ", BuildingKind.Extractor)` (HudView.cs:1136); `MenuCost(0)` :1167; key 1 (`BuildController.cs:88`); `TryKindOf(Extractor)` :140. Placement uses `BuildingService.PrefabOf(Extractor)` = level-1 prefab.
- HUD/info text: target panel branch HudView.cs:458-467: `"<b>" + DisplayName + "</b>  /  최대 Lv." + energy.maxLevel`, `ExtractorOutputText(onAsteroid, production, baseOutput, lifeRatio, asteroidMultiplier)` (:765; strings tested at RelayRulesAndTextTests.cs:253-259), grid line, wire usage line, `ExtractorUpgradeLine(isMax, nextCost, noRoom)` (:1006; "최대 레벨" / "[U] 업그레이드  비용 <b>N</b>[  (공간 부족)]"). Cache key (`CaptureTargetKey` :603-618) = Level, `energy.maxLevel`, OnAsteroid, Production, BaseOutput, multiplier/life%, IsMaxLevel, NextUpgradeCost, noRoom.
- ArtPrefabs mapping: `BuildExtractor(level)` builds root `Extractor_L{level}` from FBX `Extractor_Lv{level}` (bounding sizes in ArtModelImportTests.cs:30-31; footprint radii derive from them, FootprintConfig tooltip :567), one BoxCollider over the above-ground part (`AddBox`), bakes `level` (PrefabFactory.SetInt), `wireAnchor` = `Socket_Power`, `ExtractorMotion` (drill, gear, Lv5 aux drills, 2 pistons for Lv1-3 / 4 for Lv4-5, stroke 0.47/0.69/0.91/1.13/1.35), `ModelCombiner.Bake`. Emission = the shared `Art_Emissive` material (cyan, peak 1.45) for every level - NO per-level glow exists in the art path (MaterialFactory.ExtractorLevel/LevelHues are dead code), so "level = emission brightness" is new work (per-instance MPB or material variants like `ApplyPoleAccent`).
- Tests referencing extractor levels: section 5.3 (counts and lines).

Design question: 3 tiers x Lv1..3 as (i) new BuildingKinds vs (ii) one kind + tier field:
(i) Three kinds (recommended). Append `ExtractorTier2`, `ExtractorTier3` (names TBD) after `NukeSilo=13` -> 14, 15 (HQ would be 16). `Extractor` stays 1단. Precedent: WirePole.
  MUST change: Building.cs enum + doc; Extractor.cs (baked `tier` 1..3, runtime `level` 1..3, `Kind` switch, `DisplayName` "추출기 N단 Lv.M", `BaseOutput(tier,level)`, `IsMaxLevel` (level>=3), `NextUpgradeCost` (60%/100% of the kind's install cost), `UpgradeSpent` accumulator (needed for the 50% demolition refund), in-place `SetLevel`/upgrade, `WireCapacity` override=3, `FootprintLevel`); EnergyConfig (outputs 3x3, ratios 0.6/1.0, refund 0.5; keep a flat clamped float[] so ObserveSettings/PowerCachePlayTests semantics survive); BuildConfig (3 install costs 1:4:12; ExtractorTier2/3 cases in `BuildingService.CostOf`); FootprintConfig.RadiusOf (map tier -> model slot 1/3/5 of the existing `extractorByLevel` = {5.0, 8.8, 15.0} so the 5-entry array/YAML stays); PrefabCatalog.GetBuildingPrefab cases (+ tier helper onto slots 0/2/4 of `extractorLevelPrefabs`, or new array); BuildingService (`TryUpgrade` in place, no `UpgradeBlocker`; `PrefabOf`); BuildController (`BuildTool` +2, `TryKindOf`, key handling) and GameInput.NumberFromKeys (+2 keys or cycling); HudView (MenuLine/MenuCost/menu text, `BuildMenuToolCount`, target panel text/key); WireConfig `extractorCapacity`=3 (append); Editor: `ArtPrefabs.BuildExtractor` bakes tier (map model Lv1/Lv3/Lv5 -> tier 1/2/3; Lv2/Lv4 prefabs become unused), PrefabFactory, migration 23.
  Tests broken: kind-count tests (5.4), SpawnExtractor semantics (5.3), energy/footprint/art tests (5.3), HudStatusPlayTests.cs:865, menu/wheel tests (5.4).
  Min-churn tricks: keep `PrefabCatalog.GetExtractorPrefab(int)` + 5 prefabs + `extractorByLevel` (zero asset regeneration; ~35 prefab-spawning test lines keep compiling, VisualSmoke screenshots still show Lv1/Lv3/Lv5 models); change `TestWorld.SpawnExtractor(direction, int tier = 1, int level = 1)` (old `, 5)` -> tier 2 = 90 exactly; old `, 1)` -> tier 1 = 30 instead of 10).
(ii) One kind + tier property. MUST change in addition: every `BuildingKind`-keyed API needs a tier parameter: `CostOf`, `PrefabOf`, `FootprintOf`, `Evaluate`, `EvaluateAt` (3 overloads), `Place`, `HasClearance` callers, `BuildController.TryKindOf` (cannot express tier -> new `TryTierOf`), `BuildPreview`, HUD `MenuCost/MenuLine/targetKey` (Kind alone no longer identifies the price), refund/repair by instance (`CostOf(Building)`). Optional default `tier=1` keeps old test calls compiling and avoids the enum-count edits for tiers (but HQ still adds one). Risk: price identity split across Kind and Tier in ~25 signatures; a missed site silently charges the 1단 price.
Recommendation: (i). Side-by-side effect on the enumerating tests (HQ counted as one new kind in both columns; extractor tiers add 2 kinds only in (i); two extra extractor BuildTools in both):
```
test / API                                   (i) 3 kinds                               (ii) 1 kind + tier
BuildToolEnumTests.cs:23-25                  BuildTool 16->18, BuildingKind 14->17     BuildTool 16->18, BuildingKind 14->15
RelayRulesAndTextTests.cs:21-60 pair counts  N=17: 289 / 2 / 2 / 60 / 225              N=15: 225 / 2 / 2 / 52 / 169
TransmissionBuildPlayTests.cs:176-178        17 distinct prefabs                       15 distinct prefabs (tier prefabs invisible)
DefenseBuildPlayTests.cs:168 + ComponentOf   loop covers tier kinds for free           tier prefabs not covered by the loop
FootprintTests.cs:18-26 table                +2 rows (kind, 1, model)                  rows become (Extractor, tier->model)
FootprintPlayTests.cs:28-35 cases            +2 kinds                                  (Extractor, tier) pairs
FootprintPlayTests.cs:107-111 (9.5 m rule)   add the tier kinds to the TooClose set      unchanged
                                             (tier 2: 8.8+2.6+1.0 = 12.4 m, tier 3: 15.0+2.6+1.0 = 18.6 m > 9.5 m)
AsteroidBuildRulesPlayTests.cs:68-86 (24 m   spacing must grow: tier 3 (15.0) next to the unchanged
 spacing, Evaluate+Place every kind)          launch pad (10.7) needs 26.7 m                       unchanged
HudTargetCachePlayTests.cs:82-97 loop        also exercises the tier kinds (HUD name + wire n/m) unchanged
PrefabCatalog.GetBuildingPrefab(kind, lvl)   +2 switch cases, signature unchanged      new tier parameter on ~8 signatures
BuildingService.CostOf/Place/Evaluate*       +2 CostOf cases only                      tier parameter threaded through all
```

### B4. Demolition
Existing removal paths: (1) meteor: `ImpactResolver.Resolve` -> `b.Break()` (ImpactResolver.cs:31) for all buildings within `damageRadius` on that body; (2) extractor upgrade swap `Dismantle()` (BuildingService.cs:247); (3) auto-pole rollback `Dismantle()` (WireService.cs:147); (4) wire-only: right-click with wire tool (`HandleWireCancel` BuildController.cs:376-389 -> `WireService.TryRemove` -> `Power.Disconnect`); (5) external `Destroy` (tests/scene teardown). No other. Refund: wires only (3.2). "Pole body: no refund" = absence of any body refund + comment PowerNetwork.cs:344-345 + docs + WireToolPlayTests.cs:522. Cleanup order: 3.3. Events: `Power.Changed` (WireView.Rebuild), `PylonLinksChanged`, `TransmissionLinksChanged`; `Building.Destroyed` has no subscribers; GameManager.Stats.BuildingsDestroyed counts only `Break`.
Test files calling `Dismantle()` / `Break()` directly (24, PlayMode): AsteroidMeteorPlayTests, DefenseBuildPlayTests (:222), DetectionDisplayPlayTests, DetectionTargetingPlayTests, EnergyPlayTests (:297), HudAllocationPlayTests (:518), HudStatusPlayTests (:289,832,901), HudTargetCachePlayTests (:94,113,239), MachineMotionPlayTests (:212), PowerCachePlayTests (:94), PylonDisplayPlayTests, PylonPowerPlayTests, RadarDetectionPlayTests, ShieldGeneratorPlayTests (:579), ShipyardPlayTests (:316), TransmissionDisplayPlayTests, TransmissionGridPlayTests, TransmissionOrbitPlayTests, TransmissionPairingPlayTests (:404-405), TurretTargetingPlayTests (:462), VisualSmokePlayTests (many), WireServicePlayTests (:317,322,333), WireToolPlayTests (:518-519), WireViewPlayTests (:89). Runtime callers are only ImpactResolver.cs:31 (Break), BuildingService.cs:247 and WireService.cs:147 (Dismantle).
"Looking at": `PlayerInteractor.AimedBuilding` = nearest physics hit within `interactRange` (14 m) whose collider has a `Building` parent; wire tool uses its own `FindBuilding(ray, wire.aimRange=30)` (BuildController.cs:283-287). Colliders: one Box/Capsule on every prefab root (LaunchPad: deck box only 1.1 m high, NukeSilo: box over hatch sweep).
To add for X-hold (1 s, real time):
 - `IInputSource.DemolishHeld` (X `isPressed`) in GameInput.cs (interface, static, DeviceInputSource) and `FakeInput`.
 - Pure state object (Core, EditMode-testable), e.g. `DemolishHold { int targetId; float elapsed; bool Tick(float dt, bool held, int targetId, float required) }` -> `Progress01`; resets on release (<1 s = cancel), on target change/none, on target `IsDestroyed`, when riding/`!PlayerControlActive`/menu modal.
 - Driver in `PlayerInteractor.Update` (owns `AimedBuilding`; no player-prefab change needed - BuildPlayer adds PlayerInteractor already, ArtPrefabs.cs:483) or a new component added in `ArtPrefabs.BuildPlayer` (needs build). Gate: `gm.PlayerControlActive && !player.IsRiding` (X assist only exists while piloting, so no overlap).
 - Rule in `BuildingService`: `CanDemolish(Building b, out string reason)` (HQ -> no; `NukeSilo.State` is `Warning` or `Launching` -> no [NukeSilo.cs:5,32]) and `TryDemolish(Building b, out refund...)`: refund = `CostOf(kind)` (+ for extractors 50% of `UpgradeSpent`), 100% regardless of damage; call `b.Dismantle()` (wires + their refund come from the existing sink); then `Wallet.Add(body refund)`; toast overrides the sink toast; no `Stats.BuildingsDestroyed`.
 - HUD: progress indicator (E lane), allocation-free (int percent key).
 - Docs: record rule change "기둥 본체 환불 없음 -> 철거 시 100%" in Phase5Log; Break/Dismantle remain 0%.
 - Open design choices: refund from `CostOf` at demolition time vs stored paid price (wires store paid price; buildings do not).

### B5. Input
- Today: pressed-this-frame bools via `wasPressedThisFrame` and held bools via `isPressed`; no timers, no hold abstraction (GameInput.cs:94-143). `PistolWeapon` implements its own cooldown with `Time.deltaTime`.
- X: `AssistTogglePressed` (GameInput.cs:33 interface, :89 static, :141 `xKey.wasPressedThisFrame`) -> `ShipInput.ToggleAssist` (SpaceshipSystem.cs:298; field Core/SpaceshipMath.cs:24) -> `Spaceship.cs:298 if (input.ToggleAssist) AssistOn = !AssistOn`. `ReadInput` runs only inside `SpaceshipSystem.Update` while `piloting` (SpaceshipSystem.cs:255-267; and only if `live`). No other X use; no key currently reads X while walking. Because demolition must gate on `!player.IsRiding`, the two uses can never fire together; a demolition X-hold started on foot is cancelled by boarding (BuildController/PlayerInteractor already early-out on `IsRiding`).
- R: `RestartPressed` GameManager.cs:339 (GameOver only), HUD text HudView.cs:1263.
- Keys in use: W A S D Space Ctrl Shift Q E V B U T H X R N F10 Esc 1-9 0 - = [ ] LMB RMB wheel (GameInput.cs). `[ ]` and `=` are menu tool keys (13/14/12) - collide with the spec's time-scale keys.
- FakeInput: every property settable; no time model (tests call `Tick(dt)` directly or yield frames; `world.LimitFrameRate(60)` TestWorld.cs:305 for deterministic frames). Add `DemolishHeld` (+ `RepairPressed`) there.

### B6. PowerNetwork + PowerGraph (+ numbers)
- Producers/consumers API: `Building.Production`/`Consumption` virtuals; sole producer override `Extractor.Production`; `PowerGraph.SetNode(id, production, consumption)`, `Connect(a,b)`, `Solve()` -> `PowerGrid{Production, Consumption, Satisfaction=min(1,P/C) (1 if C<=0), InShortage, NodeIds}`; uniform satisfaction for all consumers in a grid (no priority). `PowerNetwork.Refresh` recomputes only when dirty. Consumers read `PowerSatisfaction` (= grid satisfaction, 0 without grid).
- Consumption verified: turret 12 (`TurretConfig.energyConsumption` GameConfig.cs:217; Turret.cs:68-75), radar 10 (:338; Radar.cs:65-72), missile launcher 14 (:268; MissileLauncher.cs:29-35), laser 18 only while engaging (:285; Laser.cs:37-45), shield generator 15 (:300; ShieldGenerator.cs:56-62), nuke silo 30 (:235; NukeSilo.cs:25). Pylon/poles/relays/launch pad: 0.
- Production scaling: planet extractor x `LifeRatio` (`Planet.LifeRatio` Planet.cs:36), refresh via `GameManager.OnPlanetLifeChanged` (:317); asteroid x0.5.
- HQ plug-in: new `Building` subclass (`Kind=HQ`, `Production => cfg.hq.production` (20), `Consumption` 0, `WireCapacity => wire.hqCapacity` (3)); prefab root collider; add `seenHqProduction` to `ObserveSettings`; `Building.OnEnable` already registers it in `Building.All` and marks links dirty. Open: scale with planet life? (spec silent).
- Wire capacity: see TL;DR 12; HUD shows "전선 연결 n/m" from `WireCapacity` automatically (HudView.cs:723-730, key :594).
- Step-2 power table (planet, life 100%; cell = number of fully powered consumers, ratio in parentheses; laser counted while engaging):
```
output            turret12   radar10   missile14  laser18   shield15   nuke30
1단 Lv1  30       2(2.50)    3(3.00)   2(2.14)    1(1.67)   2(2.00)    1(1.00)
1단 Lv2  45       3(3.75)    4(4.50)   3(3.21)    2(2.50)   3(3.00)    1(1.50)
1단 Lv3  60       5(5.00)    6(6.00)   4(4.29)    3(3.33)   4(4.00)    2(2.00)
2단 Lv1  90       7(7.50)    9(9.00)   6(6.43)    5(5.00)   6(6.00)    3(3.00)
2단 Lv2  120     10(10.00)  12(12.00)  8(8.57)    6(6.67)   8(8.00)    4(4.00)
2단 Lv3  150     12(12.50)  15(15.00) 10(10.71)   8(8.33)  10(10.00)   5(5.00)
3단 Lv1  220     18(18.33)  22(22.00) 15(15.71)  12(12.22) 14(14.67)   7(7.33)
3단 Lv2  290     24(24.17)  29(29.00) 20(20.71)  16(16.11) 19(19.33)   9(9.67)
3단 Lv3  360     30(30.00)  36(36.00) 25(25.71)  20(20.00) 24(24.00)  12(12.00)
asteroid x0.5: 15 / 22.5 / 30 | 45 / 60 / 75 | 110 / 145 / 180
HQ alone (20): turret 1.67, radar 2.0, missile 1.43, laser 1.11, shield 1.33, nuke 0.67
old table for contrast: 10 / 22 / 38 / 60 / 90 vs turret 12 = 0.83 / 1.83 / 3.17 / 5.0 / 7.5
```
  Notes for the validation test: all nine outputs and all six consumptions are integers, so cells that are exact multiples (e.g. 60/30 = 2, 120/15 = 8, 150/15 = 10, 360/18 = 20, 90/30 = 3) are exactly representable and `Satisfaction` is exactly 1.0 when N consumers = floor; for the other cells compare with a tolerance (`Within(1e-4f)`), as EnergyPlayTests does. A grid with N consumers of one kind has satisfaction `min(1, output / (N * cons))` (laser: only engaged lasers count, Laser.cs:37-45). Planet life scales every extractor output linearly; asteroid extractors are x0.5 and life-independent.

### B7. GameConfig + migrations
- Structure: `GameConfig : ScriptableObject` (GameConfig.cs:26-65): `int schemaVersion` then ~29 `[Serializable]` group fields in the order listed in 1.3; groups are plain classes with public fields + `[Tooltip]`; arrays: `meteors` (MeteorConfig[3]), `energy.outputByLevel` (float[5]), `asteroid.orbits/asteroids`, `build.footprint.extractorByLevel` (float[5]). `GameConfig.CreateDefault()` = `CreateInstance` (used when the scene has no config, GameManager.cs:172-176).
- Mechanism (GameConfigMigrations.cs:17-193): `Steps` array of `Step(version, description, Action<GameConfig>)`, consecutive from 1 (checked at :172), applied in order if `Version > schemaVersion`, then `schemaVersion = Version`. `MigrateAsset` marks dirty only if something applied (so a new serialized field/group needs at least one new step to be physically written). Header comment (:8-16) states the contract: step values must equal code defaults; new fields need no step for VALUE but a step to force serialization; changed defaults need a step.
- Preservation patterns already used: exact compare `if (c.turret.range == 60f) c.turret.range = 300f;` (Step 17 :131-134), `Mathf.Approximately(c.build.footprint.turret, 2.5f)` (Step 14 :104), array element compare (Step 16 :122), int compare (Step 18 :142 `startingResources == 150 -> 400`), `if (x == null) x = new XConfig();` (Steps 19-22; the `== null` branch is effectively never taken for a Unity-deserialized serializable-class field [I] - the step's real effect is the schemaVersion bump + `SetDirty` + resave, which writes the new group into the YAML).
- Worked example, newest = Step 22 (:158-161): `new Step(22, "4차 5단계: 섬광/진동 기본100% 설정 직렬화. GameConfig와 저장된 개인 설정 모두 보존", c => { if (c.accessibility == null) c.accessibility = new AccessibilityConfig(); })` + code group `AccessibilityConfig` (EffectPreferences.cs:5-10) + field `public AccessibilityConfig accessibility = new AccessibilityConfig();` (GameConfig.cs:44) -> asset YAML `schemaVersion: 22` and `accessibility: defaultFlashStrength: 1 / defaultShakeStrength: 1` (GameConfig.asset:15,195-197).
- How to add 23+ with "replace only if still equal to the old default" (illustrative, NOT applied; `SameFloats`, `c.hq`, `HqConfig` are hypothetical names the lead would create):
```csharp
new Step(23, "5차 3단계: 웨이브 간격 40 -> 300초 (옛 기본값일 때만), 새 그룹 직렬화", c =>
{
    if (Mathf.Approximately(c.wave.waveInterval, 40f)) c.wave.waveInterval = new WaveConfig().waveInterval;   // user value (!= 40) is kept
    // array: compare whole old default, element-wise
    if (SameFloats(c.energy.outputByLevel, new[] { 10f, 22f, 38f, 60f, 90f })) { /* replace with new table */ }
    // new group / new fields: nothing to compare, just ensure it is non-null so the asset is re-saved
    if (c.hq == null) c.hq = new HqConfig();
}),
```
  Rules: (1) append, `Version = previous + 1`; (2) never edit an old step; (3) the new code default must equal what the step writes, because `NewAssetAndCodeDefaults_Agree...` (:506) requires apply-all == untouched defaults; (4) one step per spec step (23 = Step 1/2..., etc.) keeps `Latest - n` counts in the version-N tests valid automatically (they compute from `Latest`); (5) after the commit's `-Mode build`, update `TheAssetFile_ActuallyContainsTheNewValues` (:645-766) with a YAML regex for the new keys (key order = field declaration order) and the hard-coded defaults list (:506-629); (6) add a Phase4BalanceTests-style `[TestCase(false)] [TestCase(true)]` test (schemaVersion = N-1; old default vs custom; Apply; assert; second Apply returns 0 and JSON unchanged).
  Type-change warning: see TL;DR 10. Legacy-int approach (B in B2) lets a step read the old int: `if (c.build.turretCost == 80) c.build.turretPair = New; else c.build.turretPair = Scale(New, c.build.turretCost / 80f)` (keeps the user's total).
- How the asset is created/updated: only `PrototypeBuilder.BuildAll` (menu "ProjectMeteor/Build Prototype" or batch `BatchTools.BuildPrototype` via `Tools\unity-run.ps1 -Mode build`): load-or-create, migrate, save, later `BuildScene`. Steps run in the editor only (class is in `Meteor.Editor` assembly).
- Tests asserting defaults / YAML: 5.7. Appending-order rule: 4.9.

### B8. Checklist for a new BuildingKind (derived from 4차 NukeSilo: commits 8dacfc0 and 0e4f8dc)
Files changed in 8dacfc0 [4차-2단계] (68 files; 6625 +):
- Assets/Art/Models/NukeSilo.fbx(+meta), NukeMissile.fbx(+meta) - art models copied from MeteorArt (read-only source); Docs/ArtModelSources.txt - SHA-256 of the copies.
- Assets/Art/Combined/NukeSilo__*.asset, NukeMissile__*.asset (+meta, 24 files) - generated combined meshes from `ModelCombiner.Bake`.
- Assets/Prefabs/NukeSilo.prefab, NukeMissile.prefab - generated by `PrefabFactory.Populate`.
- Assets/Settings/GameConfig.asset (+`nuke:` group, `nukeSilo: 7.1`, schemaVersion 19) and PrefabCatalog.asset (+2 prefab refs) - build output.
- Editor/ArtModels.cs - add model names to `All` (31 -> 33) and `PowerSocketModels` (13 -> 14).
- Editor/NukeArtPrefabs.cs (new) - prefab builder (visual parent + model, hatch nodes, socket refs, box collider over the hatch sweep, `ModelCombiner.Bake`).
- Editor/PrefabFactory.cs - `catalog.nukeSiloPrefab = Save(...)`, `nukeMissilePrefab`.
- Editor/GameConfigMigrations.cs - Step 19 (serialize new group, preserve user values).
- Runtime/Buildings/Building.cs - append `NukeSilo` to `BuildingKind`.
- Runtime/Buildings/NukeSilo.cs (new) - the `Building` subclass.
- Runtime/Buildings/BuildingService.cs - `CostOf` case.
- Runtime/Buildings/PowerNetwork.cs - `seenNukeUse` in `ObserveSettings`.
- Runtime/Config/GameConfig.cs - `NukeConfig` group (cost, consumption, ...), `footprint.nukeSilo` + `RadiusOf` case.
- Runtime/Config/PrefabCatalog.cs - 2 slots + `GetBuildingPrefab` case.
- Tests: ArtModelImportTests (counts 31->33, dimensions, nodes, 14 power sockets), ArtPrefabTests (`Replaced()` list, collider special case, counts), BuildToolEnumTests, FootprintTests (table), GameConfigMigrationTests (`build:` YAML regex +nukeSilo), NukeConfigTests (new), RelayRulesAndTextTests (pair counts 196/48/144, kind count), DefenseBuildPlayTests (`ComponentOf`), FootprintPlayTests (9.5 m rule), TransmissionBuildPlayTests (distinct prefab count), NukeModelPlayTests/NukeModelVisualPlayTests (new).
- Docs/Phase4Log.md, Phase4Report.md.
Files changed in 0e4f8dc [4차-3단계] (37 files; 5952 +): GameConfigMigrations (Step 20), NukeArtPrefabs + PrefabFactory (missile gets materials), BuildController (`BuildTool.NukeSilo`, key `case 15`, `TryKindOf` case), DefenseRangeView (range case), GameInput (`Key.N` -> 15), PlayerInteractor (T toggles nuke auto), Missile/NukeExhaust/NukeWarhead/NukeTargeting/TargetSelector/Meteor (weapon logic), NukeSilo (state machine), GameConfig (nuke tuning fields), HudLayout (`BuildMenuToolCount` 14 -> 15), HudView (MenuLine, `MenuCost` default case, target panel branch + target-key branch, `defense` panel-size flag); tests: BuildToolEnumTests (BuildTool Length 16), HudLayoutTests (634 px, 930 needed), PylonLinkMathTests, RelayRulesAndTextTests, DefenseBuildPlayTests (wheel 16 steps + last tool), HudStatusPlayTests (menu key/name arrays, line indices), NukeInteractionPlayTests/NukeWeaponPlayTests/NukeTargetingTests/NukeConfigTests (new).
Derived checklist:
 1. `BuildingKind` append (+ doc comment); `Building` subclass: `Kind`, `DisplayName`, `Production/Consumption`, `WireCapacity` (if not default), `FootprintLevel`, `OnRemoved` (static lists), `Update` logic.
 2. `GameConfig`: cost field(s) (group at END), `footprint.<kind>` + `RadiusOf` case, `wire.<kind>Capacity` if special; keep YAML key order stable (append).
 3. `GameConfigMigrations`: new Step (serialize + replace-if-old-default).
 4. `PrefabCatalog`: slot + `GetBuildingPrefab` case; Editor builder (+ `PrefabFactory.Populate` line, `ArtModels.All`/`PowerSocketModels` if FBX); exactly one root collider; `wireAnchor`; run `-Mode build`.
 5. `BuildingService.CostOf` case (`FootprintOf/PrefabOf` flow through config/catalog).
 6. `BuildController`: `BuildTool` append, key mapping (`Update` switch), `TryKindOf`; `GameInput.NumberFromKeys` key (or cycling); wheel cycle uses `Enum.GetValues` automatically.
 7. HUD: `HudLayout.BuildMenuToolCount`, `HudView.RefreshMenu` line, `MenuCost` case, target-panel branch + `CaptureTargetKey` branch (+ `defense` size flag); zero-allocation keys.
 8. `PowerNetwork.ObserveSettings`: watch the new consumption/production config value.
 9. `DefenseRangeView` range case (only if it has a range ring); `RelayRules` needs nothing unless relay-like.
 10. Tests to touch: BuildToolEnumTests, RelayRulesAndTextTests (counts), TransmissionBuildPlayTests (distinct prefabs), FootprintTests table, FootprintPlayTests (9.5 m rule), DefenseBuildPlayTests (`ComponentOf`, wheel list), HudStatusPlayTests (menu arrays), HudLayoutTests (menu height), PylonLinkMathTests:397, GameConfigMigrationTests (`build:` regex, fresh defaults, asset equality), ArtPrefabTests/ArtModelImportTests (if FBX), loops over all kinds (4.8), plus own tests.
 11. Docs: Phase log + (art) ArtModelSources.txt. Order: compile -> build -> edit -> play.

### B9. Per-step change list and breaking tests
Step 1 demolition (S1):
- Files/methods: GameInput.cs (`IInputSource.DemolishHeld`, static, device `xKey.isPressed`), TestWorld.cs FakeInput, new Core hold-timer type, BuildingService (`CanDemolish`, `TryDemolish`, `RefundOf`), NukeSilo/HQ (reason hooks or type checks), PlayerInteractor.Update (hold driver, `DemolishProgress01`, `DemolishTarget`), HudView (progress + hint; zero-alloc), GameConfig (`build.demolishHoldSeconds`=1 etc. appended), migration 23 (serialize), Docs/Phase5Log.
- Breaks: nothing if the body refund stays out of `Dismantle()/Break()`. If it goes into them: WireToolPlayTests.cs:498-527 and every wallet assertion after a cleanup `Dismantle()`/`Break()` (24 files). Conditional: exact-text HUD target-panel tests if a hint line is added (HudShipPanelPlayTests.cs:613, HudStatusPlayTests ~850-912, HudTargetCachePlayTests, HudAllocationPlayTests.cs:401-404); HudLayoutTests if a new panel is added.
Step 2 extractor x3 (S2):
- Files/methods: Building.cs (enum), Extractor.cs, GameConfig.cs (EnergyConfig, BuildConfig, FootprintConfig.RadiusOf, WireConfig), BuildingService (`CostOf`, `TryUpgrade`, `UpgradeBlocker`, `FootprintOf`), PrefabCatalog, BuildController + GameInput (tools/keys), HudView/HudLayout (menu, panel, `ExtractorUpgradeLine`, `ExtractorOutputText`), PowerNetwork.ObserveSettings (if table shape changes), Editor ArtPrefabs/PrefabFactory/MaterialFactory(dead code)/GameConfigMigrations, TestWorld (`SpawnExtractor`), PerfWorld.cs:87, GameSceneDecor.cs:83.
- Breaks (reasons): 5.3 and 5.4 lists. Highlights: EnergyPlayTests (levels 1..5, output table, upgrade chain, 5 distinct prefabs, `maxLevel`), FootprintPlayTests.cs:160-250 + FootprintTests.cs:152-157 (space check removed), PowerCachePlayTests/PylonPowerPlayTests/AsteroidFacilitiesPlayTests numeric outputs (10/22/38/90), HudTargetCachePlayTests.cs:103-127,179-215, NukeWeaponPlayTests.cs:131-159 (`outputByLevel[4]`), SphereMathAndRulesTests.cs:139-142, RelayRulesAndTextTests.cs:220-259, EnergyMathTests.cs:47-88, HudStatusPlayTests.cs:865, shortage-style tests built on 1 weak extractor (10 < 12): CombatPlayTests.cs:160-171 (self-adjusting), LaserPlayTests.cs:148, MissileLauncherPlayTests.cs:314/327, ShieldGeneratorPlayTests.cs:258, DetectionTargetingPlayTests.cs:234/309, RadarDetectionPlayTests.cs:285, MachineMotionPlayTests.cs:167/192; DefenseScenarioPlayTests.cs:109-110 (production 40 = 4 x 10).
Step 3 wood/ore (S3):
- Files/methods: new `ResourceCost` (Core), Wallet, GameManager (ctor, sink), BuildingService (`CostOf`, `Place`, `TryUpgrade`, `EvaluateAt`), WireService (`Check`, `TryConnect`, `CheckNewPole`, `Describe`, `PoleCost`), PowerNetwork (`Link.Cost`, `Connect`, `Disconnect`, `RemoveBuilding`, ctor sink), SpaceshipSystem, NukeSilo, Debris (ore), PlayerInteractor (toast), BuildController (toasts, `WirePreviewCost`), HudView (wallet label, menu cost keys/bitmask, ship prompt, upgrade line, wire preview, debris prompt, nuke line), HudText.WirePreviewLine, GameConfig (all cost fields, `economy`, `wave.waveInterval`), migrations, GameInput none.
- Breaks: 5.1 (wallet), 5.2 (cost fields), 5.6 (HUD strings), 5.7 (migrations/YAML), 5.8 (DefenseScenarioPlayTests), Phase4BalanceTests (startingResources), NukeConfigTests (custom 247/777 if types change), MeteorPlayTests.cs:333-352 + AsteroidWalkPlayTests.cs:520-531 (pickup adds ore; `Stats.ResourcesCollected` unchanged int), ShipyardPlayTests.cs:96, SpaceshipPlayTests (wallet), `HudAllocationPlayTests` (new label allocations).
Step 5 repair (S5):
- Files/methods: GameInput (`RepairPressed` R; or reuse `RestartPressed`), FakeInput, BuildingService (`RepairCostOf(Building)`, `TryRepair`), Building health API (C1 lane), driver in PlayerInteractor/BuildController gated by `PlayerControlActive` (GameOver cannot trigger it; GameManager's R only runs in GameOver), HudView (aimed-building HP/repair hint), GameConfig (`build.repairCostRatio`=0.5).
- Breaks: none directly (no test uses R/Restart). Cost = missing-health ratio x `CostOf(kind)` x 0.5 per component -> define rounding (suggest ceil per component so any damage costs >= 1); install cost only (not upgrades).

---

## 7. Recommended design, risks, files to modify

### 7.1 Design decisions to take first
1. Introduce `ResourceCost` (Core, pure) BEFORE Step 1 ships refunds (or accept rework): `readonly struct (int Wood, int Ore)`, `+ - *int`, `IsZero`, `Total`, `Scale(float, rounding)`, `CanCover`, allocation-free HUD text helper. Serialized form: public `int wood, ore`.
2. Wallet: `Wood`, `Ore`, `Amount => Wood + Ore` (kept read-only; absorbs ~120 asserts of the form `before - cost == Amount` once costs expose `.Total`), `Add(ResourceCost)`, `AddWood/AddOre`, `CanAfford(ResourceCost)`, `TrySpend(ResourceCost)`, `Changed(Wood, Ore)`. Do NOT keep `int` overloads silently (drain/boundary tests need real pair logic: 5.1) - add test helpers (`world.Fund(wood, ore)`, `Drain`, `LeaveShort(cost)`) and replace the 111 funding/drain call sites mechanically.
3. Config cost representation: pick B (legacy ints stay, pair fields added) if old migration/test continuity matters most; pick C (ints = totals + wood share) if you want zero changes in ratio/relation tests; pick A only if you accept ~370 test edits plus loss of old user-edited values. The 5차 spec says "모든 비용 재분배 + 표로 보고" -> a table of (wood, ore) per item is needed either way.
4. Extractor: design (i) with 3 BuildingKinds; prefabs: reuse existing `Extractor_L1/L3/L5` as tier 1/2/3 (no asset regeneration, art tests untouched); upgrade level in place (runtime `level`, `UpgradeSpent`), no space check; level glow via MaterialPropertyBlock re-applied after `SetHighlight(null)` (or material variants); tier output table flat `float[9]` clamped (keeps PowerCachePlayTests semantics).
5. Demolition: new `BuildingService.TryDemolish`; body refund = `CostOf(kind)` at demolition time (+50% `UpgradeSpent` for extractors); wires by existing sink; keep `Break/Dismantle` refund-free; hold timer in real time; driver in `PlayerInteractor`.
6. HQ (C1 lane but touches B): make it a normal `BuildingKind` with prefab/cost/footprint/one collider so the 7 all-kinds test loops keep working, but without a `BuildTool`; non-demolishable flag.
7. Waves: change default + migration; set explicit interval in DefenseScenarioPlayTests.

### 7.1b Optional starting point for the Step-3 redistribution table (PROPOSAL, totals preserved; the lead decides)
Rule of thumb from the spec: structures wood-heavy, machines/weapons ore-heavy, extractors keep 1:4:12 in BOTH components, upgrade = 60% / 100% of the kind's install cost, demolition = 100% install + 50% of upgrades paid.
```
item                 today  wood/ore      item                 today  wood/ore
추출기 1단            60     20 / 40      송전탑                70     50 / 20
추출기 2단 (x4)       240    80 / 160     우주선 건조소          100    60 / 40
추출기 3단 (x12)      720    240 / 480    송신기, 수신기 (각)    200    40 / 160
기관총 포탑           80     20 / 60      전선 기둥 Mk1/2/3     20/40/70  15/5, 30/10, 50/20
미사일 발사대         120    20 / 100     핵 사일로 (건설)       600    100 / 500
레이저               100    10 / 90      핵탄두 (발사당)        200    0 / 200
보호막 발생기         150    30 / 120     우주선 건조            250    100 / 150
레이더               90     30 / 60      전선 25m 마다          1      1 wood (unit price)
```
Start wallet hint for Step 5 ("포탑 2 + 1단 추출기 2 + 전선"): 2 x turret (40 / 120) + 2 x 추출기 1단 (40 / 80) + ~4 wires (4 wood) = wood 84 / ore 200 -> e.g. wood 100 / ore 200 with margin (verify through the real build API as the spec requires). Power check: HQ 20 + 2 x 30 = 80 >= 2 turrets 24.

### 7.2 Risks
- Unity type-change deserialization (INFERRED) - verify in the first `-Mode build` log.
- Menu growth (+2 extractor tools) pushes `BuildMenuHeight` to 698 (needs 994 canvas height); HudLayoutTests resolution checks must be re-run; alternative = cycle tiers on key 1.
- `[`/`]` time-scale keys vs tool keys (13/14): needs a rule (e.g., time keys ignored while build menu open, or tools moved).
- HudAllocationPlayTests zero-GC constraints on every new HUD element.
- Menu bitmask `1<<i` (31 tools).
- `DefenseScenarioPlayTests` wave cap (650 s).
- PlayMode reads the saved asset: forgetting `-Mode build` yields stale economy numbers in tests.
- Baked prefab `level` (1..5) vs new runtime level: keep names distinct to avoid reading wrong semantics in tests that use `extractor.Level`.

### 7.3 Files to modify (checklist for the lead)
Runtime: Game/Wallet.cs, Game/GameManager.cs, Game/GameInput.cs, Buildings/Building.cs, BuildingService.cs, BuildController.cs, Extractor.cs, ExtractorMotion.cs (only if prefab set changes), PowerNetwork.cs, WireService.cs, NukeSilo.cs, Pylon.cs/WirePole.cs (no change), new HQ class, Core/EnergyMath.cs, Core/WireMath.cs (only if units change), new Core/ResourceCost.cs + hold-timer, Config/GameConfig.cs, Config/PrefabCatalog.cs, Meteors/Debris.cs, Player/PlayerInteractor.cs, Spaceship/SpaceshipSystem.cs, UI/HudView.cs, UI/HudText.cs, UI/HudLayout.cs.
Editor: GameConfigMigrations.cs (Steps 23+), ArtPrefabs.cs, PrefabFactory.cs, (MaterialFactory.cs dead code), PrototypeBuilder.cs (none).
Tests (new + updated): section 5; new EditMode tests for `ResourceCost`, hold timer, migration 23+; PlayMode for demolition/upgrade/repair; TestWorld/FakeInput helpers.
Docs: Docs/Phase5Log.md (reason for every changed test), Docs/Phase5Report.md.
