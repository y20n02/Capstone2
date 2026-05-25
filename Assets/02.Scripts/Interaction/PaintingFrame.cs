using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using Leap;

/// <summary>
/// 차경 인터랙션의 그림 액자.
///
/// 동작 흐름:
///   1. BeginFadeIn() 호출 → 알파 0→1 페이드인 (후광 펄스 동반)
///   2. AwaitingGrab 상태 — 손이 가까이 오고 GrabStrength 임계값 이상이면 잡힘
///   3. Held — 손 위치를 부드럽게 따라감. 회전은 카메라 정면 + (옵션) 손목 roll
///   4. IsAligned()가 true가 되면 SnapAligning → 골드 펄스 + 0.4초 유지 시 Snapped
///   5. Snapped 이후 손 입력 무시. 외부(BorrowedSceneryController)에서 BeginFadeOut() 호출 대기
///
/// BorrowedSceneryController가 onSnapped를 받아 풍경 시퀀스를 시작한다.
/// </summary>
public class PaintingFrame : MonoBehaviour
{
    public enum State
    {
        Hidden,
        FadingIn,
        AwaitingGrab,
        Held,
        SnapAligning,
        Snapped,
        FadingOut,
        Done
    }

    [Header("Leap")]
    [Tooltip("비워두면 자동으로 LeapProvider 찾음")]
    public LeapProvider leapProvider;

    [Header("References")]
    [Tooltip("그림이 정렬돼야 할 창틀 위치/회전 (빈 GameObject)")]
    public Transform snapTarget;

    [Tooltip("그림 뒤에 후광 효과를 줄 자식 Quad (선택)")]
    public Renderer haloRenderer;

    [Tooltip("그림 정면이 향할 카메라. 비워두면 Camera.main 사용")]
    public Camera targetCamera;

    [Header("Grab 임계값")]
    [Tooltip("그림 중앙에서 손까지 거리 (잡기 시작)")]
    public float grabRadius = 0.18f;
    [Tooltip("주먹 강도 (잡기 시작)")]
    public float grabStrengthThreshold = 0.6f;
    [Tooltip("주먹 강도 (놓침 판정, 히스테리시스)")]
    public float releaseStrengthThreshold = 0.4f;
    [Tooltip("페이드인 직후 우발 잡기 방지 (초)")]
    public float grabActivationDelay = 0.3f;

    [Header("Snap 임계값")]
    [Tooltip("창틀에서 그림까지 (m)")]
    public float snapDistance = 0.12f;
    [Tooltip("정렬 각도 (도)")]
    public float snapAngle = 15f;
    [Tooltip("정렬 유지 시간 (초)")]
    public float snapHoldTime = 0.4f;

    [Header("Fade")]
    [Tooltip("그림 등장 시간 (초)")]
    public float fadeInDuration = 1.2f;
    [Tooltip("그림 사라지는 시간 (초)")]
    public float fadeOutDuration = 0.8f;

    [Header("Held 추적")]
    [Tooltip("위치 추적 부드러움 (0=즉시, 1=고정)")]
    [Range(0f, 1f)]
    public float positionSmoothing = 0.5f;
    [Tooltip("회전 추적 부드러움 (slerp t)")]
    [Range(0f, 1f)]
    public float rotationSmoothing = 0.25f;
    [Tooltip("true면 손목 Z축(roll) 회전 반영. false면 항상 카메라 정면")]
    public bool useHandRoll = true;

    [Header("단위 매칭 (큰 씬용)")]
    [Tooltip("손 이동 대비 그림 이동 배율 (이전 방식, useFollowHandDirectly=false일 때만)")]
    public float handPositionScale = 1f;
    [Tooltip("true면 잡기 거리 판정을 그림 위치 직접 거리 대신 '카메라 정면 영역 안에 손이 있는지'로 판정.")]
    public bool useCameraSpaceGrab = false;
    [Tooltip("useCameraSpaceGrab 활성 시: 카메라 정면 z 거리 이내에 손이 있어야 잡기 가능 (미터)")]
    public float cameraSpaceGrabReach = 0.4f;
    [Tooltip("useCameraSpaceGrab 활성 시: 카메라 정면 좌우/상하 허용 범위 (미터)")]
    public float cameraSpaceGrabRadius = 0.25f;

