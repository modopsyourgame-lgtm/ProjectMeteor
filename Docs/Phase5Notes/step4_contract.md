# 단계4 계약 (Codex)

3단계 c9b0465 뒤 시작. 구현 전 공개 API·소유권을 고정한다. 명세 원문 및 D1/D10~D15 우선.

## 설정·공유 (root)

- `GameConfig.resources : ResourceConfig` 별도 파일, 마이그레이션26 한 개. seed20261029, 고정깊이7, 반경450m, 재선택12m, 생성/제거 합계 프레임 예산2셀, 로드상한20000노드, 불변 장애물 캐시512셀, 고도600m 한도. 밀도 나무60/ha·광석4/ha, 최소간격3m, 시작점60m 영구제거.
- 크기 나무반경1/높이6m, 광석1.1/1.8m. 채집범위5m, 시간1.5/1초(실제 시간), 획득20/10, 광석매장50, 재생300/600초(게임 시간), 소행성광석32, 그림자100m. 수치는 전부 설정.
- `GameManager.Resources : ResourceField`, serialized `spawnResources=true`, CreateForTests/TestWorld의 trailing `withResources=false`. 실제씬 명시ON. Sim 생성·플레이어 스폰 뒤 Configure. Building.OnEnable ClearDisc 훅.
- Catalog `treePrefab`, `orePrefab`, `gatherToolPrefab`. 재질은 프리팹 부품의 에셋 sharedMaterial, enableInstancing=true. 원본 프리팹에는 Collider/인스턴스 스크립트 없음.

## 순수 데이터·필드 (p5s2_runtime)

- `WorldHash` 순수 해시; 전역 RNG 사용 금지. `ResourceNodeId` = ChunkId + 안정된 후보slot(수락된 배열번호 금지). `ResourceNode`에 Id/Kind/LocalDirection/Radius/Height, 기본 프리팹 크기를 설정으로 스케일한다.
- `ResourceHandle` 값타입 = CelestialBody Body + ResourceNodeId Id. `ResourceHit` = Handle/Node/Distance/WorldPosition. `ResourceObstacle` = LocalDirection/Radius.
- `ResourceMath.CellsInCap(localDir, angleRadians, depth, List<ChunkId>)`, `GenerateCell(ResourceConfig cfg,float bodyRadius,ChunkId cell,List<ResourceNode>)` 공개. 셀은 독립 고정깊이. 면경계 간격까지 보장되는 결정적 후보 선정, 셀면적 가중. 동일 입력 동일출력/조회순서 독립.
- `ResourceField.Configure(GameManager)` idempotent, `UpdateStreaming(CelestialBody body,Vector3 worldPosition)` 프레임 선택·엄격 예산, `TryPick(Ray,float,out ResourceHit)`, `TryGather(ResourceHandle,out ResourceCost gained)` 실제 지갑 지급, `IsAvailable(ResourceHandle)`, `Remaining(ResourceHandle)`, `ClearDisc(CelestialBody,Vector3 worldPosition,float radius)`, `QueryObstacles(CelestialBody,Vector3 worldPosition,float radius,List<ResourceObstacle>)`.
- `GetNodes(CelestialBody,ChunkId,List<ResourceNode>)`는 상태 반영한 조회(시험·외부 길찾기용, 로드 링 밖도 동작). asteroid는 고정 ore 목록이며 동일 조회 함수로 제공할 셀ID를 공개 상수로 둔다.
- `LoadedCellCount`, `LoadedNodeCount`, `BuiltLastFrame`, `RetiredLastFrame`, `TotalBuilt`, `TotalRetired`, `LastStreamingMs`, `DrawCallsLastFrame`, `VisibleInstanceCount` 관찰값. 셀 예산 생성+제거 합계 기준. 보이는 노드별 GameObject/Collider 생성 금지.
- `ISimStep` World등록, Update 첫줄 IsDriving gate. regrow deadline gm.PlayTime, 플레이중만 동작. 렌더 LateUpdate는 프레임당1회. 변이 상태/영구제거는 geometrycache와 분리; 장애물 링밖 불변캐시에서 조회 후 현재 변이 적용. OnDisable unregister. 새 static registry를 만들지 않는 것을 선호.
- GPU 렌더 경로는 10k 실제 그래픽 스파이크 통과 후 확정. batch<=500, 부품별 프로토타입 행렬 합성. 자전/공전 부모 행렬 매프레임반영. Collider0.

## 도구·UI·프리팹 (p5s2_ui)

- `HeldTool { Pistol=0,Gather=1 }`, Player에 `GatheringController`: `Tool`, `Holding`, `Progress`, `TargetName`, `Step(float realDt)` seam, `SelectTool(HeldTool)`. NumberPressed1/2는 메뉴 닫힘 때만 도구 전환. 메뉴/조종/모달/조작불가 시 취소. FireHeld로 해석적 TryPick 후 같은 handle를 유지할 때만 시간 누적. 목표/누름 변경 즉시진행리셋. 완료하면 TryGather API. 재생을 기다리는 동안 자동누적금지.
- Pistol Update는 Gather 선택시발사하지않음. 직접Fire API 기존시험호환. Player 프리팹에 컴포넌트추가, 임시채집도구표시(1/3인칭). HudHoldBar.Refresh 뒤 Gathering 상태를 같은막대로 표시, 철거우선. 문자열정수키캐시0GC유지. 하단도움말 도구1/2 표시.
- `ResourcePrefabBuilder.Populate(catalog,config)` 새 에디터파일, PrefabFactory.Populate에 한 호출. tree/ore/gatherTool 프리팹은 primitive+색. 단위기준 나무R1/H6,광석R1.1/H1.8. 슬롯교체후 MeshFilter/Renderer부품을 읽는 필드로 나중교체가능.

## 시험·독립검토 (p5s2_tests/root)

- 처음10kGPU스파이크를 독립 파일로 실행. 이후 순수 결정성/밀도/경계/이웃간격/다른seed/전역RNG독립, 양종류획득시간·양·재생·잔량, 도구입력충돌/전환취소, 배치영구제거·보상0, 링이탈상태유지, 엄격셀예산/프레임측정, 렌더링밖장애물, 소행성ore-only·공전따름.
- 전체 compile→build→edit→play. GameSceneDecor.PrepareScene에서 새자동시스템만끄고 기존씬시험정의유지; 실제새시작시험은 opt-out하지않는다. 기존시험삭제/한도완화없음.
- root는 문서/공유/GameManager/마이그레이션/TestWorld/레거시씬 opt-out 및 통합 담당. 구현 agent는 자기파일만, Unity/git/Docs 변경 금지. 시험 agent는 새Resource*시험파일만. 독립검토는 교차담당.
