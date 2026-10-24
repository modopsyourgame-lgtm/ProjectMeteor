# ProjectMeteor 개발 노트

사람과 에이전트가 같이 읽는 문서입니다. 코드를 건드리기 전에 먼저 읽으세요.
2차 작업의 단계별 기록은 `Docs/Phase2Log.md`에 남깁니다.

## 1. 프로젝트 개요

- 운석 방어 게임 프로토타입. Unity **6000.3.14f1** + URP 17.3.0 + Input System(신 입력) + Linear 색공간.
- 1차(커밋 9f4ea6b): 반지름 150m 행성 하나, 플레이어, 운석 웨이브, 추출기/포탑, 전선, 건설, HUD.
- 모양은 Unity 기본 도형(구/큐브/실린더) 임시 조합 + 발광(Emission) 색 + URP 블룸만 사용한다. 명세에 없는 형태를 추측해서 만들지 않는다.
- **모든 게임 수치는 `Assets/Settings/GameConfig.asset` 하나**(코드는 `Assets/Scripts/Runtime/Config/GameConfig.cs`). 프리팹/머티리얼/메시 참조는 `PrefabCatalog.asset`.

## 2. 폴더 / 어셈블리

| 경로 | 어셈블리 | 내용 |
|---|---|---|
| `Assets/Scripts/Runtime` | `Meteor.Runtime` | 게임 코드 전체 (네임스페이스 `ProjectMeteor`) |
| `Assets/Scripts/Editor` | `Meteor.Editor` (Editor 전용) | `PrototypeBuilder`(씬/에셋 생성), `MaterialFactory`, `PrefabFactory`, `BatchTools`, `GameConfigMigrations`(에셋 값 마이그레이션) |
| `Assets/Scripts/Tests/Common` | `Meteor.Tests.Common` | `Metric.Log` (수치 보고용 로그), `V3d`/`ChunkTestUtil`(청크 테스트 공용: double 벡터, 가시 방향 표본 등) |
| `Assets/Scripts/Tests/EditMode` | `Meteor.Tests.EditMode` | 순수 로직 테스트 |
| `Assets/Scripts/Tests/PlayMode` | `Meteor.Tests.PlayMode` | `TestWorld`, `FakeInput`, 통합 테스트, `VisualSmokePlayTests`(스크린샷) |
| `Assets/Settings` | | `GameConfig.asset`, `PrefabCatalog.asset`, URP 에셋, 블룸 볼륨 |
| `Assets/Prefabs`, `Materials`, `Meshes`, `Textures`, `Scenes` | | `PrototypeBuilder`가 만든 에셋. 실제 모델로 교체할 때 쓰는 자리 |
| `Tools` | | Unity 배치 실행/요약 스크립트 |

## 3. 핵심 클래스 지도 (1차 기준)

