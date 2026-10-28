using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 테스트용 관찰자 (2차 5단계 수정 라운드 11): 프레임마다 LateUpdate 가 모두 끝난 뒤(순서 1000: 카메라 배치 PlayerCameraRig 0, HUD 마커 HudView 30 뒤)
    /// 카메라 자세와 HUD 탐지 마커의 위치를 잰다. 테스트 코루틴은 Update 뒤 LateUpdate 앞에서 재개되므로 프레임의 맨 끝 상태를 직접 읽을 수 없다.
    /// (처음에는 WaitForEndOfFrame 으로 읽으려 했는데 배치 모드 PlayMode 실행에서 코루틴이 돌아오지 않아 테스트가 멈췄다. 원인은 확인하지 못했고, 이 프로젝트의 다른 테스트도 쓰지 않는다.)
    /// 그래서 이 컴포넌트가 프레임의 맨 끝 상태를 대신 읽어 기록해 두고, 테스트가 프레임 번호(Time.frameCount)로 기록을 찾는다.
    /// 프레임마다: 마커 뷰포트 좌표와 '그 프레임 끝의 카메라'로 투영한 좌표의 최대 차이(<see cref="Record.FinalError"/>), '지난 프레임 끝의 카메라 자세'로 투영했다면 났을 차이
    /// (<see cref="Record.StaleError"/> = 마커가 한 프레임 뒤처졌을 때의 오차 크기), 화면 안에 그려진 마커 수, 안/밖 판정이 최종 카메라와 다른 마커 수, 지난 프레임 대비 카메라 회전(도) · 이동(m).
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public sealed class MarkerLateProbe : MonoBehaviour
    {
        public struct Record
        {
            public int Frame;
            public float FinalError, StaleError;
            public int Shown, ShownMismatch;
            public float TurnedDegrees, MovedMeters;
        }

        public Camera Cam;
        public Camera Stale; // 투영 계산에만 쓰는 꺼진 카메라
        public HudView Hud;

        readonly Dictionary<int, Record> records = new Dictionary<int, Record>();
        bool hasPrevious;
        Vector3 previousPosition;
        Quaternion previousRotation;

        public bool TryGet(int frame, out Record record) => records.TryGetValue(frame, out record);

        void LateUpdate()
        {
            if (Cam == null || Stale == null || Hud == null) return;
            var r = new Record { Frame = Time.frameCount };
            if (hasPrevious)
            {
                r.TurnedDegrees = Quaternion.Angle(previousRotation, Cam.transform.rotation);
                r.MovedMeters = Vector3.Distance(previousPosition, Cam.transform.position);
                Stale.transform.SetPositionAndRotation(previousPosition, previousRotation);
                Stale.fieldOfView = Cam.fieldOfView;
                Stale.aspect = Cam.aspect;
            }
            for (int i = 0; i < Hud.DetectionMarkerCount; i++)
            {
                Meteor m = Hud.DetectionMarkerMeteor(i);
                Vector3 vp = Cam.WorldToViewportPoint(m.TargetPosition);
                bool inView = vp.z > 0f && vp.x >= 0f && vp.x <= 1f && vp.y >= 0f && vp.y <= 1f;
                if (inView != Hud.DetectionMarkerShown(i)) r.ShownMismatch++;
                if (!inView) continue;
                r.Shown++;
                // HUD 패널을 피한 마커는 실제 렌더링되는 연결선 끝이 운석 투영점을 따라야 한다.
                Vector2 marker = Hud.DetectionMarkerLeaderShown(i) ? Hud.DetectionMarkerLeaderEndViewport(i) : Hud.DetectionMarkerViewport(i);
                r.FinalError = Mathf.Max(r.FinalError, Mathf.Abs(vp.x - marker.x), Mathf.Abs(vp.y - marker.y));
                if (hasPrevious)
                {
                    Vector3 old = Stale.WorldToViewportPoint(m.TargetPosition);
                    r.StaleError = Mathf.Max(r.StaleError, Mathf.Abs(old.x - vp.x), Mathf.Abs(old.y - vp.y));
                }
            }
            records[r.Frame] = r;
            previousPosition = Cam.transform.position;
            previousRotation = Cam.transform.rotation;
            hasPrevious = true;
        }
    }
}
