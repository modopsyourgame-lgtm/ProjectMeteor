# 단계6 계약 (Codex)

## 2026-10-31 사용자 재개 지시

- 기존2회 실패 뒤 사용자가 근본 원인 계측부터 재개하도록 명시했다. 이번 재개에서 구현 수정2회까지 검증하며, 두 번 모두 실패하면7·8단계로 넘어가지 않고 중단·보고한다. 앞선 실패 이력은 지우지 않는다.
- 시작 HEAD9d6f645/이 프로젝트 Unity없음 확인. `git stash push -u -m "p5-step6-wip-backup"` 후 apply로 복원했다. 백업40838749e832cc42a5db5aa71f856520fe1d6788을 유지한다. Git의 LF→CRLF 정규화를 제외한 추적파일·새파일37개의 내용이 백업과 같다.
- 먼저 SurfaceMover의 선택적 할당 없는 trace와 실제64/72/79 실패 이력 재현으로 경로 설치/취소 사유·진행 기준점·이동을 확인한다. 이 단계에서는 이동 알고리즘을 바꾸지 않는다. fresh endpoint64/79 정상 동작은 전역 실패 이력과 구분한다.
- 원인을 확인한 뒤 현재 경로의 진행 시계, 물리 위치 정체 통계, 목표 쪽 순진행 통계를 분리한다. 목표 순진행 없는30초 후 재탐색, 추가30초 실패 후 근처 빈 지점 이동을 별도 게임 안전장치로 둔다. 안전장치 설정은 nav그룹/미커밋 마이그레이션28에 포함한다.
- 도달·기존 회귀·100개 성능 시험은 안전장치를 명시적으로 끄고 재탐색/순간이동 횟수0을 검사한다. 안전장치 자체는 별도 양성·음성 대조 시험을 둔다. 기존seed20261031/100개 선정/충돌 기준/성능 한도/기존 단정을 유지하고 순진행 기준 끼임 검사를 추가한다.
- 파일 소유: root는 설정·마이그레이션·기존 전역시험의 독립 측정·문서·실행·커밋, runtime은SurfaceMover, tests는새 진단/안전장치 회귀 시험, ui는읽기전용 독립 검토. 6단계 통과·커밋 전7단계 구현을 시작하지 않는다. 기존8단계 촬영 시험은보존하고8단계 커밋에 포함한다.

단계5 `9d6f645` 뒤 시작. 사용자 원문 구면 길찾기/지상·비행/100개 검증 우선. root만 Unity 실행·공유 파일·문서·커밋을 맡는다.

## 공유 (root 먼저)

- GameConfig.nav = SurfaceNavConfig, 마이그레이션28 하나(null일 때만 새 그룹). 기존 사용자 값 보존. groundSpeed4, flightSpeed8, agentRadius0.5, clearance0.1, flightAltitude60, maxSubstepSeconds0.1, maxSubstepDistance0.5, lookahead8, queryRadius50, queryRefreshMeters6, stuckSeconds3, progressDistance0.5, repathSeconds1, localGridSize41, localGridSpacing1.5. 모든 새 조정 수치는 설정에 둔다.
- 비행 고도60은 현재 최고 추출기 콜라이더 약35m보다 높게 정한 임시값. 비행은 지상 장애물 조회를 생략하지만 모든 종류 건물 상공 부피 겹침0을 별도 검증한다.
- CelestialBody.SurfaceCollider virtual null, Planet/Asteroid는 기존 실제 표면 collision 필드를 override. 부모 체인/구체 타입 추측으로 지표를 구분하지 않는다.
- Building.StructureVersion 정적 카운터는 등록/해제 때 증가, SubsystemRegistration에서0. GameManager.Navigation = 새 SurfaceNavigation(this), passive 서비스라 별도 Update/등록 없음.

## NAV/MOVER (p5s2_runtime 독점)

