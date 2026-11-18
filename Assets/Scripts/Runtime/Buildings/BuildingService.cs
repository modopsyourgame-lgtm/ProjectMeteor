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

        public ResourceCost CostOf(BuildingKind kind)
        {
            BuildConfig cfg = gm.Config.build;
            switch (kind)
            {
                case BuildingKind.Headquarters: return ResourceCost.Zero;
                case BuildingKind.Extractor: return ResourceCost.FromTotal(cfg.extractorCost, cfg.extractorWood);
                case BuildingKind.ExtractorTier2: return ResourceCost.FromTotal(cfg.extractorTier2Cost, cfg.extractorTier2Wood);
                case BuildingKind.ExtractorTier3: return ResourceCost.FromTotal(cfg.extractorTier3Cost, cfg.extractorTier3Wood);
                case BuildingKind.NukeSilo: return ResourceCost.FromTotal(gm.Config.nuke.buildCost, gm.Config.nuke.buildWood);
                case BuildingKind.Turret: return ResourceCost.FromTotal(cfg.turretCost, cfg.turretWood);
                case BuildingKind.MissileLauncher: return ResourceCost.FromTotal(cfg.missileLauncherCost, cfg.missileLauncherWood);
                case BuildingKind.Laser: return ResourceCost.FromTotal(cfg.laserCost, cfg.laserWood);
                case BuildingKind.ShieldGenerator: return ResourceCost.FromTotal(cfg.shieldGeneratorCost, cfg.shieldGeneratorWood);
                case BuildingKind.Radar: return ResourceCost.FromTotal(cfg.radarCost, cfg.radarWood);
                case BuildingKind.Pylon: return ResourceCost.FromTotal(cfg.pylonCost, cfg.pylonWood);
                case BuildingKind.LaunchPad: return ResourceCost.FromTotal(cfg.launchPadCost, cfg.launchPadWood);
                case BuildingKind.Transmitter: return ResourceCost.FromTotal(cfg.transmitterCost, cfg.transmitterWood);
                case BuildingKind.Receiver: return ResourceCost.FromTotal(cfg.receiverCost, cfg.receiverWood);
                case BuildingKind.WirePoleMk1: return ResourceCost.FromTotal(cfg.wirePoleMk1Cost, cfg.wirePoleMk1Wood);
                case BuildingKind.WirePoleMk2: return ResourceCost.FromTotal(cfg.wirePoleMk2Cost, cfg.wirePoleMk2Wood);
                case BuildingKind.WirePoleMk3: return ResourceCost.FromTotal(cfg.wirePoleMk3Cost, cfg.wirePoleMk3Wood);
                default: return ResourceCost.FromTotal(cfg.turretCost, cfg.turretWood);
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

        /// <summary>건물 종류의 점유 반경 (m, 설정 build.footprint). 추출기는 레벨과 무관하며 두 번째 인수는 호환용이다.</summary>
        public float FootprintOf(BuildingKind kind, int extractorLevel = 1)
        {
            return gm.Config.build.footprint.RadiusOf(kind, extractorLevel);
        }

        /// <summary>
        /// 같은 천체 위의 모든 기존 건물과 점유가 겹치지 않는가: 중심 거리가 (내 반경 + 그 건물의 반경 + 여백) 이상이어야 한다. 다른 천체의 건물은 보지 않는다.
        /// <paramref name="ignore"/> 는 검사에서 뺄 건물이다.
        /// </summary>
        public bool HasClearance(CelestialBody body, Vector3 point, float radius, Building ignore = null)
        {
            return Blocker(body, point, radius, ignore) == null && !ShipBlocks(body, point, radius) && !HostileBlocks(body, point, radius);
        }

        public bool HostileBlocks(CelestialBody body, Vector3 point, float radius)
        {
            if (body == null) return false;
            Vector3 direction = body.transform.InverseTransformPoint(point).normalized;
            float gap = gm.Config.build.footprint.gap;
            for (int i = 0; i < Nest.Active.Count; i++)
            {
                Nest nest = Nest.Active[i];
                if (nest != null && nest.IsAlive && nest.isActiveAndEnabled && nest.Body == body
                    && SurfaceNav.ArcDistance(direction, nest.LocalDirection, body.Radius) < BuildRules.RequiredDistance(radius, nest.FootprintRadius, gap)) return true;
            }
            for (int i = 0; i < InvasionShip.Active.Count; i++)
            {
                InvasionShip ship = InvasionShip.Active[i];
                if (ship != null && ship.IsAlive && ship.isActiveAndEnabled && (ship.IsGroundObstacle || ship.State == InvasionShipState.Descending) && ship.Body == body
                    && SurfaceNav.ArcDistance(direction, ship.LandingLocalDirection, body.Radius) < BuildRules.RequiredDistance(radius, ship.FootprintRadius, gap)) return true;
            }
            return false;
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
        /// 추출기는 같은 종류 안에서 모델과 점유가 바뀌지 않으므로 업그레이드 공간 검사를 하지 않는다.
        /// 기존 호출부 호환용이며 항상 null.
        /// </summary>
        public Building UpgradeBlocker(Extractor extractor)
        {
            return null;
        }

        /// <summary>판정이 Ok인 위치에 실제로 세운다. 자원을 지불하고 건물을 반환(실패 시 null).</summary>
        public Building Place(BuildingKind kind, Placement placement)
            => Place(kind, placement, out _);

        public Building Place(BuildingKind kind, Placement placement, out ResourceCost paid)
            => Place(kind, placement, out paid, false);

        internal Building PlaceSandbox(BuildingKind kind, Placement placement)
        {
            if (gm.Dev == null || !gm.Dev.Available || gm.State != GameState.Playing) return null;
            if (placement.Result == PlaceResult.NotEnoughResources) placement.Result = PlaceResult.Ok;
            return Place(kind, placement, out _, true);
        }

        Building Place(BuildingKind kind, Placement placement, out ResourceCost paid, bool free)
        {
            paid = default;
            if (!placement.IsValid || placement.Body == null || !BuildingRules.AllowedOn(kind, placement.Body) || !HasClearance(placement.Body, placement.Point, FootprintOf(kind, 1))) return null;
            GameObject prefab = PrefabOf(kind);
            if (prefab == null || (!free && !gm.Wallet.TrySpend(CostOf(kind), out paid))) return null;

            // 그 천체의 자식으로 두어 자전/공전을 따라 움직인다.
            GameObject go = Object.Instantiate(prefab, placement.Point, placement.Rotation, placement.Body.transform);
            go.name = prefab.name;
            Building built = go.GetComponent<Building>();
            if (built != null) built.InstallPaid = paid;   // 실제로 낸 비용 (F6 무료 건설은 0): 철거 환불의 기준 (7차 2단계)
            return built;
        }

        /// <summary>추출기를 제자리 업그레이드한다. 모델·객체·전선·위치·점유는 그대로다.</summary>
        public bool TryUpgrade(Extractor extractor, out string message)
        {
            message = string.Empty;
            if (extractor == null || extractor.IsDestroyed)
            {
                message = "업그레이드할 추출기가 없습니다";
                return false;
            }

            if (extractor.IsMaxLevel)
            {
                message = "이미 최대 레벨입니다";
                return false;
            }

            ResourceCost cost = extractor.NextUpgradeCost;
            if (!gm.Wallet.TrySpend(cost, out ResourceCost paid))
            {
                message = "자원이 부족합니다 (필요 " + cost + ")";
                return false;
            }

            extractor.UpgradeSpent += paid;   // 실제로 낸 비용만 환불 기준에 쌓는다 (F6 무료 업그레이드는 0) - 7차 2단계
            extractor.UpgradeLevel();
            message = extractor.DisplayName + " 업그레이드 (-" + cost + ")";
            return true;
        }

        /// <summary>기존 기준의 성분별 수리비를 구한 뒤 이행 배율로 총점·나무를 올림한다. 사용자 가격과 업그레이드 지출 처리 규칙은 유지한다.</summary>
        public ResourceCost RepairCostOf(Building b)
        {
            if (b == null || !b.IsAlive || !b.IsDamaged) return ResourceCost.Zero;
            ResourceCost basis = CostOf(b.Kind);
            if (b.Kind == BuildingKind.Headquarters)
            {
                HeadquartersConfig settings = gm.Config.headquarters;
                basis = ResourceCost.FromTotal(settings.repairReferenceCost, settings.repairReferenceWood);
            }
            int scale = 20;
            if (gm.Config.derivedPrices != null)
                gm.Config.derivedPrices.Resolve(b.Kind, basis, out basis, out scale);
            ResourceCost oldPayment = HealthMath.RepairCostForHealth(basis, b.HitPoints, b.MaxHitPoints, gm.Config.health.repairRatio);
            return PriceScaleMath.Scale(oldPayment, scale);
        }

        public bool TryRepair(Building b, out string message)
        {
            if (b == null || !b.IsAlive)
            {
                message = "수리할 건물이 없습니다";
                return false;
            }
            if (!b.IsDamaged)
            {
                message = "손상되지 않은 건물입니다";
                return false;
            }
            ResourceCost cost = RepairCostOf(b);
            if (!gm.Wallet.TrySpend(cost))
            {
                message = "자원이 부족합니다 (필요 " + cost + ")";
                return false;
            }
            b.RestoreHitPoints();
            message = b.DisplayName + " 수리 (-" + cost + ")";
            return true;
        }

        // ── 철거 (5차 1단계) ─────────────────────────────────────

        /// <summary>철거할 건물이 없을 때(null · 이미 사라짐)의 사유 문장</summary>
        public const string NothingToDemolishMessage = "철거할 건물이 없습니다";

        /// <summary>
        /// 이 건물을 플레이어가 철거할 수 있는가: 철거할 수 있으면 null, 아니면 사유 문장 (건물이 없거나 이미 사라졌거나 <see cref="Building.DemolishBlockReason"/> 이 있을 때).
        /// 사유는 상수 문자열이라 프레임마다 불러도 할당이 없다 (HUD 가 철거 안내를 보일지 정하는 데도 쓴다).
        /// </summary>
        public string CanDemolish(Building b)
        {
            if (b == null || b.IsDestroyed) return NothingToDemolishMessage;
            return b.DemolishBlockReason;
        }

        /// <summary>
        /// 이 건물을 철거했을 때 돌려받는 <b>건물 본체</b> 환불액: <c>round(실제로 낸 설치비 × demolish.refundRatio) + round(UpgradeSpent × demolish.upgradeRefundRatio)</c>.
        /// 설치비는 <see cref="Building.InstallPaid"/> (F6 무료 건설은 0, 지불 기록이 없는 건물은 <c>CostOf(종류)</c>)이고 업그레이드는 낸 비용을 쌓은 <see cref="Building.UpgradeSpent"/> 다.
        /// 손상과 상관없이 낸 비용만으로 정해진다 (전선 환불은 따로: 붙은 전선이 지불한 값을 그대로 돌려받는다 - <see cref="TryDemolish"/>).
        /// 반올림은 <see cref="Mathf.RoundToInt(float)"/> (가장 가까운 정수, 정확히 .5 는 짝수 쪽). 건물이 없으면 0.
        /// </summary>
        public ResourceCost RefundOf(Building b)
        {
            if (b == null) return ResourceCost.Zero;
            DemolishConfig demolish = gm.Config.demolish;
            // 회수 비율은 0~1 로 자른다: 에셋을 손으로 고쳐 1 을 넘기면 건설 -> 철거를 되풀이할 때마다 자원이 불어난다 (인스펙터의 Range 는 YAML 직접 수정을 막지 못한다). NaN 은 0.
            float installRatio = Mathf.Clamp01(demolish.refundRatio);
            float upgradeRatio = Mathf.Clamp01(demolish.upgradeRefundRatio);
            // 설치비 기준은 가격표가 아니라 실제로 낸 비용이다 (F6 무료 건설 = 0). 지불 기록이 없는 건물(시험이 직접 만든 것 등)만 가격표를 쓴다 - 7차 2단계
            ResourceCost install = (b.InstallPaid ?? CostOf(b.Kind)).ScaleRounded(installRatio).NonNegative();
            ResourceCost upgrades = b.UpgradeSpent.ScaleRounded(upgradeRatio).NonNegative();
            return install + upgrades;
        }

        /// <summary>
        /// 건물을 철거한다 (플레이어가 X 를 길게 눌러 끝낸 뒤 <see cref="PlayerInteractor"/> 가 부른다): 철거할 수 없으면(<see cref="CanDemolish"/>) 아무것도 바꾸지 않고 false, message 에 사유.
        /// 철거하면 붙은 전선을 모두 지우고 전선이 지불한 값을 돌려받고(기존 환불 통로 - <see cref="PowerNetwork.RemoveBuilding"/>) 건물 본체 환불(<see cref="RefundOf"/>)을 지갑에 더한 뒤,
        /// <b>합친 알림 한 문장</b> ("철거: 건물 +A, 전선 +B", 전선 환불이 없으면 "철거: 건물 +A")을 <b>마지막에</b> 띄운다 - 전선 환불 통로가 띄우는 "전선 환불 +N" 알림은 이 알림이 덮어쓴다 (알림은 한 칸, 마지막에 쓴 것이 남는다).
        /// 전선 환불액은 제거 전 링크의 지불액 합계다. 공간 밖 환불도 포함하므로 지갑 차이로 계산하지 않는다. 철거는 파괴(<see cref="GameStats.BuildingsDestroyed"/>)가 아니라 따로 센다 (<see cref="GameStats.BuildingsDemolished"/>).
        /// </summary>
        public bool TryDemolish(Building b, out string message)
        {
            string reason = CanDemolish(b);
            if (reason != null)
            {
                message = reason;
                return false;
            }

            ResourceCost bodyRefund = RefundOf(b); // 종류 · 업그레이드 비용은 Dismantle 전에 읽어 둔다
            CelestialBody body = b.Body;
            Vector3 point = b.transform.position;
            int wireRefund = 0;
            gm.LastWireRefundDropped = ResourceCost.Zero;
            var links = gm.Power.Links;
            for (int i = 0; i < links.Count; i++) if (links[i].Involves(b)) wireRefund += links[i].Cost;
            b.Dismantle();                         // 전선 제거 + 전선 환불(지갑에 더하고 "전선 환불 +N" 알림)
            CombatAudio.Demolish(point);           // 소리-2단계: 철거가 일어난 자리에서 한 번 (거절된 철거는 위에서 이미 돌아갔다)
            DeliveryResult delivered = gm.GiveOrDrop(bodyRefund, body, point);
            gm.Stats.BuildingsDemolished++;

            message = wireRefund > 0 ? "철거: 건물 +" + bodyRefund + ", 전선 +나무 " + wireRefund : "철거: 건물 +" + bodyRefund;
            // 가방이 가득 차 환불 일부가 바닥에 떨어지면 알린다 (7차 5단계, 6차 검사 L2). 이 알림이 전선 환불 알림을 덮어쓰므로 전선 쪽 몫도 함께 적는다.
            ResourceCost dropped = delivered.Dropped + gm.LastWireRefundDropped;
            if (!dropped.IsZero) message += " (가방이 가득 차 " + dropped + " 는 바닥에 떨어졌습니다)";
            gm.Toast(message);                     // 마지막에 쓴다: 위의 전선 환불 알림을 덮어쓴다
            return true;
        }
    }
}
