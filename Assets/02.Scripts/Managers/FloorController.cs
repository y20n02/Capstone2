using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using Leap;
using Hanok.Camera;
using Hanok.Interaction;
using Unity.Cinemachine;

/// <summary>
/// Phase 4: 기단 생성 및 고정 (카메라 분할 버전)
///
/// Flow:
///   Step 1. HeightSizing  — Cam_Floor_Side    — Y 스케일 조절 (손바닥 위/아래)
///   Step 2. WidthSizing   — Cam_Floor_Top     — XZ 스케일 조절 (양손 주먹/펴기)
///   Step 3. ChusokPlacement — Cam_Floor_Chusok — 주춧돌 자동 배치 → Phase 5
///
/// 각 Step마다 한 손 주먹 3타 연속 → 다음 Step + 카메라 전환.
/// 목표 크기 근처면 highlightRenderer가 노란색으로 변함 (체험 가이드).
///
/// 손이 Main Camera의 자식일 때도 제스처가 정확히 인식되도록 Leap-로컬
/// 공간에서 PalmNormal/PalmVelocity를 판정한다.
/// </summary>
public class FloorController : MonoBehaviour
{
    // ─────────────────────────────────────────────────
    // Enums
    // ─────────────────────────────────────────────────

    public enum Step { HeightSizing, WidthSizing, ChusokPlacement, Done }

    private enum XZGestureType { None, Fist, Open }
    private enum YGestureType { None, Down, Up }

    // ─────────────────────────────────────────────────
    // Inspector
    // ─────────────────────────────────────────────────

    [Header("Leap")]
    [SerializeField] private LeapProvider leapProvider;
    [Tooltip("손 떨림 보간 (One Euro Filter). 비우면 자동 탐색되며, 없으면 raw 데이터 사용.")]
    public HandSmoother handSmoother;

    [Header("기단")]
    [Tooltip("기단_Anchor Transform — 실제 이동/스케일 대상")]
    public Transform floorAnchor;

    [Header("카메라 (Cinemachine VCam 이름)")]
    public string heightCameraName = "Cam_Floor_Side";
    public string widthCameraName  = "Cam_Floor_Top";
    public string chusokCameraName = "Cam_Floor_Chusok";
    [Tooltip("비우면 런타임에 FindAnyObjectByType<CameraManager>()로 자동 탐색")]
    public CameraManager cameraManager;

    [Header("목표 크기 (노란색 하이라이트 판정)")]
    [Tooltip("목표 Y 스케일 (이 값 ±ySnapTolerance 범위에 들어오면 하이라이트)")]
    public float targetYScale = 1f;
    public float ySnapTolerance = 0.15f;
    [Tooltip("목표 X/Z 스케일 — 비율 고정 모드에선 X만 쓰임")]
    public Vector2 targetXZScale = new Vector2(1f, 1f);
    public float xzSnapTolerance = 0.2f;

    [Header("목표 근접 하이라이트")]
    [Tooltip("목표 크기 근처일 때 색이 바뀔 Renderer (기단 메쉬)")]
    public Renderer highlightRenderer;
    public Color highlightColor = new Color(1f, 0.9f, 0.3f, 1f);

    [Header("크기 너무 작음 (Fix 거부)")]
    [Tooltip("XZ 스케일 중 하나라도 이 값 미만이면 빨갛게 표시하고 망치질 Fix를 거부")]
    public float minFixableXZScale = 0.5f;
    public float maxFixableXZScale = 1.3f;
    public float minFixableYScale = 0.1f;
    public float maxFixableYScale = 2f;
    [Tooltip("너무 작을 때 하이라이트 색")]
    public Color tooSmallColor = new Color(1f, 0.25f, 0.25f, 1f);

    [Header("주춧돌")]
    [Tooltip("초석 0~13 순서대로 (14개)")]
    public Transform[] chusokList;
    [Tooltip("4칸×2칸 그리드 (col=5, row=3)")]
    public int gridCol = 5;
    public int gridRow = 3;
    [Tooltip("주춧돌 배치 간격 (초)")]
    public float chusokDelay = 0.07f;
    [Tooltip("Extra Y offset applied after aligning the stone bottom to the floor top (m)")]
    public float chusokSurfaceOffset = 0f;

    [Header("Chusok Animation")]
    [Tooltip("Hide chusok on phase start, then reveal them during placement")]
    public bool resetChusokOnEnable = true;
    [Tooltip("How high each chusok starts before dropping (m)")]
    public float chusokDropHeight = 1.25f;
    [Tooltip("How long a single chusok takes to drop (sec)")]
    public float chusokDropDuration = 0.2f;
    [Tooltip("How far the stone dips on impact (m)")]
    [Range(0f, 0.3f)] public float chusokBounceAmount = 0.06f;
    [Tooltip("How long the impact bounce lasts (sec)")]
    public float chusokBounceDuration = 0.12f;
    [Tooltip("Extra settle time after the last drop before finishing the phase (sec)")]
    public float chusokSettleDelay = 0.25f;

    [Header("Chusok Cascade")]
    [Tooltip("Minimum visible interval between chusok drops (sec)")]
    public float minVisibleChusokDelay = 0.22f;
    [Tooltip("Minimum visible duration for each drop (sec)")]
    public float minVisibleChusokDropDuration = 0.45f;
    [Tooltip("Adds a small staircase feel by raising later stones a bit higher (m)")]
    public float chusokCascadeStepHeight = 0.14f;
    [Tooltip("How long a stone stays visible at the start position before dropping (sec)")]
    public float chusokPreDropHold = 0.08f;
    [Tooltip("Start scale multiplier so the drop is easier to notice")]
    public float chusokStartScaleMultiplier = 0.82f;
    [Tooltip("Small impact pop scale after landing")]
    public float chusokImpactScaleMultiplier = 1.06f;
    [Tooltip("How long the impact pop scale lasts (sec)")]
    public float chusokImpactScaleDuration = 0.1f;

