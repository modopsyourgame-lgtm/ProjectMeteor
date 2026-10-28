using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>Ok를 0번이 아닌 마지막에 둔 이유: 기본값(default) Placement가 "유효"로 보이지 않게 하려는 것.</summary>
    public enum PlaceResult
    {
        NoSurface,
        NoPrefab,
        TooFar,
        TooClose,
        NotEnoughResources,
        /// <summary>이 천체에는 지을 수 없는 건물이다 (<see cref="BuildingRules.AllowedOn"/> 이 막을 때. 2차 8단계에는 소행성에 발사대만 허용했고 9단계부터 모든 천체에 모든 건물을 허용해 지금 규칙으로는 나오지 않는다)</summary>
        NotAllowedOnBody,
        Ok,
    }

    /// <summary>배치 판정 결과. 미리보기 색과 안내 문구가 이걸 쓴다.</summary>
    public struct Placement
    {
        public PlaceResult Result;
        public Vector3 Point;
        public Vector3 Normal;
        public Quaternion Rotation;
        /// <summary>이 위치가 속한 천체. 건물은 이 천체의 자식으로 세워진다.</summary>
        public CelestialBody Body;

        public bool IsValid => Result == PlaceResult.Ok;
    }

    /// <summary>건설·업그레이드·배선 규칙. 입력/UI와 분리해 두어 테스트에서 직접 호출한다.</summary>
    public sealed class BuildingService
    {
        readonly GameManager gm;

        public BuildingService(GameManager manager)
        {
            gm = manager;
        }

        public int CostOf(BuildingKind kind)
        {
            BuildConfig cfg = gm.Config.build;
            switch (kind)
            {
                case BuildingKind.Extractor: return cfg.extractorCost;
                case BuildingKind.NukeSilo: return gm.Config.nuke.buildCost;
                case BuildingKind.Turret: return cfg.turretCost;
                case BuildingKind.MissileLauncher: return cfg.missileLauncherCost;
                case BuildingKind.Laser: return cfg.laserCost;
                case BuildingKind.ShieldGenerator: return cfg.shieldGeneratorCost;
                case BuildingKind.Radar: return cfg.radarCost;
                case BuildingKind.Pylon: return cfg.pylonCost;
                case BuildingKind.LaunchPad: return cfg.launchPadCost;
                case BuildingKind.Transmitter: return cfg.transmitterCost;
                case BuildingKind.Receiver: return cfg.receiverCost;
                case BuildingKind.WirePoleMk1: return cfg.wirePoleMk1Cost;
                case BuildingKind.WirePoleMk2: return cfg.wirePoleMk2Cost;
                case BuildingKind.WirePoleMk3: return cfg.wirePoleMk3Cost;
                default: return cfg.turretCost;
            }
        }

        public GameObject PrefabOf(BuildingKind kind)
        {
            if (gm.Catalog == null) return null;
            return gm.Catalog.GetBuildingPrefab(kind, 1);
        }

        /// <summary>조준 광선이 모든 천체와 만나는 교점 중 가장 가까운 지점에 대한 배치 판정.</summary>
        public Placement Evaluate(Ray aim, Vector3? playerPosition, Vector3 forwardHint, BuildingKind kind)
        {
            if (!CelestialBody.RaycastNearest(aim, out CelestialBody body, out float t))
            {
                return new Placement { Result = PlaceResult.NoSurface, Rotation = Quaternion.identity };
            }
            return EvaluateAt(body, aim.GetPoint(t), forwardHint, playerPosition, kind);
        }

        /// <summary>지표의 한 점에 대한 배치 판정. 점에서 가장 가까운 천체의 지표로 자동 보정된다.</summary>
        public Placement EvaluateAt(Vector3 point, Vector3 forwardHint, Vector3? playerPosition, BuildingKind kind)
        {
            CelestialBody body = CelestialBody.Nearest(point);
            if (body == null) return new Placement { Result = PlaceResult.NoSurface, Rotation = Quaternion.identity };
            return EvaluateAt(body, point, forwardHint, playerPosition, kind);
        }

        /// <summary>지정한 천체의 지표 한 점에 대한 배치 판정. 점은 자동으로 정확한 지표로 보정된다.</summary>
        public Placement EvaluateAt(CelestialBody body, Vector3 point, Vector3 forwardHint, Vector3? playerPosition, BuildingKind kind)
        {
            Vector3 normal = body.UpAt(point);
            var p = new Placement
            {
                Point = body.SurfacePointBelow(point),
                Normal = normal,
                Rotation = SphereMath.SurfaceRotation(normal, forwardHint),
                Body = body,
            };

            BuildConfig cfg = gm.Config.build;
            if (PrefabOf(kind) == null)
            {
                p.Result = PlaceResult.NoPrefab;
            }
            else if (!BuildingRules.AllowedOn(kind, body))
            {
                p.Result = PlaceResult.NotAllowedOnBody; // 천체 종류별 허용 규칙은 BuildingRules 한 곳 (9단계부터는 모든 천체에 모든 건물)
            }
            else if (playerPosition.HasValue && Vector3.Distance(playerPosition.Value, p.Point) > cfg.buildRange)
            {
                p.Result = PlaceResult.TooFar;
            }
            else if (!HasClearance(body, p.Point, cfg.footprint.RadiusOf(kind, 1)))
            {
                p.Result = PlaceResult.TooClose;
            }
            else if (!gm.Wallet.CanAfford(CostOf(kind)))
            {
                p.Result = PlaceResult.NotEnoughResources;
            }
            else
            {
                p.Result = PlaceResult.Ok;
            }
            return p;
        }

        /// <summary>건물 종류(와 추출기 레벨)의 점유 반경 (m, 설정 build.footprint)</summary>
        public float FootprintOf(BuildingKind kind, int extractorLevel = 1)
        {
            return gm.Config.build.footprint.RadiusOf(kind, extractorLevel);
        }

        /// <summary>
        /// 같은 천체 위의 모든 기존 건물과 점유가 겹치지 않는가: 중심 거리가 (내 반경 + 그 건물의 반경 + 여백) 이상이어야 한다. 다른 천체의 건물은 보지 않는다.
        /// <paramref name="ignore"/> 는 검사에서 뺄 건물이다 (업그레이드할 자기 자신).
        /// </summary>
        public bool HasClearance(CelestialBody body, Vector3 point, float radius, Building ignore = null)
        {
            return Blocker(body, point, radius, ignore) == null && !ShipBlocks(body, point, radius);
        }

        /// <summary>
        /// 그 천체 위에 <b>착륙해 있는</b> 우주선(점유 반경 <c>spaceship.footprintRadius</c>)이 새 건물 자리를 막는가 (3차 2단계): 중심 거리가 (내 반경 + 우주선 반경 + 여백) 이상이어야 한다.
        /// 날고 있는 우주선은 건물과 충돌하지도 자리를 막지도 않는다. 건조소 갑판 가운데에 앉은 우주선(반경 8.7m)은 건조소 점유(10.7m)보다 작아 건조소 옆에서는 새로 막는 것이 없다.
        /// </summary>
        public bool ShipBlocks(CelestialBody body, Vector3 point, float radius)
        {
            Spaceship ship = gm.Ships != null ? gm.Ships.Ship : null;
            if (ship == null || !ship.IsLanded || ship.LandedBody != body) return false;
            float required = BuildRules.RequiredDistance(radius, gm.Config.spaceship.footprintRadius, gm.Config.build.footprint.gap);
            return !BuildRules.IsFarEnough(point, ship.transform.position, required);
        }

        /// <summary>점유가 겹치는 기존 건물 중 가장 가까운 것 (없으면 null). 같은 천체 위의 건물만 본다.</summary>
        public Building Blocker(CelestialBody body, Vector3 point, float radius, Building ignore = null)
        {
            float gap = gm.Config.build.footprint.gap;
            Building nearest = null;
            float nearestSqr = float.MaxValue;
            for (int i = 0; i < Building.All.Count; i++)
            {
                Building other = Building.All[i];
                if (other == ignore || other.Body != body) continue;
                float required = BuildRules.RequiredDistance(radius, other.FootprintRadius, gap);
                if (BuildRules.IsFarEnough(point, other.transform.position, required)) continue;
                float sqr = (point - other.transform.position).sqrMagnitude;
                if (sqr < nearestSqr)
                {
                    nearestSqr = sqr;
                    nearest = other;
                }
            }
            return nearest;
        }

        /// <summary>
        /// 추출기를 다음 레벨로 올리면 (다음 레벨 모델은 바닥이 더 넓다) 점유가 겹치는 이웃 건물. 없으면 null (올릴 공간이 있다).
        /// 이미 최대 레벨이면 null.
        /// </summary>
        public Building UpgradeBlocker(Extractor extractor)
        {
            if (extractor == null || extractor.IsDestroyed || extractor.IsMaxLevel) return null;
            float next = FootprintOf(BuildingKind.Extractor, extractor.Level + 1);
            return Blocker(extractor.Body, extractor.transform.position, next, extractor);
        }

        /// <summary>판정이 Ok인 위치에 실제로 세운다. 자원을 지불하고 건물을 반환(실패 시 null).</summary>
        public Building Place(BuildingKind kind, Placement placement)
        {
            if (!placement.IsValid || placement.Body == null || !BuildingRules.AllowedOn(kind, placement.Body) || !HasClearance(placement.Body, placement.Point, FootprintOf(kind, 1))) return null;
            GameObject prefab = PrefabOf(kind);
            if (prefab == null || !gm.Wallet.TrySpend(CostOf(kind))) return null;

            // 그 천체의 자식으로 두어 자전/공전을 따라 움직인다.
            GameObject go = Object.Instantiate(prefab, placement.Point, placement.Rotation, placement.Body.transform);
            go.name = prefab.name;
            return go.GetComponent<Building>();
        }

        /// <summary>추출기를 다음 레벨 프리팹으로 교체한다. 전선은 새 시설로 옮겨진다.</summary>
        public bool TryUpgrade(Extractor extractor, out string message)
        {
            message = string.Empty;
            if (extractor == null || extractor.IsDestroyed)
            {
                message = "업그레이드할 추출기가 없습니다";
                return false;
            }

            EnergyConfig energy = gm.Config.energy;
            if (extractor.Level >= energy.maxLevel)
            {
                message = "이미 최대 레벨입니다";
                return false;
            }

            PrefabCatalog catalog = gm.Catalog;
            if (catalog == null || catalog.extractorLevelPrefabs == null || catalog.extractorLevelPrefabs.Length < extractor.Level + 1
                || catalog.GetExtractorPrefab(extractor.Level + 1) == null)
            {
                message = "다음 레벨 프리팹이 없습니다";
                return false;
            }

            // 다음 레벨 모델은 바닥이 더 넓다: 점유가 이웃 건물과 겹치면 올리지 않는다 (자원도 쓰지 않는다)
            Building blocker = UpgradeBlocker(extractor);
            if (blocker != null)
            {
                message = "공간 부족 (Lv." + (extractor.Level + 1) + " 점유 반경 " + FootprintOf(BuildingKind.Extractor, extractor.Level + 1).ToString("F1") + "m 가 " + blocker.DisplayName + " 와 겹칩니다)";
                return false;
            }

            int cost = extractor.NextUpgradeCost;
            if (!gm.Wallet.TrySpend(cost))
            {
                message = "자원이 부족합니다 (필요 " + cost + ")";
                return false;
            }

            Transform old = extractor.transform;
            GameObject prefab = catalog.GetExtractorPrefab(extractor.Level + 1);
            GameObject go = Object.Instantiate(prefab, old.position, old.rotation, old.parent);
            go.name = prefab.name;
            var next = go.GetComponent<Extractor>();
            gm.Power.Replace(extractor, next);
            extractor.Dismantle();
            message = "추출기 Lv." + next.Level + " 업그레이드 (-" + cost + ")";
            return true;
        }
    }
}
