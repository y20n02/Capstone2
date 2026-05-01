using UnityEngine;
using UnityEngine.Events;
using Leap;
using Hanok.Interaction;

/// <summary>
/// Phase 6: 지붕 생성 및 고정 (A안 — 소환/고스트/스냅)
///
/// <para><b>흐름</b></para>
/// 1. Phase 진입(OnEnable) → roofObject를 spawnAnchor 위치/스케일로 리셋
/// 2. ghostTarget(반투명 가이드) 위치 근처로 Drag + 스케일 맞추기
/// 3. 근처에서 망치질 → targetAnchor 위치/스케일로 스냅 → Fix → 다음 Phase
///
/// <para><b>제스처</b></para>
/// - 한 손 Pinch → 지붕 선택 후 Drag 이동
/// - 양손 주먹 → 손 사이 거리 변화로 Uniform 스케일
/// - 한 손 머리 위 → 아래로 내려치기 → Fix → ScenarioManager.AdvancePhase()
///
/// <para><b>보류</b></para>
/// - 양손 roll 차이로 지붕 각도 제어는 지붕이 단순 Transform 회전 대상이 아니라서 보류.
/// </summary>
public class RoofController : MonoBehaviour
{
    public enum Mode { Idle, Drag, ScaleUniform, Fixed }

    [Header("Leap")]
    [SerializeField] private LeapProvider leapProvider;
    [Tooltip("손 떨림 보간 (One Euro Filter). 비우면 자동 탐색/생성됨.")]
    public HandSmoother handSmoother;

    [Header("조작 대상")]
    public Transform roofObject;
    [Tooltip("Pinch 선택 판정용 Collider (지붕과 같은 오브젝트여도 됨)")]
    public Collider roofCollider;

    [Header("소환 / 목표 위치 (A안)")]
    [Tooltip("Phase 진입 시 지붕이 등장할 위치 (사용자 앞 공중 추천)")]
    public Transform spawnAnchor;
    [Tooltip("소환 시 적용할 초기 스케일 (x=y=z)")]
    public float spawnUniformScale = 0.4f;
    [Tooltip("최종 고정 위치 (기둥 위 제자리). 반투명 고스트 오브젝트를 여기에 두면 됨")]
    public Transform targetAnchor;
    [Tooltip("이 스케일 부근에 맞으면 '목표 크기'로 판정")]
    public float targetUniformScale = 1f;
    [Tooltip("목표와의 거리가 이 값 이내면 스냅 허용 (m)")]
    public float snapDistance = 0.6f;
    [Tooltip("목표 스케일과의 차가 이 값 이내면 스냅 허용 (비율 0~1)")]
    public float snapScaleTolerance = 0.3f;
    [Tooltip("스냅 조건 불충족 시 망치질하면 그 자리에서 Fix 할지 여부")]
    public bool allowFixWithoutSnap = true;
    [Tooltip("prev_Roof에 붙어있는 GhostRenderer — 스냅 가능 시 골드 펄스")]
    public GhostRenderer ghostRenderer;

    [Header("Pinch / Drag")]
    [Range(0f, 1f)] public float pinchSelectThreshold = 0.85f;
    [Tooltip("Pinch 위치에서 Collider까지 허용 거리(m)")]
    public float pinchSelectRadius = 0.15f;

    [Header("양손 제스처 임계값")]
    [Range(0f, 1f), Tooltip("이 값 이상이면 '주먹'")] public float fistThreshold = 0.8f;

    [Header("스케일 민감도 / 제한")]
    public float scaleUniformSpeed = 1.2f;
    public float minUniformScale = 0.4f;
    public float maxUniformScale = 4f;

    [Header("망치질(Fix) 감지")]
    public float hammerDownVelocity = 1.5f;
    [Range(-1f, 0f)] public float hammerPalmDownThreshold = -0.4f;
    public float hammerCooldown = 1.0f;

    [Header("가이드 UI (선택)")]
    public GameObject guidePinchDrag;
    public GameObject guideScaleUniform;
    public GameObject guideHammer;
    public GameObject guideFixed;

