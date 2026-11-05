namespace ProjectMeteor
{
    /// <summary>
    /// 미사일 발사대의 발사관 탄창 (9차 5단계, 순수 C#: 시계가 아니라 호출하는 쪽이 넘겨 주는 시간 조각으로만 움직인다).
    /// 발사관 N 개가 모두 장전된 채 시작해서 번호 순서(0 → 1 → ... → 0)로 한 발씩 나가고, 다시 채우는 시계는 <b>하나</b>다:
    /// 발사로 빈 발사관이 처음 생긴 순간 시작해서 재장전 시간마다 빈 발사관 하나가 <b>먼저 비운 것부터</b> 찬다 - 발사관마다 따로 쿨다운을 두면 연사 뒤에 N 발이 재장전 시간 안에 다시 나가 장기 평균 피해가 N 배가 된다.
    /// 그래서 처음 N 발은 연사(최소 간격만 두고)이고 그 뒤에는 재장전 시간마다 한 발이라, 장기 평균 발사 속도는 탄창이 없던 때와 같다 (1발 / 재장전 시간).
    /// 연사 사이의 최소 간격도 같은 시간 조각으로 줄어든다. 전력 효율을 곱한 시간 조각을 넘기면 재장전과 연사가 효율에 비례해 느려진다.
    /// 한 틱에 한 발만 쏜다는 것은 호출하는 쪽이 지킨다 (<see cref="Commit"/> 을 틱마다 한 번만 부른다).
    /// 쏠 발사관은 <see cref="PeekTube"/> 가 순환 순서로 고른다. 소켓에서 본 사선이 막혀 그 발사관으로 못 쏘면 호출하는 쪽이 같은 틱에 다음 장전된 발사관(<c>skip</c> + 1)을 시도할 수 있다 - 쏜 발사관만 <see cref="Commit"/> 한다.
    /// </summary>
    public sealed class TubeMagazine
    {
        bool[] loaded;
        int[] emptied;   // 비운 순서(가장 먼저 비운 발사관이 앞)의 환형 대기열: 재장전은 여기서 앞에서부터 채운다
        int emptiedHead, emptiedCount;
        int nextTube, loadedCount;
        float refillRemaining, salvoRemaining;

        public TubeMagazine(int tubeCount) { Reset(tubeCount); }

        /// <summary>발사관 수</summary>
        public int TubeCount => loaded.Length;
        /// <summary>지금 장전된 발사관 수</summary>
        public int LoadedCount => loadedCount;
        /// <summary>다음에 쏠 발사관 (순환)</summary>
        public int NextTube => nextTube;
        /// <summary>다음 발사관이 찰 때까지 남은 시간 (넘겨 받은 시간 단위, 모두 차 있으면 0)</summary>
        public float RefillRemaining => emptiedCount > 0 ? refillRemaining : 0f;
        /// <summary>연사 간격이 끝나기까지 남은 시간 (0 이면 지금 쏠 수 있다)</summary>
        public float SalvoRemaining => salvoRemaining > 0f ? salvoRemaining : 0f;
        /// <summary>장전된 발사관이 하나라도 있고 연사 간격이 지났는가</summary>
        public bool CanFire => loadedCount > 0 && salvoRemaining <= 0f;
        /// <summary>다음에 채워질 발사관 (가장 먼저 비운 것, 모두 차 있으면 -1)</summary>
        public int NextToRefill => emptiedCount > 0 ? emptied[emptiedHead] : -1;

        public bool IsLoaded(int tube) => tube >= 0 && tube < loaded.Length && loaded[tube];

        /// <summary>발사관 수를 바꾸며 모두 장전된 처음 상태로 되돌린다 (1 미만이면 1)</summary>
        public void Reset(int tubeCount)
        {
            int count = tubeCount < 1 ? 1 : tubeCount;
            if (loaded == null || loaded.Length != count) { loaded = new bool[count]; emptied = new int[count]; }
            for (int i = 0; i < count; i++) loaded[i] = true;
            loadedCount = count; nextTube = 0; emptiedHead = 0; emptiedCount = 0; refillRemaining = 0f; salvoRemaining = 0f;
        }

        /// <summary>
        /// 시간 조각 step 만큼 시계를 진행한다 (재장전 시계는 빈 발사관이 있을 때만 흐른다). 큰 step 에서는 시간이 허락하는 만큼 여러 발사관이 찬다.
        /// 재장전 시계의 초과분(음수)은 다음 발사관으로 이월해서 프레임이 거칠어도 평균 속도가 유지된다.
        /// </summary>
        public void Advance(float step, float reloadSeconds)
        {
            if (step < 0f) step = 0f;
            if (salvoRemaining > 0f) salvoRemaining -= step;
            if (emptiedCount == 0) { refillRemaining = 0f; return; }
            float reload = reloadSeconds < .05f ? .05f : reloadSeconds;
            refillRemaining -= step;
            while (refillRemaining <= 0f && emptiedCount > 0)
            {
                int tube = emptied[emptiedHead];
                emptiedHead = (emptiedHead + 1) % loaded.Length; emptiedCount--;
                loaded[tube] = true; loadedCount++;
                refillRemaining += reload;
            }
            if (emptiedCount == 0) refillRemaining = 0f;
        }

        /// <summary>
        /// 쏠 발사관을 고른다: nextTube 에서 시작해 순환 순서로 <c>skip</c> 개의 장전된 발사관을 건너뛴 다음 장전된 발사관 (skip 0 = 순서대로 다음).
        /// 쏠 수 없으면(<see cref="CanFire"/> 가 거짓이거나 건너뛸 만큼 장전된 발사관이 없으면) -1.
        /// 이 호출은 상태를 바꾸지 않는다 - 실제로 쐈을 때 <see cref="Commit"/> 을 부른다 (사선이 막혀 못 쏜 발사관은 부르지 않는다).
        /// </summary>
        public int PeekTube(int skip = 0)
        {
            if (!CanFire || skip < 0) return -1;
            for (int i = 0; i < loaded.Length; i++)
            {
                int tube = (nextTube + i) % loaded.Length;
                if (!loaded[tube]) continue;
                if (skip == 0) return tube;
                skip--;
            }
            return -1;
        }

        /// <summary>tube 에서 한 발 쐈다: 그 발사관을 비우고(재장전 대기열 맨 뒤), 다음 순서로 넘기고, 재장전 시계가 멈춰 있었다면 시작하고, 연사 간격을 건다.</summary>
        public void Commit(int tube, float reloadSeconds, float salvoSeconds)
        {
            if (tube < 0 || tube >= loaded.Length || !loaded[tube]) return;
            float reload = reloadSeconds < .05f ? .05f : reloadSeconds;
            loaded[tube] = false; loadedCount--;
            emptied[(emptiedHead + emptiedCount) % loaded.Length] = tube; emptiedCount++;
            nextTube = (tube + 1) % loaded.Length;
            if (refillRemaining <= 0f) refillRemaining = reload;   // 첫 빈 발사관이 생긴 순간 시계 시작 (이미 흐르는 시계는 그대로)
            salvoRemaining = (salvoRemaining < 0f ? salvoRemaining : 0f) + (salvoSeconds > 0f ? salvoSeconds : 0f);
        }

        /// <summary>쐈는지 여부와 상관없이 틱 끝에 부른다: 아무것도 쏘지 않은 틱에서는 연사 간격의 음수 초과분을 버린다 (쏠 곳이 없는 동안 음수로 쌓이지 않게).</summary>
        public void EndTick(bool fired)
        {
            if (!fired && salvoRemaining < 0f) salvoRemaining = 0f;
        }
    }
}
