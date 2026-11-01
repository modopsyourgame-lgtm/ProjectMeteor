# 6차 4단계 지도·나침반 — 읽기 전용 사전 설계

상태: **미구현·미검증 후속 계획**. 6차 2단계 제품/회귀 게이트 중 기존 코드를 읽고 작성했다. 3단계 인벤토리는 아직 구현되지 않았으므로 I 화면/핫바/공용 EventSystem 연결은 잠정 계약이다. 이 문서는 제품 구현 승인이나 완료 증거가 아니다. 기존 제품/시험/문서는 수정하지 않았고 Unity도 실행하지 않았다.

## 1. 원문 범위와 최소 구조

원문은 M으로 여닫는 3D 단순 구 지도, 드래그 회전/휠 확대, 시간 계속, 현재 위치/바라봄/HQ/건물/소행성 현재 궤도/이번 판 사용자 marker, 지도 지표 좌클릭 추가·우클릭 삭제, 상단0~360 나침반/HQ·marker 아이콘과 거리를 요구한다. 실제 지표 LOD/숲/청크/전투를 지도 안에 다시 돌리거나 제작/저장·불러오기/자동 이동을 추가하지 않는다. 지도/아이콘의 색·형태·정확한 크기는 미정이며 새로운 아트 형태를 추측하지 않는다.

가장 작은 분리안:

- `Core/CompassMath.cs` 또는 `MapMath.cs`: 북/동/방위/목표 접선/거리/지도 구 교차를 순수 값으로 계산한다. 기존 SphereMath/SurfaceNav/OrbitMath를 우선 재사용한다.
- `Game/MapMarkers.cs`: GM이 소유하는 비정적 session 목록. marker ID와 `CelestialBody + body-local unit direction`만 저장하고 열고 닫아도 유지한다. Restart/새 GM/씬 정리 때 폐기하며 PlayerPrefs나 파일에는 쓰지 않는다.
- `UI/MapController.cs` + `MapView.cs`: 입력·커서/modal과 단순 구/궤도/표식 표시만 맡는다. 실제 천체/건물/카메라를 움직이지 않는다.
- `UI/CompassView.cs`: 일반 HUD 안에서 방위띠·HQ·사용자 marker를 표시한다. 단순 아이콘/선/라벨을 기존 UiKit/HudCanvasScaler/HudLayout으로 만든다.

별도 static 대상 registry는 필요 없다. 현재 `gm.Headquarters`, `Building.All`, `gm.Asteroids`, marker 목록을 재사용한다. 지도는 건물/자원/적을 Instantiate하지 않는다. 지도 구에 Planet/Asteroid/Building 컴포넌트나 게임 충돌체를 달지 않는다.

## 2. 현재 코드 지도와 좌표 규칙

| 기존 파일/API | 재사용 및 주의 |
| --- | --- |
| Planet.Axis / Configure / RotationAtSpin | Axis는 기울어진 **월드 자전축**이고 Planet 루트는 항등 회전에서 시작한다. `planet.transform.up`은 북의 대체값이 아니다. |
| CelestialBody.Center / CenterExact / Radius / UpAt | 관찰자의 지표 up과 천체별 위치를 얻는다. 소행성 CenterExact는 double 해석 위치다. |
| Planet.Rotate / CelestialBody.Moved | 지표 위치는 시간 배속에도 움직인다. 월드 점을 marker에 고정 저장하지 않는다. |
| Asteroid.CenterD / OrbitIndex / Orbit / PhaseDeg / OrbitRadius | 현재 소행성 위치는 이 값으로 읽고, 궤도는 OrbitMath의 실제 plane basis/공전 설정으로 그린다. 소행성은 자전하지 않는다. |
| OrbitMath.ReferenceDirection / PlaneBasis / Position | 기울어진 Planet.Axis, 승교점/기울기/위상/주기를 그대로 재사용한다. 지도 표시 때문에 실제 Asteroid.UpdateOrbit를 추가 호출하지 않는다. |
| SphereMath.RaySphere / SurfaceDistance / SurfaceRotation | 단순 구 picking/표면 위치/기하에 재사용 가능. RaySphere는 입력 방향이 정규화되어야 한다. |
| SurfaceNav.ArcDistance / TangentToward / Advance | 가까운 점에서도 안정적인 double atan2 호 거리와 대원 접선을 재사용한다. A*/장애물/안전 재배치는 지도에 필요 없다. |
| PlayerController.CurrentBody / transform / Up | on-foot의 천체/위치/지표 방향. F5에서도 CurrentBody는 유지되므로 같은 천체 거리의 높이 무시 정책을 명시한다. |
| PlayerCameraRig.AimRay / Pitch / Mode | 실제 보는 방향은 최신 AimRay 또는 현재 시점으로부터 얻는다. LateUpdate 전 낡은 카메라 자세를 다시 쓰지 않는다. |
| SpaceshipSystem.IsPiloting / Ship.Position / LandedBody / NearestBody | 탑승 중 Player.CurrentBody는 null이다. 지도 위치는 실제 ship Position, 북 기준 지표 frame은 LandedBody 또는 NearestBody가 필요하다. |
| gm.Headquarters / Building.Body / HitPosition / transform | HQ는 현재 등록된 살아 있는 객체를 사용한다. 사망/씬 정리의 Unity fake-null을 안전하게 처리한다. |

