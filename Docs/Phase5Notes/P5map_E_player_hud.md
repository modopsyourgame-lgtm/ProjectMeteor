# P5 map E - Player, input and HUD (spec steps 1, 4, 5, 7)

Repo-relative paths. Tags: [VERIFIED] = I read those lines. [INFERRED] = deduced / not directly observable. Line numbers are of HEAD 7c5c01f (clean tree).
Baseline after 4차: EditMode 400/400, PlayMode 682/682, GameConfig schemaVersion 22 (Docs/Phase4Log.md:58, Assets/Settings/GameConfig.asset:15).

## TL;DR

1. Input = `IInputSource` (Assets/Scripts/Runtime/Game/GameInput.cs:8-35) + static `GameInput`; exactly two implementers: `DeviceInputSource` (GameInput.cs:94-143) and test `FakeInput` (Assets/Scripts/Tests/PlayMode/TestWorld.cs:10-37). Every new action = interface member + static wrapper + Device mapping + FakeInput property. Batch-mode virtual keyboard does NOT work (Docs/DevNotes.md:226) -> key mappings must be pure functions like `GameInput.NumberFromKeys` (GameInput.cs:53-66) tested in EditMode. Project uses the new Input System only (`activeInputHandler: 1`, ProjectSettings.asset:775).
2. `[` `]` are TODAY build-tool keys 13/14 = WirePoleMk2/Mk3 (GameInput.cs:62-63, BuildController.cs:100/102, HudView.cs:1148-1149, RelayRulesAndTextTests.cs:167-175). Digits are consumed ONLY while the build menu is open (BuildController.cs:84-103). Cheapest conflict-free plan: context-gate - time-scale keys `[ ]` active only when `!build.MenuOpen`, weapon slots 1/2 only when `!build.MenuOpen`, one consumer (BuildController) for digits. No remap, no test churn. Fallback: move poles to `,` `.` (touches 6+ tests).
3. X: `AssistTogglePressed` is read only in `SpaceshipSystem.ReadInput` while piloting (SpaceshipSystem.cs:263-301) -> context-exclusive with walking demolish; add `DemolishHeld` (X isPressed) and gate `!player.IsRiding`. U exists and works with menu closed (BuildController.cs:83). R: `RestartPressed` consumed only in GameOver (GameManager.cs:337-341) -> state-exclusive, but spamming R to repair when HQ dies = instant accidental restart: add separate `RepairPressed` + restart grace delay. T: nuke auto-toggle first, else turret mode (PlayerInteractor.cs:42-45) -> extend for laser/missile; EditMode test pins the 2-cycle (TargetSelectorTests.cs:281-283).
4. There is NO player health / death / respawn. `GameManager.PlayerControlActive` (GameManager.cs:150) is the single choke point read by 6 components -> put the dead flag there. `ShipyardPlayTests.cs:284-286` asserts player/ship have NO `IDamageable`. `PistolWeapon.Fire` damages any `IDamageable` on the hit collider (PistolWeapon.cs:56-57): if `Building` becomes `IDamageable` the pistol hurts own base (friendly fire) -> use a separate interface for structures/player or a faction filter.
5. Aim: `PlayerInteractor.AimedBuilding` = `Hitscan.Cast` nearest collider within `player.interactRange` 14 m, `GetComponentInParent<Building>()` (PlayerInteractor.cs:33,89-93). GPU-instanced trees/ores have no colliders -> gather/aim needs an analytic resource ray query (area D) compared against the Hitscan distance. `PlayerController.ResolveObstacles` collides ONLY with `Building` colliders (PlayerController.cs:402).
6. Time: `SettingsMenu` saves `Time.timeScale`, sets 0, restores (SettingsMenu.cs:44-45,55), asserted by SettingsMenuPlayTests.cs:34,44 -> a time-scale controller must write `Time.timeScale` only on key events and ignore keys while `ModalOpen`. `Maximum Allowed Timestep` 0.333 (ProjectSettings/TimeManager.asset:12) caps effective speed ~20x at 60 fps [INFERRED]. `PlayerController.Update` clamps dt to 0.05 (PlayerController.cs:278) so the player falls behind the world at high scale -> sub-step. Hold timers (demolish/gather) should use scaled `Time.deltaTime`.
7. HUD is built in code inside `HudView.BuildUi` (HudView.cs:212-310); tests add only a bare `HudView` -> every new element must be created there. Geometry = `HudLayout` UiBox constants + `HudLayout.Panels()` (HudLayout.cs:214-229); EditMode asserts overlap/inside at 6 resolutions and `Panels().Count == 11` (HudLayoutTests.cs:143).
8. The right column vertical budget is exhausted: Status worst-case bottom 440 < Target(large) top 446 (HudLayoutTests.cs:311-314), Target bottom 634 < ShipPanel top 654. One extra row in Status, TopRight or Target forces `HudConfig.ShieldListLimit` 5 -> 4 (GameConfig.cs:658; HudLayoutTests.cs:198-215), two rows -> 3. Recommended placements that cost nothing: invasion alert = TopRight line 2; aimed HP = inline in Target title line + 6px bar in the panel's bottom margin; new panels Vitals (bottom-left above BottomLeft), Speed (right of BottomLeft), HoldBar (under crosshair, <=80px wide).
9. Zero-GC convention: every HUD string is rebuilt only when an integer key changes (HudView.cs:20-21; HudText pure functions; HudTargetKey for the Target panel; int[] keys for the menu). HudAllocationPlayTests measures 0 bytes/1000 refreshes in ~8 states with counters (`MenuWriteCount`, `TargetRebuildCount`, `Status.TextWriteCount`). New elements need the same: pure `HudText.*` + int key + write counter + a test.
10. Notifications = ONE last-wins toast line (`GameManager.Toast`, GameManager.cs:377-381, bottom-center 900x44); no feed. `PowerNetwork` refund callback toasts per wire (GameManager.cs:186-190) -> demolish with 3 wires overwrites the summary. Design a single composed message or a tiny ring-buffer feed.
11. Build menu 15 tools = 634 px (HudLayout.cs:91,100,103,106); 17 tools = 698 px (y 191..889 at 1080p, still clear of BottomLeft 1004). Two-resource costs lengthen lines (menu text width 450) and `menuKey` needs 2 ints per tool (`MenuKeyCosts + MenuToolCount`, HudView.cs:72-78). Tests pin 15/634/930 and the key/name arrays (HudLayoutTests.cs:267-290,331; HudStatusPlayTests.cs:944-948).
12. Weapon slots: add a held-tool abstraction (`HeldTool {Pistol=1, Gather=2}`); `PistolWeapon.Update` must gate on it but `Fire(Ray)` stays directly callable (CombatPlayTests, PlayerAvatarPlayTests call it). `PlayerAvatar` hard-codes pistol socket logic (PlayerAvatar.cs:27-29,158-166,195-202) -> generalise; instantiate the gather tool AFTER `CollectBodyRenderers` so the 1st-person ShadowsOnly mode does not hide it (PlayerAvatar.cs:113-122).
13. Death/respawn: explicit bool state (DevNotes.md:213 lesson), hook = `PlayerControlActive`, teleport via existing `PlayerController.PlaceOnSurface(CelestialBody, Vector3)` (PlayerController.cs:175), spawn offset OUTSIDE the HQ footprint (player capsule placed inside a Building collider is pushed out/up by `ComputePenetration`, PlayerController.cs:404-419). `GameOver` text/cause must distinguish planet vs HQ (HudView.cs:1259-1263).
14. Test driving: pressed flags in FakeInput are level-triggered (caller clears them, TestWorld.cs:9); holds = leave a `*Held` true across `yield return null` with `Time.captureDeltaTime` fixed (pattern: CursorLockPlayTests.cs:37, ShipyardPlayTests.cs:266) or call a pure `Step(dt, held, ...)`; `TestWorld.Create` resets input -> set `GameInput.Source` AFTER Create (DevNotes.md:222); `TestWorld.SpawnPlayer` is not `gm.Player` (HUD reads `gm.Player`).
15. Touching `Building.SetHighlight(null)` clears ALL MaterialPropertyBlocks of the building (Building.cs:198) - it would wipe an emission-brightness level block (extractor tiers, spec step 2) and the ShieldGenerator dome block; do not use it as demolish/hover feedback without a save/restore.

## 1. Inventory

### Runtime - Player (Assets/Scripts/Runtime/Player)
| File | Lines | Role |
|---|---|---|
| PlayerController.cs | 426 | kinematic spherical walker; `Step(dt, move, jump, yaw)`; ride API; building push-out; no health |
| PlayerCameraRig.cs | 140 | 1st/3rd person (V), pitch, `AimRay`, `Place(dt)` in LateUpdate |
| PlayerInteractor.cs | 138 | per-frame `AimedBuilding`, E (ship/pickup), T (nuke auto / turret mode), `CollectNearby` |
| PistolWeapon.cs | 67 | hold-LMB hitscan; `Fire(Ray)`; `TracerStart` |
| Hitscan.cs | 49 | nearest-collider ray; big-sphere double correction |
| PlayerAvatar.cs | 204 | Humanoid pose, pistol attach to right hand, 1st-person pistol placement, body shadows-only |

### Runtime - Input / game flow
| File | Lines | Role |
|---|---|---|
| Game/GameInput.cs | 144 | `IInputSource`, `GameInput`, `DeviceInputSource`, `NumberFromKeys` |
| Game/GameManager.cs | 389 | `PlayerControlActive`/`InputLive`/`ModalOpen`, GameOver, cursor lock, Toast, Restart, SpawnPlayer |
| UI/SettingsMenu.cs | 133 | F10 modal: timeScale 0, cursor unlock, own canvas (order 200) + EventSystem |
| Buildings/BuildController.cs | 503 | B menu, digits/wheel tools, LMB/RMB, wire tool, U upgrade |
| Spaceship/SpaceshipSystem.cs | 377 | ship input (X/H/Q/E/Ctrl/Shift/Space), E board/disembark |
| Buildings/Building.cs | 203 | `Break`, `Dismantle`, `SetHighlight`; NO health |
| Game/IDamageable.cs | 9 | `IsAlive`, `TakeDamage(float)`; only `Meteor` implements |
| Game/Wallet.cs | 35 | single int `Amount` |

