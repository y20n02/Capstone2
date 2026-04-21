using UnityEngine;
using UnityEngine.Events;
using Leap;

/// <summary>
/// Phase 5: 바닥 생성 및 고정
///
/// <para><b>제스처</b></para>
/// - 한 손 Pinch → 바닥 선택 후 Drag 이동
/// - 양손 주먹 → 손 사이 거리 변화로 X/Z 스케일 (벌리면 확대, 모으면 축소)
/// - 양손 손펴짐 + 나란히 → 양손 Y 이동으로 Y 스케일 (위로=확대, 아래로=축소)
/// - 한 손 머리 위 → 아래로 내려치기 → Fix → ScenarioManager.AdvancePhase()
///
/// <para><b>주의</b></para>
/// - floorObject의 Transform 피벗은 바닥면에 두세요. 그래야 Y 스케일 시 위로만 자람.
/// - 같은 씬에 친구의 HammerMotion이 있다면 Phase 4에서만 활성화되도록 ScenarioManager에서 제어.
/// </summary>
public class FloorController : MonoBehaviour
{
    public enum Mode { Idle, Drag, ScaleXZ, ScaleY, Fixed }

    [Header("Leap")]
    [SerializeField] private LeapProvider leapProvider;

    [Header("조작 대상")]
    public Transform floorObject;
    [Tooltip("Pinch 선택 판정용 Collider (바닥과 같은 오브젝트여도 됨)")]
    public Collider floorCollider;

    [Header("Pinch / Drag")]
    [Range(0f, 1f)] public float pinchSelectThreshold = 0.85f;
    [Tooltip("Pinch 위치에서 Collider까지 허용 거리(m)")]
    public float pinchSelectRadius = 0.15f;

    [Header("양손 제스처 임계값")]
    [Range(0f, 1f), Tooltip("이 값 이상이면 '주먹'")] public float fistThreshold = 0.8f;
    [Range(0f, 1f), Tooltip("이 값 이하이면 '손펴짐'")] public float openThreshold = 0.2f;
    [Tooltip("두 손의 Y 높이 차가 이 값 이내면 '나란히' (m)")]
    public float handsLevelYTolerance = 0.08f;

    [Header("스케일 민감도 / 제한")]
    public float scaleXZSpeed = 1.2f;
    public float scaleYSpeed = 1.5f;
    public Vector3 minScale = new Vector3(0.5f, 0.1f, 0.5f);
    public Vector3 maxScale = new Vector3(6f, 2f, 6f);

    [Header("스케일 보간")]
    public float scaleSmoothSpeed = 10f;

    [Header("망치질(Fix) 감지")]
    public float hammerDownVelocity = 1.5f;
    [Range(-1f, 0f)] public float hammerPalmDownThreshold = -0.4f;
    public float hammerCooldown = 1.0f;

    [Header("가이드 UI (선택)")]
    public GameObject guidePinchDrag;
    public GameObject guideScaleXZ;
    public GameObject guideScaleY;
    public GameObject guideHammer;
    public GameObject guideFixed;

    [Header("이벤트")]
    public UnityEvent onSelected;
    public UnityEvent onFixed;

    private Mode _mode = Mode.Idle;
    private Vector3 _dragOffset;
    private float _lastHandDist;
    private float _lastHandAvgY;
    private float _nextHammerAllowedTime;
    private bool _wasMovingDownLeft;
    private bool _wasMovingDownRight;

    private void Awake()
    {
        if (leapProvider == null) leapProvider = FindAnyObjectByType<LeapProvider>();
        if (leapProvider == null) Debug.LogError("[FloorController] LeapProvider가 씬에 없습니다.");
    }

    private void OnEnable() => SetMode(Mode.Idle);

    private void Update()
    {
        if (_mode == Mode.Fixed) return;
        if (leapProvider == null || floorObject == null) return;

        Frame frame = leapProvider.CurrentFrame;
        Hand left = null, right = null;
        foreach (var h in frame.Hands)
        {
            if (h.IsLeft) left = h;
            else right = h;
        }

        if (DetectHammerStrike(left) || DetectHammerStrike(right))
        {
            DoFix();
            return;
        }

        if (left != null && right != null)
        {
            HandleTwoHands(left, right);
        }
        else
        {
            Hand one = left ?? right;
            if (one != null) HandleOneHand(one);
            else SetMode(Mode.Idle);
        }
    }

    private void HandleOneHand(Hand hand)
    {
        Vector3 pinchPos = GetPinchPosition(hand);
        float pinch = hand.PinchStrength;

        if (_mode == Mode.Drag)
        {
            if (pinch < pinchSelectThreshold * 0.6f) { SetMode(Mode.Idle); return; }
            Vector3 target = pinchPos + _dragOffset;
            floorObject.position = new Vector3(target.x, floorObject.position.y, target.z);
        }
        else
        {
            if (pinch >= pinchSelectThreshold && IsPinchOnFloor(pinchPos))
            {
                _dragOffset = floorObject.position - pinchPos;
                SetMode(Mode.Drag);
                onSelected?.Invoke();
            }
        }
    }

