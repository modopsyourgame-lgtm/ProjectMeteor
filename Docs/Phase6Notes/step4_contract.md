# 6차 4단계 계약 — 독립 지도·나침반

## 2026-11-02 통합 재개 계약 (아래 과거 계약보다 우선)

- 3단계513ce49(Edit747/747·Play1140/1140·출시 스크립트 포함C#0/0) 위에 stash e2ee210의 변경을3-way로 병합한다. ProjectMeteorP6Map 폴더/브랜치와 모든 stash는읽기전용으로 보존한다. 문서의 기존 이력은 덮어쓰지 않는다.
- schema32 Inventory를 유지하고33 Map을 추가한다. 두 그룹의 사용자 정의/명시0을 보존하고31→33,32→33,재적용을 독립 시험한다. GameConfig.asset는옛 map32버전으로 덮지 않고build에서병합결과를직렬화한다.
- 입력 우선순위는 F10 > M > I다. 각 모달은동시에열리지않고가용성이확인된전환만다른모달을닫는다. 직접Open도같은규칙을적용하며드래그를취소한다. 우주선탑승중I는열리지않고열린지도를불필요하게닫지않는다. B닫힘1~9/휠은실제핫바를유지한다. ToolActionBlocked는Inventory/Map의열림및held-fire해제대기를OR한다. 보행/우주선물리는계속진행한다.
- 나침반은숫자/아이콘/거리3행으로분리한다. 숫자20·아이콘12·거리16·간격2를MapConfig에두고요구최소높이52를계산한다. 저장custom compassHeight는변경하지않으며실제높이만최소요구높이이상으로한다. 기본HP는top62/height60으로옮겨font24·HP값·바를보존하고기존Status top124와겹치지않게한다. 큰custom설정의화면제약은숨기지않는다.
- 시야밖HQ/표식도원래방위에따라좌우끝에고정한다. icon과모든숫자/거리Text의실제사각형교차0을검사한다. 밀집사용자표식은기존묶음+nearest거리/count를사용하고전체ID/거리는지도목록에보존한다. HQ는항상구별가능하고그거리도표시한다. 눈금숫자를아이콘때문에숨기는방식이나그리기순서만바꾸는방식은사용하지않는다.
- 통합R2: float 정규화로 같은 후방 위치가 ±180 양쪽으로 갈리는 경계는 target 표시만 `compassRearSeamDegrees=.001°` 안에서 -180°로 통일한다. 시야 밖에만 적용하고 0은 OFF, 잘못된 음수/비유한 값은 기본으로 표시, 과대값은 MapConfig의 기술 상한1°로 표시만 제한한다. 저장 사용자값·순수 방위/거리/눈금·지도 picking은 바꾸지 않는다. 이는 작은 후방 tie 범위 정책이며 모든 근접 좌표 정밀도를 고치는 주장은 아니다.
- 기존6해상도검사를유지하며필수1280x720/1920x1080/2560x1440/2560x1080/3440x1440모두실제PNG를저장한다. 좌/우clamp·밀집표식·지도닫힘/열림·가방열림을포함해내부Rect전수교차와14패널/인벤토리비겹침을검사한다. 양성대조로고의겹침검출도확인한다.
- 소유: root는가져오기·문서·Unity·커밋/독립검토, runtime담당은GameConfig/Migrations/GM/GameInput/SettingsMenu/TestWorld, UI담당은MapConfig/HudCompass/HudLayout/HudView/MapController/View/Pointer/InventoryController/Pistol/Gather와UI·기존레이아웃시험, tests담당은MapMath/Compass/Input시험·마이그레이션/기존schema시험이다. 다른소유파일은조율후수정한다.
- 새수치/GameConfig·기존서비스재사용·기대값/오차기준완화금지를유지한다. 이번재개수정2회연속실패시커밋/다음단계없이중단한다. compile/build/출시컴파일·전체Edit/Play/직접PNG·독립검토후SUL[6차-4단계]로커밋한다.

통합 최종 결과: 2026-11-02 R2 compile/build0/0, 실제 출시 컴파일 포함 전체Edit774/774·전체Play1170/1170, 집중76/76 통과. 아래는 이전 독립 실행 이력이며 현재 통합 결과와 구분한다.

작성 시점은 구현 전이며 최종 R2 compile/build0/0·전체Edit748/748·전체Play1142/1142는 통과했다. 다만 최종 촬영/독립 검토에서 HQ/사용자 아이콘이 나침반 방위·거리 숫자를 덮는 결함이 남아 시각 검토 막힘·미커밋이다. 보정2회 상한에 따라 추가 수정하지 않는다. 결과의 권위 기록은 Phase6Log.md/Phase6Report.md다. 3단계도 R2 전체Play1139/1140으로 막힘이다. 원본 C:/Unity/ProjectMeteor의 WIP와 stash19f26a2d44ec3b70c3749222964bea817cd64c4f를 보존했다. 이 단계는 clean46b03c6에서 분리한 C:/Unity/ProjectMeteorP6Map, codex/phase6-map-independent의 별도 WIP이며 main에 병합하지 않았다. I/핫바 통합과 5/6단계 경제·난이도 인증은 미완료다.

## 공유 파일과 숫자

- 독립 기준 schema31 다음 마이그레이션32를 지도 WIP에 사용했다. 인벤토리 WIP의32와 충돌하지만 둘 다 미커밋이다. 후속 통합 시 실제 먼저 커밋할 단계에32, 다음에33을 배정하고 두 그룹 사용자 필드를 모두 보존한다. 지도32가 이미 출시됐다는 초기 전제는 최종 미커밋으로 철회한다.
- GameConfig.map의 MapConfig가 새 표시/조작/RT 수치를 보관한다. panelWidth1100/panelHeight760/listWidth200/padding16, renderTextureSize1024/mapLayer30, initialZoom1.1/minZoom0.25/maxZoom4/zoomStep0.15, dragDegreesPerPixel0.25/dragThresholdPixels5/markerPickPixels12, iconSize12/orbitSegments96/orbitLinePixels1, compassWidth640/compassHeight20/compassTop2/compassFontSize16/compassMarkerFontSize13/compassFovDegrees180/compassTickDegrees30이다. 사용자 값과 명시0을 마이그레이션이 덮지 않는다.
- root는 GameConfig/마이그레이션32, MapTypes(MapObserver/MapMarker), GM.MapMarkers/MapUi/ToolActionBlocked/TryGetMapObserver/ConsumeUiInput/공용EventSystem/커서 재잠금, Settings와 Map 전환, FakeInput.MapPressed, TagManager.Map30을 먼저 작성한다.
- runtime 소유는 Core/CompassMath.cs, Core/MapMath.cs, Game/MapMarkers.cs다. UI 소유는 GameInput.MapPressed, MapController/MapView/MapPointerSurface/HudCompass, HudLayout/View와 Pistol/Gathering의 ToolActionBlocked 연동이다. 독립 시험 소유는 Phase6MapMathTests(Edit), Phase6MapCompassPlayTests(Play), 기존 P5Flow schema 단정 갱신이다. UI 시험/촬영/기존 레이아웃 갱신은 UI 소유다. root가 Unity와 문서/커밋을 맡는다. 다른 소유 파일을 바꿀 때 먼저 조율한다.

## 공개 데이터와 기하

- readonly MapObserver는 Position(DVec3), SurfaceBody/FrameBody(CelestialBody), Forward(Vector3)다. on-foot/F5는 CurrentBody를 두 body로, 착륙선은 LandedBody를 두 body로, 비행선은 SurfaceBody=null/FrameBody=NearestBody로 쓴다. Forward는 최신 실제 카메라이고 HUD Late30은 카메라/우주선 배치 뒤다.
- readonly MapMarker는 Id/Body/LocalDirection이다. 비정적 GM 소유 MapMarkers는 Entries(IReadOnlyList)/Version, TryAdd(body,localDirection,out id), Remove(id), Clear를 제공한다. 유한한 비영 방향만 정규화하며 실패 시 불변이다. 세션 중 ID를 재사용하지 않고 개수 상한을 추가하지 않는다. 실제 활성 천체의 지표 전부를 허용하며 월드 점을 저장하지 않는다.
- CompassMath: TryFrame(up,northAxis,out north,out east), TryHeading(up,forward,northAxis,out degrees), TrySurfaceBearing(up,targetUp,northAxis,out tangent,out degrees), DeltaDegrees(heading,bearing)다. 북은 Planet.Axis를 접평면에 투영하고 동은 up×north다. 극점은 OrbitMath.ReferenceDirection, 정확한 대척점은 결정적 북 접선, 동일점은 bearing없음, 수직 look은 false/화면의 마지막 유효 heading을 쓴다. 상대각은[-180,180)이다.
- MapMath: SurfaceDistance(radialA,radialB,double radius), SurfacePoint(DVec3 center,Quaternion rotation,double radius,Vector3 localDirection), ToMap(DVec3 world,DVec3 origin,Quaternion rotation,double worldUnitsPerMapUnit), ToWorld(Vector3 map,DVec3 origin,Quaternion rotation,double worldUnitsPerMapUnit), TryPickSurface(Ray mapRay,Vector3 mapCenter,float mapRadius,Quaternion bodyToMap,out float rayDistance,out Vector3 localDirection)다. 기존 SurfaceNav/OrbitMath/DVec3를 재사용한다. SphereMath.RaySphere는 단위float광선 전용이므로 지도 picker만 비단위 입력·접선의 double 일반이차식을 사용한다. 다른 충돌 시스템을 복제하지 않는다. float로 내리기 전 행성 중심을 double로 뺀다.
- 같은 SurfaceBody는 높이를 무시한 double atan2 대원거리, 다른 천체와 우주 비행은 double 직선거리다. F5는 기존 CurrentBody 계약에 따라 높이를 무시한다. 중앙 표식으로 맞춘 뒤 실제 보행이 같은 대원을 따라가는지 검사한다. A*/자동회피/순간이동은 추가하지 않는다.

## M 화면과 나침반

- 단순 구/선/단순 UI만 만든다. 지도 전용 layer30/직교 camera/RT를 사용하고 실제 MainCamera는 해당 비트만 빼고 종료 시 그 비트만 복원한다. 게임용 천체/건물/숲/충돌체를 복제하지 않는다. 지도 구/선에는 Collider가 없다. 닫으면 지도 camera 렌더를 끄고 해제 전에 targetTexture를 분리한다. HUD-first/camera-first 파괴도 idempotent하게 처리한다.
- 지도 변환은 현재 Planet.CenterExact를 원점, Planet.Radius를 단위로 쓰며 사용자 회전을 분리한다. 현재 소행성 위치/궤도는 실제 OrbitMath와 현재 body pose를 읽는다. 표시 때문에 공전/자전을 추가 진행하지 않는다.
- RawImage 실제 rect/UV에서 지도 camera ray를 만들고 표시 구들 중 가장 가까운 해석 교점을 고른다. 짧은 좌클릭은 지표 marker1개 추가, 임계 이상 drag는 회전만, 우클릭은 가까운 사용자 marker만 삭제한다. HQ/건물은 삭제하지 않는다. UI scroll만 확대하고 목록 스크롤이 지도 확대에 중복 전달되지 않게 한다.
- MapController는 Init/HandleInput/Open/Close/RefreshNow, IsOpen/BlocksToolAction/Canvas/MapRect/View를 제공한다. MapView는 Camera/ViewportRect/BodyVisual(body) 등 실제 표시 관찰을 공개한다. 시험용 순간이동/정답 투영 mutator는 추가하지 않는다.
- M/Esc는 지도, F10은 기존 설정이다. 지도는 Time.timeScale을 바꾸지 않으며 세계/관성/자원 재생을 계속 진행한다. 현재 branch에는 I가 없으므로 M/F10/Esc 전환만 검증한다. 설정은 먼저 지도를 닫는다. actor 입력보다 먼저 모달을 처리하고 전환 frame을 소비한다. UI에서 이어진 FireHeld는 release까지 사격/채집만 막으며 걷기를 추가로 지연하지 않는다. 기존 EventSystem/InputSystemUIInputModule을 공유하고 설정 닫기가 공유 시스템을 끄지 않게 한다.
- ordinary HUD의 기존12패널을 유지하고 상단2..22px, 실제 화면 가운데 나침반을 추가해13개 전체를 검사한다. HQ는 항상 우선 표시하고 사용자 marker는 아이콘+거리다. 겹친 marker는 묶음 badge로 표시하고 지도 우측 ScrollRect 목록에서 모든 marker의 거리/ID를 제공한다. 세션 marker를 임의로 잘라내지 않는다.
- 지도1100×760 중앙 모달 중 Status/ShipPanel/조준/건설/안내/hold/일반toast/월드 탐지마커는 명시적으로 숨긴다. 상단 자원/행성HP/운석·경보/Vitals/나침반은 유지한다. 작은 canvas에서 지도는 canvas−2padding으로 자른다. 일반 HUD 비겹침과 모달의 의도한 숨김을 구분한다.
- 정수 키가 바뀔 때만 거리/heading 문구를 쓰고 아이콘과 목록을 재사용한다. 닫힌 지도는 RT를 갱신하지 않는다.

## 게이트와 기준

- 독립 double oracle로 북/동/남/서·기울어진 축·소행성의 같은 월드 북·359↔0·극/대척/동일점/수직/비유한 입력, 대원/직선거리·현재공전·자전후 marker, 회전·zoom후 가까운 구 피킹을 검사한다.
- 실제 M/F10/Esc/포인터·drag/삭제·시간 계속·held클릭 누출·수명·camera mask/RT 분리, 실제 PlayerController 대원 보행, 여섯 기존 해상도(21:9 포함) 전체 HUD/실제 RT/독립 화소 양성 대조·warm 할당을 검사한다. 실제 렌더 뒤 depth/적중을 확인하고 ForceUpdateCanvases만으로 렌더를 가정하지 않는다.
- compile 오류·경고0→build0/0→전체Edit/Play→다른 눈 독립 검토/문서→SUL [6차-4단계] 커밋이다. 삭제/약화/skip 없이 보정2회 한도를 지킨다. 원본3단계 소스·실패 XML/로그를 수정하지 않으며 독립4 결과로 3/5/6 완료를 주장하지 않는다.