### Runtime - HUD (Assets/Scripts/Runtime/UI)
| File | Lines | Role |
|---|---|---|
| HudView.cs | 1270 | code-built canvas; TopLeft/TopCenter/TopRight/BottomLeft/Crosshair/Target/Prompt/Toast/BuildMenu/GameOver + markers; exec order 30 |
| HudLayout.cs | 243 | `UiBox`, panel constants, `Panels()`, `CanvasSize`, `Overlaps`, `Inside` |
| HudStatusPanel.cs | 362 | plain class: Status rows (location, zone, detection, shields), int keys, width fit |
| HudShipPanel.cs | 255 | plain class: ship instruments (bottom-right, piloting only) |
| HudText.cs | 326 | pure Korean strings from integer inputs |
| HudTargetKey.cs | 87 | char-buffer key for the Target panel |
| HudMarkerLayout.cs | 74 | marker avoidance of panels |
| HudCanvasScaler.cs | 33 | CanvasScaler: match=1 when wider than 16:9 |
| UiKit.cs | 78 | `Rect/Panel/Label/Hex`, colors |
| ImpactMarker(+View).cs | 78/89 | WORLD-space predicted-impact ring+pillar, pooled, `DetectionSystem.CopySoonest` |
| EffectPreferences.cs | 40 | PlayerPrefs for flash/shake |
| Config/GameConfig.cs | 679 | `PlayerConfig` 108, `PistolConfig` 131, `AvatarConfig` 534, `EconomyConfig` 607, `HudConfig` 652 |
| Config/PrefabCatalog.cs | 117 | prefab slots (playerPrefab:13) |

### Editor / tests that matter here
Editor: ArtPrefabs.cs:477-517 (`BuildPlayer`), PrefabFactory.cs:19 (player prefab save), GameConfigMigrations.cs (22 steps, 173-196 append pattern), PrototypeBuilder.cs:221-222 (HUD GameObject `hudGo.AddComponent<HudView>()`).
Tests (EditMode): HudLayoutTests, HudMarkerLayoutTests, HudStatusTextTests, HudShipTextTests, HudTargetKeyTests, RelayRulesAndTextTests (NumberFromKeys), BuildToolEnumTests, CursorUnlockRuleTests, DefenseFacilityTextTests, TargetSelectorTests, ArtPrefabTests (player prefab).
Tests (PlayMode): HudLayoutPlayTests, HudAllocationPlayTests, HudStatusPlayTests, HudTargetCachePlayTests, HudShipPanelPlayTests, SettingsMenuPlayTests, CursorLockPlayTests, PlayerPlayTests, PlayerAvatarPlayTests, CombatPlayTests, BuildPlayTests, WireToolPlayTests, ShipyardPlayTests, TurretTargetingPlayTests, NukeInteractionPlayTests, TestWorld.cs (FakeInput, FakeCursor, TestWorld).

## 2. Key APIs (exact signatures)

### Input
```csharp
// GameInput.cs:8-35
public interface IInputSource {
  Vector2 Move; Vector2 Look; bool JumpPressed; bool FirePressed; bool FireHeld; bool CancelPressed;
  bool InteractPressed; bool CameraTogglePressed; bool BuildMenuPressed; bool UpgradePressed;
  bool TargetModePressed; bool RestartPressed; bool UnlockCursorPressed; bool SettingsPressed;
  int NumberPressed; float Scroll;
  bool AscendHeld; bool DescendHeld; bool BoostHeld; bool RollLeftHeld; bool RollRightHeld;
  bool AssistTogglePressed; bool LevelTogglePressed; }            // all { get; }
public static class GameInput { static IInputSource Source {get;set;}  static void ResetToDevice();
  public static int NumberFromKeys(Func<Key,bool> pressedThisFrame);  // Digit1-9 ->1-9, Digit0->10, Minus->11, Equals->12, LeftBracket->13, RightBracket->14, N->15, else 0 (GameInput.cs:53-66)
  /* + one static forwarding property per member */ }
sealed class DeviceInputSource : IInputSource   // GameInput.cs:94-143, keyboard/mouse null-safe
// FakeInput (TestWorld.cs:10-37): same members as { get; set; } auto-properties. Pressed flags are level, caller clears them.
```
### Player
```csharp
public sealed class PlayerController : MonoBehaviour {
  public bool IsGrounded {get;} public bool IsRiding => riding; public Vector3 Up; public Vector3 Velocity;
  public CelestialBody CurrentBody; public float Altitude;
  public void PlaceOnSurface(Vector3 direction);                              // :167 default body = gm.Planet
  public void PlaceOnSurface(CelestialBody target, Vector3 direction);        // :175 direction = world, centre->point
  public void EnterBody(CelestialBody target, Vector3 localDirection);        // :198
  public void EnterBody(CelestialBody target, Vector3 localDirection, float altitude, Vector3 worldFacing); // :207
  public void BeginRide(); public void RideTo(Vector3 worldPosition, Quaternion worldRotation);
  public void EndRide(CelestialBody target, Vector3 localDirection, float altitude = 0f, Vector3? worldFacing = null);
  public void Step(float dt, Vector2 move, bool jump, float yawDeltaDeg);     // :284 x = right(D), y = forward(W)
}
public sealed class PlayerCameraRig : MonoBehaviour { CameraMode Mode; float Pitch; float Blend; Camera Cam; bool IsThirdPerson; PlayerAvatar Avatar;
  void Toggle(); void SetMode(CameraMode); void SetPitch(float degrees); void Place(float dt); Ray AimRay {get;} }
public sealed class PlayerInteractor : MonoBehaviour { public Building AimedBuilding {get; private set;}  // test uses reflection on this setter (HudTargetCachePlayTests.cs:17)
  int NearbyDebrisCount, NearbyDebrisAmount; bool TryUseSpaceship(); bool CycleAimedTurretMode(); bool ToggleAimedNukeAutomatic();
  int CollectNearby(); static string TargetModeToast(TurretTargetMode mode); }
public sealed class PistolWeapon : MonoBehaviour { int ShotsFired; bool Fire(Ray ray); Vector3 TracerStart(Ray ray); [SerializeField] Transform muzzle; }
public static class Hitscan { public static bool Cast(Ray ray, float range, Transform ignoreRoot, out RaycastHit best); }
public sealed class PlayerAvatar : MonoBehaviour { IsThirdPerson, BodyVisible, BodyRenderers, Animator, Avatar, Pistol, PistolGrip, PistolMuzzle, RightHand, Left/RightUpper/LowerArm, PalmPosition,
  BonesChangedByPose; void ApplyAttentionPose(); void Apply(bool thirdPersonView, Transform cameraTransform); }
```
### Build / game flow
```csharp
public enum BuildTool { None, Extractor, Turret, Wire, MissileLauncher, Laser, ShieldGenerator, Radar, Pylon, LaunchPad, Transmitter, Receiver, WirePoleMk1, WirePoleMk2, WirePoleMk3, NukeSilo } // BuildController.cs:6
public sealed class BuildController { bool MenuOpen; BuildTool Tool; bool BlocksFire => MenuOpen && Tool != BuildTool.None;  // :35
  void OpenMenu(); void CloseMenu(); void SelectTool(BuildTool); bool TryUpgradeAimed(); bool TryPlaceCurrent();
  static bool TryKindOf(BuildTool, out BuildingKind); static string Describe(PlaceResult); }
public sealed class GameManager { bool PlayerControlActive => InputLive && !ModalOpen;                       // :150
  bool InputLive => State==Playing && (!lockCursor || cursorControl.LockState==Locked) && Time.frameCount != cursorLockFrame; // :136
  bool ModalOpen {get;set;}; GameState State; event Action<GameState> StateChanged; void Toast(string); string ToastText; bool ToastVisible; void Restart();
  void LockCursor(); void UnlockCursor(); ICursorControl CursorControl; bool CursorLockEnabled; SettingsMenu Settings; PlayerController Player; GameStats Stats;
  static bool ShouldUnlockCursor(bool unlockPressed, bool modalOpen);
  static GameManager CreateForTests(GameConfig, PrefabCatalog, bool withWaves=false, bool withPlayer=false, bool withAsteroids=false); }
public sealed class SettingsMenu { bool HandleInput(); void Open(); void Close(); bool IsOpen; EffectPreferences Preferences; Canvas Canvas; }
public sealed class Wallet { int Amount; event Action<int> Changed; bool CanAfford(int); void Add(int); bool TrySpend(int); }   // Wallet.cs
public interface IDamageable { bool IsAlive {get;} void TakeDamage(float amount); }                         // only Meteor
```
### HUD
```csharp
public readonly struct UiBox { Anchor, Pivot, Position, Size; UiBox(ax, ay, px, py, x, y, w, h); UiBox WithSize(Vector2); Rect ToRect(Vector2 canvas); }   // HudLayout.cs:11-35 (y up, rect origin top-left)
HudLayout.TopLeft(0,1,0,1,24,-24,460,124) TopCenter(.5,1,.5,1,0,-24,640,92) TopRight(1,1,1,1,-24,-24,430,92) BottomLeft(0,0,0,0,24,24,330,52) Crosshair(.5,.5,.5,.5,0,0,32,32)
HudLayout.Prompt(.5,0,.5,0,0,150,900,40) Toast(.5,0,.5,0,0,200,900,44) Target(size)=(.5,.5,0,.5,46,0,size) TargetSize 470x160 TargetSizeLarge 540x188
HudLayout.BuildMenuToolCount=15; BuildMenuRowHeight=32; BuildMenuFrameHeight=154; BuildMenuHeight(int tools)=154+32*tools; BuildMenu(0,.5,0,.5,24,0,480,634)
HudLayout.Status(HudConfig hud,int rows[,float width]); StatusFixedRows=3; StatusMaxRows(hud)=3+1+ShieldListLines+1; ShipPanel(hud,rows[,width]); CanvasSize(w,h); MatchForScreen(w,h)
HudLayout.Panels(Vector2 canvas, HudConfig hud) -> List<NamedRect> (11 entries); Overlaps(Rect,Rect); Inside(Rect, Vector2 canvas)
UiKit.Rect(Transform parent,string name,Vector2 anchor,Vector2 pivot,Vector2 pos,Vector2 size); UiKit.Panel(parent,name,anchor,pivot,pos,size,Color) / Panel(parent,name,UiBox,Color)
UiKit.Label(Transform parent,string name,int fontSize,TextAnchor align,Color color,float x,float y,float w,float h)  // legacy UI.Text, top-left origin, Overflow wrap modes, richText on
UiKit.PanelColor/Accent/TextMain/Warn/Good/Dim; UiKit.Hex(Color)
HudText.Tenths(float)->int (0.1 s round); Meters(double); Whole(float); MinutesSeconds(int); Location(string); DropZone(..); Detection(int,int); ShipSpeed(int); WireUsage(int,int)
HudTargetKey: Begin(); Add(bool|int|float,fmt|double,fmt|string); bool Changed(); Invalidate()
HudView (public for tests): RefreshNow(); RefreshMarkersNow(); AttachToCamera(Camera); Canvas; Status; ShipPanel; ShipPanelShown; PromptContent; MenuContent; MenuWriteCount;
  TargetRebuildCount; LegacyTargetRefresh; DetectionMarker{Count,Meteor,Shown,Label,Viewport,ProjectedViewport,Bounds,LeaderShown,LeaderEndViewport}; static text helpers (RadarZoneText, ExtractorOutputText, TurretTargetModeText, MenuFooter, MenuSelectHint, ...)
```
### Config (relevant existing fields)
`PlayerConfig` (GameConfig.cs:108-128): height 1.8, radius 0.4, eyeHeight 1.65, moveSpeed 8, groundAcceleration 60, airAcceleration 12, jumpHeight 2, mouseSensitivity 0.1, pitchLimit 85, fov 80/70, 3rd-person distance 5.5 / height 0.5 / shoulder 0.6, cameraBlendSeconds 0.2, cameraCollisionRadius 0.25, interactRange 14, pickupRadius 5. NO health/respawn/gather fields.
`PistolConfig` (131-136): damage 10, fireRate 5/s, range 400. `AvatarConfig` (534-540): armSpreadDegrees 10, firstPersonPistol Right 0.18 / Down 0.15 / Forward 0.6. `EconomyConfig.startingResources` 400 (607-610). `FxConfig.toastSeconds` 2.5 (GameConfig.cs:637). `HudConfig.ShieldListLimit` 5, `shieldListMaxLines` 4 (asset line 373).

