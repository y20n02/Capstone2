using UnityEngine;
using Leap;

namespace Hanok.Interaction
{
    /// <summary>
    /// WallBrush 가 립모션 오른손 위치를 따라가게 함.
    /// - Y, Z 축만 손 위치 추적, X 축은 시작 시 위치 고정 (인스펙터 lockedX 로 덮어쓰기 가능)
    /// - 주먹을 쥐었을 때(grabStrength ≥ grabThreshold)만 ModelBrushPainter 활성화 → 페인팅
    /// 사용: WallBrush GameObject 에 이 컴포넌트 부착. leapProvider, targetPainter 인스펙터에서 연결.
    /// </summary>
    [DisallowMultipleComponent]
    public class WallBrushHandFollower : MonoBehaviour
    {
        public enum HandSide { Left, Right, Either }

        [Header("Hand Tracking")]
        public LeapProvider leapProvider;
        public HandSide targetHand = HandSide.Right;

        [Tooltip("손이 없으면 브러시 숨김.")]
        public bool hideWhenNoHand = true;

        [Header("Axis Lock")]
        [Tooltip("ON: X 축 고정값을 인스펙터 lockedX 로 사용. OFF: 시작 시 transform.position.x 를 자동 캡처.")]
        public bool useManualLockedX = false;
        public float lockedX = 0f;

        [Header("Position Offset")]
        [Tooltip("벽 평면 위에서 최종 위치에 더할 오프셋 (m). y,z 미세 조정용.")]
        public Vector3 handPositionOffsetWorld = Vector3.zero;

        [Header("Camera Projection (필수)")]
        [Tooltip("카메라 위치에서 손으로 ray를 쏴서 벽 평면에 투영. 비워두면 Camera.main 사용.")]
        public UnityEngine.Camera referenceCamera;

        [Tooltip("벽 평면 normal (월드). 보통 X축 벽이면 (1,0,0) 또는 (-1,0,0).")]
        public Vector3 wallPlaneNormal = new Vector3(1f, 0f, 0f);

        [Header("Movement")]
        [Tooltip("0이면 즉시 따라감. 양수면 lerp.")]
        public float positionLerpSpeed = 0f;

        [Header("Grab → Paint")]
        [Tooltip("이 컴포넌트가 활성/비활성화할 페인터. WallBrush의 ModelBrushPainter 연결.")]
        public ModelBrushPainter targetPainter;

        [Tooltip("주먹 강도 (0~1). 이 값 이상이면 페인팅 ON.")]
        [Range(0f, 1f)] public float grabThreshold = 0.7f;

        [Tooltip("히스테리시스 — ON 된 뒤 이 값 미만으로 떨어져야 OFF. grabThreshold 보다 살짝 낮게.")]
        [Range(0f, 1f)] public float releaseThreshold = 0.5f;

        [Header("Debug")]
        public bool logState = false;

        private Renderer[] _renderers;
        private bool _wasVisible = true;
        private bool _capturedLockedX = false;
        private float _autoLockedX;
        private bool _isPainting = false;

        void Awake()
        {
            _renderers = GetComponentsInChildren<Renderer>(true);
            CaptureLockedX();
            SetPainting(false);
        }

        void OnEnable()
        {
            if (!_capturedLockedX) CaptureLockedX();
            SetPainting(false);
        }

        void CaptureLockedX()
        {
            _autoLockedX = transform.position.x;
            _capturedLockedX = true;
        }

        void LateUpdate()
        {
            if (!TryGetHand(out var hand))
            {
                if (hideWhenNoHand) SetVisible(false);
                if (_isPainting) SetPainting(false);
                return;
            }

            SetVisible(true);

            // 1) Position — 카메라 → 손 ray 를 X 고정 평면에 투영
            float fixedX = useManualLockedX ? lockedX : _autoLockedX;
            Vector3 palm = (Vector3)hand.PalmPosition;
            var cam = referenceCamera != null ? referenceCamera : UnityEngine.Camera.main;
            Vector3 target;
            if (cam != null)
            {
                Vector3 rayOrigin = cam.transform.position;
                Vector3 rayDir = palm - rayOrigin;
                if (rayDir.sqrMagnitude < 1e-6f) return;
                // 평면: X = fixedX (또는 wallPlaneNormal 기준)
                Vector3 planePoint = new Vector3(fixedX, 0f, 0f);
                Plane wallPlane = new Plane(wallPlaneNormal.normalized, planePoint);
                if (wallPlane.Raycast(new Ray(rayOrigin, rayDir.normalized), out float dist))
                {
                    Vector3 hit = rayOrigin + rayDir.normalized * dist;
                    target = new Vector3(fixedX, hit.y, hit.z) + handPositionOffsetWorld;
                }
                else
                {
                    // 평면이 ray 뒤에 있는 경우 → 위치 유지
                    return;
                }
            }
            else
            {
                // 카메라 없으면 옛 방식 폴백
                target = new Vector3(fixedX, palm.y, palm.z) + handPositionOffsetWorld;
            }

            if (positionLerpSpeed <= 0f)
                transform.position = target;
            else
                transform.position = Vector3.Lerp(transform.position, target, Time.deltaTime * positionLerpSpeed);

            // 2) Grab → Paint toggle (히스테리시스)
            float grab = hand.GrabStrength;
            if (!_isPainting && grab >= grabThreshold) SetPainting(true);
            else if (_isPainting && grab < releaseThreshold) SetPainting(false);

            if (logState) Debug.Log($"[WallBrushHandFollower] grab={grab:F2} painting={_isPainting}");
        }

        bool TryGetHand(out Hand hand)
        {
            hand = null;
            if (leapProvider == null) return false;
            var frame = leapProvider.CurrentFrame;
            if (frame == null) return false;
            foreach (var h in frame.Hands)
            {
                bool match = targetHand == HandSide.Either
                    || (targetHand == HandSide.Right && !h.IsLeft)
                    || (targetHand == HandSide.Left && h.IsLeft);
                if (match) { hand = h; return true; }
            }
            return false;
        }

        void SetPainting(bool on)
        {
            _isPainting = on;
            if (targetPainter != null) targetPainter.enabled = on;
        }

        void SetVisible(bool v)
        {
            if (v == _wasVisible) return;
            _wasVisible = v;
            if (_renderers == null) return;
            foreach (var r in _renderers) if (r != null) r.enabled = v;
        }
    }
}
