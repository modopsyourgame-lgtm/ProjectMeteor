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

        /// <summary>
        /// 카탈로그의 건물 프리팹 전부 (추출기 Lv1~5 + 나머지 9종 = 14개). 3차 3단계의 전선 기둥 Mk1~Mk3 는 <b>일부러 넣지 않았다</b>: 세 프리팹이 같은 WirePole 모델이라
        /// <see cref="AssertModelBuilding"/> 의 '다른 건물 프리팹과 모델 구성(Shape)이 다르다' 검사를 받을 수 없다 - 기둥은 <see cref="WirePolePrefabs"/> / <see cref="AssertWirePolePrefabs"/> 로 따로 본다.
        /// </summary>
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

        // ── 전선 기둥 (3차 3단계) ───────────────────────────────

        /// <summary>카탈로그의 전선 기둥 프리팹 3종 (Mk1 / Mk2 / Mk3 순서). 같은 WirePole 모델이다 - <see cref="AllBuildingPrefabs"/> 에는 들어 있지 않다.</summary>
        public static List<GameObject> WirePolePrefabs(PrefabCatalog catalog)
        {
            return new List<GameObject> { catalog.wirePoleMk1Prefab, catalog.wirePoleMk2Prefab, catalog.wirePoleMk3Prefab };
        }

        /// <summary>Accent 슬롯을 쓰는 공유 재질과 그 등급 변형의 이름 접두사 (Art_Accent / Art_Accent_Mk2 / Art_Accent_Mk3)</summary>
        const string AccentMaterialPrefix = "Art_Accent";

        /// <summary>그려지는 렌더러(합친 메시)의 (재질 이름 : 삼각형 수 : 정점 수 : 메시 경계) 목록, 정렬. accentAsOne 이면 Accent 계열 재질 이름을 하나('Art_Accent*')로 본다 (등급 사이를 견줄 때).</summary>
        static List<string> DrawnSignature(GameObject prefab, bool accentAsOne)
        {
            var list = new List<string>();
            foreach (MeshFilter mf in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                var r = mf.GetComponent<MeshRenderer>();
                if (r == null || !r.enabled || mf.sharedMesh == null || mf.name == BuildPreview.IgnoredPartName) continue;
                Mesh mesh = mf.sharedMesh;
                int triangles = 0;
                for (int s = 0; s < mesh.subMeshCount; s++) triangles += (int)(mesh.GetSubMesh(s).indexCount / 3);
                string material = r.sharedMaterial != null ? r.sharedMaterial.name : "(null)";
                if (accentAsOne && material.StartsWith(AccentMaterialPrefix)) material = AccentMaterialPrefix + "*";
                list.Add(material + ":" + triangles + "tri:" + mesh.vertexCount + "v:" + mesh.bounds.center.ToString("F3") + mesh.bounds.size.ToString("F3"));
            }
            list.Sort(string.CompareOrdinal);
            return list;
        }

        /// <summary>프리팹의 모든 렌더러(꺼 둔 원래 부품 포함)가 쓰는 재질 중 Accent 계열 재질의 이름</summary>
        static List<string> AccentMaterialNames(GameObject prefab)
        {
            var names = new List<string>();
            foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>(true))
            {
                foreach (Material m in r.sharedMaterials)
                {
                    if (m != null && m.name.StartsWith(AccentMaterialPrefix) && !names.Contains(m.name)) names.Add(m.name);
                }
            }
            names.Sort(string.CompareOrdinal);
            return names;
        }

        /// <summary>
        /// 전선 기둥 프리팹 3종의 공통 검사 (3차 3단계). 세 등급이 같은 모델(WirePole.fbx)이라 <see cref="AssertModelBuilding"/> 의 '다른 건물과 모델 구성이 다르다' 검사는 맞지 않는다 - 대신:
        /// 프리팹 3개가 서로 다른 에셋이고 건물 프리팹과도 다르며, WirePole 컴포넌트의 등급이 1 / 2 / 3 이고 종류와 연결 수(<see cref="WirePole.CapacityOf"/> 4 / 7 / 10)가 등급대로이며, 생산 · 소비가 0 이고,
        /// 루트에 박스/캡슐 콜라이더 하나, 기본 도형 없음, 발광 피크 1.8 이하, 전선 고정점이 모델의 Socket_Wire (기둥 꼭대기 한가운데, 높이 약 2m)이고,
        /// 모델 구성(그려지는 렌더러 · 삼각형 · 정점 · 경계 · 콜라이더)이 세 등급 모두 같고 <b>Accent 재질만</b> 다르다 (등급마다 다른 색). 모델 구성(<see cref="Shape"/>)을 돌려준다.
        /// </summary>
        public static string AssertWirePolePrefabs(PrefabCatalog catalog, WireConfig wire, IEnumerable<GameObject> buildingPrefabs)
        {
            List<GameObject> poles = WirePolePrefabs(catalog);
            Assert.AreEqual(3, poles.Count);
            int[] capacities = { 4, 7, 10 };
            string[] accents = { "Art_Accent", "Art_Accent_Mk2", "Art_Accent_Mk3" };
            string referenceShape = null;
            List<string> referenceSignature = null;
            var accentColors = new Color[3];
            for (int i = 0; i < 3; i++)
            {
                int tier = i + 1;
                GameObject prefab = poles[i];
                string who = "전선 기둥 Mk" + tier;
                Assert.IsNotNull(prefab, who + " 프리팹");
                for (int j = 0; j < i; j++) Assert.AreNotSame(poles[j], prefab, who + ": 등급마다 프리팹이 분리돼 있다");
                foreach (GameObject other in buildingPrefabs)
                {
                    if (other != null) Assert.AreNotSame(prefab, other, who + ": 다른 건물 프리팹(" + other.name + ")과 따로 있는 프리팹이다");
                }

                var pole = prefab.GetComponent<WirePole>();
                Assert.IsNotNull(pole, who + ": WirePole 컴포넌트");
                Assert.AreEqual(tier, pole.Tier, who + ": 등급");
                Assert.AreEqual(WirePole.KindOfTier(tier), pole.Kind, who + ": 건물 종류");
                Assert.IsTrue(WirePole.IsPoleKind(pole.Kind), who + ": 전선 기둥 종류");
                Assert.AreEqual(capacities[i], WirePole.CapacityOf(tier, wire), who + ": 연결 수 (Mk1 4 / Mk2 7 / Mk3 10)");
                Assert.AreEqual("전선 기둥 Mk" + tier, pole.DisplayName, who + ": 표시 이름");
                Assert.AreEqual(0f, pole.Production, who + ": 생산 0 (순수 중계 노드)");
                Assert.AreEqual(0f, pole.Consumption, who + ": 소비 0");

                Assert.AreEqual(1, prefab.GetComponents<Collider>().Length, who + ": 조준용 콜라이더는 루트에 하나");
                Assert.IsTrue(prefab.GetComponent<BoxCollider>() != null || prefab.GetComponent<CapsuleCollider>() != null, who + ": 모델 크기에 맞춘 박스/캡슐");
                Assert.IsEmpty(prefab.GetComponentsInChildren<MeshCollider>(true), who + ": 메시 콜라이더 없음");
                Assert.AreEqual(1, prefab.GetComponentsInChildren<Collider>(true).Length, who + ": 모델 아래에는 콜라이더가 없다");
                AssertNoPrimitiveShapes(prefab);
                AssertEmissionPeakAtMost(prefab, 1.8f);
                Assert.IsNull(prefab.transform.Find("WirePole"), who + ": 기둥 안에 또 기둥은 없다");

                // 전선 고정점: 모델의 Socket_Wire = 기둥 꼭대기 한가운데 (높이 약 2m). 소켓 없이 물러나는 값(루트 위 1.5m)이 아니다
                Vector3 anchor = pole.WireAnchorPosition - prefab.transform.position;
                Assert.AreEqual(2f, anchor.y, 0.05f, who + ": 전선 고정점 높이 = Socket_Wire 약 2m");
                Assert.Less(new Vector2(anchor.x, anchor.z).magnitude, 0.05f, who + ": 전선 고정점은 기둥 꼭대기 한가운데");

                // 같은 모델 · 같은 메시: 모델 구성(Shape)과 합친 메시의 (재질 : 삼각형 : 정점 : 경계) 목록이 세 등급 모두 같다 (Accent 재질 이름만 하나로 본다)
                string shape = Shape(prefab);
                List<string> signature = DrawnSignature(prefab, true);
                Assert.Greater(signature.Count, 0, who + ": 그려지는 합친 메시가 있다");
                if (referenceShape == null)
                {
                    referenceShape = shape;
                    referenceSignature = signature;
                }
                else
                {
                    Assert.AreEqual(referenceShape, shape, who + ": Mk1 과 모델 구성이 같다 (같은 모델)");
                    CollectionAssert.AreEqual(referenceSignature, signature, who + ": Mk1 과 합친 메시(삼각형 · 정점 · 경계)가 같다 - 다른 것은 Accent 재질뿐이다");
                }

                // Accent 재질: 이 등급의 것 하나뿐 (꺼 둔 원래 부품까지), 그려지는 Accent 메시도 그 재질
                CollectionAssert.AreEqual(new[] { accents[i] }, AccentMaterialNames(prefab), who + ": 모든 렌더러가 이 등급의 Accent 재질만 쓴다");
                Material drawnAccent = null;
                foreach (MeshFilter mf in prefab.GetComponentsInChildren<MeshFilter>(true))
                {
                    var r = mf.GetComponent<MeshRenderer>();
                    if (r == null || !r.enabled || r.sharedMaterial == null || !r.sharedMaterial.name.StartsWith(AccentMaterialPrefix)) continue;
                    Assert.IsNull(drawnAccent, who + ": 그려지는 Accent 메시는 하나");
                    drawnAccent = r.sharedMaterial;
                }
                Assert.IsNotNull(drawnAccent, who + ": 그려지는 Accent 메시");
                Assert.AreEqual(accents[i], drawnAccent.name, who + ": 그려지는 Accent 메시의 재질");
                Assert.AreEqual(0f, drawnAccent.GetColor("_EmissionColor").maxColorComponent, 1e-6f, who + ": Accent 는 무광 (발광 없음)");
                accentColors[i] = drawnAccent.GetColor("_BaseColor");
            }
            for (int a = 0; a < 3; a++)
            {
                for (int b = a + 1; b < 3; b++)
                {
                    float distance = Vector3.Distance(new Vector3(accentColors[a].r, accentColors[a].g, accentColors[a].b), new Vector3(accentColors[b].r, accentColors[b].g, accentColors[b].b));
                    Assert.GreaterOrEqual(distance, 0.15f, "Mk" + (a + 1) + " 과 Mk" + (b + 1) + " 의 Accent 색이 구분된다 (화면 색 거리 " + distance.ToString("F2") + ")");
                }
            }
            return referenceShape;
        }
    }
}
