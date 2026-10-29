namespace ProjectMeteor
{
    /// <summary>
    /// 길게 누르기 진행 상태기계 (5차 1단계: 건물 철거 X 1초). 입력 장치 · 게임 상태를 모르는 순수 규칙이라 값(누름 · 허용 · 대상 · 시간)만 받아 프레임 없이 시험한다 (4단계 채집도 같은 규칙을 쓴다).
    /// <para>
    /// <b>규칙</b> -
    /// (1) <b>새로 누른 순간</b>(누름의 상승 에지)에 <c>allowed</c> 이고 대상이 있을 때만 시작한다. 우주선에서 X 를 누른 채 내렸거나, 죽은 채 · 모달 중에 · 아무것도 안 보고 눌렀거나,
    /// 시작했다가 취소된 뒤에도 계속 누르고 있는 것은 시작하지 않는다 (떼었다가 다시 눌러야 한다).
    /// (2) 시작한 뒤 누름이 풀리거나 허용이 풀리거나 대상이 바뀌거나 대상이 없어지면(0) 취소하고 진행을 0 으로 되돌린다.
    /// (3) 진행이 지속 시간에 닿는 틱에 <see cref="Completed"/> 를 <b>한 번</b> 내고 끝낸다 - 계속 누르고 있어도 다시 시작하지 않는다 (떼었다 눌러야 다시 시작).
    /// (4) 시작하는 틱은 시간을 세지 않는다 (그 프레임 안 어디서 눌렀는지 알 수 없고, 긴 프레임 하나에 곧바로 끝나 버리지 않게). 이후 틱마다 dt 를 더한다.
    /// </para>
    /// 시간 누적은 double 이다 (float 으로 0.1 초를 열 번 더하는 오차에 지속 시간 경계가 흔들리지 않게). dt 가 지속 시간보다 커도 끝은 한 번이다.
    /// </summary>
    public sealed class HoldProgress
    {
        /// <summary>지속 시간이 0 이하(또는 NaN)로 들어와도 0 으로 나누지 않도록 쓰는 아주 짧은 시간 (초)</summary>
        const double MinimumDuration = 0.0001;

        bool wasHeld;
        int key;
        double elapsed;

        /// <summary>진행률 0~1. 길게 누르는 중이 아니면 0, 끝난 틱(<see cref="Completed"/>)에는 1.</summary>
        public float Progress { get; private set; }

        /// <summary>길게 누르는 중인가: 시작했고 아직 끝나지도 취소되지도 않았다 (끝난 틱에는 이미 false)</summary>
        public bool Active { get; private set; }

        /// <summary>방금 부른 <see cref="Tick"/> 에서 진행이 끝났는가. 끝난 틱에만 true 이고 다음 틱에는 false.</summary>
        public bool Completed { get; private set; }

        /// <summary>
        /// 한 틱 진행한다 (매 프레임 부른다 - 누르고 있지 않은 프레임에도 불러야 누름의 상승 에지를 알 수 있다).
        /// </summary>
        /// <param name="dt">지난 시간 (초). 0 이하 · NaN 은 0 으로 본다. 건물 철거는 실제 <c>Time.deltaTime</c> (시간 배속과 무관, F10 일시정지에서는 0)</param>
        /// <param name="held">키를 누르고 있는가</param>
        /// <param name="allowed">지금 조작이 허용되는가 (게임 중 · 모달 없음 · 우주선을 몰고 있지 않음 ...). 시작할 때와 진행하는 동안 모두 참이어야 한다</param>
        /// <param name="targetKey">조준한 대상의 고유 번호. 0 은 대상 없음. 시작한 뒤 이 값이 바뀌면 취소한다</param>
        /// <param name="duration">끝까지 눌러야 하는 시간 (초)</param>
        public void Tick(float dt, bool held, bool allowed, int targetKey, float duration)
        {
            Completed = false;
            bool pressed = held && !wasHeld;   // 새로 누른 순간 (상승 에지)
            wasHeld = held;

            if (!held)
            {
                Cancel();
                return;
            }

            if (Active)
            {
                if (!allowed || targetKey == 0 || targetKey != key)
                {
                    Cancel();   // 누름 상태(wasHeld)는 그대로라 계속 누르고 있어도 다시 시작하지 않는다
                    return;
                }

                if (dt > 0f) elapsed += dt;
                double needed = duration > MinimumDuration ? duration : MinimumDuration;
                if (elapsed >= needed)
                {
                    Active = false;
                    key = 0;
                    elapsed = 0.0;
                    Progress = 1f;
                    Completed = true;
                    return;
                }
                Progress = (float)(elapsed / needed);
                return;
            }

            // 누르고 있지만 진행 중이 아니다: 새로 누른 순간에 허용되고 대상이 있을 때만 시작한다
            Progress = 0f;
            if (pressed && allowed && targetKey != 0)
            {
                Active = true;
                key = targetKey;
                elapsed = 0.0;
            }
        }

        /// <summary>
        /// 진행을 취소하고 0 으로 되돌린다. 키를 계속 누르고 있어도 다시 시작하지 않는다 (누름 상태는 기억한다 - 떼었다가 다시 눌러야 한다).
        /// 철거할 수 없는 건물을 새로 눌렀을 때 시작을 거두는 데 쓴다.
        /// </summary>
        public void Cancel()
        {
            Active = false;
            Completed = false;
            Progress = 0f;
            key = 0;
            elapsed = 0.0;
        }
    }
}
