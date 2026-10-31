# 5차 남은 작업 인계 — 6단계 막힘 이후

> 과거 중단 시점의 읽기 전용 설계안을 보존한 문서다. 후속 사용자 재개 지시에 따라6단계는7616180,7단계는c0109bd로 완료했다. 아래의 HEAD/미구현/막힘 표시는 작성 당시 상태이며 현재 상태는 Phase5Report와 step8_contract를 따른다.

현재 HEAD 9d6f645(5단계), 6단계 미커밋 WIP. 두 번째 제품 보정도 집중23/25·전행성97/100으로 실패해 사용자 제한에 따라 추가 코드 수정은 중단했다. 이 문서는 독립적으로 작성한 **읽기 전용 후속 설계안**이며 7단계 구현/설정 에셋/프리팹이 존재한다는 뜻이 아니다.

## 우선 확인할 막힘

- 근거: TestResults/p5s6r2case_play_results.xml 및 p5s6r1case/p5s6diag 로그. 상세 Docs/Phase5Report.md / Phase5Log.md.
- 유력 소스 구조: 새 A* 경로에 이전 stuckSeconds가 남아 첫 .4m가 진행 기준.5m를 못 넘으면 다음 틱에 fresh path가 폐기된다. 틱별 가드 기록으로 유일 원인/해결을 검증하지 않았다.
- 제안: 경로 취소용 진행 시계/기준점을 현재 경로 설치 이후와 분리하되 실제 정체 통계·충돌 판정·100표본과 기존 회귀를 유지한다. 이번 회차에는 더 수정하거나 검증하지 않았다.
- 6단계 게이트가 통과하지 않은 상태로 7·8단계를 완료했다고 표시하거나 커밋하면 안 된다. 현재 작업 트리도 깨끗하지 않다.

## 공통 인터페이스

Root enum CombatTargetKind {Meteor=0,GroundEnemy=1,AirEnemy=2,InvasionShip=3,Nest=4}. ICombatTarget:ITargetCandidate,IDamageable adds Kind/HitRadius/Velocity/IsPresent. IsPresent alive+active+phasevalid excludingdetection; shiponlyDescending, LaserreservationusesIsPresent. IPrioritizedDefense.TargetMode. Rootstubfirst. Newhostiletypes staticreadonlyList Active neverreassigned, Subsystem+TestWorldReset, oldMeteorlistunchanged. SharedUnityfake-nullhelper required.

## 예정 파일 소유

root sharedConfigEnemy/Nest/Invasion+migration29/catalog/GMflags+Stats/TestWorld+GameSceneDecor/PrototypeBuilder; root invasionmath/ship/director+tests, landedshipplacementblock BuildingService, editorprimprefabs incllandingmarker. runtime Enemy/Nest/EnemyDirector/DebrisSpawnMerged+tests; testsagent defense8files/Meteor/Tselector/Nuke/PInteractor+tests; ui Detection/Hud/marker+tests. NoexistingFXsharedunlesscoordinate.

## 적 설계안

Reuse nav ground4/flying8/R.5, EnemyConfig detect180/retarget.25/maxActive200 total (reserve headroom for invasion; native Director separate stage caps)/merge2, arrays archetypeHP40,70,100,60/damage6,10,8,6/attackInterval1,1.2,1.2,1/range1.5,2,35,100/drops3,5,8,6. Groundmeleefootprintedgegap; rangedactual3Ddist. Bodyonly, nearestplayer/buildingelseHQsamebodyelsewait. Ridingplayerinvulnerablepreferignoretarget. Spawn Enemy.Spawn(gm,EnemyKind,body,localdir), Configure/SimStep/TakeDamage/Despawn, Archetype/Body/Mover/Target:IHealthTarget/HP/MaxHP/AttackCount. MoverExternallyDriven=true. Asteroid fallback correction: if no nearbytarget and HQ is on anotherbody, nearest alive localbuilding becomes strategicfallback (notidle) so asteroid raids always approachoutposts; nevercrossspace. Ignore ridingplayer asimmune target. Recordtemporarypolicy.

## 둥지 설계안

NestConfig seed20261031/count24/minHQdist1200/minNestSpacing500/HP300/radius3/reward30ore/spawnRing6/firstSpawn30/stageSeconds900/intervals60,45,30,20/groupSizes1,2,3,4. Uniformwholeplanetdeterministic separateRNG; noasteroidnests. Nativepopmax100, reportfarfirstnestmean/HQarrivaltimehumanfrequencytemporary. Nest.Spawn(gm,body,localdir,stableId), Active/Body/LocalDir/FootprintRadius/HP/TakeDamage/Despawn. EnemyDirector.Configure(gm), WorldSimStep. AllpositionslocalparentBody, validspawnqueryorboundedretries. DeathDrop viaDebris.SpawnMerged onlynewenemy/nest, oldmeteorSpawn unchanged. Root integration correction: populationCapsByStage {24,40,60,80} (allGameConfig) so first15minsmall globally and natives cannot consume all total200 slots before invasions. Director skips cappedspawn and advancesdeadline (no backlogburst).

## 침공 설계안

