using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    public enum SandboxActor { Spider, Insect, Robot, Drone, InvasionShip, Nest, Hatchling, GiantSpider }
    public enum SandboxPlace { Aim, Ahead, Map }
    public enum SandboxSwitch { NativeSpawns, InvasionSpawns, MeteorEvents }
    public enum SandboxDefensePreset { None, OneTurret, Basic }

    /// <summary>소환 위치: 천체 + 그 천체 로컬 방향(위쪽) + 그 자리의 접선 방향(여러 개를 펼칠 때의 앞쪽).</summary>
    public readonly struct SandboxSpot
    {
        public readonly CelestialBody Body;
        public readonly Vector3 Up;
        public readonly Vector3 Heading;
        public SandboxSpot(CelestialBody body, Vector3 up, Vector3 heading) { Body = body; Up = up; Heading = heading; }
        public bool IsValid => Body != null;
    }

    /// <summary>소환 결과: 실제로 놓은 개수와 패널 상태줄에 보일 한 줄.</summary>
    public readonly struct SandboxResult
    {
        public readonly int Count;
        public readonly string Message;
        public SandboxResult(int count, string message) { Count = count; Message = message; }
        public bool Ok => Count > 0;
    }

    /// <summary>
    /// 9차 2단계 샌드박스(F7)의 소환 로직. 패널(<see cref="SandboxPanel"/>)이 부르고, 시험이 직접 부른다.
    /// 모든 진입점은 첫 줄에서 개발 도구 가용성(<c>gm.Dev.Available</c>: 출시 빌드 · 설정 끔 · 자동 측정 잠금이면 거부)을 확인한다.
    /// 소환물은 인스턴스의 <c>SandboxSpawned</c> 표식으로만 추적한다(정적 목록 없음: 시험 사이에 새지 않게).
    /// </summary>
    public sealed class SandboxSpawner
    {
        readonly GameManager gm;
        readonly List<PendingMeteor> pending = new List<PendingMeteor>();
        // 11차 난이도 봇의 OffsetHome과 연결 순서. 좌표는 본부 출구 쪽을 앞으로 한 지표 거리다.
        static readonly (BuildingKind kind, Vector2 meters, int wireFrom)[] DefenseLayout =
        {
            (BuildingKind.Extractor, new Vector2(-14, 18), -1),
            (BuildingKind.Turret, new Vector2(0, 25), -1),
            (BuildingKind.Turret, new Vector2(14, 18), -1),
            (BuildingKind.Radar, new Vector2(-14, -5), 0),
            (BuildingKind.MissileLauncher, new Vector2(14, 7), 0),
        };
        readonly Building[] presetBuildings = new Building[DefenseLayout.Length];
        int nestSerial;

        struct PendingMeteor
        {
            public MeteorSize Size; public float? Diameter, Seconds, HitPoints, DamageRadius; public SandboxSpot Spot;
        }

        public SandboxSpawner(GameManager owner) { gm = owner; }

        /// <summary>마지막 소환(큐 실행 포함)의 한 줄 결과. 패널이 상태줄에 보여 준다.</summary>
        public string LastMessage { get; private set; } = string.Empty;
        public int PendingMeteorCount => pending.Count;
        public bool Allowed => gm != null && gm.Dev != null && gm.Dev.Available;
        bool CanSpawn => Allowed && gm.State == GameState.Playing;

        public SandboxResult ApplyDefensePreset(SandboxDefensePreset preset)
        {
            if (!CanSpawn) return Report(0, "개발 도구를 쓸 수 없습니다");
            if ((uint)preset > (uint)SandboxDefensePreset.Basic) return Report(0, "알 수 없는 방어 배치입니다");
            int count = preset == SandboxDefensePreset.Basic ? DefenseLayout.Length : preset == SandboxDefensePreset.OneTurret ? 2 : 0;
            Headquarters hq = gm.Headquarters;
            if (count > 0 && (hq == null || !hq.IsAlive || hq.Body == null)) return Report(0, "살아 있는 본부가 없습니다");

            bool[] placed = new bool[count], linked = new bool[count];
            for (int i = 0; i < count; i++)
            {
                (BuildingKind kind, Vector2 meters, int _) = DefenseLayout[i];
                if (presetBuildings[i] != null && presetBuildings[i].IsAlive) continue;
                Placement placement = DefensePlacement(hq, kind, meters);
                presetBuildings[i] = gm.Buildings.PlaceSandbox(kind, placement);
                if (presetBuildings[i] == null)
                {
                    Rollback();
                    return Report(0, "본부 주변 프리셋 위치에 놓을 수 없습니다 (" + placement.Result + ")");
                }
                placed[i] = true;
            }
            for (int i = 0; i < count; i++)
            {
                Building hub = DefenseLayout[i].wireFrom < 0 ? hq : presetBuildings[DefenseLayout[i].wireFrom];
                WireCheck check = gm.Wiring.Check(hub, presetBuildings[i], out _, out _);
                if (check == WireCheck.Duplicate) continue;
                if ((check != WireCheck.Ok && check != WireCheck.Funds) || !gm.Power.Connect(hub, presetBuildings[i]))
                {
                    Rollback();
                    return Report(0, "프리셋 전선을 연결할 수 없습니다 (" + check + ")");
                }
                linked[i] = true;
            }
            for (int i = count; i < presetBuildings.Length; i++)
            {
                if (presetBuildings[i] != null) presetBuildings[i].Dismantle();
                presetBuildings[i] = null;
            }
            gm.Power.Refresh();
            return Report(count, count == 0 ? "샌드박스 방어 배치를 해제했습니다"
                : (preset == SandboxDefensePreset.Basic ? "기본 방어" : "포탑 1기") + " · 시설 " + count + "개와 전선 " + count + "개");

            void Rollback()
            {
                for (int i = 0; i < count; i++)
                {
                    if (!linked[i]) continue;
                    Building hub = DefenseLayout[i].wireFrom < 0 ? hq : presetBuildings[DefenseLayout[i].wireFrom];
                    gm.Power.Disconnect(hub, presetBuildings[i]);
                }
                for (int i = 0; i < count; i++)
                {
                    if (!placed[i]) continue;
                    presetBuildings[i].Dismantle();
                    presetBuildings[i] = null;
                }
            }
        }

        Placement DefensePlacement(Headquarters hq, BuildingKind kind, Vector2 meters)
        {
            CelestialBody body = hq.Body;
            Vector3 up = body.UpAt(hq.transform.position);
            Vector3 forward = SurfaceNav.TangentToward(up, up, hq.transform.forward);
            Vector3 tangent = Vector3.Cross(up, forward) * meters.x + forward * meters.y;
            Vector3 direction = Quaternion.AngleAxis(tangent.magnitude / body.Radius * Mathf.Rad2Deg, Vector3.Cross(up, tangent)) * up;
            Vector3 point = body.Center + direction * body.Radius;
            Vector3 aimHeading = SurfaceNav.TangentToward(gm.HeadquartersExitDirection(), direction, forward);
            return gm.Buildings.EvaluateAt(body, point, aimHeading, null, kind);
        }

        // ── 위치 ────────────────────────────────────────────────

        /// <summary>조준점(십자선이 가리키는 지표) 또는 내 앞 meters 미터의 지표.</summary>
        public bool TryResolveSpot(SandboxPlace place, float aheadMeters, out SandboxSpot spot, out string message)
        {
            spot = default; message = string.Empty;
            if (!CanSpawn) { message = "개발 도구를 쓸 수 없습니다"; return false; }
            if (gm.Player == null) { message = "플레이어가 없습니다"; return false; }
            if (place == SandboxPlace.Aim) return TryAimSpot(out spot, out message);
            if (place == SandboxPlace.Ahead) return TryAheadSpot(aheadMeters, out spot, out message);
            message = "지도에서 고른 위치는 지도 선택 결과로 받습니다";
            return false;
        }

        bool TryAimSpot(out SandboxSpot spot, out string message)
        {
            spot = default; message = string.Empty;
            Ray ray;
            Camera camera = gm.MainCamera;
            var rig = gm.Player.GetComponent<PlayerCameraRig>();
            if (gm.Ships != null && gm.Ships.IsPiloting && camera != null) ray = new Ray(camera.transform.position, camera.transform.forward);
            else if (rig != null) ray = rig.AimRay;
            else if (camera != null) ray = new Ray(camera.transform.position, camera.transform.forward);
            else { message = "카메라가 없습니다"; return false; }
            if (!CelestialBody.RaycastNearest(ray, out CelestialBody body, out float distance)) { message = "지표를 조준하세요"; return false; }
            Vector3 up = body.transform.InverseTransformPoint(ray.GetPoint(distance)).normalized;
            Vector3 forward = body.transform.InverseTransformDirection(ray.direction);
            spot = new SandboxSpot(body, up, SurfaceNav.TangentToward(up, up, forward));
            return true;
        }

        bool TryAheadSpot(float meters, out SandboxSpot spot, out string message)
        {
            spot = default; message = string.Empty;
            CelestialBody body = gm.Player.CurrentBody;
            if (body == null) { message = "탑승 중에는 '내 앞'을 쓸 수 없습니다"; return false; }
            Vector3 up = body.transform.InverseTransformPoint(gm.Player.transform.position).normalized;
            Vector3 heading = body.transform.InverseTransformDirection(gm.Player.transform.forward);
            heading = SurfaceNav.TangentToward(up, up, heading);
            Vector3 u = up, h = heading;
            SurfaceNav.Advance(ref u, ref h, Mathf.Clamp(meters, 0f, SandboxMath.MaxAheadMeters), body.Radius);
            spot = new SandboxSpot(body, u, h);
            return true;
        }

        /// <summary>지도에서 고른 점(천체 로컬 방향)을 소환 위치로 바꾼다.</summary>
        public SandboxSpot SpotFromMap(CelestialBody body, Vector3 localDirection)
        {
            Vector3 up = SurfaceNav.Unit(localDirection);
            return new SandboxSpot(body, up, SurfaceNav.TangentToward(up, up, Vector3.forward));
        }

        // spot 에서 (오른쪽 x, 앞 y) 미터만큼 떨어진 천체 로컬 방향
        static Vector3 Spread(SandboxSpot spot, Vector2 offset)
        {
            Vector3 up = spot.Up, heading = spot.Heading;
            float radius = spot.Body.Radius;
            if (offset.y != 0f) SurfaceNav.Advance(ref up, ref heading, offset.y, radius);
            if (offset.x != 0f)
            {
                Vector3 side = Vector3.Cross(up, heading).normalized;
                SurfaceNav.Advance(ref up, ref side, offset.x, radius);
            }
            return up;
        }

        // ── 적 · 우주선 · 둥지 ───────────────────────────────────

        public SandboxResult SpawnActors(SandboxActor actor, int count, SandboxSpot spot, float? hitPoints, float? damage)
        {
            if (!CanSpawn) return Report(0, "개발 도구를 쓸 수 없습니다");
            if (!spot.IsValid) return Report(0, "위치가 없습니다");
            count = Mathf.Clamp(count, 1, SandboxMath.MaxSpawnCount);
            switch (actor)
            {
                case SandboxActor.InvasionShip: return SpawnShips(count, spot, hitPoints, damage);
                case SandboxActor.Nest: return SpawnNests(count, spot, hitPoints);
                default: return SpawnEnemies(actor, count, spot, hitPoints, damage);
            }
        }

        static EnemyKind ToKind(SandboxActor actor)
        {
            switch (actor)
            {
                case SandboxActor.Spider: return EnemyKind.Spider;
                case SandboxActor.Insect: return EnemyKind.Insect;
                case SandboxActor.Robot: return EnemyKind.Robot;
                default: return EnemyKind.Drone;
            }
        }

        static NativeEnemyTier? TierOf(SandboxActor actor)
        {
            switch (actor)
            {
                case SandboxActor.Hatchling: return NativeEnemyTier.Hatchling;
                case SandboxActor.Spider: return NativeEnemyTier.Spider;
                case SandboxActor.Insect: return NativeEnemyTier.Insect;
                case SandboxActor.GiantSpider: return NativeEnemyTier.GiantSpider;
                default: return null;
            }
        }

        internal EnemyArchetypeConfig ActorSettings(SandboxActor actor)
        {
            NativeEnemyTier? tier = TierOf(actor);
            return tier.HasValue ? gm.Config.enemy.GetNative(tier.Value) : gm.Config.enemy.Get(ToKind(actor));
        }

        public static string Name(SandboxActor actor)
        {
            switch (actor)
            {
                case SandboxActor.Hatchling: return "1단계 새끼 거미";
                case SandboxActor.Spider: return "2단계 거미";
                case SandboxActor.Insect: return "3단계 곤충";
                case SandboxActor.GiantSpider: return "4단계 대형 거미";
                case SandboxActor.Robot: return "로봇";
                case SandboxActor.Drone: return "드론";
                case SandboxActor.InvasionShip: return "침공 우주선";
                default: return "둥지";
            }
        }

        SandboxResult SpawnEnemies(SandboxActor actor, int count, SandboxSpot spot, float? hitPoints, float? damage)
        {
            int made = 0;
            NativeEnemyTier? tier = TierOf(actor);
            for (int i = 0; i < count; i++)
            {
                Vector3 direction = Spread(spot, SandboxMath.SpreadOffset(i, SandboxMath.SpawnSpacingMeters));
                Enemy enemy = tier.HasValue ? Enemy.SpawnNative(gm, tier.Value, spot.Body, direction)
                    : Enemy.Spawn(gm, ToKind(actor), spot.Body, direction);
                if (enemy == null) break; // 활성 적 한도(enemy.maxActive) 또는 프리팹 없음
                enemy.ApplyOverrides(hitPoints, damage);
                enemy.SandboxSpawned = true;
                made++;
            }
            string name = Name(actor);
            if (made == 0) return Report(0, "더 놓을 수 없습니다 (활성 적 " + Enemy.Active.Count + " / 한도 " + gm.Config.enemy.maxActive + ")");
            if (made < count) return Report(made, name + " " + made + "마리만 놓았습니다 (활성 적 한도 " + gm.Config.enemy.maxActive + ")");
            return Report(made, name + " " + made + "마리를 놓았습니다");
        }

        SandboxResult SpawnShips(int count, SandboxSpot spot, float? hullPoints, float? troopDamage)
        {
            InvasionConfig cfg = gm.Config.invasion;
            // 소환 직후 이탈하지 않게 하강 중 매 스텝 하는 두 검사를 미리 한다 (착륙지가 막혀 있으면 병력 없이 떠난다)
            float footprint = Mathf.Max(0f, cfg.footprintRadius);
            float spacing = footprint * 2f + 2f;
            int robots = Math.Max(0, 2), drones = 1;
            int total = Math.Max(cfg.initialTroops, Math.Max(0, InvasionMath.TroopsAt(gm.PlayTime, cfg)));
            drones = cfg.droneEvery > 0 ? total / cfg.droneEvery : 0;
            robots = total - drones;
            int made = 0;
            string blocked = null;
            for (int i = 0; i < count; i++)
            {
                Vector3 direction = Spread(spot, SandboxMath.SpreadOffset(i, spacing));
                if (!InvasionDirector.LandingIsClear(spot.Body, direction, footprint)
                    || gm.Buildings.ShipBlocks(spot.Body, spot.Body.transform.TransformPoint(direction * spot.Body.Radius), footprint))
                { blocked = "착륙 지점이 막혀 있습니다"; continue; }
                InvasionShip ship = InvasionShip.Spawn(gm, spot.Body, direction, robots, drones);
                if (ship == null) { blocked = "침공 우주선 프리팹이 없습니다"; break; }
                ship.ApplyOverrides(hullPoints, troopDamage);
                ship.SandboxSpawned = true;
                made++;
            }
            if (made == 0) return Report(0, blocked ?? "놓지 못했습니다");
            string suffix = made < count ? " (" + (blocked ?? "일부 실패") + ")" : string.Empty;
            return Report(made, "침공 우주선 " + made + "척을 내려보냈습니다 (병력 로봇 " + robots + " + 드론 " + drones + ")" + suffix);
        }

        SandboxResult SpawnNests(int count, SandboxSpot spot, float? hitPoints)
        {
            if (!(spot.Body is Planet)) return Report(0, "둥지는 행성 위에만 놓을 수 있습니다");
            float spacing = Mathf.Max(0f, gm.Config.nest.footprintRadius) * 2f + 2f;
            int made = 0;
            for (int i = 0; i < count; i++)
            {
                Vector3 direction = Spread(spot, SandboxMath.SpreadOffset(i, spacing));
                Nest nest = Nest.Spawn(gm, spot.Body, direction, 1000000 + nestSerial++);
                if (nest == null) break;
                nest.ApplyOverrides(hitPoints);
                nest.SandboxSpawned = true;
                nest.Discover(); // 지도 · 나침반에 보이게 한다
                made++;
            }
            if (made == 0) return Report(0, "둥지를 놓지 못했습니다");
            return Report(made, "둥지 " + made + "개를 놓았습니다 (번식 없는 표적 둥지)");
        }

        // ── 운석 ────────────────────────────────────────────────

        /// <summary>
        /// 운석을 다음 LateUpdate 에서 만들도록 줄 세운다. UI 클릭(Update · 이벤트)에서 바로 만들면 그 프레임의 행성 자전이 낙하 보정에서 빠져
        /// 충돌점이 한 프레임 분(약 1.4m) 밀리므로 모든 Update 뒤에 만든다(웨이브와 같은 조건).
        /// </summary>
        public SandboxResult QueueMeteor(MeteorSize size, float? diameter, float? secondsToImpact, SandboxSpot spot, float? hitPoints, float? damageRadius)
        {
            if (!CanSpawn) return Report(0, "개발 도구를 쓸 수 없습니다");
            if (!spot.IsValid) return Report(0, "위치가 없습니다");
            if (!(spot.Body is Planet)) return Report(0, "운석은 행성에만 떨어집니다");
            pending.Add(new PendingMeteor { Size = size, Diameter = diameter, Seconds = secondsToImpact, Spot = spot, HitPoints = hitPoints, DamageRadius = damageRadius });
            return new SandboxResult(1, "운석을 준비했습니다");
        }

        /// <summary>줄 선 운석을 만든다 (SandboxPanel.LateUpdate 가 부른다).</summary>
        public void FlushQueued()
        {
            if (pending.Count == 0) return;
            var work = new List<PendingMeteor>(pending);
            pending.Clear();
            for (int i = 0; i < work.Count; i++)
            {
                PendingMeteor p = work[i];
                SpawnMeteorNow(p.Size, p.Diameter, p.Seconds, p.Spot, p.HitPoints, p.DamageRadius);
            }
        }

        /// <summary>
        /// 운석을 지금 만든다. 호출하는 쪽이 행성 자전(<c>planet.Rotate</c>) 뒤에 부르면 착탄 지점이 정확하다(시험이 쓴다).
        /// diameter 는 운석 지름(m, = 시각 지름 = 충돌 지름), secondsToImpact 가 있으면 그 시간에 땅에 닿도록 생성 고도와 낙하 속도를 정한다.
        /// </summary>
        public SandboxResult SpawnMeteorNow(MeteorSize size, float? diameter, float? secondsToImpact, SandboxSpot spot, float? hitPoints, float? damageRadius)
        {
            if (!CanSpawn) return Report(0, "개발 도구를 쓸 수 없습니다");
            if (!(spot.Body is Planet) || spot.Body != gm.Planet) return Report(0, "운석은 행성에만 떨어집니다");
            MeteorConfig custom = gm.Config.GetMeteor(size).Clone();
            if (diameter.HasValue) custom.visualRadius = Mathf.Clamp(diameter.Value, SandboxMath.MinMeteorDiameter, SandboxMath.MaxMeteorDiameter) * .5f;
            if (hitPoints.HasValue) custom.health = Mathf.Max(0.01f, hitPoints.Value);
            if (damageRadius.HasValue) custom.damageRadius = Mathf.Max(0f, damageRadius.Value);
            float altitude = gm.Config.wave.spawnAltitude;
            string timing = string.Empty;
            if (secondsToImpact.HasValue)
            {
                SandboxMath.MeteorLaunch plan = SandboxMath.PlanMeteorLaunch(secondsToImpact.Value, custom.visualRadius, custom.fallSpeed, altitude);
                altitude = plan.Altitude; custom.fallSpeed = plan.Speed;
                timing = " " + plan.Seconds.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "초 뒤 착탄(고도 "
                    + plan.Altitude.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "m, 속도 "
                    + plan.Speed.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "m/s" + (plan.Slowed ? ", 고도 상한 때문에 느리게" : string.Empty) + ")";
            }
            Meteor meteor = gm.Waves.SpawnMeteorToTarget(size, spot.Up, custom, altitude);
            if (meteor == null) return Report(0, "운석을 만들지 못했습니다");
            meteor.SandboxSpawned = true;
            string name = size == MeteorSize.Small ? "소형" : size == MeteorSize.Medium ? "중형" : "대형";
            return Report(1, name + " 운석(지름 " + (custom.visualRadius * 2f).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "m)을 떨어뜨립니다." + timing);
        }

        // ── 지우기 ──────────────────────────────────────────────

        /// <summary>샌드박스가 만든 적 · 둥지 · 우주선 · 운석(우주선이 내린 병력 포함)만 조용히 지운다(통계 · 보상 없음). 자연 생성분은 건드리지 않는다.</summary>
        public int ClearSpawned()
        {
            if (!Allowed) return 0;
            int cleared = 0;
            pending.Clear();
            foreach (Enemy enemy in new List<Enemy>(Enemy.Active)) if (enemy != null && enemy.SandboxSpawned) { enemy.Despawn(); cleared++; }
            foreach (Nest nest in new List<Nest>(Nest.Active)) if (nest != null && nest.SandboxSpawned) { nest.Despawn(); cleared++; }
            foreach (InvasionShip ship in new List<InvasionShip>(InvasionShip.Active)) if (ship != null && ship.SandboxSpawned) { ship.Despawn(); cleared++; }
            foreach (Meteor meteor in new List<Meteor>(Meteor.Active)) if (meteor != null && meteor.SandboxSpawned) { meteor.Discard(); cleared++; }
            Report(cleared, cleared > 0 ? "소환물 " + cleared + "개를 지웠습니다" : "지울 소환물이 없습니다");
            return cleared;
        }

        SandboxResult Report(int count, string message)
        {
            LastMessage = message;
            return new SandboxResult(count, message);
        }
    }
}
