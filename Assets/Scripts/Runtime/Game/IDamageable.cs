namespace ProjectMeteor
{
    /// <summary>히트스캔(권총/포탑)에 피해를 받을 수 있는 대상. 지금은 운석뿐이지만 나중에 적/소행성도 이걸 쓴다.</summary>
    public interface IDamageable
    {
        bool IsAlive { get; }
        void TakeDamage(float amount);
    }
}