    [Header("이벤트")]
    public UnityEvent onSelected;
    public UnityEvent onFixed;

    private Mode _mode = Mode.Idle;
    private Vector3 _dragOffset;
    private float _lastHandDist;
    private float _nextHammerAllowedTime;
    private bool _wasMovingDown;

    private void Awake()
    {
        if (leapProvider == null) leapProvider = FindAnyObjectByType<LeapProvider>();
        if (leapProvider == null) Debug.LogError("[RoofController] LeapProvider가 씬에 없습니다.");
        if (handSmoother == null) handSmoother = HandSmoother.GetOrCreate();
    }

    private void OnEnable()
    {
        SpawnAtAnchor();
        SetMode(Mode.Idle);
    }

    private void SpawnAtAnchor()
    {
        if (roofObject == null) return;
        if (spawnAnchor != null)
        {
            roofObject.position = spawnAnchor.position;
            roofObject.rotation = spawnAnchor.rotation;
        }
        float s = Mathf.Clamp(spawnUniformScale, minUniformScale, maxUniformScale);
        roofObject.localScale = new Vector3(s, s, s);
    }

    private bool IsNearTarget()
    {
        if (targetAnchor == null) return false;
        float dist = Vector3.Distance(roofObject.position, targetAnchor.position);
        float scaleDiff = Mathf.Abs(roofObject.localScale.x - targetUniformScale);
        return dist <= snapDistance && scaleDiff <= snapScaleTolerance;
    }

    private void UpdateSnapHighlight()
    {
        if (ghostRenderer == null) return;
        bool near = _mode != Mode.Fixed && IsNearTarget();
        ghostRenderer.SetSnapping(near);
    }

    private void Update()
    {
        if (_mode == Mode.Fixed) return;
        if (leapProvider == null || roofObject == null) return;

        Frame frame = leapProvider.CurrentFrame;
        Hand rawLeft = null, rawRight = null;
        foreach (var h in frame.Hands)
        {
            if (h.IsLeft) rawLeft = h;
            else rawRight = h;
        }

        // raw → 필터링된 SmoothedHand. handSmoother 없으면 raw 그대로 패스스루.
        SmoothedHand left  = handSmoother != null ? handSmoother.Smooth(rawLeft)  : RawPassthrough(rawLeft);
        SmoothedHand right = handSmoother != null ? handSmoother.Smooth(rawRight) : RawPassthrough(rawRight);

        if (DetectHammerStrike(left) || DetectHammerStrike(right))
        {
            TryFix();
            return;
        }

        UpdateSnapHighlight();

        if (left.IsValid && right.IsValid)
        {
            HandleTwoHands(left, right);
        }
        else
        {
            SmoothedHand one = left.IsValid ? left : right;
            if (one.IsValid) HandleOneHand(one);
            else SetMode(Mode.Idle);
        }
    }

    /// <summary>HandSmoother가 없을 때 raw 데이터를 SmoothedHand 모양으로 그대로 감싼다.</summary>
    private static SmoothedHand RawPassthrough(Hand hand)
    {
        SmoothedHand result = default;
        if (hand == null) return result;
        result.IsValid          = true;
        result.IsLeft           = hand.IsLeft;
        result.Confidence       = hand.Confidence;
        result.PalmPosition     = hand.PalmPosition;
        result.PalmNormal       = hand.PalmNormal;
        result.PalmVelocity     = hand.PalmVelocity;
        result.PinchStrength    = hand.PinchStrength;
        result.GrabStrength     = hand.GrabStrength;
        result.ThumbTipPosition = hand.Thumb.TipPosition;
        result.IndexTipPosition = hand.Index.TipPosition;
        return result;
    }

