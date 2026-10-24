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

        [Header("운석 / 파편")]
        [Tooltip("인덱스 = MeteorSize (0 소, 1 중, 2 대)")]
        public GameObject[] meteorPrefabs = new GameObject[3];
        public GameObject debrisPrefab;

        [Header("행성")]
        [Tooltip("지름 1짜리 구체 메시(SphereMeshBuilder). 행성은 2차 1B단계부터 청크 지표(PlanetSurface)를 쓰므로 더는 쓰지 않는다. 7단계 소행성이 다시 쓴다.")]
        public Mesh planetMesh;

        [Header("재질")]
        [Tooltip("행성 청크 지표 재질 (큐브 면 UV 기준 타일링은 PlanetSurface 가 런타임에 정한다)")]
        public Material planetMaterial;
        public Material wireMaterial;
        public Material tracerMaterial;
        public Material sparkMaterial;
        public Material impactMaterial;
        public Material previewValidMaterial;
        public Material previewInvalidMaterial;
        public Material starMaterial;

        public GameObject GetExtractorPrefab(int level)
        {
            if (extractorLevelPrefabs == null || extractorLevelPrefabs.Length == 0) return null;
            return extractorLevelPrefabs[Mathf.Clamp(level, 1, extractorLevelPrefabs.Length) - 1];
        }

        public GameObject GetMeteorPrefab(MeteorSize size)
        {
            int i = (int)size;
            return meteorPrefabs != null && i >= 0 && i < meteorPrefabs.Length ? meteorPrefabs[i] : null;
        }
    }
}