    [Header("손-그림 직접 추적 (권장)")]
    [Tooltip("true면 잡힌 순간 그림이 손 정면으로 점프하고 손 따라 직접 이동. handPositionScale은 무시.")]
    public bool useFollowHandDirectly = true;
    [Tooltip("그림이 손에서 카메라 forward 방향으로 떨어진 거리 (m). 손의 손바닥 정면에 그림이 떠있는 느낌.")]
    public float paintingDistanceFromHand = 0.6f;

    [Header("Viewport 기반 스냅 (카메라 시점에서 창문과 일치)")]
    [Tooltip("true면 SnapTarget transform과의 3D 거리 대신 카메라 viewport에서 위치/크기 매칭")]
    public bool useViewportSnap = true;
    [Tooltip("viewport 위치 매칭 임계 (0~1, 0.08 = 화면 8%)")]
    public float viewportSnapRadius = 0.08f;
    [Tooltip("viewport 깊이(z) 매칭 임계 (m). 그림과 SnapTarget이 카메라 같은 거리에 있는지")]
    public float viewportDepthTolerance = 2f;

    [Header("Idle")]
    [Tooltip("유휴 상태 부유 진폭 (m)")]
    public float idleBobAmplitude = 0.02f;
    [Tooltip("부유 속도")]
    public float idleBobSpeed = 0.8f;

    [Header("후광 펄스")]
    public Color haloIdleTint = new Color(1f, 0.95f, 0.85f, 0.4f);
    public Color haloSnapTint = new Color(1f, 0.85f, 0.4f, 0.85f);
    [Range(0f, 1f)] public float haloIdleAlpha = 0.4f;
    public float haloPulseSpeed = 2.5f;

    [Header("이벤트")]
    public UnityEvent onFadeInComplete;
    public UnityEvent onGrabbed;
    public UnityEvent onReleased;
    public UnityEvent onSnapped;
    public UnityEvent onFadeOutComplete;

    public State CurrentState { get; private set; } = State.Hidden;
    public bool IsHeld => CurrentState == State.Held || CurrentState == State.SnapAligning;

    // 내부
    Renderer _renderer;
    MaterialPropertyBlock _mpb;
    static readonly int PropBaseColor = Shader.PropertyToID("_BaseColor");
    static readonly int PropColor = Shader.PropertyToID("_Color");
    int _activeColorProp;
    Color _baseColor = Color.white;

    Vector3 _idleAnchorPos;
    Vector3 _grabOffset;
    Vector3 _grabAnchorHandPos;     // 잡힌 순간 손 위치 (스케일링 기준점)
    Vector3 _grabAnchorPaintingPos; // 잡힌 순간 그림 위치 (스케일링 기준점)
    float _stateEnteredAt;
    float _snapAlignStartTime;
    Hand _grabbingHand;
    int _grabbingHandId = -1;

    Coroutine _fadeRoutine;

    void Awake()
    {
        _renderer = GetComponent<Renderer>();
        if (_renderer == null)
            Debug.LogError("[PaintingFrame] Renderer가 필요합니다.", this);

        _mpb = new MaterialPropertyBlock();

        // URP Unlit/Lit는 _BaseColor, Built-in/Legacy는 _Color
        if (_renderer != null && _renderer.sharedMaterial != null)
        {
            var mat = _renderer.sharedMaterial;
            _activeColorProp = mat.HasProperty("_BaseColor") ? PropBaseColor : PropColor;
            if (mat.HasProperty(_activeColorProp))
                _baseColor = mat.GetColor(_activeColorProp);
        }
        else
        {
            _activeColorProp = PropBaseColor;
        }

        if (leapProvider == null) leapProvider = FindObjectOfType<LeapProvider>();
        if (targetCamera == null) targetCamera = Camera.main;

        _idleAnchorPos = transform.position;
        SetAlpha(0f);
        SetHaloAlpha(0f);
    }

    void Update()
    {
        switch (CurrentState)
        {
            case State.AwaitingGrab:
                TickAwaitingGrab();
                TickIdleBob();
                PulseHalo(haloIdleTint, haloIdleAlpha, 0.15f);
                break;
            case State.Held:
                TickHeld();
                CheckAlignment();
                PulseHalo(haloIdleTint, haloIdleAlpha, 0.15f);
                break;
            case State.SnapAligning:
                TickHeld();
                CheckAlignmentMaintained();
                PulseHalo(haloSnapTint, haloSnapTint.a, 0.2f);
                break;
            case State.Snapped:
                PulseHalo(haloSnapTint, haloSnapTint.a, 0.25f);
                break;
        }
    }