- `GameManager`(싱글톤 `Instance`, 실행 순서 -200): `Config`, `Catalog`, `Planet`, `MainCamera`, `Wallet`, `Power`(PowerNetwork), `Buildings`(BuildingService), `Waves`(WaveManager), `Wires`(WireView), `Player`, `Stats`, `State`(Playing/GameOver), `Toast(msg)`, `PlayerControlActive`. 테스트용 `GameManager.CreateForTests(config, catalog, withWaves)`.
- `CelestialBody`(추상, 2차 1A단계 도입): 구형 천체 공통 기반. `BodyName`, `Radius`, `Gravity`(표면 중력), `Center`, `UpAt/GravityAt/SurfacePointBelow/SurfaceDistance/SignedDistanceToSurface`, 정적 `All`(활성 천체 목록), `Nearest(point)`(표면까지 부호 있는 거리가 가장 짧은 천체), `RaycastNearest(ray, out body, out t)`, 이벤트 `Moved(Matrix4x4 delta)`(이 프레임에 천체가 자전/공전으로 움직인 강체 변환: 이전 포즈의 월드 점 -> 새 포즈의 월드 점), `protected NotifyMoved/MoveTo(pos, rot)`. 건물·착지한 파편·전선은 천체의 **자식**이라 따라 움직이고, 플레이어/낙하 중 파편은 `Moved`로 따라 움직인다. **코드에서 "행성"을 직접 쓰지 말고(Planet.Current, GameManager.Planet) 천체를 받거나 `CelestialBody.Nearest`/`Building.Body`로 찾을 것.** 행성 전용인 곳(HUD 생명력, 추출기 출력, 운석의 충돌 대상)만 `Planet`.
- `Planet`(`CelestialBody` 상속, `Planet.Current`): `Life/MaxLife`, `RotationSpeedDeg`, `Axis`, 이벤트 `LifeChanged/Died`, `Rotate(deg)`(`MoveTo`로 `Moved` 발행), `ApplyDamage`. 기존 `Rotated(Quaternion)` 이벤트는 없어졌다. **2차 1B단계부터 반지름 6000m**. 구조: 루트(스케일 1) -> `Surface`(`PlanetSurface`, 청크는 이 아래 런타임 생성) + `Collision`(반지름 R 의 SphereCollider 하나, 청크에는 콜라이더 없음). 자전은 누적 각도(double `SpinDegrees`)에서 회전을 매번 다시 만든다(쿼터니언 곱 누적 없음). 루트 회전은 항등에서 시작한다(UV 극이 없어 자전축 정렬 코드를 뺐다).
- 행성 표면(2차 1B): `CubeSphere`(등각 큐브스피어 순수 지오메트리: `ChunkId`, `Direction/FaceCoordinates/FromDirection`, `BuildMesh` -> `ChunkMeshData`), `ChunkLod`(쿼드트리 분할 판정 `Select`, 지평선 컬링 `CullHorizon` = 재선택 거리(2m)만큼 위/옆으로 움직인 최악 위치의 지평선까지 감안, `NominalSize`), `ChunkStreamer`(활성/목표 청크를 맞추는 순수 계획: 구멍은 예산과 무관하게 즉시, 나머지는 프레임당 예산, 새 청크가 다 만들어진 뒤에야 옛 청크를 내림), `PlanetSurface`(MonoBehaviour: 카메라 거리로 갱신 · 청크 GameObject/메시 풀링 · 통계 `Stats/Metrics`). 설정은 `GameConfig.planetSurface`(`PlanetSurfaceConfig`). 지면 높이의 기준은 항상 분석 구체(반지름 R)이고 청크 메시는 그것을 근사하는 시각 요소다(정점이 구 위, 법선 해석적). 구 메시(`SphereMeshBuilder`/`planetMesh`)는 행성이 더는 쓰지 않는다(7단계 소행성 몫).
- 천체 위에 얹혀 움직이는 `PlayerController`/낙하 중 `Debris`는 **천체 로컬 좌표를 저장**하고 `Moved`가 올 때마다(그리고 `Step`/`Fall`마다) 천체의 현재 포즈에서 월드 포즈를 다시 계산한다. 월드 좌표에 델타를 곱해 가는 방식은 6000m 에서 오차가 쌓여(자전 한 시간에 수 m) 쓰지 않는다. `transform`을 직접 옮기면(텔레포트) 다음 `Step`/`Moved`에서 새 위치를 로컬 상태로 받아들인다.- `PlayerController`: Rigidbody 없는 키네마틱 컨트롤러. `Step(dt, move, jump, yawDeltaDeg)`로 구면 위를 대원 호 회전으로 이동(고도 유지), 중력/점프, 건물과는 `ComputePenetration`. 서 있는 천체 `CurrentBody`(기본 행성), `PlaceOnSurface(dir)` / `PlaceOnSurface(body, dir)`. `PlayerCameraRig`(1/3인칭, `AimRay`), `PistolWeapon.Fire(Ray)`, `PlayerInteractor`(조준 건물, E 줍기), `BuildController`(B 메뉴, 도구 상태 머신), `Hitscan.Cast`.
- `Meteor`(정적 `Active` 목록, `IDamageable`): 행성 중심으로 직선 낙하 → `Impact()` → `ImpactResolver.Resolve(body, point, radius, planetDamage)`(그 천체 위 건물만 대상, 행성 피해는 body 가 Planet 일 때만); `WaveManager`(웨이브 타이머, 운석대 `MeteorBelt.SampleDirection`, `SpawnMeteor/At`); `Debris`(정적 `All`, 생성 때 `CelestialBody.Nearest`로 자기 천체를 정해 그 중력으로 낙하 → 그 천체의 자식).
- `Building`(추상, 정적 `All`, `Body` = 부모 체인의 천체): `Extractor`(레벨별 프리팹), `Turret`(`Tick(dt)`, `Aim`, `FindTarget`). 전력: `PowerNetwork`(전선 링크 + `PowerGraph`로 연결 요소 계산, 프레임당 1회 `Refresh`, 구조 변경 시 `MarkDirty`), 순수 로직 `PowerGraph/PowerGrid`(Satisfaction = min(1, 생산/소비)). `BuildingService`(`Evaluate/EvaluateAt/HasClearance/Place/TryUpgrade`; 조준 광선과 모든 천체의 가장 가까운 교점을 지표로 삼고 `Placement.Body`가 부모가 된다), `BuildPreview`(유령), `WireView`(지표를 따라 휘는 선, 양 끝 건물이 속한 천체의 자식).
- 순수 로직(`Runtime/Core`): `EnergyMath`, `SphereMath`(구면 기하, `RaySphere`, `PushAwayFromPoles`), `MeteorBelt`, `BuildRules`.
- 입력은 `IInputSource`/`GameInput`(실제: Input System 키보드·마우스, 테스트: `FakeInput`). UI는 `HudView`가 코드로 캔버스를 만든다(`UiKit`, OS 폰트 맑은 고딕).
- 연출: `Fx`/`FxRunner`(궤적/스파크/충돌 범위, 풀링), `StarField`, `Prims`(기본 도형 메시 + 콜라이더 없는 도형 생성).

