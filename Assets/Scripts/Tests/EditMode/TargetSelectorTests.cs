using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 공용 표적 선택기(TargetSelector, 2차 3단계) 순수 로직: 모드별 선택 / 사거리 / 동률 / 후보 없음 / IsTargetable / 남은 시간 식 / 표적 흔들림 / 표시 문자열.
    /// 장면: 행성 반지름 6000m 의 맨 위 지표가 y = 0 (행성 중심 (0,-6000,0)), 포탑 총구는 지표 위 2m.
    /// </summary>
    public class TargetSelectorTests
    {
        const double PlanetRadius = 6000.0;
        static readonly Vector3 PlanetCenter = new Vector3(0f, -6000f, 0f);
        static readonly Vector3 Muzzle = new Vector3(0f, 2f, 0f);
        const float Range = 60f;

        /// <summary>운석 대역: 위치, 시각 반지름, 낙하 속도로 지표에 닿기까지의 시간을 TargetSelector 식으로 계산한다. SecondsOverride 로 시간을 직접 줄 수도 있다(정확한 동률용).</summary>
        sealed class SimMeteor : ITargetCandidate
        {
            public string Name;
            public Vector3 Position;
            public float Radius;
            public float Speed;
            public bool Targetable = true;
            public float? SecondsOverride;

            public bool IsTargetable => Targetable;
            public Vector3 TargetPosition => Position;

            public float SecondsToImpact => SecondsOverride ?? TargetSelector.SecondsToImpact((Position - PlanetCenter).magnitude, PlanetRadius, Radius, Speed);

            public double MuzzleDistance => (Position - Muzzle).magnitude;

            public override string ToString() => Name;
        }

        /// <summary>대형(반지름 5m, 20m/s) / 소형(1.2m, 45m/s): GameConfig 기본 운석 값</summary>
        static SimMeteor Large(string name, Vector3 position) => new SimMeteor { Name = name, Position = position, Radius = 5f, Speed = 20f };
        static SimMeteor Small(string name, Vector3 position) => new SimMeteor { Name = name, Position = position, Radius = 1.2f, Speed = 45f };

        static SimMeteor Pick(IReadOnlyList<SimMeteor> list, TurretTargetMode mode, float range = Range) => TargetSelector.Select(list, Muzzle, range, mode);

        // ── 두 모드가 서로 다른 운석을 고른다 ──────────────────────

        [Test]
        public void TheModes_PickDifferentMeteors_WhenTheNearOneIsSlowAndHighAndTheFarOneIsFastAndLow()
        {
            SimMeteor slowHigh = Large("가까움-느림-높음", new Vector3(0f, 32f, 0f));   // 총구에서 30m, 고도 32m, 20m/s
            SimMeteor fastLow = Small("멀음-빠름-낮음", new Vector3(40f, 10f, 0f));      // 총구에서 약 40.8m, 고도 10m, 45m/s
            var list = new List<SimMeteor> { slowHigh, fastLow };

            double expectedSlow = (Math.Sqrt(0.0 + 6032.0 * 6032.0) - (PlanetRadius + 5.0)) / 20.0;
            double expectedFast = (Math.Sqrt(40.0 * 40.0 + 6010.0 * 6010.0) - (PlanetRadius + 1.2)) / 45.0;
            Assert.That(slowHigh.SecondsToImpact, Is.EqualTo(expectedSlow).Within(1e-4), "느린 운석의 남은 시간 (식으로 직접 계산)");
            Assert.That(fastLow.SecondsToImpact, Is.EqualTo(expectedFast).Within(1e-4), "빠른 운석의 남은 시간 (식으로 직접 계산)");
            Assert.Less(slowHigh.MuzzleDistance, fastLow.MuzzleDistance, "구성: 느린 운석이 총구에 더 가깝다");
            Assert.Greater(slowHigh.SecondsToImpact, fastLow.SecondsToImpact, "구성: 빠르고 낮은 운석이 더 먼저 닿는다");

            SimMeteor nearest = Pick(list, TurretTargetMode.Nearest);
            SimMeteor earliest = Pick(list, TurretTargetMode.EarliestImpact);
            Assert.AreSame(slowHigh, nearest, "가장 가까운 운석 = 가깝고 느린 것");
            Assert.AreSame(fastLow, earliest, "가장 먼저 지표에 닿을 운석 = 멀고 빠른 것");
            Assert.AreSame(fastLow, Pick(list, TurretTargetMode.EnemyFirst), "기존 운석 전용 순수 API도 적이 없으면 운석 ETA로 폴백한다");

            // 목록 순서와 무관하다
            list.Reverse();
            Assert.AreSame(slowHigh, Pick(list, TurretTargetMode.Nearest));
            Assert.AreSame(fastLow, Pick(list, TurretTargetMode.EarliestImpact));

            Metric.Log($"표적 선택기: 운석 둘 - '{slowHigh.Name}' 총구까지 {slowHigh.MuzzleDistance:F4}m, 지표까지 {slowHigh.SecondsToImpact:F4}초 / '{fastLow.Name}' 총구까지 {fastLow.MuzzleDistance:F4}m, 지표까지 {fastLow.SecondsToImpact:F4}초 -> Nearest 선택 '{nearest.Name}', EarliestImpact 선택 '{earliest.Name}' (목록 순서를 뒤집어도 같음)");
        }

        // ── 사거리 ─────────────────────────────────────────────

        [Test]
        public void Range_ExcludesMeteorsOutsideInBothModes_IncludingTheBoundary()
        {
            // 사거리 밖에 있는 운석이 가장 급하다(고도 3m, 곧 닿는다). 사거리 안의 다른 운석이 있으면 그쪽이 선택돼야 한다.
            SimMeteor outsideUrgent = Small("사거리 밖-급함", new Vector3(70f, 3f, 0f));
            SimMeteor inside = Large("사거리 안", new Vector3(0f, 40f, 0f));
            var list = new List<SimMeteor> { outsideUrgent, inside };
            Assert.Greater(outsideUrgent.MuzzleDistance, Range);
            Assert.Less(outsideUrgent.SecondsToImpact, inside.SecondsToImpact, "구성: 사거리 밖 운석이 더 먼저 닿는다");
            Assert.AreSame(inside, Pick(list, TurretTargetMode.Nearest));
            Assert.AreSame(inside, Pick(list, TurretTargetMode.EarliestImpact));

            // 경계: 직선거리 <= 사거리. 정확히 사거리인 운석은 포함, 0.01m 더 멀면 제외
            SimMeteor onBoundary = Small("정확히 사거리", new Vector3(Range, Muzzle.y, 0f));
            SimMeteor justOutside = Small("사거리 + 0.01m", new Vector3(Range + 0.01f, Muzzle.y, 0f));
            Assert.AreEqual(Range, (float)onBoundary.MuzzleDistance, 1e-4f);
            foreach (TurretTargetMode mode in new[] { TurretTargetMode.Nearest, TurretTargetMode.EarliestImpact })
            {
                Assert.AreSame(onBoundary, Pick(new List<SimMeteor> { onBoundary }, mode), mode + ": 정확히 사거리 = 포함");
                Assert.IsNull(Pick(new List<SimMeteor> { justOutside }, mode), mode + ": 사거리 + 0.01m = 제외");
                Assert.IsNull(Pick(new List<SimMeteor> { outsideUrgent }, mode), mode + ": 사거리 밖뿐이면 표적 없음");
            }
            Metric.Log($"표적 선택기 사거리 {Range}m: 사거리 밖 급한 운석({outsideUrgent.MuzzleDistance:F4}m, {outsideUrgent.SecondsToImpact:F4}초)은 두 모드 모두 제외 -> 사거리 안 운석({inside.MuzzleDistance:F4}m, {inside.SecondsToImpact:F4}초) 선택, 경계 {onBoundary.MuzzleDistance:F4}m 포함 / {justOutside.MuzzleDistance:F4}m 제외");
        }

        // ── 후보 없음 / IsTargetable ───────────────────────────

        [Test]
        public void NoCandidates_ReturnsNull_ForNullEmptyAndAllUntargetable()
        {
            foreach (TurretTargetMode mode in new[] { TurretTargetMode.Nearest, TurretTargetMode.EarliestImpact })
            {
                Assert.IsNull(TargetSelector.Select<SimMeteor>(null, Muzzle, Range, mode), mode + ": 목록 null");
                Assert.IsNull(Pick(new List<SimMeteor>(), mode), mode + ": 빈 목록");

                SimMeteor a = Small("a", new Vector3(10f, 5f, 0f));
                SimMeteor b = Large("b", new Vector3(-10f, 20f, 0f));
                a.Targetable = false;
                b.Targetable = false;
                Assert.IsNull(Pick(new List<SimMeteor> { a, b }, mode), mode + ": 전부 표적이 될 수 없음");
                Assert.IsNull(Pick(new List<SimMeteor> { null, null }, mode), mode + ": null 항목만");
            }
            Metric.Log("표적 선택기 후보 없음: 목록 null / 빈 목록 / 전부 IsTargetable=false / null 항목만 -> 두 모드 모두 null");
        }

        [Test]
        public void IsTargetableFalse_IsExcluded_EvenWhenItWouldBeTheBestInBothModes()
        {
            // untargetable 이 가장 가깝고 가장 먼저 닿는다. 그래도 제외되고 다음 후보가 선택돼야 한다.
            SimMeteor hidden = Small("표적 불가", new Vector3(3f, 5f, 0f));
            SimMeteor other = Large("표적 가능", new Vector3(20f, 30f, 0f));
            hidden.Targetable = false;
            var list = new List<SimMeteor> { hidden, other };
            Assert.Less(hidden.MuzzleDistance, other.MuzzleDistance);
            Assert.Less(hidden.SecondsToImpact, other.SecondsToImpact);

            Assert.AreSame(other, Pick(list, TurretTargetMode.Nearest));
            Assert.AreSame(other, Pick(list, TurretTargetMode.EarliestImpact));

            hidden.Targetable = true; // 조건이 바뀌면 바로 반영된다 (선택기는 상태가 없다)
            Assert.AreSame(hidden, Pick(list, TurretTargetMode.Nearest));
            Assert.AreSame(hidden, Pick(list, TurretTargetMode.EarliestImpact));
            Metric.Log($"표적 선택기 IsTargetable: 가장 가깝고({hidden.MuzzleDistance:F4}m) 가장 급한({hidden.SecondsToImpact:F4}초) 운석이 IsTargetable=false 면 두 모드 모두 제외 -> 다음 후보({other.MuzzleDistance:F4}m, {other.SecondsToImpact:F4}초) 선택, true 로 되돌리면 다시 선택");
        }

        // ── 동률 ───────────────────────────────────────────────

        [Test]
        public void Ties_AreBrokenByDistanceToTheMuzzle_ThenByListOrder()
        {
            // Nearest: 총구에서 거리가 정확히 같은 둘 (좌우 대칭) -> 목록 앞쪽
            SimMeteor left = Small("왼쪽", new Vector3(-30f, 2f, 0f));
            SimMeteor right = Small("오른쪽", new Vector3(30f, 2f, 0f));
            Assert.AreEqual(left.MuzzleDistance, right.MuzzleDistance, "구성: 총구에서 거리가 같다");
            Assert.AreSame(left, Pick(new List<SimMeteor> { left, right }, TurretTargetMode.Nearest), "Nearest 동률: 목록 앞쪽");
            Assert.AreSame(right, Pick(new List<SimMeteor> { right, left }, TurretTargetMode.Nearest), "Nearest 동률: 순서를 바꾸면 앞쪽도 바뀐다");

            // EarliestImpact: 남은 시간이 정확히 같고 총구 거리가 다르다 -> 더 가까운 쪽 (목록 순서 무관)
            SimMeteor far = Small("먼 쪽", new Vector3(50f, 10f, 0f)) ;
            SimMeteor near = Small("가까운 쪽", new Vector3(20f, 10f, 0f));
            far.SecondsOverride = 2.5f;
            near.SecondsOverride = 2.5f;
            Assert.Greater(far.MuzzleDistance, near.MuzzleDistance);
            Assert.AreSame(near, Pick(new List<SimMeteor> { far, near }, TurretTargetMode.EarliestImpact), "시간 동률: 총구에서 더 가까운 쪽");
            Assert.AreSame(near, Pick(new List<SimMeteor> { near, far }, TurretTargetMode.EarliestImpact), "시간 동률: 목록 순서와 무관");

            // EarliestImpact: 시간도 총구 거리도 같다 -> 목록 앞쪽
            SimMeteor twinA = Small("쌍둥이 A", new Vector3(-25f, 10f, 0f)) ;
            SimMeteor twinB = Small("쌍둥이 B", new Vector3(25f, 10f, 0f));
            twinA.SecondsOverride = 1f;
            twinB.SecondsOverride = 1f;
            Assert.AreEqual(twinA.MuzzleDistance, twinB.MuzzleDistance);
            Assert.AreSame(twinA, Pick(new List<SimMeteor> { twinA, twinB }, TurretTargetMode.EarliestImpact), "시간·거리 모두 동률: 목록 앞쪽");
            Assert.AreSame(twinB, Pick(new List<SimMeteor> { twinB, twinA }, TurretTargetMode.EarliestImpact), "시간·거리 모두 동률: 순서를 바꾸면 앞쪽도 바뀐다");

            // 떠 있는 운석(낙하 속도 0)끼리의 시간은 모두 +무한대 = 동률 -> 총구에서 더 가까운 쪽
            SimMeteor hoverFar = Large("떠 있음-먼 쪽", new Vector3(45f, 10f, 0f));
            SimMeteor hoverNear = Large("떠 있음-가까운 쪽", new Vector3(15f, 10f, 0f));
            hoverFar.Speed = 0f;
            hoverNear.Speed = 0f;
            Assert.IsTrue(float.IsPositiveInfinity(hoverFar.SecondsToImpact) && float.IsPositiveInfinity(hoverNear.SecondsToImpact));
            Assert.AreSame(hoverNear, Pick(new List<SimMeteor> { hoverFar, hoverNear }, TurretTargetMode.EarliestImpact), "+무한대끼리: 총구에서 더 가까운 쪽");

            // 닿는 운석이 떠 있는 운석보다 먼저다 (+무한대는 가장 나중)
            SimMeteor falling = Small("떨어지는 운석", new Vector3(55f, 20f, 0f));
            Assert.AreSame(falling, Pick(new List<SimMeteor> { hoverNear, falling }, TurretTargetMode.EarliestImpact), "유한한 시간 < +무한대");

            Metric.Log($"표적 선택기 동률: Nearest 총구 거리 {left.MuzzleDistance:F4}m 둘 -> 목록 앞쪽('{left.Name}'), 순서를 바꾸면 '{right.Name}' / EarliestImpact 시간 {near.SecondsOverride:F1}초 동률 -> 총구에서 더 가까운 쪽({near.MuzzleDistance:F4}m vs {far.MuzzleDistance:F4}m), 시간·거리 모두 동률 -> 목록 앞쪽 / 낙하 속도 0(+무한대)끼리 -> 총구에서 더 가까운 쪽({hoverNear.MuzzleDistance:F4}m vs {hoverFar.MuzzleDistance:F4}m), 유한한 시간 {falling.SecondsToImpact:F4}초가 +무한대보다 먼저");
        }

        // ── 남은 시간 식 ───────────────────────────────────────

        [Test]
        public void SecondsToImpact_IsTheContactFormulaOfMeteorAdvance()
        {
            // (중심까지 거리 - (행성 반지름 + 운석 반지름)) / 낙하 속도
            Assert.That(TargetSelector.SecondsToImpact(6100.0, 6000.0, 5.0, 20.0), Is.EqualTo(4.75f).Within(1e-6f));
            Assert.That(TargetSelector.SecondsToImpact(14000.0, 6000.0, 1.2, 45.0), Is.EqualTo((14000.0 - 6001.2) / 45.0).Within(1e-3));
            // 막 닿았거나 이미 파고들었다 -> 0 (음수가 되지 않는다)
            Assert.AreEqual(0f, TargetSelector.SecondsToImpact(6005.0, 6000.0, 5.0, 20.0), "접촉 거리 = 0초");
            Assert.AreEqual(0f, TargetSelector.SecondsToImpact(6000.0, 6000.0, 5.0, 20.0), "파고든 운석 = 0초");
            // 떠 있는 운석(낙하 속도 0 이하): 아직 닿지 않았으면 +무한대, 이미 닿았으면 0
            Assert.IsTrue(float.IsPositiveInfinity(TargetSelector.SecondsToImpact(6100.0, 6000.0, 5.0, 0.0)));
            Assert.IsTrue(float.IsPositiveInfinity(TargetSelector.SecondsToImpact(6100.0, 6000.0, 5.0, -3.0)));
            Assert.AreEqual(0f, TargetSelector.SecondsToImpact(6005.0, 6000.0, 5.0, 0.0));
            // 더 높거나 더 느릴수록 늦다 (단조)
            float low = TargetSelector.SecondsToImpact(6050.0, 6000.0, 1.2, 45.0);
            float high = TargetSelector.SecondsToImpact(6080.0, 6000.0, 1.2, 45.0);
            float slow = TargetSelector.SecondsToImpact(6050.0, 6000.0, 1.2, 20.0);
            Assert.Less(low, high);
            Assert.Less(low, slow);
            Metric.Log($"SecondsToImpact 식: 중심까지 6100m / 반지름 6000+5m / 20m/s -> {TargetSelector.SecondsToImpact(6100.0, 6000.0, 5.0, 20.0):F4}초 (기대 4.7500), 접촉 거리 -> {TargetSelector.SecondsToImpact(6005.0, 6000.0, 5.0, 20.0):F4}초, 파고듦 -> {TargetSelector.SecondsToImpact(6000.0, 6000.0, 5.0, 20.0):F4}초, 낙하 속도 0 -> {TargetSelector.SecondsToImpact(6100.0, 6000.0, 5.0, 0.0)}");
        }

        // ── 표적 흔들림 ────────────────────────────────────────

        /// <summary>
        /// 총구 (0,0,0). A(소형 45m/s)는 (0, 60, 0)에서, B(대형 20m/s)는 (10, 40, 0)에서 곧게 떨어진다. 선택기를 매 틱 다시 부르며 표적이 바뀐 횟수를 센다(A 가 닿기 전까지).
        /// Nearest 는 A 가 B 보다 가까워지는 순간 딱 한 번 B -> A 로 바뀌어야 하고 (총구 거리 y_A = sqrt(100 + y_B²) 의 해),
        /// EarliestImpact 는 두 운석이 같은 속도로 시간이 줄어(차이가 일정) 순서가 바뀌지 않으므로 한 번도 안 바뀐다.
        /// </summary>
        [TestCase(1f / 60f)]
        [TestCase(1f / 600f)]
        public void TheTarget_DoesNotJitter_WhileTwoMeteorsFall(float dt)
        {
            Vector3 origin = Vector3.zero;
            double a = 3800.0 * 3800.0 - 4.0 * 1625.0 * 1900.0;
            double crossing = (3800.0 - Math.Sqrt(a)) / (2.0 * 1625.0); // 1625t² - 3800t + 1900 = 0 의 작은 해: (60-45t)² = 100 + (40-20t)²

            var nearestSequence = new StringBuilder();
            int nearestSwitches = Simulate(TurretTargetMode.Nearest, dt, origin, out double nearestSwitchTime, nearestSequence);
            var earliestSequence = new StringBuilder();
            int earliestSwitches = Simulate(TurretTargetMode.EarliestImpact, dt, origin, out double earliestSwitchTime, earliestSequence);

            Assert.AreEqual(1, nearestSwitches, "Nearest: 교차 순간 한 번만 바뀐다 (" + nearestSequence + ")");
            Assert.That(nearestSwitchTime, Is.EqualTo(crossing).Within(dt + 1e-6), "Nearest: 바뀐 시각 = 두 거리가 같아지는 시각");
            Assert.AreEqual(0, earliestSwitches, "EarliestImpact: 한 번도 안 바뀐다 (" + earliestSequence + ")");
            Metric.Log($"표적 흔들림(dt {dt:F5}초): 두 운석이 떨어지는 동안 Nearest 표적 전환 {nearestSwitches}회 (시각 {nearestSwitchTime:F4}초, 두 거리가 같아지는 해석해 {crossing:F4}초, 순서 {nearestSequence}), EarliestImpact 표적 전환 {earliestSwitches}회 (순서 {earliestSequence})");
        }

        static int Simulate(TurretTargetMode mode, float dt, Vector3 origin, out double switchTime, StringBuilder sequence)
        {
            SimMeteor a = Small("A", new Vector3(0f, 60f, 0f));
            SimMeteor b = Large("B", new Vector3(10f, 40f, 0f));
            var list = new List<SimMeteor> { a, b };
            SimMeteor last = null;
            int switches = 0;
            switchTime = -1.0;
            double t = 0.0;
            for (int step = 0; step < 100000 && a.SecondsToImpact > 0f; step++)
            {
                SimMeteor pick = TargetSelector.Select(list, origin, 80f, mode);
                Assert.IsNotNull(pick);
                if (pick != last)
                {
                    if (last != null)
                    {
                        switches++;
                        if (switchTime < 0.0) switchTime = t;
                    }
                    sequence.Append(pick.Name);
                    last = pick;
                }
                a.Position.y -= a.Speed * dt;
                b.Position.y -= b.Speed * dt;
                t += dt;
            }
            return switches;
        }

        // ── 표시 문자열 / 순환 ─────────────────────────────────

        [Test]
        public void ModeTexts_AndTheCycle_AreFixed()
        {
            Assert.AreEqual("가장 가까운 것", TargetSelector.Label(TurretTargetMode.Nearest));
            Assert.AreEqual("운석 우선", TargetSelector.Label(TurretTargetMode.EarliestImpact));
            Assert.AreEqual("적 우선", TargetSelector.Label(TurretTargetMode.EnemyFirst));

            Assert.AreEqual("조준 기준  가장 가까운 것  [T]", HudView.TurretTargetModeText(TurretTargetMode.Nearest));
            Assert.AreEqual("조준 기준  운석 우선  [T]", HudView.TurretTargetModeText(TurretTargetMode.EarliestImpact));
            Assert.AreEqual("조준 기준  적 우선  [T]", HudView.TurretTargetModeText(TurretTargetMode.EnemyFirst));

            Assert.AreEqual("포탑 조준 기준: 가장 가까운 것", PlayerInteractor.TargetModeToast(TurretTargetMode.Nearest));
            Assert.AreEqual("포탑 조준 기준: 운석 우선", PlayerInteractor.TargetModeToast(TurretTargetMode.EarliestImpact));
            Assert.AreEqual("포탑 조준 기준: 적 우선", PlayerInteractor.TargetModeToast(TurretTargetMode.EnemyFirst));

            Assert.AreEqual(TurretTargetMode.EnemyFirst, TargetSelector.Next(TurretTargetMode.Nearest));
            Assert.AreEqual(TurretTargetMode.EarliestImpact, TargetSelector.Next(TurretTargetMode.EnemyFirst));
            Assert.AreEqual(TurretTargetMode.Nearest, TargetSelector.Next(TurretTargetMode.EarliestImpact));
            Assert.AreEqual(TurretTargetMode.Nearest, TargetSelector.Next(TargetSelector.Next(TargetSelector.Next(TurretTargetMode.Nearest))), "세 번 누르면 제자리");

            Metric.Log($"조준 기준 표시: 패널 '{HudView.TurretTargetModeText(TurretTargetMode.Nearest)}' / '{HudView.TurretTargetModeText(TurretTargetMode.EarliestImpact)}', 알림 '{PlayerInteractor.TargetModeToast(TurretTargetMode.Nearest)}' / '{PlayerInteractor.TargetModeToast(TurretTargetMode.EarliestImpact)}', 순환 Nearest -> {TargetSelector.Next(TurretTargetMode.Nearest)} -> {TargetSelector.Next(TargetSelector.Next(TurretTargetMode.Nearest))}");
        }
    }
}
