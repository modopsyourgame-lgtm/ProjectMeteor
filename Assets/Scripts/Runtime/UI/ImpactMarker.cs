using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 예상 낙하 지점 표시 하나 (2차 5단계): 지표 위의 얇은 발광 링(반지름 = 그 운석의 피해 반경) + 발광 기둥. 프리팹 <c>PrefabCatalog.impactMarkerPrefab</c>.
    /// 행성의 자식으로 두고 행성 로컬 방향으로 배치하므로 행성이 자전해도 낙하 지점이 지표에 고정돼 보인다 (매 프레임 다시 놓을 필요가 없다).
    /// </summary>
    public sealed class ImpactMarker : MonoBehaviour
    {
        /// <summary>링을 이루는 선분 수 (곡선 분할일 뿐 게임 수치가 아니다)</summary>
        public const int RingSegments = 64;

        [SerializeField] LineRenderer ring;
        [SerializeField] Transform pillar;

        float ringRadius = -1f;

        /// <summary>이 표시가 가리키는 운석 (표시 중일 때)</summary>
        public Meteor Meteor { get; private set; }

        /// <summary>행성 로컬 단위 방향 (표시 중일 때)</summary>
        public Vector3 LocalDirection { get; private set; }

        /// <summary>링 반지름 (m)</summary>
        public float RingRadius => ringRadius;

        /// <summary>링(지표 위의 얇은 발광 선)과 기둥 (프리팹 구성 요소. 테스트가 크기와 위치를 읽는다)</summary>
        public LineRenderer Ring => ring;
        public Transform Pillar => pillar;

        public bool IsShown => gameObject.activeSelf;

        /// <summary>
        /// 행성 로컬 방향 localDirection 의 지표(지표 위 lift)에 놓는다: 위치 = 방향 x (행성 반지름 + lift), 위쪽 = 지표 법선.
        /// 링 반지름이 바뀔 때만 링 점을 다시 만든다.
        /// </summary>
        public void Show(Planet planet, Meteor meteor, Vector3 localDirection, float radius, DetectionConfig cfg)
        {
            ShowAt(planet, localDirection, radius, cfg);
            Meteor = meteor;
        }

        public void SetMaterial(Material material)
        {
            if (material == null) return;
            if (ring != null) ring.sharedMaterial = material;
            if (pillar != null && pillar.TryGetComponent(out Renderer renderer)) renderer.sharedMaterial = material;
        }

        public void ShowAt(CelestialBody body, Vector3 localDirection, float radius, DetectionConfig cfg)
        {
            if (transform.parent != body.transform) transform.SetParent(body.transform, false);
            Meteor = null;
            LocalDirection = localDirection;
            transform.localPosition = localDirection * (body.Radius + cfg.impactMarkerLift);
            transform.localRotation = SphereMath.AlignRotation(Vector3.up, localDirection);

            if (pillar != null)
            {
                float height = Mathf.Max(0f, cfg.impactMarkerPillarHeight);
                pillar.localPosition = new Vector3(0f, height * 0.5f, 0f);
                pillar.localScale = new Vector3(cfg.impactMarkerPillarWidth, height * 0.5f, cfg.impactMarkerPillarWidth); // 실린더 메시: 높이 2 -> 스케일 y = 높이 / 2
                pillar.gameObject.SetActive(height > 0f);
            }
            if (ring != null)
            {
                ring.widthMultiplier = cfg.impactMarkerRingWidth;
                if (!Mathf.Approximately(radius, ringRadius))
                {
                    ringRadius = radius;
                    ring.loop = true;
                    ring.useWorldSpace = false;
                    ring.positionCount = RingSegments;
                    for (int i = 0; i < RingSegments; i++)
                    {
                        float angle = i * (2f * Mathf.PI / RingSegments);
                        ring.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius));
                    }
                }
            }
            gameObject.SetActive(true);
        }

        public void Hide()
        {
            Meteor = null;
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }
    }
}