    [Header("스케일 제한")]
    public Vector3 minScale = new Vector3(0.5f, 0.5f, 0.5f);
    public Vector3 maxScale = new Vector3(3f, 2f, 3f);
    [Tooltip("maxScale 대비 이 비율 이상이면 경고")]
    [Range(0.7f, 1f)] public float warningRatio = 0.85f;

    [Header("스케일 속도")]
    public float scaleXZSpeed = 1.2f;
    public float scaleYSpeed  = 1.5f;
    public float scaleLerpSpeed = 10f;
    public float xzGestureMultiplier = 2.2f;
    public float minXZScaleStep = 0.025f;
    public float scaleXZLerpSpeed = 18f;

    [Header("제스처 임계값")]
    [Range(0f, 1f)] public float fistThreshold = 0.65f;
    [Range(0f, 1f)] public float openThreshold = 0.25f;
    [Tooltip("손바닥/손등 방향 판정: PalmNormal.y 절댓값이 이 이상이면 Up/Down으로 인식 (Leap-로컬)")]
    [Range(0f, 1f)] public float palmOrientThreshold = 0.5f;
    [Tooltip("제스처를 '시도했다'고 인정하는 최소 손 이동량(m)")]
    public float minTrialDelta = 0.005f;

    [Header("망치질 (한 손 주먹 3타)")]
    [Tooltip("휘두르기로 인정하는 최소 하향 속도 (m/s, Leap-로컬)")]
    public float hammerVelocity = 1.5f;
    [Tooltip("타격 횟수가 이 값 이상이면 Fix 인식")]
    public int hammerHitCount = 3;
    [Tooltip("hammerHitCount 타를 이 시간(초) 안에 해야 인식")]
    public float hammerTimeWindow = 2.0f;
    public float hammerCooldown = 1.0f;

    [Header("경고 비주얼")]
    [Tooltip("스케일 경고 시 켜질 오브젝트 (Warning_Outline 등). Fix 거부 상태에서 색이 빨갛게 깜빡임.")]
    public GameObject warningObject;
    [Tooltip("warningObject 안에서 색을 변경할 Renderer (비우면 자식의 첫 Renderer 자동 사용)")]
    public Renderer warningOutlineRenderer;
    [Tooltip("Fix 거부 상태에서 깜빡일 밝은 빨강")]
    public Color warningBlinkBright = new Color(1f, 0.15f, 0.15f, 1f);
    [Tooltip("Fix 거부 상태에서 깜빡일 어두운 빨강")]
    public Color warningBlinkDim    = new Color(0.45f, 0f, 0f, 1f);
    [Tooltip("깜빡임 속도 (Hz). 4 ≈ 1초에 4번")]
    public float warningBlinkSpeed = 4f;
    [Range(0f, 0.5f)] public float warningBuffer = 0.2f;

    [Header("가이드 UI")]
    public GameObject guideScaleXZ;
    public GameObject guideScaleY;
    public GameObject guideHammer;
    public GameObject guideDone;
    public float guideDisplayTime = 3f;

    [Header("이펙트")]
    [Tooltip("기단 크기 Fix / 주춧돌 배치 직후 재생할 파티클/이펙트 프리팹")]
    public GameObject placeFX;

    [Header("이벤트")]
    public UnityEvent onHeightFixed;
    public UnityEvent onWidthFixed;
    public UnityEvent onChusokDone;

    [Header("디버그")]
    public bool logTransitions = true;

    // ─────────────────────────────────────────────────
    // Runtime
    // ─────────────────────────────────────────────────

    public Step CurrentStep { get; private set; } = Step.HeightSizing;

    // Y 스케일
    private bool _inYGesture;
    private YGestureType _yGestureType;
    private float _lastAvgY;

    // XZ 스케일
    private bool _inXZGesture;
    private XZGestureType _xzGestureType;
    private float _lastHandDist;
    private float _xzRatio; // 초기 X:Z 비율

    // 망치
    private float _nextHammerTime;
    private bool _wasHammerDown;
    private readonly List<float> _hammerHitTimes = new List<float>();

    // 가이드 UI (한 번 표시된 것 추적)
    private readonly HashSet<GameObject> _shownGuides = new HashSet<GameObject>();

    // 하이라이트 상태
    private Color _origHighlightColor;
    private bool _highlightCached;
    private bool _isHighlightOn;
    private bool _isTooSmallOn;
    private readonly List<Material> _highlightMaterials = new List<Material>();
    private readonly List<Color> _highlightOriginalColors = new List<Color>();
    private readonly List<string> _highlightColorProperties = new List<string>();
    private readonly List<Vector2> _chusokBaseXZ = new List<Vector2>();
    private bool _chusokBaseXZCached;

    // 경고 테두리 머티리얼 캐시
    private Material[] _warningMats;
    private string[]   _warningColorProps;
    private bool _warningCached;

    private readonly struct FloorCameraPose
    {
        public readonly Vector3 LocalPosition;
        public readonly Quaternion LocalRotation;

        public FloorCameraPose(Vector3 localPosition, Quaternion localRotation)
        {
            LocalPosition = localPosition;
            LocalRotation = localRotation;
        }
    }

    private static readonly FloorCameraPose DefaultTopCameraPose =
        new FloorCameraPose(new Vector3(1.65f, 21f, 0.2f), new Quaternion(0f, -0.7071068f, 0.7071068f, 0f));