Rootcfg seed20261101/first900/check120/chance.2→.8 over2700afterfirst/troops3+floor((t-900)/600) cap12, oneShippercheck simplest(droneevery3rdunit). ShipHP1200/descentStart2000/descentSpeed40/landingPause2/unloadInterval1/takeoffSpeed60/exitAltitude2500/footprint7.5/hitRadius8/spawnRing12/landingoffset80..160/placementAttempts32, alltemporaryGameConfig. Needchooseexactsoonaftergate. Expose staticShip.Spawn(gm,body,localdir,robots,drones) and Director.SpawnShip samefactory, State/Body/LandingLocalDirection/AltitudeMeters/SecondsToImpact/Health/IsPresent/IsDetected/IsAlive/WorldStep. IsDetected callsDetection. Director ActiveShips and Stats. OwnlocalhashRNG notgm.Rng, samex1/x64 eventsequence. BodyweightedBuildingcounts actualincludingpoles/HQ/outposts; nonebody skip. Descend→land→unload→takeoff→despawn, continuoushphaseboundaries. LandedshipblocksBuildingService placement onlypermap, collision/navpolicyrecordexplicit. LandingclearResourcesdisc noresourcepayout, troopsvalidspawnspaces. Shotdownbeforeland no troops, Fxoldburst/oreDropcfg. DistinctkinematicnotplayerSpaceship.

## 방어 통합 설계안

Nearestall;EnemyFirstnonmeteornearestelsemeteorETA;EarliestImpactmeteorETAfirstelseothersnearest, Next0→2→1→0. DefaultsNearestall3, configLaser/MissiledefaultTargetMode appended. PreserveMeteorTarget/genericCurrentTarget, MissilegenericInitCombat andsweptrelativemotion/pointflight, unityfake-nullhelper. Nuke weightedclusterShip=minimumTargetsbutNukeAim.Countrealcount, scoreseparate. Blastonlymeteors+descendingShips; cfgshipDamage300 caphp-survivorFloor. Existingstaticpublicsignatures preserved.

## 탐지·UI 설계안

Detection existingmeteorAPI/projectionRadarCountunchanged; ships samebodyradarslocalangle/horizonalCoverage usingBody.Radius, base/maxaltfromexistingdetectioncfg. AddIsDetected(ship)/DetectionAltitudeFor(ship)/CopySoonestShips. UIWave2lines fixed430x92: alertNsec(+extra)+multiplierline1,ImpactETAline2. Smallrichtextonlyalertfit404width. Laser/Missile prioritymergeTargetlastline tokeep6rows/540x188, TargetModecachekeys. SeparatepooledHUDshipmarkers+WorldlandingmarkerusesexistingImpactMarker.ShowAt(CelestialBody,dir,r,cfg), oldShow(Planet,Meteor,...)unchanged. Rootcfgmarkermax4/ringRadius12/hudcolor/materialCatalog.

## 기존 시험 분리

AllTestWorld newflags appendedfalse, actualGameScene explicitspawnEnemies/spawnInvasionsON. PrepareScene StopCombat disableDirectors+Despawn Enemy/Nest/Ship noreward. ResourceVisualPlayTests/Phase5NavPerf actualsceneloadswithoutPrep alsoStopCombat afterload whilepreserveHQ/resources tokeepfixedworkloads; HQStartup actual2secfixturemaybeexplicitstopforprecision ifneeded. Testsnewflagsdefaultoffassertions.

## 남은 게이트

OnlyafterS6commit implementsharedfirst, thenparallel4authors; compile/build/fullEdit/fullPlay/independentreview/docs/commit[5차-7단계]. S8 actual30minbot noFund, controlled100enemy+50building+streamperformance, screenshots&report.

## 8단계 실제 흐름·성능·스크린샷 — 미실행

### 독립 촬영 예외 — 완료한 산출물만

`Phase5IndependentShowcasePlayTests.cs`와 meta는 미커밋 추가다. `p5s8shotsr2` compile C#0/0, 그래픽 집중 Play1/1(3.31초), root PNG3장 육안 확인 및 구현자 외 검토 완료. 실제 Game 씬의 본부/자원/웨이브를 보존하고 실제 입력2/FireHeld로 나무150→170, Stats+20, 고갈1회와 수관 픽셀3734→0을 확인했다. 카메라 구도용 재배치·자전0·고정 RT를 사용하는 촬영 fixture로서 자동 보행/30분 흐름/전투 성능은 아니다.

폴더: `C:\Unity\ProjectMeteor\TestResults\shots_p5s8_independentr2`. `p5s8_gather_in_progress.png`, `p5s8_gather_completed.png`, `p5s8_impact_eta_x4.png` 및 Canvas OFF 대조3장. 6단계 핵심3파일 동결 SHA는 전후 동일하다. 이 독립 시험 때문에 6단계 세 번째 수정을 허용하거나 전체8단계를 완료/커밋한 것으로 해석하면 안 된다. 자세한 수치와 실패/보정 이력은 Phase5Log/Phase5Report에 있다.

- 실제 기본 시작 상태, 준비금/Fund 없이 채집→건설→전선→방어를30게임분 진행한다. 플레이어 보행/누름은 실제시간, 세계는 배속이므로 초기 채집·기지 설치는 실제 조작 경로로 수행한 뒤 배속을 올리는 방식이 단순하다.
- 5게임분마다 적/침공/본부·건물 피해/플레이어 사망/자원 잔고·획득·지출을 기록한다. 조기 게임오버면30분 완료로 표시하지 않는다.
- 적100+건물50+숲 스트리밍의 같은 실행 A/B 측정에서 실제 개체 수가 줄면 무효 표시한다. 고정 부하 유지용 높은 HP 등 시험 전용 수치는 기본 게임30분과 구분해 기록한다. scopedGC 양성 대조와 전체프레임 GC를 분리한다.
- 숲/광석, 실제 채집 순간, 둥지/토착 생물, 침공선 착륙, 적을 공격하는 방어시설, 착탄/배속 HUD를 저장한다. 기존 resource URP 수동 렌더 probe는 Canvas HUD를 빠뜨릴 수 있으므로 HUD 장면은 실제 카메라/Canvas 렌더 경로로 확인한다.
- 위 항목은 현재 전부 또는 새 전투 항목이 미실행이며, 기존 숲/구형 방어 장면을 새 적 전투 장면으로 대신하지 않는다.