marker 월드 위치는 `body.CenterExact + body.rotation * (localDirection * body.Radius)`로 매 표시 프레임 계산한다. 천체는 루트 scale1이라는 기존 계약을 따른다. 실제 body-local 좌표와 map-user 회전 좌표를 혼합하지 않는다.

## 3. 나침반의 방위와 대원 안내

관찰자의 단위 지표 방향을 U, 행성 자전축 월드 북을 A라 하면 다음이 최소 규칙이다.

- 북 접선 N은 `A - U*(A·U)`의 정규화다. 소행성에서도 A는 **같은 gm.Planet.Axis**다.
- 동쪽 E는 `U × N`이다. 정상 관찰 방향 F를 지표 접평면에 투영하고 `atan2(F·E, F·N)`을0~360으로 감싼다. 0=북,90=동,180=남,270=서다.
- 같은 천체 목표의 초기 안내 방향은 targetDirection을 U 접평면에 투영한 대원 접선이다. 목표의 월드 직선 벡터를 평평한 지도 XZ에 투영해 고정하는 방식은 쓰지 않는다.
- 띠에서 목표의 상대각은 현재 heading과 target tangent 사이의 부호 있는 최단 각(-180~180)이다. 359↔0 경계에서 아이콘이 반대편으로 튀지 않아야 한다.
- HQ는 표시 창 밖이면 해당 방향 가장자리에 clamp하고 거리 라벨을 유지하는 안을 제안한다. 사용자 marker도 같은 각도·거리 규칙을 사용한다. 겹친 여러 아이콘의 표시 우선순위/줄 배치는 후속 UI 계약에서 정한다.
- 목표가 현재 위치면 거리0이며 안내 방향은 불필요하다. 정확한 대척점은 최단 대원이 유일하지 않으므로 결정적 접선을 택한다. 극점에서는 북 투영이0이므로 같은 Planet.Axis와 OrbitMath.ReferenceDirection을 이용한 결정적 기준을 문서화한다. 수직으로만 보는 경우 마지막 유효 heading 또는 플레이어 tangent forward를 사용하고 NaN을 표시하지 않는다.

`중앙 맞추고 직진` 검증은 같은 천체의 합법 지표 위치에서 목표 접선으로 자세를 한 번 맞춘 뒤, 실제 PlayerController의 평행 이동/대원 걷기로 목표까지 도달하는지로 한다. 지도나 나침반이 Player를 회전/이동시키거나 SurfaceMover로 우회하지 않는다. 장애물 회피는 원문대로 없다. 다른 천체까지 걸어서 도달할 수 있다는 주장은 하지 않는다.

거리 정책 제안:

- 같은 `surface observer body`이면 중심 방향 사이 호 거리 `R * atan2(|u×v|,u·v)`로 높이를 무시한다.
- 다른 천체 또는 우주 비행이면 현재 월드 점 사이 직선 거리다. CenterExact/DVec3를 사용해 공전/먼 좌표 오차를 줄인다.
- on-foot는 Player.CurrentBody, 착륙 탑승은 Ship.LandedBody를 surface observer body로 쓴다. 비행 중 Ship.NearestBody는 나침반 up 계산에만 쓰고 surface observer body는 null로 두는 안이 단순하다. `NearestBody`와 `같은 천체 지표에 있음`을 같은 의미로 쓰지 않는다.
- F5는 CurrentBody를 유지하는 현재 구조이므로 같은 body 호 거리를 표시하되 높이를 무시하는 정의를 명시한다. 이를 비행 직선 거리로 바꾸려면 최종 계약에서 별도 결정한다.

