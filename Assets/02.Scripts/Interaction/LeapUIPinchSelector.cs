using System.Collections.Generic;
using Leap;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Hanok.Interaction;

/// <summary>
/// Projects a Leap pinch point onto a uGUI Canvas and clicks Buttons.
/// Useful for screen-space material-selection UIs where the hand should behave
/// like the glowing selector in the reference clip.
/// </summary>
[DisallowMultipleComponent]
public class LeapUIPinchSelector : MonoBehaviour
{
    public enum ProjectionMode
    {
        CameraWorld,
        LeapLocalNormalized
    }

    [Header("Leap")]
    [SerializeField] private LeapProvider leapProvider;
    [SerializeField] private HandSmoother handSmoother;
    [Range(0f, 1f)] public float pinchPressThreshold = 0.82f;
    [Range(0f, 1f)] public float pinchReleaseThreshold = 0.55f;

    [Header("Orientation-robust pinch (fingertip distance)")]
    [Tooltip("켜면 PinchStrength가 낮아도 엄지·검지 끝 거리가 가까우면 핀치로 인정한다. 손을 세워서 핀치할 때(카메라가 핀치를 비스듬히/가려서 봐 PinchStrength가 낮게 나올 때)도 선택되게 한다. 손끝 거리는 손 방향과 거의 무관.")]
    public bool useTipDistancePinch = true;
    [Tooltip("엄지 끝↔검지 끝 거리가 이 값(m) 이하이면 핀치 누름으로 인정.")]
    public float pinchTipDistance = 0.03f;
    [Tooltip("핀치 해제로 인정할 엄지·검지 끝 거리(m). 누름 거리보다 크게 둬서 떨림 방지(히스테리시스).")]
    public float pinchTipReleaseDistance = 0.05f;

    [Header("Projection")]
    public ProjectionMode projectionMode = ProjectionMode.CameraWorld;
    public Camera projectionCamera;
    public Canvas targetCanvas;
    public GraphicRaycaster raycaster;
    [Tooltip("Used by LeapLocalNormalized. Values are in Leap/world hand space meters.")]
    public Vector2 handXRange = new Vector2(-0.28f, 0.28f);
    public Vector2 handYRange = new Vector2(0.05f, 0.45f);
    [Tooltip("Screen padding in pixels for normalized hand mapping.")]
    public Vector2 screenPadding = new Vector2(110f, 80f);

    [Header("Cursor")]
    public RectTransform cursor;
    public Image cursorImage;
    public Color idleColor = new Color(0.05f, 0.85f, 0.78f, 0.85f);
    public Color hoverColor = new Color(0.05f, 0.85f, 0.78f, 1f);
    public Color pressedColor = new Color(1f, 0.86f, 0.3f, 1f);
    public float idleScale = 1f;
    public float hoverScale = 1.25f;
    public float pressedScale = 0.9f;

    [Header("Audio")]
    [Tooltip("핀치로 버튼을 선택(클릭)할 때 재생할 효과음 AudioSource. 비우면 소리 없음.")]
    public AudioSource pinchAudioSource;
    [Tooltip("핀치 선택음 클립 (건축재/수막새 선택 등).")]
    public AudioClip pinchClip;
    [Range(0f, 1f)] public float pinchVolume = 1f;

    [Header("Debug")]
    public bool createEventSystemIfMissing = true;
    public bool logClicks = true;

    private readonly List<RaycastResult> _raycastResults = new List<RaycastResult>(16);
    private PointerEventData _pointerData;
    private Button _hoveredButton;
    private bool _pressed;

    private void Awake()
    {
        if (leapProvider == null) leapProvider = FindAnyObjectByType<LeapProvider>();
        if (handSmoother == null) handSmoother = HandSmoother.GetOrCreate();
        if (targetCanvas == null) targetCanvas = GetComponentInParent<Canvas>();
        if (targetCanvas == null) targetCanvas = FindAnyObjectByType<Canvas>();
        if (raycaster == null && targetCanvas != null) raycaster = targetCanvas.GetComponent<GraphicRaycaster>();
        if (projectionCamera == null) projectionCamera = Camera.main;

        EnsureEventSystem();

        if (cursorImage == null && cursor != null) cursorImage = cursor.GetComponent<Image>();
        SetCursorVisible(false);
    }