## 3. Control / data flow

### Per-frame order (DefaultExecutionOrder) [VERIFIED DevNotes.md:95-121 + code attributes]
-200 `GameManager.Update` (AdvancePlayTime(Time.deltaTime) :334 -> `Settings.HandleInput()` :335 -> GameOver R :337-341 -> Esc unlock / click relock :343-351); -100 Planet; -50 Asteroid; -40 `SpaceshipSystem.Update` (ship input, disembark E); 0 (UNDEFINED relative order) PlayerController.Update, PlayerInteractor.Update, BuildController.Update, PistolWeapon.Update, PlayerCameraRig.Update, Meteor, WaveManager; 5 Detection; 10 defenses; 30 `HudView.Update` -> `RefreshNow`; LateUpdate: -40 SpaceshipSystem camera, 0 PlayerCameraRig.Place (camera pose), 30 HudView markers.
Consequence: `AimedBuilding`/`AimRay` in Update use the camera pose of the PREVIOUS frame's LateUpdate (PlayerCameraRig.cs:71-74); tests need two frames (`yield return null` x2) before `AimedBuilding` is valid (BuildPlayTests.cs:316-317).

### Input flow (who reads what, with gating)
- `gm.PlayerControlActive` gates: PlayerController.Update (:272, only input is zeroed; gravity/Step still runs), PlayerCameraRig.Update (:65), PistolWeapon.Update (:30), PlayerInteractor.Update (:37,:42 plus `!riding`), BuildController.Update (:71, also hides preview), SpaceshipSystem.Update (:263 `live`).
- `player.IsRiding` gates: PlayerController.Update (:267), PistolWeapon (:31), PlayerInteractor (:36), BuildController (:71). While riding the CameraRig component is disabled by SpaceshipSystem (SpaceshipSystem.cs:187).
- LMB: `FirePressed` -> BuildController placement/wire clicks (:200,:259,:275) and cursor relock in GameManager (:348, ignores the lock click frame via `cursorLockFrame` :367); `FireHeld` -> PistolWeapon (:34) unless `build.BlocksFire` (:32).
- Digits/wheel only inside `if (!MenuOpen) return;` (BuildController.cs:84).

### Game flow UI
Playing -> (planet life 0) `OnPlanetDied` -> `State=GameOver`, `Waves.Running=false`, `Ships.Cancel()`, `UnlockCursor()`, `StateChanged` (GameManager.cs:322-330). `HudView.RefreshGameOver` shows the 4000x4000 overlay with "GAME OVER / 행성이 파괴되었습니다 / 웨이브 N / 격추 · 지표 충돌 · 파괴된 시설 / [R] 다시 시작" (HudView.cs:1242-1264); key = (wave, shot, impacts, destroyed). `GameManager.Update` GameOver branch: `if (GameInput.RestartPressed) Restart();` -> `SceneManager.LoadScene(active scene)` (:337-341, :383-387). Pause = only F10 settings (`Time.timeScale=0`, `ModalOpen=true`, cursor unlock, build menu closed: SettingsMenu.cs:40-51). Esc only unlocks the cursor and does NOT stop time (GameManager.cs:343-351).

### HUD refresh flow
`HudView.Update` -> `RefreshNow()` (HudView.cs:323-345): caches `build/interactor/rig` from `gm.Player` once non-null -> `RefreshTopBars` (wallet :380-384, power :386-395, life :397-408, wave :410-421, camera :423-434) -> `status.Refresh(ship)` -> `RefreshTarget(piloting)` (:437-585, cache via `HudTargetKey`) -> `RefreshPrompts` (:1012-1065) -> `RefreshMenu` (:1067-1153) -> `shipPanel.Refresh(ship)` -> `RefreshGameOver`. `LateUpdate` -> `RefreshMarkersNow` (:365-369).

## 4. Invariants & pitfalls

