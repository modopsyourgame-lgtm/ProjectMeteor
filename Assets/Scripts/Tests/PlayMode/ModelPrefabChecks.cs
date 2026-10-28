using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 에셋 연결 2단계: 건물 프리팹 테스트가 같이 쓰는 검사. 건물 프리팹은 이제 아트 모델(FBX)로 만든 것이라 임시 도형 시절의 '발광색 · 도형 구성으로 구분' 검사는
    /// '모델 구성(렌더러 수 · 삼각형 수)과 바닥 크기로 구분 + 기본 도형 없음 + 루트의 박스/캡슐 콜라이더 하나 + 발광 피크 1.8 이하'로 바뀌었다.
    /// (모든 모델이 같은 공유 재질 4종을 쓰므로 건물을 발광색으로 가를 수 없다. 사람이 보는 구분은 모델 모양이다.)
    /// </summary>
    internal static class ModelPrefabChecks
    {
        /// <summary>
        /// 그려지는 메시 수: 켜진 렌더러가 있는 MeshFilter 의 수 (에셋 연결 6단계: 건물 프리팹은 부품을 재질별로 합친 메시를 그리고 원래 부품 렌더러는 꺼 둔다).
        /// 건설 유령이 복제하는 부품 수와 같다 (돔은 includeDome 으로 고른다).
        /// </summary>
        public static int DrawnMeshCount(GameObject prefab, bool includeDome = false)
        {
            int count = 0;
            foreach (MeshFilter mf in prefab.GetComponentsInChildren<MeshFilter>())
            {
                if (!includeDome && mf.name == BuildPreview.IgnoredPartName) continue;
                var r = mf.GetComponent<MeshRenderer>();
                if (r != null && !r.enabled) continue;
                count++;
            }
            return count;
        }

        /// <summary>그려지는 렌더러 수 / 삼각형 수 / 콜라이더 크기. 모델마다 다르다 (돔은 건물 모양이 아니라 뺀다).</summary>
        public static string Shape(GameObject prefab)
        {
            int parts = 0, triangles = 0;
            foreach (MeshFilter mf in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.name == BuildPreview.IgnoredPartName || mf.sharedMesh == null) continue;
                var drawn = mf.GetComponent<MeshRenderer>();
                if (drawn != null && !drawn.enabled) continue;   // 꺼진 원래 부품은 그려지지 않는다
                parts++;
                for (int s = 0; s < mf.sharedMesh.subMeshCount; s++) triangles += (int)(mf.sharedMesh.GetSubMesh(s).indexCount / 3);
            }
            Vector3 size = Vector3.zero;
            if (prefab.GetComponent<CapsuleCollider>() != null) size = new Vector3(prefab.GetComponent<CapsuleCollider>().radius * 2f, prefab.GetComponent<CapsuleCollider>().height, 0f);
            else if (prefab.GetComponent<BoxCollider>() != null) size = prefab.GetComponent<BoxCollider>().size;
            return $"렌더러 {parts} / 삼각형 {triangles} / 콜라이더 {size.x:F2}x{size.y:F2}x{size.z:F2}";
        }

        /// <summary>프리팹의 모든 렌더러(선/궤적 제외)의 모든 재질 슬롯 발광 피크가 max 이하 (톤맵이 없어 1 을 크게 넘으면 흰색으로 잘린다)</summary>
        public static void AssertEmissionPeakAtMost(GameObject prefab, float max)
        {
            foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>(true))
            {
                if (r is LineRenderer || r is TrailRenderer) continue;
                foreach (Material m in r.sharedMaterials)
                {
                    Assert.IsNotNull(m, prefab.name + "/" + r.name + " 재질 슬롯이 비어 있다");
                    Assert.LessOrEqual(m.GetColor("_EmissionColor").maxColorComponent, max + 1e-3f, prefab.name + "/" + r.name + " 발광 피크");
                }
            }
        }

        /// <summary>기본 도형(구/큐브/실린더) 메시가 하나도 없다 (보호막 돔은 기존 처리 유지라 뺀다)</summary>
        public static void AssertNoPrimitiveShapes(GameObject prefab)
        {
            foreach (MeshFilter mf in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.name == BuildPreview.IgnoredPartName) continue;
                string meshName = mf.sharedMesh != null ? mf.sharedMesh.name : "";
                Assert.IsFalse(meshName == "Sphere" || meshName == "Cube" || meshName == "Cylinder", prefab.name + "/" + mf.name + ": 임시 기본 도형이 남아 있다 (" + meshName + ")");
            }
        }

        /// <summary>
        /// 아트 모델로 만든 건물 프리팹의 공통 검사: 건물 컴포넌트와 종류, 루트에 박스/캡슐 콜라이더 하나(메시 콜라이더 없음), 기본 도형 없음,
        /// 전선 고정점이 정해져 있음, 발광 피크 1.8 이하, 다른 건물 프리팹과 다른 에셋이고 모델 구성도 다르다. 모델 구성(Shape)을 돌려준다.
        /// </summary>
        public static string AssertModelBuilding(GameObject prefab, BuildingKind kind, IEnumerable<GameObject> others)
        {
            Assert.IsNotNull(prefab, kind + " 프리팹");
            var building = prefab.GetComponent<Building>();
            Assert.IsNotNull(building, kind + ": 건물 컴포넌트");
            Assert.AreEqual(kind, building.Kind);
            Assert.AreEqual(1, prefab.GetComponents<Collider>().Length, kind + ": 조준용 콜라이더는 루트에 하나");
            Assert.IsTrue(prefab.GetComponent<BoxCollider>() != null || prefab.GetComponent<CapsuleCollider>() != null, kind + ": 모델 크기에 맞춘 박스/캡슐");
            Assert.IsEmpty(prefab.GetComponentsInChildren<MeshCollider>(true), kind + ": 메시 콜라이더 없음");
            AssertNoPrimitiveShapes(prefab);
            AssertEmissionPeakAtMost(prefab, 1.8f);
            Assert.AreNotEqual(new Vector3(0f, 1.5f, 0f), building.WireAnchorPosition, kind + ": 전선 고정점(WireAnchor)이 모델의 소켓으로 정해져 있다 (없으면 루트 위 1.5m 로 물러난다)");

            string shape = Shape(prefab);
            foreach (GameObject other in others)
            {
                if (other == null) continue;
                Assert.AreNotSame(prefab, other, kind + ": 건물마다 프리팹이 분리돼 있다 (" + other.name + ")");
                Assert.AreNotEqual(shape, Shape(other), kind + ": 모델 구성이 " + other.name + " 와 다르다");
            }
            return shape;
        }

        /// <summary>
        /// 우주선 프리팹의 공통 검사 (3차 2단계): Spaceship 컴포넌트가 있고 건물이 아니며, 콜라이더 · 리지드바디가 하나도 없고 (조준 · 사격 · 카메라 · 건설 판정에 걸리지 않는다), 기본 도형이 없고,
        /// 그려지는 합친 메시가 있고, 모든 재질 슬롯에 재질이 있으며 발광 피크가 1.8 이하이고(배기 파티클 재질은 기본 색 밝기도 본다), 건물 프리팹과 다른 에셋이다.
        /// </summary>
        public static void AssertSpaceshipPrefab(GameObject prefab, IEnumerable<GameObject> buildingPrefabs)
        {
            Assert.IsNotNull(prefab, "우주선 프리팹");
            Assert.IsNotNull(prefab.GetComponent<Spaceship>(), "Spaceship 컴포넌트");
            Assert.IsNull(prefab.GetComponent<Building>(), "우주선은 건물이 아니다");
            Assert.IsEmpty(prefab.GetComponentsInChildren<Collider>(true), "우주선에는 콜라이더가 없다 (조준 · 사격 · 카메라 · 건설 판정에 걸리지 않는다)");
            Assert.IsEmpty(prefab.GetComponentsInChildren<Rigidbody>(true), "우주선에는 리지드바디가 없다 (직접 적분한다)");
            AssertNoPrimitiveShapes(prefab);
            Assert.Greater(DrawnMeshCount(prefab), 0, "그려지는 합친 메시가 있다");
            foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>(true))
            {
                foreach (Material m in r.sharedMaterials)
                {
                    Assert.IsNotNull(m, prefab.name + "/" + r.name + " 재질 슬롯이 비어 있다");
                    if (m.HasProperty("_EmissionColor")) Assert.LessOrEqual(m.GetColor("_EmissionColor").maxColorComponent, 1.8f + 1e-3f, prefab.name + "/" + r.name + " 발광 피크");
                    if (r is ParticleSystemRenderer && m.HasProperty("_BaseColor")) Assert.LessOrEqual(m.GetColor("_BaseColor").maxColorComponent, 1.8f + 1e-3f, prefab.name + "/" + r.name + " 파티클 밝기 피크");
                }
            }
            foreach (GameObject other in buildingPrefabs)
            {
                if (other != null) Assert.AreNotSame(prefab, other, "우주선은 건물 프리팹(" + other.name + ")과 따로 있는 프리팹이다");
            }
        }

        /// <summary>카탈로그의 건물 프리팹 중 self 자리 하나를 뺀 나머지 (같은 에셋이 다른 자리에도 들어가 있으면 그것은 남아서 '프리팹 분리' 검사에 걸린다)</summary>
        public static List<GameObject> OthersOf(PrefabCatalog catalog, GameObject self)
        {
            List<GameObject> list = AllBuildingPrefabs(catalog);
            int index = list.IndexOf(self);
            Assert.GreaterOrEqual(index, 0, "카탈로그의 건물 프리팹 목록에 " + (self != null ? self.name : "null") + " 가 있다");
            list.RemoveAt(index);
            return list;
        }

        /// <summary>카탈로그의 건물 프리팹 전부 (추출기 Lv1~5 + 나머지 9종)</summary>
        public static List<GameObject> AllBuildingPrefabs(PrefabCatalog catalog)
        {
            var list = new List<GameObject>();
            for (int level = 1; level <= 5; level++) list.Add(catalog.GetExtractorPrefab(level));
            list.Add(catalog.turretPrefab);
            list.Add(catalog.missileLauncherPrefab);
            list.Add(catalog.laserPrefab);
            list.Add(catalog.shieldGeneratorPrefab);
            list.Add(catalog.radarPrefab);
            list.Add(catalog.pylonPrefab);
            list.Add(catalog.launchPadPrefab);
            list.Add(catalog.transmitterPrefab);
            list.Add(catalog.receiverPrefab);
            return list;
        }
    }
}