    // ──────────────────────────────────────────
    // Public API
    // ──────────────────────────────────────────

    public void BeginFadeIn()
    {
        if (_fadeRoutine != null) StopCoroutine(_fadeRoutine);
        _fadeRoutine = StartCoroutine(FadeInRoutine());
    }

    public void BeginFadeOut()
    {
        if (_fadeRoutine != null) StopCoroutine(_fadeRoutine);
        _fadeRoutine = StartCoroutine(FadeOutRoutine());
    }

    public void ResetState()
    {
        if (_fadeRoutine != null) StopCoroutine(_fadeRoutine);
        transform.position = _idleAnchorPos;
        transform.rotation = LookAtCameraRotation();
        SetAlpha(0f);
        SetHaloAlpha(0f);
        _grabbingHand = null;
        _grabbingHandId = -1;
        SetState(State.Hidden);
    }

    /// <summary>스냅 위치/회전을 강제로 적용 (디버그용)</summary>
    [ContextMenu("Debug: Force Snap")]
    public void DebugForceSnap()
    {
        if (snapTarget == null) return;
        transform.position = snapTarget.position;
        transform.rotation = snapTarget.rotation;
        SetState(State.Snapped);
        onSnapped?.Invoke();
    }

    // ──────────────────────────────────────────
    // 상태 전환
    // ──────────────────────────────────────────

    void SetState(State next)
    {
        CurrentState = next;
        _stateEnteredAt = Time.time;
    }

