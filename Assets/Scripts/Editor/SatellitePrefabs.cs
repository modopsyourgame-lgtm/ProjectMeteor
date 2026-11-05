using UnityEngine;

namespace ProjectMeteor.EditorTools
{
    /// <summary>
    /// 위성 프리팹 (9차 3단계): Unity 기본 도형(큐브 · 실린더 · 구)의 임시 조합 - 본체 + 태양 전지판 2장 + 안테나 기둥과 끝의 발광 구.
    /// 콜라이더가 없다(위성은 부딪히지 않는다). 재질은 이미 있는 것을 쓴다(본체 = 회색 LauncherHead, 전지판 = 남색 ShieldBase, 안테나 끝 = 청록 발광 LaserGlow).
    /// 정식 모델이 나오면 이 빌더만 바꾸면 된다: 루트에 <see cref="Satellite"/> 가 있고, 크기는 <c>satellite.visualScale</c> 배율이다.
    /// </summary>
    internal static class SatellitePrefabs
    {
        internal static GameObject Build(MeteorMaterials m, SatelliteConfig config)
        {
            var root = new GameObject("Satellite");
            root.AddComponent<Satellite>();
            float s = Mathf.Max(0.1f, config.visualScale);
            // 로컬 +Z = 진행 방향, +Y = 위(행성에서 멀어지는 쪽). 본체 1.0 x 0.8 x 1.6, 전지판 한 장 2.6 x 0.06 x 1.2 (좌우로 뻗음)
            Prims.Create("Body", Prims.Cube, m.LauncherHead, root.transform, Vector3.zero, new Vector3(1.0f, 0.8f, 1.6f) * s);
            Prims.Create("PanelLeft", Prims.Cube, m.ShieldBase, root.transform, new Vector3(-2.2f, 0f, 0f) * s, new Vector3(2.6f, 0.06f, 1.2f) * s);
            Prims.Create("PanelRight", Prims.Cube, m.ShieldBase, root.transform, new Vector3(2.2f, 0f, 0f) * s, new Vector3(2.6f, 0.06f, 1.2f) * s);
            Prims.Create("Mast", Prims.Cylinder, m.LauncherHead, root.transform, new Vector3(0f, 0.8f, 0f) * s, new Vector3(0.08f, 0.4f, 0.08f) * s);
            Prims.Create("Beacon", Prims.Sphere, m.LaserGlow, root.transform, new Vector3(0f, 1.25f, 0f) * s, Vector3.one * 0.26f * s);
            return root;
        }
    }
}
