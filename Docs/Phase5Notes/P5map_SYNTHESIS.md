# P5 SYNTHESIS - integrator report for the 5차 task (spec + 8 maps), FINAL

This file replaces the earlier partial draft (sections 0-2 only). Inputs: `phase5_spec.md` and all eight maps (A time, B economy, C1 health/HQ/start state, C2 defense targeting, D planet/resource field/navigation, E player/input/HUD, F tests/editor pipeline, G ship/FX/asteroid/debris). Every contradiction found was re-checked against the code (section 5 lists the evidence).

Tags: **[V]** verified by me in code/tests/settings in this session (file:line of the CURRENT tree unless "HEAD" is written). **[M]** taken from the maps, not re-read. **[D]** my decision (register in section 0). **[E]** estimate. **[I]** inference that needs an experiment (section 7).

## LIVE STATE (differs from every map; first seen ~17:10, re-checked 17:30 on 2026-10-29)

Maps were drawn at HEAD `7c5c01f` on a clean tree (EditMode 400/400, PlayMode 682/682, `GameConfig.asset` schemaVersion 22). **The tree is no longer clean: Step 1 implementation is in flight (uncommitted).** [V `git status`, reads of the files]

- Modified (19 at 17:30): `Tests/EditMode/EffectPreferencesTests.cs` (the hard-coded `Apply == 1` already became `LatestVersion - 21`), `Editor/GameConfigMigrations.cs` (Step 23 added), `Runtime/Config/GameConfig.cs` (+`DevToolsConfig devTools`, +`DemolishConfig demolish` after `wire`), `Runtime/Game/GameInput.cs` (+`TimeScaleStepPressed`, `DemolishHeld`, `RepairPressed`, +pure `TimeScaleStepFromKeys`), `Runtime/Game/GameManager.cs` (`Sim` property; `Update` calls `Sim.BeginFrame()` and skips `AdvancePlayTime` while `SimulationLoop.IsDriving`), `Tests/PlayMode/TestWorld.cs` (`FakeInput` +3 properties), and the one-line gate `if (SimulationLoop.IsDriving) return;` in Turret, Laser, MissileLauncher, Missile, NukeSilo, ShieldGenerator, TransmissionSystem, Debris, DetectionSystem, Meteor, WaveManager, Asteroid, Planet.
- Untracked: `Tests/EditMode/Phase5ConfigTests.cs` (Migration23 add / keep-custom / asset tests), `Runtime/Game/DevTools.cs` (`CompiledIn` via `#if UNITY_EDITOR || DEVELOPMENT_BUILD`, `IsAvailable(config)`), `Runtime/Game/SimulationLoop.cs` (skeleton only: `SimPhase {World=0, Defense=10, Projectile=20}`, `ISimStep.SimStep(float h)`, static `IsDriving`, empty `BeginFrame()`), `Docs/Phase5Log.md` (common decisions: keys, clocks, one migration per step, tool keys `;` `'`).
- No `Unity.exe` is running now [V `Get-CimInstance`].

Consequences: (1) map line numbers for the modified files are HEAD numbers (GameInput +25, GameConfig +27, GameManager about +8..+12, Laser/MissileLauncher +1); (2) do not re-run the spec's "clean tree / no editor" pre-check literally - it passed at the start; (3) **Step 23 already exists; the one hard-coded trap (`EffectPreferencesTests.cs:40`, `Assert.AreEqual(1, Apply(c))` from v21 [V HEAD EffectPreferencesTests.cs:34-45]) has already been fixed in the tree, and `GameConfig.asset` (still `schemaVersion: 22`, GameConfig.asset:15) must be re-saved by `-Mode build` before edit/play because `TheAssetFile_ActuallyContainsTheNewValues` asserts `LatestVersion == asset.schemaVersion` [V GameConfigMigrationTests.cs:649]**; (4) D1, D2, D12, D13 below are already live code or written in Phase5Log - treat them as fixed.

Operational rule that shapes section 6: `Tools\unity-run.ps1` refuses a second Unity on this project [V unity-run.ps1:38-40 logic], so **only one role (the LEAD) launches Unity; implementation agents only edit files**. Always run `-Mode compile` right after creating files so the `.meta` files exist before `git add` [M F].

---

## 0. DECISION REGISTER (everything resolved, in one place)

| ID | Decision | Basis | Steps |
|---|---|---|---|
| D1 | **Dev time scale = own multiplier + one central `SimulationLoop`** (order -150, "Option H": at x1 the legacy per-component `Update`s run untouched; the driver takes over only when M>1 or a test forces it). Never `Time.timeScale`. Step 1 also exposes a registry so Steps 4-7 add systems instead of editing the driver: `ISimStep.SimStep(h)` + `SimPhase`, **with `Register/Unregister(ISimStep, SimPhase)` on the instance `gm.Sim` (OnEnable/OnDisable), not a static** (a stale static silences later tests). **LIVE.** | A; [V] only `SettingsMenu.cs:44,45,55` writes `Time.timeScale`; `Turret.cs:113-118` fires <= 1 shot per `Tick`; `PlayerController.cs:278` clamps dt 0.05 | 1, 4-8 |
| D2 | **Keys: additive only, zero remaps.** 3 new `IInputSource` members, pure `TimeScaleStepFromKeys`, build-tool keys `;`->16 `'`->17 appended to `NumberFromKeys`, everything else is context gating (section 1). **LIVE (members, FakeInput); `;` `'` arrive in Step 2.** | A/E; [V] GameInput.cs, BuildController.cs:83-86 | 1,2,4,5,7 |
| D3 | **Extractor = 2 new BuildingKinds** appended (`ExtractorTier2`=14, `ExtractorTier3`=15; `Extractor` stays tier 1 = value 0). One class `Extractor` with baked `tier` (1..3) and a MUTABLE runtime `level` (1..3). Prefabs `Extractor_L1/L3/L5` are reused as tier 1/2/3 (L2/L4 stay in the catalog, unused, baked as tier 1/2, so ArtPrefabTests counts and the `GetExtractorPrefab(n)` row of GameSceneDecor/VisualSmoke keep working); **the baked `level` field must be re-baked as `tier`** (`Extractor.cs:12` `[SerializeField] int level`) so `-Mode build` is required and prefab YAMLs change. **In-place upgrade** (no prefab swap, wires/HP untouched; `UpgradeBlocker` kept, always null). **New** config fields appended (legacy `energy.outputByLevel/maxLevel/upgrade*`, `footprint.extractorByLevel` stay untouched because old migration steps and ~46 test lines reference them): `energy.outputByTier[9]` (tier-major), tier max level 3, `build.extractorTier2Cost/Tier3Cost` (1:4:12), `wire.extractorCapacity`=3 after `aimRange`. `UpgradeSpent` accumulator for the 50% demolition refund; `Building.ReapplyBaseVisuals()` hook because `SetHighlight(null)` wipes every property block [V Building.cs:196-199]. Two new `BuildTool`s (16, 17). | B(i)+F; [V] `CostOf :60 / RadiusOf / GetBuildingPrefab :107` take (kind, level) so option (ii) "one kind + tier" would thread a tier through ~25 signatures | 2 |
| D4 | **Cost representation = "option C"**: every legacy `int *Cost` stays the TOTAL cost points; new per-item **wood part** ints are appended at the end of their groups (`ore = total - wood`); `readonly struct ResourceCost(int wood, int ore)`; `Wallet.Wood/Ore`, `Amount => Wood + Ore` (keeps ~120 asserts of the form `before - cost == Amount`), `Add/CanAfford/TrySpend(ResourceCost)`, no silent `int` overloads. Wires: 1 wood per 25 m unit (`Link.Cost` stays int = wood units). Warheads ore-only. Debris = ore. Start wallet: `economy.startingResources` stays the total 400, new `economy.startingWood` (suggest 150) so `ore = 250`. Extractor wood parts keep 1:4:12 and the 60%/100% upgrade split exact in BOTH components (seed table: B 7.1b: 1단 20/40, 2단 80/160, 3단 240/480). | B 7.1/7.1b; [V] `Wallet.cs` single int; 345 test lines in 38 files; legacy-int tests (`DefenseBuildPlayTests.cs:162-163` literal array, SpaceshipConfig/DetectionMath/PylonLinkMath ratios) survive unchanged only under C | 3 |
| D5 | **HQ = `BuildingKind` 16** (after the two tiers), placeable at service level (own prefab, `CostOf`=0, exactly one root BoxCollider, footprint R <= 5.7) with **no `BuildTool`**. Building HP members are named **`HitPoints/MaxHitPoints`** (not `Health`). | C1; [V] `ShieldGenerator.Health/MaxHealth/HealthRatio/SetHealth` exist (CS0108 otherwise) [M ShieldGenerator.cs:74-76,179] | 5 |
| D6 | Interfaces: **`ICombatTarget : ITargetCandidate, IDamageable`** for hostile things (meteor, enemy, nest, invasion ship); **`IHealthTarget`** for own buildings + player (what enemies attack). `Building` and the player never implement `IDamageable`; `ITargetCandidate` is frozen. | [V] PistolWeapon damages any `IDamageable` (`PistolWeapon.cs:56-57` [M]); ShipyardPlayTests.cs:284-286; `ITargetCandidate` has 3 members and a test double `TargetSelectorTests.cs:21` | 5, 7 |
| D7 | Priority: append ONE enum value `TurretTargetMode.EnemyFirst = 2`; cycle `Nearest -> EnemyFirst -> EarliestImpact -> Nearest`; "가장 가까운 것" = `Nearest`, "운석 우선" = existing `EarliestImpact`, "적 우선" = enemies nearest first else meteors by EarliestImpact. Defaults of all three defenses stay `Nearest`. Laser/MissileLauncher get a per-instance mode via a small interface (fields `defaultTargetMode` appended to their groups). Nuke has no priority. | C2; [V] `GameConfig.cs:226 defaultTargetMode = Nearest`, `Laser.cs:101`, `MissileLauncher.cs:84` hard-wire Nearest, `Turret.cs:100` uses `targetMode` | 7 |
| D8 | Hostile colliders (enemies, nests, landed ships) may be body children **after the FIRST commit of Step 6 narrows `Hitscan.CorrectForBigSphere` and `PlayerCameraRig.ClampToWorld` to the body's own collision sphere** (predicate: collider is the `SphereCollider` whose parent is the body transform). | D/G; [V] `Hitscan.cs:38-47` rewrites hit point/distance for ANY non-Building collider under a `CelestialBody`; `PlayerCameraRig.cs:113` blocks the camera on any collider under a body | 6 |
| D9 | HUD space plan (section 2.3): TopRight stays 2 lines; no Status row; Vitals bottom-left; HoldBar under the crosshair; HP as title-line suffix of the aimed panel. | A/C1/C2/E; [V] HudLayout.cs:71-91 | 1,2,3,5,7 |
| D10 | Every autonomous new system (resource field, HQ, natives/nests, invasions) is created behind a flag that **`GameManager.CreateForTests` / `TestWorld.Create` default OFF** (optional trailing params only); the real scene defaults ON; the 12 Game-scene tests get ONE test-only override (`GameSceneDecor.PrepareScene`) so they keep today's start state until a step deliberately changes it. | C1/F/G; [V] `GameManager.cs:155-169`, 12 loaders of Game.unity | 4,5,7 |
| D11 | Tree/ore clearing hook = **`Building.OnEnable`** (not `BuildingService.Place`). | D; [V] `TestWorld.SpawnBuilding` instantiates directly (TestWorld.cs:223-229), `BuildPreview` instantiates no Building | 4 |
| D12 | Clocks: **player-held timers (X demolish 1 s, gather hold, pistol cooldown) use `Time.deltaTime` (= real time under D1) behind a pure `Step(dt)` seam; world timers (respawn 5 s, regrow, nest/invasion spawn, wave) use `PlayTime` or `SimStep(h)`.** New world systems stop when `gm.State != Playing`; existing systems are not changed on GameOver. **LIVE (Phase5Log).** | A + B + C1 reconciled | 1,4,5,7 |
| D13 | Migrations: one `GameConfigMigrations.Step` per spec step: 23 (S1) ... 29 (S7), optional 30 (S8). Old steps never edited; code default == step value; restructured values get NEW field names. **23 is LIVE.** | B/F; [V] GameConfigMigrationTests fresh==migrated | all |
| D14 | `HudHoldBar` is created in Step 1 (demolition) and reused by gather in Step 4. | E | 1,4 |
| D15 | New config group classes go in their OWN files (precedent `NukeFxConfig.cs`, `DefenseRangeConfig.cs`, `EffectPreferences.cs`); only the single field line in `GameConfig.cs` and the Step in `GameConfigMigrations.cs` are written by the LEAD. (Step 1 put its two classes inline in GameConfig.cs; fine, but later steps should not.) | merge-risk reduction | 2-7 |
| D16 | Enemy drops = `Debris.Spawn(pos, amount)` + E pickup (simplest, matches "소량 광석 드롭" and existing pickup); bound the pile-up by merging a new drop into a landed debris within 2 m. Step 8's bot calls `CollectNearby()`. | C2/G; [V] `Debris.All` unbounded, `PlayerInteractor.cs:95-108` O(N) scan | 7 |
| D17 | Nuke vs ships (simplest rule, log as "정한 방식"): a descending invasion ship alone satisfies `minimumTargets`; the blast damages ships with a new `nuke.shipDamage` (default = the Large rule `min(300, hp-1)`); ground/air enemies are neither considered nor damaged; `Vaporizes(MeteorSize)` and `Detonate(...)` signatures stay. | C2/G; [M] NukeTargeting.cs:26-32 | 7 |
| D18 | Time keys while piloting: allowed; the ship keeps real time (only the world speeds up); HUD tag shows the multiplier. Revisit only if the user dislikes it (open question). | A open question 1 | 1 |

