# 5차7단계 계약 — 적·침공 (Codex)

시작HEAD7616180([5차-6단계]), 컴파일0/0·Edit664/664·Play971/971. 기존8단계촬영시험/메타와읽기전용설계안WIP를보존한다. root만Unity실행/공유파일/빌드/커밋. 단계검증에서보정2회실패하면중단한다. 이문서는설계계약이며구현·시험완료기록이아니다.

## 소유

- root: 이계약, Config/GameConfig·EnemyConfig·NestConfig·InvasionConfig·PrefabCatalog, Core/CombatTarget.cs 공용계약, 마이그레이션29, GameManager/Stats, TestWorld/GameSceneDecor/레거시실제씬시험의새전투OFF, Editor/PrototypeBuilder·CombatPrefabs, InvasionMath/InvasionShip/InvasionDirector 및독립침공/설정/프리팹시험, BuildingService의둥지/착륙선점유거부, 문서.
- runtime: Enemy/Nest/EnemyDirector, Debris.SpawnMerged, SurfaceMover의같은이동표적갱신API, SurfaceNavigation의둥지/착륙선장애물및캐시버전, 관련새시험. root의GameConfig/GM/카탈로그/TestWorld수정금지.
- defense: 기존TargetSelector/Meteor/Turret/MissileLauncher/Laser/Missile/NukeTargeting/NukeWarhead/NukeSilo/PlayerInteractor의적통합과기존시험기준갱신·새시험. Config/UI/Detection/Fx공유파일은수정금지.
- ui: DetectionSystem·ImpactMarker·ImpactMarkerView/HUD관련기존파일, 새침공마커/HUD순수규칙·시험. Config/GM/방어/기존Fx수정금지.

## 공유 API (root 먼저)

- EnemyKind {Spider=0,Insect=1,Robot=2,Drone=3}. CombatTargetKind {Meteor=0,GroundEnemy=1,AirEnemy=2,InvasionShip=3,Nest=4}.
- ICombatTarget : ITargetCandidate, IDamageable. Kind, HitRadius(float), Velocity(Vector3), IsPresent(bool). TargetPosition/Velocity는월드좌표·월드m/s, HitRadius는그중심의히트구반경이다. IsPresent는살아있음+active+단계유효성(침공선Descending만)이고탐지조건을포함하지않는다. 공용CombatTargets.Present/Alive는Unity destroyed인터페이스를먼저검사한다. 기존ITargetCandidate/TargetSelector.Select<T> 및Meteor.Active는보존한다.
- IPrioritizedDefense: TargetMode get, CycleTargetMode(). TurretTargetMode.EnemyFirst=2추가,기존0/1번호유지. 순환0→2→1→0. Laser/MissileConfig.defaultTargetMode추가,기본Nearest. NukeConfig.shipDamage=300추가(D17).
- gm.Enemies:EnemyDirector, gm.Invasions:InvasionDirector. GM flags spawnEnemies/spawnInvasions 실제씬ON, CreateForTests/TestWorld.Create마지막옵션withEnemies=false,withInvasions=false. HQ→Player→Resources생성뒤Director.Configure. Stats: NativeEnemiesSpawned,InvaderEnemiesSpawned,EnemiesKilled,NestsDestroyed,InvasionAttempts,InvasionsStarted,InvasionShipsShotDown,InvasionTroopsDeployed. 공격피해/사망/자원지급은기존Stats경로를쓴다.
- Catalog.enemyPrefabs[4],nestPrefab,invasionShipPrefab,invasionMarkerMaterial. 별도프리팹/기본도형+색, 실제모델/애니메이션없음. 배우루트지표피벗,적단순몸체는반경.5m안으로맞춘다(기존nav.agentRadius기본값). 새전투표현은기존Fx.Tracer/Impact등을재사용한다.
- 새static Active목록은readonly List이며OnEnable/Disable와SubsystemRegistration/테스트ResetStatics에서정리한다. 기존Meteor와별도복제registry는없다.

## 기본 설정·동작 (모두임시/GameConfig)