    private bool IsPinchOnFloor(Vector3 pos)
    {
        if (floorCollider == null) return true;
        Vector3 closest = floorCollider.ClosestPoint(pos);
        return Vector3.Distance(closest, pos) <= pinchSelectRadius;
    }

    private static Vector3 GetPinchPosition(Hand hand)
    {
        Vector3 thumbTip = hand.Thumb.TipPosition;
        Vector3 indexTip = hand.Index.TipPosition;
        return (thumbTip + indexTip) * 0.5f;
    }

    private void HandleTwoHands(Hand left, Hand right)
    {
        bool leftFist = left.GrabStrength >= fistThreshold;
        bool rightFist = right.GrabStrength >= fistThreshold;
        bool leftOpen = left.GrabStrength <= openThreshold;
        bool rightOpen = right.GrabStrength <= openThreshold;

        Vector3 lp = left.PalmPosition;
        Vector3 rp = right.PalmPosition;
        float horizDist = Vector3.Distance(new Vector3(lp.x, 0, lp.z), new Vector3(rp.x, 0, rp.z));
        float avgY = (lp.y + rp.y) * 0.5f;
        bool handsLevel = Mathf.Abs(lp.y - rp.y) < handsLevelYTolerance;

        if (leftFist && rightFist)
        {
            if (_mode != Mode.ScaleXZ) { _lastHandDist = horizDist; SetMode(Mode.ScaleXZ); }
            float delta = horizDist - _lastHandDist;

            Vector3 currentScale = floorObject.localScale;

            float targetX = Mathf.Clamp(currentScale.x + delta * scaleXZSpeed, minScale.x, maxScale.x);
            float targetZ = Mathf.Clamp(currentScale.z + delta * scaleXZSpeed, minScale.z, maxScale.z);

            Vector3 targetScale = new Vector3(targetX, currentScale.y, targetZ);

            floorObject.localScale = Vector3.Lerp(
                currentScale,
                targetScale,
                Time.deltaTime * scaleSmoothSpeed
            );

            _lastHandDist = horizDist;
        }
        else if (leftOpen && rightOpen && handsLevel)
        {
            if (_mode != Mode.ScaleY) { _lastHandAvgY = avgY; SetMode(Mode.ScaleY); }
            float yDelta = avgY - _lastHandAvgY;
            Vector3 s = floorObject.localScale;
            s.y = Mathf.Clamp(s.y + yDelta * scaleYSpeed, minScale.y, maxScale.y);
            floorObject.localScale = s;
            _lastHandAvgY = avgY;
        }
        else
        {
            if (_mode == Mode.ScaleXZ || _mode == Mode.ScaleY) SetMode(Mode.Idle);
        }
    }

    private bool DetectHammerStrike(Hand hand)
    {
        if (hand == null) return false;
        if (Time.time < _nextHammerAllowedTime) return false;

        bool palmDown = hand.PalmNormal.y < hammerPalmDownThreshold;
        bool movingDown = hand.PalmVelocity.y < -hammerDownVelocity;
        bool isHammering = palmDown && movingDown;

        bool triggered;

        if (hand.IsLeft)
        {
            triggered = isHammering && !_wasMovingDownLeft;
            _wasMovingDownLeft = isHammering;
        }
        else
        {
            triggered = isHammering && !_wasMovingDownRight;
            _wasMovingDownRight = isHammering;
        }
        return triggered;
    }

    private void DoFix()
    {
        _nextHammerAllowedTime = Time.time + hammerCooldown;
        _wasMovingDownLeft = false;
        _wasMovingDownRight = false;

        SetMode(Mode.Fixed);
        onFixed?.Invoke();

        if (ScenarioManager.Instance != null)
            ScenarioManager.Instance.AdvancePhase();

        Debug.Log("[FloorController] 바닥 Fix 완료 → 다음 Phase");
    }

    private void SetMode(Mode m)
    {
        _mode = m;
        if (guidePinchDrag) guidePinchDrag.SetActive(m == Mode.Idle || m == Mode.Drag);
        if (guideScaleXZ) guideScaleXZ.SetActive(m == Mode.ScaleXZ);
        if (guideScaleY) guideScaleY.SetActive(m == Mode.ScaleY);
        if (guideHammer) guideHammer.SetActive(m != Mode.Fixed);
        if (guideFixed) guideFixed.SetActive(m == Mode.Fixed);
    }
}
