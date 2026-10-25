using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 비행 중인 로켓 (2차 8단계). 건물이 아니다: 발사하는 순간 <see cref="RocketSystem"/> 이 프리팹(<c>PrefabCatalog.rocketPrefab</c>, 기본 도형 조합 + 하늘색 발광)으로 만들고 착륙하면 사라진다.
    /// 콜라이더가 없다(조준 · 사격 · 카메라 충돌에 걸리지 않는다). 위치와 자세는 <see cref="RocketSystem"/> 이 매 프레임 정한다 - 이 컴포넌트는 정적 목록(<see cref="Active"/>)만 갖는다.
    /// 프리팹 루트 원점이 로켓의 밑바닥이고 +Y 가 로켓의 위쪽이다. 탑승자(플레이어)의 위치는 이 원점이다.
    /// </summary>
    public sealed class Rocket : MonoBehaviour
    {
        static readonly List<Rocket> ActiveList = new List<Rocket>();

        /// <summary>지금 날고 있는 로켓 (비행은 한 번에 하나뿐이다). 착륙하면 즉시 빠진다.</summary>
        public static IReadOnlyList<Rocket> Active => ActiveList;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => ActiveList.Clear();

        void OnEnable()
        {
            if (!ActiveList.Contains(this)) ActiveList.Add(this);
        }

        void OnDisable()
        {
            ActiveList.Remove(this);
        }

        /// <summary>착륙: 즉시 비활성화(정적 목록에서 바로 빠진다)하고 프레임 끝에 없앤다.</summary>
        public void Release()
        {
            ActiveList.Remove(this);
            gameObject.SetActive(false);
            Destroy(gameObject);
        }
    }
}