공개 순수 API 후보(아직 확정 아님)는 `TryCompassFrame(up, northAxis, out north, out east)`, `Heading(up, forward, northAxis, fallback)`, `BearingDelta(up, forward, targetDirection)`, `SurfaceDistance(localA,localB,radius)`, `Distance(observer,target)`다. 값이 정의되지 않는 경우의 bool/유효성도 함께 반환해 임의0°로 정상 안내인 척하지 않는다.

## 4. 3D 지도 표시와 picking의 최소안

- 재사용 구 메시/기본 재질로 만든 행성/소행성 표시와 기존 LineRenderer로 만든 궤도를 별도 map root 아래 둔다. 실제 지표/숲/실제 모델 상세는 복제하지 않는다.
- `world -> map`은 Planet.CenterExact를 뺀 상대 좌표를 Planet.Radius로 정규화하고 사용자 회전 하나를 적용하는 rigid transform으로 정의한다. 건물/HQ/사용자 marker는 현재 천체 pose를 거친 월드 점에 똑같은 변환을 적용한다. 소행성은 실제 현재 CenterD/Radius, 궤도는 같은 scale/basis를 쓴다.
- 지도 드래그는 map root의 사용자 회전만 바꾼다. 실제 Planet rotation/PlayTime/player/camera를 바꾸지 않는다. 휠은 map camera의 투영/거리만 설정 범위 안에서 바꾼다. 확대·회전 감도/최소·최대 zoom/표시 크기/삭제 pick 반경/레이아웃 수치는 GameConfig에 둔다. 임시 숫자를 여기서 확정하지 않는다.
- 단순 orthographic map camera+RenderTexture+RawImage가 작은 구현안이다. 현재 궤도까지 들어오도록 초기 view를 맞추고 가까이 확대할 수 있게 한다. 지도 카메라는 MainCamera tag를 사용하지 않는다.
- 현재 TagManager에는 별도 Map 레이어가 없다. 전용 Map layer를 하나 지정하고 map camera는 그 비트만, main camera는 그 비트를 제외하도록 한다. **별도 Scene을 만드는 것만으로 camera 렌더링이 격리되지는 않는다.** 사용 중인 카메라 mask의 나머지 비트는 보존하고 map 정리 시 자신이 바꾼 비트/RT/재질/메시를 복구·폐기한다.
- map geometry에는 게임 collider를 만들지 않는다. RawImage 포인터 좌표를 RectTransformUtility로 실제 viewport UV로 변환하고, map camera의 ray와 표시한 구들의 해석 교점 중 가장 가까운 유효점을 고른다. 구 mesh transform을 역변환한 방향이 저장할 **실제 body-local direction**이다. sky/화면 밖/궤도선만 클릭하면 marker를 추가하지 않는다.
- map에 표시한 천체 지표 전체에 같은 marker 저장 API를 사용할 수 있다. 행성만 추가 허용할지 소행성도 허용할지는 구현 전 계약에서 확정한다. 데이터는 처음부터 body+localDirection으로 두면 양쪽을 지원할 때 다시 바꿀 필요가 없다.
- 우클릭 삭제는 포인터 가까운 사용자 marker만 고른다. HQ/건물/소행성 아이콘은 삭제 대상이 아니다. ID를 저장해 목록 index 변경으로 엉뚱한 marker를 지우지 않는다.
- pointer-down 후 임계 이상 이동한 것은 회전 drag이며 pointer-up에서 marker도 추가하지 않는다. 반대로 짧은 클릭은 한 번만 추가한다. 임계/삭제 허용 반경은 명시 설정값으로 검사한다. RawImage의 실제 종횡비/UV, Canvas overlay/camera의 eventCamera, RT y축을 올바르게 처리해야 한다.
- M이 닫혀 있으면 별도 카메라 렌더/RT 갱신을 멈춘다. marker 데이터와 마지막 사용자 회전/zoom은 이번 판에만 유지한다. 열려 있으면 현재 body/궤도/위치 표시는 실제 렌더 프레임당 한 번 갱신하며 x64 하위 스텝마다 UI를 다시 만들지 않는다.