    private static readonly FloorCameraPose DefaultSideCameraPose =
        new FloorCameraPose(new Vector3(-21.3f, 0.1f, -0.01f), new Quaternion(0f, 0.7071068f, 0f, 0.7071068f));

    private static readonly FloorCameraPose DefaultChusokCameraPose =
        new FloorCameraPose(new Vector3(1.9f, 7.8f, -25.1f), new Quaternion(0.109371714f, 0f, 0f, 0.9940009f));

    // ─────────────────────────────────────────────────
    // Unity Lifecycle
    // ─────────────────────────────────────────────────

    private void Awake()
    {
        if (leapProvider == null)
            leapProvider = FindAnyObjectByType<LeapProvider>();
        if (cameraManager == null)
            cameraManager = FindAnyObjectByType<CameraManager>();
        if (handSmoother == null)
            handSmoother = HandSmoother.GetOrCreate();

        NormalizeChusokReferences();
        CacheChusokBaseXZ();
        CacheHighlightOriginal();
    }

    private void OnEnable()
    {
        CurrentStep = Step.HeightSizing;
        _inYGesture = false;
        _yGestureType = YGestureType.None;
        _inXZGesture = false;
        _xzGestureType = XZGestureType.None;
        _wasHammerDown = false;
        _hammerHitTimes.Clear();
        _shownGuides.Clear();
        _isHighlightOn = false;
        _isTooSmallOn = false;

        if (floorAnchor != null)
            _xzRatio = floorAnchor.localScale.x / Mathf.Max(floorAnchor.localScale.z, 0.001f);

        NormalizeChusokReferences();
        ResetChusokVisuals();
        SwitchCamera(heightCameraName);
        RefreshGuides();
        ApplyHighlightColor();
    }

    private void Update()
    {
        if (leapProvider == null || floorAnchor == null) return;
        if (CurrentStep == Step.Done || CurrentStep == Step.ChusokPlacement) return;

        Frame frame = leapProvider.CurrentFrame;
        Hand rawLeft = null, rawRight = null;
        foreach (var h in frame.Hands)
        {
            if (h.IsLeft) rawLeft = h;
            else rawRight = h;
        }

        // raw Hand → SmoothedHand (One Euro Filter). HandSmoother 없으면 raw 그대로 패스스루.
        SmoothedHand left  = handSmoother != null ? handSmoother.Smooth(rawLeft)  : RawPassthrough(rawLeft);
        SmoothedHand right = handSmoother != null ? handSmoother.Smooth(rawRight) : RawPassthrough(rawRight);

        switch (CurrentStep)
        {
            case Step.HeightSizing:
                TickHeightSizing(left, right);
                TickHammer(left, right, onHammerFixed: FixHeight);
                UpdateHighlight(false);
                UpdateTooSmall(IsYFixBlocked());
                break;

            case Step.WidthSizing:
                TickWidthSizing(left, right);
                TickHammer(left, right, onHammerFixed: FixWidth);
                UpdateHighlight(false);
                UpdateTooSmall(IsXZFixBlocked());
                break;
        }

        UpdateWarning();
    }

    /// <summary>HandSmoother가 없을 때 raw 데이터를 그대로 SmoothedHand 모양으로 감싼다.</summary>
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

    // ─────────────────────────────────────────────────
    // Step 1: Height (Y 스케일)
    // ─────────────────────────────────────────────────

    private void TickHeightSizing(SmoothedHand left, SmoothedHand right)
    {
        if (!left.IsValid || !right.IsValid)
        {
            _inYGesture = false;
            _yGestureType = YGestureType.None;
            return;
        }

        // Leap-로컬 공간에서 PalmNormal Y 판정
        Vector3 lNormL = LocalDir(left.PalmNormal);
        Vector3 rNormL = LocalDir(right.PalmNormal);
        bool bothPalmDown = lNormL.y < -palmOrientThreshold && rNormL.y < -palmOrientThreshold;
        bool bothPalmUp   = lNormL.y >  palmOrientThreshold && rNormL.y >  palmOrientThreshold;

        // Leap-로컬 공간에서 손 위치의 Y 평균
        float lLy = LocalPoint(left.PalmPosition).y;
        float rLy = LocalPoint(right.PalmPosition).y;
        float avgY = (lLy + rLy) * 0.5f;

        if (bothPalmDown || bothPalmUp)
        {
            YGestureType newType = bothPalmDown ? YGestureType.Down : YGestureType.Up;

            if (!_inYGesture || _yGestureType != newType)
            {
                _inYGesture = true;
                _yGestureType = newType;
                _lastAvgY = avgY;
            }

            float yDelta = avgY - _lastAvgY;

            if (bothPalmDown && yDelta < 0f) ApplyScaleY(yDelta);
            else if (bothPalmUp && yDelta > 0f) ApplyScaleY(yDelta);

            _lastAvgY = avgY;
        }
        else
        {
            _inYGesture = false;
            _yGestureType = YGestureType.None;
        }
    }

    private void FixHeight()
    {
        if (IsYFixBlocked())
        {
            if (logTransitions)
            {
                float y = floorAnchor != null ? floorAnchor.localScale.y : 0f;
                Debug.Log($"[FloorController] Y scale out of range (y={y:F2}, allowed={minFixableYScale:F2}~{maxFixableYScale:F2}) - Fix rejected");
            }
            _nextHammerTime = Time.time + hammerCooldown;
            _hammerHitTimes.Clear();
            _wasHammerDown = false;
            return;
        }

        if (logTransitions)
            Debug.Log("[FloorController] Height Fix → WidthSizing 전환");

        CurrentStep = Step.WidthSizing;
        _nextHammerTime = Time.time + hammerCooldown;
        _hammerHitTimes.Clear();

        SwitchCamera(widthCameraName);
        onHeightFixed?.Invoke();
        if (placeFX != null) Instantiate(placeFX, floorAnchor.position, Quaternion.identity);

        SetHighlight(false);
        RefreshGuides();
    }

