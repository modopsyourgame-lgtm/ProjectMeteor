using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    public class NukeModelPlayTests
    {
        TestWorld world;
        [TearDown] public void Cleanup() => world?.Dispose();

        static Transform Node(Transform parent, string name) => parent.GetComponentsInChildren<Transform>(true).Single(t => t.name == name);

        static Bounds PartBounds(MeshFilter part, Transform reference)
        {
            Bounds b = part.sharedMesh.bounds;
            var result = new Bounds();
            Matrix4x4 m = reference.worldToLocalMatrix * part.transform.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = m.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                if (i == 0) result = new Bounds(p, Vector3.zero); else result.Encapsulate(p);
            }
            return result;
        }

        static Bounds MeshBounds(Transform root, Transform reference)
        {
            var parts = root.GetComponentsInChildren<MeshFilter>(true).Where(p => !p.name.StartsWith("Combined_")).ToArray();
            Assert.IsNotEmpty(parts);
            Bounds result = PartBounds(parts[0], reference);
            foreach (var part in parts) result.Encapsulate(PartBounds(part, reference));
            return result;
        }

        [Test]
        public void GroundPivot_Sockets_StowedRound_AndPowerWire_UseTheImportedModel()
        {
            world = TestWorld.Create();
            var silo = (NukeSilo)world.SpawnBuilding(BuildingKind.NukeSilo, Vector3.up);
            Bounds b = MeshBounds(silo.transform.Find("Visual"), silo.transform);
            Assert.AreEqual(10, b.size.x, .01f);
            Assert.AreEqual(10, b.size.z, .01f);
            Assert.AreEqual(-15, b.min.y, .01f);
            Assert.AreEqual(4, b.max.y, .01f);
            Assert.AreEqual(7.1f, silo.FootprintRadius);
            var box = silo.GetComponent<BoxCollider>();
            Assert.AreEqual(0, box.center.y - box.size.y / 2, .001f);
            Assert.That(box.size.y, Is.InRange(4.85f, 4.88f));
            Transform launch = silo.LaunchSocket;
            Assert.Less(Vector3.Distance(new Vector3(0, 2.57f, 0), silo.transform.InverseTransformPoint(launch.position)), .005f);
            Assert.Less(Vector3.Angle(silo.transform.up, launch.forward), .01f);
            GameObject round = silo.EnsureRound();
            for (int i = 0; i < 10; i++) Assert.AreSame(round, silo.EnsureRound());
            Assert.AreEqual(1, silo.GetComponentsInChildren<Missile>(true).Length, "사일로당 탄 한 발");
            Assert.AreEqual(0, Missile.Active.Count, "대기 탄은 비행 중 목록에 들어가지 않는다");
            Assert.Less(Vector3.Distance(launch.position - launch.forward * 3.77f, round.transform.position), .005f);
            Assert.Less(Vector3.Angle(round.transform.forward, launch.forward), .01f);
            var exhaust = Node(round.transform, "Socket_Exhaust");
            Assert.Less(Vector3.Distance(new Vector3(0, 0, -3), round.transform.InverseTransformPoint(exhaust.position)), .005f);
            Assert.Less(Vector3.Angle(exhaust.forward, -round.transform.forward), .01f);
            var pole = world.SpawnBuilding(BuildingKind.WirePoleMk1, world.Offset(Vector3.up, 20, Vector3.forward));
            Assert.IsTrue(world.Gm.Wiring.TryConnect(silo, pole, out WireCheck check), check.ToString());
            Assert.AreEqual(1, silo.WireCapacity);
            Assert.Less(Vector3.Distance(silo.WireAnchorPosition, Node(silo.transform, "Socket_Power").position), .001f);
            Assert.Less(Vector3.Distance(new Vector3(-2.9f, 1.955f, 4.78f), silo.transform.InverseTransformPoint(silo.WireAnchorPosition)), .005f);
            Metric.Log($"핵 모델: 바닥{b.size.x:F3}x{b.size.z:F3}, 지하{-b.min.y:F3}/지상{b.max.y:F3}m, 지상 콜라이더{box.size.y:F4}m, 단자 연결 성공, 대기탄1개");
        }

        [TestCase(0f)]
        [TestCase(57f)]
        [TestCase(180f)]
        public void Hatches_OpenUpwardWithChildren_AndTheWholeMissileClearsTheOpenShaft(float orientation)
        {
            world = TestWorld.Create();
            var silo = (NukeSilo)world.SpawnBuilding(BuildingKind.NukeSilo, Quaternion.AngleAxis(orientation, Vector3.right) * Vector3.up);
            Transform left = silo.LeftHatch, right = silo.RightHatch;
            Quaternion l = left.localRotation, r = right.localRotation;
            Transform[] children = left.GetComponentsInChildren<Transform>(true).Concat(right.GetComponentsInChildren<Transform>(true)).Where(t => t != left && t != right).ToArray();
            Vector3[] locals = children.Select(t => t.localPosition).ToArray();
            Assert.GreaterOrEqual(children.Length, 38);
            var round = silo.EnsureRound();
            var parts = silo.transform.Find("Visual").GetComponentsInChildren<MeshFilter>(true).Where(p => !p.name.StartsWith("Combined_")).ToArray();
            int closedHits = 0, openHits = 0;
            float openTop = 0;
            for (int mode = 0; mode <= 1; mode++)
            {
                silo.SetHatchOpen(mode);
                if (mode == 1)
                {
                    Assert.Less(Quaternion.Angle(left.localRotation, l * Quaternion.AngleAxis(110, Vector3.up)), .02f);
                    Assert.Less(Quaternion.Angle(right.localRotation, r * Quaternion.AngleAxis(-110, Vector3.up)), .02f);
                    openTop = MeshBounds(silo.transform.Find("Visual"), silo.transform).max.y;
                    Assert.That(openTop, Is.InRange(4.68f, 4.72f), "위로 열림");
                }
                Bounds[] obstacles = parts.Select(p => PartBounds(p, silo.transform)).ToArray();
                for (int step = 0; step <= 112; step++)
                {
                    float height = -1.2f + step * .1f;
                    round.transform.position = silo.transform.TransformPoint(new Vector3(0, height, 0));
                    Bounds missile = MeshBounds(round.transform, silo.transform);
                    foreach (Bounds obstacle in obstacles)
                    {
                        if (!missile.Intersects(obstacle)) continue;
                        if (mode == 0) closedHits++; else openHits++;
                    }
                }
            }
            Assert.Greater(closedHits, 0, "닫힌 덮개 대조군은 비행 통로를 막는다");
            Assert.AreEqual(0, openHits, "지하 대기부터 중심높이10m까지 모든 개별 부품의 AABB와 비접촉");
            for (int i = 0; i < children.Length; i++) Assert.Less(Vector3.Distance(locals[i], children[i].localPosition), .00001f, "자식의 힌지 상대 위치 유지");
            silo.SetHatchOpen(0);
            Assert.Less(Quaternion.Angle(l, left.localRotation), .02f);
            Assert.Less(Quaternion.Angle(r, right.localRotation), .02f);
            Metric.Log($"핵 발사통로: 방향{orientation}°, 부품{parts.Length}, 닫힘 접촉{closedHits}, 열림 접촉{openHits}, 열린 지상높이{openTop:F4}m, 자식{children.Length}개 동반");
        }

        [Test]
        public void PowerUsesTheExistingGrid_AndObservesEditedConsumption()
        {
            world = TestWorld.Create();
            var silo = (NukeSilo)world.SpawnBuilding(BuildingKind.NukeSilo, Vector3.up);
            var source = world.SpawnExtractor(world.Offset(Vector3.up, 20, Vector3.forward), 2, 1);
            Assert.IsTrue(world.Gm.Wiring.TryConnect(source, silo, out _));
            Assert.AreEqual(30, silo.Consumption);
            Assert.AreEqual(1, silo.PowerSatisfaction);
            world.Config.nuke.energyConsumption = 180;
            Assert.AreEqual(.5f, silo.PowerSatisfaction, .0001f);
            Assert.AreEqual(6510, world.Gm.Buildings.CostOf(BuildingKind.NukeSilo).Total);
        }
    }
}