---

## 1. GLOBAL KEY TABLE

### 1.1 Every binding that exists today [V: `GameInput.cs`, grep of every `GameInput.*` consumer in Runtime; `Keyboard.current` appears only in GameInput.cs; `IInputSource` has exactly two implementers, `DeviceInputSource` and `FakeInput`]

| Input | `IInputSource` member | Action / context | Consumer (current tree) |
|---|---|---|---|
| W A S D | `Move` | walk; ship thrust | PlayerController.cs:274; SpaceshipSystem.cs:290,294 |
| mouse delta | `Look` | yaw / pitch / ship look | PlayerController.cs:276; PlayerCameraRig.cs:67; SpaceshipSystem.cs:291 |
| Space press / hold | `JumpPressed` / `AscendHeld` | jump / ship up | PlayerController.cs:275; SpaceshipSystem.cs:294 |
| Left Ctrl hold | `DescendHeld` | ship down | SpaceshipSystem.cs:294 |
| Left Shift hold | `BoostHeld` | ship boost; wire tool Shift+click = relay pairing | SpaceshipSystem.cs:297; BuildController.cs:261,277,418; HudView.cs:1226 |
| Q hold / E hold | `RollLeftHeld` / `RollRightHeld` | ship roll | SpaceshipSystem.cs:296 |
| E press | `InteractPressed` | board / shipyard build-call / pick up debris; ship disembark when landed | PlayerInteractor.cs:37; SpaceshipSystem.cs:270 |
| V | `CameraTogglePressed` | 1st/3rd person; cockpit view | PlayerCameraRig.cs:68; SpaceshipSystem.cs:264 |
| B | `BuildMenuPressed` | build menu toggle | BuildController.cs:78 |
| U | `UpgradePressed` | upgrade aimed extractor. **Read at :83, BEFORE `if (!MenuOpen) return;` at :84, so it works with the menu open or closed** | BuildController.cs:83 |
| T | `TargetModePressed` | aimed NukeSilo auto toggle first, else aimed Turret 2-state mode cycle; menu open or closed | PlayerInteractor.cs:42-45 |
| R | `RestartPressed` | restart, **only in GameOver** | GameManager.cs:345 |
| Esc | `UnlockCursorPressed` | unlock cursor (not a pause); closes settings | GameManager.cs:352; SettingsMenu.cs:37 |
| F10 | `SettingsPressed` | settings modal (`Time.timeScale` 0, `ModalOpen`) | SettingsMenu.cs:31 |
| LMB press / hold | `FirePressed` / `FireHeld` | place / wire click / cursor relock; pistol unless `BlocksFire` | BuildController.cs:200,259,275; GameManager.cs:354; PistolWeapon.cs:34 |
| RMB | `CancelPressed` | tool cancel -> close menu; wire deselect / remove | BuildController.cs:108 |
| wheel | `Scroll` | cycle `BuildTool` (menu open) | BuildController.cs:104 |
| 1-9, 0, -, =, `[`, `]`, N | `NumberPressed` 1..9, 10, 11, 12, 13, 14, 15 | build tools Extractor, Turret, Wire, Missile, Laser, Shield, Radar, Pylon, LaunchPad, Transmitter, Receiver, PoleMk1/2/3, NukeSilo. **Consumed only while the menu is open** (:84); `BuildTool` values equal the key numbers | GameInput.cs:58-71; BuildController.cs:86-103 |
| X press | `AssistTogglePressed` | ship deceleration assist, **only inside `SpaceshipSystem.ReadInput`, i.e. while piloting and live** | SpaceshipSystem.cs:263,298 |
| H press | `LevelTogglePressed` | ship auto-level, piloting only | SpaceshipSystem.cs:299 |
| (new, live, no consumer yet) | `TimeScaleStepPressed`, `DemolishHeld`, `RepairPressed` | see 1.2 | - |