P1 [VERIFIED] Digits mean build tools while the menu is open, nothing otherwise (BuildController.cs:84-103). Weapon-slot digits therefore need the same single consumer to avoid same-frame ordering hazards (order 0 components have undefined relative order).
P2 [VERIFIED] `NumberFromKeys` precedence: digits 1-9 first, then 0, -, =, [, ], N (GameInput.cs:55-65) and `RelayRulesAndTextTests` asserts each pair (:170-175). Do not change the order casually.
P3 [VERIFIED] `Building` has no HP; `IDamageable` is implemented only by `Meteor` (Meteor.cs:42). `PistolWeapon.Fire` -> `GetComponentInParent<IDamageable>()` (:56). Turret/Laser/Missile also call `TakeDamage` on their meteor target (Turret.cs:144, Laser.cs:138, Missile.cs:151).
P4 [VERIFIED] `ShipyardPlayTests.NothingCanDamageTheRiderOrTheShip_...` (:280-302) asserts `player.GetComponent<IDamageable>()` and children are null and the ship has no colliders/IDamageable. Updating it is allowed (rule change) but must be logged in Docs/Phase5Log.md; a player type that is not `IDamageable` keeps it green.
P5 [VERIFIED] The wallet refund callback toasts on every wire removal (GameManager.cs:186-190); `Toast` overwrites (:377-381). Demolish -> N toasts in one frame, last wins.
P6 [VERIFIED] `Building.SetHighlight(null)` calls `SetPropertyBlock(null)` on every child renderer (Building.cs:198) - also wipes `ShieldGenerator`'s dome block (ShieldGenerator.cs:145,209) and would wipe extractor level-emission blocks.
P7 [VERIFIED] `PlayerController.ResolveObstacles` skips colliders without a `Building` parent (PlayerController.cs:402). Trees/ores/enemies never push the player today. A player capsule overlapping a Building collider is pushed along the shortest `ComputePenetration` direction, up to 3 iterations (:388-422): spawning inside the HQ footprint can put the player on the roof ("supported", :410-412).
P8 [VERIFIED] `PlayerController.Update` calls `Step(Mathf.Min(Time.deltaTime, 0.05f), ...)` (:278) and `SpaceshipSystem` clamps at 0.3 (SpaceshipSystem.cs:20,267); the world uses raw `Time.deltaTime` (e.g. GameManager.cs:334, Debris.cs:89, WaveManager.cs:49). At the capped 0.333 s world step the player advances only 0.05 s per frame, i.e. up to ~6.7x slower than the world, and the gap starts as soon as scaled dt > 0.05 (>=3x at 60 fps) [INFERRED from clamp + max timestep].
P9 [VERIFIED] `SettingsMenu.Open` stores `previousTimeScale` and `Close` restores it (SettingsMenu.cs:44,55); `OnDestroy` also closes (:131). SettingsMenuPlayTests asserts `Time.timeScale==0` open and `==savedScale` after (:34,:44,:75). A controller that re-applies its multiplier every frame would break the pause.
P10 [INFERRED] Unity clamps the scaled frame time to `Maximum Allowed Timestep` (0.33333334, TimeManager.asset:12): at 60 fps, 64x gives dt 0.333 (not 1.07) -> effective ~20x. Area A should confirm; HUD should show requested multiplier (optionally measured).
P11 [VERIFIED] HUD canvas: ScreenSpaceOverlay order 10, `HudCanvasScaler` ref 1920x1080 (HudView.cs:214-222); wider than 16:9 uses match=1 (HudLayout.cs:64-68) so 21:9 canvases are 1080 high. All raycastTargets false -> no EventSystem needed by the HUD; only SettingsMenu creates one (SettingsMenu.cs:105-111).
P12 [VERIFIED] Right-column budget (1080p): TopRight y24-116, Status y124 + 16 + 30*rows (10 rows = 440), Target(large 188) y446-634 centred on 540, ShipPanel top 654 (HudLayoutTests.cs:311-318,371). `ShieldListLimit` is derived from this (HudLayoutTests.cs:198-215) and `HudConfig.ShieldListLines` clamps to it (GameConfig.cs:677).
P13 [VERIFIED] Exact-text assertions that break when Target text gains HP: HudStatusPlayTests.cs:910 (LaunchPad `"<b>우주선 건조소</b>  /  소비전력 없음\n" + WireUsage`), :887-894 (name contains, panel size == TargetSize/TargetSizeLarge, text height fits).
P14 [VERIFIED] `HudTargetCachePlayTests` (a) reflects `PlayerInteractor.AimedBuilding` setter (:17,:48-52) - keep the name/type; (b) iterates ALL `BuildingKind` values spawning each at `Vector3.up` and wiring to a helper (:84-97); (c) compares cached text to the `LegacyTargetRefresh` path (:63-78): HP text must be in the shared body, key must include the HP ints.
P15 [VERIFIED] Perf tests are mostly METRIC-only (FinalPerformancePlayTests has no Assert.Less/LessOrEqual) but three HUD-relevant hard checks exist: (a) HudAllocationPlayTests = 0 bytes per 1000 refreshes; (b) Phase3PerformancePlayTests.cs:403-412 - in the static load world (aimed Extractor Lv5, HUD markers active) the cached Target panel must rebuild 0 times over the sample window and the legacy path (`LegacyTargetRefresh`) must rebuild every frame (`TargetRebuilds >= Samples`), plus legacy/cached runs must end at the same camera/meteor/ship positions within 0.03 m (:422-436); (c) PlanetPerformancePlayTests.cs:360 mean frame < 50 ms. Anything per-frame-variable added to the Target key (e.g. an animated HP value) breaks (b). PerfWorld/Phase3 use `Extractor` Lv5 (removed by spec step 2) - owner: areas B/F.
P16 [VERIFIED] Tests that tick time in PlayMode must restore globals: `Time.captureDeltaTime = 0f` in TearDown (HudLayoutPlayTests.cs:39, CursorLockPlayTests.cs:23) and `Time.timeScale` (SettingsMenuPlayTests.cs:16-22). `WaitForSeconds` uses SCALED time (PlayerPlayTests.cs:223) -> never leave a dev time scale set. `WaitForEndOfFrame` hangs in batch mode (DevNotes.md:187).
P17 [VERIFIED] Prefab-attached MonoBehaviours must live in a file named after the class (DevNotes.md:184). New Player-prefab components (`PlayerHealth`, `GatherTool`, ...) need `ArtPrefabs.BuildPlayer` edits + `-Mode build` + committing `Assets/Prefabs/Player.prefab`; EditMode `ArtPrefabTests.ThePlayerPrefab_...` (:257-295) requires `Model`, `PlayerAvatar` fields, `PistolWeapon.muzzle`, a CapsuleCollider - extra children/components are fine.
P18 [VERIFIED] `PlayerAvatar.CollectBodyRenderers` gathers all renderers under `bodyRoot` except the pistol subtree (PlayerAvatar.cs:113-122); the right hand is under `bodyRoot`, so anything attached to the hand before collection is flipped to ShadowsOnly in 1st person (`SetBodyMode`, :178-192).
P19 [VERIFIED] Esc is not a pause; with live enemies an unlocked cursor leaves the player exposed (GameManager.cs:343-351; HudView.PausedPromptText :37,1018-1021).
P20 [VERIFIED] GameOver restart is instantaneous on the first `RestartPressed` frame (GameManager.cs:337-341); no delay, no confirmation.
P21 [VERIFIED] HUD markers are pooled for `Meteor` only (HudView.cs:104-115, 812-902); a second pool/class is needed for invasion ships; `markerPanels` (HudView.cs:294-298) lists panels that markers avoid - add new panels there.
P22 [VERIFIED] `HudLayoutTests` pins many literals tied to TopRight height 92 (:88, :123-124), TopLeft 124 (:58), menu 634/930/15 (:71-76,:267-290,:331), panels count 11 (:143), target 446/634, status 440 (:311-314), ship 654 (:371); HudStatusPlayTests.cs:1012 uses `-(24+92+gap)`.
P23 [VERIFIED] `Wallet.Add/TrySpend/CanAfford` take one int (Wallet.cs:17-33); HUD caches `lastWallet` int (HudView.cs:57,380-384); menu key holds one cost int per tool (HudView.cs:1097-1103).
P24 [VERIFIED] DeviceInputSource reads `Keyboard.current[Key]` through a cached `Func<Key,bool>` to avoid delegate allocation (GameInput.cs:124-132): reuse that pattern for any new key-set mapping.
P25 [VERIFIED] `HudText.Tenths` / `Meters` cast a double to int with no clamp (HudText.cs:30-33,38-41): +infinity / NaN / huge inputs overflow. The new impact countdown will see +infinity (meteor `fallSpeed` 0 -> `SecondsToImpact` = +inf, TargetSelector.cs:45-51) and tests set `fallSpeed = 0` / 0.001 (HudTargetCachePlayTests.cs:29, HudAllocationPlayTests.cs:45). Use the clamping pattern of `HudText.Whole` (HudText.cs:130-135) and the "-" convention of `DetectedMeteorLabel` (HudView.cs:802-808).
P26 [VERIFIED] HUD refreshers run in worlds with no player, no HQ, no ship (`TestWorld.Create()` default; `HudView.RefreshNow` null-checks `gm.Player`, HudView.cs:326-331). Tests count `Building.All` exactly (BuildPlayTests.cs:132,202), so an HQ that auto-spawns in every `GameManager.Awake` would break dozens of tests - spawn it only in the real game / on request (area C1) and keep every new HUD refresher null-safe (`gm.Headquarters`, `PlayerHealth`).

## 5. Tests touching this area (file -> asserted -> effect of the 5차 change)

EditMode
| Test | What it asserts | 5차 impact |
|---|---|---|
| RelayRulesAndTextTests.cs:147-177 `TheNumberKeys_Map...` | NumberFromKeys: 1-9, 0->10, -->11, =->12, `[`->13, `]`->14, tie order | unchanged if `[ ]` stay tool keys (recommended); else update lines 167-175 + Metric line |
| NukeTargetingTests.cs:37 | `NumberFromKeys(N)==15`; TryKindOf(NukeSilo) | keep N=15 |
| BuildToolEnumTests.cs:12-35 | `BuildTool` count 16, `BuildingKind` count 14, pole values 12-14, NukeSilo=13 | counts change with new kinds/tools (extractor tiers, HQ); append, never renumber |
| DefenseFacilityTextTests.cs:75-101 | BuildTool 0-6 numbers | unaffected |
| HudLayoutTests.cs (473) | see P22; 6 resolutions; ShieldListLimit derivation; BuildMenu 15/634/930 | update for new panels (`Panels` count), 17 tools (698, needed 994), any TopRight/Status/Target change |
| HudMarkerLayoutTests.cs:30-49 | markers avoid ALL `Panels()` at 4 resolutions | more panels shrink free area; still passes if panels small |
| HudStatusTextTests.cs:55-66 | `HudText.Tenths` rounding | keep `Tenths`; add new HudText tests (impact countdown, speed, resources, vitals) |
| TargetSelectorTests.cs:269-286 | `Label/Next` 2-cycle, toast/panel texts "운석" | T priority (3 modes) changes cycle + texts (area C2) |
| CursorUnlockRuleTests.cs | `ShouldUnlockCursor` 4 combos | unchanged |
| ArtPrefabTests.cs:257-295 | Player prefab structure | additive changes OK |
| GameConfigMigrationTests.cs | each step; asset YAML has Latest | new player/hud fields need migration step(s) + asset rebuilt |

PlayMode
| Test | What it asserts | 5차 impact |
|---|---|---|
| HudLayoutPlayTests.cs:185,211,302,385 | panel names list, `rects[3]`=Status, text fits Target/Menu (:242-246), no overlap at 6 resolutions, ship-piloting state | add new panels to lists/asserts; index-based `rects[3]` fragile |
| HudAllocationPlayTests.cs | 0 bytes steady state x ~8 states; menu text lines `"> [2]"`,`"> [8]"`, `LineWith("[[]")`, costs via `cost.pylonCost` (:285-331) | new elements need keys; menu text/cost semantic changes (two resources) require rewrites |
| HudStatusPlayTests.cs:848-913 | Target panel text per BuildingKind incl. exact LaunchPad text, panel sizes | HP in text -> update; :929-992 menu 15 lines keys/names/costs; :995-1024 Status y = -(24+92+gap) |
| HudTargetCachePlayTests.cs | see P14 | HQ/new kinds covered by loop; HP key required |
| HudShipPanelPlayTests.cs / HudShipTextTests | ship instruments | unaffected unless X label changes (HudText.cs:228 "[X]") |
| SettingsMenuPlayTests.cs:24-48,67-76 | timeScale 0/restore, cursor, ModalOpen | time-scale controller must not break (P9) |
| CursorLockPlayTests.cs:28-85 | Esc/ModalOpen/FakeCursor | unchanged unless dead state added to PlayerControlActive (test asserts PlayerControlActive true when unlocked & not modal: keep) |
| PlayerPlayTests.cs | Step-driven walking/jump/gravity/spin/building block; V toggle; mouse look via FakeInput.Look | unchanged unless Step signature/sub-stepping changes (keep `Step(dt, move, jump, yaw)`) |
| PlayerAvatarPlayTests.cs:119-172,195-218 | pistol parented to right hand, grip/muzzle placement, tracer at Socket_Muzzle in 1st/3rd person | default held tool must stay Pistol |
| CombatPlayTests.cs:19-75 | `PistolWeapon.Fire(Ray)` damage counts vs meteor | `Fire` must not depend on selected slot |
| BuildPlayTests.cs:169-331 | B/1/click flow (NumberPressed with menu open), cost via `build.extractorCost`, U upgrade | costs/keys change per spec steps 2-3; `FireHeld` is never set in tests so "no shot on place click" is a weak check |
| DefenseBuildPlayTests / LaunchPadBuildPlayTests / PylonBuildPlayTests / RadarBuildPlayTests / TransmissionBuildPlayTests / WireToolPlayTests | NumberPressed 3/7/8/9/0/15, wire clicks, ShotsFired==0 | key numbers stay if I append; costs |
| NukeInteractionPlayTests.cs:55-60 / TurretTargetingPlayTests.cs:421-484 | T toggles nuke auto / cycles turret mode | T extension must keep nuke-first order and turret toggle semantic (or update tests) |
| ShipyardPlayTests.cs:280-302 | no IDamageable on player/ship; E consumption frames | see P4 |
| MeteorPlayTests.cs:332-359, AsteroidWalkPlayTests.cs:531 | `CollectNearby()` returns amount, `Wallet.Amount`, `Stats.ResourcesCollected` | debris becomes ore (step 3) |
| VisualSmokePlayTests (HUD captures 51-58, 1485 lines) | screenshots non-empty | new HUD shows up in captures; add cuts for spec step 8 |