## 4. 실행 / 검증 (Unity는 한 번에 하나만)

Unity는 **프로젝트당 인스턴스 하나**만 열 수 있고 이 PC는 메모리가 빠듯하다(여유 약 1GB). 절대 병렬로 두 번 돌리지 말 것. `Tools/unity-run.ps1`은 이미 이 프로젝트를 쓰는 Unity가 있으면 끝날 때까지 기다린다.

```
powershell -NoProfile -File Tools\unity-run.ps1 -Mode compile -Tag t1 -NoGraphics     # 컴파일만 확인
powershell -NoProfile -File Tools\unity-run.ps1 -Mode build   -Tag t1 -NoGraphics     # 프리팹/머티리얼/씬 재생성
powershell -NoProfile -File Tools\unity-run.ps1 -Mode edit    -Tag t1 -NoGraphics     # EditMode 전체
powershell -NoProfile -File Tools\unity-run.ps1 -Mode play    -Tag t1 -ShotDir <폴더>   # PlayMode 전체 (그래픽 필요: -NoGraphics 금지, 스크린샷 저장)
powershell -NoProfile -File Tools\unity-report.ps1 -Tag t1 -Metrics -Errors            # 결과 요약 + [METRIC] 수치 + 컴파일 오류
```

- 로그와 XML은 `TestResults/`(git 무시)에 `<Tag>_<Mode>.log` / `_results.xml`로 남는다. 필터: `-Filter "클래스.전체이름"`.
- 새 에셋(프리팹/머티리얼/카탈로그/씬 변경)이 필요하면 코드를 고친 뒤 `build` 모드를 먼저 돌려 반영한다. 한 실행에서 컴파일 오류가 나면 Unity는 메서드를 실행하지 못하고 `error CS` 줄만 남는다.
- 단계 완료 기준: **컴파일 `error CS` 0 · `warning CS` 0, EditMode 전체와 PlayMode 전체 통과**. (`unity-report.ps1`이 보여 준다.)
- 쉘은 PowerShell 5.1이다. `&&` 불가, `Start-Sleep` 단독 대기 불가(스크립트 안은 가능). `Remove-Item`에 와일드카드를 쓰면 보호 규칙에 막힐 수 있으니 명시적 경로를 쓴다. `.ps1` 파일에 한글 리터럴을 넣지 말 것(BOM 없는 UTF-8이 깨진다). 한글 로그/XML은 `-Encoding UTF8`로 읽는다.

## 5. 테스트 규약

