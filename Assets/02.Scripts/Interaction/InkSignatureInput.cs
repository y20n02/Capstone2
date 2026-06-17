using UnityEngine;
using UnityEngine.UI;
using Leap;

namespace Hanok.Interaction
{
    /// <summary>
    /// InkSignatureCanvas 에 입력을 넣어주는 드라이버.
    /// - Mouse: 에디터 테스트용 (좌클릭 드래그로 그림)
    /// - Leap : 핀치 = 펜다운, 핀치점(엄지+검지 중점) = 위치.
    ///     · CameraWorld   : WorldToScreenPoint → paperRect 화면영역 → uv (카메라/종이 정렬 필요)
    ///     · HandNormalized: 손 x/y 범위를 uv(0..1)로 직접 매핑 (허공에 사인, 가장 견고)
    /// 그린 뒤 일정 시간 입력이 없으면 자동 Finish(번짐+저장).
    /// </summary>
    [DisallowMultipleComponent]
    public class InkSignatureInput : MonoBehaviour
    {
        public enum InputMode { Auto, Mouse, Leap }
        public enum ProjectionMode { CameraWorld, HandNormalized }

        [Header("Refs")]
        public InkSignatureCanvas canvas;
        [Tooltip("입력을 받을 종이 영역. 보통 canvas.targetImage 의 RectTransform.")]
        public RectTransform paperRect;
        public Canvas parentCanvas;

        [Header("Mode")]
        [Tooltip("Auto: 립모션 손이 보이면 Leap, 아니면 Mouse.")]
        public InputMode mode = InputMode.Auto;

        [Header("Leap")]
        public LeapProvider leapProvider;
        public HandSmoother handSmoother;
        public UnityEngine.Camera projectionCamera;
        public ProjectionMode projectionMode = ProjectionMode.HandNormalized;
        [Range(0f, 1f)] public float pinchPress = 0.8f;
        [Range(0f, 1f)] public float pinchRelease = 0.55f;
        [Tooltip("HandNormalized 전용. 손 x 범위(m) → uv 0..1.")]
        public Vector2 handXRange = new Vector2(-0.18f, 0.18f);
        [Tooltip("HandNormalized 전용. 손 y 범위(m) → uv 0..1.")]
        public Vector2 handYRange = new Vector2(0.08f, 0.40f);

        [Header("Completion")]
        [Tooltip("그린 뒤 이 시간(초) 동안 입력이 없으면 자동 완료. 0이면 자동완료 끔.")]
        public float idleFinishSeconds = 2.5f;
        [Tooltip("마우스 테스트 시 이 키로 즉시 완료.")]
        public KeyCode mouseFinishKey = KeyCode.Return;
        [Tooltip("테스트: 이 키로 캔버스를 지우고 다시 그리기.")]
        public KeyCode resetKey = KeyCode.R;

        bool _pinchLatched;
        bool _started;
        float _idleTimer;

        void Awake()
        {
            if (canvas == null) canvas = GetComponent<InkSignatureCanvas>();
            if (paperRect == null && canvas != null && canvas.targetImage != null)
                paperRect = canvas.targetImage.rectTransform;
            if (parentCanvas == null && paperRect != null)
                parentCanvas = paperRect.GetComponentInParent<Canvas>();
            if (projectionCamera == null) projectionCamera = UnityEngine.Camera.main;
            if (leapProvider == null) leapProvider = FindAnyObjectByType<LeapProvider>();
            if (handSmoother == null) handSmoother = HandSmoother.GetOrCreate();
        }