## 6. Numbered answers

### E1 - Complete key / mouse map and conflicts

Device mapping lives in `DeviceInputSource` (GameInput.cs:96-142). Context columns: W = walking, M = build menu open, S = piloting spaceship.

| Input | Member | Action | Context / gate | File:line |
|---|---|---|---|---|
| W A S D | Move | walk; ship thrust x/z | W: PlayerControlActive; S: piloting && live | PlayerController.cs:274; SpaceshipSystem.cs:290,294; GameInput.cs:96-107 |
| mouse move | Look | yaw (PlayerController), pitch (CameraRig), ship look | PlayerControlActive; ship: CameraRig disabled | PlayerController.cs:276; PlayerCameraRig.cs:67; SpaceshipSystem.cs:291 |
| Space press / hold | JumpPressed / AscendHeld | jump / ship up | W / S | PlayerController.cs:275; SpaceshipSystem.cs:294; GameInput.cs:111,136 |
| LCtrl hold | DescendHeld | ship down | S | SpaceshipSystem.cs:294; GameInput.cs:137 |
| LShift hold | BoostHeld | ship boost; WIRE TOOL: Shift+click = relay pairing; HUD pairing preview | S; W+Wire tool | SpaceshipSystem.cs:297; BuildController.cs:261,277,418; HudView.cs:1226 |
| Q / E hold | RollLeft/RightHeld | ship roll | S | SpaceshipSystem.cs:296; GameInput.cs:139-140 |
| LMB press | FirePressed | place building / wire click; relock cursor if unlocked | W+M with tool | BuildController.cs:200,259,275; GameManager.cs:348 |
| LMB hold | FireHeld | pistol fire (5/s) unless `BlocksFire` | W, not riding | PistolWeapon.cs:30-35 |
| RMB | CancelPressed | tool cancel -> close menu; wire tool: deselect -> remove aimed wire -> cancel | M | BuildController.cs:108-118 |
| wheel | Scroll | cycle `BuildTool` | M | BuildController.cs:104-106 |
| E press | InteractPressed | board / shipyard build-call / pick debris; ship: disembark when landed | W / S(landed) | PlayerInteractor.cs:37-40,52-57; SpaceshipSystem.cs:162-171,270 |
| V | CameraTogglePressed | 1st/3rd person; ship cockpit view | W / S | PlayerCameraRig.cs:68; SpaceshipSystem.cs:264 |
| B | BuildMenuPressed | menu toggle | W | BuildController.cs:78-82 |
| U | UpgradePressed | upgrade aimed Extractor (works menu open or closed) | W | BuildController.cs:83,494-501 |
| T | TargetModePressed | aimed NukeSilo: toggle auto; else aimed Turret: cycle mode | W | PlayerInteractor.cs:42-45,63-81 |
| R | RestartPressed | restart | GameOver state only | GameManager.cs:337-341 |
| Esc | UnlockCursorPressed | unlock cursor (not pause); closes Settings | Playing / settings open | GameManager.cs:346; SettingsMenu.cs:37 |
| F10 | SettingsPressed | open/close settings (pause) | any state | SettingsMenu.cs:31-35 |
| 1-9 | NumberPressed 1-9 | tools: Extractor, Turret, Wire, Missile, Laser, Shield, Radar, Pylon, LaunchPad | M | BuildController.cs:88-96 |
| 0 / - / = | 10 / 11 / 12 | Transmitter / Receiver / WirePoleMk1 | M | BuildController.cs:97-99 |
| `[` / `]` | 13 / 14 | WirePoleMk2 / WirePoleMk3 | M | BuildController.cs:100,102; GameInput.cs:62-63 |
| N | 15 | NukeSilo | M | BuildController.cs:101; GameInput.cs:64 |
| X press | AssistTogglePressed | ship deceleration assist toggle | S only | SpaceshipSystem.cs:298; Spaceship.cs:298 |
| H press | LevelTogglePressed | ship auto-level toggle | S only | SpaceshipSystem.cs:299 |
| Tab, F, G, Y, Z, C, M, I, J, K, L, O, P, `,` `.` `;` `'` `/` `\`, middle/extra mouse, F1-F9, F11-F12 | - | UNUSED | - | grep: no other `Keyboard.current` / `GameInput.` use in Runtime |

Conflict analysis for the new keys
- `[` `]` time scale: real conflict only while the menu is open (digits are consumed only then). Option A (recommended): time-scale component ignores `[ ]` when `build.MenuOpen`; zero remap. Option B: free them by moving poles to `Key.Comma`/`Key.Period` in `NumberFromKeys` (+ HudView.cs:1148-1149 labels, RelayRulesAndTextTests 167-175, HudStatusPlayTests 946-958, HudAllocationPlayTests 331). In release builds the time tool is off, so pole keys must keep working there: that favours A.
- X hold-demolish vs ship assist: contexts are exclusive (`SpaceshipSystem` only reads X while `piloting && live`). Needs `DemolishHeld`, gate `!player.IsRiding`, require a fresh press (rising edge) so an X held across disembark does not start a demolish.
- U extractor upgrade: exists; no conflict; BuildController.TryUpgradeAimed uses `AimedBuilding as Extractor` (area B decides tier handling).
- R: repair (Playing) vs restart (GameOver) cannot overlap by state; risk = reflex-spamming R during HQ destruction -> instant restart. Use distinct members `RepairPressed` and `RestartPressed` and a >=1.0 s unscaled grace after `StateChanged(GameOver)` before restart is accepted (or require R held 0.5 s).
- T: nuke auto-toggle and the new priority cycle coexist (nuke is checked first, PlayerInteractor.cs:44); priority applies to Turret/Laser/MissileLauncher only (spec step 7: nuke has no priority).
- 1/2 weapon slots vs build tools: digit meaning is contextual (M vs W). Single consumer: BuildController handles `NumberPressed` once; if `!MenuOpen` it forwards 1/2 to the held-tool controller.
- E: unchanged (pickup/board; ship roll). F10: settings. Tab: free.

Proposed final assignment (new members in bold): **`DemolishHeld`** X (isPressed), **`RepairPressed`** R, **`TimeScaleDownPressed`** `[` / **`TimeScaleUpPressed`** `]` (area A), slots reuse `NumberPressed` 1/2, gather reuses `FireHeld`. Add matching static forwards in `GameInput`, `DeviceInputSource` lines, and `FakeInput` properties. Factor any multi-key rule into a pure function (e.g. `GameInput.TimeScaleStep(Func<Key,bool>)`) for EditMode tests because device keys cannot be simulated (DevNotes.md:226).

Proposed key map by context (recommended; only gating changes, nothing is remapped)
| Key / input | Walking, menu closed | Walking, build menu open | Piloting | Dead (new) | Settings modal / GameOver |
|---|---|---|---|---|---|
| WASD, Space, mouse | walk / jump / look | same | ship thrust / ascend / look | ignored (gravity only) | ignored |
| LMB press | - | place / wire click | - | - | click relocks cursor if unlocked |
| LMB hold | slot 1 pistol fire, slot 2 gather (hold-to-gather) | no tool: by slot; tool selected: blocked (`BlocksFire`) | - | - | - |
| RMB | - | tool cancel -> menu close (wire: deselect -> remove wire) | - | - | - |
| 1 / 2 | weapon slot pistol / gather | build tool Extractor / Turret | - | - | - |
| 3-9, 0, -, =, `[`, `]`, N | (free; `[ ]` = time scale, dev only) | build tools (unchanged) | `[ ]` time scale (dev) | `[ ]` dev | `[ ]` ignored while modal |
| wheel | (optional: cycle slot) | cycle tool | - | - | - |
| B | open menu | close menu | - | - | - |
| E | interact (board / shipyard / pickup) | same | roll right; disembark when landed | - | - |
| V | camera mode | same | cockpit view | - | - |
| U | upgrade aimed extractor | same | - | - | - |
| T | aimed nuke: auto toggle; aimed turret/laser/missile: priority cycle | same | - | - | - |
| X (hold 1 s) | demolish aimed building | same | ship assist toggle (press) | - | - |
| R | repair aimed building | same | unused | - | GameOver: restart (after grace delay) |
| Q, H, LCtrl, LShift | Shift = relay pairing in wire tool | same | ship keys | - | - |
| Esc | unlock cursor (no pause) | same | same | same | settings: close |
| F10 | settings (pause) | same | same | same | same |
| free keys for later | Tab F G Y Z C M I J K L O P `,` `.` `;` `'` `/` | | | | |

### E2 - Player systems

