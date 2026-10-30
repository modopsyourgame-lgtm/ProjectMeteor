namespace ProjectMeteor
{
    /// <summary>전역 난수 상태를 읽거나 바꾸지 않는 월드 생성용 해시.</summary>
    public static class WorldHash
    {
        public static ulong Mix(ulong value)
        {
            unchecked
            {
                value = (value ^ (value >> 30)) * 0xbf58476d1ce4e5b9UL;
                value = (value ^ (value >> 27)) * 0x94d049bb133111ebUL;
                return value ^ (value >> 31);
            }
        }

        public static ulong Hash(int seed, int a, int b = 0, int c = 0, int d = 0, int e = 0, int f = 0)
        {
            unchecked
            {
                ulong value = Mix((uint)seed + 0x9e3779b97f4a7c15UL);
                value = Mix(value ^ (uint)a); value = Mix(value ^ (uint)b);
                value = Mix(value ^ (uint)c); value = Mix(value ^ (uint)d);
                value = Mix(value ^ (uint)e); return Mix(value ^ (uint)f);
            }
        }

        /// <summary>상위24비트로 [0,1) 값을 만든다. 플랫폼별 RNG 구현과 무관하다.</summary>
        public static float To01(ulong value) => (value >> 40) * (1f / 16777216f);
    }
}
