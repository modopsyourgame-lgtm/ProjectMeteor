using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>낙하 허용 구역의 상태: 중심(최초 스폰 지점, 행성 로컬)과 반경(게임 진행 시간)</summary>
    public class DropZoneStatePlayTests
    {
        TestWorld world;

        [TearDown]
        public void TearDown() => world?.Dispose();

        [Test]
        public void ZoneCenter_IsTheFirstSpawnPoint_StoredAsAPlanetLocalDirection_AndRidesTheRotation()
        {
            world = TestWorld.Create(withPlayer: true);
            GameManager gm = world.Gm;
            Planet planet = world.Planet;
            DropZone zone = gm.DropZone;
            Assert.IsNotNull(gm.Player, "GameManager 가 플레이어를 스폰해야 한다");
            Assert.IsTrue(zone.HasCenter, "플레이어 스폰이 구역 중심을 정한다");

            Vector3 PlayerLocalDirection() => Quaternion.Inverse(planet.transform.rotation) * (gm.Player.transform.position - planet.Center).normalized;
            Vector3 PlayerWorldDirection() => (gm.Player.transform.position - planet.Center).normalized;

            double spawnArc = DropZoneMath.AngleRad(zone.CenterLocal, PlayerLocalDirection()) * planet.Radius;
            Assert.Less(spawnArc, 0.01, "구역 중심 = 플레이어가 처음 선 곳");
            Assert.IsTrue(zone.Contains(PlayerLocalDirection(), 0), "시작 구역(300m) 안에 플레이어가 있다");
            Assert.AreEqual(1f, zone.CenterLocal.magnitude, 1e-5f);

            Vector3 centerLocal = zone.CenterLocal;
            Vector3 worldBefore = zone.CenterWorldDirection;
            planet.Rotate(137f);   // 플레이어는 행성과 함께 돈다 (Moved)
            Assert.AreEqual(centerLocal, zone.CenterLocal, "행성 로컬 방향은 자전해도 그대로");
            double turned = DropZoneMath.AngleRad(worldBefore, zone.CenterWorldDirection) * Mathf.Rad2Deg;
            Assert.Greater(turned, 10.0, "월드 방향은 행성과 함께 돌았다");
            double followArc = DropZoneMath.AngleRad(zone.CenterWorldDirection, PlayerWorldDirection()) * planet.Radius;
            Assert.Less(followArc, 0.05, "자전한 뒤에도 구역 중심은 플레이어가 서 있던 지표 점이다");
            Assert.IsTrue(zone.Contains(PlayerLocalDirection(), 0));

            // 플레이어가 멀리 가도 중심은 '최초 스폰 지점'에 남는다
            gm.Player.PlaceOnSurface(TestWorld.Dir(100f, -20f));
            Assert.AreEqual(centerLocal, zone.CenterLocal, "중심은 처음 한 번만 정해진다");
            Assert.IsFalse(zone.Contains(PlayerLocalDirection(), 0), "멀리 간 플레이어는 시작 구역 밖");
            Metric.Log($"낙하 구역 중심: 플레이어 최초 스폰 방향(행성 로컬) ({centerLocal.x:F4}, {centerLocal.y:F4}, {centerLocal.z:F4}), 스폰 지점과의 호 길이 {spawnArc:F6}m, 자전 137° 뒤 월드 방향이 {turned:F2}° 돌았고 플레이어와의 호 길이 {followArc:F6}m, 로컬 방향 변화 0");
        }

        [Test]
        public void WithoutAPlayer_TheCenterDefaultsToThePlanetLocalUp()
        {
            world = TestWorld.Create();
            DropZone zone = world.Gm.DropZone;
            Assert.IsFalse(zone.HasCenter);
            Assert.AreEqual(Vector3.up, zone.CenterLocal, "플레이어가 없으면 행성 로컬 위쪽");
            world.Planet.Rotate(90f);
            Assert.AreEqual(Vector3.up, zone.CenterLocal);

            zone.SetCenterLocal(new Vector3(0f, 0f, 5f));
            Assert.IsTrue(zone.HasCenter);
            Assert.AreEqual(Vector3.forward, zone.CenterLocal, "정규화해서 저장");
            zone.SetCenterLocal(Vector3.zero);
            Assert.AreEqual(Vector3.up, zone.CenterLocal, "영벡터는 기본값으로");
        }

        [Test]
        public void ZoneRadius_FollowsThePlayTime_WithTheValuesStoredInTheAsset()
        {
            world = TestWorld.Create();
            GameManager gm = world.Gm;
            DropZone zone = gm.DropZone;
            DropZoneConfig cfg = world.Config.dropZone;
            Assert.AreEqual(300f, cfg.startRadius, "에셋의 시작 반경");
            Assert.AreEqual(5400f, cfg.maxReachSeconds, "에셋의 최대 도달 시간(90분)");
            Assert.AreEqual(2f, cfg.exponent);

            double max = Math.PI * world.Planet.Radius;
            Assert.AreEqual((float)max, zone.MaxRadius, 0.001f, "최대 반경 = π x 행성 반지름");
            string line = "";
            foreach (int minute in new[] { 0, 30, 60, 90, 120 })
            {
                gm.SetPlayTime(minute * 60.0);
                double expected = cfg.startRadius + (max - cfg.startRadius) * Math.Pow(Math.Min(1.0, minute * 60.0 / cfg.maxReachSeconds), cfg.exponent);
                Assert.AreEqual(expected, zone.Radius, 0.01, minute + "분");
                Assert.AreEqual(zone.Radius, zone.RadiusAt(minute * 60.0), 0f);
                line += $" {minute}분 {zone.Radius:F4}m /";
            }
            gm.SetPlayTime(0);
            Assert.AreEqual(300f, zone.Radius, 1e-4f);
            Metric.Log($"구역 반경(에셋 값, 행성 반지름 {world.Planet.Radius}m):{line.TrimEnd('/')} 최대 반경 {zone.MaxRadius:F4}m");
        }

        [Test]
        public void PlayTime_AdvancesOnlyWhilePlaying_AndCanBeSetByTests()
        {
            world = TestWorld.Create();
            GameManager gm = world.Gm;
            Assert.AreEqual(0.0, gm.PlayTime);
            gm.AdvancePlayTime(10f);
            gm.AdvancePlayTime(0.5f);
            gm.AdvancePlayTime(-3f);
            gm.AdvancePlayTime(0f);
            Assert.AreEqual(10.5, gm.PlayTime, 1e-9, "음수/0 은 무시");

            gm.SetPlayTime(1800.0);
            Assert.AreEqual(1800.0, gm.PlayTime);
            gm.SetPlayTime(-5.0);
            Assert.AreEqual(0.0, gm.PlayTime, "음수는 0 으로");

            gm.SetPlayTime(1800.0);
            world.Planet.SetLife(0f);   // 게임오버
            Assert.AreEqual(GameState.GameOver, gm.State);
            gm.AdvancePlayTime(100f);
            Assert.AreEqual(1800.0, gm.PlayTime, "게임오버 뒤에는 흐르지 않는다");
        }

        [UnityTest]
        public IEnumerator PlayTime_FollowsTheFrameTime_ThenFreezesAtGameOver()
        {
            world = TestWorld.Create();
            GameManager gm = world.Gm;
            yield return null;

            double start = gm.PlayTime;
            double summed = 0.0;
            for (int i = 0; i < 12; i++)
            {
                yield return null;
                summed += Time.deltaTime;   // 코루틴은 그 프레임의 Update 뒤에 재개된다
            }
            Assert.Greater(summed, 0.0, "프레임이 실제로 흘렀다");
            Assert.AreEqual(summed, gm.PlayTime - start, 1e-6, "Update 가 Time.deltaTime 만큼 올린다");

            world.Planet.SetLife(0f);
            double frozen = gm.PlayTime;
            for (int i = 0; i < 5; i++) yield return null;
            Assert.AreEqual(frozen, gm.PlayTime, "게임오버 뒤에는 프레임이 흘러도 멈춘다");
            Metric.Log($"게임 진행 시간: 12프레임 Time.deltaTime 합 {summed:F6}초 동안 {frozen - start:F6}초 증가, 게임오버 뒤 5프레임 증가 {gm.PlayTime - frozen:F6}초");
        }
    }

    /// <summary>웨이브가 만드는 운석의 목표 충돌 지점이 낙하 허용 구역 안인가 (시간대별 1000개) / 운석대 원뿔 / 구역 전체 사용</summary>
    public class DropZoneGenerationPlayTests
    {
        TestWorld world;

        [TearDown]
        public void TearDown() => world?.Dispose();

        const int Waves = 40;
        const int PerWave = 25;   // 40 x 25 = 1000개

        /// <summary>시간대별 결과: 웨이브를 정상 경로(StartWave)로 40번 돌려 운석 1000개의 충돌 목표를 모은다.</summary>
        sealed class Result
        {
            public int Total;
            public double Radius, HalfAngle;
            public double MaxArc, MaxRecoveredArc, MaxPredictionDifference, MaxBeltAngleDeg, MeanAttempts;
            public int Outside, OutsideRecovered, BeltCentersOutside, Clamped;
            public double SumU;
            public int FirstQuarter;
            public double MaxAltitudeError;
        }

        Result Generate(int minutes, Action<GameConfig> extraTweak = null)
        {
            world = TestWorld.Create(c =>
            {
                DropZoneTestUtil.ManyMeteors(c);
                extraTweak?.Invoke(c);
            });
            GameManager gm = world.Gm;
            Planet planet = world.Planet;
            WaveManager waves = gm.Waves;
            DropZone zone = gm.DropZone;

            Vector3 center = DropZoneTestUtil.ZoneCenterFor(planet, minutes / 30);
            zone.SetCenterLocal(center);
            gm.SetPlayTime(minutes * 60.0);
            planet.Rotate(37.5f);   // 자전 각도가 0 이 아닌 채로 시작

            double seconds = gm.PlayTime;
            var r = new Result { Radius = zone.RadiusAt(seconds), HalfAngle = zone.HalfAngleRadAt(seconds) };
            double planetRadius = planet.Radius;

            for (int w = 0; w < Waves; w++)
            {
                waves.StartWave();
                if (!DropZoneMath.Contains(center, r.HalfAngle, waves.BeltCenter)) r.BeltCentersOutside++;
                Assert.AreEqual(PerWave, Meteor.Active.Count, "웨이브 " + (w + 1));
                foreach (Meteor m in Meteor.Active.ToArray())
                {
                    Assert.IsTrue(m.HasPredictedImpact);
                    Vector3 target = m.PredictedImpactLocal;
                    double angle = DropZoneMath.AngleRad(center, target);
                    double arc = angle * planetRadius;
                    r.MaxArc = Math.Max(r.MaxArc, arc);
                    if (!DropZoneMath.Contains(center, r.HalfAngle, target)) r.Outside++;
                    double u = (1.0 - Math.Cos(angle)) / (1.0 - Math.Cos(r.HalfAngle));
                    r.SumU += u;
                    if (u < 0.25) r.FirstQuarter++;

                    // 생성 위치에서만 역산한 충돌 지점 (독립 계산)
                    Vector3 recovered = DropZoneTestUtil.LocalImpactFromSpawn(planet, m);
                    double recoveredArc = DropZoneMath.AngleRad(center, recovered) * planetRadius;
                    r.MaxRecoveredArc = Math.Max(r.MaxRecoveredArc, recoveredArc);
                    if (recoveredArc > r.Radius + 0.01) r.OutsideRecovered++;
                    r.MaxPredictionDifference = Math.Max(r.MaxPredictionDifference, DropZoneMath.AngleRad(target, recovered) * planetRadius);

                    r.MaxBeltAngleDeg = Math.Max(r.MaxBeltAngleDeg, DropZoneMath.AngleRad(waves.BeltCenter, target) * 180.0 / Math.PI);
                    double altitude = (m.transform.position - planet.Center).magnitude - planet.Radius;
                    r.MaxAltitudeError = Math.Max(r.MaxAltitudeError, Math.Abs(altitude - world.Config.wave.spawnAltitude));
                    r.Total++;
                    Object.DestroyImmediate(m.gameObject);
                }
            }
            r.Clamped = zone.TargetsClamped;
            r.MeanAttempts = zone.TargetAttempts / (double)Math.Max(1, zone.TargetsSampled);
            Assert.AreEqual(Waves * PerWave, zone.TargetsSampled);
            return r;
        }

        [TestCase(0, 0.98)]
        [TestCase(30, 0.98)]
        [TestCase(60, 0.98)]
        [TestCase(90, 0.75)]
        public void ThousandMeteors_EveryTargetIsInsideTheZone_AndTheWholeZoneIsUsed(int minutes, double minRatio)
        {
            Result r = Generate(minutes);
            float beltHalf = world.Config.wave.beltHalfAngleDeg;

            Assert.AreEqual(1000, r.Total);
            Assert.AreEqual(0, r.Outside, "충돌 목표 중 구역 밖");
            Assert.AreEqual(0, r.OutsideRecovered, "생성 위치에서 역산한 충돌 지점 중 구역 밖 (허용 0.01m: float 위치 양자화)");
            Assert.AreEqual(0, r.BeltCentersOutside, "운석대 중심은 항상 구역 안");
            Assert.AreEqual(0, r.Clamped, "다시 뽑기로 충분해서 클램프 대체가 필요 없었다");
            Assert.Less(r.MaxPredictionDifference, 0.02, "저장한 목표와 생성 위치 역산의 차이(m)");
            Assert.LessOrEqual(r.MaxBeltAngleDeg, beltHalf + 0.001, "충돌 목표는 운석대 원뿔 안");
            Assert.Less(r.MaxAltitudeError, 0.01, "생성 고도 = 설정값");
            Assert.LessOrEqual(r.MaxArc, r.Radius + 5e-3, "호 길이 최댓값이 반경을 넘지 않는다 (float 반경 반올림 여유)");
            double ratio = r.MaxArc / r.Radius;
            Assert.GreaterOrEqual(ratio, minRatio, "가장 먼 목표가 반경에 가까워야 구역 전체를 쓰는 것이다 (기준은 표본이 균일할 때 이보다 작을 확률이 거의 0 인 값)");

            Metric.Log($"{minutes}분 1000개(웨이브 {Waves}회 x {PerWave}개, 운석대 반각 {beltHalf}°): 구역 반경 {r.Radius:F4}m, 충돌 목표와 구역 중심 사이 호 길이 최댓값 {r.MaxArc:F4}m (반경 대비 {ratio:P3}), 구역 밖 {r.Outside}개 | 생성 위치에서 역산한 충돌 지점 최댓값 {r.MaxRecoveredArc:F4}m, 구역 밖(허용 0.01m) {r.OutsideRecovered}개, 저장한 목표와의 차이 최대 {r.MaxPredictionDifference:F5}m | 운석대 중심 구역 밖 {r.BeltCentersOutside}개, 운석대 중심에서 목표까지 최대 {r.MaxBeltAngleDeg:F4}° (반각 {beltHalf}°) | 목표 다시 뽑기 평균 {r.MeanAttempts:F2}회 (한계 {DropZoneMath.MaxResampleAttempts}회), 클램프 {r.Clamped}개 | 구역 면적 균일 지표 u 평균 {r.SumU / r.Total:F4}, 생성 고도 오차 최대 {r.MaxAltitudeError:F5}m");
        }

        [TestCase(0, 0.985)]
        [TestCase(30, 0.985)]
        [TestCase(90, 0.90)]
        public void Belt180_UsesTheWholeZoneUniformly(int minutes, double minRatio)
        {
            Result r = Generate(minutes, c => c.wave.beltHalfAngleDeg = 180f);
            double meanU = r.SumU / r.Total;
            double firstQuarter = r.FirstQuarter / (double)r.Total;

            Assert.AreEqual(0, r.Outside, "구역 밖");
            Assert.AreEqual(0, r.Clamped);
            Assert.AreEqual(0.5, meanU, 0.05, "구역 전체에서 면적이 균일하면 u 평균 0.5");
            Assert.AreEqual(0.25, firstQuarter, 0.06, "면적 하위 25% 이내 비율");
            double ratio = r.MaxArc / r.Radius;
            Assert.GreaterOrEqual(ratio, minRatio);
            Metric.Log($"운석대 반각 180° x {minutes}분 구역(반경 {r.Radius:F4}m): 목표 1000개, 구역 밖 {r.Outside}개, 호 길이 최댓값 {r.MaxArc:F4}m (반경 대비 {ratio:P3}), 면적 균일 지표 u 평균 {meanU:F4} (기대 0.5), 면적 하위 25% 비율 {firstQuarter:P1} (기대 25%), 클램프 {r.Clamped}개, 평균 다시 뽑기 {r.MeanAttempts:F2}회");
        }

        [Test]
        public void TheStartZone_IsMuchSmallerThanTheDefaultBeltCone_SoTheWholeZoneIsUsedFromTheFirstWave()
        {
            // 기본 운석대 반각 25° 는 시작 구역(300m = 2.865°)보다 훨씬 커서 운석대 중심이 구역 안이면 원뿔이 구역 전체를 덮는다
            // -> 초반에는 사실상 구역 전체가 균일하게 쓰인다 (설정은 그대로).
            Result r = Generate(0);
            double zoneDeg = r.HalfAngle * 180.0 / Math.PI;
            double beltDeg = world.Config.wave.beltHalfAngleDeg;
            Assert.AreEqual(25.0, beltDeg, "이 테스트는 기본 운석대 반각을 전제한다");
            Assert.Less(2.0 * zoneDeg, beltDeg, "구역 지름이 원뿔 반각보다 작다: 어느 운석대 중심에서든 구역 전체가 원뿔 안");
            double meanU = r.SumU / r.Total;
            Assert.AreEqual(0.5, meanU, 0.05);
            Assert.GreaterOrEqual(r.MaxArc / r.Radius, 0.99);
            double areaRatio = (1.0 - Math.Cos(r.HalfAngle)) / (1.0 - Math.Cos(beltDeg * Math.PI / 180.0));
            Assert.AreEqual(1.0, r.MeanAttempts, 0.001, "원뿔이 구역을 덮으므로 다시 뽑기 없이 구역에서 직접 뽑는다");
            Metric.Log($"시작 구역(반각 {zoneDeg:F4}°) 대 기본 운석대(반각 {beltDeg}°): 구역/원뿔 면적비 {areaRatio:P3} (단순 다시 뽑기면 평균 {1.0 / areaRatio:F1}회), 목표 1000개가 구역 전체를 균일하게 사용 (u 평균 {meanU:F4}, 최대 호 길이 {r.MaxArc:F4}m = 반경의 {r.MaxArc / r.Radius:P3}), 목표당 평균 {r.MeanAttempts:F3}회 뽑기, 클램프 {r.Clamped}개");
        }
    }

    /// <summary>끝에서 끝까지: 생성 -> 낙하(행성도 같은 시간 자전) -> 실제 충돌 지점 (자전 보정 증명)</summary>
    public class DropZoneFallPlayTests
    {
        TestWorld world;
        bool settingsSaved;
        int savedVSync, savedTargetFrameRate;
        float initialBallisticLife;
        int ballisticImpacts;
        double ballisticDamage;

        [TearDown]
        public void TearDown()
        {
            Meteor.Ended -= OnBallisticImpact;
            if (settingsSaved)
            {
                QualitySettings.vSyncCount = savedVSync;
                Application.targetFrameRate = savedTargetFrameRate;
                settingsSaved = false;
            }
            world?.Dispose();
            DropZoneTestUtil.Clock = 0.0;
        }

        static string Deg(double rad) => (rad * 180.0 / Math.PI).ToString("F4", System.Globalization.CultureInfo.InvariantCulture);

        // 이 클래스는 전체 낙하의 기하/시간을 검사한다. 피해는 그대로 적용하되 마지막 표본 전에 게임오버로 멈추지 않게 한다.
        TestWorld CreateBallisticWorld(int totalImpacts, Action<GameConfig> tweak = null, bool withWaves = false)
        {
            float originalLife = 0, largestDamage = 0;
            TestWorld result = TestWorld.Create(c =>
            {
                tweak?.Invoke(c);
                originalLife = c.planet.maxLife;
                foreach (MeteorConfig meteor in c.meteors) largestDamage = Math.Max(largestDamage, meteor.planetDamage);
                c.planet.maxLife = originalLife + totalImpacts * largestDamage;
            }, withWaves: withWaves);
            initialBallisticLife = result.Planet.Life;
            ballisticImpacts = 0; ballisticDamage = 0;
            Meteor.Ended += OnBallisticImpact;
            Metric.Log($"낙하 물리 fixture: 최대표본{totalImpacts} × 최대기존피해{largestDamage} + 기존생명력{originalLife} = {initialBallisticLife}; 충돌피해·낙하·자전 설정 유지");
            return result;
        }

        void OnBallisticImpact(MeteorEnd end)
        {
            if (!end.Impacted) return;
            ballisticImpacts++;
            ballisticDamage += end.Meteor.Settings.planetDamage;
        }

        void AssertAllBallisticImpactsCompleted(int expected)
        {
            Assert.AreEqual(expected, ballisticImpacts, "모든 원래 표본의 실제 충돌 이벤트를 기록한다");
            Assert.AreEqual(0, Meteor.Active.Count, "생존/게임오버 때문에 낙하를 덜 끝낸 표본이 남으면 안 된다");
            Assert.AreEqual(GameState.Playing, world.Gm.State, "물리 시험은 전체 낙하가 끝날 때까지 게임오버와 분리한다");
            Assert.Greater(ballisticDamage, 0, "충돌 피해를 0으로 만들어 통과시킨 구성이 아니다");
            Assert.Less(world.Planet.Life, initialBallisticLife);
            Assert.AreEqual(initialBallisticLife - ballisticDamage, world.Planet.Life, .001,
                "원래 크기별 충돌 피해가 실제 행성 생명력에서 빠져야 한다");
            Metric.Log($"낙하 물리 fixture 완료: 충돌{ballisticImpacts}/{expected}, 생명력{initialBallisticLife}→{world.Planet.Life}, 실제누적피해{ballisticDamage}, Playing/잔여0");
        }

        [TestCase(0)]
        [TestCase(30)]
        [TestCase(60)]
        [TestCase(90)]
        public void FastForwardedFalls_LandInsideTheZone_AtThePredictedPoint(int minutes)
        {
            world = CreateBallisticWorld(125, DropZoneTestUtil.ManyMeteors);
            GameManager gm = world.Gm;
            Planet planet = world.Planet;
            WaveManager waves = gm.Waves;
            DropZone zone = gm.DropZone;
            GameConfig cfg = world.Config;

            Vector3 center = DropZoneTestUtil.ZoneCenterFor(planet, minutes / 30);
            zone.SetCenterLocal(center);
            gm.SetPlayTime(minutes * 60.0);
            planet.Rotate(53.7f);   // 생성 순간의 자전 각도가 0 이 아니다
            Vector3 probe = new Vector3(0.3f, 0.5f, 0.8f).normalized;
            Assert.Less(DropZoneMath.AngleRad(planet.RotationAtSpin(planet.SpinDegrees) * probe, planet.transform.rotation * probe), 1e-6, "RotationAtSpin(지금 각도) = 행성의 실제 회전");

            double seconds = gm.PlayTime;
            float radius = zone.RadiusAt(seconds);
            double half = zone.HalfAngleRadAt(seconds);
            double planetRadius = planet.Radius;
            double spinStart = planet.SpinDegrees;

            DropZoneTestUtil.Clock = 0.0;
            for (int w = 0; w < 5; w++) waves.StartWave();
            Meteor[] spawned = Meteor.Active.ToArray();
            int total = spawned.Length;
            Assert.AreEqual(125, total);

            // 보정이 실제로 방향을 바꿨는가: 보정 없이 현재 회전으로 목표를 월드로 옮긴 방향과 실제 생성 방향의 차이
            double minCorrection = double.MaxValue, maxCorrection = 0.0;
            foreach (Meteor m in spawned)
            {
                Vector3 spawnDir = (m.transform.position - planet.Center).normalized;
                Vector3 naive = planet.transform.rotation * m.PredictedImpactLocal;
                double correction = DropZoneMath.AngleRad(spawnDir, naive) * planetRadius;
                minCorrection = Math.Min(minCorrection, correction);
                maxCorrection = Math.Max(maxCorrection, correction);
            }
            Assert.Greater(minCorrection, 500.0, "자전 보정이 방향을 수 km 단위로 돌렸다 (보정이 없으면 이 테스트가 의미 없다)");

            double endClock;
            using (var rec = new EndRecorder(planet))
            {
                endClock = DropZoneTestUtil.FastFall(planet);

                Assert.AreEqual(total, rec.Records.Count);
                double maxError = 0.0, maxArc = 0.0, maxOvershoot = 0.0, sumError = 0.0;
                int strictOutside = 0, impacts = 0;
                var perSize = new Dictionary<MeteorSize, List<EndRecorder.Record>>();
                foreach (EndRecorder.Record rc in rec.Records)
                {
                    MeteorEnd e = rc.End;
                    if (e.Impacted) impacts++;
                    Assert.IsTrue(e.HasPrediction);
                    Vector3 actual = e.LocalPoint;
                    double error = DropZoneMath.AngleRad(actual, e.PredictedLocalDirection) * planetRadius;
                    double arc = DropZoneMath.AngleRad(center, actual) * planetRadius;
                    maxError = Math.Max(maxError, error);
                    sumError += error;
                    maxArc = Math.Max(maxArc, arc);
                    maxOvershoot = Math.Max(maxOvershoot, arc - radius);
                    if (!DropZoneMath.Contains(center, half, actual)) strictOutside++;
                    Assert.AreEqual(planet.Radius, actual.magnitude, 0.01f, "충돌 지점은 지표 위");
                    if (!perSize.TryGetValue(e.Size, out List<EndRecorder.Record> list)) perSize[e.Size] = list = new List<EndRecorder.Record>();
                    list.Add(rc);
                }

                Assert.AreEqual(total, impacts, "전부 지표에 닿았다 (격추 없음)");
                Assert.AreEqual(3, perSize.Count, "소/중/대가 모두 섞였다");
                Assert.Less(maxError, 0.05, "실제 충돌 지점과 예측 충돌 지점의 차이 최댓값(m)");
                Assert.LessOrEqual(maxOvershoot, 0.05, "실제 충돌 지점이 구역 경계를 넘은 최대 거리(m): 허용 0.05m = float 위치 양자화 + 마지막 스텝 1e-4초");

                string sizes = "";
                foreach (MeteorSize size in new[] { MeteorSize.Small, MeteorSize.Medium, MeteorSize.Large })
                {
                    List<EndRecorder.Record> list = perSize[size];
                    MeteorConfig ms = cfg.GetMeteor(size);
                    double calc = DropZoneMath.FallSeconds(cfg.wave.spawnAltitude, ms.visualRadius, ms.fallSpeed);
                    double tMin = list.Min(x => x.Time), tMax = list.Max(x => x.Time);
                    Assert.AreEqual(calc, tMin, 2e-3, size + " 낙하 시간(시뮬레이션) 대 계산값");
                    Assert.AreEqual(calc, tMax, 2e-3);
                    double turned = list.Average(x => x.SpinDegrees - spinStart);
                    sizes += $" {size} {list.Count}개 낙하 {tMin:F4}~{tMax:F4}초 (계산 {calc:F4}초, 행성 {turned:F3}° 회전) /";
                }

                Metric.Log($"끝에서 끝까지 {minutes}분(구역 반경 {radius:F4}m, 운석 {total}개): 실제 충돌 지점과 구역 중심 사이 호 길이 최댓값 {maxArc:F4}m (반경 대비 {maxArc / radius:P3}), 구역 밖(엄밀 판정) {strictOutside}개, 경계를 넘은 최대 거리 {Math.Max(0.0, maxOvershoot):F5}m | 예측 충돌 지점과의 오차 최대 {maxError:F5}m, 평균 {sumError / total:F5}m | 보정이 돌린 생성 방향 {minCorrection:F1}~{maxCorrection:F1}m |{sizes.TrimEnd('/')}");
            }
            Assert.Greater(endClock, 390.0, "대형 운석까지 낙하한 총 시뮬레이션 시간");
            AssertAllBallisticImpactsCompleted(125);
        }

        [TestCase(0)]
        [TestCase(30)]
        [TestCase(60)]
        [TestCase(90)]
        public void Control_WithoutTheSpinCorrection_TheMeteorsMissTheirTargets(int minutes)
        {
            // 대조군: 목표를 '지금 행성 회전'으로 월드 방향으로 옮겨 곧게 떨어뜨린다 (생성 방향 = 충돌 방향, 자전 무시).
            world = CreateBallisticWorld(125, DropZoneTestUtil.ManyMeteors);
            GameManager gm = world.Gm;
            Planet planet = world.Planet;
            DropZone zone = gm.DropZone;

            Vector3 center = DropZoneTestUtil.ZoneCenterFor(planet, minutes / 30);
            zone.SetCenterLocal(center);
            gm.SetPlayTime(minutes * 60.0);
            planet.Rotate(53.7f);
            double seconds = gm.PlayTime;
            float radius = zone.RadiusAt(seconds);
            double half = zone.HalfAngleRadAt(seconds);
            double planetRadius = planet.Radius;

            var rng = new System.Random(4242);
            DropZoneTestUtil.Clock = 0.0;
            for (int w = 0; w < 5; w++)
            {
                Vector3 belt = zone.SampleBeltCenter(seconds, rng);
                for (int i = 0; i < 25; i++)
                {
                    Vector3 target = zone.SampleTarget(belt, world.Config.wave.beltHalfAngleDeg, seconds, rng);
                    Meteor m = gm.Waves.SpawnMeteor((MeteorSize)(i % 3), planet.transform.rotation * target);
                    m.SetPredictedImpact(target);
                }
            }
            int total = Meteor.Active.Count;
            Assert.AreEqual(125, total);

            using (var rec = new EndRecorder(planet))
            {
                DropZoneTestUtil.FastFall(planet);
                Assert.AreEqual(total, rec.Records.Count);

                double minMiss = double.MaxValue, maxMiss = 0.0, sumMiss = 0.0, maxOvershoot = 0.0;
                int outside = 0;
                foreach (EndRecorder.Record rc in rec.Records)
                {
                    double miss = DropZoneMath.AngleRad(rc.End.LocalPoint, rc.End.PredictedLocalDirection) * planetRadius;
                    double arc = DropZoneMath.AngleRad(center, rc.End.LocalPoint) * planetRadius;
                    minMiss = Math.Min(minMiss, miss);
                    maxMiss = Math.Max(maxMiss, miss);
                    sumMiss += miss;
                    if (!DropZoneMath.Contains(center, half, rc.End.LocalPoint)) outside++;
                    maxOvershoot = Math.Max(maxOvershoot, arc - radius);
                }

                // 자전축 근처 목표는 자전으로 덜 움직이므로(큰 구역에서는 축 근처 목표가 섞인다) 최소값은 시작 구역에서만 단정하고 나머지는 평균/최대로 본다
                Assert.Greater(sumMiss / total, 1000.0, "보정이 없으면 자전 때문에 목표에서 평균 수 km 빗나간다");
                Assert.Greater(maxMiss, 3000.0);
                if (minutes == 0)
                {
                    Assert.Greater(minMiss, 1000.0, "시작 구역의 모든 운석이 1km 이상 빗나간다");
                    Assert.AreEqual(total, outside, "시작 구역(300m)은 보정이 없으면 전부 벗어난다");
                }
                Metric.Log($"대조군(자전 보정 끔) {minutes}분(구역 반경 {radius:F4}m, 운석 {total}개): 목표에서 빗나간 거리 {minMiss:F1}~{maxMiss:F1}m (평균 {sumMiss / total:F1}m), 구역 밖 {outside}/{total}개, 구역 경계를 넘은 최대 거리 {Math.Max(0.0, maxOvershoot):F1}m");
            }
            AssertAllBallisticImpactsCompleted(125);
        }

        [Test]
        public void FallTimes_PerSize_CalculatedVersusSimulated_AndTheRealFrameRateError()
        {
            world = CreateBallisticWorld(6, c => c.wave.spawnSpreadSeconds = 0f);
            GameManager gm = world.Gm;
            Planet planet = world.Planet;
            GameConfig cfg = world.Config;
            DropZone zone = gm.DropZone;
            Vector3 center = DropZoneTestUtil.ZoneCenterFor(planet, 0);
            zone.SetCenterLocal(center);
            double planetRadius = planet.Radius;
            float spinRate = planet.RotationSpeedDeg;
            Assert.AreEqual(0.8f, spinRate, "자전 0.8도/초");
            Assert.AreEqual(8000f, cfg.wave.spawnAltitude);
            planet.Rotate(21f);

            var sizes = new[] { MeteorSize.Small, MeteorSize.Medium, MeteorSize.Large };
            var calc = new double[3];
            for (int i = 0; i < 3; i++)
            {
                MeteorConfig ms = cfg.GetMeteor(sizes[i]);
                calc[i] = (cfg.wave.spawnAltitude - (double)ms.visualRadius) / ms.fallSpeed;
            }

            // (1) 빨리 감기: 한 번에 세 크기를 같은 목표(구역 중심)로
            DropZoneTestUtil.Clock = 0.0;
            double spinStart = planet.SpinDegrees;
            foreach (MeteorSize size in sizes) Assert.IsNotNull(gm.Waves.SpawnMeteorToTarget(size, center));
            string fastLine = "";
            double[] fast = new double[3];
            double[] fastTurn = new double[3];
            double[] fastError = new double[3];
            using (var rec = new EndRecorder(planet))
            {
                DropZoneTestUtil.FastFall(planet);
                Assert.AreEqual(3, rec.Records.Count);
                foreach (EndRecorder.Record rc in rec.Records)
                {
                    int i = (int)rc.End.Size;
                    fast[i] = rc.Time;
                    fastTurn[i] = rc.SpinDegrees - spinStart;
                    fastError[i] = DropZoneMath.AngleRad(rc.End.LocalPoint, center) * planetRadius;
                }
            }
            for (int i = 0; i < 3; i++)
            {
                Assert.AreEqual(calc[i], fast[i], 2e-3, sizes[i] + " 낙하 시간");
                Assert.AreEqual(spinRate * calc[i], fastTurn[i], 0.01, sizes[i] + " 그동안 행성이 돈 각도(도)");
                Assert.Less(fastError[i], 0.05, sizes[i] + " 충돌 지점 오차(m)");
                fastLine += $" {sizes[i]} 계산 {calc[i]:F4}초 / 실측 {fast[i]:F4}초 / 행성 {fastTurn[i]:F3}° / 충돌 오차 {fastError[i]:F5}m /";
            }

            // (2) 실제 프레임 간격(1/60초)으로 같은 낙하: 이산화 때문에 마지막 프레임 길이만큼 충돌 시각이 늦어진다
            const float dt = 1f / 60f;
            DropZoneTestUtil.Clock = 0.0;
            spinStart = planet.SpinDegrees;
            foreach (MeteorSize size in sizes) Assert.IsNotNull(gm.Waves.SpawnMeteorToTarget(size, center));
            var buffer = new List<Meteor>();
            double[] frame = new double[3];
            double[] frameTurn = new double[3];
            double[] frameError = new double[3];
            double bound = planet.RotationSpeedDeg * Math.PI / 180.0 * planetRadius * dt * Math.Sin(DropZoneMath.AngleRad(center, planet.Axis));
            using (var rec = new EndRecorder(planet))
            {
                double clock = 0.0;
                int guard = 0;
                while (Meteor.Active.Count > 0 && guard++ < 100000)
                {
                    planet.Rotate(planet.RotationSpeedDeg * dt);
                    clock += dt;
                    DropZoneTestUtil.Clock = clock;
                    buffer.Clear();
                    buffer.AddRange(Meteor.Active);
                    for (int i = 0; i < buffer.Count; i++) buffer[i].Advance(dt);
                }
                Assert.AreEqual(3, rec.Records.Count);
                foreach (EndRecorder.Record rc in rec.Records)
                {
                    int i = (int)rc.End.Size;
                    frame[i] = rc.Time;
                    frameTurn[i] = rc.SpinDegrees - spinStart;
                    frameError[i] = DropZoneMath.AngleRad(rc.End.LocalPoint, center) * planetRadius;
                }
            }
            string frameLine = "";
            for (int i = 0; i < 3; i++)
            {
                Assert.GreaterOrEqual(frame[i], calc[i] - 1e-3, sizes[i] + " 프레임 이산화로 늦게는 닿아도 일찍 닿지는 않는다");
                Assert.LessOrEqual(frame[i], calc[i] + dt + 1e-3, sizes[i] + " 낙하 시간 (1/60초 프레임)");
                // 충돌 프레임 안의 접촉 시각을 보간하므로(Meteor.MarkContact) 프레임 이산화 오차가 사라진다. 보간이 없으면 충돌 지점이 한 프레임 동안의 지표 이동량(bound, 1.3~1.4m)까지 밀린다.
                Assert.Less(frameError[i], 0.05, sizes[i] + " 충돌 오차(m): 한 프레임 지표 이동량 " + bound.ToString("F4") + "m 보다 훨씬 작아야 한다");
                frameLine += $" {sizes[i]} {frame[i]:F4}초 ({Math.Round(frame[i] * 60.0)}프레임) / 행성 {frameTurn[i]:F3}° / 충돌 오차 {frameError[i]:F4}m /";
            }

            Metric.Log($"크기별 낙하 시간(생성 고도 {cfg.wave.spawnAltitude}m, 행성 자전 {spinRate}°/초) 빨리 감기:{fastLine.TrimEnd('/')}");
            Metric.Log($"크기별 낙하(1/60초 프레임 {Math.Round(frame[2] * 60.0)}프레임까지): {frameLine.TrimEnd('/')} | 한 프레임 동안의 지표 이동량(충돌 프레임 보간이 없을 때의 오차 한계) {bound:F4}m");
            AssertAllBallisticImpactsCompleted(6);
        }

        [TestCase("1/60초 고정", 0)]
        [TestCase("1/3초 고정(히치 수준의 긴 프레임)", 1)]
        [TestCase("불규칙(1/240~1/20초) + 50프레임마다 0.333초 히치", 2)]
        public void RealFrameLengths_TargetsJustInsideTheBoundary_LandInsideTheZone_Strictly(string label, int scenario)
        {
            // 목표가 구역 경계에서 2cm 안쪽인 운석 24개(경계 둘레 15°마다, 소/중/대 섞음)를 실제 프레임 길이로 끝까지 떨어뜨리고 충돌 지점이 구역 안(엄밀 판정)인지 본다.
            // 충돌 프레임의 접촉 시각을 보간하지 않으면 충돌 지점이 목표에서 자전 반대 방향으로 한 프레임 동안의 지표 이동량(1/60초 약 1.4m, 1/3초 약 28m)만큼 밀려
            // 경계 쪽 목표가 구역 밖에 떨어진다. 구역 중심은 자전축에서 멀어(sinβ ≈ 1) 이동량이 가장 크다.
            world = CreateBallisticWorld(24, c => c.wave.spawnSpreadSeconds = 0f);
            GameManager gm = world.Gm;
            Planet planet = world.Planet;
            DropZone zone = gm.DropZone;
            Vector3 center = DropZoneTestUtil.ZoneCenterFor(planet, 0);
            zone.SetCenterLocal(center);
            gm.SetPlayTime(0);
            planet.Rotate(53.7f);
            double half = zone.HalfAngleRadAt(0);
            double radius = half * planet.Radius;   // 구역 반경 (m, double)
            const double inset = 0.02;
            double planetRadius = planet.Radius;

            for (int k = 0; k < 24; k++)
            {
                Vector3 target = DropZoneTestUtil.AroundCenter(center, radius - inset, planet.Radius, 15f * k);
                Assert.IsTrue(DropZoneMath.Contains(center, half, target), "테스트 전제: 목표는 경계 안쪽 " + k);
                Meteor m = gm.Waves.SpawnMeteorToTarget((MeteorSize)(k % 3), target);
                Assert.IsNotNull(m);
            }
            Assert.AreEqual(24, Meteor.Active.Count);

            Func<int, float> frameDt;
            float maxDt;
            if (scenario == 0) { frameDt = _ => 1f / 60f; maxDt = 1f / 60f; }
            else if (scenario == 1) { frameDt = _ => 1f / 3f; maxDt = 1f / 3f; }
            else
            {
                var rng = new System.Random(7);
                frameDt = i => i % 50 == 49 ? 0.333f : 1f / 240f + (float)rng.NextDouble() * (1f / 20f - 1f / 240f);
                maxDt = 0.333f;
            }

            DropZoneTestUtil.Clock = 0.0;
            using (var rec = new EndRecorder(planet))
            {
                double endClock = DropZoneTestUtil.FrameFall(planet, frameDt);
                Assert.AreEqual(24, rec.Records.Count);

                double maxError = 0.0, maxArc = 0.0;
                int outside = 0, impacts = 0;
                foreach (EndRecorder.Record rc in rec.Records)
                {
                    if (rc.End.Impacted) impacts++;
                    maxError = Math.Max(maxError, DropZoneMath.AngleRad(rc.End.LocalPoint, rc.End.PredictedLocalDirection) * planetRadius);
                    maxArc = Math.Max(maxArc, DropZoneMath.AngleRad(center, rc.End.LocalPoint) * planetRadius);
                    if (!DropZoneMath.Contains(center, half, rc.End.LocalPoint)) outside++;
                }
                double withoutInterpolation = DropZoneTestUtil.SurfaceSpeed(planet, center) * maxDt;   // 접촉 시각 보간이 없을 때 밀릴 수 있는 최대 거리
                Metric.Log($"경계 안쪽 {inset}m 목표 24개 x {label}: 시뮬레이션 {endClock:F1}초, 예측 충돌 지점과의 오차 최대 {maxError:F5}m, 구역 중심에서 충돌 지점까지 호 길이 최댓값 {maxArc:F5}m (반경 {radius:F4}m, 경계까지 여유 최소 {radius - maxArc:F5}m), 구역 밖(엄밀 판정) {outside}개 | 접촉 시각 보간이 없었다면 밀렸을 최대 거리(한 프레임 지표 이동량) {withoutInterpolation:F3}m");
                Assert.AreEqual(24, impacts);
                Assert.AreEqual(0, outside, "경계 2cm 안쪽 목표의 충돌 지점이 구역 밖 (엄밀 판정)");
                Assert.Less(maxError, 0.02, "예측 충돌 지점과의 오차(m): 프레임 길이와 무관해야 한다");
            }
            AssertAllBallisticImpactsCompleted(24);
        }

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator RealUpdateLoop_WaveSpawnedMeteors_LandOnThePredictedPoint_EvenWithAFastSpinningPlanet()
        {
            // 위 테스트들은 프레임 순서를 직접 흉내 낸다(행성 회전 후 Advance). 이 테스트는 실제 Unity Update 루프
            // (Planet.Update -100 -> WaveManager.Update(생성) -> Meteor.Update, 가변 Time.deltaTime)에서 같은 보장이 성립하는지 본다:
            // 생성 고도를 낮춰(150m) 몇 초 만에 끝나게 하고, 자전을 빠르게(30°/s = 60fps 에서 한 프레임 약 52m) 두어 프레임 하나의 어긋남도 크게 드러나게 한다.
            world = CreateBallisticWorld(8, c =>
            {
                c.wave.firstEventDelayMin = c.wave.firstEventDelayMax = 0.2f;
                c.wave.eventIntervalMin = c.wave.eventIntervalMax = 1000f;
                c.wave.spawnSpreadSeconds = 0f;
                c.wave.eventMeteorMin = c.wave.eventMeteorMax = 8;
                c.wave.eventMeteorGrowth = 0;
                c.wave.eventMeteorCap = 8;
                c.wave.spawnAltitude = 150f;
            }, withWaves: true);
            GameManager gm = world.Gm;
            Planet planet = world.Planet;
            DropZone zone = gm.DropZone;
            planet.RotationSpeedDeg = 30f;
            zone.SetCenterLocal(DropZoneTestUtil.ZoneCenterFor(planet, 0));
            Vector3 center = zone.CenterLocal;
            double planetRadius = planet.Radius;

            // 배치 모드의 프레임은 0.2ms 처럼 아주 짧을 수 있어 프레임 하나의 어긋남이 묻힌다 -> 60fps 로 맞춘다 (한 프레임 자전 0.5° = 약 52m)
            savedVSync = QualitySettings.vSyncCount;
            savedTargetFrameRate = Application.targetFrameRate;
            settingsSaved = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;

            using (var rec = new EndRecorder(planet))
            {
                bool spawned = false;
                int frames = 0;
                float maxDt = 0f;
                double altitudeDeviationAtSpawn = 0.0, advanceInOneFrame = 0.0;
                float started = Time.realtimeSinceStartup;
                while ((!spawned || Meteor.Active.Count > 0) && Time.realtimeSinceStartup - started < 60f)
                {
                    yield return null;
                    frames++;
                    maxDt = Mathf.Max(maxDt, Time.deltaTime);
                    if (!spawned && Meteor.Active.Count > 0)
                    {
                        spawned = true;
                        advanceInOneFrame = gm.Config.GetMeteor(MeteorSize.Small).fallSpeed * (double)Time.deltaTime;   // 생성 프레임에서 한 번 Advance 됐다면 줄었을 고도
                        foreach (Meteor m in Meteor.Active)
                        {
                            double altitude = (m.transform.position - planet.Center).magnitude - planet.Radius;
                            altitudeDeviationAtSpawn = Math.Max(altitudeDeviationAtSpawn, Math.Abs(altitude - gm.Config.wave.spawnAltitude));
                        }
                    }
                }

                Assert.IsTrue(spawned, "웨이브가 운석을 만들었다");
                Assert.AreEqual(0, Meteor.Active.Count, "60초 안에 모든 운석이 끝나야 한다");
                Assert.AreEqual(8, rec.Records.Count);
                Assert.Greater(advanceInOneFrame, 0.05, "테스트 전제: 한 프레임 낙하량이 float 양자화(0.5mm)보다 충분히 커야 '생성 프레임에 낙하했는가'를 가릴 수 있다 (프레임 길이 " + Time.deltaTime + "초)");
                Assert.Less(altitudeDeviationAtSpawn, advanceInOneFrame * 0.25, "생성된 프레임에서는 운석이 아직 낙하하지 않았다 (새로 만든 컴포넌트의 첫 Update 는 다음 프레임이다) - 그래서 낙하 시간과 자전 보정이 같은 시점에서 시작한다");

                double maxError = 0.0, maxArc = 0.0;
                int outside = 0;
                foreach (EndRecorder.Record rc in rec.Records)
                {
                    Assert.IsTrue(rc.End.Impacted);
                    Assert.IsTrue(rc.End.HasPrediction);
                    maxError = Math.Max(maxError, DropZoneMath.AngleRad(rc.End.LocalPoint, rc.End.PredictedLocalDirection) * planetRadius);
                    maxArc = Math.Max(maxArc, DropZoneMath.AngleRad(center, rc.End.LocalPoint) * planetRadius);
                    if (!zone.Contains(rc.End.LocalPoint, gm.PlayTime)) outside++;   // 구역은 커지기만 하므로 끝난 뒤 시각의 구역에 들어 있으면 충분하다
                }
                double frameMeters = DropZoneTestUtil.SurfaceSpeed(planet, center) * maxDt;
                Assert.Greater(frames, 20, "실제 프레임이 흘렀다");
                Assert.Less(maxError, 0.1, "실제 Update 루프에서 예측 충돌 지점과의 오차(m)");
                Assert.AreEqual(0, outside, "충돌 지점이 구역 밖");
                Metric.Log($"실제 Update 루프(가변 Time.deltaTime, 자전 {planet.RotationSpeedDeg}°/s, 생성 고도 {gm.Config.wave.spawnAltitude}m): 프레임 {frames}개, 최대 프레임 길이 {maxDt * 1000f:F1}ms (한 프레임 지표 이동량 {frameMeters:F2}m), 운석 8개, 생성 프레임의 고도 편차 {altitudeDeviationAtSpawn:F5}m (한 번 Advance 됐다면 {advanceInOneFrame:F3}m 줄었을 것 -> 생성 프레임에는 낙하하지 않음), 예측 충돌 지점과의 오차 최대 {maxError:F5}m, 구역 중심 호 길이 최댓값 {maxArc:F3}m, 구역 밖 {outside}개");
            }
            DropZoneTestUtil.Clock = 0.0;
            AssertAllBallisticImpactsCompleted(8);
        }

        /// <summary>이전 Meteor.Advance 방식(위치에 매 프레임 이동량을 float 로 더해 감)을 그대로 재현한 대조군. 충돌 지점이 직선 낙하 방향에서 벗어난 호 길이(m)와 프레임 수를 돌려준다.</summary>
        static (double tangential, int frames) AccumulatingFall(Vector3 direction, float planetRadius, float altitude, MeteorConfig ms, float dt)
        {
            Vector3 dir = direction.normalized;
            Vector3 position = dir * (planetRadius + altitude);
            float contact = planetRadius + ms.visualRadius;
            float step = ms.fallSpeed * dt;
            int frames = 0;
            while (true)
            {
                Vector3 toCenter = -position;
                float dist = toCenter.magnitude;
                if (dist - step <= contact) break;
                position += toCenter / dist * step;
                frames++;
            }
            return (DropZoneMath.AngleRad(position, dir) * planetRadius, frames);
        }

        [Test]
        public void TheFall_DoesNotAccumulateFloatError_AtTheRealFrameRate()
        {
            // 생성 고도 8000m 에서는 한 번 떨어지는 동안 1만~2만 4천 프레임이 쌓인다. 위치에 프레임마다 이동량을 더하던 이전 방식은 6000m 이상 좌표의
            // float 반올림이 한쪽으로 쌓여 충돌 지점이 직선 방향에서 수십 cm~수 m 벗어났다. 지금 방식(방향 + 거리 상태에서 위치를 매번 다시 계산)은 쌓이지 않는다.
            world = CreateBallisticWorld(12);
            Planet planet = world.Planet;
            GameConfig cfg = world.Config;
            planet.RotationSpeedDeg = 0f;   // 자전 없음: 곧게 떨어진 점이 그대로 목표
            double planetRadius = planet.Radius;
            const float dt = 1f / 60f;
            Vector3[] directions = { TestWorld.Dir(10f, 20f), TestWorld.Dir(80f, -35f), TestWorld.Dir(-140f, 60f), TestWorld.Dir(170f, 5f) };

            double maxNew = 0.0, maxOld = 0.0, sumOld = 0.0;
            int count = 0, maxFrameGap = 0;
            string line = "";
            foreach (MeteorSize size in new[] { MeteorSize.Small, MeteorSize.Medium, MeteorSize.Large })
            {
                MeteorConfig ms = cfg.GetMeteor(size);
                double calc = DropZoneMath.FallSeconds(cfg.wave.spawnAltitude, ms.visualRadius, ms.fallSpeed);
                double sizeMaxNew = 0.0, sizeMaxOld = 0.0;
                int frames = 0;
                foreach (Vector3 dir in directions)
                {
                    DropZoneTestUtil.Clock = 0.0;
                    using (var rec = new EndRecorder(planet))
                    {
                        Meteor m = world.Gm.Waves.SpawnMeteor(size, dir);
                        frames = 0;
                        while (m.IsAlive && frames < 100000)
                        {
                            m.Advance(dt);
                            frames++;
                        }
                        Assert.AreEqual(1, rec.Records.Count);
                        double drift = DropZoneMath.AngleRad(rec.Records[0].End.LocalPoint, dir) * planetRadius;
                        sizeMaxNew = Math.Max(sizeMaxNew, drift);
                    }
                    Assert.GreaterOrEqual(frames * dt, calc - 1e-3, size + " 낙하 시간은 계산값 이상");
                    Assert.LessOrEqual(frames * dt, calc + dt + 1e-3, size + " 낙하 시간은 계산값 + 한 프레임 이하");
                    var old = AccumulatingFall(dir, planet.Radius, cfg.wave.spawnAltitude, ms, dt);
                    maxFrameGap = Math.Max(maxFrameGap, Math.Abs(frames - old.frames));
                    sizeMaxOld = Math.Max(sizeMaxOld, old.tangential);
                    sumOld += old.tangential;
                    count++;
                }
                maxNew = Math.Max(maxNew, sizeMaxNew);
                maxOld = Math.Max(maxOld, sizeMaxOld);
                line += $" {size}: 지금 방식 최대 {sizeMaxNew:F5}m / 이전 방식 최대 {sizeMaxOld:F3}m ({frames}프레임, 계산 {calc:F4}초) /";
            }

            Assert.Less(maxNew, 0.01, "지금 방식: 1/60초 프레임으로 끝까지 떨어져도 충돌 지점이 직선 방향에서 1cm 이상 벗어나지 않는다");
            Assert.Greater(maxOld, maxNew, "이전 방식(대조군)은 더 크게 벗어난다");
            Metric.Log($"운석 낙하 float 누적 오차(1/60초 프레임, 방향 4개 x 크기 3개, 자전 없음):{line.TrimEnd('/')} | 이전 방식 평균 {sumOld / count:F3}m, 두 방식의 낙하 프레임 수 차이 최대 {maxFrameGap}프레임");
            AssertAllBallisticImpactsCompleted(12);
        }

        [Test]
        public void WithSpawnSpread_TheCorrectionUsesTheSpinAtTheMomentOfSpawn_NotTheWaveStart()
        {
            world = CreateBallisticWorld(30, c =>
            {
                DropZoneTestUtil.ManyMeteors(c);
                c.wave.spawnSpreadSeconds = 12f;   // 기본 설정: 웨이브 운석이 12초에 걸쳐 흩어져 생성된다
                c.wave.eventMeteorMin = c.wave.eventMeteorMax = 30;
                c.wave.eventMeteorCap = 30;
            });
            GameManager gm = world.Gm;
            Planet planet = world.Planet;
            WaveManager waves = gm.Waves;
            DropZone zone = gm.DropZone;
            Vector3 center = DropZoneTestUtil.ZoneCenterFor(planet, 0);
            zone.SetCenterLocal(center);
            gm.SetPlayTime(0);
            waves.Running = true;
            planet.Rotate(11f);
            double planetRadius = planet.Radius;
            float rate = planet.RotationSpeedDeg;

            double spinAtWaveStart = planet.SpinDegrees;
            var spawnSpin = new Dictionary<Meteor, double>();
            var spawnDirection = new Dictionary<Meteor, Vector3>();
            void Capture()
            {
                foreach (Meteor m in Meteor.Active)
                {
                    if (spawnSpin.ContainsKey(m)) continue;
                    spawnSpin[m] = planet.SpinDegrees;
                    spawnDirection[m] = (m.transform.position - planet.Center).normalized;
                }
            }

            DropZoneTestUtil.Clock = 0.0;
            waves.StartWave();
            Capture();
            const float tick = 0.25f;
            double clock = 0.0;
            for (int i = 0; i < 80 && waves.PendingCount > 0; i++)
            {
                planet.Rotate(rate * tick);                  // 행성 자전 (Planet.Update)
                Meteor[] falling = Meteor.Active.ToArray();   // 이번 틱 전에 이미 떨어지던 운석
                waves.Tick(tick);                             // 이번 틱에 생성되는 운석 (WaveManager.Update)
                Capture();
                foreach (Meteor m in falling) m.Advance(tick);   // 낙하 (Meteor.Update): 방금 생성된 운석은 다음 틱부터 떨어진다
                clock += tick;
            }
            DropZoneTestUtil.Clock = clock;
            Assert.AreEqual(0, waves.PendingCount, "웨이브 운석이 모두 생성됐다");
            Assert.AreEqual(30, Meteor.Active.Count);

            double minSpin = spawnSpin.Values.Min(), maxSpin = spawnSpin.Values.Max();
            Assert.Greater(maxSpin - minSpin, 4.0, "생성 시각이 12초에 흩어져 행성 자전 각도가 4° 이상 다르다 (이 시나리오가 의미 있다)");

            // 반사실: 웨이브 시작 시점의 자전 각도로 보정했다면 생성 방향이 얼마나 달랐을까 (각 운석의 실제 생성 방향과 비교)
            double counterfactualMax = 0.0;
            foreach (Meteor m in Meteor.Active)
            {
                MeteorConfig ms = m.Settings;
                float fall = DropZoneMath.FallSeconds(world.Config.wave.spawnAltitude, ms.visualRadius, ms.fallSpeed);
                Vector3 wrong = DropZoneMath.SpawnDirection(m.PredictedImpactLocal, planet.Axis, spinAtWaveStart, rate, fall);
                counterfactualMax = Math.Max(counterfactualMax, DropZoneMath.AngleRad(wrong, spawnDirection[m]) * planetRadius);
            }
            Assert.Greater(counterfactualMax, 100.0, "웨이브 시작 시점 기준으로 보정했다면 수백 m 어긋난다 -> 이 테스트가 생성 시각 보정을 가려낼 수 있다");

            double maxError = 0.0, maxArc = 0.0;
            float radius = zone.RadiusAt(0);
            using (var rec = new EndRecorder(planet))
            {
                DropZoneTestUtil.FastFall(planet);
                Assert.AreEqual(30, rec.Records.Count);
                foreach (EndRecorder.Record rc in rec.Records)
                {
                    maxError = Math.Max(maxError, DropZoneMath.AngleRad(rc.End.LocalPoint, rc.End.PredictedLocalDirection) * planetRadius);
                    maxArc = Math.Max(maxArc, DropZoneMath.AngleRad(center, rc.End.LocalPoint) * planetRadius);
                }
            }
            Assert.Less(maxError, 0.05, "생성 시각에 맞춘 보정: 예측 충돌 지점과의 오차(m)");
            Assert.LessOrEqual(maxArc, radius + 0.05, "구역 안(허용 0.05m)");
            Metric.Log($"생성 흩어짐(12초) 보정: 운석 30개의 생성 시각 자전 각도 {minSpin - spinAtWaveStart:F3}°~{maxSpin - spinAtWaveStart:F3}° (웨이브 시작 기준), 생성 시각 기준 보정의 충돌 오차 최대 {maxError:F5}m, 구역 중심에서 최대 {maxArc:F4}m (반경 {radius}m) / 웨이브 시작 시각 기준으로 보정했다면 생성 방향이 최대 {counterfactualMax:F1}m 어긋났을 것");
            AssertAllBallisticImpactsCompleted(30);
        }

        [Test]
        public void WhenThePlanetDoesNotSpin_ThereIsNoCorrection()
        {
            world = CreateBallisticWorld(25, DropZoneTestUtil.ManyMeteors);
            Planet planet = world.Planet;
            planet.RotationSpeedDeg = 0f;
            planet.Rotate(70f);
            DropZone zone = world.Gm.DropZone;
            zone.SetCenterLocal(DropZoneTestUtil.ZoneCenterFor(planet, 0));

            world.Gm.Waves.StartWave();
            double maxDifference = 0.0;
            foreach (Meteor m in Meteor.Active.ToArray())
            {
                Vector3 spawnDir = (m.transform.position - planet.Center).normalized;
                Vector3 naive = planet.transform.rotation * m.PredictedImpactLocal;
                maxDifference = Math.Max(maxDifference, DropZoneMath.AngleRad(spawnDir, naive) * planet.Radius);
            }
            Assert.Less(maxDifference, 0.01, "자전 속도 0 -> 생성 방향 = 목표의 현재 월드 방향 (보정 없음)");

            using (var rec = new EndRecorder(planet))
            {
                // 행성이 멈춰 있으면 곧게 떨어져 그대로 목표에 닿는다
                var buffer = new List<Meteor>();
                int guard = 0;
                while (Meteor.Active.Count > 0 && guard++ < 100000)
                {
                    buffer.Clear();
                    buffer.AddRange(Meteor.Active);
                    foreach (Meteor m in buffer) m.Advance(1f);
                }
                Assert.AreEqual(25, rec.Records.Count, "비회전 대조도 모든 원래25개 충돌을 확인한다");
                Assert.AreEqual(0, Meteor.Active.Count);
                double maxError = rec.Records.Max(rc => DropZoneMath.AngleRad(rc.End.LocalPoint, rc.End.PredictedLocalDirection) * planet.Radius);
                Assert.Less(maxError, 0.05);
                Metric.Log($"자전 속도 0: 생성 방향 보정량 최대 {maxDifference:F5}m (보정 없음), 충돌 지점 오차 최대 {maxError:F5}m, 운석 {rec.Records.Count}개");
            }
            AssertAllBallisticImpactsCompleted(25);
        }
    }
}