- 새 Core/SurfaceNav.cs 및 Enemies/SurfaceNavigation.cs, SurfaceMover.cs, Runtime/Resources/ResourceField.cs 변경 소유. API 세부는 담당이 시험 담당에게 즉시 알린다.
- NavObstacle(LocalDirection,Radius), 재사용 NavWorkspace; 접선 대원 진행, 연속 짧은 대원 선분-원 장애물 판정(끝점만 검사 금지), 측면 회피·막힘 시 국소 A*. 부동소수 각도는 atan2 사용. 도착은 HQ 중심이 아니라 설정한 정지 원주다.
- SurfaceMover : MonoBehaviour, ISimStep; Configure(gm,body,localDirection,mode), SetDestination(localDirection,stoppingDistance), SimStep(h), Body/LocalDirection/Reached/RemainingDistance/StuckSeconds. 지상 R, 비행 R+고도. World 등록 및 Update 첫 줄 IsDriving 가드. 게임오버 정지, 천체 로컬 좌표 유지. 7단계 Enemy가 소유할 외부 구동 옵션을 마련해 이중 Step을 막는다.
- SurfaceNavigation은 동기 on-demand 조회+재사용 캐시. 비동기 렌더 프레임 큐 대기 때문에 x64에서 냉시작10초 정지하지 않게 한다. 장애물은 같은 천체 건물과 ResourceField.QueryObstacles; 자원 비활성일 때 자원 장애물도 꺼진다. 렌더 링 밖도 순수 결정적 셀을 조회해 회피한다.
- ResourceField.GetObstacleVersion(body,cell) 셀별 변화값: 나무 제거/광석 최종 고갈/재생/영구 ClearDisc만 증가, 부분 광석 채집은 변화 없음. 캐시가 날아가도 변이/버전 유지. Building.StructureVersion 및 조회 셀 버전으로 캐시 무효화, 매 프레임 세계 전체 생성 금지.
- 새 이동 핵심의 단위 시험은 시험 담당이 별도 작성한다. 구현자는 작은 자체 진단/보조 시험을 추가할 수 있으나 독립 검토를 대체하지 않는다.

## COLLIDER (p5s2_ui 독점)

- Player/Hitscan.cs, PlayerCameraRig.cs, 새 ColliderIdentityPlayTests. 보정은 실제 SurfaceCollider에만, 카메라는 실제 SurfaceCollider 또는 Building만 막는다.
- 실제 천체 자식 SphereCollider+IDamageable 및 중첩 BoxCollider가 지표로 오인되지 않음을 Physics 원본 거리·점·법선과 대조한다. 적 모사체는 카메라 무시, 건물/실제 지표는 계속 막힘. 기존 정밀 사격/지표 차폐 기준 유지.

## TEST (p5s2_tests 독점)

- 새 SurfaceNavTests, SurfaceMoverPlayTests, Phase5NavPerfPlayTests. root 공유 테스트 파일은 수정하지 않는다. 런타임 담당에게 API 확인 후 작성한다. Unity 실행 금지.
- 고정 시드 전행성 균일 무작위100 출발→실제 HQ 정지 원주, 실제 숲/광석/건물 장애물 양수. 시작점의 불법 겹침만 사전 거부하고 시도수 보고, 실행 실패 표본은 버리지 않는다. 도달률/평균 게임시간/실제 위치10초 정지 비율/독립 연속 선분 건물 관통 횟수 기록. 전역 긴 경로에 큰 시간 한도를 줘 가까운100개로 대체하지 않는다.
- 독립 double atan2/선분-원 판정, 막힌 목표 음성 대조, U형·협로·얇은 기둥·대척점·작은 공전 천체·자원 변경/재생 캐시·배속1/64 및 긴 프레임. 비행 모든17종 상공 겹침0.
- 실제100개 이동 컴포넌트의 같은 실행 ABBA 워밍업/측정. 실제 이동수·스텝수·장애물 양수, 시료 중 목표 도달/죽음으로 부하 감소하면 무효 표시. 정상 scoped GC는 할당 양성 대조 검증 후, 전체 프레임 GC와 구분. 호스트의 다른 Unity/게임 부하 기록. 성능 한도 임의 완화 없음.

## 검증/기록

compile→build→전체 edit→전체 play→구현자 외 독립 검토→문서→SUL [5차-6단계]. 기존 시험 삭제/완화 금지. 보정2회 실패면 커밋하지 않고 막힘 기록. 아직 실행하지 않은 검증은 완료로 표시하지 않는다.

## 재개 최종 결과

`p5s6resume_r2` compile C#0/0, 전체Edit664/664·전체Play971/971·실패/skip0. Build는동일제품/설정소스의 `p5s6resume_r1`0/0. 원래100곳100/100·목표/위치정체0·관통0/0·안전복구OFF/횟수0. 안전복구별도6/6, 최초S6대비100개추가프레임5.258→5.495ms·범위GC0. 재개1회차제품보정은현재경로시계분리,2회차는누락된Safety파일.meta GUID33→32자리수정뿐이며원래시험/충돌/성능기준은유지했다. 최종전체Play에는기존8단계촬영WIP1개가포함됐지만해당시험/메타는8단계커밋으로남긴다. 백업stash40838749는유지한다. 상세수치와계측근거는Phase5Log/Phase5Report참조.
