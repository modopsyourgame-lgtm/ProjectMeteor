using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 프리팹/머티리얼 참조 모음. (수치는 GameConfig, 모델·재질 참조는 여기)
    /// 임시 도형을 실제 모델로 바꿀 때는 이 에셋의 슬롯만 교체하면 된다.
    /// </summary>
    [CreateAssetMenu(fileName = "PrefabCatalog", menuName = "ProjectMeteor/Prefab Catalog")]
    public class PrefabCatalog : ScriptableObject
    {
        [Header("플레이어")]
        public GameObject playerPrefab;

        [Header("건물")]
        [Tooltip("인덱스 0 = 레벨 1 ... 4 = 레벨 5. 레벨마다 프리팹을 분리해 둔다.")]
        public GameObject[] extractorLevelPrefabs = new GameObject[5];
        public GameObject turretPrefab;
        [Tooltip("2차 4단계 신규 방어시설 3종. 건물마다 프리팹을 분리해 둔다 (임시 기본 도형 조합 + 발광 색: 미사일 주황 / 레이저 청록 / 보호막 파랑)")]
        public GameObject missileLauncherPrefab;
        public GameObject laserPrefab;
        public GameObject shieldGeneratorPrefab;
        [Tooltip("미사일 발사대가 쏘는 유도 미사일 (Missile 컴포넌트)")]
        public GameObject missilePrefab;
        public GameObject nukeSiloPrefab;
        public GameObject nukeMissilePrefab;
        public AudioClip nukeSiren, nukeExplosion;
        public AudioClip pistolHit, pistolKill;
        // 9차 4단계 전투 소리: 코드로 합성해 Assets/Audio/*.wav 로 만든다 (같은 경로에 같은 이름의 WAV 를 덮어쓰면 그 파일이 쓰이고, 빌드는 있는 파일을 덮어쓰지 않는다. 다른 확장자로 바꾸면 이 슬롯의 연결이 끊긴다).
        [Tooltip("포탑 연사 루프 (Assets/Audio/TurretBurstLoop.wav). 처음과 끝이 이어지는 1초 소리")] public AudioClip turretBurstLoop;
        [Tooltip("총알 명중 (Assets/Audio/BulletHit.wav). 포탑이 맞힌 자리에서 난다")] public AudioClip bulletHit;
        [Tooltip("레이저 빔 웅웅 루프 (Assets/Audio/LaserBeamLoop.wav). 처음과 끝이 이어지는 2초 소리")] public AudioClip laserBeamLoop;
        [Tooltip("레이저 명중 지직 (Assets/Audio/LaserHit.wav)")] public AudioClip laserHit;
        [Tooltip("미사일 발사 (Assets/Audio/MissileLaunch.wav). 핵 사일로는 낮은 음높이로 같은 소리")] public AudioClip missileLaunch;
        [Tooltip("미사일 비행 루프 (Assets/Audio/MissileFlightLoop.wav)")] public AudioClip missileFlightLoop;
        [Tooltip("미사일 폭발 (Assets/Audio/MissileExplosion.wav). 명중 · 막힘 · 지상 도착")] public AudioClip missileExplosion;
        [Tooltip("권총 발사 (Assets/Audio/PistolShot.wav)")] public AudioClip pistolShot;
        [Tooltip("적(로봇 · 드론) 사격 (Assets/Audio/EnemyShot.wav)")] public AudioClip enemyShot;
        [Tooltip("스쳐 가는 탄 (Assets/Audio/BulletWhiz.wav)")] public AudioClip bulletWhiz;
        // 소리-1단계: 사용자가 고른 외부 효과음(C:\Unity\SoundPick -> 가공본)을 잇는 슬롯. 같은 경로에 같은 이름으로 덮어쓰면 그 파일이 쓰인다.
        [Tooltip("레이저 명중 둘째 소리 (Assets/Audio/LaserHitB.wav). 명중마다 LaserHit 과 무작위로 번갈아 난다")] public AudioClip laserHitB;
        [Tooltip("핵 폭심의 낮은 울림 층 (Assets/Audio/NukeBlastLayer.wav). NukeExplosion 과 같은 순간 같은 자리에서 겹쳐 난다")] public AudioClip nukeBlastLayer;
        [Tooltip("레이저 발사 시작 (Assets/Audio/LaserFireStart.wav). 레이저 빔 루프가 시작될 때 한 번")] public AudioClip laserFireStart;
        // 소리-2단계: 새 사건의 소리 8개 + 아직 고르지 않은 자리 3개(비어 있다: 소리 없음)
        [Tooltip("플레이어 피격 (Assets/Audio/PlayerHurt.wav). 2D")] public AudioClip playerHurt;
        [Tooltip("보호막 접촉 (Assets/Audio/ShieldHit.wav). 돔이 운석을 막은 자리")] public AudioClip shieldHit;
        [Tooltip("운석 격추 (Assets/Audio/MeteorShotDown.wav). 운석이 터진 자리")] public AudioClip meteorShotDown;
        [Tooltip("건물 철거 (Assets/Audio/Demolish.wav). 철거한 건물 자리")] public AudioClip demolish;
        [Tooltip("UI 거부 (Assets/Audio/UiDeny.wav). 자원 부족 · 불가 안내, 2D")] public AudioClip uiDeny;
        [Tooltip("자원 획득 (Assets/Audio/Pickup.wav). 채집 · 바닥 자원 줍기, 2D")] public AudioClip pickup;
        [Tooltip("운석 접근 경보 (Assets/Audio/MeteorWarning.wav). 전원이 공급된 레이더의 경보 마커가 처음 보일 때 2D로 재생한다")] public AudioClip meteorWarning;
        [Tooltip("추출기 가동 루프 (Assets/Audio/ExtractorHumLoop.wav)")] public AudioClip extractorHumLoop;
        [Tooltip("아직 고르지 않은 자리: 적이 건물을 맞히는 소리. 비어 있으면 소리 없음 (재생 코드도 아직 없다)")] public AudioClip buildingHit;
        [Tooltip("아직 고르지 않은 자리: 건물을 놓을 때. 비어 있으면 소리 없음 (재생 코드도 아직 없다)")] public AudioClip buildDone;
        [Tooltip("아직 고르지 않은 자리: 버튼 · 인벤토리 열기/닫기. 비어 있으면 소리 없음 (재생 코드도 아직 없다)")] public AudioClip uiClick;
        public Material nukeCloudMaterial;
        [Tooltip("2차 5단계 레이더. 건물마다 프리팹을 분리해 둔다 (임시 기본 도형 조합 + 연두/황록 발광)")]
        public GameObject radarPrefab;
        [Tooltip("2차 5단계 예상 낙하 지점 표시 (ImpactMarker 컴포넌트: 지표의 링 + 기둥). 풀링해서 쓴다")]
        public GameObject impactMarkerPrefab;
        [Tooltip("2차 6단계 송전탑. 건물마다 프리팹을 분리해 둔다 (임시 기본 도형 조합 + 마젠타 발광: 가는 기둥 + 위쪽 링/구)")]
        public GameObject pylonPrefab;
        [Tooltip("우주선 건조소 (예전의 로켓 발사대, 아트 모델 LaunchPad). 건물마다 프리팹을 분리해 둔다")]
        public GameObject launchPadPrefab;
        [Tooltip("3차 2단계 우주선 (Spaceship 컴포넌트, 아트 모델 Spaceship). 건조소에서 E 로 건조할 때 만든다 (1대). 건물이 아니다")]
        public GameObject spaceshipPrefab;
        [Tooltip("9차 3단계 위성 (Satellite 컴포넌트, 임시 기본 도형 조합: 본체 + 태양 전지판 2장 + 안테나). 건조소에서 G 로 발사할 때 만든다 (최대 3기). 건물이 아니고 충돌체가 없다")]
        public GameObject satellitePrefab;
        [Tooltip("2차 9단계 송신기. 건물마다 프리팹을 분리해 둔다 (임시 기본 도형 조합 + 레몬색 발광: 받침 + 상자 + 가는 기둥 + 가로 날개 + 꼭대기 구)")]
        public GameObject transmitterPrefab;
        [Tooltip("2차 9단계 수신기. 건물마다 프리팹을 분리해 둔다 (임시 기본 도형 조합 + 장밋빛 발광: 받침 + 기둥 + 위를 향한 납작한 원판 + 구 3개)")]
        public GameObject receiverPrefab;
        [Tooltip("3차 3단계 전선 기둥 Mk1 (WirePole 컴포넌트 tier 1, 아트 모델 WirePole: 전선 고정점 Socket_Wire). 세 등급이 같은 모델이고 Accent 재질만 다르다")]
        public GameObject wirePoleMk1Prefab;
        [Tooltip("3차 3단계 전선 기둥 Mk2 (연결 7개, Accent 색이 Mk1 과 다르다)")]
        public GameObject wirePoleMk2Prefab;
        [Tooltip("3차 3단계 전선 기둥 Mk3 (연결 10개, Accent 색이 Mk1 · Mk2 와 다르다)")]
        public GameObject wirePoleMk3Prefab;

        [Header("운석 / 파편")]
        [Tooltip("인덱스 = MeteorSize (0 소, 1 중, 2 대)")]
        public GameObject[] meteorPrefabs = new GameObject[3];
        public GameObject debrisPrefab;

        [Header("소행성")]
        [Tooltip("2차 7단계 소행성 (Asteroid 컴포넌트): 루트(스케일 1) + 시각 구 메시(Surface, 지름 스케일) + 반지름 R 의 구 콜라이더(Collision). 소행성은 이 프리팹 1종이고 반지름 · 중력 · 궤도는 GameConfig.asteroid. 무광 회갈색 구 (암석 모양을 추측하지 않는다)")]
        public GameObject asteroidPrefab;

        [Header("행성")]
        [Tooltip("지름 1짜리 구체 메시(SphereMeshBuilder, 192x96). 행성은 2차 1B단계부터 청크 지표(PlanetSurface)를 쓰므로 더는 쓰지 않는다. 7단계 소행성도 쓰지 않는다 (소행성은 GameConfig.asteroid 의 분할 수로 만든 별도 메시 Assets/Meshes/AsteroidSphere.asset 을 프리팹에 직접 연결한다).")]
        public Mesh planetMesh;

        [Header("재질")]
        [Tooltip("행성 청크 지표 재질 (큐브 면 UV 기준 타일링은 PlanetSurface 가 런타임에 정한다)")]
        public Material planetMaterial;
        public Material wireMaterial;
        [Tooltip("2차 6단계 송전탑 연결선 재질 (전선의 청록과 구분되는 마젠타 발광)")]
        public Material pylonLinkMaterial;
        [Tooltip("2차 9단계 송신기-수신기 연결선 재질 (전선의 청록 · 송전탑 연결선의 마젠타와 구분되는 금빛(호박색) 발광)")]
        public Material transmissionLinkMaterial;
        public Material tracerMaterial;
        [Tooltip("지평선 너머도 읽을 수 있는 방어 사거리 전술 표시 (깊이 검사/쓰기 없음)")]
        public Material defenseRangeMaterial;
        public Material sparkMaterial;
        public Material impactMaterial;
        public Material previewValidMaterial;
        public Material previewInvalidMaterial;
        [Tooltip("3차 3단계 전선 도구 미리보기의 거부(빨강) 선 재질: 길이 초과 · 연결 수 초과 · 다른 천체 · 자원 부족이면 청록(wireMaterial) 대신 이 재질. 발광 피크 1.8 이하")]
        public Material wireInvalidMaterial;
        public Material starMaterial;
        [Tooltip("7차 1단계 지도(M)의 천체 모형 · 궤도선 재질 (URP Unlit). 런타임에 셰이더를 이름으로 찾으면(Shader.Find) 출시 플레이어에서 null 이다: 씬이 참조하지 않은 셰이더는 빌드에 들어가지 않는다. 이 직렬화 참조가 셰이더를 빌드에 싣는다. MapView 가 색마다 복사본을 만든다")]
        public Material mapMaterial;

        [Header("5차 자원·채집 (기본 도형 임시 프리팹)")]
        public GameObject treePrefab;
        public GameObject orePrefab;
        public GameObject gatherToolPrefab;
        public GameObject headquartersPrefab;

        [Header("5차 적·침공 (기본 도형 임시 프리팹)")]
        public GameObject[] enemyPrefabs = new GameObject[4];
        public GameObject nestPrefab;
        public GameObject invasionShipPrefab;
        public Material invasionMarkerMaterial;

        public GameObject GetEnemyPrefab(EnemyKind kind)
        {
            int i = (int)kind;
            return enemyPrefabs != null && i >= 0 && i < enemyPrefabs.Length ? enemyPrefabs[i] : null;
        }

        public GameObject GetExtractorPrefab(int level)
        {
            if (extractorLevelPrefabs == null || extractorLevelPrefabs.Length == 0) return null;
            return extractorLevelPrefabs[Mathf.Clamp(level, 1, extractorLevelPrefabs.Length) - 1];
        }

        /// <summary>건물 종류에 해당하는 프리팹. 추출기는 레벨 1.</summary>
        public GameObject GetBuildingPrefab(BuildingKind kind, int extractorLevel = 1)
        {
            switch (kind)
            {
                case BuildingKind.Headquarters: return headquartersPrefab;
                case BuildingKind.Extractor: return GetExtractorPrefab(1);
                case BuildingKind.ExtractorTier2: return GetExtractorPrefab(3);
                case BuildingKind.ExtractorTier3: return GetExtractorPrefab(5);
                case BuildingKind.NukeSilo: return nukeSiloPrefab;
                case BuildingKind.Turret: return turretPrefab;
                case BuildingKind.MissileLauncher: return missileLauncherPrefab;
                case BuildingKind.Laser: return laserPrefab;
                case BuildingKind.ShieldGenerator: return shieldGeneratorPrefab;
                case BuildingKind.Radar: return radarPrefab;
                case BuildingKind.Pylon: return pylonPrefab;
                case BuildingKind.LaunchPad: return launchPadPrefab;
                case BuildingKind.Transmitter: return transmitterPrefab;
                case BuildingKind.Receiver: return receiverPrefab;
                case BuildingKind.WirePoleMk1: return wirePoleMk1Prefab;
                case BuildingKind.WirePoleMk2: return wirePoleMk2Prefab;
                case BuildingKind.WirePoleMk3: return wirePoleMk3Prefab;
                default: return null;
            }
        }

        public GameObject GetMeteorPrefab(MeteorSize size)
        {
            int i = (int)size;
            return meteorPrefabs != null && i >= 0 && i < meteorPrefabs.Length ? meteorPrefabs[i] : null;
        }
    }
}