        void Update()
        {
            if (canvas == null) return;

            if (Input.GetKeyDown(resetKey)) ResetForNext();
            if (canvas.IsFinished) return;
            if (GuideInputGate.IsLocked)
            {
                _pinchLatched = false;
                return;
            }

            bool gotUV = false;
            Vector2 uv = default;
            bool penDown = false;

            bool useLeap = mode == InputMode.Leap || (mode == InputMode.Auto && HasLeapHand());
            if (useLeap)
                gotUV = TryLeapUV(out uv, out penDown);

            if (!gotUV && mode != InputMode.Leap)
            {
                if (TryMouse(out Vector2 sp, out bool mpd) && TryUV(sp, out uv))
                {
                    gotUV = true;
                    penDown = mpd;
                }
            }

            if (gotUV)
            {
                canvas.Stroke(uv, penDown);
                if (penDown) { _started = true; _idleTimer = 0f; }
            }
            else penDown = false;

            if (_started && !penDown && idleFinishSeconds > 0f)
            {
                _idleTimer += Time.deltaTime;
                if (_idleTimer >= idleFinishSeconds) FinishNow();
            }

            if (Input.GetKeyDown(mouseFinishKey)) FinishNow();
        }

        /// <summary>즉시 사인 완료(번짐+저장). 완료 버튼/제스처에 연결 가능.</summary>
        public void FinishNow()
        {
            if (!_started) return;
            _started = false;
            canvas.Finish();
        }

        /// <summary>처음 상태로 (다음 관람자).</summary>
        public void ResetForNext()
        {
            _started = false;
            _idleTimer = 0f;
            _pinchLatched = false;
            canvas.ResetCanvas();
        }

        bool HasLeapHand()
        {
            if (GuideInputGate.IsLocked) return false;
            if (leapProvider == null) return false;
            var frame = leapProvider.CurrentFrame;
            return frame != null && frame.Hands != null && frame.Hands.Count > 0;
        }

        bool TryGetHand(out SmoothedHand best)
        {
            best = default;
            if (GuideInputGate.IsLocked) return false;
            if (leapProvider == null) return false;
            var frame = leapProvider.CurrentFrame;
            if (frame == null || frame.Hands == null || frame.Hands.Count == 0) return false;

            float bestScore = -1f;
            foreach (Hand raw in frame.Hands)
            {
                SmoothedHand h = handSmoother != null ? handSmoother.SmoothCached(raw) : default;
                if (!h.IsValid) continue;
                float score = h.PinchStrength + h.Confidence * 0.25f;
                if (score > bestScore) { bestScore = score; best = h; }
            }
            return best.IsValid;
        }

        bool TryLeapUV(out Vector2 uv, out bool penDown)
        {
            uv = default;
            penDown = false;
            if (!TryGetHand(out SmoothedHand best)) return false;

            // 핀치 히스테리시스 = 펜다운
            if (best.PinchStrength >= pinchPress) _pinchLatched = true;
            else if (best.PinchStrength <= pinchRelease) _pinchLatched = false;
            penDown = _pinchLatched;

            Vector3 tip = (best.ThumbTipPosition + best.IndexTipPosition) * 0.5f;

            if (projectionMode == ProjectionMode.HandNormalized)
            {
                float u = Mathf.InverseLerp(handXRange.x, handXRange.y, tip.x);
                float v = Mathf.InverseLerp(handYRange.x, handYRange.y, tip.y);
                uv = new Vector2(Mathf.Clamp01(u), Mathf.Clamp01(v));
                return true;
            }

            // CameraWorld
            if (projectionCamera == null || paperRect == null) return false;
            Vector3 sp = projectionCamera.WorldToScreenPoint(tip);
            if (sp.z <= 0f) return false;
            return TryUV(new Vector2(sp.x, sp.y), out uv);
        }

        bool TryMouse(out Vector2 screenPoint, out bool penDown)
        {
            screenPoint = Input.mousePosition;
            penDown = Input.GetMouseButton(0);
            return true;
        }

        bool TryUV(Vector2 screenPoint, out Vector2 uv)
        {
            uv = default;
            if (paperRect == null) return false;
            UnityEngine.Camera cam = (parentCanvas != null && parentCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
                ? parentCanvas.worldCamera
                : null;

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(paperRect, screenPoint, cam, out Vector2 local))
                return false;

            Rect r = paperRect.rect;
            float u = (local.x - r.xMin) / r.width;
            float v = (local.y - r.yMin) / r.height;
            if (u < 0f || u > 1f || v < 0f || v > 1f) return false;  // 종이 밖
            uv = new Vector2(u, v);
            return true;
        }
    }
}
