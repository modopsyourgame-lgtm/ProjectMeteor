// Controlled placement census; does not change the saved production defaults or claim enemy arrival.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// Placement census only: actual Game, actual ResourceField/Navigation and EnemyDirector.Free.
    /// No Enemy is spawned or moved. This is not a difficulty-goal or natural-game success test.
    /// </summary>
    public sealed class Phase6NestCountCensusPlayTests
    {
        const int RequestedCount = 1000;
        const double ArrivalRadius = 50, WindowBegin = 180, WindowEnd = 300;
        // Independent double measurement allowance for stored float unit directions, not a production collision change.
        const double MeasurementMillimetre = .001;
        static readonly int[] Delays = { 0, 1, 5, 30 };
        static readonly int[] Groups = { 2, 3 };
        static readonly FieldInfo ConfigField = typeof(GameManager).GetField("config", BindingFlags.Instance | BindingFlags.NonPublic);
        readonly List<GameConfig> clones = new List<GameConfig>();
        readonly List<ChunkId> cells = new List<ChunkId>();
        readonly List<ResourceNode> nodes = new List<ResourceNode>();
        GameManager gm;
        GameConfig assetConfig;
        string originalConfigJson, originalAssetHash, assetPath, directory;
        float oldScale, oldCapture;
        IInputSource oldInput;
        bool saved;
        double frozenTime;
        Vector3 hqDirection;
        Quaternion planetRotation;
        Vector3 planetPosition;
        ResourceCost wallet;
        string stats;
        int inventoryVersion, enemyCount, debrisCount;

        [Serializable]
        sealed class NestRow
        {
            public int id, minimumCount, rawHashAttempt;
            public float x, y, z;
            public double hqMetres, hq50LowerDelay0, hq50LowerDelay1, hq50LowerDelay5, hq50LowerDelay30;
            public Vector3 Direction => new Vector3(x, y, z);
        }
        [Serializable]
        sealed class WindowRow
        {
            public int firstDelay, minimumCount = -1, stableId = -1, rawHashAttempt = -1;
            public double nestDistance = -1, optimisticHq50Seconds = -1;
            public int group2FirstMemberCap = -1, group2FullGroupCap = -1, group3FirstMemberCap = -1, group3FullGroupCap = -1;
        }
        [Serializable]
        sealed class Report
        {
            public string kind = "placement_counterfactual_only_not_gameplay_success";
            public string capAssumption = "No prior actors; every predecessor group spawns fully at the shared first deadline. Both native and global caps must have these slots. Free-ring failures/deaths may lower actual use; no Actor spawn was simulated.";
            public string geometricAssumption = "Optimistic best spawn-ring direction, direct surface arc to HQ50 at groundSpeed, no obstacle/detour/target switch/step quantization. Not actual arrival.";
            public double gameTime, planetRadius, groundSpeed, spawnRing, minimumHqDistance, minimumSpacing, actualFirstDelay;
            public int seed, placementAttempts, originalCount, requestedCount, actualCount, originalNearestId, expandedNearestId;
            public double originalNearestMetres, expandedNearestMetres, theoreticalCurrentDelayFloorSeconds, actualMinPairSpacing;
            public bool originalPrefixExact, freshRepeatExact, resourcesEnabled, noActorsOrRewards;
            public int coveredResourceCells, beforeAvailableNodes, afterAvailableNodes, removedAvailableNodes, changedObstacleVersionCells;
            public int removedWoodPotential, removedOrePotential;
            public WindowRow[] windows;
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            try { yield return GameSceneDecor.UnloadGameScene(); }
            finally
            {
                try
                {
                    foreach (GameConfig clone in clones) if (clone != null) Object.DestroyImmediate(clone);
                    clones.Clear();
                    if (assetConfig != null) Assert.AreEqual(originalConfigJson, JsonUtility.ToJson(assetConfig), "persistent config object untouched");
                    if (!string.IsNullOrEmpty(assetPath)) Assert.AreEqual(originalAssetHash, FileHash(assetPath), "persistent config file untouched");
                }
                finally { if (saved) { Time.timeScale = oldScale; Time.captureDeltaTime = oldCapture; GameInput.Source = oldInput; } }
            }
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator CensusOnly_IncreasingNestCountUsesActualPlacementAndPreservesConfiguredPrefix()
        {
#if UNITY_EDITOR
            oldScale = Time.timeScale; oldCapture = Time.captureDeltaTime; oldInput = GameInput.Source; saved = true;
            // Freeze before GM.Awake/Configure. No game time, first deadline or actor movement can occur during setup.
            Time.timeScale = 0; Time.captureDeltaTime = 0;
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                GameSceneDecor.GameScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            gm = GameManager.Instance; Assert.IsNotNull(gm); Time.timeScale = 0;
            GameInput.Source = new FakeInput(); gm.Dev.LockForAutomation();
            Assert.IsFalse(gm.Dev.FlightEnabled); Assert.IsFalse(gm.Dev.InfiniteResourcesEnabled);
            Assert.IsNotNull(gm.Headquarters); Assert.IsTrue(gm.Headquarters.IsAlive); Assert.IsNotNull(gm.Player);
            Assert.IsNotNull(gm.Resources); Assert.IsTrue(gm.Resources.isActiveAndEnabled); Assert.IsTrue(gm.Config.resources.enabled);
            Assert.IsNotNull(gm.Navigation); Assert.IsNotNull(gm.Enemies); Assert.IsTrue(gm.Enemies.isActiveAndEnabled);
            Assert.IsTrue(gm.Enemies.Running); Assert.IsTrue(gm.Invasions.Running); Assert.IsTrue(gm.Waves.Running);
            Assert.AreEqual(0, gm.PlayTime); Assert.AreEqual(0, gm.Enemies.ElapsedSeconds); Assert.AreEqual(0, gm.Enemies.SpawnedCount);
            Assert.Less(gm.PlayTime, gm.Config.nest.firstSpawnDelay);
            Assert.GreaterOrEqual(gm.Config.nest.count, 24, "retain at least the original S5 population of nests in this census");
            Assert.AreEqual(1200f, gm.Config.nest.minHeadquartersDistance); Assert.AreEqual(500f, gm.Config.nest.minSpacing);
            Assert.AreEqual(20261031, gm.Config.nest.seed); Assert.AreEqual(4f, gm.Config.nav.groundSpeed);
            assetConfig = gm.Config; originalConfigJson = JsonUtility.ToJson(assetConfig);
            assetPath = UnityEditor.AssetDatabase.GetAssetPath(assetConfig); Assert.IsNotEmpty(assetPath);
            originalAssetHash = FileHash(assetPath); Assert.IsNotNull(ConfigField);
            frozenTime = gm.PlayTime; planetPosition = gm.Planet.transform.position; planetRotation = gm.Planet.transform.rotation;
            hqDirection = gm.Planet.transform.InverseTransformPoint(gm.Headquarters.transform.position).normalized;
            wallet = gm.Wallet.Balance; inventoryVersion = gm.Inventory.Version; stats = JsonUtility.ToJson(gm.Stats);
            enemyCount = Enemy.Active.Count; debrisCount = Debris.All.Count;
            Assert.AreEqual(0, enemyCount); Assert.AreEqual(0, InvasionShip.Active.Count);
            directory = Environment.GetEnvironmentVariable("METEOR_SHOT_DIR");
            if (string.IsNullOrEmpty(directory)) directory = Path.GetFullPath("TestResults/p6s6_nest_count_census");
            Directory.CreateDirectory(directory);

            // 7차 3단계: 기본 배치는 거리 고리로 바뀌었다. 이 센서스는 옛 흩뿌림 배치 알고리듬(rings 비움 · count 317)의 센서스이므로
            // 먼저 그 설정의 복사본으로 다시 배치해 예전과 같은 '설정된 앞부분'에서 시작한다. 기본 고리 배치는 Phase7NestRingPlayTests 가 본다.
            DespawnNests(); UseFreshResourceConfiguration(assetConfig.nest.count); gm.Enemies.Configure(gm);
            NestRow[] original = ReadNests(); Assert.AreEqual(gm.Config.nest.count, original.Length); AssertUnchangedWorld();
            SaveRows("configured_prefix", original); int originalNearest = Nearest(original);
            CensusLog("[P6S6CENSUS] configured prefix nearest stableId=" + original[originalNearest].id + " HQm=" + F(original[originalNearest].hqMetres));

            // Despawn is reward-free, but it does NOT undo ResourceField.ClearDisc.
            // Explicit resources deep-copy makes Configure take the real reset branch rather than same-reference early return.
            DespawnNests(); UseFreshResourceConfiguration(RequestedCount);
            long queriesBefore = gm.Navigation.QueryCount;
            gm.Enemies.Configure(gm);
            Assert.Greater(gm.Navigation.QueryCount, queriesBefore, "actual EnemyDirector.Free used actual Navigation/ResourceField");
            NestRow[] expanded = ReadNests(); Assert.GreaterOrEqual(expanded.Length, original.Length); Assert.LessOrEqual(expanded.Length, RequestedCount);
            AssertSamePrefix(original, expanded); double minSpacing = AssertPlacement(expanded);
            SaveRows("fresh_count1000", expanded); AssertUnchangedWorld();

            // A second genuinely initial ResourceField, not a rerun over old permanent clears.
            // Capture resource availability before actual Nest.Configure/ClearDisc, then call the actual director again.
            DespawnNests(); UseFreshResourceConfiguration(0); gm.Enemies.Configure(gm); Assert.AreEqual(0, gm.Enemies.NestCount);
            HashSet<ChunkId> coverage = ResourceCoverage(expanded);
            Dictionary<ResourceNodeId, ResourceNode> before = AvailableIn(coverage);
            var beforeVersions = new Dictionary<ChunkId, int>();
            foreach (ChunkId cell in coverage) beforeVersions.Add(cell, gm.Resources.GetObstacleVersion(gm.Planet, cell));
            gm.Config.nest.count = RequestedCount; // the only treatment value; all other serialized values are identical.
            AssertOnlyCountChanged(gm.Config, RequestedCount);
            gm.Enemies.Configure(gm);
            NestRow[] repeated = ReadNests(); AssertSamePrefix(expanded, repeated); Assert.AreEqual(expanded.Length, repeated.Length);
            AssertSamePrefix(original, repeated); AssertPlacement(repeated); AssertUnchangedWorld();
            Dictionary<ResourceNodeId, ResourceNode> after = AvailableIn(coverage);
            int removed = 0, removedWood = 0, removedOre = 0, changedVersions = 0;
            var resourceRows = new StringBuilder("cell,slot,kind,reserve_before,reserve_after,nearest_nest_id,nearest_nest_m,declared_clear_sum_m\n");
            foreach (var item in after) Assert.IsTrue(before.ContainsKey(item.Key), "no newly available resource appeared at frozen time");
            foreach (var item in before)
            {
                if (after.ContainsKey(item.Key)) continue;
                ResourceNode node = item.Value; removed++;
                int nearest = NearestTo(repeated, node.LocalDirection); double distance = Distance(node.LocalDirection, repeated[nearest].Direction);
                double clear = gm.Config.nest.footprintRadius + node.Radius;
                Assert.LessOrEqual(distance, clear + MeasurementMillimetre, "resource removal is confined to a real Nest ClearDisc");
                int reserve = node.Kind == ResourceKind.Wood ? gm.Config.resources.treeYield : gm.Config.resources.oreReserve;
                if (node.Kind == ResourceKind.Wood) removedWood += reserve; else removedOre += reserve;
                resourceRows.Append(node.Id.Cell).Append(',').Append(node.Id.Slot).Append(',').Append(node.Kind).Append(',')
                    .Append(reserve).Append(",0,").Append(repeated[nearest].id).Append(',').Append(F(distance)).Append(',').Append(F(clear)).AppendLine();
            }
            foreach (ChunkId cell in coverage) if (beforeVersions[cell] != gm.Resources.GetObstacleVersion(gm.Planet, cell)) changedVersions++;
            Assert.Greater(changedVersions, 0, "actual Nest.ClearDisc changes availability-version history even if it removes no node");
            File.WriteAllText(Path.Combine(directory, "p6s6_nest_census_resource_diff.csv"), resourceRows.ToString());
            SaveRows("fresh_repeat1000", repeated);

            int expandedNearest = Nearest(expanded);
            var report = new Report {
                gameTime = frozenTime, planetRadius = gm.Planet.Radius, groundSpeed = gm.Config.nav.groundSpeed,
                spawnRing = gm.Config.nest.spawnRing, minimumHqDistance = gm.Config.nest.minHeadquartersDistance,
                minimumSpacing = gm.Config.nest.minSpacing, actualFirstDelay = gm.Config.nest.firstSpawnDelay,
                seed = gm.Config.nest.seed, placementAttempts = gm.Config.nest.placementAttempts,
                originalCount = original.Length, requestedCount = RequestedCount, actualCount = expanded.Length,
                originalNearestId = original[originalNearest].id, originalNearestMetres = original[originalNearest].hqMetres,
                expandedNearestId = expanded[expandedNearest].id, expandedNearestMetres = expanded[expandedNearest].hqMetres,
                theoreticalCurrentDelayFloorSeconds = LowerBound(gm.Config.nest.minHeadquartersDistance, gm.Config.nest.firstSpawnDelay),
                actualMinPairSpacing = minSpacing, originalPrefixExact = true, freshRepeatExact = true,
                resourcesEnabled = gm.Resources.isActiveAndEnabled && gm.Config.resources.enabled, noActorsOrRewards = true,
                coveredResourceCells = coverage.Count, beforeAvailableNodes = before.Count, afterAvailableNodes = after.Count,
                removedAvailableNodes = removed, removedWoodPotential = removedWood, removedOrePotential = removedOre,
                changedObstacleVersionCells = changedVersions, windows = Windows(expanded)
            };
            File.WriteAllText(Path.Combine(directory, "p6s6_nest_count_census.json"), JsonUtility.ToJson(report, true));
            SaveCapRows(report.windows);
            CensusLog("[P6S6CENSUS] " + JsonUtility.ToJson(report));
            AssertUnchangedWorld(); LogAssert.NoUnexpectedReceived();
#else
            Assert.Fail("Actual Game placement census requires the Editor runner."); yield break;
#endif
        }

        void UseFreshResourceConfiguration(int count)
        {
            GameConfig clone = Object.Instantiate(assetConfig); clone.name = assetConfig.name; clones.Add(clone);
            clone.nest.rings = new NestRingConfig[0];   // 옛 흩뿌림 배치
            // Explicit independent nested clone, even if Unity Object.Instantiate already copied this serializable value.
            clone.resources = JsonUtility.FromJson<ResourceConfig>(JsonUtility.ToJson(assetConfig.resources));
            Assert.AreNotSame(assetConfig.resources, clone.resources); Assert.AreNotSame(gm.Config.resources, clone.resources);
            clone.nest.count = count; AssertOnlyCountChanged(clone, count);
            ConfigField.SetValue(gm, clone); gm.Resources.Configure(gm);
            Assert.AreSame(clone, gm.Config); Assert.IsTrue(gm.Resources.isActiveAndEnabled); Assert.IsTrue(clone.resources.enabled);
            AssertUnchangedWorld();
        }
        void AssertOnlyCountChanged(GameConfig config, int count)
        {
            int savedCount = config.nest.count; NestRingConfig[] savedRings = config.nest.rings;
            try { config.nest.count = assetConfig.nest.count; config.nest.rings = assetConfig.nest.rings; Assert.AreEqual(originalConfigJson, JsonUtility.ToJson(config)); }
            finally { config.nest.count = savedCount; config.nest.rings = savedRings; }
            Assert.AreEqual(count, config.nest.count);
        }
        void DespawnNests()
        {
            for (int i = Nest.Active.Count - 1; i >= 0; i--)
            {
                Nest nest = Nest.Active[i]; Assert.AreSame(gm.Planet, nest.Body); nest.Despawn();
            }
            Assert.AreEqual(0, Nest.Active.Count); AssertUnchangedWorld();
        }
        NestRow[] ReadNests()
        {
            var list = new List<NestRow>();
            foreach (Nest nest in Nest.Active)
            {
                Assert.IsNotNull(nest); Assert.AreSame(gm.Planet, nest.Body); Assert.IsTrue(nest.IsPresent);
                Vector3 d = nest.LocalDirection; double distance = Distance(hqDirection, d);
                list.Add(new NestRow { id = nest.StableId, minimumCount = nest.StableId + 1, rawHashAttempt = FindRawAttempt(d),
                    x = d.x, y = d.y, z = d.z, hqMetres = distance,
                    hq50LowerDelay0 = LowerBound(distance, 0), hq50LowerDelay1 = LowerBound(distance, 1),
                    hq50LowerDelay5 = LowerBound(distance, 5), hq50LowerDelay30 = LowerBound(distance, 30) });
            }
            list.Sort((a, b) => a.id.CompareTo(b.id));
            for (int i = 0; i < list.Count; i++) Assert.AreEqual(i, list[i].id);
            Assert.AreEqual(list.Count, gm.Enemies.NestCount); return list.ToArray();
        }
        // Annotation only: not used for selection, Free, or placement. The actual director produced every logged Nest.
        int FindRawAttempt(Vector3 actual)
        {
            for (int attempt = 0; attempt < gm.Config.nest.placementAttempts; attempt++)
            {
                float y = WorldHash.To01(WorldHash.Hash(gm.Config.nest.seed, attempt, 0)) * 2 - 1;
                double angle = WorldHash.To01(WorldHash.Hash(gm.Config.nest.seed, attempt, 1)) * Math.PI * 2;
                double radial = Math.Sqrt(Math.Max(0, 1 - y * (double)y));
                Vector3 raw = new Vector3((float)(radial * Math.Cos(angle)), y, (float)(radial * Math.Sin(angle)));
                Vector3 candidate = DVec3.From(raw).Normalized.ToVector3();
                candidate = DVec3.From(candidate).Normalized.ToVector3(); // Nest.Configure's same normalization; annotation only.
                if (candidate.Equals(actual)) return attempt;
            }
            Assert.Fail("actual accepted direction not mapped to any raw hash attempt"); return -1;
        }
        void AssertSamePrefix(NestRow[] prefix, NestRow[] all)
        {
            Assert.GreaterOrEqual(all.Length, prefix.Length);
            for (int i = 0; i < prefix.Length; i++)
            {
                Assert.AreEqual(prefix[i].id, all[i].id); Assert.AreEqual(prefix[i].x, all[i].x);
                Assert.AreEqual(prefix[i].y, all[i].y); Assert.AreEqual(prefix[i].z, all[i].z);
                Assert.AreEqual(prefix[i].rawHashAttempt, all[i].rawHashAttempt);
            }
        }
        double AssertPlacement(NestRow[] rows)
        {
            double minimum = double.PositiveInfinity;
            for (int i = 0; i < rows.Length; i++)
            {
                Assert.GreaterOrEqual(rows[i].hqMetres + MeasurementMillimetre, gm.Config.nest.minHeadquartersDistance);
                for (int j = 0; j < i; j++)
                {
                    double d = Distance(rows[i].Direction, rows[j].Direction); minimum = Math.Min(minimum, d);
                    Assert.GreaterOrEqual(d + MeasurementMillimetre, gm.Config.nest.minSpacing);
                }
            }
            return minimum;
        }
        HashSet<ChunkId> ResourceCoverage(NestRow[] rows)
        {
            var result = new HashSet<ChunkId>();
            double angle = (gm.Config.nest.footprintRadius + Math.Max(gm.Config.resources.treeRadius, gm.Config.resources.oreRadius)) / gm.Planet.Radius;
            foreach (NestRow row in rows)
            {
                ResourceMath.CellsInCap(row.Direction, angle, gm.Config.resources.cellDepth, cells);
                foreach (ChunkId cell in cells) result.Add(cell);
            }
            return result;
        }
        Dictionary<ResourceNodeId, ResourceNode> AvailableIn(HashSet<ChunkId> coverage)
        {
            var result = new Dictionary<ResourceNodeId, ResourceNode>();
            foreach (ChunkId cell in coverage)
            {
                gm.Resources.GetNodes(gm.Planet, cell, nodes);
                foreach (ResourceNode node in nodes) result.Add(node.Id, node);
            }
            return result;
        }
        void AssertUnchangedWorld()
        {
            Assert.AreEqual(GameState.Playing, gm.State); Assert.AreEqual(frozenTime, gm.PlayTime);
            Assert.AreEqual(0, gm.Enemies.ElapsedSeconds); Assert.AreEqual(0, gm.Enemies.SpawnedCount);
            Assert.AreEqual(planetPosition, gm.Planet.transform.position); Assert.AreEqual(planetRotation, gm.Planet.transform.rotation);
            Assert.AreEqual(wallet, gm.Wallet.Balance); Assert.AreEqual(inventoryVersion, gm.Inventory.Version);
            Assert.AreEqual(stats, JsonUtility.ToJson(gm.Stats)); Assert.AreEqual(enemyCount, Enemy.Active.Count);
            Assert.AreEqual(debrisCount, Debris.All.Count); Assert.AreEqual(0, InvasionShip.Active.Count);
            Assert.IsFalse(gm.Dev.FlightEnabled); Assert.IsFalse(gm.Dev.InfiniteResourcesEnabled);
        }
        double Distance(Vector3 a, Vector3 b) => NavTestTruth.Distance(a, b, gm.Planet.Radius);
        double LowerBound(double nestDistance, double delay) => delay + Math.Max(0, nestDistance - gm.Config.nest.spawnRing - ArrivalRadius) / gm.Config.nav.groundSpeed;
        int Nearest(NestRow[] rows) => NearestTo(rows, hqDirection);
        int NearestTo(NestRow[] rows, Vector3 direction)
        {
            Assert.Greater(rows.Length, 0); int result = 0;
            for (int i = 1; i < rows.Length; i++) if (Distance(rows[i].Direction, direction) < Distance(rows[result].Direction, direction)) result = i;
            return result;
        }
        WindowRow[] Windows(NestRow[] rows)
        {
            var result = new List<WindowRow>();
            foreach (int delay in Delays)
            {
                var window = new WindowRow { firstDelay = delay };
                foreach (NestRow row in rows)
                {
                    double bound = LowerBound(row.hqMetres, delay);
                    if (bound < WindowBegin || bound > WindowEnd) continue;
                    window.minimumCount = row.id + 1; window.stableId = row.id; window.rawHashAttempt = row.rawHashAttempt;
                    window.nestDistance = row.hqMetres; window.optimisticHq50Seconds = bound;
                    window.group2FirstMemberCap = row.id * 2 + 1; window.group2FullGroupCap = (row.id + 1) * 2;
                    window.group3FirstMemberCap = row.id * 3 + 1; window.group3FullGroupCap = (row.id + 1) * 3; break;
                }
                result.Add(window);
            }
            return result.ToArray();
        }
        void SaveRows(string label, NestRow[] rows)
        {
            var text = new StringBuilder("stable_id,minimum_count,raw_attempt,local_x,local_y,local_z,hq_m,hq50_lower_delay0,hq50_lower_delay1,hq50_lower_delay5,hq50_lower_delay30\n");
            foreach (NestRow row in rows) text.Append(row.id).Append(',').Append(row.minimumCount).Append(',').Append(row.rawHashAttempt).Append(',')
                .Append(F(row.x)).Append(',').Append(F(row.y)).Append(',').Append(F(row.z)).Append(',').Append(F(row.hqMetres)).Append(',')
                .Append(F(row.hq50LowerDelay0)).Append(',').Append(F(row.hq50LowerDelay1)).Append(',').Append(F(row.hq50LowerDelay5)).Append(',').Append(F(row.hq50LowerDelay30)).AppendLine();
            File.WriteAllText(Path.Combine(directory, "p6s6_nest_census_" + label + ".csv"), text.ToString());
        }
        void SaveCapRows(WindowRow[] rows)
        {
            var text = new StringBuilder("hypothetical_first_delay,minimum_count,stable_id,raw_attempt,nest_hq_m,optimistic_hq50_seconds,group,slots_for_first_member,slots_for_full_group,default_native_cap,default_global_cap\n");
            foreach (WindowRow row in rows) foreach (int group in Groups)
                text.Append(row.firstDelay).Append(',').Append(row.minimumCount).Append(',').Append(row.stableId).Append(',').Append(row.rawHashAttempt).Append(',')
                    .Append(F(row.nestDistance)).Append(',').Append(F(row.optimisticHq50Seconds)).Append(',').Append(group).Append(',')
                    .Append(row.stableId < 0 ? -1 : row.stableId * group + 1).Append(',').Append(row.stableId < 0 ? -1 : (row.stableId + 1) * group).Append(',')
                    .Append(assetConfig.nest.populationCaps[0]).Append(',').Append(assetConfig.enemy.maxActive).AppendLine();
            File.WriteAllText(Path.Combine(directory, "p6s6_nest_census_delay_cap_arithmetic.csv"), text.ToString());
        }
        static string F(double value) => value.ToString("R", CultureInfo.InvariantCulture);
        static void CensusLog(string message)
        {
            LogAssert.Expect(LogType.Log, message);
            Debug.Log(message);
        }
        static string FileHash(string path) { using (var hash = SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-", ""); }
    }
}