잠정 session API 후보: `MapMarkers.Add(CelestialBody,Vector3 localDirection) -> int`, `Remove(int) -> bool`, `IReadOnlyList<MapMarker> Entries`, `Version`; `MapController.IsOpen/Open/Close/HandleInput`; `MapView.TryPickSurface(Vector2 screenPoint,out CelestialBody,out Vector3 localDirection)`; `CompassView.RefreshNow(observer)`.

## 5. I/F10/M, 커서, 실제 시간

현재 F10 SettingsMenu는 Time.timeScale=0을 쓰므로 M에 그대로 적용하면 안 된다. 3단계 사전안처럼 입력 억제/modal/커서 보관·복원만 재사용하고, 지도는 Time.timeScale을 바꾸지 않는다. M open/close는 GM의 actor 입력/일반 FirePressed 재잠금보다 먼저 처리한다. Map이 열려 있어도 SimulationLoop/PlayTime/적/소행성/자동 결제는 계속 진행한다.

3단계 구현 후 맞출 잠정 규칙:

- Settings/Inventory/Map은 한 화면만 열린다. F10은 gameplay 화면을 닫고 설정을 연다. I/M 전환 우선순위는 한 공용 입력 라우터에서 한 번 결정한다.
- modal 중 좌클릭/우클릭/휠/마우스 이동은 지도 UI용이며 사격/건설/철거/채집/시점 회전/핫바로 새지 않는다. 문을 닫는 클릭/Esc/M도 같은 프레임 월드 입력으로 재사용하지 않는다.
- 닫을 때 기존 LockCursor/cursorLockFrame 경로를 써 그 프레임 발사/설치 누출을 막는다. 열기 전 풀린 커서였으면 그 상태로 복원한다. 사망/탑승/GameOver의 닫기 규칙도 공용 controller에서 확정한다.
- 공용 EventSystem/InputSystemUIInputModule은 세션에 하나만 둔다. 현재 Settings는 자신이 만든 EventSystem을 Close 때 끄므로, 3단계에서 공용화되지 않으면 지도 추가 전에 수정이 필요하다. UiKit의 기본 raycastTarget=false를 고려해 map 입력 영역/버튼만 포인터를 받게 한다.

나침반은 현재 HudView의 Update 값 갱신과 별개로, 최신 시점이 놓인 뒤의 LateUpdate 표시 경로를 재사용하는 편이 맞다. 현재 탐지 marker가 PlayerCameraRig/Ship camera 이후 LateUpdate에서 투영하는 구조다. 같은 프레임의 새 pitch/카메라와 이전 frame heading을 섞지 않는다.

## 6. 레이아웃·독립 oracle·시험 영향

현재 HudLayout은 TopCenter(행성 HP)640×92, TopLeft460×124, TopRight430×92, 우상단 Status, 좌하단 Vitals 등을 순수 UiBox로 정의하고 여섯 해상도에 전체 겹침 검사를 한다. 단순히 TopCenter 아래에 폭640 띠를 더하면 4:3에서 큰 Status와 가로로 겹칠 수 있다. 중앙 띠의 폭을 현재 캔버스 중앙에서 좌/우 패널까지 남은 거리로 제한하고 HP 아래 여백을 명시해야 한다. 좌하단 player HP뿐 아니라 상단 planet HP와도 겹치지 않게 한다. 정확한 배치 수치는 후속 GameConfig/UI 계약에서 정한다.

새 geometry 독립 시험:

