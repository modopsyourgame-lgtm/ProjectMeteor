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
| `Assets/Scripts/Editor` | `Meteor.Editor` (Editor 전용) | `PrototypeBuilder`(씬/에셋 생성), `MaterialFactory`, `PrefabFactory`, `BatchTools` |
| `Assets/Scripts/Tests/Common` | `Meteor.Tests.Common` | `Metric.Log` (수치 보고용 로그) |
| `Assets/Scripts/Tests/EditMode` | `Meteor.Tests.EditMode` | 순수 로직 테스트 |
| `Assets/Scripts/Tests/PlayMode` | `Meteor.Tests.PlayMode` | `TestWorld`, `FakeInput`, 통합 테스트, `VisualSmokePlayTests`(스크린샷) |
| `Assets/Settings` | | `GameConfig.asset`, `PrefabCatalog.asset`, URP 에셋, 블룸 볼륨 |
| `Assets/Prefabs`, `Materials`, `Meshes`, `Textures`, `Scenes` | | `PrototypeBuilder`가 만든 에셋. 실제 모델로 교체할 때 쓰는 자리 |
| `Tools` | | Unity 배치 실행/요약 스크립트 |

## 3. 핵심 클래스 지도 (1차 기준)

- `GameManager`(싱글톤 `Instance`, 실행 순서 -200): `Config`, `Catalog`, `Planet`, `MainCamera`, `Wallet`, `Power`(PowerNetwork), `Buildings`(BuildingService), `Waves`(WaveManager), `Wires`(WireView), `Player`, `Stats`, `State`(Playing/GameOver), `Toast(msg)`, `PlayerControlActive`. 테스트용 `GameManager.CreateForTests(config, catalog, withWaves)`.
- `CelestialBody`(추상, 2차 1A단계 도입): 구형 천체 공통 기반. `BodyName`, `Radius`, `Gravity`(표면 중력), `Center`, `UpAt/GravityAt/SurfacePointBelow/SurfaceDistance/SignedDistanceToSurface`, 정적 `All`(활성 천체 목록), `Nearest(point)`(표면까지 부호 있는 거리가 가장 짧은 천체), `RaycastNearest(ray, out body, out t)`, 이벤트 `Moved(Matrix4x4 delta)`(이 프레임에 천체가 자전/공전으로 움직인 강체 변환: 이전 포즈의 월드 점 -> 새 포즈의 월드 점), `protected NotifyMoved/MoveTo(pos, rot)`. 건물·착지한 파편·전선은 천체의 **자식**이라 따라 움직이고, 플레이어/낙하 중 파편은 `Moved`로 따라 움직인다. **코드에서 "행성"을 직접 쓰지 말고(Planet.Current, GameManager.Planet) 천체를 받거나 `CelestialBody.Nearest`/`Building.Body`로 찾을 것.** 행성 전용인 곳(HUD 생명력, 추출기 출력, 운석의 충돌 대상)만 `Planet`.
- `Planet`(`CelestialBody` 상속, `Planet.Current`): `Life/MaxLife`, `RotationSpeedDeg`, `Axis`, 이벤트 `LifeChanged/Died`, `Rotate(deg)`(`MoveTo`로 `Moved` 발행), `ApplyDamage`. 기존 `Rotated(Quaternion)` 이벤트는 없어졌다.
- `PlayerController`: Rigidbody 없는 키네마틱 컨트롤러. `Step(dt, move, jump, yawDeltaDeg)`로 구면 위를 대원 호 회전으로 이동(고도 유지), 중력/점프, 건물과는 `ComputePenetration`. 서 있는 천체 `CurrentBody`(기본 행성), `PlaceOnSurface(dir)` / `PlaceOnSurface(body, dir)`. `PlayerCameraRig`(1/3인칭, `AimRay`), `PistolWeapon.Fire(Ray)`, `PlayerInteractor`(조준 건물, E 줍기), `BuildController`(B 메뉴, 도구 상태 머신), `Hitscan.Cast`.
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
- PlayMode: `TestWorld.Create(tweak, withWaves)`가 실제 `GameConfig.asset` **복사본**과 `PrefabCatalog`로 작은 세계를 만든다. `Dispose()`로 정리. 프레임이 필요 없으면 `[Test]`에서 `Tick/Step/Advance`를 직접 호출(Update는 안 돈다), 프레임이 필요하면 `[UnityTest]`와 `yield return null`. 입력은 `FakeInput`을 `GameInput.Source`에 꽂는다(테스트 끝에 `GameInput.ResetToDevice()` — `TestWorld.Dispose`가 한다).
- 움직이는 천체가 필요한 테스트는 `TestBody`(테스트 전용 `CelestialBody`, 공전 + 자전)를 쓴다. 한 프레임 이동은 두 경로: `Step(dt)`(일반 행렬 곱 · 역행렬로 delta 를 만들어 `NotifyMoved`)와 `StepViaMoveTo(dt)`(기반 클래스 `MoveTo`, `Planet.Rotate`와 같은 경로). `Advance(dt, viaMoveTo)`로 고른다. `MoveTo`의 이동 성분은 원점에서 떨어진 천체에서만 드러나므로(행성은 원점에서 제자리 회전) 이동하는 천체 테스트는 MoveTo 경로로도 돌릴 것. 전선 확인은 `WireView.LineAt(i)`/`PreviewLine`.
- 로그에 `Debug.LogError`/예외가 나오면 PlayMode 테스트가 실패한다. 경고는 허용되지만 **컴파일 경고는 0**이어야 한다.
- 시각 확인: `VisualSmokePlayTests`가 `Assets/Scenes/Game.unity`를 불러 스크린샷(PNG)을 `METEOR_SHOT_DIR`에 저장한다(카메라를 RT에 연결하고 2프레임 대기하는 방식). 눈으로 보고 판단하되 테스트 판정은 "비어 있지 않음" 수준만. 새 시점/건물이 생기면 컷을 추가한다.
- 수치 변경으로 기존 테스트가 깨지면 **새 기준에 맞게 갱신**하고 무엇을 왜 바꿨는지 `Docs/Phase2Log.md`에 기록한다. 테스트를 지워서 통과시키지 않는다.
- 테스트 총 시간이 길어지지 않게 한다(행성이 커져도 TestWorld가 무거운 지형 생성을 하지 않도록 설계할 것).

## 6. 함정 모음 (겪은 것들)

- C# 9까지만(파일 범위 네임스페이스 불가). `using System;`과 `using UnityEngine;`을 같이 쓰면 `Random`/`Object`가 모호하니 `System.Random`, `UnityEngine.Object`로 쓰거나 `using Object = UnityEngine.Object;`.
- 설정 그룹 클래스 이름은 `*Config`(예: `PlayerConfig`). `*Settings`는 `UnityEditor.PlayerSettings`와 충돌한다.
- `EditorSceneManager.NewScene`은 방금 만든(수정 표시 없는) 에셋을 메모리에서 언로드해 참조가 끊긴다 → 씬에 연결할 에셋은 `AssetDatabase.LoadAssetAtPath`로 다시 불러온다. `PrototypeBuilder`는 연결 후 값이 비었는지 검사해 실패시킨다.
- 이미 존재하는 `GameConfig.asset`은 빌더가 **덮어쓰지 않는다**. 새 필드는 필드 초기값이 쓰이지만, 이미 있는 필드의 **기본값을 바꾸면 에셋 값은 안 바뀐다.** 기본값을 바꿀 때는 에셋 값도 함께 갱신(Editor 스크립트/SerializedObject)하고, 코드 기본값도 같이 맞춰 새 에셋·테스트와 일치시킨다.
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