1. Movement: kinematic, no Rigidbody. State is body-local (`upX/Y/Z` double, `localAlt`, `localRot`, `planar`, `verticalSpeed`); world pose recomputed from the body each step (PlayerController.cs:24-34,142-150). Walking = great-circle rotation (:329-341); gravity `current.Gravity` (:306), jump v=sqrt(2 g h) (:309-312); max accel ground 60 / air 12 (:302-303). [VERIFIED]
2. Ground detection: `landed = altitude <= 0.02` (GroundEpsilon :16,:358) or standing on a Building collider (push direction dot up > 0.5 -> `supported`, coyote 0.1 s :17,360-369). The ground is the ANALYTIC sphere (chunk meshes are visual only) so trees/ores sit at `Radius + 0`. [VERIFIED]
3. Health: none; no damage entry point, no death, no respawn, no fall damage. [VERIFIED]
4. Pistol: `Update` fires while `FireHeld && cooldown<=0` (1/fireRate) at `rig.AimRay` (PistolWeapon.cs:24-39); `Fire(Ray)` does `Hitscan.Cast(ray, pistol.range 400, transform)`, spawns tracer from `muzzle` (Socket_Muzzle) and Spark, damages the first `IDamageable` found via `GetComponentInParent` (:42-59). It hits ANY collider (layers ~0, triggers ignored, Hitscan.cs:14), nearest wins, the player's own colliders ignored by `ignoreRoot`. Only Meteor is IDamageable today. [VERIFIED]
5. Interactor: every frame `AimedBuilding = Hitscan(rig.AimRay, interactRange 14)` -> first collider's `Building` (PlayerInteractor.cs:33,89-93); wires are NOT aimed here (BuildController.PickWire with `wire.aimRange/pickRadius`, BuildController.cs:385); poles (`WirePole : Building`) and LaunchPad (low deck collider) are ordinary aimed Buildings. Also counts nearby landed debris within `pickupRadius` 5 (:95-108) and collects on E (:111-136). [VERIFIED]
6. Camera rig: `Mode` FirstPerson/ThirdPerson, eased blend, 3rd-person offset (shoulder, height, -distance), sphere-cast clamp that only treats `CelestialBody` and `Building` colliders as blockers (PlayerCameraRig.cs:77-122) -> trees/enemies never block the camera; `AimRay` starts at camera plane at head depth so objects behind the camera are not hit (:125-138). [VERIFIED]
7. Avatar sockets: serialized refs `animator, bodyRoot, hips, left/right Upper/LowerArm, rightHand, rightMiddleProximal, pistol, pistolGrip(Socket_Grip), pistolMuzzle(Socket_Muzzle)` (PlayerAvatar.cs:18-29, set in ArtPrefabs.cs:499-511). Pistol is attached to `rightHand` aligned so Socket_Grip = `PalmPosition` (:158-166); in 1st person the pistol is re-posed each `Apply` so the muzzle sits at camera (+right, -down, +forward) from `AvatarConfig` (:195-202). A tool needs: root + grip socket + tip socket, attach the same way, hide the pistol when not held. [VERIFIED]
8. Held-tool abstraction (how): enum `HeldTool {Pistol=1, Gather=2}`; a small `PlayerHeldTool` component (or fields on BuildController) with `Current`, `Select(HeldTool)`, `Changed`; `PistolWeapon.Update` returns when `Current != Pistol`; `GatherTool.Update` runs when `Current == Gather`; both obey `PlayerControlActive`, `!IsRiding`, `!build.BlocksFire`. `PlayerAvatar` gets `SetHeld(HeldTool)` that toggles the pistol/gather roots and `Apply` places the active one. Keep `PistolWeapon.Fire(Ray)` slot-independent. [INFERRED design]
9. Death/respawn hook points: (a) `PlayerHealth` (new) owns Max/Current/IsDead/RespawnRemaining; (b) `GameManager.PlayerControlActive` must include `!playerDead`; (c) respawn uses `PlayerController.PlaceOnSurface(gm.Planet, dirFromHqPlusOffset)` + `Step` re-grounds; (d) reset BuildController menu (`CloseMenu`), held tool, hold progress; (e) riding: either invulnerable or `Ships.Cancel()` first (SpaceshipSystem.Cancel :237-250). `HudView` caches `gm.Player` components; keep the same Player object across respawn. [INFERRED design]

### E3 - HUD structure

Panels (1080p canvas; y down from top) [VERIFIED HudLayout.cs + HudView.cs:233-309]
| Panel (object) | Box | Rect | Contents / notes |
|---|---|---|---|
| TopLeft | (0,1,0,1,24,-24,460x124) | x24-484 y24-148 | `resourceText` 32pt "자원 <b>N</b>" at (18,8,420x44); `powerText` 22pt 2 lines at (18,58,430x60) |
| TopCenter | (.5,1,.5,1,0,-24,640x92) | x640-1280 y24-116 | life text 24pt + bar 592x24 at (24,-52), fill via `anchorMax` |
| TopRight | (1,1,1,1,-24,-24,430x92) | x1466-1896 y24-116 | `waveText` 26pt UpperRight 404x80: "웨이브 N\n다음 웨이브까지 <b>X.Y</b>초" (HudView.cs:418-420) |
| Status (HudStatusPanel) | (1,1,1,1,-24,-124,w 580-800, h 16+30*rows) | y124-440 worst | rows: location, zone, detection, then shield summary/list/overflow; ShieldListLimit 5 |
| BottomLeft | (0,0,0,0,24,24,330x52) | x24-354 y1004-1056 | camera text 22pt + "[F10] 설정" 13pt |
| Crosshair | center 32x32 | x944-976 y524-556 | hidden while piloting |
| Target | (.5,.5,0,.5,46,0, 470x160 or 540x188) | x1006.. y460-620 / 446-634 | `TargetText` 21pt UpperLeft at (16,10,440x118); large for NukeSilo/Turret/Missile/Laser/Shield/Radar/Pylon/RelayNode (HudView.cs:453) |
| Prompt / Toast | (.5,0,.5,0,0,150|200, 900x40|44) | x510-1410 y890-930 / 836-880 | prompt 26pt Accent; toast 28pt Good ("핵 발사 경보" Warn overrides, HudView.cs:1062-1064) |
| BuildMenu | (0,.5,0,.5,24,0,480x634) | x24-504 y223-857 | `MenuText` 22pt at (18,14,450x610) |
| ShipPanel | bottom-right above Toast | x1336-1896 y654-820 (5 rows) | piloting only; hides Crosshair/Target/BuildMenu |
| GameOver | 4000x4000 centre | full | created last; title 84pt, body 32pt |
| DetectionMarkers | full-screen layer | - | pooled meteor diamonds + leader lines, LateUpdate |

Layout rules: all numbers in `HudLayout`; EditMode asserts every panel `Inside` the canvas and pairwise `!Overlaps` at 1280x720, 1920x1080, 2560x1440, 1024x768 (canvas ~1663x1247), 2560x1080, 3440x1440 with the worst state shown simultaneously (HudLayoutTests.cs:16-20,131-150); PlayMode renders to RenderTextures at the same six sizes and compares real RectTransforms (HudLayoutPlayTests.cs:142-258). 21:9: `HudCanvasScaler` forces match=1 so the canvas height stays 1080 (HudLayout.cs:64-68, HudCanvasScaler.cs:20-31); BuildMenu needs canvas height >= 2*148+menu (HudLayoutTests.cs:326-337).

Marker avoidance and other canvases: `HudMarkerLayout.Place(Vector2 projected, Rect localBounds, Vector2 canvas, IReadOnlyList<Rect> panels, float padding)` (HudMarkerLayout.cs:35-72) returns the nearest on-screen position whose label rect clears every panel rect (candidates = original, screen edges, each panel edge); `HudView` rebuilds `markerPanelRects` from the live RectTransforms of `markerPanels` each frame a marker exists, skipping inactive panels and empty Prompt/Toast (HudView.cs:904-920) - so new panels only need `markerPanels.Add(rect)`. SettingsMenu has its own ScreenSpaceOverlay canvas (sortingOrder 200, `HudCanvasScaler` 1920x1080, veil + 680x340 panel, sliders) created lazily on first F10 (SettingsMenu.cs:82-112); `AttachToCamera` lets tests render it (SettingsMenuPlayTests.cs:77-109). `UiKit` is the only widget factory (legacy `UnityEngine.UI.Text/Image`, no TMP, no sprites - which is why bars use `anchorMax` scaling instead of `Image.fillAmount`).

Build menu height computation: `BuildMenuHeight(tools) = 154 + 32*tools` (HudLayout.cs:100-103); `BuildMenuToolCount` is a const used by HudLayout.BuildMenu, HudView `MenuToolCount` (key array sizes `MenuKeyCosts + MenuToolCount`, `MenuKeyAfford`, loop :1097) and four tests. 15 tools = 634 (y 223-857). 17 tools = 698 (y 191-889 at 1080p; fits above BottomLeft 1004 and below TopLeft 148; needed canvas height 994). `cannotAfford` is an int bitmask (`1 << i`, :1097-1103) good to 31 tools. Lines are hand-written per tool in `RefreshMenu` (:1135-1152) and `MenuCost` (:1162-1183); key labels `[1]..[9] [0] [-] [=] [[] []] [N]` are literal strings.

Right-top HUD: wave timer = TopRight `waveText`; there is no right-top notification area. Notification feed: none - `GameManager.Toast` stores one string + expiry on `Time.unscaledTime` (GameManager.cs:130-131,377-381); HUD shows it in the bottom toast line each frame (HudView.cs:1062-1064). Different systems toast: build/place (BuildController.cs:211-221), wire (:262-368), pickup (PlayerInteractor.cs:133), ship (SpaceshipSystem), refunds (GameManager.cs:189), nuke auto (PlayerInteractor.cs:79).

Zero-GC conventions: (1) a plain-class panel owns `Text[]`, `int` keys and `*WriteCount` counters (HudStatusPanel.cs:35-49,98-105; HudShipPanel.cs:35-43,90-96); (2) inputs to `HudText.*` are the visible integers (HudText.cs:8-14); (3) rebuild only when the key changed; `Text.text = same string` is free; `RectTransform.anchorMax = new Vector2()` and `SetActive` are allocation-free (life bar HudView.cs:406); (4) Target panel uses `HudTargetKey` (HudView.cs:446-449); (5) menu uses `int[] menuKey/menuLastKey` swap (HudView.cs:1092-1115); (6) text width re-measure only for changed rows (HudStatusPanel.cs:147-153).

