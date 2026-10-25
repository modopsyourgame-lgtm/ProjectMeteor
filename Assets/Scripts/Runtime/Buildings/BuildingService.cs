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
                case BuildingKind.Turret: return cfg.turretCost;
                case BuildingKind.MissileLauncher: return cfg.missileLauncherCost;
                case BuildingKind.Laser: return cfg.laserCost;
                case BuildingKind.ShieldGenerator: return cfg.shieldGeneratorCost;
                case BuildingKind.Radar: return cfg.radarCost;
                case BuildingKind.Pylon: return cfg.pylonCost;
                case BuildingKind.LaunchPad: return cfg.launchPadCost;
                case BuildingKind.Transmitter: return cfg.transmitterCost;
                case BuildingKind.Receiver: return cfg.receiverCost;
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
            else if (!HasClearance(body, p.Point))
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

        /// <summary>점에서 가장 가까운 천체 위의 기존 시설과 최소 간격 이상 떨어져 있는가.</summary>
        public bool HasClearance(Vector3 point)
        {
            return HasClearance(CelestialBody.Nearest(point), point);
        }

        /// <summary>같은 천체 위의 모든 기존 시설과 최소 간격 이상 떨어져 있는가. (다른 천체의 시설은 보지 않는다)</summary>
        public bool HasClearance(CelestialBody body, Vector3 point)
        {
            float min = gm.Config.build.minSpacing;
            for (int i = 0; i < Building.All.Count; i++)
            {
                Building other = Building.All[i];
                if (other.Body != body) continue;
                if (!BuildRules.IsFarEnough(point, other.transform.position, min)) return false;
            }
            return true;
        }

        /// <summary>판정이 Ok인 위치에 실제로 세운다. 자원을 지불하고 건물을 반환(실패 시 null).</summary>
        public Building Place(BuildingKind kind, Placement placement)
        {
            if (!placement.IsValid || placement.Body == null || !BuildingRules.AllowedOn(kind, placement.Body) || !HasClearance(placement.Body, placement.Point)) return null;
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