- 북축=월드 Y인 표본과 실제 기울어진 Planet.Axis에서 N/E/S/W(0/90/180/270),359↔0, 다른 반지름/천체 회전, 극/대척점/동일점/수직 look/비유한 입력을 검사한다. 독립 double 벡터/atan2를 oracle로 쓰고 생산 Heading을 expected 계산에 다시 쓰지 않는다.
- 소행성에서 그 루트 up을 북으로 쓰는 음성 변이가 실패하도록 Planet.Axis와 asteroid.transform.up이 다른 실제 사례를 둔다.
- 같은 body 두 점의 정밀 호 거리와 다른 body 직선 거리를 각각 독립 계산한다. 0/가까운 점/90°/대척/높이/12000m 공전 중심을 포함하며 chord와 arc가 분명히 다른 양성 사례를 둔다.
- 목표 접선으로 실제 PlayerController 자세를 맞추고 보행만으로 여러 임의 출발/목표에 도달시키며 경로가 해당 대원 평면에 남는지 검사한다. A*/안전 relocation/텔레포트로 도달 판정을 만들지 않는다. x1/8/64에서 게임 시간 기준 결과를 비교한다.
- 실제 map RT의 알려진 표면점/현재 소행성을 screen 좌표로 독립 투영해 클릭한다. 저장 localDirection/현재 world point를 별도 ray/구 계산과 비교한다. map 회전/zoom 후에도 같은 지표점 역변환, 지구 뒤쪽/sky/viewport 밖/drag와 click 구분, 사용자 marker만 삭제, 중복 클릭1회, open/close 유지·Restart 초기화를 검사한다.
- 실제 PlayTime을 진행해 planet spin/asteroid orbit/HQ/건물 아이콘이 현재 기하와 일치함을 검증한다. 화면을 연 동안 PlayTime/파편/적/자원 재생이 진행되고 시간 배속도 유지되는 실제 루프 사례를 둔다.

시각/입력 회귀:

- 기존 1280×720/1920×1080/2560×1440/1024×768/2560×1080/3440×1440 배열을 유지한다. pure HudLayout과 실제 RT+Canvas world corners를 각각 검사한다. 나침반/HP/Status/3단계 핫바의 전체 panel 목록을 확장하고 기존 panel을 목록에서 빼서 통과시키지 않는다.
- M 화면 내부 요소와 실제 클릭 영역/아이콘/거리 라벨을 여러 zoom/회전/21:9에서 촬영한다. modal이 기존 HUD를 의도적으로 덮거나 숨기는 정책은 일반 HUD 비겹침과 구분해 계약에 명시한다. PNG nonblank만으로 지도 위치 정확성을 증명하지 않는다.
- HQ가 시야 반대편일 때도 아이콘/거리 양성, 같은/다른body 라벨, 아주 긴 거리, marker 여러 개, 높은/낮은 pitch, on-foot/착륙/우주 비행/사망/GameOver를 다룬다.
- 최신 HudLayout의 panel 수는 현재12에서 **3단계 결과를 기준으로** 나침반을 더해 갱신한다. HudLayoutTests/HudLayoutPlayTests/HudAllocation/HudStatus/SettingsMenu/CursorLock/Build/Gather/Pistol/GameInput/FakeInput 시험 영향을 확인한다. 기존 마우스 회전·우주선 조종·power 동작은 바꾸지 않는다.
- idle에는 저장소/문자열/아이콘을 다시 만들지 않는다. 각도는 부드러운 위치만 갱신하고, 방위 숫자/거리 문구는 정수 캐시키가 바뀔 때만 작성한다. 기존 allocation 양성 대조를 유지해 열린/닫힌 지도와 나침반의 실제 CPU/GC를 따로 보고한다. 아직 성능 수치나 통과 주장은 없다.

## 7. 후속 소유 경계 제안

- root/shared: GameConfig map/compass 그룹과 migration, GameManager session markers/입력 우선순위, Map 레이어/기본 asset·씬 연결, 3단계 공용 UI lifetime 연결, Unity/문서/커밋.
- geometry/runtime: 순수 Compass/Map 기하, marker store, 월드/body-local/map 좌표 변환. 기존 SphereMath/SurfaceNav/OrbitMath를 변경하기보다 필요한 wrapper만 추가한다.
- UI: GameInput/FakeInput M·drag 포인터, MapController/View, CompassView, HudLayout/HudView 연결·정수 캐시·camera/RT 수명. 3단계가 같은 파일을 만지므로 커밋 후 소유를 다시 확정한다.
- independent tests: double geometry oracle, 실제 입력/시간 계속/커서 누출/표시 geometry, 레이아웃/21:9/실제 PNG/할당 양성 대조.

구현 전 확정할 점은 marker 추가 가능한 천체, 극/대척점 fallback, flying observer의 surface-body 정의, HQ edge-clamp와 다중 marker 표시, 지도/인벤토리/설정 전환 우선순위, 실제 map layer와 zoom/레이아웃 수치다. 새 모양/모델/자동 길찾기/저장 기능은 이 계획에 포함하지 않는다.
