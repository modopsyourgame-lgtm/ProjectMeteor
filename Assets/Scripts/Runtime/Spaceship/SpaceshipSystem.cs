using System.Collections.Generic;
using System;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 우주선 시스템 (3차 2단계, <c>gm.Ships</c>): 우주선 1대의 건조 · 호출 · 탑승 · 하차 · 조종 입력 · 카메라 · 정리를 맡는다 (2차 8단계의 로켓 시스템 RocketSystem 자리).
    ///
    /// 흐름: 건조소를 바라보고 E -> 우주선이 없으면 건조(<c>spaceship.buildCost</c> 즉시 차감, 모자라면 아무것도 바꾸지 않고 알림만), 있으면 그 건조소 갑판 위로 호출(순간 이동, 비용 없음) ->
    /// 우주선의 탑승 소켓(Socket_Board) 5m 안에서 E -> 탑승 (플레이어는 <see cref="PlayerController.BeginRide"/> 로 걷기 · 건설 · 사격이 막히고 모델과 충돌체가 숨는다) ->
    /// 조종 (<see cref="Spaceship.Step"/>, 카메라는 3인칭 추적 / V 로 조종석 1인칭) -> 착륙한 상태에서 E -> 하차 (플레이어를 탑승 소켓 아래 지표 또는 갑판 위에 내려놓는다).
    /// 우주선은 1대만 있다. 건조소가 파괴돼도 우주선은 남는다 (건조소 소유가 아니다). 우주선이 있는지는 명시 bool(<see cref="Exists"/>)로 든다 - 파괴된 Unity 객체의 가짜 null 에 기대면 안 된다.
    /// E 한 번이 한 프레임에 탑승과 하차에 모두 쓰이지 않게, 이 시스템이 E 를 소비한 프레임 번호를 기억한다 (같은 프레임의 PlayerInteractor 가 곧바로 다시 탑승시키지 않게).
    /// 실행 순서 -40: 행성(-100) · 소행성(-50)이 이번 프레임 위치로 움직인 뒤, 플레이어 · 운석(0) 앞.
    /// </summary>
    [DefaultExecutionOrder(-40)]
    public sealed class SpaceshipSystem : MonoBehaviour
    {
        /// <summary>한 프레임에 풀 최대 시간 (초). Unity 의 최대 허용 타임스텝(0.333)보다 약간 작다</summary>
        public const float MaxFrameSeconds = 0.3f;

        GameManager gm;
        Spaceship ship;
        bool exists;
        bool piloting;
        PlayerController pilot;
        PlayerCameraRig riderRig;
        PlayerAvatar riderAvatar;
        bool cockpitView;
        int consumedFrame = -1;
        int seenMessageSerial;
        ResourceCost? firstBuildPrice;
        bool rebuildRequired;
        Vector3 chaseOffset;
        Quaternion chaseRotation = Quaternion.identity;
        bool chaseValid;

        public void Init(GameManager manager)
        {
            gm = manager;
        }

        /// <summary>우주선이 건조돼 있는가 (명시 bool - 파괴된 Unity 객체의 가짜 null 에 기대지 않는다)</summary>
        public bool Exists => exists;

        /// <summary>우주선 본체 (없으면 null)</summary>
        public Spaceship Ship => exists ? ship : null;

        /// <summary>조종 중인가 (탑승해 있다)</summary>
        public bool IsPiloting => piloting;

        /// <summary>조종하고 있는 플레이어 (조종 중이 아니면 null)</summary>
        public PlayerController Pilot => piloting ? pilot : null;

        /// <summary>조종석 1인칭 시점인가 (V 로 바꾼다). false 면 3인칭 추적</summary>
        public bool CockpitView
        {
            get => cockpitView;
            set => cockpitView = value;
        }

        /// <summary>우주선 건조 비용 (설정)</summary>
        public ResourceCost BuildCost
        {
            get
            {
                SpaceshipConfig config = gm != null ? gm.Config.spaceship : new SpaceshipConfig();
                return ResourceCost.FromTotal(config.buildCost, config.buildWood);
            }
        }

        public ResourceCost BuildPrice
        {
            get
            {
                if (!rebuildRequired || !firstBuildPrice.HasValue) return BuildCost;
                ResourceCost basis = firstBuildPrice.Value;
                float ratio = gm.Config.spaceship.rebuildRatio;
                ratio = SurfaceNav.Finite(ratio) ? Mathf.Clamp01(ratio) : .5f;
                if (ratio == 0f) return ResourceCost.Zero;
                decimal fraction = (decimal)ratio;
                int Part(int amount) => amount > 0 ? Math.Max(1, (int)decimal.Ceiling(amount * fraction)) : 0;
                return new ResourceCost(Part(basis.Wood), Part(basis.Ore));
            }
        }

        public ResourceCost RepairCost
        {
            get
            {
                if (gm == null || !exists || ship == null || !ship.IsDamaged) return ResourceCost.Zero;
                SpaceshipConfig c = gm.Config.spaceship;
                ResourceCost basis = firstBuildPrice ?? BuildCost;
                ResourceCost reference = ResourceCost.FromTotal(c.repairReferenceTotal, c.repairReferenceWood);
                int scale = gm.Config.derivedPrices != null ? gm.Config.derivedPrices.scaleTwentieths : 20;
                if (PriceScaleMath.Scale(reference, scale) == basis) basis = reference;
                else scale = 20; // an explicitly customized ship price is already expressed in final units
                return PriceScaleMath.Scale(HealthMath.RepairCostForHealth(basis, ship.HitPoints, ship.MaxHitPoints,
                    gm.Config.health.repairRatio), scale);
            }
        }

        /// <summary>마지막 건조 · 호출 · 탑승 시도가 실패한 이유 (알림 문구와 같다). 성공하면 빈 문자열</summary>
        public string LastMessage { get; private set; } = string.Empty;

        /// <summary>건조한 횟수 / 호출한 횟수 (시험 · 보고용)</summary>
        public int BuildCount { get; private set; }
        public int CallCount { get; private set; }

        /// <summary>E 를 이 프레임에 이미 썼는가 (하차 · 탑승 직후 같은 프레임의 다른 소비자가 같은 E 를 다시 쓰지 않게)</summary>
        public bool InteractConsumedThisFrame => consumedFrame == Time.frameCount;

        // ── 탑승 거리 · 건조소 위 ───────────────────────────────

        /// <summary>플레이어가 우주선의 Socket_Board 에서 탑승 거리(spaceship.boardRange) 안에 있는가. distance = 그 거리 (우주선이 없거나 조종 중이거나 게임이 끝났으면 false / 큰 값)</summary>
        public bool CanBoard(PlayerController player, out float distance)
        {
            distance = float.MaxValue;
            if (gm == null || gm.State != GameState.Playing || !exists || ship == null || ship.IsDestroyed || piloting || player == null || player.IsRiding
                || gm.PlayerHealth != null && gm.PlayerHealth.IsDead) return false;
            Transform socket = ship.BoardSocket;
            if (socket == null) return false;
            distance = Vector3.Distance(player.transform.position, socket.position);
            return distance <= gm.Config.spaceship.boardRange;
        }

        /// <summary>그 건조소 갑판 가운데에 우주선이 앉아 있는가 (HUD 의 '이미 이 건조소 위에 있다' 안내). 갑판 가운데에서 0.5m 안</summary>
        public bool IsShipOn(LaunchPad pad)
        {
            if (!exists || ship == null || !ship.IsLanded || pad == null || pad.IsDestroyed) return false;
            if (ship.LandedBody != pad.Body) return false;
            Vector3 local = pad.transform.InverseTransformPoint(ship.transform.position);
            return Mathf.Abs(local.x) < 0.5f && Mathf.Abs(local.z) < 0.5f;
        }

        bool Fail(string message)
        {
            LastMessage = message;
            if (gm != null) gm.Toast(message);
            return true;   // E 는 쓰였다 (파편 줍기로 넘어가지 않는다)
        }

        // ── 건조 · 호출 ────────────────────────────────────────

        /// <summary>
        /// 건조소에서 E: 우주선이 없으면 건조(비용 차감, 건조소 갑판 위에 착륙한 상태로 생성), 있으면 그 건조소 갑판 위로 호출(순간 이동, 비용 없음).
        /// 이 E 를 썼으면 true (이미 그 건조소 위에 있으면 알림만 띄우고 true. 비용이 모자라면 아무것도 바꾸지 않고 알림만 띄우고 true).
        /// 건조소가 없거나 파괴됐거나 게임이 끝났거나 플레이어가 이미 타고 있으면 false.
        /// </summary>
        public bool UseShipyard(LaunchPad pad, PlayerController player)
        {
            LastMessage = string.Empty;
            if (gm == null || gm.State != GameState.Playing || pad == null || pad.IsDestroyed || pad.Body == null) return false;
            if (player == null || player.IsRiding || piloting || gm.PlayerHealth != null && gm.PlayerHealth.IsDead) return false;

            if (!exists)
            {
                ResourceCost cost = BuildPrice;
                GameObject prefab = gm.Catalog != null ? gm.Catalog.spaceshipPrefab : null;
                if (prefab == null) return Fail("우주선 프리팹이 없습니다");
                if (!gm.Wallet.TrySpend(cost, out ResourceCost paid)) return Fail("자원이 부족합니다 (우주선 건조 비용 " + cost + ")");

                GameObject go = Instantiate(prefab);
                go.name = "Spaceship";
                ship = go.GetComponent<Spaceship>();
                if (ship == null) ship = go.AddComponent<Spaceship>();
                exists = true;
                bool rebuilt = rebuildRequired;
                if (!firstBuildPrice.HasValue) firstBuildPrice = cost;
                rebuildRequired = false;
                seenMessageSerial = ship.MessageSerial;
                PlaceOnShipyard(pad);
                BuildCount++;
                gm.Toast((rebuilt ? "우주선을 재건조했습니다 (-" : "우주선을 건조했습니다 (-") + paid + ")  우주선 옆 5m 안에서 E 로 탑승");
                return true;
            }

            if (IsShipOn(pad))
            {
                gm.Toast("우주선이 이미 이 건조소 위에 있습니다");
                return true;
            }
            PlaceOnShipyard(pad);
            CallCount++;
            gm.Toast("우주선을 호출했습니다");
            return true;
        }

        /// <summary>건조소가 부서지거나 철거됐다: 그 갑판 위에 앉아 있던 우주선은 (우주선은 건조소 소유가 아니므로 남는다) 지표로 내려앉는다</summary>
        public void OnShipyardRemoved()
        {
            if (exists && ship != null) ship.Resettle();
        }

        /// <summary>건조소 갑판 가운데에 착륙한 상태로 놓는다: 위치 = 건조소 원점 + 건조소 위쪽 x 갑판 높이, 자세 = 건조소와 같다 (우주선 앞쪽 = 건조소 앞쪽)</summary>
        void PlaceOnShipyard(LaunchPad pad)
        {
            Vector3 position = pad.transform.position + pad.transform.up * gm.Config.spaceship.shipyardDeckHeight;
            ship.PlaceLanded(pad.Body, position, pad.transform.rotation);
        }

        public bool TryRepair(Spaceship target)
        {
            string error = null;
            if (gm == null || gm.State != GameState.Playing || !exists || target == null || target != ship || target.IsDestroyed)
                error = "수리할 우주선이 없습니다";
            else if (piloting || gm.PlayerHealth != null && gm.PlayerHealth.IsDead)
                error = "우주선에서 내려 수리하세요";
            else if (!target.IsDamaged) error = "손상되지 않은 우주선입니다";
            else
            {
                ResourceCost cost = RepairCost;
                if (gm.Wallet.TrySpend(cost, out ResourceCost paid))
                {
                    target.RestoreHitPoints(); LastMessage = string.Empty;
                    gm.Toast("우주선 수리 (-" + paid + ")");
                    return true;
                }
                error = "자원이 부족합니다 (필요 " + cost + ")";
            }
            LastMessage = error;
            if (gm != null) gm.Toast(error);
            return false;
        }

        internal void NotifyDestroyed(Spaceship lost)
        {
            if (!exists || lost != ship) return;
            PlayerHealth rider = pilot != null ? pilot.GetComponent<PlayerHealth>() : null;
            Cancel(); // restore walking controls, avatar and camera before dispatching the existing death flow
            exists = false; ship = null; rebuildRequired = true;
            consumedFrame = Time.frameCount;
            if (rider != null) rider.TakeEnvironmentalDamage(rider.HitPoints);
            gm.Toast("우주선이 파괴됐습니다. 건조소에서 재건조하세요");
        }

        /// <summary>
        /// E 한 번의 처리: 탑승 거리 안이면 탑승 > 조준한 건물이 살아 있는 건조소면 건조 / 호출. 썼으면 true (그러면 E 로 파편을 줍지 않는다).
        /// 같은 프레임에 이 시스템이 이미 E 를 썼으면(하차 직후) 그 E 를 소비한 것으로 true 를 돌려준다 - 곧바로 다시 탑승하지 않는다.
        /// </summary>
        public bool TryInteract(PlayerController player, Building aimed)
        {
            LastMessage = string.Empty;
            if (gm == null || player == null || player.IsRiding || piloting) return false;
            if (consumedFrame == Time.frameCount) return true;
            if (CanBoard(player, out _)) return Board(player);
            var pad = aimed as LaunchPad;
            if (pad != null && !pad.IsDestroyed) return UseShipyard(pad, player);
            return false;
        }

        // ── 탑승 · 하차 ────────────────────────────────────────

        /// <summary>탑승한다 (탑승 거리 안일 때). 탑승했으면 true</summary>
        public bool Board(PlayerController player)
        {
            if (!CanBoard(player, out _)) return false;
            piloting = true;
            pilot = player;
            riderRig = player.GetComponent<PlayerCameraRig>();
            riderAvatar = player.GetComponentInChildren<PlayerAvatar>(true);
            var build = player.GetComponent<BuildController>();
            if (build != null) build.CloseMenu();

            player.BeginRide();
            if (riderRig != null) riderRig.enabled = false;           // 카메라는 이 시스템이 맡는다
            if (riderAvatar != null) riderAvatar.gameObject.SetActive(false);   // 몸체 · 권총을 숨긴다 (선체 안이다)
            cockpitView = false;
            chaseValid = false;
            consumedFrame = Time.frameCount;
            seenMessageSerial = ship.MessageSerial;
            AttachPilot();
            gm.Toast("우주선에 탑승했습니다: Space 로 이륙 (X 감속 보조 · H 수평 보정 · C 고도 유지 · V 시점)");
            return true;
        }

        /// <summary>
        /// 하차한다 (착륙 상태일 때만). 플레이어를 Socket_Board 바로 아래의 지표(건조소 갑판 위면 갑판)에 내려놓고 동체 반대쪽(바깥)을 보게 한다. 내렸으면 true
        /// </summary>
        public bool Disembark()
        {
            if (!piloting || ship == null || !ship.IsLanded || ship.LandedBody == null) return false;
            ship.FinishLanding();   // 접지 직후에 내려도 기체가 비스듬히 서거나 다리가 접힌 채 남지 않게 먼저 마무리한다 (내린 뒤에는 우주선을 더는 스텝하지 않는다). 소켓 위치는 이 뒤의 자세로 읽는다
            Transform socket = ship.BoardSocket != null ? ship.BoardSocket : ship.transform;
            CelestialBody body = ship.LandedBody;
            Vector3 point = socket.position;
            Vector3 local = body.transform.InverseTransformPoint(point);
            Vector3 localDirection = local.sqrMagnitude > 1e-8f ? local.normalized : Vector3.up;
            float altitude = Mathf.Max(0f, body.SignedDistanceToSurface(point)) + 0.05f;   // 소켓은 지면(또는 갑판) 0.2m 위: 조금 위에서 내려선다
            Vector3 outward = -socket.forward;                                              // 아트 보고서: Socket_Board 의 forward 는 동체 쪽을 향한다
            PlayerController player = pilot;
            EndPiloting();
            player.EndRide(body, localDirection, altitude, outward);
            consumedFrame = Time.frameCount;
            gm.Toast("우주선에서 내렸습니다");
            return true;
        }

        /// <summary>조종 상태를 끝낸다: 엔진을 끄고 플레이어의 카메라 · 모델을 되살린다 (플레이어 위치는 부른 쪽이 정한다)</summary>
        void EndPiloting()
        {
            piloting = false;
            if (ship != null) ship.StopEngines();
            if (riderRig != null) riderRig.enabled = true;
            if (riderAvatar != null) riderAvatar.gameObject.SetActive(true);
            pilot = null;
            riderRig = null;
            riderAvatar = null;
            chaseValid = false;
        }

        /// <summary>
        /// 정리 (게임 오버 · 재시작): 조종 중이면 하차 상태로 되돌린다 - 착륙해 있으면 정상 하차, 날고 있었으면 우주선 바로 아래 지표(고도 0)에 내려놓는다.
        /// 장면을 다시 불러오면 우주선 객체도 함께 사라지지만 그 전에 상태를 깨끗이 한다.
        /// </summary>
        public void Cancel()
        {
            if (!piloting) return;
            if (ship != null && ship.IsLanded && Disembark()) return;
            PlayerController player = pilot;
            CelestialBody body = ship != null ? ship.NearestBody : null;
            Vector3 point = ship != null ? ship.transform.position : Vector3.zero;
            EndPiloting();
            if (player != null && body != null)
            {
                Vector3 local = body.transform.InverseTransformPoint(point);
                player.EndRide(body, local.sqrMagnitude > 1e-8f ? local.normalized : Vector3.up);
            }
        }

        // ── 조종 ────────────────────────────────────────────────

        void Update()
        {
            if (SimulationLoop.IsDriving) return;
            float dt = Mathf.Min(Time.deltaTime, MaxFrameSeconds);
            SimulateInput(dt, true, dt);
        }

        /// <summary>게임 시간으로 비행하되 마우스/순간 입력은 실제 입력 프레임마다 한 번만 처리한다.</summary>
        public void SimulateInput(float h, bool firstStep, float mouseSeconds)
        {
            if (!piloting || gm == null) return;
            if (ship == null)
            {
                EndPiloting();   // 우주선이 사라졌다 (장면 정리 등)
                return;
            }

            bool live = gm.PlayerControlActive;
            if (firstStep && live && GameInput.CameraTogglePressed) cockpitView = !cockpitView;
            ShipInput input = live ? ReadInput(firstStep) : default(ShipInput);
            Tick(h, input, firstStep ? mouseSeconds : 0f);

            // 착륙해 있을 때의 E = 하차 (날고 있을 때의 E 는 오른쪽 롤이다)
            if (firstStep && piloting && live && ship.IsLanded && GameInput.InteractPressed && consumedFrame != Time.frameCount) Disembark();
        }

        /// <summary>조종 한 틱: 우주선을 한 스텝 풀고 조종석에 플레이어를 붙이고 새 착륙 결과를 알린다. Update 가 GameInput 에서 만든 입력으로 부르고, 프레임이 없는 시험은 입력을 직접 만들어 부른다.</summary>
        public void Tick(float dt, in ShipInput input)
            => Tick(dt, input, dt, true);

        void Tick(float dt, in ShipInput input, float mouseDt)
            => Tick(dt, input, mouseDt, false);

        void Tick(float dt, in ShipInput input, float mouseDt, bool legacy)
        {
            if (!piloting || ship == null) return;
            if (legacy) ship.Step(dt, input);
            else ship.Step(dt, input, mouseDt);
            if (!exists || ship == null) return; // a lethal contact can retire the ship during this step
            if (ship.MessageSerial != seenMessageSerial)
            {
                seenMessageSerial = ship.MessageSerial;
                gm.Toast(ship.LastMessage);
            }
            AttachPilot();
        }

        /// <summary>실제 키보드 · 마우스 -> 조종 입력</summary>
        ShipInput ReadInput(bool firstStep)
        {
            SpaceshipConfig c = gm.Config.spaceship;
            Vector2 move = GameInput.Move;
            Vector2 look = firstStep ? GameInput.Look * c.lookSensitivity : Vector2.zero;
            return new ShipInput
            {
                Thrust = new Vector3(move.x, (GameInput.ShipAscendHeld ? 1f : 0f) - (GameInput.ShipDescendHeld ? 1f : 0f), move.y),
                LandingPressed = firstStep && GameInput.ShipLandingPressed,
                LookDegrees = look,
                Roll = (GameInput.RollRightHeld ? 1f : 0f) - (GameInput.RollLeftHeld ? 1f : 0f),
                Boost = GameInput.BoostHeld,
                ToggleAssist = firstStep && GameInput.AssistTogglePressed,
                ToggleLevel = firstStep && GameInput.LevelTogglePressed,
                ToggleAltitudeHold = firstStep && GameInput.AltitudeHoldTogglePressed,
            };
        }

        /// <summary>플레이어(보이지 않는다)를 조종석 소켓에 붙여 둔다: 위치 = 조종석, 자세 = 기체 자세</summary>
        void AttachPilot()
        {
            if (pilot == null || ship == null) return;
            Transform cockpit = ship.CockpitSocket != null ? ship.CockpitSocket : ship.transform;
            pilot.RideTo(cockpit.position, ship.transform.rotation);
        }

        // ── 카메라 ──────────────────────────────────────────────

        void LateUpdate()
        {
            if (piloting && ship != null) PlaceCamera(Time.deltaTime);
        }

        /// <summary>
        /// 카메라를 놓는다. 조종석 시점(V)은 조종석 소켓 위치에 기체 자세로. 3인칭 추적은 기체 뒤 chaseDistance · 위 chaseHeight 에서 앞쪽을 본다 -
        /// 위치는 기체를 따라 바로 움직이고(빠르게 날아도 뒤처지지 않는다) 기체에 대한 '오프셋'과 자세만 부드럽게 따라간다. 카메라가 천체 안으로 들어가면 지표 위로 올린다.
        /// </summary>
        public void PlaceCamera(float dt)
        {
            Camera cam = gm != null ? gm.MainCamera : null;
            if (cam == null || ship == null) return;
            SpaceshipConfig c = gm.Config.spaceship;
            Transform st = ship.transform;

            if (cockpitView && ship.CockpitSocket != null)
            {
                cam.transform.SetPositionAndRotation(ship.CockpitSocket.position, st.rotation);
                cam.fieldOfView = c.cockpitFov;
                NukeEffects.ApplyCamera(cam);
                chaseValid = false;
                return;
            }

            Vector3 desiredOffset = st.rotation * new Vector3(0f, c.chaseHeight, -c.chaseDistance);
            float k = 1f - Mathf.Exp(-c.cameraFollowRate * Mathf.Max(0f, dt));
            if (!chaseValid)
            {
                chaseOffset = desiredOffset;
                chaseRotation = st.rotation;
                chaseValid = true;
            }
            else
            {
                chaseOffset = Vector3.Lerp(chaseOffset, desiredOffset, k);
                chaseRotation = Quaternion.Slerp(chaseRotation, st.rotation, k);
            }

            Vector3 position = KeepAboveSurface(st.position + chaseOffset, 2f);
            Vector3 lookAt = st.position + st.forward * 12f + st.up * 2f;
            Vector3 toTarget = lookAt - position;
            Quaternion rotation = toTarget.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(toTarget, chaseRotation * Vector3.up) : chaseRotation;
            cam.transform.SetPositionAndRotation(position, rotation);
            cam.fieldOfView = c.chaseFov;
            NukeEffects.ApplyCamera(cam);
        }

        /// <summary>점이 어느 천체의 지표 아래(또는 margin 안)에 있으면 그 지표 위 margin 으로 올린다</summary>
        static Vector3 KeepAboveSurface(Vector3 point, float margin)
        {
            IReadOnlyList<CelestialBody> all = CelestialBody.All;
            for (int i = 0; i < all.Count; i++)
            {
                CelestialBody b = all[i];
                if (b == null) continue;
                Vector3 d = point - b.Center;
                float length = d.magnitude;
                float minimum = b.Radius + margin;
                if (length < minimum && length > 1e-4f) point = b.Center + d / length * minimum;
            }
            return point;
        }
    }
}