- enemy: detectionRadius180,retargetSeconds.25,maxActive200,dropMergeRadius2. archetypes[Spider,Insect,Robot,Drone]: hitPoints40/70/100/60,damage6/10/8/6,attackInterval1/1.2/1.2/1,attackRange1.5/2/35/100,oreDrop3/5/8/6. Get(kind)로조회. 지상/비행속도4/8·고도60·반경.5는기존nav재사용.
- nest: seed20261031,count24,minHeadquartersDistance1200,minSpacing500,hitPoints300,footprintRadius3,oreReward30,spawnRing6,firstSpawnDelay30,stageSeconds900,spawnIntervals{60,45,30,20},groupSizes{1,2,3,4},populationCaps{24,40,60,80},placementAttempts4096. 먼저15분은최대토착24마리라침공여유가남는다. 막힌생성은제한후보만검색·다음기한으로넘기며밀린물량폭증금지. 별도고정난수로행성에만둥지배치,기본HQ최소거리/둥지간격검사.
- invasion: seed20261101,firstInvasionSeconds900,checkInterval120,initialChance.2,maxChance.8,chanceRampSeconds2700,initialTroops3,troopGrowthSeconds600,maxTroops12,droneEvery3; hitPoints1200,startAltitude2000,descentSpeed40,landPause2,unloadInterval1,takeoffSpeed60,exitAltitude2500,footprintRadius7.5,hitRadius8,troopSpawnRing12,landingOffsetMin80/max160,placementAttempts32,shotDownOre30; markerLimit4,markerRadius12. 건물수(기둥/HQ포함)가중천체선택·같은천체건물근처합법착지,확률추첨기한1회당최대선박1대. 플레이어우주선과별도적객체이며무기/모델신규설계없음.
- 새마이그레이션29 한개: null그룹만초기화·기존사용자값보존. 새숫자는위그룹/기존config에만둔다. 새입력키없음.

## 배우 계약

- Enemy.Spawn(gm,EnemyKind,body,localDirection), Configure(...), SimStep(h), TakeDamage, Despawn(보상없음). public Active,Archetype,Body,Mover,Target(IHealthTarget),Health,MaxHealth,AttackCount. IDamageable·ICombatTarget 구현. Enemy만World등록/Update첫줄IsDriving, Mover.ExternallyDriven=true를Configure전에설정. melee는지표footprint가장자리gap, ranged는실제3D거리(고도60드론의지표정지거리100오류금지). 감지반경안가장가까운살아있는플레이어/건물,없으면같은천체HQ,다른천체면가장가까운현지건물전략목표. 탑승/사망플레이어제외,전투도중GameOver즉시중지.
- 같은target의이동갱신은SurfaceMover.SetDestination(dir,stop,bool sameTarget)로진행시계보존. 기존2인자API동작보존. 새target(false)은좌표같아도정상reset. 같은target(true)은현재up에서목표이동으로달라진거리만bestRemaining/goalBest기준에보정해target자체접근/도주를실제진행으로세지않는다. 최신목표경로갱신은기존1초쿨다운,매.25초path폐기금지. stationary100등기존기준변경없음.
- Nest.Spawn(gm,body,localdir,stableId), Active,Version,Body,LocalDirection,FootprintRadius,Health,MaxHealth,TakeDamage,Despawn. Planet만허용. EnemyDirector.Configure(gm),Running,SimStep(h),Director한곳에서둥지deadline을소유. Nest는고정nav장애물·건설점유장애물로취급,파괴/해제시Version증가.
- Debris.SpawnMerged(gm,body,worldPosition,amount): 기존Spawn/운석규칙보존. 같은천체의Landed/미수집파편2m안에병합,그밖새파편은명시한천체로초기화. 지급은E/Collect기존경로,죽을때직접지갑지급금지.
- InvasionShip.Spawn(gm,body,localdir,robotCount,droneCount), Configure(...),SimStep(h),TakeDamage,Despawn. Active,ObstacleVersion,Body,LandingLocalDirection,AltitudeMeters,SecondsToImpact,Health,MaxHealth,State,IsPresent/IsDetected/IsAlive,TargetPosition/Velocity/HitRadius. enum InvasionShipState {Descending,Landed,Unloading,Ascending,Departed,Destroyed}. 하강→착륙2초→1초당병력1→이탈,한h에서경계잔여시간보존. Descending만방어표적·핵표적,파괴시병력0. Landed/Unloading만고정nav/배치장애물,상태전환시ObstacleVersion증가. 자전/공전천체부모유지,착륙자원제거보상0. 부하상한초과병력은유실/지연정책을단순정해보고.
- InvasionDirector.Configure(gm),Running,SimStep(h),SpawnShip(body,localdir,robots,drones). 별도결정적난수,확률/규모순수InvasionMath,가중천체선택검증. 큰h에서도기한순으로동작.
- SurfaceNavigation은Building+Resources외Nest/착륙선의같은천체원장애물추가. 캐시는Nest.Version+InvasionShip.ObstacleVersion변화도감시. 움직이는Enemy는nav장애물에서제외(군집분리범위아님).

## 방어·탐지·HUD