    // ─────────────────────────────────────────────────
    // Step 2: Width (XZ 스케일)
    // ─────────────────────────────────────────────────

    private void TickWidthSizing(SmoothedHand left, SmoothedHand right)
    {
        if (!left.IsValid || !right.IsValid)
        {
            _inXZGesture = false;
            _xzGestureType = XZGestureType.None;
            return;
        }

        bool leftFist  = left.GrabStrength  >= fistThreshold;
        bool rightFist = right.GrabStrength >= fistThreshold;
        bool leftOpen  = left.GrabStrength  <= openThreshold;
        bool rightOpen = right.GrabStrength <= openThreshold;

        // Leap-로컬 공간의 수평 거리 (Leap X·Z 평면)
        Vector3 lPosL = LocalPoint(left.PalmPosition);
        Vector3 rPosL = LocalPoint(right.PalmPosition);
        float horizDist = Vector2.Distance(new Vector2(lPosL.x, lPosL.z), new Vector2(rPosL.x, rPosL.z));

        bool fistActive = leftFist && rightFist;
        bool openActive = leftOpen && rightOpen;

        if (fistActive || openActive)
        {
            XZGestureType newType = fistActive ? XZGestureType.Fist : XZGestureType.Open;

            if (!_inXZGesture || _xzGestureType != newType)
            {
                _inXZGesture = true;
                _xzGestureType = newType;
                _lastHandDist = horizDist;
            }

            float delta = horizDist - _lastHandDist;

            if (fistActive && delta > 0f) ApplyScaleXZ(delta);
            else if (openActive && delta < 0f) ApplyScaleXZ(delta);

            _lastHandDist = horizDist;
        }
        else
        {
            _inXZGesture = false;
            _xzGestureType = XZGestureType.None;
        }
    }

    private void FixWidth()
    {
        // 크기가 너무 작으면 Fix 거부
        if (IsXZFixBlocked())
        {
            if (logTransitions)
            {
                Vector3 s = floorAnchor.localScale;
                Debug.Log($"[FloorController] XZ 스케일 너무 작음 (x={s.x:F2}, z={s.z:F2}, min={minFixableXZScale}) — Fix 거부");
            }
            _nextHammerTime = Time.time + hammerCooldown;
            _hammerHitTimes.Clear();
            _wasHammerDown = false;
            return;
        }

        if (logTransitions)
            Debug.Log("[FloorController] Width Fix → ChusokPlacement 전환");

        CurrentStep = Step.ChusokPlacement;
        _nextHammerTime = Time.time + hammerCooldown;
        _hammerHitTimes.Clear();

        SwitchCamera(chusokCameraName);
        onWidthFixed?.Invoke();
        if (placeFX != null) Instantiate(placeFX, floorAnchor.position, Quaternion.identity);

        SetHighlight(false);
        UpdateTooSmall(false);
        CacheChusokBaseXZ(forceRefresh: true);
        ResetChusokVisuals(forceHide: true);
        StartCoroutine(PlaceChusok());
    }

    // ─────────────────────────────────────────────────
    // Step 3: 주춧돌 자동 배치
    // ─────────────────────────────────────────────────

    private IEnumerator PlaceChusok()
    {
        if (chusokList == null || chusokList.Length == 0)
        {
            FinishPhase();
            yield break;
        }

        List<Vector3> positions = CalcChusokPositions();
        int placementCount = Mathf.Min(chusokList.Length, positions.Count);
        int validCount = 0;

        for (int i = 0; i < placementCount; i++)
        {
            if (chusokList[i] != null)
                validCount++;
        }

        if (logTransitions)
            Debug.Log($"[FloorController] 주춧돌 배치 시작 ({validCount}개, delay={chusokDelay:F2}, drop={chusokDropDuration:F2})");

        float dropInterval = Mathf.Max(chusokDelay, minVisibleChusokDelay);
        float dropDuration = Mathf.Max(chusokDropDuration, minVisibleChusokDropDuration);
        float dropHold = Mathf.Max(0f, chusokPreDropHold);

        if (logTransitions)
            Debug.Log($"[FloorController] Chusok drop start ({validCount} items, interval={dropInterval:F2}, hold={dropHold:F2}, duration={dropDuration:F2})");

        int startedCount = 0;

        for (int i = 0; i < placementCount; i++)
        {
            Transform chusok = chusokList[i];
            if (chusok == null) continue;

            startedCount++;
            Vector3 targetPosition = ResolveChusokTargetPosition(chusok, positions[i]);
            StartCoroutine(AnimateChusokDrop(chusok, targetPosition, startedCount - 1, dropHold, dropDuration));

            if (startedCount < validCount)
                yield return new WaitForSeconds(dropInterval);
        }

        if (validCount == 0)
        {
            FinishPhase();
            yield break;
        }

        float tailWait = dropHold
                       + dropDuration
                       + (chusokImpactScaleMultiplier > 1.001f ? Mathf.Max(0.01f, chusokImpactScaleDuration) : 0f)
                       + (chusokBounceAmount > 0.001f ? Mathf.Max(0.01f, chusokBounceDuration) : 0f)
                       + Mathf.Max(0f, chusokSettleDelay);
        yield return new WaitForSeconds(tailWait);
        FinishPhase();
    }