- 수치 검증은 `Metric.Log("...")`로 `[METRIC] ...` 한 줄을 남긴다(요약 스크립트가 모아 준다). 보고서에 쓸 수치는 반올림하지 말고 로그 값 그대로.
- PlayMode: `TestWorld.Create(tweak, withWaves, terrain)`가 실제 `GameConfig.asset` **복사본**(행성 반지름 6000m)과 `PrefabCatalog`로 세계를 만든다. 행성 표면 청크는 느려지지 않게 기본으로 꺼 두고(`terrain: false`, 충돌 구체는 그대로) 청크를 검증하는 테스트만 `terrain: true` + `world.CreateCamera()` 로 켠다(`planet.Surface.Rebuild(카메라 위치)`로 한 번에 채움). `Dispose()`로 정리. 프레임이 필요 없으면 `[Test]`에서 `Tick/Step/Advance`를 직접 호출(Update는 안 돈다), 프레임이 필요하면 `[UnityTest]`와 `yield return null`. 입력은 `FakeInput`을 `GameInput.Source`에 꽂는다(테스트 끝에 `GameInput.ResetToDevice()` — `TestWorld.Dispose`가 한다).
- 움직이는 천체가 필요한 테스트는 `TestBody`(테스트 전용 `CelestialBody`, 공전 + 자전)를 쓴다. 한 프레임 이동은 두 경로: `Step(dt)`(일반 행렬 곱 · 역행렬로 delta 를 만들어 `NotifyMoved`)와 `StepViaMoveTo(dt)`(기반 클래스 `MoveTo`, `Planet.Rotate`와 같은 경로). `Advance(dt, viaMoveTo)`로 고른다. `MoveTo`의 이동 성분은 원점에서 떨어진 천체에서만 드러나므로(행성은 원점에서 제자리 회전) 이동하는 천체 테스트는 MoveTo 경로로도 돌릴 것. 전선 확인은 `WireView.LineAt(i)`/`PreviewLine`.
- 로그에 `Debug.LogError`/예외가 나오면 PlayMode 테스트가 실패한다. 경고는 허용되지만 **컴파일 경고는 0**이어야 한다.
- 시각 확인: `VisualSmokePlayTests`가 `Assets/Scenes/Game.unity`를 불러 스크린샷(PNG)을 `METEOR_SHOT_DIR`에 저장한다(카메라를 RT에 연결하고 2프레임 대기하는 방식). 눈으로 보고 판단하되 테스트 판정은 "비어 있지 않음" 수준만. 새 시점/건물이 생기면 컷을 추가한다.
- 수치 변경으로 기존 테스트가 깨지면 **새 기준에 맞게 갱신**하고 무엇을 왜 바꿨는지 `Docs/Phase2Log.md`에 기록한다. 테스트를 지워서 통과시키지 않는다.
- 테스트 총 시간이 길어지지 않게 한다(행성이 커져도 TestWorld가 무거운 지형 생성을 하지 않도록 설계할 것).

## 6. 함정 모음 (겪은 것들)