    private void Update()
    {
        if (GuideInputGate.IsLocked)
        {
            ClearHover();
            _pressed = false;
            SetCursorVisible(false);
            return;
        }

        if (leapProvider == null || raycaster == null || targetCanvas == null)
        {
            SetCursorVisible(false);
            return;
        }

        // Pattern B: hide cursor when the canvas it belongs to is not active in the scene
        if (!targetCanvas.isActiveAndEnabled || !targetCanvas.gameObject.activeInHierarchy)
        {
            ClearHover();
            _pressed = false;
            SetCursorVisible(false);
            return;
        }

        if (!TryGetPointerHand(out SmoothedHand hand))
        {
            ClearHover();
            _pressed = false;
            SetCursorVisible(false);
            return;
        }

        Vector2 screenPoint = ProjectToScreen(hand);
        SetCursorVisible(true);
        MoveCursor(screenPoint);

        Button hitButton = RaycastButton(screenPoint);
        SetHover(hitButton);

        // 손 방향에 둔감한 핀치: 엄지·검지 끝 거리(방향과 거의 무관)를 PinchStrength와 합성.
        float tipDistance = Vector3.Distance(hand.ThumbTipPosition, hand.IndexTipPosition);
        bool tipClosed = useTipDistancePinch && tipDistance <= pinchTipDistance;
        bool tipOpen   = !useTipDistancePinch || tipDistance >= pinchTipReleaseDistance;

        // 누름은 둘 중 하나만 충족해도 인정(세운 손 핀치 허용). 해제는 둘 다 풀려야(조기 해제 방지).
        bool pinchDown = hand.PinchStrength >= pinchPressThreshold || tipClosed;
        bool pinchReleased = hand.PinchStrength <= pinchReleaseThreshold && tipOpen;

        if (!_pressed && pinchDown)
        {
            _pressed = true;
            Click(hitButton);
        }
        else if (_pressed && pinchReleased)
        {
            _pressed = false;
        }

        UpdateCursorVisual(hitButton != null, _pressed);
    }

    private bool TryGetPointerHand(out SmoothedHand best)
    {
        best = default;
        Frame frame = leapProvider.CurrentFrame;
        if (frame == null || frame.Hands == null || frame.Hands.Count == 0) return false;

        float bestScore = -1f;
        foreach (Hand raw in frame.Hands)
        {
            SmoothedHand hand = handSmoother != null ? handSmoother.SmoothCached(raw) : RawPassthrough(raw);
            if (!hand.IsValid) continue;

            float score = hand.PinchStrength + hand.Confidence * 0.25f;
            if (score > bestScore)
            {
                bestScore = score;
                best = hand;
            }
        }

        return best.IsValid;
    }

    private Vector2 ProjectToScreen(SmoothedHand hand)
    {
        Vector3 pinch = (hand.ThumbTipPosition + hand.IndexTipPosition) * 0.5f;

        if (projectionMode == ProjectionMode.CameraWorld && projectionCamera != null)
        {
            Vector3 sp = projectionCamera.WorldToScreenPoint(pinch);
            if (sp.z > 0f) return new Vector2(sp.x, sp.y);
        }

        float x = Mathf.InverseLerp(handXRange.x, handXRange.y, pinch.x);
        float y = Mathf.InverseLerp(handYRange.x, handYRange.y, pinch.y);
        float sx = Mathf.Lerp(screenPadding.x, Screen.width - screenPadding.x, Mathf.Clamp01(x));
        float sy = Mathf.Lerp(screenPadding.y, Screen.height - screenPadding.y, Mathf.Clamp01(y));
        return new Vector2(sx, sy);
    }