    private void HandleOneHand(SmoothedHand hand)
    {
        Vector3 pinchPos = GetPinchPosition(hand);
        float pinch = hand.PinchStrength;

        if (_mode == Mode.Drag)
        {
            if (pinch < pinchSelectThreshold * 0.6f) { SetMode(Mode.Idle); return; }
            roofObject.position = pinchPos + _dragOffset;
        }
        else
        {
            if (pinch >= pinchSelectThreshold && IsPinchOnRoof(pinchPos))
            {
                _dragOffset = roofObject.position - pinchPos;
                SetMode(Mode.Drag);
                onSelected?.Invoke();
            }
        }
    }

    private bool IsPinchOnRoof(Vector3 pos)
    {
        if (roofCollider == null) return true;
        Vector3 closest = roofCollider.ClosestPoint(pos);
        return Vector3.Distance(closest, pos) <= pinchSelectRadius;
    }

    private static Vector3 GetPinchPosition(SmoothedHand hand)
    {
        return (hand.ThumbTipPosition + hand.IndexTipPosition) * 0.5f;
    }

    private void HandleTwoHands(SmoothedHand left, SmoothedHand right)
    {
        bool leftFist = left.GrabStrength >= fistThreshold;
        bool rightFist = right.GrabStrength >= fistThreshold;

        Vector3 lp = left.PalmPosition;
        Vector3 rp = right.PalmPosition;
        float horizDist = Vector3.Distance(new Vector3(lp.x, 0, lp.z), new Vector3(rp.x, 0, rp.z));

        if (leftFist && rightFist)
        {
            if (_mode != Mode.ScaleUniform) { _lastHandDist = horizDist; SetMode(Mode.ScaleUniform); }
            float delta = horizDist - _lastHandDist;
            Vector3 s = roofObject.localScale;
            float target = Mathf.Clamp(s.x + delta * scaleUniformSpeed, minUniformScale, maxUniformScale);
            roofObject.localScale = new Vector3(target, target, target);
            _lastHandDist = horizDist;
        }
        else
        {
            if (_mode == Mode.ScaleUniform) SetMode(Mode.Idle);
        }
    }

    private bool DetectHammerStrike(SmoothedHand hand)
    {
        if (!hand.IsValid) return false;
        if (Time.time < _nextHammerAllowedTime) return false;

        bool palmDown = hand.PalmNormal.y < hammerPalmDownThreshold;
        bool movingDown = hand.PalmVelocity.y < -hammerDownVelocity;
        bool isHammering = palmDown && movingDown;
        bool triggered = isHammering && !_wasMovingDown;
        _wasMovingDown = isHammering;
        return triggered;
    }

    private void TryFix()
    {
        bool nearTarget = IsNearTarget();
        if (!nearTarget && !allowFixWithoutSnap)
        {
            _nextHammerAllowedTime = Time.time + hammerCooldown;
            _wasMovingDown = false;
            Debug.Log("[RoofController] 목표 근처/크기 조건 불충족 — Fix 거부");
            return;
        }

        if (nearTarget && targetAnchor != null)
        {
            roofObject.position = targetAnchor.position;
            roofObject.rotation = targetAnchor.rotation;
            float s = targetUniformScale;
            roofObject.localScale = new Vector3(s, s, s);
        }

        _nextHammerAllowedTime = Time.time + hammerCooldown;
        _wasMovingDown = false;

        if (ghostRenderer != null) ghostRenderer.SetSnapping(false);

        SetMode(Mode.Fixed);
        onFixed?.Invoke();

        if (ScenarioManager.Instance != null)
            ScenarioManager.Instance.AdvancePhase();

        Debug.Log(nearTarget
            ? "[RoofController] 지붕 스냅 Fix 완료 → 다음 Phase"
            : "[RoofController] 지붕 Fix 완료(스냅 없음) → 다음 Phase");
    }

    private void SetMode(Mode m)
    {
        _mode = m;
        if (guidePinchDrag) guidePinchDrag.SetActive(m == Mode.Idle || m == Mode.Drag);
        if (guideScaleUniform) guideScaleUniform.SetActive(m == Mode.ScaleUniform);
        if (guideHammer) guideHammer.SetActive(m != Mode.Fixed);
        if (guideFixed) guideFixed.SetActive(m == Mode.Fixed);
    }
}
