using UnityEditor;
using UnityEngine;

namespace ProjectMeteor.EditorTools
{
    /// <summary>-batchmode -executeMethod 로 부르는 진입점 모음.</summary>
    public static class BatchTools
    {
        /// <summary>컴파일만 확인할 때 부르는 빈 메서드. 컴파일 에러가 있으면 여기까지 오지 못한다.</summary>
        public static void Ping()
        {
            Debug.Log("[BatchTools] Ping OK - 스크립트 컴파일 성공");
        }

        public static void BuildPrototype()
        {
            try
            {
                PrototypeBuilder.BuildAll();
                Debug.Log("[BatchTools] BuildPrototype OK");
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }
    }
}