    private Button RaycastButton(Vector2 screenPoint)
    {
        if (EventSystem.current == null) return null;

        if (_pointerData == null) _pointerData = new PointerEventData(EventSystem.current);
        _pointerData.Reset();
        _pointerData.position = screenPoint;
        _pointerData.button = PointerEventData.InputButton.Left;

        _raycastResults.Clear();
        raycaster.Raycast(_pointerData, _raycastResults);

        for (int i = 0; i < _raycastResults.Count; i++)
        {
            Button button = _raycastResults[i].gameObject.GetComponentInParent<Button>();
            if (button != null && button.IsActive() && button.IsInteractable()) return button;
        }

        return null;
    }

    private void SetHover(Button button)
    {
        if (_hoveredButton == button) return;

        ClearHover();
        _hoveredButton = button;

        if (_hoveredButton != null && EventSystem.current != null)
        {
            if (_pointerData == null) _pointerData = new PointerEventData(EventSystem.current);
            ExecuteEvents.Execute(_hoveredButton.gameObject, _pointerData, ExecuteEvents.pointerEnterHandler);
            _hoveredButton.Select();
        }
    }

    private void ClearHover()
    {
        if (_hoveredButton == null || EventSystem.current == null) { _hoveredButton = null; return; }
        if (_pointerData == null) _pointerData = new PointerEventData(EventSystem.current);
        ExecuteEvents.Execute(_hoveredButton.gameObject, _pointerData, ExecuteEvents.pointerExitHandler);
        _hoveredButton = null;
    }

    private void Click(Button button)
    {
        if (button == null || EventSystem.current == null) return;
        if (_pointerData == null) _pointerData = new PointerEventData(EventSystem.current);

        ExecuteEvents.Execute(button.gameObject, _pointerData, ExecuteEvents.pointerDownHandler);
        ExecuteEvents.Execute(button.gameObject, _pointerData, ExecuteEvents.pointerUpHandler);
        ExecuteEvents.Execute(button.gameObject, _pointerData, ExecuteEvents.pointerClickHandler);

        // 핀치로 선택(버튼 클릭)이 성사된 순간 — 핀치 선택음.
        if (pinchClip != null && pinchAudioSource != null)
            pinchAudioSource.PlayOneShot(pinchClip, pinchVolume);

        if (logClicks) Debug.Log($"[LeapUIPinchSelector] Clicked {button.name}");
    }

    private void MoveCursor(Vector2 screenPoint)
    {
        if (cursor == null) return;

        RectTransform canvasRect = targetCanvas.transform as RectTransform;
        Camera eventCamera = targetCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : targetCanvas.worldCamera;

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenPoint, eventCamera, out Vector2 local))
            cursor.anchoredPosition = local;
    }

    private void UpdateCursorVisual(bool hovering, bool pressing)
    {
        if (cursor == null) return;

        float scale = pressing ? pressedScale : hovering ? hoverScale : idleScale;
        cursor.localScale = Vector3.Lerp(cursor.localScale, Vector3.one * scale, Time.deltaTime * 18f);

        if (cursorImage != null)
            cursorImage.color = pressing ? pressedColor : hovering ? hoverColor : idleColor;
    }

    private void SetCursorVisible(bool visible)
    {
        if (cursor != null && cursor.gameObject.activeSelf != visible)
            cursor.gameObject.SetActive(visible);
    }

    private void OnDisable()
    {
        // Component disabled or GameObject deactivated → make sure cursor and hover state clean up.
        ClearHover();
        _pressed = false;
        SetCursorVisible(false);
    }

    private void EnsureEventSystem()
    {
        if (EventSystem.current != null || !createEventSystemIfMissing) return;

        var go = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        go.transform.SetParent(null);
    }

    private static SmoothedHand RawPassthrough(Hand hand)
    {
        SmoothedHand result = default;
        if (hand == null) return result;
        result.IsValid = true;
        result.IsLeft = hand.IsLeft;
        result.Confidence = hand.Confidence;
        result.PalmPosition = hand.PalmPosition;
        result.PalmNormal = hand.PalmNormal;
        result.PalmVelocity = hand.PalmVelocity;
        result.PinchStrength = hand.PinchStrength;
        result.GrabStrength = hand.GrabStrength;
        result.ThumbTipPosition = hand.Thumb.TipPosition;
        result.IndexTipPosition = hand.Index.TipPosition;
        return result;
    }
}
