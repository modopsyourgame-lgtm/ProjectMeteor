using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>기존 건물/전선 노드를 쓰는 핵 사일로. 모델의 초기 회전과 소켓을 보존한다.</summary>
    public sealed class NukeSilo : Building
    {
        [SerializeField] Transform leftHatch;
        [SerializeField] Transform rightHatch;
        [SerializeField] Transform launchSocket;
        Quaternion leftRest, rightRest;
        bool restCaptured;
        GameObject round;
        static readonly NukeConfig Defaults = new NukeConfig();

        public override BuildingKind Kind => BuildingKind.NukeSilo;
        public override string DisplayName => "핵 사일로";
        public override float Consumption => Settings.energyConsumption;
        public NukeConfig Settings => GameManager.Instance != null ? GameManager.Instance.Config.nuke : Defaults;
        public Transform LeftHatch => leftHatch;
        public Transform RightHatch => rightHatch;
        public Transform LaunchSocket => launchSocket;
        public GameObject Round => round;
        public float HatchOpen01 { get; private set; }

        void Start() => EnsureRound();

        public void SetHatchOpen(float open01)
        {
            if (leftHatch == null || rightHatch == null) return;
            if (!restCaptured)
            {
                leftRest = leftHatch.localRotation;
                rightRest = rightHatch.localRotation;
                restCaptured = true;
            }
            HatchOpen01 = Mathf.Clamp01(open01);
            leftHatch.localRotation = leftRest * Quaternion.AngleAxis(Settings.hatchOpenDegrees * HatchOpen01, Vector3.up);
            rightHatch.localRotation = rightRest * Quaternion.AngleAxis(-Settings.hatchOpenDegrees * HatchOpen01, Vector3.up);
        }

        /// <summary>장전된 탄은 한 개만. 회전 0 부모 아래 FBX의 초기 회전은 바꾸지 않는다.</summary>
        public GameObject EnsureRound()
        {
            if (round != null || IsDestroyed || launchSocket == null) return round;
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.Catalog.nukeMissilePrefab == null) return null;
            round = Instantiate(gm.Catalog.nukeMissilePrefab, transform);
            round.name = "NukeRound";
            round.transform.SetPositionAndRotation(launchSocket.position - launchSocket.forward * Settings.stowDepth,
                Quaternion.LookRotation(launchSocket.forward, transform.forward));
            var missile = round.GetComponent<Missile>();
            if (missile != null) missile.enabled = false;
            return round;
        }
    }
}