Unbound today: Tab F G Y Z C M I J K L O P `,` `.` `;` `'` `/` `\` backquote, F1-F9, F11, F12, arrows, PgUp/PgDn, Home/End, numpad, middle/side mouse. Batch mode cannot simulate keyboard events [M DevNotes.md:226], so every multi-key rule must be a pure function tested in EditMode (done for `TimeScaleStepFromKeys`; `NumberFromKeys` is the template).

### 1.2 New bindings the spec needs, conflicts, and the ONE resolution

| # | Need (step) | Key | Conflict today | Resolution (nothing existing is remapped) |
|---|---|---|---|---|
| K1 | time scale down/up (S1) | `[` `]` | tools 13/14 (PoleMk2/Mk3) while the menu is open; pinned by RelayRulesAndTextTests.cs:147-177 and the HUD menu rows | **Context gate.** Member `TimeScaleStepPressed` (+1 `]`, -1 `[`, 0 none/both; **live**). Consumer = `SimulationLoop.BeginFrame()`, which runs BEFORE `Settings.HandleInput()` [V GameManager.cs:339-341] so it must test `gm.ModalOpen`, `State == Playing`, `DevTools.IsAvailable(config)` and `!BuildController.MenuOpen` itself. Menu open -> tools 13/14 as today. `NumberFromKeys` untouched. Fallback if the user dislikes the modal behaviour: PageUp/PageDown (keep `,` `.` free) |
| K2 | hold X 1 s = demolish (S1) | X | ship assist toggle (piloting only) | Exclusive by `!player.IsRiding`. Member `DemolishHeld` (X `isPressed`; **live**). The hold object is armed by a rising edge while on foot, so an X held across boarding/disembark/death/modal never starts. Cancels on release, aim change (compare `Building` identity, not pointer), target `IsDestroyed`, riding, dead, modal. Works with the menu open or closed (like U and T). Driver in `PlayerInteractor.Update` |
| K3 | upgrade (S2) | U | none | Unchanged. Because all tiers are the same class `Extractor`, `TryUpgradeAimed` keeps `AimedBuilding as Extractor`; it now upgrades in place |
| K4 | repair (S5) | R | R = Restart in GameOver | Exclusive by state: repair needs `PlayerControlActive` (= `InputLive && !ModalOpen`, which needs Playing) [V GameManager.cs:138-152]; restart reads only in GameOver. Member `RepairPressed` (**live**). A reflex R at the instant the HQ dies would restart immediately, so **ignore `RestartPressed` for 1.0 s (unscaled) after entering GameOver** (config `ui`/`game` field appended); HUD shows "[R] 다시 시작" dimmed during the grace. [V] no test uses `RestartPressed`/`Restart()` |
| K5 | defense priority (S7) | T | T = nuke auto then turret 2-state (TargetSelectorTests.cs:269-286 and TurretTargetingPlayTests.cs:391-488 pin it) | Keep nuke first; otherwise cycle the aimed Turret / Laser / MissileLauncher through 3 modes. Exactly 3 existing tests change (section 3, S7) |
| K6 | held tool 1 pistol / 2 gather (S4) | `1` `2` | digits are build tools while the menu is open | One consumer: `BuildController.Update` -> `if (!MenuOpen) { held.OnNumber(NumberPressed); return; }`. Menu open -> tools as today. `PistolWeapon.Fire(Ray)` stays slot-independent (CombatPlayTests and PlayerAvatarPlayTests call it directly) |
| K7 | gather = hold LMB (S4) | LMB | `FireHeld` = pistol; `BlocksFire = MenuOpen && Tool != None` (BuildController.cs:35) | Gather runs when held tool == Gather and `!BlocksFire`; the pistol returns early when held != Pistol |
| K8 | build tools Extractor 2단 / 3단 (S2) | `;` `'` | all 15 number slots are used | Append `Key.Semicolon` -> 16 and `Key.Quote` -> 17 after N (lowest priority, so every existing pair assert is unaffected); `BuildTool.ExtractorTier2 = 16`, `ExtractorTier3 = 17`; the wheel cycle (`Enum.GetValues`, BuildController.cs:184) covers them. Physical key codes, so the Korean layout is fine in principle (human check, section 7) |
| K9 | HQ, respawn, dev tools, nests, invasions | none | - | no keys |

### 1.3 Final map by context (only gating changes)

| Key | Walking, menu closed | Walking, menu open | Piloting | Dead (S5) | F10 modal / GameOver |
|---|---|---|---|---|---|
| 1 / 2 | held tool pistol / gather | build tool Extractor / Turret | - | ignored | ignored |
| 3-9, 0, -, =, N | free | build tools | - | ignored | ignored |
| `[` `]` | **time scale -/+ (dev)** | build tools PoleMk2 / Mk3 | time scale (D18) | time scale (dev) | ignored |
| `;` `'` | free | build tools Extractor 2단 / 3단 | - | ignored | ignored |
| LMB press | - | place / wire click | - | ignored | cursor relock only |
| LMB hold | slot 1 pistol, slot 2 gather | pistol/gather only if no tool selected (`BlocksFire`) | - | ignored | ignored |
| X hold >= 1 s | demolish aimed building | same | (X press = ship assist) | ignored | ignored |
| R | repair aimed building | same | unused | ignored | GameOver: restart after 1 s grace |
| U | upgrade aimed extractor | same | - | ignored | ignored |
| T | nuke auto, else priority cycle (turret / laser / launcher) | same | - | ignored | ignored |
| E, V, B, Q, H, Ctrl, Shift, wheel, RMB, Esc, F10 | unchanged | unchanged | unchanged | per existing gates | unchanged |

Changes to existing bindings: **none**. Free keys kept for later: Tab F G Y Z C M I J K L O P `,` `.` `/` `\`.

### 1.4 Tests touched by the key plan
`FakeInput` (+3 properties: **done**). Add EditMode tests: `TimeScaleStepFromKeys` (4 cases), `NumberFromKeys` 16/17 plus "existing pairs and tie order unchanged" (RelayRulesAndTextTests.cs:147-177 asserts stay as they are). The menu grows from 15 to 17 lines in Step 2: HudLayoutTests (634 -> 698, needed canvas 930 -> 994), HudStatusPlayTests menu key/name arrays (:929-992), HudAllocationPlayTests `LineWith("[[]")` / `"> [2]"`. Pure rule tests for the gates: arming (rising edge), hold cancel on target change, restart grace.

---

## 2. FILE HOTSPOT MATRIX

### 2.1 Files edited by more than one step (S1..S8; line counts at HEAD)

| File | Steps | What changes | Risk | Rule |
|---|---|---|---|---|
| `Config/GameConfig.cs` (679) | 1-7 | S1 DONE `devTools`, `demolish`. S2 `energy.outputByTier[9]`, tier max level, `build.extractorTier2Cost/Tier3Cost`, `wire.extractorCapacity`. S3 `build.*Wood`, `economy.startingWood`, `wave.waveInterval` 300, debris amounts. S4 `resources`, `gather`. S5 `headquarters`, `buildingHealth`, `player` health/respawn/loss, restart grace. S6 `nav`. S7 `enemy`/`nest`/`invasion`, fx fields, `laser/missileLauncher.defaultTargetMode`, `TurretTargetMode.EnemyFirst`, `nuke.shipDamage` | **HIGH**: YAML key-order regexes (GameConfigMigrationTests.cs:709-745), fresh == migrated JSON (:505-513), serialized enum ints | LEAD only; D15; append at group end; edit the regex test in the same step |
| `Editor/GameConfigMigrations.cs` (194) | 1-7 | steps 23..29 | MED (serial) | LEAD; never edit old steps; one per spec step |
| `Config/PrefabCatalog.cs` (117) | 2,4,5,7 | tier->prefab map; tree/ore/tool slots; HQ; enemy/nest/ship/fx | MED: `GetBuildingPrefab` `default: return null` [V :107]; serialized arrays keep their old length | LEAD; explicit case per new kind; `-Mode build` after each edit |
| `Game/GameManager.cs` (395 now) | 1,3,4,5,7 | S1 `Sim`; S3 wallet ctor + refund sink (:186-192); S4 asteroid ore + flags; S5 HQ spawn, `EndGame(reason)`, dead flag in `PlayerControlActive` (:152), restart grace, `GameStats`; S7 systems + flags | **HIGH**: `Awake` order - HQ/starting base must be placed at the END of Awake (after `Ships.Init`, `DefenseRanges.Init`, `Sim`) | LEAD |
| `Game/GameInput.cs` (169 now) | 1 (done), 2 | S1 3 members; S2 `;` `'` | LOW | LEAD |
| `UI/HudView.cs` (1270) | 1,2,3,4,5,7 | wave block :410-421 + tag + HoldBar; menu 17 lines :1136-1150 + target panel; wallet label :378-384 + menu costs + prompts; held-tool hint; Vitals + HP suffix + game-over reason :1253-1262 + death overlay; priority text + alert + ship markers :837-902 | **HIGH**: zero-alloc contract (HudAllocationPlayTests); `CaptureTargetKey` (:590) must contain every displayed int and HP must be added BEFORE the LaunchPad early return at :595 [V] | one UI agent per step; new widgets as new plain-class files (`HudHoldBar`, `HudVitalsPanel`) with a 3-line hook |
| `UI/HudText.cs` (326), `UI/HudLayout.cs` (243) | 1,2,3,5,7 | pure strings; `BuildMenuToolCount` 15->17 (:91); `Panels()` 11 -> 12 (S1 HoldBar) -> 13 (S5 Vitals) | MED: `HudLayoutTests.cs:143` pins 11; PlayMode lists are index-coupled (`rects[3]`=Status, `rects[rects.Count-1]`=ShipPanel, HudLayoutPlayTests.cs:211,402,407) [V] | HoldBar (S1) goes only into the walking list (after "BuildMenu"; hidden while piloting); Vitals (S5) goes into both lists, before "ShipPanel" in the piloting list so `rects[last]` stays ShipPanel |
| `Buildings/BuildingService.cs` (252) | 1,2,3,5,7 | S1 `CanDemolish/RefundOf/TryDemolish`; S2 tier costs, in-place upgrade; S3 pair costs; S5 repair, free HQ place, HP carry; S7 landed ship blocks placement | **HIGH**: `CostOf` `default: return cfg.turretCost` [V :60] and `FootprintConfig.RadiusOf` `default: return turret` [V] alias unknown kinds silently | explicit case for every new kind + a test that every `BuildingKind` has explicit CostOf/RadiusOf/prefab entries |
| `Buildings/BuildController.cs` (503) | 2,3,4 | tools 16/17 + `TryKindOf` + key cases; toasts; digit routing to held tool | LOW-MED | RUNTIME agent per step |
| `Buildings/Building.cs` (203) | 1,2,4,5 | S1 `DemolishBlockReason`; S2 enum +2, `ReapplyBaseVisuals`; S4 OnEnable clear-disc; S5 HP, enum HQ | MED: `SetHighlight(null)` wipes ALL property blocks (:196-199) -> extractor level glow and the shield dome block | LEAD for enum/hook, one agent per step for the rest |
| `Buildings/Extractor.cs` (78), `PowerNetwork.cs` (485), `WireService.cs` (217) | 2,3,5 | tier/level/upgrade/`UpgradeSpent`/capacity; `ObserveSettings` is generic over the output count [V PowerNetwork.cs:156-165] so a 9-entry table needs no change; HQ production needs `seenHqProduction`; `Link.Cost` stays int | LOW-MED | RUNTIME agent |
| `Player/PlayerInteractor.cs` (138) | 1,3,4,5,7 | demolish driver; ore toast; shared aim hit for gather; repair; T cycle | MED: five steps in one small file | keep it thin: new components do the work, this file only forwards |
| `Meteors/Debris.cs`, `Meteor.cs`, `WaveManager.cs`, `DetectionSystem.cs` | 1,3,7 | S1 gates (+ `float elapsed`->double, pending-ETA accessor); S3 ore credit + interval config; S7 `ICombatTarget`, ship list, drops | MED: never touch `Meteor.Advance` (bit-exact differential tests) | SIM owns S1, DEFENSE/ENEMY/INVASION own S7 |
| `Turret.cs`, `Laser.cs`, `MissileLauncher.cs`, `Missile.cs`, `NukeSilo.cs`, `ShieldGenerator.cs`, `TransmissionSystem.cs`, `Planet.cs`, `Asteroid.cs` | 1 (+3 NukeSilo, +7 defenses) | S1 one-line gates (WIP); S3 warhead cost; S7 retype/modes | LOW in S1, MED in S7 | SIM in S1; DEFENSE in S7 |
| `Player/Hitscan.cs`, `PlayerCameraRig.cs` | 6 | narrow big-sphere checks (D8) | LOW code, HIGH silent-wrong risk | FIRST commit of S6, with regression tests |
| `Player/PistolWeapon.cs`, `PlayerAvatar.cs`, `PlayerController.cs` | 4,5 | held tool + second tool socket; respawn helper | MED | TOOL (S4), PLAYER (S5) |
| `Game/Fx.cs` | 1 (optional cap), 7 | active-item cap; presets/dust | LOW: tests count FX children exactly (no pre-warm) | SIM then FX agent |
| `Editor/PrefabFactory.cs`, `ArtPrefabs.cs`, `MaterialFactory.cs`, `PrototypeBuilder.cs` (+ new `Phase5Prefabs.cs`) | 2,4,5,7 | tier bake + level glow; tree/ore/tool prefabs (instancing-ON asset materials); HQ + player components; enemy/nest/ship; scene flags | MED: `SetRef/SetInt` typos only `LogError`, the build still exits 0 | EDITOR agent; grep build log for `직렬화 필드를 찾지`; new builders in `Phase5Prefabs.cs` |
| `Tests/PlayMode/TestWorld.cs` (359) | 1-7 | FakeInput (done); `StepWorld`; `Fund/Drain/LeaveShort`; `SpawnExtractor(dir, tier, level)`; flags; `ResetStatics/Dispose` for every new static | **HIGH**: 216 `Create(` calls in 63 files -> append optional params only | LEAD |
| `Tests/PlayMode/GameSceneDecor.cs`, `PerfWorld.cs` | 3,5,6,7,8 | S2 review only (`GetExtractorPrefab(n)` row :83 keeps working; `PerfWorld.cs:87` 'E' = model slot 5 now yields tier 3 = 220 power: metrics move, counts do not); S3 wallet (:89,94); S5 PerfCluster expected counts (:52); S5/S7 `PrepareScene`; S6/S8 `PerfEnemies` | MED | scene-test owner of the step |
| `EditMode/GameConfigMigrationTests.cs` (780) | 1-7 | defaults list, YAML regex, asset == Latest | HIGH growth | LEAD, same step as the config change |
| HUD tests: `HudLayoutTests`, `HudLayoutPlayTests`, `HudStatusPlayTests`, `HudAllocationPlayTests`, `HudTargetCachePlayTests` | 1,2,3,5,7 | panel lists, menu arrays, exact strings, zero-alloc states | MED | UI agent of the step |
| Enumeration/footprint tests (9 files, section 3) | 2,5 | kind/tool counts, loops, spacing | MED | TESTS agent |
| `PlayMode/DefenseScenarioPlayTests.cs` (609) | 2,3,5,7 | S2 production 40->120; S3 pin `waveInterval`, grant 529/129; S5 start state (:92,:95, ConstructBase); S7 natives in the 650 s window | **HIGH**: the only test that exercises the real default start | one owner per step |
| `Docs/Phase5Log.md` (live), `Docs/DevNotes.md` | all | reason for every changed test, "정한 방식" list, update-order table | merge conflicts if agents write | **LEAD is the only writer**; agents return log lines |

New files created once and then extended by later steps (never let two agents create them): `Game/SimulationLoop.cs`, `UI/HudHoldBar.cs`, `Planet/ResourceField*.cs`, `Core/SurfaceNav.cs`, `Core/CombatTarget.cs`, `Editor/Phase5Prefabs.cs`.

### 2.2 Cross-step contracts (decide/build in the named step or a later step pays)

| # | Contract | Build in | If missed |
|---|---|---|---|
| H1 | `gm.Sim.Register(ISimStep, SimPhase)` | S1 | S4-S7 each edit `SimulationLoop.cs` and re-prove order |
| H2 | all 3 `FakeInput` members at once | S1 (done) | 3 compile-break edits |
| H3 | feature flags default OFF + `GameSceneDecor.PrepareScene` | S4 (first default-on system), extended S5, S7 | 12 scene tests + DefenseScenario change silently |
| H4 | enum appends: kinds 14,15 (S2), 16 (S5); tools 16,17 (S2); `EnemyFirst`=2 (S7). Pair-count pins `N^2 / 2 / 2 / 4(N-2) / (N-2)^2`: N=14 now 196/2/2/48/144; N=16 -> 256/2/2/56/196; N=17 -> 289/2/2/60/225 [V formula vs RelayRulesAndTextTests.cs:21-60] | S2, S5 | count pins fail |
| H5 | `Building.DemolishBlockReason` virtual in S1 (HQ override arrives S5; S1 verifies the HQ rule with a test double; NukeSilo is checked by type/state inside `BuildingService` so SIM and DEMOLISH never both edit NukeSilo.cs) | S1 | S5 must add "damaged building refunds 100%" |
| H6 | `RefundOf` grows: S1 install cost -> S2 +50% `UpgradeSpent` -> S3 pair | S1-S3 | rewrite in S3 |
| H7 | wood has no source until S4 (debris = ore), so S3 grants wood in the start wallet | S3 | all build tests starve |
| H8 | starting-base affordability proven through the REAL API (`EvaluateAt` -> `Place` -> `Wiring.TryConnect`), not arithmetic | S5 | spec item "실제 건설 API로 가능한지 검증" |
| H9 | `-Mode build` before `-Mode edit/play` after any config/prefab/scene change (PlayMode reads the saved asset: TestWorld.cs:78) | every step | stale numbers, false failures |
| H10 | new statics: `[RuntimeInitializeOnLoadMethod(SubsystemRegistration)] ResetStatics`, immediate removal on death with an alive bool BEFORE `Destroy`, and a line in `TestWorld.ResetStatics/Dispose` (`ResourceField`, `Enemy.Active`, `Nest`, `InvasionShip.Active`, `Headquarters.Current`) | S4-S7 | cross-test leakage hidden by alphabetical order |
| H11 | Toast is ONE slot, last write wins [V GameManager.cs:383-387]: demolish with N wires, death loss, respawn each compose ONE message | S1, S5 | refund summary overwritten |
| H12 | `Game.unity` is rewritten by `-Mode build`; commit only intended diffs (new serialized flags S5/S7); never commit `Assets/InitTestScene*` | every step | noisy commits |
| H13 | `EffectPreferencesTests.cs:40` used a hard-coded `Apply == 1` (now `LatestVersion - 21`: DONE at 17:25). Same trap class: any test that hard-codes a count of applied steps or `startingResources == 400` after a later step changes it (`Phase4BalanceTests.cs:27`) | S1 (done), S3 | next edit run fails |
| H14 | `TestWorld.SpawnExtractor` gets a REQUIRED `tier` parameter (old `(dir, level)` overload removed) so the 119 call sites fail to compile and are migrated deliberately; a silent signature reuse would map old `, 5)` to a clamped tier | S2 | silent semantic drift in ~100 tests |
| H15 | the GameOver freeze policy: new systems check `State == Playing`; planet spin/turrets/meteors keep today's behaviour | S5 | enemies keep attacking behind the overlay |

### 2.3 HUD space allocation (resolves A / C1 / C2 / E)

| Element | Where | Notes |
|---|---|---|
| Impact timer (S1) | TopRight line 2 "운석 착탄까지 N초" | whole seconds with a `Whole()`-style clamp and "-" for +inf/NaN (`HudText.Tenths` casts a double to int without clamping [M HudText.cs:30-33]); key = int seconds so the string rebuilds 1x/s instead of the current 10x/s |
| Wave number + dev tag (S1) | TopRight line 1 "웨이브 N  x16" | tag only when M != 1; key includes the multiplier index; label is 26 pt, 404x80 [V HudView.cs:251] so 2 lines fit, 3 do not |
| Invasion alert (S7) | TopRight line 1 replaces the wave number while an alert is active (warn colour, whole seconds, count); the dev tag stays appended | width check needed: "침공 경보  착륙 35초 전 (+1)" + "  x16" must stay under 404 px (add a text-fit test) |
| Two resources (S3) | TopLeft `resourceText` (32 pt, 420 px): "나무 N  광석 M" | ~260 px estimated [E] |
| Vitals (player HP, HQ HP) (S5) | NEW bottom-left panel `(anchor 0,0; x24 y84; 330x96)` = y 900..996 at 1080p | **not** under TopLeft: with 17 tools the menu is 154 + 32x17 = 698 px [V HudLayout.cs:100-103] centred at 540 -> y 191..889, so C1's y156..216 slot would overlap it; BottomLeft is y1004+ |
| Aimed-building HP (S5) | suffix on the existing title line of the Target panel; `[R]` repair / `[X]` demolish hints in the Prompt line | panel sizes 470x160 / 540x188 are pinned (HudLayoutTests.cs:292-320); the big panel top (446) clears the status panel bottom (440) by 6 px [V HudLayout.cs:79-83] |
| HoldBar (S1, reused S4) | NEW `(anchor .5,.5; pivot .5,1; 0,-36; 80x8)` under the crosshair; label goes to the Prompt line | Target starts 46 px right of centre [V HudLayout.cs:86], so the bar (+-40) clears it by 6 px; do not widen |
| Priority text (S7) | Laser/Missile: merged into the existing "표적" line (their panels are full at 6 lines); Turret: existing mode line; label <= 15 chars | VisualSmokePlayTests.cs:263-268 checks width/height |
| Build menu (S2) | 17 tools, 698 px, needs canvas height 994 (<= 1080 at all six tested resolutions) | HudLayoutTests pins 634/930 -> update |
| Death overlay (S5) | full-screen translucent image created before the panels + Prompt-line countdown | |

---

## 3. TEST IMPACT PER STEP

Method: counts are greps over `Assets/Scripts/Tests` at the current tree [V]: 130 files, 1069 `[Test]/[UnityTest]/[TestCase]` lines; `SpawnExtractor(` 119 lines / 34 files; `Wallet` 345 lines / 38 files; `Building.All.Count` 52 / 18; `TestWorld.Create(` 216 / 63; `outputByLevel|GetBaseOutput|energy.maxLevel` 46 / 9; `TryUpgrade|UpgradePressed|NextUpgradeCost|UpgradeCost` 36 / 10; `waveInterval` 4 / 4; kind/tool enumerations 9 files. "Methods to edit" and "new tests" are estimates [E] built from the per-file lists in maps B/C1/C2/F. Policy (spec + Phase4Log:14): update the expectation, log the reason in `Docs/Phase5Log.md`, never delete or weaken; when an old value must keep its meaning, pin it explicitly in the test and add a new-default test.

| Step | Existing files touched | Existing methods to edit [E] | Mechanical edits | New tests [E] (Edit/Play) | PlayMode seconds added [E] |
|---|---|---|---|---|---|
| 1 | 6 | 7-11 | 0 | ~90 (45/45) | +15..30 |
| 2 | ~40 | 60-90 | 119 `SpawnExtractor` lines, 34 files | ~70 (25/45) | +10 |
| 3 | ~45 | 40-60 | 345 wallet lines, 38 files (~25 drain/boundary sites need thought) | ~50 (20/30) | +5 |
| 4 | ~8 | 5-10 | 0 | ~85 (40/45) | +25 |
| 5 | ~22 | 25-30 | ~15 count pins | ~95 (30/65) | +15 |
| 6 | 2-4 | 0-3 | 0 | ~60 (35/25) | +15 |
| 7 | ~20 | 10-14 | 12 scene loaders get one helper call | ~130 (60/70) | +25 |
| 8 | 0 | 0 | 0 | ~8 | +120..150 (scenario 60, perf 40, shots 20-30) |

Totals [E]: ~585 new tests (EditMode 400 -> ~650, PlayMode 682 -> ~1010), ~200 existing methods edited, ~480 mechanical lines, PlayMode wall clock 386.6 s -> ~640 s (F budgeted +130 s for the fast part; Step 8's scenario and perf class are the rest). One full gate attempt = compile 30-55 s + build 38-78 s + edit 31-44 s + play 400-450 s = 9-10 min [M F].

### Step 1 (time scale, impact HUD, demolition) - in flight
| Group | Files | Why | Est. |
|---|---|---|---|
| Hard-coded migration count | `EditMode/EffectPreferencesTests.cs:40` | Step 23 exists; `Apply(v21)` returns 2 -> `LatestVersion - 21` [V]; **DONE in the tree at 17:25** | 1 |
| Config / asset | `EditMode/GameConfigMigrationTests.cs` (defaults list :505-629, YAML/asset == Latest :645-766, add v22 block) + `-Mode build` | `devTools:` and `demolish:` appear after `wire:` in the YAML; asset becomes v23 | 3 |
| Panel list | `EditMode/HudLayoutTests.cs:143` (11 -> 12), `PlayMode/HudLayoutPlayTests.cs:185,302,385` | HoldBar joins `Panels()`; PlayMode lists are index-coupled | 2-4 |
| Zero-GC | `PlayMode/HudAllocationPlayTests.cs` | new wave text / HoldBar steady states (add 2 states) | 1-2 |
| Log only (stay green) | `WireToolPlayTests.cs:498-527`, `WireServicePlayTests.cs:300-345` | Break/Dismantle stay body-refund-free; demolition is a new service path; Phase5Log: "기둥 본체 환불 없음 -> 철거는 100%" | 0 |
| Regression net | whole suite at x1 | Option H keeps x1 untouched; most exposed: SettingsMenuPlayTests (pause/restore), DropZonePlayTests (real loop), MissileLauncherPlayTests (order), NukeWeaponPlayTests, AsteroidOrbitPlayTests | 0 |

New: SimStepPlan table, DevTools availability, A/B equality for scenarios S1-S8 at M = 1 / 8 / 64 vs legacy, negative controls (one coarse step must FAIL turret count / laser time / wave time), real-frame sanity, `ImpactEta` (live / pending / next wave / +inf / NaN), HudText strings, demolition (refund, wires, pole bodies, NukeSilo Warning/Launching refused, HQ rule via a test double, < 1 s cancel, X held across riding), migration 23.

### Step 2 (extractor x3)
| Group | Files | Why | Est. |
|---|---|---|---|
| G2a enumeration pins | `BuildToolEnumTests.cs:23-24` (16->18 tools, 14->16 kinds), `RelayRulesAndTextTests.cs:21-60,121-122` (N=16: 256/2/2/56/196), `PylonLinkMathTests.cs:397`, `TransmissionBuildPlayTests.cs:176-178` (16 distinct prefabs), `DefenseBuildPlayTests.cs` (`ComponentOf`, wheel 16->18 steps :110-140, cost array :162-163, loop :168), `FootprintTests.cs:18-26` (+2 rows), `FootprintPlayTests.cs:29,59,108`, `HudTargetCachePlayTests.cs:84` | new kinds/tools | 12 files, ~25 |
| G2a' spacing | `AsteroidBuildRulesPlayTests.cs:52-86,128-148` (24 m line spacing: adjacent Tier2-Tier3 needs 8.8+15.0+1.0 = 24.8 m [V :65-85] -> use 32 m), `AsteroidFacilitiesPlayTests.cs:131` | same | 2 files, ~6 |
| G2b energy / upgrade | `EnergyPlayTests.cs` (levels 1..5, upgrade chain, catalog length == maxLevel, 5 distinct prefabs), `EnergyMathTests.cs:47-88`, `SphereMathAndRulesTests.cs:139-142` (`maxLevel == outputByLevel.Length`), `RelayRulesAndTextTests.cs:220-259`, `PowerCachePlayTests.cs:87-128,167,237` (22/38/90), `PylonPowerPlayTests.cs` (90/22/38), `AsteroidFacilitiesPlayTests.cs:46-116,314-325`, `HudTargetCachePlayTests.cs:103-215`, `NukeWeaponPlayTests.cs:131-159` (`outputByLevel[4]`), `BuildPlayTests.cs:310-330`, `VisualSmokePlayTests.cs:657,1005`, `TurretTargetingPlayTests.cs:447-475` | new output table, in-place upgrade, 60%/100% costs | ~12 files, ~35 |
| G2c weak-power scenarios (one 10 < 12 extractor) | `CombatPlayTests.cs:160-171`, `LaserPlayTests.cs:148`, `MissileLauncherPlayTests.cs:314,327`, `ShieldGeneratorPlayTests.cs:258`, `DetectionTargetingPlayTests.cs:234,309`, `RadarDetectionPlayTests.cs:285`, `MachineMotionPlayTests.cs:167,192`, `DefenseScenarioPlayTests.cs:109-110` (production 40 = 4x10 -> 120) | minimum extractor is now 30; pin an explicit table in the test to keep "shortage" meaningful | 9 files, ~10 |
| G2d wire capacity | `HudStatusPlayTests.cs:865` (extractor `buildingCapacity` -> 3), tests using an extractor as the FULL endpoint (WireToolPlayTests 5, PylonPowerPlayTests 12, TransmissionPairingPlayTests 2) | capacity 3 | ~5 |
| G2f upgrade-space tests | `FootprintPlayTests.cs:160-250`, `FootprintTests.cs:152-157` (`ExtractorUpgradeLine` "(공간 부족)") | spec: same model and radius per tier -> blocker is never non-null; rewrite as "never blocked" | 2 files, ~8 |
| G2e config | `GameConfigMigrationTests.cs` (`build:` regex :725, `wire:` :727, energy defaults, v23 block), `EnergyMathTests` | new appended fields | ~6 |
| G2g call sites | 34 files, 119 `SpawnExtractor(` lines: arg 5 x40, arg 1 x38, default x15, arg 3 x11, arg 2 x9, variable x7 [M B] | required `tier` parameter (H14). Old `, 5)` -> tier 2 level 1 (= 90 exactly), old `, 4)` -> tier 1 level 3 (= 60); old `, 1)` / default means 10 -> 30 (inspect each of the 15 defaults that rely on weakness) | mechanical |
| Menu (HUD) | `HudLayoutTests.cs:71-75,267-271,284,312,326-331` (634 -> 698, 930 -> 994), `HudStatusPlayTests.cs:929-992`, `HudAllocationPlayTests.cs:285-331` | 17 lines | ~6 |
| Art guard | `ArtPrefabTests.cs` (18 building prefabs, `Replaced()`), `ModelPrefabChecks.cs` (distinct `Shape()` per prefab) | stay green because tiers reuse the L1/L3/L5 models and L2/L4 stay (D3) | 0 |

New: 9 outputs, 6 consumers (turret 12, radar 10, missile 14, laser 18, shield 15, nuke 30) power table (B 6 table; non-integer cells compare within 1e-4), upgrade costs 60%/100% per tier, demolition refund with upgrades (install 100% + 50% of `UpgradeSpent`), wire capacity 3, `;`/`'` key mapping, level glow brightness survives hover (`ReapplyBaseVisuals`), asteroid x0.5 per tier/level.

### Step 3 (wood/ore)
| Group | Files | Why | Est. |
|---|---|---|---|
| G3a wallet API | 38 files, 345 lines: `Amount` 224, `Add` 89, `TrySpend` ~20, `CanAfford` 2 [M B]; drain `TrySpend(Wallet.Amount)`: EnergyPlayTests:126, HudAllocationPlayTests:304/371/394, HudStatusPlayTests:695/732/756/982, NukeWeaponPlayTests:27, SpaceshipPlayTests:84, WireServicePlayTests:37, WireToolPlayTests:42; "leave cost-1" boundaries in 8 build tests; `SetWallet(n)` helpers (WireService/WireTool tests) | pair logic; funding becomes `Fund(wood, ore)` | mechanical + ~25 sites |
| G3b cost literals | `DefenseBuildPlayTests.cs:149-185` (literal array), SpaceshipConfigTests:53-118, DetectionMathTests:53-55, PylonLinkMathTests:382-388, RelayRulesAndTextTests:97-98, NukeConfigTests, BuildPlayTests, DefenseScenarioPlayTests:205-247 (529/129 grant) | **unchanged under D4** (totals preserved); only grant arithmetic in DefenseScenario and tests that read a removed field | 0-10 |
| G3c HUD strings | `HudStatusTextTests.cs:264-283`, `HudShipTextTests.cs:238-246`, `FootprintTests.cs:152-157`, `RelayRulesAndTextTests.cs:253-259`, `HudStatusPlayTests.cs:532,659,701,763`, `HudAllocationPlayTests.cs:401-404` | "나무 N · 광석 M" format; `ResourceCost` parameters | ~10 |
| G3d debris = ore | `MeteorPlayTests.cs:333-359`, `AsteroidWalkPlayTests.cs:520-531`, `ShipyardPlayTests.cs:74-135` | pickup credits ore; `Stats.ResourcesCollected` stays an int (pinned == 25) | 3-4 |
| G3e waves | `DefenseScenarioPlayTests.cs:26,128-153,319,389` | 5 waves need 25 + 4x300 = 1225 s > the 650 s cap [V :26,153]: pin `waveInterval = 40` on the loaded asset and restore it in teardown (shared in-memory asset) | 1 |
| G3f config | `GameConfigMigrationTests.cs` (defaults :538-555, new `*Wood` YAML), `Phase4BalanceTests.cs:12-36` (stays 400 under D4), `NukeConfigTests.cs` (247/777 stay) | appended fields only | ~6 |

New: cost table (wood/ore per item; B 7.1b as seed), `ResourceCost` math, wallet pair logic, refund pairs (demolish, wire, pole), start wallet affordability, debris -> ore, wave interval migration (old default only; user value kept).

### Step 4 (resource field, gather)
| Group | Files | Why | Est. |
|---|---|---|---|
| Panels / menu | `HudLayoutTests`/`HudLayoutPlayTests` only if a held-tool hint panel is added (prefer the Prompt line) | | 0-2 |
| Digit routing | `BuildPlayTests.cs:169-331` and the `NumberPressed` build flows | unchanged (menu open); add menu-closed tests | 0-2 |
| Scene perf / visual | `PlanetPerformancePlayTests.cs:360` (mean < 50 ms), FinalPerformance, Phase3Performance, VisualSmoke | metrics move when the forest is ON; keep them on the OFF override (D10), add forest cases to the new Phase5 classes | 0 |
| Asteroid guard | `AsteroidAssetTests.cs:126` (prefab child count == 2) | ore is added at runtime, never baked | 0 |
| Player prefab | `ArtPrefabTests.ThePlayerPrefab_...:257-295` | additive components are fine | 0 |
| Migration | `GameConfigMigrationTests.cs` | `resources`, `gather` groups | ~3 |
| Statics | `TestWorld.ResetStatics/Dispose` | `ResourceField` registry | 1 file |

New (~85): `WorldHash` (determinism, same seed same layout, different seed differs), density within tolerance, min spacing across cell and cube-face seams, `CellsInCap` == brute force, regrow queue, streaming create/remove counts and `UpdateMs` while walking (template PlanetSurfacePlayTests.cs:359-403), gather yield/time/regrow/reserve, held-tool switching, clearing on placement (OnEnable), asteroid ore list, instancing draw calls + GC A/B.

### Step 5 (HQ, HP, repair, player HP)
| Group | Files | Why | Est. |
|---|---|---|---|
| Enumeration pins | `BuildToolEnumTests.cs:24` (16->17 kinds), `RelayRulesAndTextTests.cs:44-49,122` (N=17: 289/2/2/60/225), `TransmissionBuildPlayTests.cs:176-178`, `DefenseBuildPlayTests.cs:42` (`ComponentOf` default is Extractor -> add HQ), `FootprintPlayTests.cs:108-111` (9.5 m rule: R_hq <= 5.9 or add HQ to the TooClose list), `AsteroidBuildRulesPlayTests`/`AsteroidFacilitiesPlayTests` (24 m line: R_hq <= 12.3), `HudTargetCachePlayTests.cs:84` (HQ DisplayName; `Dismantle()` stays callable) | HQ is a normal placeable kind | 8 files, ~12 |
| Start state | `DefenseScenarioPlayTests.cs:92,95,172-253` (0 buildings, 400, ConstructBase offsets), `FinalPerformancePlayTests.cs:744` + `PerfWorld.cs:52`, `Phase3PerformancePlayTests.cs:204,217,341,391-392` (50 / 1 buildings) | +1 HQ; keep via the OFF override or update expectation (+1) | ~8 |
| HUD | `HudLayoutTests.cs:143` (12 -> 13), `HudLayoutPlayTests` lists, `HudStatusPlayTests.cs:848-913` (exact LaunchPad text :910), `HudShipPanelPlayTests.cs:613`, `HudTargetCachePlayTests` keys (HP ints), `HudAllocationPlayTests` (new states), `VisualSmokePlayTests.cs:262-268` | Vitals panel, HP title suffix | ~8 |
| Stay green | `MeteorPlayTests` (Impact_DestroysOnlyBuildingsInsideTheDamageRadius, ThePlanetDying_EndsTheGame via shared `EndGame`), `ShipyardPlayTests.cs:284-286` (player/ship not `IDamageable`), `CursorLockPlayTests` (PlayerControlActive true when unlocked and not modal) | rules unchanged | 0 |
| Config | `GameConfigMigrationTests.cs` | `headquarters`, `buildingHealth`, `player` fields, restart grace | ~4 |

New (~95): `HitPointMath` (repair cost = ceil(lost ratio x install cost x 0.5), min 1; per resource), building damage/destroy through `Break`, repair, HQ destroyed -> GameOver reason, planet death still GameOver, restart grace, starting base through the real API (affordable, wired, powered 20 + 2x30 vs 2 turrets 24), player damage/death/respawn after 5 s PlayTime/20% loss, riding invulnerable, HP carry on upgrade (n/a: in-place), HUD keys.

### Step 6 (movement)
Mostly new: `SurfaceNav` EditMode (~35: bearing, advance, steering side commit, stuck detector, A*), `SurfaceMover` PlayMode (~15), 100-seed sim (reach rate, mean time, stuck ratio, penetration = 0), 100-mover frame time/GC. Existing: re-run `PlanetScalePlayTests.RaycastsAgainstTheBigSphere...`, `AsteroidSystemsPlayTests.cs:95` (Hitscan_HitsTheAsteroidCollider...), `CombatPlayTests.cs:63-77` (Pistol_CannotShootThroughThePlanet), camera tests after D8; edits expected 0-3.

### Step 7 (enemies, invasion, priority, radar)
| Group | Files | Why | Est. |
|---|---|---|---|
| T / modes (the 3 certain edits) | `EditMode/TargetSelectorTests.ModeTexts_AndTheCycle_AreFixed` (:268-286), `PlayMode/TurretTargetingPlayTests.PressingT_CyclesTheModeOfTheAimedTurretOnly...` (:391-488), `PlayMode/DefenseBuildPlayTests.MissileLauncherAndLaser_AlwaysPickTheNearestMeteor...` (:289-315) | 3-cycle; laser/missile now have a mode | 3 |
| Comments / keys | `LaserPlayTests.cs:275` comment; `HudTargetCachePlayTests` (+ Laser/Missile mode in the key) | | 2 |
| Config | `GameConfigMigrationTests.cs` (laser/missileLauncher YAML regex :711-712 append `defaultTargetMode`; `:639-640` values 0/1 stay) | | ~3 |
| Game-scene opt-outs | 12 loaders -> `GameSceneDecor.PrepareScene` (natives/invasions OFF); `DefenseScenarioPlayTests` tolerates or disables natives in its 650 s window | natives spawn from t = 0 | ~13 files, 1 line each |
| Detection counters | `DetectionDisplayPlayTests.cs:355,383-405,457` (`DetectionMarkerCount == DetectedCount`) | stay green only with a SEPARATE ship marker pool | 0 |
| Nuke | `NukeWeaponPlayTests`, `NukeTargetingTests` | stay green when only overloads are added | 0 |

New (~130): spawn counts per phase (15 min natives only), invasion probability and size curves, landing -> unload -> take-off state machine, shot down while descending (no troops), radar early-detection time = altitude / speed, 3 priorities x 3 buildings, nuke ignores ground enemies and counts a descending ship, nest destruction reward, pistol damages enemy and not a building, HUD alert/marker, separate-pool counts, FX presets, `ICombatTarget` randomized parity vs old `Select<T>`.

### Step 8 (whole-flow validation)
Existing edits 0 (do not touch FinalPerformance/Phase3Performance). New classes: `Phase5ScenarioPlayTests` (30 min bot at x64 via the headless driver: per-5-minute table of enemies, invasions, HQ/building damage, deaths, resources), `Phase5PerformancePlayTests` (100 enemies + 50 buildings + tree streaming, A/B field ON/OFF, GC deltas vs the ~470 B/frame baseline [M D]), `Phase5ShowcasePlayTests` (+ shared `ShotUtil` instead of a 7th `Shot` copy).

---

## 4. RISK RANKING (10 biggest technical risks)

1. **Step 6 spherical navigation + obstacle queries (the spec's own "largest risk").** Evidence: no great-circle/tangent helpers exist in `SphereMath` [M D]; obstacles are linear scans over `Building.All` and trees/rocks must stay collider-free (64-slot `RaycastNonAlloc`, no layers [V Hitscan.cs:8,14]) so the field itself must answer queries; asteroid R=150 means a 942 m circumference and a 22 m horizon [M D]; half-planet walks take 39 min so "100 random positions" needs seeded starts within <= 1500 m [M D]. Mitigation: pure `SurfaceNav` (tangent bearing, great-circle advance, committed-side steering, stuck detector, small grid A* only when stuck) proven in an EditMode sim of 100 seeded starts (reach, mean time, stuck ratio, penetration = 0) before any MonoBehaviour; keep a no-A* fallback ready for the "two failed fixes -> 막힘" rule; enemies outside the loaded ring ignore trees (decision); land the collider fix first (risk 5).
2. **Step 1 simulation driver: fidelity, cost and obligation on every later system.** Evidence: 64 sub-steps x 0.28-0.4 ms = 18-26 ms per rendered frame at hMax 1/60 [M A]; `Turret` shoots <= 1 per `Tick` [V Turret.cs:113-118]; the planet must rotate per sub-step because `Meteor.MarkContact` interpolates spin [M A P4]; `CelestialBody.MoveTo` calls `Physics.SyncTransforms()` per call (6 bodies x 64 = 384/frame) [M A P3]; Unity still caps real dt at 0.333 s [V TimeManager.asset]. Mitigation: Option H (x1 untouched, 682 PlayMode tests are the net); A/B equality driver(M) == driver(1) == legacy; negative controls that must FAIL with one coarse step; `maxStepsPerFrame` cap + effective-multiplier readout; hMax 1/30 option; registry (H1) so new systems do not edit the driver; AI decisions strided (0.25 s) while movement runs every step.
3. **Step 3 wallet/cost rewrite.** Evidence: 345 lines / 38 files, ~25 drain/boundary sites, ~370 cost mentions in 32 files [M B]; wood has no source until Step 4; a serialized field whose type changes loses its old scalar [I]. Mitigation: D4 (totals stay, so ratio and literal tests keep their meaning); `Fund/Drain/LeaveShort` helpers land before any test edit; compile-driven migration in three alphabetical file groups; explicit start wood; no silent `int` overloads.
4. **Step 4 GPU instancing + streaming with no precedent.** Evidence: no `Graphics.Render*` anywhere, every material `m_EnableInstancingVariants: 0`, SRP Batcher only, Forward path, GRD off [M D]; spin forces a per-frame world-matrix gather for visible instances; "Strip Unused" instancing-variant stripping [I]; no hash utility exists. Mitigation: a 1-day spike FIRST (10k instances, read DrawCalls/Batches/Triangles via `PerfCounters`; asset materials with instancing ON authored in `MaterialFactory`); fallback = merged mesh per cell as a planet child; `WorldHash`/SplitMix64 in Core; `maxLoadedNodes` cap; `Assert.Ignore` on the Null device.
5. **Hostile colliders vs Hitscan / camera / aim (the "silently wrong" class).** Evidence: [V] `Hitscan.cs:38-47` rewrites hit point and distance for ANY non-Building collider under a body; `PlayerCameraRig.cs:113` blocks the camera on any collider under a body; `PlayerInteractor.cs:89-93` takes the first collider, so an enemy in front hides a building from E/U/X/R; `PlayerController.cs:402` pushes only off Buildings. Mitigation: D8 as the first commit of Step 6 with the three regression tests named in section 3; enemies get one capsule, nodes none; "enemy hides the building" accepted and logged.
6. **Step 7 defense retype to `ICombatTarget` + a third priority mode.** Evidence: Meteor-typed sites in 8 runtime files and ~12 test files (238 attributes / 257 `Meteor` lines) [M C2]; laser power-reservation loop and missile swept hit are delicate; retyping `Target` adds CS0252 warnings (spec: 0 warnings); `Meteor.Advance` is differential-tested bit-for-bit. Mitigation: green-first refactor (`Meteor : ICombatTarget`, `Meteor`-typed `Target` kept plus `CurrentTarget`), randomized parity test old `Select<T>` vs new overload on meteor-only lists, `ITargetCandidate` frozen, only 3 existing tests change.
7. **New BuildingKinds vs silent default fallbacks and kind-enumerating tests.** Evidence: [V] `CostOf` default -> turret cost (BuildingService.cs:60), `RadiusOf` default -> turret, `GetBuildingPrefab` default -> null (PrefabCatalog.cs:107); 9 test files loop over `BuildingKind`; `AsteroidBuildRulesPlayTests` places kinds on a 24 m line (Tier2-Tier3 pair needs 24.8 m) [V :65-85]; `SpawnExtractor(dir, level)` is called with levels 1..5 in 119 lines. Mitigation: explicit case for every kind + a reflection test over the enum; HQ as a normal placeable kind at service level; required `tier` parameter (H14); loop spacing 32 m.
8. **HUD capacity and the zero-GC contract.** Evidence: right column has 6 px of slack (446 vs 440) [V HudLayout.cs:79-83]; `Panels().Count == 11` pinned [V HudLayoutTests.cs:143]; menu 15 -> 17 lines (698 px); `CaptureTargetKey` must hold every displayed int [V HudView.cs:590-595]; one toast slot; the TopRight label holds 2 lines [V :251]. Mitigation: D9 placement table; new widgets as plain-class panels with int keys and write counters; every new displayed int goes into the key plus a cached-vs-legacy comparison test (HudTargetCachePlayTests pattern); compose single toasts.
9. **Default-on world systems vs the 12 Game-scene tests and DefenseScenario.** Evidence: 12 loaders of Game.unity [V]; `DefenseScenarioPlayTests.cs:26,92,95,131,153` pin 650 s, 0 buildings, 400 resources, wave 5; Phase3/FinalPerformance pin 50/40 buildings [M]; 11 of 12 set `Waves.Running = false`. Mitigation: D10 flags (OFF in tests) + one `PrepareScene` override; pin `waveInterval = 40` in DefenseScenario and restore it (shared asset); update expectations deliberately with Phase5Log reasons.
10. **Config / asset / migration pipeline and gate cost.** Evidence: 7+ migration steps; YAML key-order regexes; PlayMode reads the SAVED asset (TestWorld.cs:78); `SetRef/SetInt` typos exit 0; `EffectPreferencesTests` hard-codes 1 [V]; a gate is 9-10 min and a compile error can hang `unity-run.ps1` ~10 min [M F]; wall-clock asserts flake under other Unity jobs [M F 5.3]; Step 8 at 1/60 is 108,000 frames. Mitigation: one migration per step (NukeConfigTests pattern); build before edit/play; grep the build log; `-Filter` probes while iterating and one full play per step; long modes with `run_in_background` polling for `error CS` / `Exiting batchmode successfully`; the headless `SimHarness` makes the 30-minute table independent of Unity frames.

Tracked but not top-10: meteor kill zone around the HQ (0.07 / 0.28 / 1.0 % per small/medium/large meteor at t = 0, falling as the zone grows [M C1]); `Debris` pile-up; no line-of-sight (asteroid turrets shoot through the rock, range 300 m vs diameter 300 m [M G P16]); FX flood at x64; `WaveManager.elapsed` is a `float` (drift in the 30-min run; being converted in Step 1); balance numbers (human).

---

## 5. CONTRADICTIONS BETWEEN MAPS, OR BETWEEN MAPS / SPEC AND CODE - and how each was resolved

| # | Contradiction | Checked against code | Resolution |
|---|---|---|---|
| 1 | Time mechanism: A = own multiplier, never `Time.timeScale`; E/C2/D/F/G assume or ask about `Time.timeScale` and say "Maximum Allowed Timestep caps ~20x [INFERRED]" | [V] only `SettingsMenu.cs:44,45,55` writes `timeScale`; `TimeManager.asset` max step 0.33333334; `AsteroidOrbitPlayTests.cs:351` runs 0.5 s `captureDeltaTime` frames and the suite passed (Phase4Log), so capture is not clamped | A (D1), already live. The clamp only matters for real hitches (real dt <= 1/3 s -> <= 21 s of sim at x64, clipped by `maxStepsPerFrame`); not a correctness question |
| 2 | Clock of the 1 s X hold: B `unscaledDeltaTime`, E scaled, C1 "X unscaled, respawn scaled" | under D1 `Time.deltaTime` IS real time; `timeScale` is 0 only in the F10 menu where input is blocked anyway | D12: player-held timers on `Time.deltaTime` behind a `Step(dt)` seam; world timers on `PlayTime`/`SimStep` |
| 3 | `Time.maximumDeltaTime` caps the scaled or the unscaled delta (D/E/F "UNVERIFIED") | not decidable offline | moot under D1; kept as an optional probe (section 7) |
| 4 | Extractor representation: B (i) 3 kinds, B (ii) one kind + tier property, F "keep `BuildingKind.Extractor`, add type+level fields" | [V] `CostOf(kind)`, `RadiusOf(kind, level)`, `GetBuildingPrefab(kind, level)`, `TestWorld.SpawnBuilding(kind, dir, extractorLevel)` are all (kind, level) APIs, so (ii) threads a tier through ~25 signatures and a missed site silently charges the 1단 price | D3 = (i); F's good parts kept (reuse L1/L3/L5 prefabs, in-place upgrade) |
| 5 | "zero asset regeneration" (B) vs "bake `tier` into prefabs" (B/F) | [V] `Extractor.cs:12` `[SerializeField] int level` is baked per prefab (1..5) | `-Mode build` is required; 3 prefab YAMLs change, no new models or Combined meshes; L2/L4 stay (ArtPrefabTests counts 18) |
| 6 | HQ kind number: C1 = 14, B = tiers 14/15 and HQ 16 | [V] `BuildingKind` has 14 values; Step 2 precedes Step 5 | HQ = 16 (D5) |
| 7 | Vitals location: C1 under TopLeft (y 156..216), E bottom-left (y 900..996) | [V] `BuildMenuHeight = 154 + 32 n` (HudLayout.cs:100-103); 17 tools = 698 px, centred -> y 191..889, so C1's slot overlaps the menu; BottomLeft starts at y 1004 | E's slot |
| 8 | Parenting of hostile colliders: D "neutral root or narrow both checks", G "do not parent or fix both" | [V] `Hitscan.cs:41-45` (any non-Building collider under a body gets its hit rewritten), `PlayerCameraRig.cs:113` (any collider under a body blocks the camera), `PlayerController.cs:402` (Building-only push-out) | D8: narrow both, first commit of Step 6, with regression tests |
| 9 | Spec: "운석의 기존 '가장 먼저 지표에 닿을' 규칙 유지" vs code | [V] default is `Nearest` everywhere (`GameConfig.cs:226`, `Laser.cs:101`, `MissileLauncher.cs:84`); `EarliestImpact` exists only as the Turret's optional T mode (`Turret.cs:100`) | D7: "운석 우선" = existing `EarliestImpact`; defaults unchanged (keeps ~12 tests valid) |
| 10 | Spec: T switches turret/laser/missile; today turret only | [V] `PlayerInteractor.cs:44-45` -> `CycleAimedTurretMode` uses `AimedBuilding as Turret`; `DefenseBuildPlayTests.cs:289-315` pins "laser/missile fixed to nearest" | 3 existing tests change deliberately (section 3, S7) |
| 11 | Where to clear trees/ore: C1 `BuildingService.Place` + `Placed` event vs D `Building.OnEnable` | [V] `TestWorld.SpawnBuilding` uses `Object.Instantiate` directly (TestWorld.cs:223-229); runtime Instantiate sites for buildings are `Place` (:196) and `TryUpgrade` (:243); `BuildPreview` instantiates no Building | D11 `OnEnable` (covers Place, tests, perf scenes, HQ). The field must also read `Building.All` at generation time for cells streamed later |
| 12 | Cost representation A / B / C (B) vs the spec word "재분배" | [V] `Wallet` is one int; 345 lines / 38 files | D4 (C): totals stay, wood part explicit, ore = rest; report table lists (wood, ore) per item |
| 13 | AsteroidBuildRules spacing: B "Tier3 next to LaunchPad needs 26.7 m" | [V] the loop is a LINE at i x 24 m (:68-85), only ADJACENT kinds interact; in the new order the failing pair is Tier2-Tier3 = 8.8 + 15.0 + 1.0 = 24.8 m (Tier3-HQ 21.7 passes) | spacing >= 25, use 32 m |
| 14 | Wallet users: B 38 files, F 37 | [V] 345 lines / 38 files (one is an EditMode name-only hit) | immaterial |
| 15 | A: "Runtime has zero `#if`" | [V] true at HEAD; the live tree has 2 (DevTools.cs:15, SimulationLoop.cs:37) | expected; the release gate still needs a test or a one-time `CompilePlayerScripts` probe (section 7) |
| 16 | Spec pre-check "HEAD is [4차-5단계] or later and no uncommitted change" | [V] tree is dirty by Step 1 itself | the check passed at the start; do not re-run it |
| 17 | Speed HUD: E proposes a `Speed` panel (x360 y24 120x52), A proposes a tag on the wave label | [V] `Panels().Count == 11` pinned; label is 404x80 (2 lines) | D9: tag on line 1, no Speed panel; `Panels()` 11 -> 12 (HoldBar) -> 13 (Vitals) |
| 18 | TopRight use: E = line 1 impact timer / line 2 alert; A = line 1 wave+tag / line 2 ETA | the spec replaces the TEXT of the existing second line ("다음 웨이브까지") | A: line 2 = ETA; the alert replaces line 1's wave number while active, tag stays appended (text-fit test) |
| 19 | Kill reward: spec "파편 = 광석" vs G "auto credit?" | [V] debris is picked up with E (`PlayerInteractor.cs:37-40,111-136`); nuke/vaporize/shield kills drop nothing | D16: physical drop + E; enemy drops reuse it with a merge radius; Step 8 bot calls `CollectNearby()` |
| 20 | Nuke: spec "운석과 하강 중인 침공 우주선만" vs code | [M] `minimumTargets` 3, Large excluded, `Detonate` scans only meteors (`NukeTargeting.cs:26-32`, `NukeWarhead.cs:61-71`) | D17 |
| 21 | `TurretTargetMode` ints | [V] enum at GameConfig.cs:13-18, stored as int in the asset | append only (`EnemyFirst = 2`) |

Spec items that cannot be met literally are listed in the JSON `conflictsWithSpec`.

---

## 6. IMPLEMENTATION ORDER INSIDE EACH STEP + FILE-OWNERSHIP PARTITION

### 6.0 Rules that apply to every step
- **Contract-first**: the LEAD commits the public surface first (config fields + defaults, enum values, interface members, `FakeInput` properties, `TestWorld` flags, `PrefabCatalog` slots, `HudLayout` constants, stubs the other agents code against). Agents then fill disjoint implementation files.
- **Ownership is per FILE**: the owner makes every edit that file needs, whatever the reason. A file appears in exactly one agent's list per step. Agents never launch Unity, never write `Docs/*`; they return (a) a patch summary, (b) Phase5Log lines for every changed existing test, (c) the `-Filter` probe they want run.
- **Gate** (ASCII PowerShell, one Unity at a time; edit before play; never reuse a tag you still need): 
```
$t='p5s2'
powershell -NoProfile -File Tools\unity-run.ps1 -Mode compile -Tag $t -NoGraphics
powershell -NoProfile -File Tools\unity-run.ps1 -Mode build   -Tag $t -NoGraphics   # config/prefab/material/scene changed
powershell -NoProfile -File Tools\unity-run.ps1 -Mode edit    -Tag $t -NoGraphics
powershell -NoProfile -File Tools\unity-run.ps1 -Mode play    -Tag $t -ShotDir TestResults\shots_$t   # graphics ON
powershell -NoProfile -File Tools\unity-report.ps1 -Tag $t -Errors
git status --short    # Game.unity intended? Assets\InitTestScene* deleted? .meta files present?
```
  Probe while iterating: `-Mode play -Tag p5s2x -Filter "ProjectMeteor.Tests.Phase5"` (10-40 s). Done = edit + play fully green AND `error CS 0 / warning CS 0` in the compile, build and edit logs AND the `BuildPrototype OK` / `Ping OK` lines present. Anything not run is reported as not run. Run long modes with `run_in_background` and poll the log for `error CS` / `Exiting batchmode successfully` (a compile error can hang the script ~10 min [M F]).
- **Dependency graph** for the "막힘" rule (two failed fixes -> do not commit, mark blocked, continue with an independent step):

| Step | Hard deps | Soft deps (stub-able) | If blocked, continue with |
|---|---|---|---|
| 1 | - | - | 2 |
| 2 | - | 1 (`upgradeRefundRatio` already in config) | 3 (tier costs missing until 2 lands) |
| 3 | - (2 for tier costs) | - | 5 is blocked too (needs pair costs) -> 6 |
| 4 | 3 (wood/ore API) | 1 (HoldBar) | 5 |
| 5 | 3 (pair repair/loss), 2 (tier-1 extractors in the base) | 4 (clearing) | 6 |
| 6 | - | 4 (obstacle API, stub), 5 (HQ target, stub) | 7 cannot start; do 8's harness |
| 7 | 5, 6, 3 | 4 | - |
| 8 | 1..7 (1 for the time scale) | - | - |

  Critical path 1 -> 3 -> 5 -> 6 -> 7 -> 8; **Step 6 is the single point of failure** - start it with the pure `SurfaceNav` sim.

### 6.1 Step 1 (LIVE - partition matches the skeleton already in the tree)
Order: (1) DONE skeleton (+ `EffectPreferencesTests` fix + `Phase5ConfigTests`); (2) LEAD declares stubs: `gm.Sim.Multiplier / MultiplierIndex / EffectiveMultiplier / Register / Unregister / ForceDriver / RunFrame / Step`, a `WaveManager` pending-ETA accessor, `PlayerInteractor.DemolishProgress01 / DemolishTargetName`; (3) SIM, HUD, DEMOLISH work in parallel; (4) LEAD merges, writes Phase5Log, runs compile -> build (asset v23) -> edit -> play.
- SIM order: pure `SimStepPlan` + EditMode table -> driver body (snapshot lists, skip `!isActiveAndEnabled`, spawn-after-snapshot, per-sub-step `Planet.Step`, `Debris` fall/spin split, `AdvancePlayTime(h)`) -> A/B harness + negative controls -> real-frame sanity -> optional Fx cap / sync deferral.
- HUD order: pure `ImpactEta` + tests -> wave block rewrite + tag -> HoldBar + `Panels()` entry + PlayMode lists.
- DEMOLISH order: pure `DemolishHold` + tests -> `BuildingService.CanDemolish/RefundOf/TryDemolish` -> interactor driver + composed toast -> docs lines.

| Agent | Owns (exclusive) |
|---|---|
| LEAD | `Config/GameConfig.cs`, `Editor/GameConfigMigrations.cs`, `Game/GameManager.cs`, `Game/GameInput.cs`, `Tests/PlayMode/TestWorld.cs`, `EditMode/GameConfigMigrationTests.cs`, `EditMode/EffectPreferencesTests.cs`, `Docs/*` |
| SIM | `Game/SimulationLoop.cs`, `Game/DevTools.cs`, `Planet/Planet.cs`, `Planet/Asteroid.cs`, `Planet/CelestialBody.cs`, `Meteors/WaveManager.cs`, `Meteors/Meteor.cs`, `Meteors/DetectionSystem.cs`, `Meteors/Debris.cs`, `Buildings/{Turret,Laser,MissileLauncher,Missile,NukeSilo,ShieldGenerator,TransmissionSystem}.cs`, `Game/Fx.cs`; new tests `SimStepPlanTests`, `DevToolsTests`, `TimeMultiplierPlayTests`, `SimHarness` |
| HUD | `UI/HudView.cs`, `UI/HudText.cs`, `UI/HudLayout.cs`, new `UI/HudHoldBar.cs`, new `Core/ImpactEta.cs`; tests `HudLayoutTests`, `HudLayoutPlayTests`, `HudAllocationPlayTests`, `HudStatusTextTests`, new `ImpactEtaTests` |
| DEMOLISH | `Buildings/BuildingService.cs`, `Buildings/Building.cs`, `Player/PlayerInteractor.cs`, new `Core/DemolishHold.cs`; new tests `DemolishHoldTests`, `DemolishPlayTests` (NukeSilo is checked by type/state inside `BuildingService`, so DEMOLISH never edits `NukeSilo.cs`, which SIM owns) |

### 6.2 Step 2 (extractor x3)
Order: (1) LEAD skeleton: enum +2, config fields + defaults + Step 24, catalog tier map, `;` `'` in `NumberFromKeys`, `TestWorld.SpawnExtractor(dir, tier, level = 1)` (old overload removed -> compile errors list the 119 sites); (2) EXTRACTOR and EDITOR in parallel (EDITOR waits for the `Extractor` field names, then LEAD runs `-Mode build`); (3) UI after the public names are fixed; (4) TESTS-A/B/C compile-driven migration; (5) new tests (power table, costs, refund with upgrades, capacity, keys, glow); (6) gate.

| Agent | Owns (exclusive) |
|---|---|
| LEAD | `Buildings/Building.cs` (enum +2, `ReapplyBaseVisuals`), `Config/GameConfig.cs`, `GameConfigMigrations.cs`, `Config/PrefabCatalog.cs`, `Game/GameInput.cs`, `TestWorld.cs`, `GameSceneDecor.cs`, `PerfWorld.cs`, `GameConfigMigrationTests.cs`, `Docs/*` |
| EXTRACTOR | `Buildings/Extractor.cs`, `Buildings/BuildingService.cs`, `Buildings/BuildController.cs`, `Core/EnergyMath.cs`, `Buildings/PowerNetwork.cs`; new `ExtractorTierPlayTests`, `ExtractorTierMathTests` |
| EDITOR | `Editor/ArtPrefabs.cs`, `Editor/PrefabFactory.cs`, `Editor/MaterialFactory.cs`; tests `ArtPrefabTests`, `ModelPrefabChecks`, `ArtModelImportTests` |
| UI | `UI/HudView.cs`, `UI/HudText.cs`, `UI/HudLayout.cs`; tests `HudLayoutTests`, `HudLayoutPlayTests`, `HudStatusPlayTests`, `HudAllocationPlayTests`, `HudTargetCachePlayTests` |
| TESTS-A | `BuildToolEnumTests`, `RelayRulesAndTextTests`, `PylonLinkMathTests`, `TransmissionBuildPlayTests`, `DefenseBuildPlayTests`, `FootprintTests`, `FootprintPlayTests`, `AsteroidBuildRulesPlayTests`, `AsteroidFacilitiesPlayTests` |
| TESTS-B | `EnergyPlayTests`, `EnergyMathTests`, `PowerCachePlayTests`, `PylonPowerPlayTests`, `SphereMathAndRulesTests`, `NukeWeaponPlayTests`, `VisualSmokePlayTests`, `BuildPlayTests`, `TurretTargetingPlayTests`, `CombatPlayTests`, `LaserPlayTests`, `MissileLauncherPlayTests`, `ShieldGeneratorPlayTests`, `DetectionTargetingPlayTests`, `RadarDetectionPlayTests`, `MachineMotionPlayTests`, `DefenseScenarioPlayTests` |
| TESTS-C | every other test file that calls `SpawnExtractor(` or `SpawnBuilding(...Extractor...)` (WireTool/WireService, TransmissionGrid/Pairing, HudShipPanel, PylonDisplay, MachineAim, LaunchPad/Pylon/RadarBuild, NukeEffects/NukeModel, Phase4Missile, DefenseEffects, AsteroidPlanetUnchanged, AsteroidMeteor/Systems/Walk, CelestialBody, Meteor ...). Files that only call `GetExtractorPrefab(n)` (ArtShowcase, ArtCombinedMesh, PlanetPerformance, GameSceneDecor row) need no edit because D3 keeps that API and the five prefabs |

### 6.3 Step 3 (wood / ore)
Order: (1) LEAD: `ResourceCost`, `Wallet` pair API, test helpers `Fund/Drain/LeaveShort`, config (`*Wood` ints, `startingWood`, `waveInterval` 300 via Step 25 "replace only if still 40"), start grants wood; (2) ECON runtime call sites (`CostOf` pairs, Place/TryUpgrade, wires, ship, warheads, debris = ore, refund sink) while UI formats strings; (3) compile-driven test migration in three file groups; (4) boundary/drain sites by hand; (5) DefenseScenario pin; (6) build -> edit -> play. Seed table: B 7.1b (totals preserved; extractor 1:4:12 in both components).

| Agent | Owns (exclusive) |
|---|---|
| LEAD | `Game/Wallet.cs`, new `Core/ResourceCost.cs`, `GameConfig.cs`, `GameConfigMigrations.cs`, `GameManager.cs`, `TestWorld.cs`, `GameSceneDecor.cs`, `DefenseScenarioPlayTests.cs`, `GameConfigMigrationTests.cs`, `Phase4BalanceTests.cs`, `NukeConfigTests.cs`, `Docs/*` |
| ECON | `Buildings/BuildingService.cs`, `WireService.cs`, `PowerNetwork.cs`, `Extractor.cs`, `NukeSilo.cs`, `BuildController.cs`, `Spaceship/SpaceshipSystem.cs`, `Meteors/Debris.cs`, `Player/PlayerInteractor.cs`, `Core/WireMath.cs`, `Core/EnergyMath.cs`; tests `WireMathTests`, `EnergyMathTests`, `SpaceshipConfigTests` |
| UI | `UI/HudView.cs`, `HudText.cs`, `HudLayout.cs`; tests `HudStatusTextTests`, `HudShipTextTests`, `HudStatusPlayTests`, `HudAllocationPlayTests`, `HudLayout*`, `HudTargetCachePlayTests`, `HudShipPanelPlayTests` |
| TESTS-1/2/3 | the remaining Wallet files split alphabetically (A-E / F-N / O-Z) after `Fund/Drain/LeaveShort` lands |

### 6.4 Step 4 (resource field, gather)
Order: (1) **SPIKE** (new `InstancingSpikePlayTests`): 10k instances via `Graphics.RenderMeshInstanced`, asset material with instancing ON, record DrawCalls/Batches/Triangles/ShadowCasters; pick A or fallback D; (2) LEAD skeleton: `resources` / `gather` config (own files), Step 26, catalog slots, `HeldTool` enum, flags default OFF in `TestWorld`; (3) FIELD pure first: `WorldHash`, `ResourceMath`, cell generation + EditMode determinism/seam/density tests; (4) FIELD runtime streaming without rendering (stats + walking test); (5) EDITOR prefabs/materials (+ `-Mode build`); (6) FIELD rendering + analytic picking; (7) TOOL held tool + gather + avatar socket; (8) clearing hook + asteroid ore + `GameManager` wiring (LEAD); (9) UI (HoldBar reuse, prompts); (10) perf/GC + screenshots; (11) gate.

| Agent | Owns (exclusive) |
|---|---|
| LEAD | `GameConfig.cs`, `GameConfigMigrations.cs`, `PrefabCatalog.cs`, `GameManager.cs` (asteroid ore call, flags), `TestWorld.cs`, `GameSceneDecor.cs`, `GameConfigMigrationTests.cs`, `Docs/*` |
| SPIKE | new `Tests/PlayMode/InstancingSpikePlayTests.cs` only (deleted or kept as a guard after the decision) |
| FIELD | new `Core/WorldHash.cs`, `Core/ResourceMath.cs`, `Planet/ResourceField*.cs`; `Planet/Planet.cs` (EnsureParts hook), `Buildings/Building.cs` (OnEnable clear); new tests `WorldHashTests`, `ResourceMathTests`, `ResourceFieldPlayTests` |
| TOOL | new `Player/PlayerHeldTool.cs`, `Player/GatherTool.cs`; `Player/PistolWeapon.cs`, `Player/PlayerAvatar.cs`, `Player/PlayerInteractor.cs` (shared aim hit), `Buildings/BuildController.cs` (digit routing); new `GatherPlayTests`, `HeldToolPlayTests` |
| EDITOR | `Editor/ArtPrefabs.cs` (player gather-tool socket), `PrefabFactory.cs`, `MaterialFactory.cs` (instancing-ON asset materials), new `Phase5Prefabs.cs` |
| UI | `UI/HudView.cs`, `HudText.cs`, `HudLayout.cs`, `HudHoldBar.cs`; HUD tests |

### 6.5 Step 5 (HQ, HP, repair, player HP)
Order: (1) LEAD skeleton: enum HQ=16, `HitPoints` API on `Building`, `IHealthTarget`, `GameOverReason`, config (`headquarters`, `buildingHealth`, `player` fields, restart grace) in own files, Step 27, catalog slot, `withHeadquarters` flags (OFF in tests); (2) pure `HitPointMath` + tests; (3) HQ agent: HP/`TakeHit`/`Break` funnel, `BuildingService.TryRepair`, `Headquarters`, `StartingBase` through the real API (flag-gated), `PowerNetwork.ObserveSettings` HQ production; (4) PLAYER agent: `PlayerHealth` (explicit `IsDead`), dead flag in `PlayerControlActive`, respawn via `PlaceOnSurface` at HQ + outward offset (footprint + 3 m), 20% loss, R repair driver; (5) LEAD: `EndGame(reason)` + restart grace in `GameManager`; (6) EDITOR: HQ prefab (primitives + colour, one root BoxCollider, `Socket_Power`), player components, scene flag in `BuildScene` + YAML test; (7) UI; (8) test migrations (enumeration pins; Game-scene overrides); (9) gate.

| Agent | Owns (exclusive) |
|---|---|
| LEAD | `GameConfig.cs`, `GameConfigMigrations.cs`, `PrefabCatalog.cs`, `GameManager.cs`, `TestWorld.cs`, `GameConfigMigrationTests.cs`, `Docs/*` |
| HQ | `Buildings/Building.cs`, `BuildingService.cs`, `PowerNetwork.cs`, new `Buildings/Headquarters.cs`, `Buildings/StartingBase.cs`, `Core/HitPointMath.cs`, `Game/IHealthTarget.cs`; new tests `HitPointMathTests`, `BuildingHealthPlayTests`, `HeadquartersPlayTests`, `StartingBasePlayTests` |
| PLAYER | new `Player/PlayerHealth.cs`; `Player/PlayerController.cs`, `PlayerInteractor.cs`, `PlayerCameraRig.cs`; new `PlayerHealthPlayTests` |
| EDITOR | `Editor/ArtPrefabs.cs`, `PrefabFactory.cs`, `MaterialFactory.cs`, `PrototypeBuilder.cs`; `PrototypeBuilder` scene-flag YAML test |
| UI | `UI/HudView.cs`, `HudText.cs`, `HudLayout.cs`, new `UI/HudVitalsPanel.cs`; HUD tests |
| TESTS-ENUM | the nine enumeration/footprint files (section 3) |
| TESTS-SCENE | `DefenseScenarioPlayTests`, `FinalPerformancePlayTests`, `Phase3PerformancePlayTests`, `PerfWorld.cs`, `GameSceneDecor.cs` (override or +1 expectation per test) |

### 6.6 Step 6 (movement)
Order: (1) **COLLIDER** (D8) lands and passes the gate first (small, high silent-failure value); (2) LEAD: `nav` config, Step 28; (3) NAV: pure `SurfaceNav` + EditMode sim of 100 seeded starts, penetration = 0, stuck ratio; (4) MOVER: `Enemy` registry base (movement only, no combat), `SurfaceMover` with sub-steps, obstacle sources (`Building.All` footprints + `ResourceField.QueryObstacles`, interface-stubbed if Step 4 is blocked), `Register` into `gm.Sim`; (5) PlayMode 100 movers + frame time/GC (PERF); (6) gate.

| Agent | Owns (exclusive) |
|---|---|
| LEAD | `GameConfig.cs`, `GameConfigMigrations.cs`, `TestWorld.cs`, `GameConfigMigrationTests.cs`, `Docs/*` |
| COLLIDER | `Player/Hitscan.cs`, `Player/PlayerCameraRig.cs`; tests `PlanetScalePlayTests`, `AsteroidSystemsPlayTests`, `CombatPlayTests`, camera tests (additions only) |
| NAV | new `Core/SurfaceNav.cs`; new `SurfaceNavTests`, `NavSimTests` |
| MOVER | new `Enemies/Enemy.cs`, `Enemies/SurfaceMover.cs`; new `SurfaceMoverPlayTests` |
| PERF | `Tests/PlayMode/PerfWorld.cs` (`PerfEnemies`), new `Phase5NavPerfPlayTests` |

### 6.7 Step 7 (enemies, invasion, priority, radar)
Order: (1) LEAD contracts first: `Core/CombatTarget.cs` (interface + kind enum), `enemy` / `nest` / `invasion` / fx config in own files, `EnemyFirst`, catalog slots, flags OFF in tests, Step 29; (2) DEFENSE green-first refactor (all existing tests pass with Meteor only) -> priority modes + T + Laser/Missile mode -> nuke ship path; ENEMY and INVASION start as soon as the interface compiles; (3) ENEMY: natives (spider/insect melee), nest placement from the seed (min distance from `DropZone` centre), time-ramped spawn, nest destruction reward, drops via `Debris`; (4) INVASION: `InvasionShip` (body-local descent / landing / unload / take-off, closed-form time to touchdown), `InvasionDirector` (15 min natives only, then probability + size curves, body weighted by building count), radar early detection (parallel ship list in `DetectionSystem`, same altitude rule; asteroid case = radars bound to that asteroid), world marker generalised to `CelestialBody`; (5) FX presets (enemy tracer material, death burst, dust) + optional alert audio; (6) EDITOR primitive prefabs; (7) UI: alert on line 1, ship marker pool, priority text, key ints; (8) scene opt-outs; (9) gate.

| Agent | Owns (exclusive) |
|---|---|
| LEAD | `GameConfig.cs`, `GameConfigMigrations.cs`, `PrefabCatalog.cs`, `GameManager.cs`, `TestWorld.cs`, `GameConfigMigrationTests.cs`, `Docs/*` |
| DEFENSE | `Core/CombatTarget.cs` (after LEAD stub), `Core/TargetSelector.cs`, `Core/NukeTargeting.cs`, `Buildings/{Turret,Laser,MissileLauncher,Missile,NukeWarhead}.cs`, `Meteors/Meteor.cs`, `Player/PlayerInteractor.cs`; tests `TargetSelectorTests`, `TurretTargetingPlayTests`, `DefenseBuildPlayTests`, `LaserPlayTests`, `NukeTargetingTests`, `NukeWeaponPlayTests` |
| ENEMY | new `Enemies/*` (Spider/Insect, Robot, Drone, Nest, EnemyDirector); `Meteors/Debris.cs`; new enemy tests |
| INVASION | new `Invasion/*`; `Meteors/DetectionSystem.cs`, `UI/ImpactMarker.cs`, `UI/ImpactMarkerView.cs`, `Buildings/BuildingService.cs` (landed ship blocks placement); new invasion tests |
| FX | `Game/Fx.cs`, new `Game/AlertAudio.cs`, new `Editor/Phase5AudioAssets.cs`; `DefenseEffectsPlayTests` (additions only) |
| EDITOR | new `Editor/Phase5Prefabs.cs`, `PrefabFactory.cs`, `MaterialFactory.cs` |
| UI | `UI/HudView.cs`, `HudText.cs`, `HudLayout.cs`; HUD tests, `DetectionDisplayPlayTests` (additions only) |
| TESTS-SCENE | the 12 Game-scene loaders (one `PrepareScene` call each), `GameSceneDecor.cs`, `DefenseScenarioPlayTests` |

### 6.8 Step 8 (whole-flow validation)
Order: (1) `RunLoop`/`SimHarness` real-loop harness and the bot (acts only through `BuildingService`, `WireService`, `Wallet`, gather, `CollectNearby`); (2) 30-minute table at x64 through the Step 1 driver, one `Metric.Log` line per 5 game minutes; (3) `Phase5PerformancePlayTests` (A/B field ON/OFF, 3 AB/BA/AB pairs, warm-up 90, 360 samples, GC via `PerfCounters`); (4) `Phase5ShowcasePlayTests` + `ShotUtil` (forest + ore, gather, nest + natives, ship landing, defense firing, impact HUD, speed HUD); (5) report (`Docs/Phase5Report.md`: summary, per-step results, numbers, cost table, 정한 방식, blocked, human judgement, new-model list incl. extractor 3x3, screenshot paths, commits).

| Agent | Owns (exclusive) |
|---|---|
| LEAD | `Docs/*`, bug-fix patches found by the run |
| SCENARIO | new `Phase5ScenarioPlayTests.cs`, bot helper |
| PERF | `PerfWorld.cs` additions, new `Phase5PerformancePlayTests.cs` |
| SHOT | new `Phase5ShowcasePlayTests.cs`, new `ShotUtil.cs` |

---

## 7. WHAT NOBODY COULD DETERMINE

No Unity run was possible (read-only task, and the tree was moving); every [V] above is a static read. Items below need an experiment or a human decision. Defaults are chosen so no work is blocked ("가장 단순하게 정하고 '정한 방식'에 기록").

### 7.1 Needs an experiment
| # | Unknown | Why it matters | When / how |
|---|---|---|---|
| E1 | Does `Time.maximumDeltaTime` clamp the scaled or the real delta, and how do `captureDeltaTime` and `timeScale` combine? (D/E/F all marked UNVERIFIED) | moot for correctness under D1; sizes `maxStepsPerFrame` for real hitches | 20-line `[UnityTest]` probe: `timeScale = 64`, `captureDeltaTime = 1/60`, record 5 `Time.deltaTime`; repeat with a > 1/3 s stall |
| E2 | Real driver cost with 5차 systems: A measured 0.28-0.4 ms per sub-step for 60-240 meteors / 40 buildings / 5 asteroids [M Phase2Log]; nobody measured 100 enemies + 50 buildings + field | decides hMax 1/60 vs 1/30, AI stride, `maxStepsPerFrame` | end of Step 6 (100 movers) and Step 8 |
| E3 | `Graphics.RenderMeshInstanced` on URP 17.3 / Iris Xe: instances per call (511/1023), variant stripping in a player build ("Strip Unused"), shadow cost, pickup by RT cameras, `-NoGraphics` behaviour | Step 4 rendering path (A vs merged-mesh fallback D) | Step 4 spike before design freeze |
| E4 | Unity keeps a serialized field's initializer when the key is absent from the old scene YAML (default-on flags); a serialized scalar whose TYPE changes loses its value | D4/D10 avoid the second; the first is assumed | check the first `-Mode build` log and `Game.unity` diff |
| E5 | `ModelCombiner.Bake` on primitive composites (needs readable meshes; editor-time built-ins assumed readable) | draw calls for 100 enemies / HQ | Step 5/7 prefab build |
| E6 | `RaycastNonAlloc` with 64 slots may not return the nearest 64 | only if a dense crowd of colliders lines up on a 400 m pistol ray | re-evaluate in Step 8 with 100 enemies |
| E7 | Release-build gate proof: `unity-run.ps1` has no Standalone compile, Runtime had zero `#if` | "출시 빌드 꺼짐" can only be unit-tested as `DevTools.IsAvailable`; the compile-out needs `PlayerBuildInterface.CompilePlayerScripts` (API behaviour assumed) or an accepted editor-only check | Step 1 gate; report as "not run" if skipped |
| E8 | Korean keyboard layout / IME with the physical keys `[` `]` `;` `'` | the whole key plan relies on physical key codes | human check (Step 1 and Step 2 checklists) |
| E9 | `Physics.SyncTransforms` cost with ~150 colliders under a planet that moves every sub-step at x64 (6 bodies x 64 = 384 syncs per frame, more with enemies) | cost of risk 2 | Step 6 PERF; deferral flag is prepared |
| E10 | Asteroid raids: radar rule "radars bound to that asteroid" is a design, not a measurement; turrets (300 m range) vs a 300 m diameter rock with no line of sight; ship landing clearance on a 942 m circumference | Step 7 scenario on an asteroid | first Step 7 asteroid scenario |
| E11 | Next-wave impact ETA is a LOWER BOUND (size and spawn offset are random draws in `StartWave` [M A]); exact only with a pre-rolled plan (RNG draw order must stay identical) | HUD semantics ("약" label or pre-roll) | decide with the user after seeing it |
| E12 | HUD text fit: invasion alert + dev tag in the 404 px label, two resources in 420 px, menu lines with "나무 N · 광석 M" in 450 px | each step adds a text-fit test; real fonts decide | per step |

### 7.2 Needs the user (defaults in brackets)
1. Time keys while piloting [allowed; ship keeps real time; revisit if disliked] (D18).
2. Meteor vs HQ [keep the destroy rule per spec; P(hit) per meteor at t = 0 is 0.07 / 0.28 / 1.0 % for small / medium / large and falls as the zone grows [M C1]].
3. Player HP regeneration between deaths [none]; invulnerable while riding [yes].
4. Death loss timing and rounding [at death, 20% floor per resource].
5. Repair basis [install cost only, upgrades excluded; HQ basis is a config value].
6. After HQ game over [new systems stop; planet spin and turrets keep today's behaviour].
7. Nuke vs ships [D17: ship counts as `minimumTargets`, takes `nuke.shipDamage`].
8. Line of sight for defenses against ground targets [none].
9. Enemy drops [physical `Debris` + E pickup with merge radius].
10. Trees/rocks block the player [no]; enemies outside the loaded ring ignore trees [yes]; cleared discs stay cleared [yes].
11. Numeric anchors that are all "정한 방식": 1단 install = today's 60 (2단 240, 3단 720), upgrade 60% / 100% of the kind's install cost, start wallet 400 split 150 wood / 250 ore, wave interval 300 s, HQ footprint 5.7 m and HP table (C1 7.1), nest minimum distance from the spawn point, native/invasion ramps (linear nest count, per-interval probability), gather time and yield, regrow times, forest density.
12. Everything on the spec's final checklist (impact HUD clarity, time-scale handling, demolish feel, extractor balance, gather feel, forest/ore distribution, native/invasion frequency and difficulty, alert and landing scene, priority usefulness, HQ/respawn rules, overall fun direction, other bugs).

### 7.3 First actions for the LEAD (in order)
1. (Already done by 17:25: `EffectPreferencesTests` uses `LatestVersion - 21`; add its reason to Phase5Log if not yet written.)
2. Add the registry API (`Register/Unregister(ISimStep, SimPhase)`, `Multiplier`, `EffectiveMultiplier`, `ForceDriver`, `RunFrame`) and the `PlayerInteractor.Demolish*` / `WaveManager` ETA stubs so SIM, HUD and DEMOLISH compile independently.
3. After Step 1 lands: `compile -> build (asset v23, Game.unity diff reviewed) -> edit -> play`, commit `[5차-1단계]`.
4. Before Step 2: remove the old `TestWorld.SpawnExtractor(dir, level)` overload (H14) and decide the `Quote`/`Semicolon` labels in the menu.
5. Keep `Docs/Phase5Log.md` as the single place for "changed test + reason" and "정한 방식"; agents hand over lines, never edit it.