    IEnumerator FadeInRoutine()
    {
        SetState(State.FadingIn);
        transform.rotation = LookAtCameraRotation();
        float elapsed = 0f;
        while (elapsed < fadeInDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / fadeInDuration);
            float eased = 1f - Mathf.Pow(1f - t, 3f); // EaseOutCubic
            SetAlpha(eased);
            SetHaloAlpha(eased * haloIdleAlpha);
            yield return null;
        }
        SetAlpha(1f);
        _idleAnchorPos = transform.position;
        onFadeInComplete?.Invoke();
        SetState(State.AwaitingGrab);
        _fadeRoutine = null;
    }

    IEnumerator FadeOutRoutine()
    {
        SetState(State.FadingOut);
        float startAlpha = _baseColor.a;
        float elapsed = 0f;
        while (elapsed < fadeOutDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / fadeOutDuration);
            float eased = t * t; // EaseInQuad
            SetAlpha(Mathf.Lerp(startAlpha, 0f, eased));
            SetHaloAlpha(Mathf.Lerp(haloSnapTint.a, 0f, eased));
            yield return null;
        }
        SetAlpha(0f);
        SetHaloAlpha(0f);
        gameObject.SetActive(false);
        onFadeOutComplete?.Invoke();
        SetState(State.Done);
        _fadeRoutine = null;
    }

    // ──────────────────────────────────────────
    // 상태 Tick
    // ──────────────────────────────────────────

    void TickAwaitingGrab()
    {
        if (Time.time - _stateEnteredAt < grabActivationDelay) return;
        if (leapProvider == null) return;

        var hands = leapProvider.CurrentFrame.Hands;
        for (int i = 0; i < hands.Count; i++)
        {
            var hand = hands[i];
            Vector3 palmPos = hand.PalmPosition;
            if (hand.GrabStrength < grabStrengthThreshold) continue;

            // 잡기 거리 판정: 두 가지 모드
            if (useCameraSpaceGrab && targetCamera != null)
            {
                // 카메라 좌표계에서 손이 정면 영역 안에 있는지
                Vector3 camLocal = targetCamera.transform.InverseTransformPoint(palmPos);
                if (camLocal.z < 0f || camLocal.z > cameraSpaceGrabReach) continue;
                if (Mathf.Abs(camLocal.x) > cameraSpaceGrabRadius) continue;
                if (Mathf.Abs(camLocal.y) > cameraSpaceGrabRadius) continue;
            }
            else
            {
                // 그림 위치와의 직접 거리
                float dist = Vector3.Distance(transform.position, palmPos);
                if (dist > grabRadius) continue;

                // 뒷면에서 잡기 방지: Unity Quad의 visible face는 transform.back(-Z) 방향
                Vector3 toHand = (palmPos - transform.position).normalized;
                if (Vector3.Dot(toHand, -transform.forward) < -0.3f) continue;
            }

            _grabbingHand = hand;
            _grabbingHandId = hand.Id;
            _grabOffset = transform.position - palmPos;
            _grabAnchorHandPos = palmPos;
            _grabAnchorPaintingPos = transform.position;
            onGrabbed?.Invoke();
            SetState(State.Held);
            return;
        }
    }

    void TickHeld()
    {
        var hand = FindGrabbingHand();
        if (hand == null)
        {
            // 손이 사라짐 → 놓침으로 처리
            ReleaseGrab();
            return;
        }

        if (hand.GrabStrength < releaseStrengthThreshold)
        {
            ReleaseGrab();
            return;
        }

        // 위치 계산
        Vector3 targetPos;
        if (useFollowHandDirectly && targetCamera != null)
        {
            // 그림이 손에서 카메라 forward 방향으로 일정 거리 떨어진 위치에 위치
            Vector3 palmPos = hand.PalmPosition;
            targetPos = palmPos + targetCamera.transform.forward * paintingDistanceFromHand;
        }
        else
        {
            // 비례 확장 방식 (이전)
            Vector3 handDelta = (Vector3)hand.PalmPosition - _grabAnchorHandPos;
            targetPos = _grabAnchorPaintingPos + handDelta * Mathf.Max(handPositionScale, 0.0001f);
        }
        transform.position = Vector3.Lerp(transform.position, targetPos, positionSmoothing);

        // 회전: 카메라 정면 + 옵션으로 손목 roll
        Quaternion baseRot = LookAtCameraRotation();
        Quaternion targetRot = baseRot;
        if (useHandRoll && targetCamera != null)
        {
            // 카메라 forward 축을 기준으로 손의 up 벡터가 카메라 up에서 얼마나 회전돼있는지 추출
            Vector3 camFwd = targetCamera.transform.forward;
            Vector3 camUp = targetCamera.transform.up;
            Vector3 handUp = (Quaternion)hand.Rotation * Vector3.up;
            Vector3 projected = Vector3.ProjectOnPlane(handUp, camFwd);
            if (projected.sqrMagnitude > 0.0001f)
            {
                float roll = Vector3.SignedAngle(camUp, projected.normalized, camFwd);
                targetRot = baseRot * Quaternion.AngleAxis(roll, Vector3.forward);
            }
        }
        transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, rotationSmoothing);
    }

    void TickIdleBob()
    {
        float offset = Mathf.Sin(Time.time * idleBobSpeed) * idleBobAmplitude;
        Vector3 p = _idleAnchorPos;
        p.y += offset;
        transform.position = p;
        transform.rotation = Quaternion.Slerp(transform.rotation, LookAtCameraRotation(), rotationSmoothing);
    }

    void CheckAlignment()
    {
        if (IsAligned())
        {
            _snapAlignStartTime = Time.time;
            SetState(State.SnapAligning);
        }
    }

    void CheckAlignmentMaintained()
    {
        if (!IsAligned())
        {
            SetState(State.Held);
            return;
        }
        if (Time.time - _snapAlignStartTime >= snapHoldTime)
        {
            ConfirmSnap();
        }
    }

    bool IsAligned()
    {
        if (snapTarget == null) return false;

        if (useViewportSnap && targetCamera != null)
        {
            // 카메라 viewport에서 그림과 SnapTarget의 위치 + 깊이 매칭
            Vector3 paintingVP = targetCamera.WorldToViewportPoint(transform.position);
            Vector3 snapVP = targetCamera.WorldToViewportPoint(snapTarget.position);

            // 카메라 뒤면 매칭 안 됨
            if (paintingVP.z < 0f || snapVP.z < 0f) return false;

            float xy = Vector2.Distance(new Vector2(paintingVP.x, paintingVP.y), new Vector2(snapVP.x, snapVP.y));
            float depth = Mathf.Abs(paintingVP.z - snapVP.z);
            return xy <= viewportSnapRadius && depth <= viewportDepthTolerance;
        }

        // 기존 3D 거리 + 회전 매칭
        float dist = Vector3.Distance(transform.position, snapTarget.position);
        float angle = Quaternion.Angle(transform.rotation, snapTarget.rotation);
        return dist <= snapDistance && angle <= snapAngle;
    }

    void ConfirmSnap()
    {
        StartCoroutine(SnapLerpRoutine());
    }

    IEnumerator SnapLerpRoutine()
    {
        SetState(State.Snapped);
        // SnapTarget 위치/회전으로 짧게 lerp (0.2초)
        Vector3 startPos = transform.position;
        Quaternion startRot = transform.rotation;
        float dur = 0.2f;
        float elapsed = 0f;
        while (elapsed < dur)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / dur);
            float eased = 1f - Mathf.Pow(1f - t, 3f);
            transform.position = Vector3.Lerp(startPos, snapTarget.position, eased);
            transform.rotation = Quaternion.Slerp(startRot, snapTarget.rotation, eased);
            yield return null;
        }
        transform.position = snapTarget.position;
        transform.rotation = snapTarget.rotation;
        onSnapped?.Invoke();
    }

    void ReleaseGrab()
    {
        _grabbingHand = null;
        _grabbingHandId = -1;
        _idleAnchorPos = transform.position;
        onReleased?.Invoke();
        SetState(State.AwaitingGrab);
    }

    Hand FindGrabbingHand()
    {
        if (leapProvider == null || _grabbingHandId < 0) return null;
        var hands = leapProvider.CurrentFrame.Hands;
        for (int i = 0; i < hands.Count; i++)
        {
            if (hands[i].Id == _grabbingHandId)
            {
                _grabbingHand = hands[i];
                return _grabbingHand;
            }
        }
        return null;
    }

    // ──────────────────────────────────────────
    // 머티리얼 헬퍼
    // ──────────────────────────────────────────

    void SetAlpha(float a)
    {
        if (_renderer == null) return;
        Color c = _baseColor;
        c.a = Mathf.Clamp01(a);
        _renderer.GetPropertyBlock(_mpb);
        _mpb.SetColor(_activeColorProp, c);
        _renderer.SetPropertyBlock(_mpb);
    }

    void SetHaloAlpha(float a)
    {
        if (haloRenderer == null) return;
        var mpb = new MaterialPropertyBlock();
        haloRenderer.GetPropertyBlock(mpb);
        int prop = haloRenderer.sharedMaterial != null && haloRenderer.sharedMaterial.HasProperty("_BaseColor")
            ? PropBaseColor : PropColor;
        Color c = haloIdleTint;
        c.a = Mathf.Clamp01(a);
        mpb.SetColor(prop, c);
        haloRenderer.SetPropertyBlock(mpb);
    }

    void PulseHalo(Color tint, float baseAlpha, float pulseAmount)
    {
        if (haloRenderer == null) return;
        float pulse = baseAlpha + Mathf.Sin(Time.time * haloPulseSpeed) * pulseAmount;
        var mpb = new MaterialPropertyBlock();
        haloRenderer.GetPropertyBlock(mpb);
        int prop = haloRenderer.sharedMaterial != null && haloRenderer.sharedMaterial.HasProperty("_BaseColor")
            ? PropBaseColor : PropColor;
        Color c = tint;
        c.a = Mathf.Clamp01(pulse);
        mpb.SetColor(prop, c);
        haloRenderer.SetPropertyBlock(mpb);
    }

    Quaternion LookAtCameraRotation()
    {
        if (targetCamera == null) return Quaternion.identity;
        Vector3 toCam = targetCamera.transform.position - transform.position;
        if (toCam.sqrMagnitude < 0.0001f) return transform.rotation;
        // Unity Quad의 visible face는 transform.back(-Z) 방향이므로
        // Quad의 -Z가 카메라를 향하게 = transform.forward를 카메라 반대 방향으로
        return Quaternion.LookRotation(-toCam.normalized, targetCamera.transform.up);
    }

#if UNITY_EDITOR
    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0f, 1f, 0.5f, 0.4f);
        Gizmos.DrawWireSphere(transform.position, grabRadius);
        if (snapTarget != null)
        {
            Gizmos.color = new Color(1f, 0.8f, 0f, 0.6f);
            Gizmos.DrawWireSphere(snapTarget.position, snapDistance);
            Gizmos.DrawLine(transform.position, snapTarget.position);
        }
    }
#endif
}
