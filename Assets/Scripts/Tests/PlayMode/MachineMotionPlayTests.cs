using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 에셋 연결 4단계: 기계 부품의 움직임. 추출기의 드릴 · 기어 · (Lv5) 보조 드릴은 노드의 로컬 Z 축으로 돌고 피스톤 슬라이더는 로컬 Z 축으로 행정(manifest linear_actuators stroke)만큼 왕복하며,
    /// 속도는 전력망 충족률에 비례한다 (0 = 멈춤). 레이더 접시는 천천히 돌고 속도는 전력 효율에 비례한다.
    /// [Test] 안에서는 Update 가 돌지 않으므로 Tick(dt, 충족률) / SpinDish(dt) 를 직접 불러 속도를 잰다 ([UnityTest] 는 실제 Update 루프에서 전력망 충족률을 읽는 것을 본다).
    /// </summary>
    public class MachineMotionPlayTests
    {
        TestWorld world;

        // 아트 manifest 의 linear_actuators stroke_m (Lv1~5). EditMode ArtPrefabTests 가 manifest 와 같은지 본다.
        static readonly float[] Strokes = { 0.47f, 0.69f, 0.91f, 1.13f, 1.35f };

        [SetUp]
        public void SetUp() => world = TestWorld.Create();

        [TearDown]
        public void TearDown() => world?.Dispose();

        /// <summary>노드가 로컬 Z 축 둘레로 돈 부호 있는 각도 (도): 로컬 X 를 그 축 둘레로 잰다</summary>
        static float SignedSpin(Transform node, Vector3 xBefore, Vector3 axis)
        {
            return Vector3.SignedAngle(xBefore, node.TransformDirection(Vector3.right), axis);
        }

        [Test]
        public void TheDrillGearAndAuxDrills_SpinAroundTheirLocalZ_AtTheConfiguredSpeedTimesTheSatisfaction()
        {
            MotionConfig motion = world.Config.motion;
            var lines = new List<string>();
            for (int level = 1; level <= 5; level++)
            {
                var speeds = new List<string>();
                foreach (float satisfaction in new[] { 0f, 0.5f, 1f })
                {
                    Extractor extractor = GameSceneDecor.Spawn<Extractor>(world.Gm, world.Catalog.GetExtractorPrefab(level), TestWorld.Dir(10f + level * 20f, 10f));
                    var m = extractor.GetComponent<ExtractorMotion>();
                    Assert.IsNotNull(m, "추출기 Lv" + level + " 에 움직임 컴포넌트");
                    Vector3 axis = m.Drill.TransformDirection(Vector3.forward);
                    Assert.Greater(Vector3.Dot(axis, extractor.transform.up), 0.9999f, "드릴의 로컬 Z 는 위쪽 (회전축)");
                    Vector3 drillX = m.Drill.TransformDirection(Vector3.right), gearX = m.Gear.TransformDirection(Vector3.right);
                    Quaternion drill0 = m.Drill.rotation, gear0 = m.Gear.rotation;

                    const float dt = 0.1f;
                    m.Tick(dt, satisfaction);

                    float drill = Quaternion.Angle(drill0, m.Drill.rotation), gear = Quaternion.Angle(gear0, m.Gear.rotation);
                    Assert.AreEqual(motion.drillDegPerSecond * satisfaction * dt, drill, 0.01f, $"Lv{level} 충족률 {satisfaction}: 드릴 {dt}초 회전량");
                    Assert.AreEqual(motion.gearDegPerSecond * satisfaction * dt, gear, 0.01f, $"Lv{level} 충족률 {satisfaction}: 기어 회전량");
                    Assert.Greater(Vector3.Dot(m.Drill.TransformDirection(Vector3.forward), axis), 0.99999f, "회전축(로컬 Z)은 돌려도 그대로: 로컬 Z 둘레로만 돈다");
                    if (satisfaction > 0f)
                    {
                        Assert.Greater(SignedSpin(m.Drill, drillX, axis), 0f, "드릴은 + 방향");
                        Assert.Less(SignedSpin(m.Gear, gearX, axis), 0f, "기어는 반대 방향");
                    }
                    Assert.AreEqual(motion.drillDegPerSecond * satisfaction * dt, m.DrillAngle, 0.01f, "누적 각도 기록");

                    if (level == 5)
                    {
                        Assert.AreEqual(2, m.AuxDrills.Length, "Lv5 보조 드릴 둘");
                        foreach (Transform aux in m.AuxDrills)
                        {
                            Assert.Greater(Vector3.Dot(aux.TransformDirection(Vector3.forward), axis), 0.9999f, aux.name + ": 로컬 Z 는 위쪽");
                        }
                        Assert.AreEqual(-motion.auxDrillDegPerSecond * satisfaction * dt, m.AuxDrillAngle, 0.01f, "보조 드릴: 반대 방향 누적 각도");
                    }
                    else
                    {
                        Assert.AreEqual(0, m.AuxDrills.Length, "Lv5 가 아니면 보조 드릴이 없다");
                    }
                    speeds.Add($"{satisfaction * 100:F0}% 드릴 {drill / dt:F1}도/초");
                    Object.DestroyImmediate(extractor.gameObject);
                }
                lines.Add($"Lv{level} " + string.Join(" / ", speeds));
            }
            Metric.Log($"추출기 드릴 회전 속도 (설정 {motion.drillDegPerSecond}도/초 x 충족률, 기어 반대로 {motion.gearDegPerSecond}, Lv5 보조 드릴 반대로 {motion.auxDrillDegPerSecond}): " + string.Join(", ", lines));
        }

        [Test]
        public void ThePistonSliders_ReciprocateFromRetractedToExtended_AlongTheirLocalZ_ByTheManifestStroke_AndStopAtZeroSatisfaction()
        {
            var lines = new List<string>();
            for (int level = 1; level <= 5; level++)
            {
                Extractor extractor = GameSceneDecor.Spawn<Extractor>(world.Gm, world.Catalog.GetExtractorPrefab(level), TestWorld.Dir(10f + level * 20f, 10f));
                var m = extractor.GetComponent<ExtractorMotion>();
                Assert.AreEqual(level <= 3 ? 2 : 4, m.SliderCount, "Lv" + level + " 피스톤 수");
                Assert.AreEqual(Strokes[level - 1], m.StrokeMeters, 1e-4f, "Lv" + level + " 행정 = manifest stroke_m");

                var rest = new Vector3[m.SliderCount];
                for (int i = 0; i < m.SliderCount; i++) rest[i] = m.Sliders[i].localPosition;

                // 충족률 0: 멈춘다 (자세 그대로)
                m.Tick(1f, 0f);
                for (int i = 0; i < m.SliderCount; i++) Assert.AreEqual(rest[i], m.Sliders[i].localPosition, "충족률 0 에서는 피스톤이 서 있다");
                Assert.AreEqual(0f, m.PistonCycles);

                // 충족률 1 로 한 주기(2초)를 잘게 돌려 가며 행정 범위를 잰다
                float lo = float.MaxValue, hi = float.MinValue;
                for (int step = 0; step < 200; step++)
                {
                    m.Tick(0.01f, 1f);
                    float z = m.Sliders[0].localPosition.z - rest[0].z;
                    lo = Mathf.Min(lo, z);
                    hi = Mathf.Max(hi, z);
                    for (int i = 0; i < m.SliderCount; i++)
                    {
                        Vector3 delta = m.Sliders[i].localPosition - rest[i];
                        Assert.AreEqual(0f, delta.x, 1e-5f, "피스톤은 로컬 Z 로만 움직인다 (x)");
                        Assert.AreEqual(0f, delta.y, 1e-5f, "피스톤은 로컬 Z 로만 움직인다 (y)");
                        Assert.GreaterOrEqual(delta.z, -1e-4f, "접힌 상태보다 더 들어가지 않는다 (travel_min = 0)");
                        Assert.LessOrEqual(delta.z, Strokes[level - 1] + 1e-4f, "행정보다 더 나오지 않는다 (travel_max = stroke_m)");
                        if ((i & 1) == 1 && m.PistonCycles < 0.499f) Assert.AreEqual(0f, delta.z, 1e-4f, "홀수 번째 피스톤은 반 주기를 쉰 뒤 시작한다 (그때까지 접힌 상태)");
                    }
                }
                Assert.AreEqual(1f, m.PistonCycles, 1e-3f, "충족률 1 에서 2초 = 한 주기(0.5회/초)");
                Assert.AreEqual(Strokes[level - 1], hi - lo, 0.005f, "Lv" + level + " 왕복 거리 = 행정");
                Assert.AreEqual(0f, lo, 0.005f, "접힌 상태(manifest rest = retracted)가 가장 들어간 곳 = 0");
                Assert.AreEqual(Strokes[level - 1], hi, 0.005f, "펼침 = 행정 (travel_max = stroke_m)");

                Assert.AreEqual(0f, m.SliderOffset(0), 0.005f, "한 주기를 마치면 첫 피스톤은 접힌 상태로 돌아온다");

                // 홀수 번째 피스톤은 반 주기 늦다: 한 피스톤이 접혀 있을 때 다음 피스톤은 펼쳐져 있다 (두 거리의 합 = 행정)
                Assert.AreEqual(Strokes[level - 1], m.SliderOffset(0) + m.SliderOffset(1), 0.005f, "번갈아 오간다");
                m.Tick(0.5f, 1f);   // 1/4 주기 더
                Assert.AreEqual(Strokes[level - 1], m.SliderOffset(0) + m.SliderOffset(1), 0.005f, "번갈아 오간다 (1/4 주기 뒤)");

                // 충족률 비례: 같은 1초에 충족률 0.5 는 충족률 1 의 절반만 간다
                float before = m.PistonCycles;
                m.Tick(1f, 0.5f);
                float half = m.PistonCycles - before;
                before = m.PistonCycles;
                m.Tick(1f, 1f);
                float full = m.PistonCycles - before;
                Assert.AreEqual(full * 0.5f, half, 1e-4f, "충족률 50% 는 100% 의 절반 속도");
                lines.Add($"Lv{level} 행정 {hi - lo:F3}m (manifest {Strokes[level - 1]}), 피스톤 {m.SliderCount}개");
                Object.DestroyImmediate(extractor.gameObject);
            }
            Metric.Log("피스톤 슬라이더 왕복 (로컬 Z, 접힘 0 -> 펼침 행정 -> 접힘, 한 주기 2초 = 0.5회/초 x 충족률): " + string.Join(", ", lines));
        }

        [Test]
        public void TheRadarDish_SpinsSlowlyAroundItsLocalZ_ProportionalToThePowerEfficiency()
        {
            float speed = world.Config.motion.radarDishDegPerSecond;
            Assert.Less(speed, 30f, "천천히 돈다");
            var lines = new List<string>();

            // 전력 없음 (소비 10 / 생산 0): 효율 0 -> 멈춘다
            Radar radar = world.SpawnRadar(TestWorld.Dir(10f, 10f));
            Vector3 axis = radar.Dish.TransformDirection(Vector3.forward);
            Assert.Greater(Vector3.Dot(axis, radar.transform.up), 0.9999f, "접시의 로컬 Z 는 위쪽 (회전축)");
            Quaternion before = radar.Dish.rotation;
            radar.SpinDish(1f);
            Assert.AreEqual(0f, radar.DishSpeed);
            Assert.AreEqual(0f, Quaternion.Angle(before, radar.Dish.rotation), 1e-4f, "전력이 없으면 멈춘다");
            lines.Add("효율 0% 0도/초");

            world.Config.energy.outputByTier[0] = 10f; // 100% / 50% 회전속도 대조용 시험 공급량.
            // 추출기 1단 Lv.1(시험 생산 10) 과 같은 전력망: 레이더 하나 = 효율 100%
            Extractor extractor = world.SpawnExtractor(TestWorld.Dir(40f, 80f), 1, 1);
            world.Gm.Power.Connect(extractor, radar);
            Assert.AreEqual(1f, radar.Efficiency, 1e-5f);
            before = radar.Dish.rotation;
            radar.SpinDish(0.5f);
            Assert.AreEqual(speed * 0.5f, Quaternion.Angle(before, radar.Dish.rotation), 0.01f, "효율 100%: 설정 속도");
            Assert.Greater(Vector3.Dot(radar.Dish.TransformDirection(Vector3.forward), axis), 0.99999f, "로컬 Z 둘레로만 돈다");
            lines.Add($"효율 100% {radar.DishSpeed:F1}도/초");

            // 레이더를 하나 더 이으면 소비 20 / 생산 10 = 효율 50%
            Radar second = world.SpawnRadar(TestWorld.Dir(40f, 60f));
            world.Gm.Power.Connect(radar, second);
            Assert.AreEqual(0.5f, radar.Efficiency, 1e-5f);
            before = radar.Dish.rotation;
            radar.SpinDish(1f);
            Assert.AreEqual(speed * 0.5f, Quaternion.Angle(before, radar.Dish.rotation), 0.01f, "효율 50%: 설정 속도의 절반");
            lines.Add($"효율 50% {radar.DishSpeed:F1}도/초");
            Assert.AreEqual(speed * 0.5f + speed * 0.5f, radar.DishAngle, 0.02f, "누적 각도 기록 (0.5초 x 100% = 7.5도 + 1초 x 50% = 7.5도)");
            Metric.Log($"레이더 접시 회전 (설정 {speed}도/초 = {360f / speed:F0}초에 한 바퀴 x 전력 효율): " + string.Join(", ", lines));
        }

        [UnityTest]
        public IEnumerator InTheRealUpdateLoop_TheDrillAndTheDishFollowTheGridSatisfaction()
        {
            world.Config.energy.outputByTier[0] = 10f; // 실제 루프에서도 부분 충족률을 검증한다.
            // 추출기 1단 Lv.1(시험 생산 10) + 포탑(소비 12) = 충족률 10/12, 레이더(소비 10)를 더하면 10/22
            Extractor extractor = world.SpawnExtractor(TestWorld.Dir(10f, 10f), 1, 1);
            Turret turret = world.SpawnTurret(TestWorld.Dir(10f, 40f));
            Radar radar = world.SpawnRadar(TestWorld.Dir(10f, 70f));
            world.Gm.Power.Connect(extractor, turret);
            world.Gm.Power.Connect(turret, radar);
            var m = extractor.GetComponent<ExtractorMotion>();
            yield return null;
            float satisfaction = extractor.PowerSatisfaction;
            Assert.AreEqual(10f / 22f, satisfaction, 1e-4f, "충족률 10 / (12 + 10)");

            float drill0 = m.DrillAngle, dish0 = radar.DishAngle, t0 = Time.time;
            while (Time.time - t0 < 0.5f) yield return null;
            float elapsed = Time.time - t0;
            Assert.Greater(elapsed, 0.4f);
            float drill = m.DrillAngle - drill0, dish = radar.DishAngle - dish0;
            Assert.AreEqual(world.Config.motion.drillDegPerSecond * satisfaction * elapsed, drill, world.Config.motion.drillDegPerSecond * satisfaction * 0.08f, "실제 프레임 동안 드릴이 충족률만큼");
            Assert.AreEqual(world.Config.motion.radarDishDegPerSecond * radar.Efficiency * elapsed, dish, world.Config.motion.radarDishDegPerSecond * 0.08f, "실제 프레임 동안 레이더 접시가 효율만큼");
            Metric.Log($"실제 Update 루프 {elapsed:F2}초: 충족률 {satisfaction:F3} -> 드릴 {drill:F1}도 (기대 {world.Config.motion.drillDegPerSecond * satisfaction * elapsed:F1}), 레이더 접시 {dish:F2}도 (기대 {world.Config.motion.radarDishDegPerSecond * radar.Efficiency * elapsed:F2})");

            // 전력망이 끊겨 충족률 0 (생산자 없음)이 되면 멈춘다: 포탑 · 레이더만 남긴다
            extractor.Break();
            yield return null;
            float drillStop = m.DrillAngle, dishStop = radar.DishAngle;
            Assert.AreEqual(0f, radar.PowerSatisfaction, 1e-5f);
            yield return null;
            yield return null;
            Assert.AreEqual(dishStop, radar.DishAngle, 1e-4f, "충족률 0: 접시가 선다");
            Assert.AreEqual(drillStop, m.DrillAngle, 1e-4f);
        }
    }
}
