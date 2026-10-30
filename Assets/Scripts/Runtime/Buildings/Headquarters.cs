using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>시작 지점을 지키는 본부. 피해 파괴만 게임오버로 이어지고 조용한 제거는 정리 용도다.</summary>
    public sealed class Headquarters : Building
    {
        static readonly HeadquartersConfig FallbackSettings = new HeadquartersConfig();
        public const string CannotDemolishMessage = "본부는 철거할 수 없습니다";

        GameManager registeredManager;

        public override BuildingKind Kind => BuildingKind.Headquarters;
        public override string DisplayName => "본부";
        public override string DemolishBlockReason => CannotDemolishMessage;
        public override int WireCapacity => WireSettings().hqCapacity;
        public override float Production
        {
            get
            {
                GameManager gm = GameManager.Instance;
                HeadquartersConfig settings = gm != null && gm.Config.headquarters != null ? gm.Config.headquarters : FallbackSettings;
                float output = settings.production;
                return output > 0f && !float.IsInfinity(output) ? output : 0f;
            }
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            registeredManager = GameManager.Instance;
            if (registeredManager != null) registeredManager.RegisterHeadquarters(this);
        }

        protected override void OnDisable()
        {
            // Break는 OnRemoved 다음에 Destroyed를 보낸다. 그 이벤트가 끝난 뒤 여기에서만 구독을 정리한다.
            if (registeredManager != null) registeredManager.UnregisterHeadquarters(this);
            registeredManager = null;
            base.OnDisable();
        }
    }
}
