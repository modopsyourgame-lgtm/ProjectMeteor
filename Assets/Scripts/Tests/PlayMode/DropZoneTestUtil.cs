using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>낙하 구역 / 자전 보정 PlayMode 테스트가 같이 쓰는 도우미</summary>
    public static class DropZoneTestUtil
    {
        /// <summary>시뮬레이션 시각(초). <see cref="FastFall"/>과 손으로 돌리는 낙하 루프가 올리고, <see cref="EndRecorder"/>가 운석이 끝난 시각으로 읽는다.</summary>
        public static double Clock;

        /// <summary>한 번에 많이 만드는 웨이브 설정: 한 웨이브 25개를 즉시 생성하고, 세 크기가 모두 첫 웨이브부터 나온다. 운석대 반각은 기본값(25°)을 그대로 둔다.</summary>
        public static void ManyMeteors(GameConfig c)
        {
            c.wave.spawnSpreadSeconds = 0f;
            c.wave.eventMeteorMin = c.wave.eventMeteorMax = 25;
            c.wave.eventMeteorGrowth = 0;
            c.wave.eventMeteorCap = 25;
            for (int i = 0; i < c.meteors.Length; i++)
            { c.meteors[i].minimumGameSeconds = 0; c.meteors[i].lateWeightMultiplier = 1; }
        }

        /// <summary>
        /// 방금 생성된(아직 낙하하지 않은) 운석이 낙하를 끝낼 때의 충돌 방향(행성 로컬 단위 벡터).
        /// 생성 위치와 설정에서만 역산한다: 낙하 시간 = (고도 - 운석 반경) / 낙하 속도, 그때의 자전 각도 = 지금 각도 + 자전 속도 x 낙하 시간,
        /// 충돌 방향 = (그 각도의 행성 회전)⁻¹ x 생성 월드 방향. 웨이브가 저장한 목표(PredictedImpactLocal)를 읽지 않는 독립 계산이다.
        /// </summary>
        public static Vector3 LocalImpactFromSpawn(Planet planet, Meteor meteor)
        {
            Vector3 offset = meteor.transform.position - planet.Center;
            float remaining = offset.magnitude - planet.Radius - meteor.Settings.visualRadius;
            double fallSeconds = remaining / (double)meteor.Settings.fallSpeed;
            double spinAtImpact = planet.SpinDegrees + (double)planet.RotationSpeedDeg * fallSeconds;
            return Quaternion.Inverse(planet.RotationAtSpin(spinAtImpact)) * offset.normalized;
        }

        /// <summary>
        /// 떠 있는 운석이 모두 끝날 때까지 낙하를 빨리 감는다. 행성도 같은 시간 동안 자전한다 (스텝마다 Rotate 후 Advance - 게임의 Update 순서와 같다).
        /// 스텝은 평소 coarse 초이고, 가장 먼저 닿을 운석이 1.5 coarse 이내로 다가오면 그 운석이 이번 스텝에서 닿도록(남은 시간 + margin) 스텝을 줄인다 -
        /// 그래서 충돌 시각(시뮬레이션 시계)의 이산화 오차가 margin 으로 작다. (충돌 지점은 Meteor.MarkContact 가 충돌 프레임 안의 접촉 시각을 보간하므로 스텝 길이와 무관하게 정확하다.
        /// 스텝을 줄이는 요령은 시계 값을 낙하 시간 계산값과 2ms 안에서 비교하려고 남겼다.) 끝난 시각의 시뮬레이션 시계(<see cref="Clock"/>)를 돌려준다.
        /// </summary>
        public static double FastFall(Planet planet, float coarse = 1f, float margin = 1e-4f, int maxSteps = 400000)
        {
            var buffer = new List<Meteor>();
            double clock = Clock;
            int steps = 0;
            while (Meteor.Active.Count > 0 && steps++ < maxSteps)
            {
                float next = float.MaxValue;
                for (int i = 0; i < Meteor.Active.Count; i++)
                {
                    Meteor m = Meteor.Active[i];
                    float remaining = (m.transform.position - planet.Center).magnitude - planet.Radius - m.Settings.visualRadius;
                    next = Mathf.Min(next, Mathf.Max(0f, remaining) / m.Settings.fallSpeed);
                }
                float dt = next > coarse * 1.5f ? coarse : next + margin;

                planet.Rotate(planet.RotationSpeedDeg * dt);
                clock += dt;
                Clock = clock;
                buffer.Clear();
                buffer.AddRange(Meteor.Active);
                for (int i = 0; i < buffer.Count; i++) buffer[i].Advance(dt);
            }
            Assert.AreEqual(0, Meteor.Active.Count, "빨리 감기 안에 모든 운석이 끝나야 한다");
            return clock;
        }

        /// <summary>
        /// 떠 있는 운석이 모두 끝날 때까지 실제 게임 루프처럼 프레임 단위로 진행한다 (프레임마다 planet.Rotate(자전 속도 x dt) 후 모든 운석 Advance(dt) - 게임의 Update 순서).
        /// 스텝을 줄이는 요령 없이 프레임 길이를 frameDt(프레임 번호)가 정한다: 고정 1/60초, 불규칙한 길이, 히치(0.333초) 등. 끝난 시각의 시뮬레이션 시계(<see cref="Clock"/>)를 돌려준다.
        /// </summary>
        public static double FrameFall(Planet planet, Func<int, float> frameDt, int maxFrames = 400000)
        {
            var buffer = new List<Meteor>();
            double clock = Clock;
            int frame = 0;
            while (Meteor.Active.Count > 0 && frame < maxFrames)
            {
                float dt = frameDt(frame++);
                planet.Rotate(planet.RotationSpeedDeg * dt);
                clock += dt;
                Clock = clock;
                buffer.Clear();
                buffer.AddRange(Meteor.Active);
                for (int i = 0; i < buffer.Count; i++) buffer[i].Advance(dt);
            }
            Assert.AreEqual(0, Meteor.Active.Count, "프레임 루프 안에 모든 운석이 끝나야 한다");
            return clock;
        }

        /// <summary>구역 중심 둘레 azimuthDeg 방향으로 arcMeters(호 길이) 떨어진 행성 로컬 방향</summary>
        public static Vector3 AroundCenter(Vector3 centerLocal, double arcMeters, float planetRadius, float azimuthDeg)
        {
            Vector3 center = centerLocal.normalized;
            Vector3 tangent = Vector3.Cross(center, Mathf.Abs(center.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            tangent = Quaternion.AngleAxis(azimuthDeg, center) * tangent;
            double angle = arcMeters / planetRadius;
            return (center * (float)Math.Cos(angle) + tangent * (float)Math.Sin(angle)).normalized;
        }

        /// <summary>행성 표면의 한 점(방향 target)이 자전으로 움직이는 지표 속도 (m/s) = 자전 속도(rad/s) x 반지름 x sin(자전축과 이루는 각)</summary>
        public static double SurfaceSpeed(Planet planet, Vector3 targetLocal)
        {
            double beta = DropZoneMath.AngleRad(targetLocal, planet.Axis);
            return planet.RotationSpeedDeg * Math.PI / 180.0 * planet.Radius * Math.Sin(beta);
        }

        /// <summary>자전축에서 멀리 떨어진 구역 중심 하나 (idx 별로 경도와 축에서 떨어진 각이 다르다. 보정이 크게 드러나는 위치들)</summary>
        public static Vector3 ZoneCenterFor(Planet planet, int idx)
        {
            float[] tilt = { 0f, 20f, -30f, 10f };
            Vector3 axis = planet.Axis;
            Vector3 perpendicular = Vector3.Cross(axis, Vector3.forward).normalized;
            perpendicular = Quaternion.AngleAxis(60f * idx, axis) * perpendicular;
            float t = tilt[idx % tilt.Length] * Mathf.Deg2Rad;
            return (perpendicular * Mathf.Cos(t) + axis * Mathf.Sin(t)).normalized;
        }
    }

    /// <summary>운석이 끝날 때마다(Meteor.Ended) 그때의 시뮬레이션 시계와 행성 누적 자전 각도를 같이 기록한다. using 으로 구독을 해제한다.</summary>
    public sealed class EndRecorder : IDisposable
    {
        public struct Record
        {
            public MeteorEnd End;
            public double Time;
            public double SpinDegrees;
        }

        readonly Planet planet;
        public readonly List<Record> Records = new List<Record>();

        public EndRecorder(Planet planet)
        {
            this.planet = planet;
            Meteor.Ended += OnEnd;
        }

        void OnEnd(MeteorEnd e)
        {
            Records.Add(new Record { End = e, Time = DropZoneTestUtil.Clock, SpinDegrees = planet.SpinDegrees });
        }

        public void Dispose()
        {
            Meteor.Ended -= OnEnd;
        }
    }
}