How to add each requested HUD element (all inside `HudView.BuildUi`, refreshed from `RefreshNow`, inserted into `HudLayout.Panels` and `markerPanels`)
| Element | Placement | Data | Key | Text |
|---|---|---|---|---|
| speed indicator | NEW `Speed` panel right of BottomLeft: (0,0,0,0,360,24,120x52) -> x360-480 y1004-1056 | dev time-scale multiplier (area A) | int multiplier + enabled | `HudText.Speed(int)` "배속 x16", Warn when !=1, hidden when tool off |
| two-resource display | TopLeft `resourceText` -> font 28 | `Wallet.Wood/Ore` (area B) | two ints replace `lastWallet` | `HudText.Resources(wood, ore)`; widths: ~300px at 3-4 digits fits 420 |
| player HP bar | NEW `Vitals` bottom-left: (0,0,0,0,24,84,330x96) -> y900-996 (menu 17 tools ends 889, BottomLeft starts 1004; 4:3 Prompt starts x381 > 354) | `PlayerHealth` | (cur,max) ints + percent for bar | "체력 80/100"; bar via anchorMax |
| HQ HP | second row of `Vitals` | `gm.Headquarters.Health/MaxHealth` (area C1) | ints | "본부 900/1000", Warn <30% |
| aimed-building HP | INLINE in Target title line ("<b>name</b>  HP 80/100") + 6px bar in the panel's ~12px bottom margin (text 5-6 rows = 148-175px of 160/188) | `Building.Health/MaxHealth` | add 2 ints in `CaptureTargetKey` before kind branches (HudView.cs:592-596) | add to every branch of `RefreshTarget` + legacy path |
| hold-progress | NEW `HoldBar` under crosshair: (.5,.5,.5,1,0,-36,80x8) + label; width <=80 so it never overlaps Target (starts 46px right of centre) | `DemolishController/GatherTool.Progress01` | kind + progress in 5% steps | "철거 중" / "나무 베는 중 (매장량 35)" cached by kind+target name+int |
| invasion alert | TopRight LINE 2 (Warn "침공 경보  착륙 35초 전 (+1)") - no layout change; + new marker pool for ships | invasion system (area C2/other) | whole seconds + count | `HudText.InvasionAlert(sec,count)` |
| impact timer | TopRight LINE 1 "운석 착탄까지 <b>42</b>초" (>=60 s -> `HudText.MinutesSeconds`) | earliest `SecondsToImpact` over `Meteor.Active` else next wave `TimeToNextWave + fall` (area A) | whole seconds (handle +inf -> "-") | `HudText.ImpactCountdown(int)` |
| priority mode text | Target panel line (replace `TurretTargetModeText`) for Turret/Laser/Missile | per-building priority | `(int)mode` (already keyed for turret :630) | "우선순위  적 우선  [T]" |
| death overlay | full-screen translucent Image + centre label, created before panels so panels draw above | `PlayerHealth.RespawnRemaining` | ceil seconds | "사망  부활까지 N" |
| weapon slot hint | inside Vitals or BottomLeft | `HeldTool.Current` | int | "[1] 권총  [2] 채집" with active highlighted |

HUD tests/constraints: see section 5 and P12-P14, P22. Anything added to `Panels()` must pass the six-resolution disjointness; worst-case state in tests shows Status max rows + large Target + menu + prompt + toast + ship panel together.

### E4 - Game flow UI

- GameOver: see section 3. `StateChanged` is the only hook; HQ-destroyed game over needs a cause (`GameOverReason`) so `RefreshGameOver` can say "본부가 파괴되었습니다"; stats line should add kills/deaths. R restart is unguarded (P20). Restart reloads the scene; `Time.timeScale` is NOT reset by a scene load (a dev time scale would persist) [INFERRED].
- Settings modal: `HandleInput` runs FIRST in `GameManager.Update` and swallows all game input while open (GameManager.cs:335, SettingsMenu.cs:29-39); Open sets `ModalOpen`, `timeScale=0`, unlocks cursor, closes build menu (SettingsMenu.cs:40-51); Close restores timeScale and relocks if it was locked and still Playing (:52-62). F10 works in GameOver too.
- Cursor lock: `InputLive` (GameManager.cs:136-139); Esc (not modal) -> unlock; click when unlocked and focused -> `LockCursor` + `cursorLockFrame` (:343-351, :363-368). Pure rule `ShouldUnlockCursor` (:358). Test seam `ICursorControl/FakeCursor` (GameManager.cs:16-26, TestWorld.cs:43-47). Batch-mode real `Cursor.lockState` does not stick (DevNotes.md:216).
- Paused/dead gating: today `PlayerControlActive` (false for modal, unlocked cursor, GameOver) is the only gate; dead must be added there. `HudView.RefreshPrompts` shows "화면을 클릭하면 조작이 재개됩니다" when `State==Playing && !InputLive` (HudView.cs:1018-1021) - keep dead separate from InputLive so this prompt does not appear.
- Spaceship while game over / death: `Ships.Cancel()` is the cleanup (GameManager.cs:327).

### E5 - Test input

- `FakeInput` (TestWorld.cs:10-37): auto-property per member; "눌림" members are level-triggered so the test sets true, `yield return null`, sets false (BuildPlayTests.cs:183-192). `Held` members stay true across frames. Install with `GameInput.Source = new FakeInput()` AFTER `TestWorld.Create` (Create calls `GameInput.ResetToDevice()`, TestWorld.cs:104; Dispose resets too :321).
- Mouse look: `input.Look = new Vector2(dxPixels, dyPixels)` for one frame; yaw = dx * `mouseSensitivity` 0.1 deg/px, pitch += dy * 0.1 clamped to `pitchLimit` (PlayerPlayTests.cs:257-270). Prefer `rig.SetPitch(deg)` to aim at a target: `rig.SetPitch(-30f)` + two frames (HudAllocationPlayTests.cs:376-381).
- Fixed dt holds: set `Time.captureDeltaTime = 1f/60f` (or 0.05f) so each `yield return null` = exactly that `Time.deltaTime`; reset to 0 in TearDown. `world.LimitFrameRate(60)` is the alternative (TestWorld.cs:305-315). A 1.0 s hold = N frames with `Held=true`; make the completion test `progress >= hold - 1e-4f` to survive float sums (20 x 0.05).
- Pure-step seam preferred (project pattern: `PlayerController.Step`, `Turret.Tick`, `SpaceshipSystem.Tick`): give `DemolishController`/`GatherTool`/`PlayerHealth` a `Step(float dt, ...)`/`Tick(dt)` so `[Test]` can drive time without frames.
- Driving the player in a world: `TestWorld.Create(withPlayer: true)` -> `GameManager.Awake` instantiates `catalog.playerPrefab`, `PlaceOnSurface(spawn)`, sets `gm.Player` (GameManager.cs:246,295-308); `lockCursor=false` in tests so `InputLive` is true. `world.SpawnPlayer(dir)` makes an extra player that is NOT `gm.Player` (TestWorld.cs:282-289, DevNotes.md:222). `world.CreateCamera()` before frames so `PlayerCameraRig` finds a camera (DevNotes.md:222). Real-loop tests need HUD: `new GameObject().AddComponent<HudView>()` + 2 frames (HudLayoutPlayTests.cs:53-64).
- Aiming at a building in tests: spawn it 6-7 m ahead with `world.Offset(playerDir, 6f, player.transform.forward)`, wait 2 frames, assert `interactor.AimedBuilding` (BuildPlayTests.cs:312-320); LaunchPad needs pitch search (HudStatusPlayTests.cs:915-926).
- Not possible: virtual keyboard events (DevNotes.md:226) -> `DeviceInputSource` mapping untestable except via pure functions.

### E6 - Recommended design

Weapon slots + hold-to-gather
1. New `Player/PlayerHeldTool.cs` (`HeldTool`, `Current`, `Select`, `Changed`), refuses while riding/dead; reset to Pistol on respawn. BuildController: at the top of the digit logic `if (!MenuOpen) { held.OnNumber(GameInput.NumberPressed); return; }` (single consumer). Optional: wheel switches slots when menu closed.
2. `PistolWeapon.Update`: add `if (held != null && held.Current != HeldTool.Pistol) return;` after the cooldown decrement; keep `Fire(Ray)`; add a hostility filter (see risks) so own buildings are never damaged.
3. New `Player/GatherTool.cs`: `Update` -> `Step(Time.deltaTime, GameInput.FireHeld, hit)`; gating = PlayerControlActive && !IsRiding && held==Gather && !build.BlocksFire. Target from a shared per-frame aim result: PlayerInteractor computes `Hitscan.Cast` once (it already does, :33) and exposes the `RaycastHit`; GatherTool asks the resource field (area D) for the nearest node within `gather.range` (new config, ~4-6 m, measured from the eye) and accepts it only if nearer than the Hitscan hit. Progress accumulates while the same node stays aimed; release/other node/out of range resets (or decays); on `>= gather.seconds` call node harvest -> `Wallet.AddWood/AddOre` (area B) and toast once. Expose `Target`, `Progress01`, `IsGathering` (HUD + sound).
4. `PlayerAvatar`: replace pistol-only fields by a small `HeldItem` (root, grip, tip, hand-local pose) x2; instantiate the gather tool from `PrefabCatalog.gatherToolPrefab` (primitive shapes, registered per spec) AFTER `CollectBodyRenderers`; `Apply` places the active item; add `AvatarConfig.firstPersonToolRight/Down/Forward`.
5. Config (all in GameConfig + migration): `player.maxHealth`, `player.respawnSeconds=5`, `player.deathResourceLossFraction=0.2`, `gather.range/seconds/yield`, `build.demolishHoldSeconds=1`, hud values for new panels. Migration step appended (schema 23+; DevNotes.md:165).

Hold-to-demolish (X) progress UI
- `Player/DemolishController.cs`: `Step(float dt, bool xHeld, Building aimed)` with rising-edge detection; start only if aimed is demolishable (not HQ, not NukeSilo with `State` Warning/Launching, not destroyed; NukeSilo states at NukeSilo.cs:5,32); abort on release / aim change (compare Building identity, not pointer) / dead / riding / modal; complete at `progress >= holdSeconds - 1e-4`; then call the building service demolish API (areas B/C1) once, compose ONE toast ("철거: 나무 +x 광석 +y, 전선 환불 ..."), reset. Show refusal toast once per press (HQ / armed silo).
- HUD: `HoldBar` (above). Feedback on the building: do not use `SetHighlight(null)` unguarded (P6); tint via an owned child overlay or restore the previous block.
- Prompt hint on aimed building: `[X] 철거 (환급 ...)  [R] 수리 (비용 ...)` as a prompt suffix keyed by (kind, damaged, cost ints) with priority below ship/pickup prompts.