- C# 9까지만(파일 범위 네임스페이스 불가). `using System;`과 `using UnityEngine;`을 같이 쓰면 `Random`/`Object`가 모호하니 `System.Random`, `UnityEngine.Object`로 쓰거나 `using Object = UnityEngine.Object;`.
- 설정 그룹 클래스 이름은 `*Config`(예: `PlayerConfig`). `*Settings`는 `UnityEditor.PlayerSettings`와 충돌한다.
- `EditorSceneManager.NewScene`은 방금 만든(수정 표시 없는) 에셋을 메모리에서 언로드해 참조가 끊긴다 → 씬에 연결할 에셋은 `AssetDatabase.LoadAssetAtPath`로 다시 불러온다. `PrototypeBuilder`는 연결 후 값이 비었는지 검사해 실패시킨다.
- 이미 존재하는 `GameConfig.asset`은 빌더가 **덮어쓰지 않는다**. 새 필드는 필드 초기값이 쓰이지만, 이미 있는 필드의 **기본값을 바꾸면 에셋 값은 안 바뀐다.** (2차 1B단계에서 장치가 생겼다) 기본값을 바꿀 때는 코드 기본값을 바꾸고 `Editor/GameConfigMigrations.cs`의 `Steps` 맨 뒤에 항목(버전 +1, 바꿀 필드들)을 추가한다. `build` 모드(PrototypeBuilder)가 에셋의 `schemaVersion`보다 큰 항목만 한 번씩 적용하고 저장한다(적용한 뒤 사용자가 값을 고쳐도 다시 덮어쓰지 않는다). `GameConfigMigrationTests`가 '새 에셋과 코드 기본값이 같다 / 에셋 파일에 새 값이 실제로 들어 있다'를 확인하므로 항목을 추가하면 그 테스트의 기대값도 맞춘다. 새로 만든 에셋의 `schemaVersion`은 0 으로 시작해 같은 경로로 마이그레이션을 거친다.
- **float 정밀도(2차 1B)**: 행성 반지름 6000m 에서 float 한 칸은 0.49mm(|p|=6000), 0.98mm(12000~14000), 1.95mm(20000)이다. 오차가 **쌓이는** 코드(월드 좌표에 프레임마다 델타/쿼터니언을 곱하기)만 문제이고, 한 번의 양자화는 0.01m 기준보다 훨씬 작다. 그래서 floating origin 은 도입하지 않았다(근거 수치는 Phase2Log 1B). 새 코드가 천체 위에 얹히는 객체를 만들면 '천체 로컬 좌표 저장 + 월드 포즈 재계산'을 따를 것. 큰 구와의 광선 교차는 `SphereMath.RaySphere`(double)를 쓴다(float 로 |oc|²-r² 를 빼면 지평선 근처에서 cm 오차).
- `VisualSmokePlayTests`/`PlanetPerformancePlayTests`처럼 Game 씬을 불러 쓴 테스트는 `[UnityTearDown]`에서 `GameSceneDecor.UnloadGameScene()`으로 씬을 내리고 바꾼 전역 설정(vSync/targetFrameRate/카메라 RT)도 거기서 되돌린다(본문 끝에서 부르면 중간 단정이 실패했을 때 씬이 남아 뒤 테스트가 연쇄 실패한다). 안 내리면 씬의 행성/카메라/GameManager 가 계속 살아 있어서 다음 테스트의 `CelestialBody.All`(Nearest), `Camera.main`, `GameManager.Instance` 를 오염시킨다(2차 1B에서 겪음). 카메라를 월드 좌표로 놓는 컷은 행성 자전(0.8°/초 = 반지름 6000m 에서 초당 약 84m)을 멈추고 찍는다.
- **큰 구에서 높이/반지름을 광선으로 잴 때는 방향을 double 로 정규화한다**(2차 1B 수정 라운드 11). float 단위 벡터의 길이는 1 ± 6e-8 이라 6000m 에서 반지름 오차 3.6e-4m 가 섞이고, 이는 깊이 8 청크의 고도 오차(약 2.2e-4m)와 같은 크기다. 청크 메시 높이 오차의 이론값은 칸 한 변 c 에 대해 c²/(4R)이고 코너 칸은 최대 4/3 배다(`ChunkHeightErrorTests`). 공용 도우미는 `ChunkTestUtil.RayTriangle/RayCell`.
- 지평선 컬링은 "카메라가 재선택 전까지(2m) 위로도 움직인다"를 감안해야 한다: 낮은 고도의 지평선은 높이에 가파르게 늘어(눈높이 1.65m 141m -> +2m 209m) 옆으로 움직이는 몫만 감안하면 점프/건물 위에서 지평선 띠가 빈다(`ChunkLod.CullHorizon`, `ChunkStreamerTests.MovingUpToTheReselectDistance...`).
- `GameConfig.asset` 같은 프로젝트 텍스트 파일을 정규식으로 검사하는 테스트는 줄 끝을 LF 로 통일한 뒤 검사한다(`core.autocrlf=true` 라서 checkout/clone 하면 CRLF 가 된다).
- 코루틴(`yield return null`)은 Update 뒤, LateUpdate(카메라 배치) 앞에서 재개된다. 6000m 에서는 자전 때문에 카메라가 한 프레임 전 위치로 보여 수 cm~1m 어긋나므로, 카메라 위치를 단정하는 테스트는 자전을 멈추거나(`Planet.RotationSpeedDeg = 0`) `WaitForEndOfFrame` 뒤에 읽는다.
- `Mathf.SmoothStep(from, to, t)`는 GLSL 의 smoothstep(edge0, edge1, x)가 아니라 from~to 사이를 부드럽게 보간한다(t 는 0~1). 0~1 마스크가 필요하면 `SmoothStep(0, 1, Clamp01((x - a) / (b - a)))`.
- 테스트에서 float 허용치: 6000m 좌표에서는 `Within(1e-3f)` 같은 허용치가 float ULP(0.49mm)와 비슷해져 흔들린다. 허용치는 ULP 몇 개(수 mm) 이상으로 잡는다.
- **Unity 실행 뒤 `unity-run.ps1`이 끝나지 않을 때**: Unity 가 띄운 C# 컴파일 서버(`dotnet.exe ... VBCSCompiler.dll`)가 남아서 `Start-Process -Wait`가 약 10분 붙잡힌다(컴파일 오류 뒤에 특히). Unity.exe 가 끝난 것을 확인하고 그 `VBCSCompiler` dotnet 프로세스만 종료하면 스크립트가 돌아온다. 명령 timeout 은 600000ms.
- 이 PC 의 `python3` 는 Windows 스토어 스텁이라 실패한다(`python` 사용). bash 에서 `python - <<'EOF'`로 한글/따옴표가 많은 스크립트를 쓸 때 heredoc 구분자 충돌로 깨질 수 있으니 파일로 쓰고 실행하는 편이 안전하다.
- 톤맵이 없다(블룸만). 발광 색의 최대 채널이 1을 크게 넘으면 흰색으로 잘려 색 구분이 사라진다 → 발광 피크 1.35~1.8. 환경 반사가 없는 장면이라 모든 머티리얼은 무광(스페큘러/환경반사 끔, 금속성 0). 투명은 `MaterialFactory.Transparent()` 헬퍼.
- `Physics.SyncTransforms()`가 필요하다(Auto Sync Transforms가 꺼져 있고 행성·운석이 transform으로 움직인다). `Hitscan.Cast`, `Planet.Rotate/Configure`가 이미 호출한다.
- `Destroy`는 프레임 끝에 반영된다 → 정적 목록(`Building.All`, `Meteor.Active`, `Debris.All`)에서는 즉시 제거하고 `IsDestroyed/IsAlive` 플래그를 먼저 세운다.
- `Renderer.bounds`는 회전한 상자의 AABB다. 구의 반지름은 `localBounds × lossyScale`로 잰다.
- 구체 UV 극점은 격자선이 한 점으로 모인다 → 시작점은 극에서 떨어뜨린다(`PushAwayFromPoles`).
- `PowerNetwork.Refresh`는 프레임당 한 번 + `MarkDirty` 때 다시 계산한다. 소비/생산이 매 프레임 변하는 건물은 문제없이 반영된다.
- URP 후처리는 블룸 하나만. 카메라 `renderPostProcessing`은 `GameManager.Awake`에서도 켠다.
- 조명: `GraphicsSettings`의 `m_LightsUseLinearIntensity`가 Unity에 의해 1로 바뀌었다(2차 준비 커밋 포함). 화면 밝기는 이 상태 기준으로 본다.

