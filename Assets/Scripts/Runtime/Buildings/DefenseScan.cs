namespace ProjectMeteor
{
    /// <summary>
    /// 미사일 발사대가 지금 쏘지 못하는 이유 (9차 5단계). 발사대가 한 틱의 결과로 기록하고 HUD 가 읽기만 한다 (HUD 가 따로 탐색하지 않는다).
    /// 우선순위: 전력 없음 > (표적이 있으면) 재장전 · 사선 > (표적이 없으면) 가장 가까운 지상 후보가 걸린 이유 > 표적 없음.
    /// </summary>
    public enum FireBlock : byte
    {
        /// <summary>막힌 것이 없다: 쏠 수 있거나 교전 중</summary>
        None = 0,
        /// <summary>전력 효율 0</summary>
        NoPower,
        /// <summary>표적이 있지만 장전된 발사관이 없다</summary>
        Reloading,
        /// <summary>후보가 하나도 없다 (또는 소켓에서 다시 본 표적이 사거리 밖이거나 사라졌다)</summary>
        NoTarget,
        /// <summary>지상 후보가 직사 거리(300m) 밖이고 전력이 들어간 레이더 구역 밖이다</summary>
        OutsideRadarZone,
        /// <summary>지상 후보가 직사 거리 밖이고 레이더 구역 안이지만 그 레이더에 전력이 없다</summary>
        RadarUnpowered,
        /// <summary>직사로 쏴야 하는 후보의 사선(나무 · 건물 · 지형 · 곡률 · 다른 적)이 막혔다</summary>
        LineBlocked,
    }

    /// <summary>
    /// 한 번의 표적 탐색이 '왜 아무것도 못 골랐나'를 남기는 기록 (발사대마다 하나, 할당 없음). 탐색이 이미 후보마다 거리 · 레이더 · 사선을 판정하므로 그 결과를 적기만 한다.
    /// 가장 가까운 걸린 후보 하나의 이유만 남기므로, 이유를 가르는 비싼 조회(레이더 구역 확인)는 <see cref="IsNearer"/> 가 참일 때만 하면 된다.
    /// 표적을 고른 뒤에는 의미가 없다 (표적이 있으면 <see cref="FireBlock.None"/> 이거나 재장전 · 전력 · 사선이 이유).
    /// 거리는 미터다: 지상 후보는 발사대에서 지표를 따라 잰 호 길이, 그 밖은 3D 직선 거리 (한 탐색 안에서 후보끼리 견주는 값이라 섞어도 순서만 맞으면 된다).
    /// </summary>
    public sealed class DefenseScan
    {
        float nearest = float.PositiveInfinity;

        /// <summary>가장 가까운 걸린 후보의 이유 (없으면 <see cref="FireBlock.NoTarget"/>)</summary>
        public FireBlock Reason { get; private set; } = FireBlock.NoTarget;

        /// <summary>그 이유를 남긴 후보 (없으면 null)</summary>
        public ICombatTarget Candidate { get; private set; }

        public void Reset() { Reason = FireBlock.NoTarget; Candidate = null; nearest = float.PositiveInfinity; }

        /// <summary>이 거리의 걸린 후보가 지금까지 적은 것보다 가까운가 (같으면 먼저 적은 쪽이 이긴다)</summary>
        public bool IsNearer(float distance) => distance < nearest;

        /// <summary>걸린 후보를 기록한다. 더 가까운 후보의 이유가 이긴다 (사람이 가장 먼저 눈여겨볼 것).</summary>
        public void Note(FireBlock reason, ICombatTarget candidate, float distance)
        {
            if (!(distance < nearest)) return;
            nearest = distance; Reason = reason; Candidate = candidate;
        }
    }
}
