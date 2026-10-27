using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 건설 미리보기(반투명 유령). 실제 프리팹의 메시만 복제하므로 시설 스크립트가 켜지거나 목록에 등록되지 않는다.
    /// 배치 가능이면 초록, 불가능이면 빨강 재질로 바꿔 보여 준다.
    /// </summary>
    public sealed class BuildPreview
    {
        /// <summary>유령에 넣지 않는 도형의 이름 (보호막 발생기 프리팹의 돔)</summary>
        public const string IgnoredPartName = "Dome";

        GameObject root;
        GameObject source;
        Renderer[] renderers = new Renderer[0];
        int[] subMeshCounts = new int[0];
        GameObject appliedFor;   // 지금 재질을 입혀 둔 유령 루트 (Rebuild 로 새로 만들면 다시 입힌다)

        public bool IsVisible => root != null && root.activeSelf;

        public bool IsShowingValid { get; private set; }

        /// <summary>지금 입혀 둔 재질 (유효: 초록, 불가: 빨강)</summary>
        public Material CurrentMaterial { get; private set; }

        /// <summary>유령을 이루는 도형 수 (원본 프리팹의 메시 수와 같다)</summary>
        public int PartCount => renderers.Length;

        public Transform Root => root != null ? root.transform : null;

        public void Show(GameObject prefab, Placement placement, PrefabCatalog catalog)
        {
            if (prefab == null)
            {
                Hide();
                return;
            }
            if (root == null || source != prefab) Rebuild(prefab);

            root.SetActive(true);
            root.transform.SetPositionAndRotation(placement.Point, placement.Rotation);

            IsShowingValid = placement.IsValid;
            Material material = placement.IsValid ? catalog.previewValidMaterial : catalog.previewInvalidMaterial;
            if (material == CurrentMaterial && appliedFor == root) return; // 매 프레임 불리므로 재질이 같으면 다시 입히지 않는다 (모델은 도형이 수백 개라 배열을 매번 만들면 낭비다)
            CurrentMaterial = material;
            appliedFor = root;
            for (int i = 0; i < renderers.Length; i++)
            {
                // 아트 모델 메시는 재질 슬롯(서브메시)이 여러 개다. 서브메시마다 같은 유령 재질을 입혀야 모든 면이 보인다 (슬롯이 모자라면 나머지 서브메시는 그려지지 않는다).
                renderers[i].sharedMaterials = Repeat(material, subMeshCounts[i]);
            }
        }

        static Material[] Repeat(Material material, int count)
        {
            var array = new Material[Mathf.Max(1, count)];
            for (int i = 0; i < array.Length; i++) array[i] = material;
            return array;
        }

        public void Hide()
        {
            if (root != null) root.SetActive(false);
        }

        public void Dispose()
        {
            if (root != null) Object.Destroy(root);
            root = null;
            source = null;
        }

        void Rebuild(GameObject prefab)
        {
            if (root != null) Object.Destroy(root);
            root = new GameObject("BuildPreview");
            source = prefab;

            var list = new List<Renderer>();
            var counts = new List<int>();
            appliedFor = null;
            CurrentMaterial = null;
            Matrix4x4 toPrefabSpace = prefab.transform.worldToLocalMatrix;
            foreach (MeshFilter mf in prefab.GetComponentsInChildren<MeshFilter>())
            {
                // 보호막 발생기의 돔(반지름 수십 m)은 유령에 넣지 않는다: 건물 모양이 아니라 효과 범위이고, 미리보기 재질이 입혀지면 시야를 덮는다
                if (mf.name == IgnoredPartName) continue;
                // 에셋 연결 6단계: 부품을 재질별로 합친 프리팹은 원래 부품 렌더러를 꺼 둔다 - 꺼진 것은 그리지 않는 부품이라 유령에도 넣지 않는다 (같은 모양이 겹쳐 보이지 않게)
                var sourceRenderer = mf.GetComponent<MeshRenderer>();
                if (sourceRenderer != null && !sourceRenderer.enabled) continue;
                Matrix4x4 rel = toPrefabSpace * mf.transform.localToWorldMatrix;
                GameObject part = Prims.Create(mf.name, mf.sharedMesh, null, root.transform, rel.GetPosition(), rel.lossyScale);
                part.transform.localRotation = rel.rotation;
                var r = part.GetComponent<MeshRenderer>();
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                list.Add(r);
                counts.Add(mf.sharedMesh != null ? mf.sharedMesh.subMeshCount : 1);
            }
            renderers = list.ToArray();
            subMeshCounts = counts.ToArray();
        }
    }
}