## 7. 2차 작업 규칙 (사용자 지시)

- 단계 순서대로. 단계마다: 컴파일 에러·경고 0 → EditMode/PlayMode **전체** 통과 → git 커밋(메시지에 단계 번호) → 다음 단계.
- 한 단계가 2회 연속 수정해도 통과가 안 되면 그 단계는 **커밋하지 말고** 원인을 기록한 뒤 "막힘"으로 표시하고, 의존하지 않는 다음 단계로 진행.
- 신규 수치는 전부 `GameConfig.asset`(코드 `GameConfig.cs`)에. 명세에 없는 모양을 추측하지 말 것 — 신규 건물은 기본 도형 임시 조합 + 발광 색으로만 구분하고 **건물마다 프리팹을 분리**(나중에 교체).
- 명세에 없는 동작은 가장 단순한 방식으로 정하고 `Docs/Phase2Log.md`의 "정한 방식"에 전부 기록.
- 보고서 형식: 요약 / 구현 / 검증 수치 / 정한 방식 / 막힘 / 커밋 목록.

## 8. Phase2Log 기록 형식

각 단계 에이전트가 끝낼 때 `Docs/Phase2Log.md`에 섹션을 추가한다(기존 섹션은 건드리지 않는다).

```
## 단계 N: 제목
- 상태: 완료 | 막힘
- 커밋: <해시> (막힘이면 "없음")
- 구현 요약:
- 정한 방식:
- 검증 수치: (Metric 로그 값 그대로)
- 갱신한 기존 테스트와 이유:
- 막힘 / 미해결:
```
