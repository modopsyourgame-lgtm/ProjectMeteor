using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 한 프리팹 안에 모델 변형 여러 개를 두고 생성(Awake)할 때 하나를 무작위로 고른다 (에셋 연결 2단계: 운석 소/중/대 각 3종, 파편 3종).
    /// 고르지 않은 변형은 없앤다(생성될 때마다 3개를 들고 있지 않게). 고른 변형을 담은 <see cref="pivot"/> 에 무작위 회전도 준다.
    /// 무작위는 자체 <see cref="System.Random"/> 을 쓴다: UnityEngine.Random 의 수열을 건드리면 운석 생성 방향 · 낙하 지점 같은 게임 무작위가 달라진다 (같은 시드의 웨이브를 두 세계에서 비트 단위로 비교하는 테스트가 있다).
    /// </summary>
    public sealed class VisualVariants : MonoBehaviour
    {
        [SerializeField, Tooltip("변형 모델 (생성 때 하나만 남긴다)")] GameObject[] variants;
        [SerializeField, Tooltip("변형들의 부모. 무작위 회전을 이 오브젝트에 준다 (없으면 회전하지 않는다)")] Transform pivot;
        [SerializeField, Tooltip("무작위 회전을 줄지")] bool randomRotation = true;

        // 프로세스 하나에 수열 하나: 같은 실행에서는 같은 순서로 나오지만 게임 무작위와는 따로다
        static System.Random rng = new System.Random(20261026);

        /// <summary>고른 변형의 번호 (0 부터). 아직 고르기 전이면 -1</summary>
        public int ChosenIndex { get; private set; } = -1;

        /// <summary>고른 변형 (없으면 null)</summary>
        public GameObject Chosen { get; private set; }

        public int VariantCount => variants != null ? variants.Length : 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => rng = new System.Random(20261026);

        void Awake()
        {
            Choose();
        }

        /// <summary>변형을 하나 고르고(이미 골랐으면 아무것도 안 한다) 나머지를 없앤다.</summary>
        public void Choose()
        {
            if (ChosenIndex >= 0 || variants == null || variants.Length == 0) return;

            ChosenIndex = rng.Next(variants.Length);
            Chosen = variants[ChosenIndex];
            for (int i = 0; i < variants.Length; i++)
            {
                if (i == ChosenIndex || variants[i] == null) continue;
                variants[i].SetActive(false);
                Destroy(variants[i]);
            }

            if (randomRotation && pivot != null)
            {
                // 균일한 무작위 회전 (쿼터니언 네 성분을 정규분포로)
                pivot.localRotation = new Quaternion(Gauss(), Gauss(), Gauss(), Gauss()).normalized;
            }
        }

        static float Gauss()
        {
            double u1 = 1.0 - rng.NextDouble(), u2 = rng.NextDouble();
            return (float)(System.Math.Sqrt(-2.0 * System.Math.Log(u1)) * System.Math.Cos(2.0 * System.Math.PI * u2));
        }
    }
}
