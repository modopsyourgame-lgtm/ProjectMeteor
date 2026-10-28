using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>성능 시험의 GC 카운터 대조군. 켰을 때만 실제 Update마다 알려진 크기의 배열을 한 개 할당한다.</summary>
    public sealed class Phase3GcControl : MonoBehaviour
    {
        public const int PayloadBytes = 64 * 1024;
        public bool Allocate;
        byte[] retained;

        void Update()
        {
            if (Allocate) retained = new byte[PayloadBytes];
        }

        public int RetainedBytes => retained != null ? retained.Length : 0;
    }
}
