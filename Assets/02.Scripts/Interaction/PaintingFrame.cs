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

    [Header("Hand Input")]
    [Tooltip("손 입력 소스 (IHandInputSource). 비워두면 자동으로 활성 소스 검색.\n" +
             "씬에 LeapHandInput + MouseHandInput 둘 다 있으면 MouseHandInput.active 토글로 전환 가능.")]
    public MonoBehaviour handInputComponent;
    [Tooltip("(레거시) 비워두면 자동 검색. handInputComponent가 우선.")]
    public LeapProvider leapProvider;
    IHandInputSource _handInput;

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
    [Tooltip("주먹을 편(grab<release) 상태가 이 시간(초) 이상 지속돼야 놓는다. 순간 떨림 무시.")]
    public float releaseGraceTime = 0.18f;
    [Tooltip("손 추적이 끊긴(invalid) 상태가 이 시간(초) 이상 지속돼야 놓는다. 짧은 트래킹 블립으론 그림이 안 떨어지게 — 주먹을 펴는 것만이 정상 놓기. (가장자리 추적 불안정 대응)")]
    public float invalidReleaseTimeout = 1.0f;
    [Tooltip("페이드인 직후 우발 잡기 방지 (초)")]
    public float grabActivationDelay = 0.3f;

    [Header("Snap 임계값")]
    [Tooltip("창틀에서 그림까지 (m, useViewportSnap=false 일 때)")]
    public float snapDistance = 0.12f;
    [Tooltip("정렬 각도 (도)")]
    public float snapAngle = 15f;
    [Tooltip("정렬 유지 시간 (초). 0이면 시간 hold 없이 손 펴기로만 스냅")]
    public float snapHoldTime = 0f;

    [Header("Snap 트리거 — 손 펴기")]
    [Tooltip("정렬 후 손 펴서 스냅 — 사용자가 의식적으로 풀어놓을 때 풍경 등장 (차경 정신)")]
    public bool snapOnHandRelease = true;
    [Tooltip("정렬 후 grab 강도가 이 값 아래로 떨어지면 스냅 (손을 펴는 동작)")]
    [Range(0f, 1f)] public float snapReleaseGrabThreshold = 0.45f;

    [Header("Fade")]
    [Tooltip("그림 등장 시간 (초)")]
    public float fadeInDuration = 1.2f;
    [Tooltip("그림 사라지는 시간 (초)")]
    public float fadeOutDuration = 0.8f;
    [Tooltip("페이드인 시 마법 입자 효과를 재생한다. 끄면 입자 없이 알파 페이드만 (차경 계절 그림 등).")]
    public bool playEntranceParticles = true;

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
    [Tooltip("잡힌 직후 그림이 손→카메라 정면으로 부드럽게 들어 올라가는 시간 (초)")]
    public float liftAfterGrabDuration = 0.6f;
    [Tooltip("잡힌 직후 그림이 손에서 카메라 정면으로 들리는 추가 거리 (m)")]
    public float liftAfterGrabExtra = 0.15f;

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

    [Header("정렬 가이드 (창문에 표시되는 윤곽선)")]
    [Tooltip("창문 위치에 표시되는 반투명 가이드 Renderer. 그림과 같은 크기 Quad 권장.\n" +
             "그림이 정렬에 가까이 갈수록 강해지고, 스냅 후 사라짐.")]
    public Renderer snapGuideRenderer;
    [Tooltip("AwaitingGrab/Held 기본 알파")]
    [Range(0f, 1f)] public float guideBaseAlpha = 0.15f;
    [Tooltip("정렬에 가까울 때 최대 알파")]
    [Range(0f, 1f)] public float guideMaxAlpha = 0.6f;
    public Color guideTint = new Color(1f, 0.9f, 0.6f, 1f);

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
    Quaternion _idleStartRot;        // 시작 시 그림 회전 (마루 위 비스듬한 자세)
    Vector3 _grabOffset;
    Vector3 _grabAnchorHandPos;
    Vector3 _grabAnchorPaintingPos;
    float _stateEnteredAt;
    float _snapAlignStartTime;
    bool _grabbingLeftHand;
    float _releaseLowSince = -1f;   // 주먹을 펴기 시작한 시각 (놓침 유예 판정용). -1 = 정상 grab 중.
    float _invalidSince = -1f;      // 손 추적이 끊긴 시각 (놓침 판정용). -1 = 추적 정상.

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

        // 손 입력 소스 결정 (우선순위: handInputComponent → 씬 검색 → LeapProvider 어댑터)
        ResolveHandInputSource();

        if (targetCamera == null) targetCamera = Camera.main;

        _idleAnchorPos = transform.position;
        _idleStartRot = transform.rotation; // 시작 회전 기억 (마루 위 비스듬)
        _homePos = transform.position;       // 진짜 원위치 (release 시 복귀용)
        _homeRot = transform.rotation;
        _homeScale = transform.localScale;
        // 초기 알파를 1로 두어 BeginFadeIn 이 호출되지 않아도 그림이 보이도록.
        // BeginFadeIn 이 호출되면 코루틴 내에서 다시 알파 0→1 lerp 됨.
        SetAlpha(1f);
        SetHaloAlpha(0f);
    }

    // Cached sources (씬 검색 한 번만 — 매 프레임 호출 시 부담 방지)
    MouseHandInput _cachedMouseInput;
    LeapHandInput _cachedLeapInput;

    void ResolveHandInputSource()
    {
        // 1. Inspector에서 명시 set된 컴포넌트가 활성이면 우선
        if (handInputComponent is IHandInputSource explicitSrc && explicitSrc.IsActive)
        {
            _handInput = explicitSrc;
            return;
        }

        // 2. Cached MouseHandInput — Mouse가 활성이면 사용
        if (_cachedMouseInput == null) _cachedMouseInput = FindObjectOfType<MouseHandInput>(true);
        if (_cachedMouseInput != null && _cachedMouseInput.IsActive)
        {
            _handInput = _cachedMouseInput;
            return;
        }

        // 3. Cached LeapHandInput — Mouse 비활성 시 Leap 사용
        if (_cachedLeapInput == null) _cachedLeapInput = FindObjectOfType<LeapHandInput>(true);
        if (_cachedLeapInput != null && _cachedLeapInput.IsActive)
        {
            _handInput = _cachedLeapInput;
            return;
        }

        // 4. 최후 fallback — LeapProvider 어댑터 자동 생성 (한 번만)
        var existingAdapter = GetComponent<LeapHandInput>();
        if (existingAdapter != null)
        {
            _handInput = existingAdapter;
            return;
        }
        if (leapProvider == null) leapProvider = FindObjectOfType<LeapProvider>();
        if (leapProvider != null)
        {
            var adapter = gameObject.AddComponent<LeapHandInput>();
            adapter.leapProvider = leapProvider;
            _handInput = adapter;
            return;
        }

        _handInput = null;
    }

    void Update()
    {
        if (GuideInputGate.IsLocked) return;

        // 손 입력 소스가 비활성화됐으면 (사용자가 MouseHandInput 컴포넌트 끄는 등) 재검색
        if (_handInput == null || !_handInput.IsActive)
            ResolveHandInputSource();

        switch (CurrentState)
        {
            case State.AwaitingGrab:
                TickAwaitingGrab();
                TickIdleBob();
                // 손 접근에 따라 후광이 강해짐 (그림이 "잡아주세요" 호소)
                {
                    float hp = ComputeHandProximity();
                    Color tint = Color.Lerp(haloIdleTint, haloSnapTint, hp * 0.6f);
                    float alpha = Mathf.Lerp(haloIdleAlpha, haloIdleAlpha + 0.35f, hp);
                    float pulseAmt = Mathf.Lerp(0.1f, 0.25f, hp);
                    float speed = Mathf.Lerp(haloPulseSpeed, haloPulseSpeed * 1.8f, hp);
                    PulseHalo(tint, alpha, pulseAmt, speed);
                }
                UpdateSnapGuide(0f);
                break;
            case State.Held:
                TickHeld();
                CheckAlignment();
                PulseHaloByProximity();
                UpdateSnapGuide(ComputeProximity());  // 거리에 따라 강해짐
                break;
            case State.SnapAligning:
                TickHeld();
                CheckAlignmentMaintained();
                PulseHalo(haloSnapTint, haloSnapTint.a, 0.3f, haloPulseSpeed * 2.5f);
                UpdateSnapGuide(1f);  // 최대 알파 + 강한 펄스
                break;
            case State.Snapped:
                PulseHalo(haloSnapTint, haloSnapTint.a, 0.4f, haloPulseSpeed * 3f);
                UpdateSnapGuide(0f);  // 스냅 후 사라짐 (그림이 채움)
                break;
            case State.FadingOut:
            case State.Done:
                UpdateSnapGuide(0f);
                break;
        }
    }

    /// <summary>
    /// 그림이 SnapTarget에 얼마나 가까운지 0~1로 반환.
    /// PulseHaloByProximity와 UpdateSnapGuide에서 공유.
    /// </summary>
    float ComputeProximity()
    {
        if (snapTarget == null) return 0f;

        if (useViewportSnap && targetCamera != null)
        {
            Vector3 pVP = targetCamera.WorldToViewportPoint(transform.position);
            Vector3 sVP = targetCamera.WorldToViewportPoint(snapTarget.position);
            if (pVP.z <= 0 || sVP.z <= 0) return 0f;
            float dist2D = Vector2.Distance(new Vector2(pVP.x, pVP.y), new Vector2(sVP.x, sVP.y));
            float maxRange = viewportSnapRadius * 4f;
            return 1f - Mathf.Clamp01((dist2D - viewportSnapRadius) / (maxRange - viewportSnapRadius));
        }
        else
        {
            float dist = Vector3.Distance(transform.position, snapTarget.position);
            float maxRange = snapDistance * 4f;
            return 1f - Mathf.Clamp01((dist - snapDistance) / (maxRange - snapDistance));
        }
    }

    /// <summary>
    /// 가이드 Quad 알파 업데이트. proximity 0=기본, 1=최대.
    /// AwaitingGrab(proximity=0)에선 살짝 펄스해서 "여기로 가져와봐" 시각 단서.
    /// </summary>
    void UpdateSnapGuide(float proximity)
    {
        if (snapGuideRenderer == null) return;

        float alpha;
        if (CurrentState == State.AwaitingGrab)
        {
            // 살짝 펄스 (사용자 주의 유도)
            alpha = guideBaseAlpha + Mathf.Sin(Time.time * 1.5f) * 0.05f;
        }
        else if (CurrentState == State.Held)
        {
            alpha = Mathf.Lerp(guideBaseAlpha, guideMaxAlpha, proximity);
        }
        else if (CurrentState == State.SnapAligning)
        {
            // 빠른 펄스
            float pulse = guideMaxAlpha + Mathf.Sin(Time.time * 8f) * 0.15f;
            alpha = Mathf.Clamp01(pulse);
        }
        else
        {
            alpha = 0f;
        }

        Color c = guideTint;
        c.a = alpha;
        var mpb = new MaterialPropertyBlock();
        snapGuideRenderer.GetPropertyBlock(mpb);
        int prop = snapGuideRenderer.sharedMaterial != null && snapGuideRenderer.sharedMaterial.HasProperty("_BaseColor")
            ? PropBaseColor : PropColor;
        mpb.SetColor(prop, c);
        snapGuideRenderer.SetPropertyBlock(mpb);
    }

    /// <summary>
    /// Held 상태에서 정렬에 가까울수록 후광이 푸른빛 → 골드빛으로 변하고 펄스 빨라짐.
    /// </summary>
    void PulseHaloByProximity()
    {
        float proximity = ComputeProximity();
        Color color = Color.Lerp(haloIdleTint, haloSnapTint, proximity);
        float alpha = Mathf.Lerp(haloIdleAlpha, haloSnapTint.a, proximity);
        float pulseAmt = Mathf.Lerp(0.1f, 0.35f, proximity);
        float speed = Mathf.Lerp(haloPulseSpeed, haloPulseSpeed * 2.5f, proximity);
        PulseHalo(color, alpha, pulseAmt, speed);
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
        _grabbingLeftHand = false;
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
        // 시작 위치/회전 캐시 (마루 위 비스듬한 자세 유지)
        _idleAnchorPos = transform.position;
        _idleStartRot = transform.rotation;

        // 마법 효과 — 빛 입자가 외곽에서 그림 중심으로 모임 (ParticleSystem 기반)
        if (playEntranceParticles)
            StartCoroutine(MagicEntranceFxAdvanced(fadeInDuration));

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

    /// <summary>
    /// 그림 페이드인 동안 3단계 마법 효과 — spiral converge + ambient halo + surface emergence
    /// </summary>
    IEnumerator MagicEntranceFxAdvanced(float duration)
    {
        float radius = Mathf.Max(transform.localScale.x, transform.localScale.y) * 1.5f;

        // ── 1. Outer ambient drift (페이드인 처음부터, 큰 부드러운 빛이 떠다님) ──
        ParticleEffects.CreateBurst(transform.position, new ParticleEffects.BurstParams
        {
            name = "EntranceAmbient",
            count = 14,
            duration = duration * 0.6f,                     // 천천히 spawn
            particleLifetime = duration * 0.95f,
            speedMin = 0.05f, speedMax = 0.2f,              // 거의 정지 (떠다님)
            sizeMin = 0.14f, sizeMax = 0.28f,               // 큰 부드러운 빛
            shapeRadius = radius * 0.9f,                    // 그림 주변
            gravity = -0.02f,                                // 살짝 떠오름
            color = new Color(1.3f, 1.1f, 0.75f, 0.55f),    // 부드러운 황금
            shape = ParticleSystemShapeType.Sphere,
            useTrail = false
        });

        // ── 2. Spiral converge (외곽 → 중심으로 회전하며 모임) ──
        var convergeFx = ParticleEffects.CreateConvergeFx(transform, new ParticleEffects.ConvergeParams
        {
            name = "EntranceConverge",
            count = 36,                                      // 더 많은 입자
            duration = duration * 0.5f,
            particleLifetime = duration * 0.85f,
            outerRadius = radius * 1.2f,                     // 더 멀리서 출발
            sizeMin = 0.035f,
            sizeMax = 0.085f,
            color = new Color(1.8f, 1.4f, 0.7f, 1f)         // HDR 황금
        });
        // spiral 강도 키워서 회전하며 모임
        var attractor = convergeFx.GetComponent<ParticleConvergeAttractor>();
        if (attractor != null)
        {
            attractor.spiralStrength = 4.5f;                // 강한 spiral
            attractor.attractStrength = 5f;
            attractor.damping = 0.94f;
        }

        // ── 3. Surface emergence — 페이드인 중반 후 그림 표면에서 작은 별빛 솟아남 ──
        yield return new WaitForSeconds(duration * 0.55f);
        Vector3 surfacePos = transform.position + transform.forward * 0.01f;
        ParticleEffects.CreateBurst(surfacePos, new ParticleEffects.BurstParams
        {
            name = "EntranceSparkles",
            count = 28,
            duration = duration * 0.35f,
            particleLifetime = duration * 0.6f,
            speedMin = 0.1f, speedMax = 0.4f,
            sizeMin = 0.015f, sizeMax = 0.045f,             // 작은 별빛
            shapeRadius = Mathf.Max(transform.localScale.x, transform.localScale.y) * 0.55f,
            gravity = -0.1f,                                // 위로 떠오름
            color = new Color(2.6f, 2.1f, 1.3f, 1f),        // HDR 노란 sparkle (Bloom 강함)
            shape = ParticleSystemShapeType.Sphere,
            useTrail = false
        });
    }

    /// <summary>
    /// (구) sphere mesh 기반 효과 — 더 이상 사용 안 함, ParticleEffects 사용
    /// </summary>
    IEnumerator MagicEntranceFx(float duration)
    {
        const int count = 16;
        float radius = Mathf.Max(transform.localScale.x, transform.localScale.y) * 0.7f;
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Unlit/Color");

        var spheres = new GameObject[count];
        var startPositions = new Vector3[count];

        for (int i = 0; i < count; i++)
        {
            var s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            s.name = "MagicParticle";
            var col = s.GetComponent<Collider>();
            if (col != null) Destroy(col);
            s.transform.localScale = Vector3.one * 0.025f;
            float angle = (i / (float)count) * Mathf.PI * 2f + Random.Range(-0.2f, 0.2f);
            float r0 = radius * Random.Range(1.3f, 1.8f);
            Vector3 dir = transform.right * Mathf.Cos(angle) + transform.up * Mathf.Sin(angle);
            startPositions[i] = transform.position + dir * r0;
            s.transform.position = startPositions[i];

            var rend = s.GetComponent<Renderer>();
            var m = new Material(shader);
            Color c = new Color(1f, 0.95f, 0.7f, 0.8f);
            m.color = c;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
            if (m.HasProperty("_SrcBlend")) m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
            if (m.HasProperty("_ZWrite")) m.SetInt("_ZWrite", 0);
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            rend.sharedMaterial = m;
            spheres[i] = s;
        }

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float ease = t * t; // 가속하며 모임
            for (int i = 0; i < count; i++)
            {
                if (spheres[i] == null) continue;
                spheres[i].transform.position = Vector3.Lerp(startPositions[i], transform.position, ease);
                float alpha = (1f - t) * 0.8f;
                Color c = new Color(1f, 0.95f, 0.7f, alpha);
                var r = spheres[i].GetComponent<Renderer>();
                var mpb = new MaterialPropertyBlock();
                r.GetPropertyBlock(mpb);
                mpb.SetColor("_BaseColor", c);
                r.SetPropertyBlock(mpb);
            }
            yield return null;
        }
        for (int i = 0; i < count; i++)
            if (spheres[i] != null) Destroy(spheres[i]);
    }

    /// <summary>
    /// 그림이 잡힌 직후 짧은 탄성 진동 + 빛 펄스 (그림이 깨어남).
    /// </summary>
    IEnumerator GrabPopFx()
    {
        Vector3 baseScale = transform.localScale;
        Vector3 pos = transform.position;

        // ── 1. Core flash — 빠른 황금빛 사방 폭발 ──
        ParticleEffects.CreateBurst(pos, new ParticleEffects.BurstParams
        {
            name = "GrabCore",
            count = 18,
            duration = 0.05f,
            particleLifetime = 0.55f,
            speedMin = 1.2f, speedMax = 2.2f,
            sizeMin = 0.04f, sizeMax = 0.09f,
            shapeRadius = 0.02f,
            gravity = 0f,
            color = new Color(2.2f, 1.5f, 0.6f, 1f), // HDR 황금 (Bloom 강하게)
            shape = ParticleSystemShapeType.Sphere,
            useTrail = false
        });

        // ── 2. Soft halo — 큰 부드러운 빛, 천천히 떠오름 ──
        ParticleEffects.CreateBurst(pos, new ParticleEffects.BurstParams
        {
            name = "GrabHalo",
            count = 8,
            duration = 0.08f,
            particleLifetime = 1.3f,
            speedMin = 0.2f, speedMax = 0.5f,
            sizeMin = 0.18f, sizeMax = 0.32f,
            shapeRadius = 0.08f,
            gravity = -0.25f,                          // 위로 떠오름
            color = new Color(1.5f, 1.3f, 0.9f, 0.7f), // 부드러운 미백색
            shape = ParticleSystemShapeType.Sphere,
            useTrail = false
        });

        // ── 3. Surface sparkles — 그림 표면에서 작은 별빛 반짝임 ──
        Vector3 surfacePos = pos + transform.forward * 0.01f; // 그림 면 살짝 앞
        ParticleEffects.CreateBurst(surfacePos, new ParticleEffects.BurstParams
        {
            name = "GrabSparkles",
            count = 22,
            duration = 0.4f,                            // 0.4초 동안 천천히 spawn
            particleLifetime = 1.0f,
            speedMin = 0.15f, speedMax = 0.5f,
            sizeMin = 0.015f, sizeMax = 0.04f,         // 매우 작음 (별빛)
            shapeRadius = Mathf.Max(transform.localScale.x, transform.localScale.y) * 0.5f,
            gravity = -0.15f,
            color = new Color(2.5f, 2.0f, 1.2f, 1f),    // HDR 노란 sparkle
            shape = ParticleSystemShapeType.Sphere,
            useTrail = false
        });

        float duration = 0.3f;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float factor;
            if (t < 0.4f) factor = Mathf.Lerp(1f, 1.15f, t / 0.4f);
            else if (t < 0.7f) factor = Mathf.Lerp(1.15f, 0.92f, (t - 0.4f) / 0.3f);
            else factor = Mathf.Lerp(0.92f, 1f, (t - 0.7f) / 0.3f);
            transform.localScale = baseScale * factor;
            yield return null;
        }
        transform.localScale = baseScale;
    }

    /// <summary>
    /// 잡힌 순간 그림 위치에서 황금빛이 사방으로 짧게 펄스 — "그림이 깨어남".
    /// </summary>
    IEnumerator GrabLightPulse(Vector3 worldPos)
    {
        const int count = 10;
        const float radius = 0.5f;
        const float duration = 0.6f;
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Unlit/Color");

        var spheres = new GameObject[count];
        var directions = new Vector3[count];
        Color warmGold = new Color(1f, 0.92f, 0.7f, 0.9f);

        for (int i = 0; i < count; i++)
        {
            var s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            s.name = "GrabPulse";
            var col = s.GetComponent<Collider>();
            if (col != null) Destroy(col);
            s.transform.position = worldPos;
            s.transform.localScale = Vector3.one * 0.04f;
            var r = s.GetComponent<Renderer>();
            var m = new Material(shader);
            m.color = warmGold;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", warmGold);
            if (m.HasProperty("_SrcBlend")) m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
            if (m.HasProperty("_ZWrite")) m.SetInt("_ZWrite", 0);
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            r.sharedMaterial = m;
            spheres[i] = s;
            float angle = (i / (float)count) * Mathf.PI * 2f;
            directions[i] = transform.right * Mathf.Cos(angle) + transform.up * Mathf.Sin(angle);
        }

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float ease = 1f - Mathf.Pow(1f - t, 3f);
            float alpha = Mathf.Pow(1f - t, 1.5f);
            for (int i = 0; i < count; i++)
            {
                if (spheres[i] == null) continue;
                spheres[i].transform.position = worldPos + directions[i] * radius * ease;
                var r = spheres[i].GetComponent<Renderer>();
                Color c = warmGold;
                c.a = alpha;
                var mpb = new MaterialPropertyBlock();
                r.GetPropertyBlock(mpb);
                mpb.SetColor("_BaseColor", c);
                r.SetPropertyBlock(mpb);
            }
            yield return null;
        }
        for (int i = 0; i < count; i++)
            if (spheres[i] != null) Destroy(spheres[i]);
    }

    IEnumerator FadeOutRoutine()
    {
        SetState(State.FadingOut);
        float startAlpha = _baseColor.a;
        Vector3 fixedScale = transform.localScale; // 스냅된 크기 그대로 유지 (SnapGuide 크기와 일치)
        float elapsed = 0f;
        while (elapsed < fadeOutDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / fadeOutDuration);
            float eased = t * t; // EaseInQuad
            SetAlpha(Mathf.Lerp(startAlpha, 0f, eased));
            SetHaloAlpha(Mathf.Lerp(haloSnapTint.a, 0f, eased));
            // 크기 변경 없이 그 자리에서 그대로 사라짐 (창에 녹아드는 느낌)
            transform.localScale = fixedScale;
            yield return null;
        }
        transform.localScale = fixedScale;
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

    /// <summary>외부(SeasonSwitcher)에서 grab을 막을 때 true. 손이 향하지 않은 그림 잠금용.</summary>
    [System.NonSerialized] public bool grabLocked = false;

    void TickAwaitingGrab()
    {
        if (grabLocked) return;
        if (Time.time - _stateEnteredAt < grabActivationDelay) return;
        if (_handInput == null) ResolveHandInputSource();
        if (_handInput == null) return;

        // 양손 검사 — 먼저 valid + grab strength 만족하는 손 사용
        TryGrabHand(_handInput.GetRightHand(), isLeft: false);
        if (CurrentState != State.AwaitingGrab) return; // 이미 잡힘
        TryGrabHand(_handInput.GetLeftHand(), isLeft: true);
    }

    void TryGrabHand(HandInputData hand, bool isLeft)
    {
        if (!hand.isValid) return;
        if (hand.grabStrength < grabStrengthThreshold) return;

        Vector3 palmPos = hand.worldPosition;

        if (useCameraSpaceGrab && targetCamera != null)
        {
            Vector3 camLocal = targetCamera.transform.InverseTransformPoint(palmPos);
            if (camLocal.z < 0f || camLocal.z > cameraSpaceGrabReach) return;
            if (Mathf.Abs(camLocal.x) > cameraSpaceGrabRadius) return;
            if (Mathf.Abs(camLocal.y) > cameraSpaceGrabRadius) return;
        }
        else
        {
            float dist = Vector3.Distance(transform.position, palmPos);
            if (dist > grabRadius) return;
            Vector3 toHand = (palmPos - transform.position).normalized;
            if (Vector3.Dot(toHand, -transform.forward) < -0.3f) return;
        }

        _grabbingLeftHand = isLeft;
        _grabOffset = transform.position - palmPos;
        _grabAnchorHandPos = palmPos;
        _grabAnchorPaintingPos = transform.position;
        onGrabbed?.Invoke();
        StartCoroutine(GrabPopFx());
        _releaseLowSince = -1f;
        _invalidSince = -1f;
        SetState(State.Held);
    }

    void TickHeld()
    {
        if (_handInput == null || !_handInput.IsActive) ResolveHandInputSource();

        // 1) 입력 소스가 잠깐 사라지거나(컴포넌트 토글 등) 손 추적이 끊기면(invalid) 즉시 놓지 않고 위치 유지.
        //    아주 오래(invalidReleaseTimeout) 지속될 때만 놓는다. 손은 그대로 주먹인데 추적/입력만 끊긴 경우 대응.
        //    → 오직 '주먹을 펴는 것'만이 정상 놓기가 되도록.
        HandInputData hand = _handInput != null
            ? (_grabbingLeftHand ? _handInput.GetLeftHand() : _handInput.GetRightHand())
            : default;
        bool tracked = _handInput != null && hand.isValid;
        if (!tracked)
        {
            if (_invalidSince < 0f) _invalidSince = Time.time;
            if (Time.time - _invalidSince >= invalidReleaseTimeout) { ReleaseGrab(); return; }
            return;   // 위치 유지하고 복귀 대기
        }
        _invalidSince = -1f;

        // 2) 유효한 손: 주먹을 펴야(grab < release) 놓인다. SnapAligning에선 손펴기=스냅 트리거라 제외.
        if (CurrentState != State.SnapAligning && hand.grabStrength < releaseStrengthThreshold)
        {
            if (_releaseLowSince < 0f) _releaseLowSince = Time.time;
            if (Time.time - _releaseLowSince >= releaseGraceTime) { ReleaseGrab(); return; }
        }
        else
        {
            _releaseLowSince = -1f;   // 다시 꽉 쥠 → 유예 타이머 리셋
        }

        // 위치 계산
        Vector3 targetPos;
        if (useFollowHandDirectly && targetCamera != null)
        {
            // 잡힌 직후 시간에 따라 손→카메라 정면 거리가 늘어남 (들어 올리는 효과)
            float timeSinceGrab = Time.time - _stateEnteredAt;
            float liftT = Mathf.Clamp01(timeSinceGrab / Mathf.Max(liftAfterGrabDuration, 0.01f));
            float liftEase = 1f - Mathf.Pow(1f - liftT, 3f); // EaseOutCubic
            float currentDistance = paintingDistanceFromHand + liftAfterGrabExtra * liftEase;
            targetPos = hand.worldPosition + targetCamera.transform.forward * currentDistance;
        }
        else
        {
            Vector3 handDelta = hand.worldPosition - _grabAnchorHandPos;
            targetPos = _grabAnchorPaintingPos + handDelta * Mathf.Max(handPositionScale, 0.0001f);
        }
        transform.position = Vector3.Lerp(transform.position, targetPos, positionSmoothing);

        // 회전
        Quaternion baseRot = LookAtCameraRotation();
        Quaternion targetRot = baseRot;
        if (useHandRoll && targetCamera != null)
        {
            Vector3 camFwd = targetCamera.transform.forward;
            Vector3 camUp = targetCamera.transform.up;
            Vector3 handUp = hand.rotation * Vector3.up;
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
        // 손 접근 감지
        float handProximity = ComputeHandProximity();

        // 호흡
        float breath = Mathf.Sin(Time.time * idleBobSpeed) * idleBobAmplitude;
        float lift = handProximity * 0.08f; // 손 가까이면 최대 8cm 들림

        // 손이 매우 가까울 때 (proximity > 0.6) 그림이 손 방향으로 살짝 끌림
        Vector3 anchorPos = _idleAnchorPos;
        if (handProximity > 0.6f && _handInput != null)
        {
            var r = _handInput.GetRightHand();
            var l = _handInput.GetLeftHand();
            Vector3? handPos = null;
            float bestDist = float.MaxValue;
            if (r.isValid) { float d = Vector3.Distance(_idleAnchorPos, r.worldPosition); if (d < bestDist) { handPos = r.worldPosition; bestDist = d; } }
            if (l.isValid) { float d = Vector3.Distance(_idleAnchorPos, l.worldPosition); if (d < bestDist) { handPos = l.worldPosition; bestDist = d; } }
            if (handPos.HasValue)
            {
                // proximity 0.6→1.0 매핑: 0→0.1 거리 끌림
                float attractT = Mathf.InverseLerp(0.6f, 1f, handProximity);
                anchorPos = Vector3.Lerp(_idleAnchorPos, handPos.Value, attractT * 0.18f);
            }
        }

        Vector3 p = anchorPos;
        p.y += breath + lift;
        transform.position = p;

        // 회전: 손 가까울수록 정면 향함
        Quaternion target = Quaternion.Slerp(_idleStartRot, LookAtCameraRotation(), handProximity * 0.5f);
        transform.rotation = Quaternion.Slerp(transform.rotation, target, rotationSmoothing);
    }

    /// <summary>
    /// 가장 가까운 손이 그림에서 얼마나 가까운지 0~1로 반환.
    /// 그림 발견/접근 단계의 시각 피드백에 사용.
    /// </summary>
    float ComputeHandProximity()
    {
        if (_handInput == null) return 0f;
        float minDist = float.MaxValue;
        var r = _handInput.GetRightHand();
        if (r.isValid)
        {
            float d = Vector3.Distance(transform.position, r.worldPosition);
            if (d < minDist) minDist = d;
        }
        var l = _handInput.GetLeftHand();
        if (l.isValid)
        {
            float d = Vector3.Distance(transform.position, l.worldPosition);
            if (d < minDist) minDist = d;
        }
        if (minDist == float.MaxValue) return 0f;
        // 1.0m 멀리=0, grabRadius 가까이=1
        return 1f - Mathf.Clamp01((minDist - grabRadius) / (1.0f - grabRadius));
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

        // 트리거 1: 손 펴기 (사용자가 의식적으로 풀어놓음) — 차경 정신
        if (snapOnHandRelease && _handInput != null)
        {
            HandInputData hand = _grabbingLeftHand ? _handInput.GetLeftHand() : _handInput.GetRightHand();
            if (hand.isValid && hand.grabStrength < snapReleaseGrabThreshold)
            {
                ConfirmSnap();
                return;
            }
        }

        // 트리거 2: 시간 hold (snapHoldTime > 0 일 때만)
        if (snapHoldTime > 0f && Time.time - _snapAlignStartTime >= snapHoldTime)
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
        // SnapTarget 위치/회전/크기로 짧게 lerp (0.25초)
        Vector3 startPos = transform.position;
        Quaternion startRot = transform.rotation;
        Vector3 startScale = transform.localScale;

        // 타겟 scale: SnapGuide가 있으면 그 크기로 변환 (창문 정확한 크기와 일치)
        Vector3 targetScale = startScale;
        if (snapGuideRenderer != null)
        {
            Vector3 guideWorldScale = snapGuideRenderer.transform.lossyScale;
            Vector3 parentScale = transform.parent != null ? transform.parent.lossyScale : Vector3.one;
            targetScale = new Vector3(
                guideWorldScale.x / Mathf.Max(parentScale.x, 0.0001f),
                guideWorldScale.y / Mathf.Max(parentScale.y, 0.0001f),
                startScale.z  // 두께는 그림 원본 유지
            );
        }

        float dur = 0.25f;
        float elapsed = 0f;
        while (elapsed < dur)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / dur);
            float eased = 1f - Mathf.Pow(1f - t, 3f);
            transform.position = Vector3.Lerp(startPos, snapTarget.position, eased);
            transform.rotation = Quaternion.Slerp(startRot, snapTarget.rotation, eased);
            transform.localScale = Vector3.Lerp(startScale, targetScale, eased);
            yield return null;
        }
        transform.position = snapTarget.position;
        transform.rotation = snapTarget.rotation;
        transform.localScale = targetScale;
        onSnapped?.Invoke();
    }

    [Header("놓았을 때 (창문에 스냅 안 하고 release)")]
    [Tooltip("true면 그냥 놓았을 때 원래 위치로 부드럽게 복귀.")]
    public bool returnToHomeOnRelease = true;
    [Tooltip("원위치 복귀 시간 (초).")]
    public float returnDuration = 0.4f;

    Vector3 _homePos;
    Quaternion _homeRot;
    Vector3 _homeScale;
    Coroutine _returnRoutine;

    void ReleaseGrab()
    {
        _releaseLowSince = -1f;
        _invalidSince = -1f;
        onReleased?.Invoke();

        if (returnToHomeOnRelease)
        {
            if (_returnRoutine != null) StopCoroutine(_returnRoutine);
            _returnRoutine = StartCoroutine(ReturnHomeRoutine());
        }
        else
        {
            _idleAnchorPos = transform.position;
            SetState(State.AwaitingGrab);
        }
    }

    /// <summary>그림을 원래 위치/회전으로 부드럽게 되돌린 뒤 AwaitingGrab 복귀.</summary>
    IEnumerator ReturnHomeRoutine()
    {
        SetState(State.FadingIn); // grab/idle tick 중단용 임시 상태
        Vector3 p0 = transform.position;
        Quaternion r0 = transform.rotation;
        Vector3 s0 = transform.localScale;
        float dur = Mathf.Max(0.01f, returnDuration);
        float t = 0f;
        while (t < dur)
        {
            t += Time.deltaTime;
            float e = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / dur), 3f); // EaseOutCubic
            transform.position = Vector3.Lerp(p0, _homePos, e);
            transform.rotation = Quaternion.Slerp(r0, _homeRot, e);
            transform.localScale = Vector3.Lerp(s0, _homeScale, e);
            yield return null;
        }
        transform.position = _homePos;
        transform.rotation = _homeRot;
        transform.localScale = _homeScale;
        _idleAnchorPos = _homePos;
        _idleStartRot = _homeRot;
        _returnRoutine = null;
        SetState(State.AwaitingGrab);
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

    void PulseHalo(Color tint, float baseAlpha, float pulseAmount, float speedOverride = -1f)
    {
        if (haloRenderer == null) return;
        float speed = speedOverride > 0f ? speedOverride : haloPulseSpeed;
        float pulse = baseAlpha + Mathf.Sin(Time.time * speed) * pulseAmount;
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
        Camera cam = targetCamera != null ? targetCamera : Camera.main;

        // ─── 잡기 영역 시각화 ───
        if (useCameraSpaceGrab && cam != null)
        {
            // 카메라 정면 박스: z 0~Reach, x/y ±Radius
            var oldMatrix = Gizmos.matrix;
            Gizmos.matrix = cam.transform.localToWorldMatrix;

            // 채워진 박스 (반투명)
            Gizmos.color = new Color(0.3f, 0.9f, 1f, 0.08f);
            Vector3 center = new Vector3(0f, 0f, cameraSpaceGrabReach * 0.5f);
            Vector3 size = new Vector3(cameraSpaceGrabRadius * 2f, cameraSpaceGrabRadius * 2f, cameraSpaceGrabReach);
            Gizmos.DrawCube(center, size);

            // 윤곽선
            Gizmos.color = new Color(0.3f, 0.9f, 1f, 0.8f);
            Gizmos.DrawWireCube(center, size);

            // 깊이별 격자 (시각적 가이드)
            for (int i = 1; i < 4; i++)
            {
                float z = (cameraSpaceGrabReach / 4f) * i;
                Gizmos.color = new Color(0.3f, 0.9f, 1f, 0.25f);
                Gizmos.DrawWireCube(new Vector3(0, 0, z), new Vector3(cameraSpaceGrabRadius * 2f, cameraSpaceGrabRadius * 2f, 0.001f));
            }

            Gizmos.matrix = oldMatrix;
        }
        else
        {
            // 직접 거리 모드 — 그림 주변 sphere
            Gizmos.color = new Color(0f, 1f, 0.5f, 0.4f);
            Gizmos.DrawWireSphere(transform.position, grabRadius);
        }

        // ─── 스냅 영역 시각화 ───
        if (snapTarget != null)
        {
            if (useViewportSnap && cam != null)
            {
                // viewport 거리 → world 거리 변환 (SnapTarget 깊이 기준)
                Vector3 toSnap = snapTarget.position - cam.transform.position;
                float depth = Mathf.Abs(Vector3.Dot(toSnap, cam.transform.forward));
                float halfFovTan = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
                float worldRadius = depth * halfFovTan * 2f * viewportSnapRadius;

                // 채움
                Gizmos.color = new Color(1f, 0.85f, 0.3f, 0.15f);
                Gizmos.DrawSphere(snapTarget.position, worldRadius);
                // 윤곽
                Gizmos.color = new Color(1f, 0.85f, 0.3f, 0.9f);
                Gizmos.DrawWireSphere(snapTarget.position, worldRadius);

                // 그림 → SnapTarget 연결 라인
                Gizmos.color = new Color(1f, 0.85f, 0.3f, 0.4f);
                Gizmos.DrawLine(transform.position, snapTarget.position);
            }
            else
            {
                Gizmos.color = new Color(1f, 0.8f, 0f, 0.6f);
                Gizmos.DrawWireSphere(snapTarget.position, snapDistance);
                Gizmos.DrawLine(transform.position, snapTarget.position);
            }
        }

        // ─── 현재 그림 위치 (작은 마커) ───
        Gizmos.color = new Color(0.5f, 1f, 0.5f, 0.8f);
        Gizmos.DrawWireSphere(transform.position, 0.04f);
    }
#endif
}
