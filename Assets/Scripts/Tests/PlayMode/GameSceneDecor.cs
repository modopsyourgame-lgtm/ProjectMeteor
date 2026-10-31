using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// Game 씬 스크린샷/성능 측정이 같이 쓰는 장면 꾸미기: 플레이어 앞에 추출기 Lv1~5 한 줄 + 포탑 + 전선 + 파편.
    /// (같은 장면에서 시점만 바꿔 찍고 재야 값을 서로 비교할 수 있다)
    /// </summary>
    public static class GameSceneDecor
    {
        public sealed class Result
        {
            public Extractor[] Extractors;
            public Turret Turret;
            public Vector3 RowCenter;
        }

        public const string GameScenePath = "Assets/Scenes/Game.unity";

        /// <summary>레거시 장면 회귀는 도입 전 환경을 명시한다. 새 기본 흐름 시험은 호출하지 않는다.</summary>
        public static void PrepareScene(GameManager gm)
        {
            StopCombat(gm);
            if (gm != null && gm.Headquarters != null)
            {
                Headquarters hq = gm.Headquarters;
                hq.Dismantle();
                gm.UnregisterHeadquarters(hq);
                if (gm.Player != null) gm.Player.PlaceOnSurface(gm.Planet, gm.DropZone.CenterWorldDirection);
            }
            if (gm != null && gm.Resources != null) gm.Resources.enabled = false;
        }

        /// <summary>기존 고정 부하/촬영 시험은 본부·자원을 유지하되 새 전투만 명시적으로 끈다.</summary>
        public static void StopCombat(GameManager gm)
        {
            if (gm == null) return;
            if (gm.Enemies != null) { gm.Enemies.Running = false; gm.Enemies.enabled = false; }
            if (gm.Invasions != null) { gm.Invasions.Running = false; gm.Invasions.enabled = false; }
            for (int i = Enemy.Active.Count - 1; i >= 0; i--) if (Enemy.Active[i] != null) Enemy.Active[i].Despawn();
            for (int i = Nest.Active.Count - 1; i >= 0; i--) if (Nest.Active[i] != null) Nest.Active[i].Despawn();
            for (int i = InvasionShip.Active.Count - 1; i >= 0; i--) if (InvasionShip.Active[i] != null) InvasionShip.Active[i].Despawn();
        }

        static bool TryFindLoadedGameScene(out Scene game)
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene candidate = SceneManager.GetSceneAt(i);
                if (candidate.isLoaded && (candidate.path == GameScenePath || candidate.name == "Game"))
                {
                    game = candidate;
                    return true;
                }
            }
            game = default;
            return false;
        }

        /// <summary>
        /// Game 씬을 불러 쓴 테스트가 끝난 뒤 씬을 내린다. 안 내리면 씬의 행성/카메라/GameManager 가 계속 살아 있어서
        /// 이후 테스트의 CelestialBody.All(Nearest), Camera.main, GameManager.Instance 를 오염시킨다.
        /// 중간에 단정이 실패해도 정리되도록 [UnityTearDown] 에서 부른다. Game 씬이 안 올라와 있으면(불러오기 전에 실패했거나 이미 내렸으면) 아무것도 안 한다.
        /// </summary>
        public static IEnumerator UnloadGameScene()
        {
            if (!TryFindLoadedGameScene(out Scene game)) yield break;
            Scene empty = SceneManager.CreateScene("EmptyAfterGameScene");
            SceneManager.SetActiveScene(empty);
            AsyncOperation op = SceneManager.UnloadSceneAsync(game);
            if (op != null) yield return op;
            yield return null;
        }

        public static Vector3 Offset(Planet planet, Vector3 fromDir, float meters, Vector3 tangentHint)
        {
            Vector3 up = fromDir.normalized;
            Vector3 heading = Vector3.ProjectOnPlane(tangentHint, up).normalized;
            Vector3 axis = Vector3.Cross(up, heading).normalized;
            return Quaternion.AngleAxis(meters / planet.Radius * Mathf.Rad2Deg, axis) * up;
        }

        public static T Spawn<T>(GameManager gm, GameObject prefab, Vector3 dir) where T : Component
        {
            Vector3 up = dir.normalized;
            GameObject go = Object.Instantiate(prefab, gm.Planet.Center + up * gm.Planet.Radius,
                SphereMath.SurfaceRotation(up, Vector3.forward), gm.Planet.transform);
            return go.GetComponent<T>();
        }

        /// <summary>플레이어 기준 앞 16m 에 건물 줄, 근처에 파편 3개</summary>
        public static Result Decorate(GameManager gm)
        {
            Planet planet = gm.Planet;
            PlayerController player = gm.Player;
            Vector3 up = player.transform.up;
            Vector3 forward = player.transform.forward;
            Vector3 right = player.transform.right;

            Vector3 rowCenter = Offset(planet, up, 16f, forward);
            var extractors = new Extractor[5];
            for (int i = 0; i < 5; i++)
            {
                Vector3 dir = Offset(planet, rowCenter, (i - 2) * 8.5f, right);
                extractors[i] = Spawn<Extractor>(gm, gm.Catalog.GetExtractorPrefab(i + 1), dir);
            }
            Turret turret = Spawn<Turret>(gm, gm.Catalog.turretPrefab, Offset(planet, Offset(planet, rowCenter, 11f, forward), -4f, right));
            gm.Power.Connect(extractors[0], extractors[1]);
            gm.Power.Connect(extractors[1], extractors[2]);
            gm.Power.Connect(extractors[2], turret);
            TestWorld.Fund(gm.Wallet, 75, 75);

            for (int i = 0; i < 3; i++)
            {
                Vector3 dir = Offset(planet, up, 3.5f + i * 0.8f, right * (i - 1) + forward * 0.4f);
                Debris d = Debris.Spawn(planet.Center + dir * (planet.Radius + 0.3f), 15 + i * 10);
                for (int g = 0; g < 100 && !d.Landed; g++) d.Fall(0.02f);
            }
            return new Result { Extractors = extractors, Turret = turret, RowCenter = rowCenter };
        }
    }
}