    private void FinishPhase()
    {
        CurrentStep = Step.Done;
        onChusokDone?.Invoke();
        RefreshGuides();
        ScenarioManager.Instance?.AdvancePhase();
        if (logTransitions)
            Debug.Log("[FloorController] 기단 완료 → Phase 5 (기둥)");
    }

    /// <summary>기단 Bounds 기준으로 외곽 gridCol×gridRow 위치 계산 (14개)</summary>
    private List<Vector3> CalcChusokPositions()
    {
        CacheChusokBaseXZ();

        var list = new List<Vector3>(chusokList.Length);
        for (int i = 0; i < chusokList.Length; i++)
        {
            if (chusokList[i] == null || i >= _chusokBaseXZ.Count) continue;

            Vector2 baseXZ = _chusokBaseXZ[i];
            list.Add(new Vector3(baseXZ.x, GetFloorTopY(), baseXZ.y));
        }

        return list;
    }

    private void NormalizeChusokReferences()
    {
        if (chusokList == null || chusokList.Length == 0) return;

        bool changed = false;
        for (int i = 0; i < chusokList.Length; i++)
        {
            Transform resolved = ResolveChusokRoot(chusokList[i]);
            if (resolved != null && resolved != chusokList[i])
            {
                chusokList[i] = resolved;
                changed = true;
            }
        }

        if (changed)
            _chusokBaseXZCached = false;
    }

    private Transform ResolveChusokRoot(Transform chusok)
    {
        if (chusok == null) return null;

        Transform namedCandidate = null;
        Transform current = chusok;
        while (current != null)
        {
            if (current.name.StartsWith("초석", StringComparison.Ordinal))
                namedCandidate = current;

            if (current.parent != null && string.Equals(current.parent.name, "주춧돌", StringComparison.Ordinal))
                return current;

            current = current.parent;
        }

        return namedCandidate != null ? namedCandidate : chusok;
    }

    private void CacheChusokBaseXZ(bool forceRefresh = false)
    {
        NormalizeChusokReferences();

        if (!forceRefresh && _chusokBaseXZCached && _chusokBaseXZ.Count == (chusokList?.Length ?? 0)) return;

        _chusokBaseXZ.Clear();
        if (chusokList == null || chusokList.Length == 0)
        {
            _chusokBaseXZCached = true;
            return;
        }

        for (int i = 0; i < chusokList.Length; i++)
        {
            Transform chusok = chusokList[i];
            if (chusok == null)
            {
                _chusokBaseXZ.Add(Vector2.zero);
                continue;
            }

            _chusokBaseXZ.Add(new Vector2(chusok.position.x, chusok.position.z));
        }

        _chusokBaseXZCached = true;
    }

    private Vector3 ResolveChusokTargetPosition(Transform chusok, Vector3 targetPosition)
    {
        if (chusok != null)
        {
            // Always drop straight down from the chusok's current spot in the scene.
            targetPosition.x = chusok.position.x;
            targetPosition.z = chusok.position.z;
        }

        targetPosition.y = GetFloorTopY() + GetChusokBottomOffset(chusok) + chusokSurfaceOffset;
        return targetPosition;
    }

    private float GetFloorTopY()
    {
        if (floorAnchor == null) return 0f;

        Renderer rend = floorAnchor.GetComponentInChildren<Renderer>();
        if (rend != null)
            return rend.bounds.max.y;

        return floorAnchor.position.y;
    }

    private float GetChusokBottomOffset(Transform chusok)
    {
        if (chusok == null) return 0f;

        Renderer[] renderers = chusok.GetComponentsInChildren<Renderer>(true);
        if (renderers == null || renderers.Length == 0) return 0f;

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            bounds.Encapsulate(renderers[i].bounds);

        return chusok.position.y - bounds.min.y;
    }

    private void ResetChusokVisuals(bool forceHide = false)
    {
        if ((!resetChusokOnEnable && !forceHide) || chusokList == null) return;

        for (int i = 0; i < chusokList.Length; i++)
        {
            if (chusokList[i] == null) continue;
            chusokList[i].gameObject.SetActive(false);
        }
    }

    private IEnumerator AnimateChusokDrop(Transform chusok, Vector3 targetPosition, int orderIndex, float dropHold, float dropDuration)
    {
        if (chusok == null) yield break;

        float duration = Mathf.Max(0.01f, dropDuration);
        float dropHeight = Mathf.Max(0f, chusokDropHeight) + Mathf.Max(0, orderIndex) * Mathf.Max(0f, chusokCascadeStepHeight);
        Vector3 startPosition = targetPosition + Vector3.up * dropHeight;
        Vector3 baseScale = chusok.localScale;
        Vector3 startScale = baseScale * Mathf.Max(0.01f, chusokStartScaleMultiplier);
        float elapsed = 0f;

        chusok.position = startPosition;
        chusok.localScale = startScale;
        chusok.gameObject.SetActive(true);

        if (dropHold > 0.001f)
            yield return new WaitForSeconds(dropHold);

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float eased = EaseOutCubic(t);
            chusok.position = Vector3.Lerp(startPosition, targetPosition, eased);
            chusok.localScale = Vector3.Lerp(startScale, baseScale, eased);
            yield return null;
        }

        chusok.position = targetPosition;
        chusok.localScale = baseScale;

        if (chusokBounceAmount > 0.001f)
            yield return StartCoroutine(AnimateChusokBounce(chusok, targetPosition));