- 기존Meteor Target/Init(Meteor,..)/Nuke순수함수서명보존, CurrentTarget(ICombatTarget)/InitCombat추가. 후보원본목록을직접읽고동률순서Meteor→Enemy→Nest→Ship고정. Nearest전체거리,EnemyFirst비운석거리우선후meteorETA, EarliestImpact는운석우선+ETA후나머지거리. Ground/Air/Nest는항상탐지가능(사거리/활성별도),침공선은기존레이더고도규칙의같은천체확장. 운석의기존투영/레이더정책변경금지.
- 발사후미사일추적/레이저전력예약은IsPresent(탐지상실후추적유지/되먹임회귀),실제선정·발사는IsTargetable. newtarget Unityfake-null검사필수. 권총은기존Hitscan/IDamageable경로로적피해.
- NukeD17:하강선한대의가중점수=minimumTargets. 실제Aim.Count와가중점수분리. 지상/드론/둥지는핵표적·피해에서모두제외. 선박피해min(shipDamage,hp-1),경보+비행도중착륙예상시후보제외. 기존핵비용·재장전·구름재사용.
- Detection.IsDetected(InvasionShip),DetectionAltitudeFor(InvasionShip),CopySoonestShips(List<InvasionShip>,int). 같은천체레이더의실제국소방향과Body.Radius,기존base/max고도정책재사용. 실제침공선만HUD/예상착륙링표시. ImpactMarker.ShowAt(CelestialBody,dir,radius,cfg) 확장,oldShow서명유지.
- HUD우측위기존패널430×92 두줄유지:1줄경보(착륙초/추가선박수)+배율,2줄기존착탄ETA. 침공없으면기존문구. 새ShipHUD마커는재사용pool/기존겹침회피,광폭21:9포함. 방어정보패널6줄/540×188에priority문구통합,정수캐시키가바뀔때만문자열생성. T핵토글우선→3방어priority순환.

## 검증/기존시험 격리

root TestWorld새옵션기본OFF/ResetStatics추가,GameSceneDecor.StopCombat(gm)로새director중지+Enemy/Nest/Ship보상없이정리. 기존PrepareScene은StopCombat도호출. HQ/Resources유지해야하는ResourceVisual/Phase5NavPerf/HQStartup/독립촬영은필요시StopCombat만호출,기본게임30분시험은호출하지않는다. 실제씬2flags명시ON. 기존기준변경은3회순환/문구/최신schema와같은규칙변경만이유기록.

각담당새시험:공격/피해/표적·death1회드롭·Nest시간곡선/배치/보상/소행성거부; sameTarget4종회귀; 침공순수곡선/가중선택/착륙하차이탈/하강격추/소행성공전/시간배속; 방어3priority/적&운석/기존피드백·미사일추적/핵제한; 레이더사전탐지시간/마커/21:9/캐시GC. root compile→build→전체Edit/Play,교차독립검토→Docs→SUL[5차-7단계]. Stage8의30분/실제100적+50건물/스크린샷은다음단계에서실측하며미실행검사를완료로표시하지않는다.

## 첫 게이트 전 독립 검토로 확정한 보완

- 추가 설정: nest.spawnAttempts=32(둥지별 합법 생성 후보 상한), invasion.bodyHeight=4(임시 몸체 높이/표적 중심). 모델의 모양 비율·색 외 게임 규칙 수치는 기존/신규 GameConfig에 둔다.
- 하강 중 착륙 예정지는 건설에 예약한다. 내비 장애물은 접지 중에만 유지한다. 매 하강 스텝 시작에는 자기 선박을 제외한 착륙점과 플레이어 착륙선을 재검사하며, 막혔으면 병력·보상 없이 현재 고도에서 즉시 이탈한다(LandingAborted=true, 남은 병력은 SuppressedCount). 하강 시간 분할에 따라 취소 시점이 달라지지 않게 한다. 비활성화 후 재활성화한 착륙선도 ObstacleVersion을 증가시킨다.
- 새 적을 향한 방어 사격과 적 원거리 공격은 기존 Hitscan.Cast를 재사용해 지표/건물 차폐를 확인한다. 차폐된 원거리 적은 멈춰 쏘지 않고 접근한다. 기존 운석 사격 정책과 순수 후보 선택 API는 유지한다.
- 본부 파괴로 게임오버가 World 단계에서 발생하면 같은 스텝 이후의 방어·발사체도 즉시 멈춘다. 시험은 게임오버 이후 피해/발사/비용 변화가 없음을 검사한다.
- 하차 시 적 상한/합법 지점 부족은 해당 병력을 유실 처리하고 누적 지연 물량을 만들지 않는다. 하강 중 격추는 광석 파편 30, 착륙 취소/자연 이탈은 보상 0이다.