Repair (R): `PlayerInteractor`/`DemolishController` sibling `RepairPressed` edge; cost = lost-health ratio * build cost * 0.5 (spec) from area C1; toast result; no hold.

Player HP / death / respawn UI
- `Player/PlayerHealth.cs` (explicit `IsDead` bool), `TakeDamage(float)` through a NON-`IDamageable` interface (e.g. `IPlayerTarget`) or keep IDamageable but update ShipyardPlayTests with a log line (P4). Events `Damaged/Died/Respawned`. Invulnerable while `IsRiding`.
- `GameManager.PlayerControlActive => InputLive && !ModalOpen && !PlayerDead`. Respawn after `respawnSeconds` of SCALED time: apply resource loss (area B API returns lost amounts), `PlaceOnSurface` at HQ spawn point (HQ position + out-direction * (FootprintRadius + 2)), refill, `CloseMenu`, held=Pistol, restore camera mode.
- HUD: Vitals rows, damage vignette (alpha from time-since-hit, allocation-free), death overlay with integer countdown, post-respawn toast with the loss.

Resource HUD (two resources): see E3 table; the menu line cost format "나무 30 · 광석 10" (omit zeros) and a `menuKey` of `MenuKeyCosts + 2*MenuToolCount`; Prompt/ship build text (`ShipBuildPromptText`, HudView.cs:995-1000) and `HudText.WireHint*` strings that say "자원" need the same treatment.

Files to modify (E lane)
Runtime: Game/GameInput.cs (members, device lines), Game/GameManager.cs (PlayerControlActive dead flag, GameOverReason, restart grace, component creation for time-scale/health glue, Toast feed if chosen), Player/PlayerInteractor.cs (shared aim hit, demolish/repair hooks, T extension), Player/PlayerController.cs (sub-stepping for dt>0.05; optional tree push-out), Player/PistolWeapon.cs, Player/PlayerAvatar.cs, Player/PlayerCameraRig.cs (optional death camera), Buildings/BuildController.cs (digit routing, new tool keys, tiers), UI/HudView.cs, UI/HudLayout.cs, UI/HudText.cs, UI/HudTargetKey.cs (none), new UI panels (HudVitalsPanel, HudHoldBar), UI/HudStatusPanel.cs only if a row is added, UI/SettingsMenu.cs (only if time-scale needs it), Config/GameConfig.cs, Config/PrefabCatalog.cs; NEW: Player/PlayerHealth.cs, PlayerHeldTool.cs, GatherTool.cs, DemolishController.cs. Editor: ArtPrefabs.cs (BuildPlayer), PrefabFactory.cs (gather tool prefab + catalog), GameConfigMigrations.cs. Tests: TestWorld.cs (FakeInput), plus the files in section 5 and new test classes for each new component/HUD element.

## 7. Recommended design, risks, files

Design summary (E lane): context-gated keys (no remap) + three new input members + one digit consumer; `PlayerHeldTool/GatherTool/DemolishController/PlayerHealth` as small Step()-testable components on the Player prefab; HUD additions as plain-class panels created in `HudView.BuildUi`, int-keyed, placed where they cost no vertical budget; single composed toasts.

Risks (ranked)
1. Friendly fire / hostility: giving `Building` or `Player` `IDamageable` breaks P3/P4 semantics. Mitigation: separate interface for structures/player or `bool IsHostile` filter in PistolWeapon, Turret, Laser, Missile, NukeWarhead.
2. Right-column HUD budget (P12): choose the zero-cost placements above, or lower `ShieldListLimit` and migrate `hud.shieldListMaxLines`.
3. Time scale vs SettingsMenu/PlayerController/ship clamps (P8-P10): set `Time.timeScale` only on key events; sub-step the player; verify real achieved speed (area A) and show it.
4. Aim query for instanced trees/ores (no colliders): needs analytic ray against nearby instances + comparison with `Hitscan` distance; per-frame cost must be bounded (nearby chunk only).
5. Toast overwrite (P5): refunds/demolish/death-loss in one frame; compose or add a feed.
6. Same-frame ordering of order-0 components: keep single consumers (digits), use `consumedFrame`-style flags, compare building identity not position.
7. Player prefab edits require `-Mode build`; forgetting leaves tests with old prefab (P17). Optional safety: `GetComponent ?? AddComponent` in `PlayerController.Awake`.
8. Spawn inside HQ footprint (P7).
9. Accidental restart (P20) and Esc-not-pause (P19) - design decisions for the lead.
10. `SetHighlight(null)` clobbers property blocks (P6).
11. Test churn list is long but mechanical (section 5); record every changed assertion in Docs/Phase5Log.md.

New tests to add (E lane)
- EditMode: pure key-mapping tests for any new multi-key function (time-scale keys, slot digits); `HudText` Phase-5 strings (resources, speed, impact countdown incl. +inf/NaN and >=60 s, vitals, invasion alert, hold label); `HudLayoutTests` extended for new panels (count, 6 resolutions, 17-tool menu = 698 / needed 994, TopRight unchanged); config defaults + migration step.
- PlayMode (Step-driven where possible): held-tool switching (1/2 only with menu closed; digits still select build tools with menu open; pistol silent while Gather; `Fire(Ray)` unaffected; riding/dead refuse); gather (time, yield, release resets, out-of-range, blocked by nearer building, `BlocksFire`); demolish (0.5 s release cancels, 1.0 s completes with `>= hold - 1e-4`, HQ / armed NukeSilo refused with toast, riding X still toggles ship assist, X held across disembark does not start); repair; `PlayerHealth` (damage, death at 0, no control while dead, 5 s respawn at HQ offset, resource loss 20 %, riding invulnerable); HUD (Vitals, HoldBar, death overlay, two-resource text, speed panel) + extension of `HudAllocationPlayTests` for each new steady state (0 bytes) and `HudLayoutPlayTests` names list; restart-grace for R at GameOver (pure rule + FakeInput).

## 8. Cross-area notes (facts I tripped over; owners in brackets)

- [A] `Time.timeScale` is touched only by SettingsMenu today (SettingsMenu.cs:44-45,55). Max Allowed Timestep 0.3333 (TimeManager.asset:12) likely caps the scaled delta; `PlayerController` clamps to 0.05 (PlayerController.cs:278), `SpaceshipSystem` to 0.3 (SpaceshipSystem.cs:20); `Toast` uses unscaled time (GameManager.cs:131,380); `WaitForSeconds` in tests uses scaled time (PlayerPlayTests.cs:223). No `FixedUpdate`/Rigidbody anywhere (grep) so scaling is purely `Time.deltaTime`. HUD marker labels show game seconds (`Meteor.SecondsToImpact`), not real seconds.
- [A] Wave HUD reads `waves.WaveNumber` and `waves.TimeToNextWave` (HudView.cs:410-421); `WaveManager` also has `PendingCount` (spread spawns up to 12 s, WaveConfig.spawnSpreadSeconds GameConfig.cs:146) - "next wave first meteor impact" must add spread + fall time (`DropZoneMath.FallSeconds`, WaveManager.cs:128).
- [B] `Wallet` is one int (Wallet.cs); consumers: HudView.cs:57,380-384,1097-1103, BuildingService.cs:117,  SpaceshipSystem.cs:120, `Debris.Collect(Wallet)` (Debris.cs:113-121) + `PlayerInteractor.CollectNearby` toast/stats (PlayerInteractor.cs:128-134), PowerNetwork refund callback (GameManager.cs:186-190). Costs in HUD: `HudView.MenuCost/MenuLine`, `ShipBuildPromptText`, `HudText.WirePreviewLine` ("자원 부족 (필요 N)" HudText.cs:303).
- [C1] `Building` lacks health; `Break()` (meteor/enemy destruction, increments `Stats.BuildingsDestroyed`, sparks, event) vs `Dismantle()` (silent, used by upgrade `Replace`) - demolish must not use `Break` and must not count as destroyed (Building.cs:149-180). `Building.SetHighlight(null)` clears all property blocks (Building.cs:198). `GameState` has only Playing/GameOver (GameManager.cs:9); `OnPlanetDied` is the only GameOver trigger (:322).
- [C2] T flow and labels live in PlayerInteractor (:42-45,63-87), `HudView.TurretTargetModeText` (HudView.cs:975-978), `TargetSelector.Next/Label` (TargetSelector.cs:92-101) and `TurretTargetMode` (GameConfig.cs:13-19, numbering persisted in the asset). Only `Turret` has a mode; Laser/MissileLauncher use fixed Nearest (DevNotes.md:37).
- [D] `Hitscan.Cast` is the only generic physical aim query; `BuildingService.Evaluate` uses the analytic `CelestialBody.RaycastNearest` instead (BuildingService.cs:71-78) so placement ignores colliders (trees/ores need explicit placement-time removal). `PlayerCameraRig.ClampToWorld` blocks only on `CelestialBody`/`Building` colliders (PlayerCameraRig.cs:113).
- [F] `FakeInput` must gain every new member; `TestWorld.Create` resets input; real `DeviceInputSource` is untestable in batch mode (DevNotes.md:226); `Phase3PerformancePlayTests` already drives a scripted FakeInput bot in the Game scene (Phase3PerformancePlayTests.cs:109-149,266) - a pattern for the step-8 30-minute simulation. `GameConfigMigrationTests` checks the asset YAML against `LatestVersion` (GameConfigMigrationTests.cs:649,702) so each new config field needs a migration + `-Mode build`.
- [G] Gather-tool primitives: `Prims.Create(name, mesh, material, parent, localPos, localScale)` (used in PrefabFactory.cs:95, TestWorld.cs:213) and `PrefabCatalog` slot registration pattern (PrefabCatalog.cs, PrefabFactory.Populate :15-78); `PlayerAvatar` socket attachment code (PlayerAvatar.cs:158-166,195-202) is the template for a second held item.