        if (chusokImpactScaleMultiplier > 1.001f)
            yield return StartCoroutine(AnimateChusokImpactScale(chusok, baseScale));
    }

    private IEnumerator AnimateChusokBounce(Transform chusok, Vector3 basePosition)
    {
        float duration = Mathf.Max(0.01f, chusokBounceDuration);
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float offsetY = -chusokBounceAmount * Mathf.Sin(t * Mathf.PI);
            chusok.position = basePosition + Vector3.up * offsetY;
            yield return null;
        }

        chusok.position = basePosition;
    }

    private IEnumerator AnimateChusokImpactScale(Transform chusok, Vector3 baseScale)
    {
        float duration = Mathf.Max(0.01f, chusokImpactScaleDuration);
        float halfDuration = duration * 0.5f;
        Vector3 impactScale = baseScale * Mathf.Max(1f, chusokImpactScaleMultiplier);
        float elapsed = 0f;

        while (elapsed < halfDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.001f, halfDuration));
            chusok.localScale = Vector3.Lerp(baseScale, impactScale, t);
            yield return null;
        }

        elapsed = 0f;
        while (elapsed < halfDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.001f, halfDuration));
            chusok.localScale = Vector3.Lerp(impactScale, baseScale, t);
            yield return null;
        }

        chusok.localScale = baseScale;
    }

    // ─────────────────────────────────────────────────
    // 망치 감지 (공통)
    // ─────────────────────────────────────────────────

    private void TickHammer(SmoothedHand left, SmoothedHand right, System.Action onHammerFixed)
    {
        // 양손 다 보이면 망치 카운트 리셋 (크기 조절 중)
        if (left.IsValid && right.IsValid)
        {
            _hammerHitTimes.Clear();
            _wasHammerDown = false;
            return;
        }

        // 한 손만 보이는 경우만 망치 후보
        SmoothedHand hand = left.IsValid ? left : right;
        if (!hand.IsValid) return;

        if (DetectHammer(hand)) onHammerFixed?.Invoke();
    }

    private bool DetectHammer(SmoothedHand hand)
    {
        if (!hand.IsValid || Time.time < _nextHammerTime) return false;

        if (hand.GrabStrength < fistThreshold)
        {
            _wasHammerDown = false;
            return false;
        }

        // Leap-로컬 공간의 아래 방향 속도 (필터링된 위치 기반)
        Vector3 velLocal = LocalDir(hand.PalmVelocity);
        bool striking = velLocal.y < -hammerVelocity;
        bool edgeTrigger = striking && !_wasHammerDown;
        _wasHammerDown = striking;

        if (edgeTrigger)
        {
            float now = Time.time;
            _hammerHitTimes.Add(now);
            _hammerHitTimes.RemoveAll(t => now - t > hammerTimeWindow);

            if (logTransitions)
                Debug.Log($"[FloorController] 망치 타격 {_hammerHitTimes.Count}/{hammerHitCount}");

            if (_hammerHitTimes.Count >= hammerHitCount)
            {
                _hammerHitTimes.Clear();
                _nextHammerTime = Time.time + hammerCooldown;
                return true;
            }
        }

        return false;
    }

    // ─────────────────────────────────────────────────
    // 스케일 적용
    // ─────────────────────────────────────────────────

    private void ApplyScaleXZ(float delta)
    {
        Vector3 s = floorAnchor.localScale;
        float minXClamp = Mathf.Min(minScale.x, minFixableXZScale * 0.5f);
        float maxXClamp = Mathf.Max(maxScale.x, maxFixableXZScale + 1f);
        float minZClamp = Mathf.Min(minScale.z, minFixableXZScale * 0.5f);
        float maxZClamp = Mathf.Max(maxScale.z, maxFixableXZScale + 1f);

        float deltaX = delta * scaleXZSpeed * Mathf.Max(1f, xzGestureMultiplier);
        float minStep = Mathf.Max(0f, minXZScaleStep);
        if (Mathf.Abs(deltaX) < minStep)
            deltaX = Mathf.Sign(delta == 0f ? 1f : delta) * minStep;

        float newX = Mathf.Clamp(s.x + deltaX, minXClamp, maxXClamp);
        float newZ = newX / Mathf.Max(_xzRatio, 0.001f);
        newZ = Mathf.Clamp(newZ, minZClamp, maxZClamp);
        if (newZ >= maxZClamp) newX = maxZClamp * _xzRatio;

        Vector3 target = new Vector3(newX, s.y, newZ);
        floorAnchor.localScale = Vector3.Lerp(s, target, Time.deltaTime * Mathf.Max(scaleLerpSpeed, scaleXZLerpSpeed));
    }

    private void ApplyScaleY(float yDelta)
    {
        Vector3 s = floorAnchor.localScale;
        float yClampMin = Mathf.Min(minScale.y, minFixableYScale * 0.5f);
        float yClampMax = Mathf.Max(maxScale.y, maxFixableYScale + 1f);
        s.y = Mathf.Clamp(s.y + yDelta * scaleYSpeed, yClampMin, yClampMax);
        floorAnchor.localScale = s;
    }

    // ─────────────────────────────────────────────────
    // 목표 크기 판정 + 하이라이트
    // ─────────────────────────────────────────────────

    private bool CheckYInTarget()
    {
        if (floorAnchor == null) return false;
        return Mathf.Abs(floorAnchor.localScale.y - targetYScale) <= ySnapTolerance;
    }

    private bool CheckXZInTarget()
    {
        if (floorAnchor == null) return false;
        Vector3 s = floorAnchor.localScale;
        bool xOk = Mathf.Abs(s.x - targetXZScale.x) <= xzSnapTolerance;
        bool zOk = Mathf.Abs(s.z - targetXZScale.y) <= xzSnapTolerance;
        return xOk && zOk;
    }

    private bool IsXZTooSmall()
    {
        if (floorAnchor == null) return false;
        Vector3 s = floorAnchor.localScale;
        return s.x < minFixableXZScale || s.z < minFixableXZScale;
    }

    private bool IsYFixBlocked()
    {
        if (floorAnchor == null) return false;
        float y = floorAnchor.localScale.y;
        return y <= minFixableYScale || y >= maxFixableYScale;
    }

    private bool IsXZFixBlocked()
    {
        if (floorAnchor == null) return false;
        Vector3 s = floorAnchor.localScale;
        return s.x <= minFixableXZScale || s.z <= minFixableXZScale
            || s.x >= maxFixableXZScale || s.z >= maxFixableXZScale;
    }

    private void CacheHighlightOriginal()
    {
        if (_highlightCached) return;

        _highlightMaterials.Clear();
        _highlightOriginalColors.Clear();
        _highlightColorProperties.Clear();

        if (highlightRenderer != null)
            CollectHighlightMaterials(highlightRenderer);
        else if (floorAnchor != null)
        {
            highlightRenderer = FindAutoHighlightRenderer();
            Renderer[] renderers = floorAnchor.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (IsWarningRenderer(renderers[i])) continue;
                CollectHighlightMaterials(renderers[i]);
            }
        }

        if (_highlightOriginalColors.Count > 0)
            _origHighlightColor = _highlightOriginalColors[0];
        else
            _origHighlightColor = Color.white;

        _highlightCached = _highlightMaterials.Count > 0;
    }

    private void UpdateHighlight(bool inTarget)
    {
        if (!_isHighlightOn) return;
        _isHighlightOn = false;
        ApplyHighlightColor();
    }

    private void UpdateTooSmall(bool tooSmall)
    {
        if (_isTooSmallOn == tooSmall) return;
        _isTooSmallOn = tooSmall;
        ApplyHighlightColor();
    }

    /// <summary>외부/내부에서 하이라이트를 강제로 꺼야 할 때 사용 (Fix/OnEnable 등).</summary>
    private void SetHighlight(bool on)
    {
        if (!_isHighlightOn) return;
        _isHighlightOn = false;
        ApplyHighlightColor();
    }

    /// <summary>
    /// 현재 상태 조합(TooSmall / Target / Normal)에 맞춰 하이라이트 색을 적용한다.
    /// 우선순위: TooSmall(빨강) &gt; Target(노랑) &gt; Normal(원본).
    /// </summary>
    private void ApplyHighlightColor()
    {
        CacheHighlightOriginal();
        if (_highlightMaterials.Count == 0) return;

        Color c = _isTooSmallOn ? tooSmallColor : _origHighlightColor;

        for (int i = 0; i < _highlightMaterials.Count; i++)
        {
            Material mat = _highlightMaterials[i];
            if (mat == null) continue;

            string colorProperty = _highlightColorProperties[i];
            Color targetColor = _isTooSmallOn ? c : _highlightOriginalColors[i];
            mat.SetColor(colorProperty, targetColor);
        }
    }

    // ─────────────────────────────────────────────────
    // 경고 비주얼
    // ─────────────────────────────────────────────────

    private void UpdateWarning()
    {
        if (warningObject == null || floorAnchor == null) return;

        if (CurrentStep == Step.ChusokPlacement || CurrentStep == Step.Done)
        {
            warningObject.SetActive(false);
            return;
        }

        Vector3 s = floorAnchor.localScale;

        bool warnBig = s.x / maxScale.x >= warningRatio
                    || s.y / maxScale.y >= warningRatio
                    || s.z / maxScale.z >= warningRatio;

        bool warnSmall = s.x <= minScale.x * (1f + warningBuffer)
                      || s.y <= minScale.y * (1f + warningBuffer)
                      || s.z <= minScale.z * (1f + warningBuffer);

        // _isTooSmallOn = Fix 거부 임계값 미만 (XZ < minFixableXZScale 등)
        bool show = _isTooSmallOn || warnBig || warnSmall;
        warningObject.SetActive(show);

        if (show) ApplyWarningBlink();
    }

    /// <summary>warningObject의 Renderer 머티리얼 색을 빨간색으로 깜빡이게 한다.</summary>
    private void ApplyWarningBlink()
    {
        CacheWarningMaterials();
        if (_warningMats == null || _warningMats.Length == 0) return;

        // sin wave를 [0,1]로 정규화 → 어두운 빨강 ↔ 밝은 빨강 보간
        float t = Mathf.Sin(Time.time * warningBlinkSpeed * Mathf.PI * 2f) * 0.5f + 0.5f;
        Color c = Color.Lerp(warningBlinkDim, warningBlinkBright, t);

        for (int i = 0; i < _warningMats.Length; i++)
        {
            Material m = _warningMats[i];
            string prop = _warningColorProps[i];
            if (m == null || prop == null) continue;
            m.SetColor(prop, c);
        }
    }

    /// <summary>warningObject의 모든 Renderer 머티리얼을 instance로 복제·캐시.</summary>
    private void CacheWarningMaterials()
    {
        if (_warningCached) return;
        _warningCached = true;

        Renderer[] rends;
        if (warningOutlineRenderer != null)
            rends = new[] { warningOutlineRenderer };
        else if (warningObject != null)
            rends = warningObject.GetComponentsInChildren<Renderer>(true);
        else
            return;

        var matList  = new List<Material>();
        var propList = new List<string>();

        foreach (var r in rends)
        {
            if (r == null) continue;
            Material[] mats = r.materials;   // instances (deep copies — 원본 보존)
            foreach (var m in mats)
            {
                if (m == null) continue;
                string prop = null;
                if (m.HasProperty("_BaseColor")) prop = "_BaseColor";
                else if (m.HasProperty("_Color")) prop = "_Color";
                matList.Add(m);
                propList.Add(prop);
            }
        }

        _warningMats       = matList.ToArray();
        _warningColorProps = propList.ToArray();
    }

    private Renderer FindAutoHighlightRenderer()
    {
        if (floorAnchor == null) return null;

        Renderer[] renderers = floorAnchor.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            if (IsWarningRenderer(renderers[i])) continue;
            return renderers[i];
        }

        return null;
    }

    private bool IsWarningRenderer(Renderer renderer)
    {
        if (renderer == null || warningObject == null) return false;
        Transform warningTransform = warningObject.transform;
        return renderer.transform == warningTransform || renderer.transform.IsChildOf(warningTransform);
    }

    private void CollectHighlightMaterials(Renderer renderer)
    {
        if (renderer == null) return;

        Material[] materials = renderer.materials;
        for (int i = 0; i < materials.Length; i++)
        {
            Material mat = materials[i];
            if (mat == null) continue;

            if (mat.HasProperty("_BaseColor"))
            {
                _highlightMaterials.Add(mat);
                _highlightOriginalColors.Add(mat.GetColor("_BaseColor"));
                _highlightColorProperties.Add("_BaseColor");
            }
            else if (mat.HasProperty("_Color"))
            {
                _highlightMaterials.Add(mat);
                _highlightOriginalColors.Add(mat.GetColor("_Color"));
                _highlightColorProperties.Add("_Color");
            }
        }
    }

    // ─────────────────────────────────────────────────
    // 가이드 UI
    // ─────────────────────────────────────────────────

    private void RefreshGuides()
    {
        switch (CurrentStep)
        {
            case Step.HeightSizing:
                ShowGuide(guideScaleY);
                ShowGuide(guideHammer);
                break;
            case Step.WidthSizing:
                ShowGuide(guideScaleXZ);
                ShowGuide(guideHammer);
                break;
            case Step.Done:
                ShowGuide(guideDone);
                break;
        }
    }

    private void ShowGuide(GameObject guide)
    {
        if (guide == null || _shownGuides.Contains(guide)) return;
        _shownGuides.Add(guide);
        guide.SetActive(true);
        StartCoroutine(HideAfterSeconds(guide, guideDisplayTime));
    }

    private IEnumerator HideAfterSeconds(GameObject go, float seconds)
    {
        yield return new WaitForSeconds(seconds);
        if (go != null) go.SetActive(false);
    }

    // ─────────────────────────────────────────────────
    // 카메라 전환
    // ─────────────────────────────────────────────────

    private void SwitchCamera(string vcamName)
    {
        if (string.IsNullOrEmpty(vcamName)) return;
        if (cameraManager == null)
            cameraManager = FindAnyObjectByType<CameraManager>();

        RestoreFloorCameraPose(vcamName);

        if (cameraManager != null)
            cameraManager.SwitchCameraByName(vcamName);
        else if (logTransitions)
            Debug.LogWarning($"[FloorController] CameraManager 없음 — '{vcamName}' 전환 실패");
    }

    // ─────────────────────────────────────────────────
    // Leap-로컬 공간 변환 (손이 Main Camera 자식일 때도 정확)
    // ─────────────────────────────────────────────────

    private void RestoreFloorCameraPose(string cameraName)
    {
        if (!TryGetDefaultFloorCameraPose(cameraName, out FloorCameraPose pose)) return;
        if (!TryFindFloorCamera(cameraName, out CinemachineCamera vcam)) return;

        Transform camTransform = vcam.transform;
        camTransform.localPosition = pose.LocalPosition;
        camTransform.localRotation = pose.LocalRotation;
    }

    private bool TryGetDefaultFloorCameraPose(string cameraName, out FloorCameraPose pose)
    {
        switch (NormalizeCameraName(cameraName))
        {
            case "Cam_Floor_Top":
                pose = DefaultTopCameraPose;
                return true;
            case "Cam_Floor_Side":
                pose = DefaultSideCameraPose;
                return true;
            case "Cam_Floor_Chusok":
                pose = DefaultChusokCameraPose;
                return true;
            default:
                pose = default;
                return false;
        }
    }

    private bool TryFindFloorCamera(string cameraName, out CinemachineCamera camera)
    {
        camera = null;
        if (string.IsNullOrWhiteSpace(cameraName)) return false;

        string normalizedTarget = NormalizeCameraName(cameraName);
        CinemachineCamera[] allVCams = FindObjectsByType<CinemachineCamera>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        for (int i = 0; i < allVCams.Length; i++)
        {
            CinemachineCamera candidate = allVCams[i];
            if (candidate == null) continue;

            if (string.Equals(NormalizeCameraName(candidate.name), normalizedTarget, StringComparison.Ordinal))
            {
                camera = candidate;
                return true;
            }
        }

        return false;
    }

    private static string NormalizeCameraName(string cameraName)
    {
        if (string.IsNullOrWhiteSpace(cameraName)) return string.Empty;

        cameraName = cameraName.Trim();
        int duplicateSuffixIndex = cameraName.IndexOf(" (", StringComparison.Ordinal);
        if (duplicateSuffixIndex >= 0 && cameraName.EndsWith(")", StringComparison.Ordinal))
            cameraName = cameraName.Substring(0, duplicateSuffixIndex);

        return cameraName.Trim();
    }

    private Vector3 LocalDir(Vector3 worldDir)
        => leapProvider != null ? leapProvider.transform.InverseTransformDirection(worldDir) : worldDir;

    private Vector3 LocalPoint(Vector3 worldPoint)
        => leapProvider != null ? leapProvider.transform.InverseTransformPoint(worldPoint) : worldPoint;

    private static float EaseOutCubic(float t)
        => 1f - Mathf.Pow(1f - t, 3f);
}
