using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using Leap;
using Hanok.Camera;
using Unity.Cinemachine;

/// <summary>
/// Phase 4: 기단 생성 및 고정 (카메라 분할 버전)
///
/// ── Flow ──────────────────────────────────────────────────────────────────
///   Step 1. HeightSizing    — Cam_Floor_Side    — 양손 손바닥 위/아래로 Y 스케일 조절
///                           → 흰→노랑→초록 색상 피드백 + 양손 Push Down 확정 + Slam 연출
///   Step 2. WidthSizing     — Cam_Floor_Top     — 양손 주먹/펴기로 XZ 스케일 조절
///                           → 흰→노랑→초록 색상 피드백 + 양손 Push Down 확정 + Slam 연출
///   Step 3. ChusokSummon    — Cam_Floor_Chusok  — 주춧돌 호버 → 합장 → 펼치기 소환 제스처
///   Step 4. ChusokDrop      — (자동)            — 주춧돌 낙하 애니메이션 → Phase 5
///
/// ── 주요 체험 피드백 ────────────────────────────────────────────────────
///   · Ghost 기단     : 반투명 목표 크기 가이드 (흰색→초록 전환)
///   · 근접 색상      : 기단 메쉬 실시간 흰→노랑→초록 변화
///   · Push Down     : 양손 동시 아래로 밀기 → Slam(꺼짐+이펙트) 확정
///   · 주춧돌 호버    : Step 3 전환 시 주춧돌들이 목표 위치 위에 두둥실 떠있음
///   · 합장 → 펼치기 : 양손 모았다가 벌리면 주춧돌 일제 낙하 소환
///   · 낙하 캐스케이드: 주춧돌이 하나씩 바운스하며 착지
/// </summary>
public class FloorController : MonoBehaviour
{
    // ─────────────────────────────────────────────────
    // Enums
    // ─────────────────────────────────────────────────

    public enum Step { HeightSizing, WidthSizing, ChusokSummon, ChusokDrop, Done }

    private enum XZGestureType { None, Fist, Open }
    private enum YGestureType  { None, Down, Up   }

    // ─────────────────────────────────────────────────
    // Inspector ─ 기존 유지
    // ─────────────────────────────────────────────────

    [Header("Leap")]
    [SerializeField] private LeapProvider leapProvider;

    [Header("기단")]
    [Tooltip("기단_Anchor Transform — 실제 이동/스케일 대상")]
    public Transform floorAnchor;

    [Header("카메라 (Cinemachine VCam 이름)")]
    public string heightCameraName  = "Cam_Floor_Side";
    public string widthCameraName   = "Cam_Floor_Top";
    public string chusokCameraName  = "Cam_Floor_Chusok";
    public CameraManager cameraManager;

    [Header("목표 크기 (근접 판정 기준)")]
    public float   targetYScale    = 1f;
    public float   ySnapTolerance  = 0.15f;
    public Vector2 targetXZScale   = new Vector2(1f, 1f);
    public float   xzSnapTolerance = 0.2f;

    [Header("목표 근접 하이라이트 Renderer")]
    public Renderer highlightRenderer;
    public Color    highlightColor  = new Color(1f, 0.9f, 0.3f, 1f);

    [Header("크기 Fix 허용 범위")]
    public float minFixableXZScale = 0.5f;
    public float maxFixableXZScale = 1.3f;
    public float minFixableYScale  = 0.1f;
    public float maxFixableYScale  = 2f;
    public Color tooSmallColor     = new Color(1f, 0.25f, 0.25f, 1f);

    [Header("주춧돌")]
    [Tooltip("초석 Transform 배열 (14개)")]
    public Transform[] chusokList;
    public int   gridCol             = 5;
    public int   gridRow             = 3;
    public float chusokDelay         = 0.07f;
    public float chusokSurfaceOffset = 0f;

    [Header("Chusok Drop Animation")]
    public bool  resetChusokOnEnable          = true;
    public float chusokDropHeight             = 1.25f;
    public float chusokDropDuration           = 0.2f;
    [Range(0f,0.3f)] public float chusokBounceAmount = 0.06f;
    public float chusokBounceDuration         = 0.12f;
    public float chusokSettleDelay            = 0.25f;

    [Header("Chusok Cascade")]
    public float minVisibleChusokDelay        = 0.22f;
    public float minVisibleChusokDropDuration = 0.45f;
    public float chusokCascadeStepHeight      = 0.14f;
    public float chusokPreDropHold            = 0.08f;
    public float chusokStartScaleMultiplier   = 0.82f;
    public float chusokImpactScaleMultiplier  = 1.06f;
    public float chusokImpactScaleDuration    = 0.1f;

    [Header("스케일 제한")]
    public Vector3 minScale = new Vector3(0.5f, 0.5f, 0.5f);
    public Vector3 maxScale = new Vector3(3f, 2f, 3f);
    [Range(0.7f,1f)] public float warningRatio = 0.85f;

    [Header("스케일 속도")]
    public float scaleXZSpeed        = 1.2f;
    public float scaleYSpeed         = 1.5f;
    public float scaleLerpSpeed      = 10f;
    public float xzGestureMultiplier = 2.2f;
    public float minXZScaleStep      = 0.025f;
    public float scaleXZLerpSpeed    = 18f;

    [Header("제스처 임계값")]
    [Range(0f,1f)] public float fistThreshold       = 0.65f;
    [Range(0f,1f)] public float openThreshold       = 0.25f;
    [Range(0f,1f)] public float palmOrientThreshold = 0.5f;
    public float minTrialDelta = 0.005f;

    [Header("망치질 Legacy (useLegacyHammer=true 시)")]
    public bool  useLegacyHammer  = false;
    public float hammerVelocity   = 1.5f;
    public int   hammerHitCount   = 3;
    public float hammerTimeWindow = 2.0f;
    public float hammerCooldown   = 1.0f;

    [Header("경고 비주얼")]
    public GameObject warningObject;
    [Range(0f,0.5f)] public float warningBuffer = 0.2f;

    [Header("가이드 UI")]
    public GameObject guideScaleXZ;
    public GameObject guideScaleY;
    public GameObject guidePushDown;   // 양손 누르기 안내
    public GameObject guideSummon;     // 합장→펼치기 안내
    public GameObject guideDone;
    public float guideDisplayTime = 3f;

    [Header("이펙트")]
    public GameObject placeFX;

    [Header("이벤트")]
    public UnityEvent onHeightFixed;
    public UnityEvent onWidthFixed;
    public UnityEvent onChusokDone;

    // ─────────────────────────────────────────────────
    // Inspector ─ Ghost / PushDown / Slam / Color
    // ─────────────────────────────────────────────────

    [Header("── Ghost 기단 가이드 ───────────────────")]
    [Tooltip("목표 크기를 보여줄 반투명 기단 오브젝트")]
    [SerializeField] private Transform ghostAnchor;
    [SerializeField] private Color ghostFarColor  = new Color(1f,   1f,   1f,   0.22f);
    [SerializeField] private Color ghostNearColor = new Color(0.35f,1f,   0.45f,0.40f);

    [Header("── 양손 Push Down 확정 ─────────────────")]
    [SerializeField] private float pushDownVelocityThreshold = 0.9f;
    [SerializeField] private float pushDownHoldTime          = 0.10f;
    [SerializeField] private float pushDownCooldown          = 0.8f;
    [SerializeField] private bool  requireReadyToPushDown    = true;

    [Header("── Slam 연출 ─────────────────────────")]
    [SerializeField] private float slamSinkAmount = 0.12f;
    [SerializeField] private float slamDuration   = 0.4f;
    [SerializeField] private GameObject slamFX;

    [Header("── 크기 근접 색상 피드백 ─────────────")]
    [SerializeField] private Color colorIdle  = new Color(1f,   1f,   1f,   1f);
    [SerializeField] private Color colorWarm  = new Color(1f,   0.85f,0.25f,1f);
    [SerializeField] private Color colorReady = new Color(0.3f, 1f,   0.45f,1f);
    [Range(0.6f,1f)]
    [SerializeField] private float readyThreshold = 0.82f;

    // ─────────────────────────────────────────────────
    // Inspector ─ 주춧돌 소환 제스처
    // ─────────────────────────────────────────────────

    [Header("── 주춧돌 소환 (합장 → 펼치기) ────────")]
    [Tooltip("합장으로 인식하는 최대 양손 거리 (m, Leap 로컬)")]
    [SerializeField] private float prayerDistThreshold      = 0.14f;
    [Tooltip("합장 자세를 이 시간(초) 유지해야 '충전' 완료")]
    [SerializeField] private float prayerHoldTime           = 0.45f;
    [Tooltip("펼치기로 인식하는 최소 손 이동 속도 (m/s, Leap 로컬 X축)")]
    [SerializeField] private float spreadVelocityThreshold  = 0.55f;
    [Tooltip("합장 충전 중 주춧돌이 서서히 빛나도록 색 변경할 Renderer 이름 (없으면 자동)")]
    [SerializeField] private string chusokGlowProperty      = "_EmissionColor";
    [Tooltip("충전 중 발광 색")]
    [SerializeField] private Color chusokChargeGlowColor    = new Color(1f, 0.9f, 0.4f, 1f);

    [Header("── 주춧돌 호버 애니메이션 ───────────────")]
    [Tooltip("기단 상면 위 떠있는 높이 (m)")]
    [SerializeField] private float chusokHoverHeight        = 0.6f;
    [Tooltip("상하 진동 크기 (m)")]
    [SerializeField] private float chusokHoverBobAmount     = 0.05f;
    [Tooltip("상하 진동 속도 (Hz)")]
    [SerializeField] private float chusokHoverBobSpeed      = 1.8f;
    [Tooltip("호버 상태 진입 딜레이 (초, 순차 등장)")]
    [SerializeField] private float chusokHoverAppearDelay   = 0.06f;
    [Tooltip("각 주춧돌이 호버 위치까지 올라오는 시간 (초)")]
    [SerializeField] private float chusokHoverRiseDuration  = 0.35f;

    [Header("디버그")]
    public bool logTransitions = true;

    // ─────────────────────────────────────────────────
    // Runtime
    // ─────────────────────────────────────────────────

    public Step CurrentStep { get; private set; } = Step.HeightSizing;

    // Y 스케일
    private bool         _inYGesture;
    private YGestureType _yGestureType;
    private float        _lastAvgY;

    // XZ 스케일
    private bool          _inXZGesture;
    private XZGestureType _xzGestureType;
    private float         _lastHandDist;
    private float         _xzRatio;

    // 망치 Legacy
    private float            _nextHammerTime;
    private bool             _wasHammerDown;
    private readonly List<float> _hammerHitTimes = new List<float>();

    // Push-down
    private float _pushDownTimer;
    private float _nextPushDownTime;
    private bool  _isSlamming;

    // 근접 색상
    private Color _appliedProximityColor;
    private bool  _proximityInitialized;

    // Ghost
    private Material _ghostMat;
    private bool     _ghostMatCached;

    // 주춧돌 소환
    private bool                    _chusokSummonTriggered;
    private bool                    _isPraying;
    private float                   _prayerTimer;
    private bool                    _prayerCharged;        // 합장 충전 완료
    private readonly List<Vector3>  _chusokHoverTargets  = new List<Vector3>();
    private float                   _hoverBobTime;

    // 가이드 UI
    private readonly HashSet<GameObject> _shownGuides = new HashSet<GameObject>();

    // 하이라이트
    private Color                   _origHighlightColor;
    private bool                    _highlightCached;
    private bool                    _isHighlightOn;
    private bool                    _isTooSmallOn;
    private readonly List<Material> _highlightMaterials       = new List<Material>();
    private readonly List<Color>    _highlightOriginalColors  = new List<Color>();
    private readonly List<string>   _highlightColorProperties = new List<string>();
    private readonly List<Vector2>  _chusokBaseXZ             = new List<Vector2>();
    private bool                    _chusokBaseXZCached;

    private readonly struct FloorCameraPose
    {
        public readonly Vector3    LocalPosition;
        public readonly Quaternion LocalRotation;
        public FloorCameraPose(Vector3 lp, Quaternion lr) { LocalPosition = lp; LocalRotation = lr; }
    }

    private static readonly FloorCameraPose DefaultTopCameraPose =
        new FloorCameraPose(new Vector3(1.65f, 21f, 0.2f),     new Quaternion(0f,-0.7071068f,0.7071068f,0f));
    private static readonly FloorCameraPose DefaultSideCameraPose =
        new FloorCameraPose(new Vector3(-21.3f, 0.1f,-0.01f),  new Quaternion(0f,0.7071068f,0f,0.7071068f));
    private static readonly FloorCameraPose DefaultChusokCameraPose =
        new FloorCameraPose(new Vector3(1.9f, 7.8f,-25.1f),    new Quaternion(0.109371714f,0f,0f,0.9940009f));

    // ─────────────────────────────────────────────────
    // Unity Lifecycle
    // ─────────────────────────────────────────────────

    private void Awake()
    {
        if (leapProvider == null)  leapProvider  = FindAnyObjectByType<LeapProvider>();
        if (cameraManager == null) cameraManager = FindAnyObjectByType<CameraManager>();
        NormalizeChusokReferences();
        CacheChusokBaseXZ();
        CacheHighlightOriginal();
        CacheGhostMaterial();
    }

    private void OnEnable()
    {
        CurrentStep           = Step.HeightSizing;
        _inYGesture           = false;
        _yGestureType         = YGestureType.None;
        _inXZGesture          = false;
        _xzGestureType        = XZGestureType.None;
        _wasHammerDown        = false;
        _hammerHitTimes.Clear();
        _shownGuides.Clear();
        _isHighlightOn        = false;
        _isTooSmallOn         = false;
        _pushDownTimer        = 0f;
        _nextPushDownTime     = 0f;
        _isSlamming           = false;
        _proximityInitialized = false;
        _chusokSummonTriggered= false;
        _isPraying            = false;
        _prayerTimer          = 0f;
        _prayerCharged        = false;
        _chusokHoverTargets.Clear();
        _hoverBobTime         = 0f;

        if (floorAnchor != null)
            _xzRatio = floorAnchor.localScale.x / Mathf.Max(floorAnchor.localScale.z, 0.001f);

        SetupGhost();
        NormalizeChusokReferences();
        ResetChusokVisuals();
        SwitchCamera(heightCameraName);
        RefreshGuides();
        ApplyHighlightColor();
    }

    private void OnDisable()
    {
        SetGhostActive(false);
    }

    private void Update()
    {
        if (leapProvider == null || floorAnchor == null) return;
        if (CurrentStep == Step.Done || CurrentStep == Step.ChusokDrop) return;
        if (_isSlamming) return;

        Frame frame = leapProvider.CurrentFrame;
        Hand left = null, right = null;
        foreach (var h in frame.Hands)
        {
            if (h.IsLeft) left = h;
            else          right = h;
        }

        switch (CurrentStep)
        {
            case Step.HeightSizing:
                TickHeightSizing(left, right);
                if (useLegacyHammer) TickHammer(left, right, FixHeight);
                else                 TickPushDown(left, right, FixHeight);
                UpdateTooSmall(IsYFixBlocked());
                UpdateProximityColor();
                UpdateWarning();
                break;

            case Step.WidthSizing:
                TickWidthSizing(left, right);
                if (useLegacyHammer) TickHammer(left, right, FixWidth);
                else                 TickPushDown(left, right, FixWidth);
                UpdateTooSmall(IsXZFixBlocked());
                UpdateProximityColor();
                UpdateWarning();
                break;

            case Step.ChusokSummon:
                TickChusokSummon(left, right);
                UpdateChusokHoverBob();
                break;
        }
    }

    // ─────────────────────────────────────────────────
    // Step 1: Height (Y 스케일)
    // ─────────────────────────────────────────────────

    private void TickHeightSizing(Hand left, Hand right)
    {
        if (left == null || right == null)
        {
            _inYGesture = false; _yGestureType = YGestureType.None; return;
        }

        Vector3 lNorm = LocalDir(left.PalmNormal);
        Vector3 rNorm = LocalDir(right.PalmNormal);
        bool bothDown = lNorm.y < -palmOrientThreshold && rNorm.y < -palmOrientThreshold;
        bool bothUp   = lNorm.y >  palmOrientThreshold && rNorm.y >  palmOrientThreshold;
        float avgY    = (LocalPoint(left.PalmPosition).y + LocalPoint(right.PalmPosition).y) * 0.5f;

        if (bothDown || bothUp)
        {
            YGestureType newType = bothDown ? YGestureType.Down : YGestureType.Up;
            if (!_inYGesture || _yGestureType != newType)
            {
                _inYGesture = true; _yGestureType = newType; _lastAvgY = avgY;
            }
            float d = avgY - _lastAvgY;
            if (bothDown && d < 0f)     ApplyScaleY(d);
            else if (bothUp && d > 0f)  ApplyScaleY(d);
            _lastAvgY = avgY;
        }
        else { _inYGesture = false; _yGestureType = YGestureType.None; }
    }

    private void FixHeight()
    {
        if (IsYFixBlocked())
        {
            if (logTransitions)
                Debug.Log(string.Format("[FloorController] Y scale 범위 밖 — Fix 거부 (y={0:F2})",
                    floorAnchor != null ? floorAnchor.localScale.y : 0f));
            _nextPushDownTime = Time.time + pushDownCooldown; _pushDownTimer = 0f; return;
        }
        if (logTransitions) Debug.Log("[FloorController] Height Fix → Slam → WidthSizing");
        SetHighlight(false);
        StartCoroutine(SlamAndThen(delegate
        {
            CurrentStep = Step.WidthSizing;
            _nextPushDownTime = Time.time + pushDownCooldown; _pushDownTimer = 0f;
            _proximityInitialized = false;
            SwitchCamera(widthCameraName);
            onHeightFixed.Invoke();
            RefreshGuides();
        }));
    }

    // ─────────────────────────────────────────────────
    // Step 2: Width (XZ 스케일)
    // ─────────────────────────────────────────────────

    private void TickWidthSizing(Hand left, Hand right)
    {
        if (left == null || right == null)
        {
            _inXZGesture = false; _xzGestureType = XZGestureType.None; return;
        }

        bool lFist = left.GrabStrength  >= fistThreshold;
        bool rFist = right.GrabStrength >= fistThreshold;
        bool lOpen = left.GrabStrength  <= openThreshold;
        bool rOpen = right.GrabStrength <= openThreshold;

        Vector3 lPos = LocalPoint(left.PalmPosition);
        Vector3 rPos = LocalPoint(right.PalmPosition);
        float dist   = Vector2.Distance(new Vector2(lPos.x, lPos.z), new Vector2(rPos.x, rPos.z));

        bool fistActive = lFist && rFist;
        bool openActive = lOpen && rOpen;

        if (fistActive || openActive)
        {
            XZGestureType newType = fistActive ? XZGestureType.Fist : XZGestureType.Open;
            if (!_inXZGesture || _xzGestureType != newType)
            {
                _inXZGesture = true; _xzGestureType = newType; _lastHandDist = dist;
            }
            float delta = dist - _lastHandDist;
            if (fistActive && delta > 0f)      ApplyScaleXZ(delta);
            else if (openActive && delta < 0f) ApplyScaleXZ(delta);
            _lastHandDist = dist;
        }
        else { _inXZGesture = false; _xzGestureType = XZGestureType.None; }
    }

    private void FixWidth()
    {
        if (IsXZFixBlocked())
        {
            if (logTransitions)
            {
                Vector3 s = floorAnchor.localScale;
                Debug.Log(string.Format("[FloorController] XZ 범위 밖 — Fix 거부 (x={0:F2}, z={1:F2})", s.x, s.z));
            }
            _nextPushDownTime = Time.time + pushDownCooldown; _pushDownTimer = 0f; return;
        }
        if (logTransitions) Debug.Log("[FloorController] Width Fix → Slam → ChusokSummon");
        SetHighlight(false);
        UpdateTooSmall(false);
        StartCoroutine(SlamAndThen(delegate
        {
            CurrentStep = Step.ChusokSummon;
            _nextPushDownTime = Time.time + pushDownCooldown; _pushDownTimer = 0f;
            SetGhostActive(false);
            SwitchCamera(chusokCameraName);
            onWidthFixed.Invoke();
            CacheChusokBaseXZ(true);
            StartCoroutine(HoverChusokThenSummon());
        }));
    }

    // ─────────────────────────────────────────────────
    // Push Down 확정
    // ─────────────────────────────────────────────────

    private void TickPushDown(Hand left, Hand right, System.Action onConfirmed)
    {
        if (left == null || right == null) { _pushDownTimer = 0f; return; }
        if (Time.time < _nextPushDownTime || _isSlamming) return;

        if (requireReadyToPushDown)
        {
            bool blocked = (CurrentStep == Step.HeightSizing) ? IsYFixBlocked() : IsXZFixBlocked();
            if (blocked) { _pushDownTimer = 0f; return; }
        }

        Vector3 lVel = LocalDir(left.PalmVelocity);
        Vector3 rVel = LocalDir(right.PalmVelocity);
        if (lVel.y < -pushDownVelocityThreshold && rVel.y < -pushDownVelocityThreshold)
        {
            _pushDownTimer += Time.deltaTime;
            if (_pushDownTimer >= pushDownHoldTime)
            {
                _pushDownTimer = 0f;
                onConfirmed();
            }
        }
        else { _pushDownTimer = 0f; }
    }

    // ─────────────────────────────────────────────────
    // Slam 연출
    // ─────────────────────────────────────────────────

    private IEnumerator SlamAndThen(System.Action onDone)
    {
        _isSlamming = true;
        if (floorAnchor != null)
        {
            Vector3 startPos = floorAnchor.position;
            Vector3 sinkPos  = startPos + Vector3.down * slamSinkAmount;
            float elapsed    = 0f;
            float sinkTime   = slamDuration * 0.30f;

            while (elapsed < sinkTime)
            {
                elapsed += Time.deltaTime;
                floorAnchor.position = Vector3.Lerp(startPos, sinkPos,
                    EaseOutCubic(Mathf.Clamp01(elapsed / sinkTime)));
                yield return null;
            }
            floorAnchor.position = sinkPos;

            GameObject fx = (slamFX != null) ? slamFX : placeFX;
            if (fx != null) Instantiate(fx, floorAnchor.position, Quaternion.identity);

            elapsed = 0f;
            float riseTime = slamDuration * 0.70f;
            while (elapsed < riseTime)
            {
                elapsed += Time.deltaTime;
                floorAnchor.position = Vector3.Lerp(sinkPos, startPos,
                    EaseOutCubic(Mathf.Clamp01(elapsed / riseTime)));
                yield return null;
            }
            floorAnchor.position = startPos;
        }
        _isSlamming = false;
        if (onDone != null) onDone();
    }

    // ─────────────────────────────────────────────────
    // 주춧돌 호버 + 소환 제스처
    // ─────────────────────────────────────────────────

    /// <summary>주춧돌을 목표 위치 위에 순차 등장 → 합장→펼치기 대기 → 낙하</summary>
    private IEnumerator HoverChusokThenSummon()
    {
        if (chusokList == null || chusokList.Length == 0) { StartCoroutine(PlaceChusok(false)); yield break; }

        // ① 타겟 위치 계산 + 호버 위치에 주춧돌 순차 등장
        List<Vector3> positions = CalcChusokPositions();
        _chusokHoverTargets.Clear();
        _chusokSummonTriggered = false;
        _isPraying             = false;
        _prayerTimer           = 0f;
        _prayerCharged         = false;

        for (int i = 0; i < chusokList.Length && i < positions.Count; i++)
        {
            if (chusokList[i] == null) continue;
            Vector3 tp     = ResolveChusokTargetPosition(chusokList[i], positions[i]);
            Vector3 hoverP = tp + Vector3.up * chusokHoverHeight;
            _chusokHoverTargets.Add(hoverP);

            StartCoroutine(RiseToHover(chusokList[i], hoverP, i));
            if (chusokHoverAppearDelay > 0f)
                yield return new WaitForSeconds(chusokHoverAppearDelay);
        }

        // ② 모든 주춧돌 등장 완료 → 소환 가이드 표시
        ShowGuide(guideSummon);
        if (logTransitions) Debug.Log("[FloorController] 주춧돌 호버 완료 — 합장 제스처 대기");

        // ③ 소환 제스처 대기 (Update의 TickChusokSummon이 _chusokSummonTriggered 세팅)
        while (!_chusokSummonTriggered)
            yield return null;

        if (logTransitions) Debug.Log("[FloorController] 소환 트리거! 낙하 시작");
        StartCoroutine(PlaceChusok(true));
    }

    /// <summary>주춧돌 한 개가 아래서 올라와 호버 위치에 자리 잡는 애니메이션</summary>
    private IEnumerator RiseToHover(Transform chusok, Vector3 hoverPos, int index)
    {
        if (chusok == null) yield break;
        Vector3 startPos = hoverPos + Vector3.down * (chusokHoverHeight + 0.5f);
        chusok.position  = startPos;
        chusok.gameObject.SetActive(true);

        float elapsed  = 0f;
        float duration = Mathf.Max(0.1f, chusokHoverRiseDuration);
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            chusok.position = Vector3.Lerp(startPos, hoverPos,
                EaseOutCubic(Mathf.Clamp01(elapsed / duration)));
            yield return null;
        }
        chusok.position = hoverPos;
    }

    /// <summary>매 프레임 호버링 상하 진동 + 합장 충전 시 흔들림</summary>
    private void UpdateChusokHoverBob()
    {
        if (_chusokHoverTargets.Count == 0) return;
        _hoverBobTime += Time.deltaTime * chusokHoverBobSpeed;

        // 합장 충전 중이면 진동 강도 증가
        float chargeBoost  = _prayerCharged ? 2.5f : (_isPraying ? Mathf.Clamp01(_prayerTimer / prayerHoldTime) * 1.5f : 0f);
        float bobMag       = chusokHoverBobAmount * (1f + chargeBoost);
        float bobOffset    = Mathf.Sin(_hoverBobTime) * bobMag;

        int targetCount = _chusokHoverTargets.Count;
        for (int i = 0; i < chusokList.Length && i < targetCount; i++)
        {
            if (chusokList[i] == null || !chusokList[i].gameObject.activeSelf) continue;
            chusokList[i].position = _chusokHoverTargets[i] + Vector3.up * bobOffset;
        }
    }

    /// <summary>합장 → 충전 → 펼치기 제스처 감지</summary>
    private void TickChusokSummon(Hand left, Hand right)
    {
        if (_chusokSummonTriggered) return;
        if (left == null || right == null) { _prayerTimer = 0f; _isPraying = false; return; }

        Vector3 lPos  = LocalPoint(left.PalmPosition);
        Vector3 rPos  = LocalPoint(right.PalmPosition);
        float   dist  = Vector3.Distance(lPos, rPos);
        bool together = dist < prayerDistThreshold;

        if (together)
        {
            // 합장 자세 유지
            _prayerTimer += Time.deltaTime;
            _isPraying    = true;

            if (!_prayerCharged && _prayerTimer >= prayerHoldTime)
            {
                _prayerCharged = true;
                if (logTransitions) Debug.Log("[FloorController] 합장 충전 완료 — 손을 펼치세요!");
            }
        }
        else
        {
            if (_prayerCharged)
            {
                // 충전 완료 후 손이 벌어짐 → 좌우 속도 체크
                Vector3 lVel   = LocalDir(left.PalmVelocity);
                Vector3 rVel   = LocalDir(right.PalmVelocity);
                bool leftOut   = lVel.x < -spreadVelocityThreshold;
                bool rightOut  = rVel.x >  spreadVelocityThreshold;

                if (leftOut && rightOut)
                {
                    _chusokSummonTriggered = true;
                    _isPraying = false; _prayerCharged = false;
                    if (logTransitions) Debug.Log("[FloorController] ✨ 펼치기 감지 — 주춧돌 소환!");
                }
            }
            else if (!_isPraying)
            {
                _prayerTimer = 0f;
            }
            else
            {
                // 손 벌어졌지만 아직 충전 안 됨 → 리셋
                _isPraying   = false;
                _prayerTimer = 0f;
            }
        }
    }

    // ─────────────────────────────────────────────────
    // 주춧돌 낙하 배치
    // ─────────────────────────────────────────────────

    /// <param name="fromHover">true = 호버 위치에서 낙하, false = 일반 드롭</param>
    private IEnumerator PlaceChusok(bool fromHover)
    {
        CurrentStep = Step.ChusokDrop;
        if (chusokList == null || chusokList.Length == 0) { FinishPhase(); yield break; }

        List<Vector3> positions = CalcChusokPositions();
        int count = Mathf.Min(chusokList.Length, positions.Count);
        int valid = 0;
        for (int i = 0; i < count; i++) if (chusokList[i] != null) valid++;

        if (logTransitions)
            Debug.Log(string.Format("[FloorController] 주춧돌 낙하 시작 ({0}개, fromHover={1})", valid, fromHover));

        float dropInterval = Mathf.Max(chusokDelay, minVisibleChusokDelay);
        float dropDuration = Mathf.Max(chusokDropDuration, minVisibleChusokDropDuration);
        float dropHold     = Mathf.Max(0f, chusokPreDropHold);
        int   started      = 0;

        for (int i = 0; i < count; i++)
        {
            Transform chusok = chusokList[i];
            if (chusok == null) continue;
            started++;
            Vector3 tp = ResolveChusokTargetPosition(chusok, positions[i]);
            float overrideDropH = fromHover ? chusokHoverHeight : -1f;
            StartCoroutine(AnimateChusokDrop(chusok, tp, started - 1, dropHold, dropDuration, overrideDropH));
            if (started < valid) yield return new WaitForSeconds(dropInterval);
        }

        if (valid == 0) { FinishPhase(); yield break; }

        float tail = dropHold + dropDuration
                   + (chusokImpactScaleMultiplier > 1.001f ? Mathf.Max(0.01f, chusokImpactScaleDuration) : 0f)
                   + (chusokBounceAmount          > 0.001f ? Mathf.Max(0.01f, chusokBounceDuration)      : 0f)
                   + Mathf.Max(0f, chusokSettleDelay);
        yield return new WaitForSeconds(tail);
        FinishPhase();
    }

    private void FinishPhase()
    {
        CurrentStep = Step.Done;
        onChusokDone.Invoke();
        RefreshGuides();
        ScenarioManager.Instance.AdvancePhase();
        if (logTransitions) Debug.Log("[FloorController] 기단 완료 → Phase 5 (기둥)");
    }

    private List<Vector3> CalcChusokPositions()
    {
        CacheChusokBaseXZ();
        var list = new List<Vector3>(chusokList.Length);
        for (int i = 0; i < chusokList.Length; i++)
        {
            if (chusokList[i] == null || i >= _chusokBaseXZ.Count) continue;
            list.Add(new Vector3(_chusokBaseXZ[i].x, GetFloorTopY(), _chusokBaseXZ[i].y));
        }
        return list;
    }

    private void NormalizeChusokReferences()
    {
        if (chusokList == null || chusokList.Length == 0) return;
        bool changed = false;
        for (int i = 0; i < chusokList.Length; i++)
        {
            Transform r = ResolveChusokRoot(chusokList[i]);
            if (r != null && r != chusokList[i]) { chusokList[i] = r; changed = true; }
        }
        if (changed) _chusokBaseXZCached = false;
    }

    private Transform ResolveChusokRoot(Transform chusok)
    {
        if (chusok == null) return null;
        Transform named = null, cur = chusok;
        while (cur != null)
        {
            if (cur.name.StartsWith("초석", StringComparison.Ordinal)) named = cur;
            if (cur.parent != null &&
                string.Equals(cur.parent.name, "주춧돌", StringComparison.Ordinal)) return cur;
            cur = cur.parent;
        }
        return named != null ? named : chusok;
    }

    private void CacheChusokBaseXZ(bool forceRefresh = false)
    {
        NormalizeChusokReferences();
        int len = chusokList != null ? chusokList.Length : 0;
        if (!forceRefresh && _chusokBaseXZCached && _chusokBaseXZ.Count == len) return;
        _chusokBaseXZ.Clear();
        if (len == 0) { _chusokBaseXZCached = true; return; }
        for (int i = 0; i < len; i++)
        {
            _chusokBaseXZ.Add(chusokList[i] == null
                ? Vector2.zero
                : new Vector2(chusokList[i].position.x, chusokList[i].position.z));
        }
        _chusokBaseXZCached = true;
    }

    private Vector3 ResolveChusokTargetPosition(Transform chusok, Vector3 tp)
    {
        if (chusok != null) { tp.x = chusok.position.x; tp.z = chusok.position.z; }
        tp.y = GetFloorTopY() + GetChusokBottomOffset(chusok) + chusokSurfaceOffset;
        return tp;
    }

    private float GetFloorTopY()
    {
        if (floorAnchor == null) return 0f;
        Renderer r = floorAnchor.GetComponentInChildren<Renderer>();
        return r != null ? r.bounds.max.y : floorAnchor.position.y;
    }

    private float GetChusokBottomOffset(Transform chusok)
    {
        if (chusok == null) return 0f;
        Renderer[] rends = chusok.GetComponentsInChildren<Renderer>(true);
        if (rends == null || rends.Length == 0) return 0f;
        Bounds b = rends[0].bounds;
        for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
        return chusok.position.y - b.min.y;
    }

    private void ResetChusokVisuals(bool forceHide = false)
    {
        if (!resetChusokOnEnable && !forceHide) return;
        if (chusokList == null) return;
        for (int i = 0; i < chusokList.Length; i++)
            if (chusokList[i] != null) chusokList[i].gameObject.SetActive(false);
    }

    /// <param name="overrideDropH">0 이상이면 이 높이에서 낙하 시작 (fromHover 모드)</param>
    private IEnumerator AnimateChusokDrop(Transform chusok, Vector3 tp,
                                           int orderIndex, float dropHold, float dropDuration,
                                           float overrideDropH)
    {
        if (chusok == null) yield break;
        float duration = Mathf.Max(0.01f, dropDuration);
        float dropH    = overrideDropH >= 0f
            ? overrideDropH
            : Mathf.Max(0f, chusokDropHeight) + Mathf.Max(0, orderIndex) * Mathf.Max(0f, chusokCascadeStepHeight);
        Vector3 startPos = tp + Vector3.up * dropH;
        Vector3 baseScl  = chusok.localScale;
        Vector3 startScl = baseScl * Mathf.Max(0.01f, chusokStartScaleMultiplier);
        float   elapsed  = 0f;

        chusok.position   = startPos;
        chusok.localScale = startScl;
        chusok.gameObject.SetActive(true);

        if (dropHold > 0.001f) yield return new WaitForSeconds(dropHold);

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t  = EaseOutCubic(Mathf.Clamp01(elapsed / duration));
            chusok.position   = Vector3.Lerp(startPos, tp, t);
            chusok.localScale = Vector3.Lerp(startScl, baseScl, t);
            yield return null;
        }
        chusok.position   = tp;
        chusok.localScale = baseScl;

        if (chusokBounceAmount > 0.001f)
            yield return StartCoroutine(AnimateChusokBounce(chusok, tp));
        if (chusokImpactScaleMultiplier > 1.001f)
            yield return StartCoroutine(AnimateChusokImpactScale(chusok, baseScl));
    }

    private IEnumerator AnimateChusokBounce(Transform chusok, Vector3 basePos)
    {
        float dur = Mathf.Max(0.01f, chusokBounceDuration);
        float elapsed = 0f;
        while (elapsed < dur)
        {
            elapsed += Time.deltaTime;
            chusok.position = basePos + Vector3.up *
                (-chusokBounceAmount * Mathf.Sin(Mathf.Clamp01(elapsed / dur) * Mathf.PI));
            yield return null;
        }
        chusok.position = basePos;
    }

    private IEnumerator AnimateChusokImpactScale(Transform chusok, Vector3 baseScl)
    {
        float half      = Mathf.Max(0.01f, chusokImpactScaleDuration) * 0.5f;
        Vector3 impScl  = baseScl * Mathf.Max(1f, chusokImpactScaleMultiplier);
        float elapsed   = 0f;
        while (elapsed < half)
        {
            elapsed += Time.deltaTime;
            chusok.localScale = Vector3.Lerp(baseScl, impScl, Mathf.Clamp01(elapsed / Mathf.Max(0.001f, half)));
            yield return null;
        }
        elapsed = 0f;
        while (elapsed < half)
        {
            elapsed += Time.deltaTime;
            chusok.localScale = Vector3.Lerp(impScl, baseScl, Mathf.Clamp01(elapsed / Mathf.Max(0.001f, half)));
            yield return null;
        }
        chusok.localScale = baseScl;
    }

    // ─────────────────────────────────────────────────
    // 망치 Legacy
    // ─────────────────────────────────────────────────

    private void TickHammer(Hand left, Hand right, System.Action onFixed)
    {
        if (left != null && right != null) { _hammerHitTimes.Clear(); _wasHammerDown = false; return; }
        Hand hand = left ?? right;
        if (hand == null) return;
        if (DetectHammer(hand)) onFixed();
    }

    private bool DetectHammer(Hand hand)
    {
        if (hand == null || Time.time < _nextHammerTime) return false;
        if (hand.GrabStrength < fistThreshold) { _wasHammerDown = false; return false; }
        bool striking = LocalDir(hand.PalmVelocity).y < -hammerVelocity;
        bool edge     = striking && !_wasHammerDown;
        _wasHammerDown = striking;
        if (edge)
        {
            float now = Time.time;
            _hammerHitTimes.Add(now);
            _hammerHitTimes.RemoveAll(delegate(float t) { return now - t > hammerTimeWindow; });
            if (logTransitions)
                Debug.Log(string.Format("[FloorController] 망치 {0}/{1}", _hammerHitTimes.Count, hammerHitCount));
            if (_hammerHitTimes.Count >= hammerHitCount)
            {
                _hammerHitTimes.Clear(); _nextHammerTime = Time.time + hammerCooldown; return true;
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
        float minXC = Mathf.Min(minScale.x, minFixableXZScale * 0.5f);
        float maxXC = Mathf.Max(maxScale.x, maxFixableXZScale + 1f);
        float minZC = Mathf.Min(minScale.z, minFixableXZScale * 0.5f);
        float maxZC = Mathf.Max(maxScale.z, maxFixableXZScale + 1f);

        float dX = delta * scaleXZSpeed * Mathf.Max(1f, xzGestureMultiplier);
        float minStep = Mathf.Max(0f, minXZScaleStep);
        if (Mathf.Abs(dX) < minStep) dX = Mathf.Sign(delta == 0f ? 1f : delta) * minStep;

        float nX = Mathf.Clamp(s.x + dX, minXC, maxXC);
        float nZ = Mathf.Clamp(nX / Mathf.Max(_xzRatio, 0.001f), minZC, maxZC);
        if (nZ >= maxZC) nX = maxZC * _xzRatio;

        floorAnchor.localScale = Vector3.Lerp(s, new Vector3(nX, s.y, nZ),
            Time.deltaTime * Mathf.Max(scaleLerpSpeed, scaleXZLerpSpeed));
    }

    private void ApplyScaleY(float yDelta)
    {
        Vector3 s = floorAnchor.localScale;
        s.y = Mathf.Clamp(s.y + yDelta * scaleYSpeed,
            Mathf.Min(minScale.y, minFixableYScale * 0.5f),
            Mathf.Max(maxScale.y, maxFixableYScale + 1f));
        floorAnchor.localScale = s;
    }

    // ─────────────────────────────────────────────────
    // 크기 판정
    // ─────────────────────────────────────────────────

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

    // ─────────────────────────────────────────────────
    // 근접 색상 피드백
    // ─────────────────────────────────────────────────

    private float GetProximityScore()
    {
        if (floorAnchor == null) return 0f;
        Vector3 s = floorAnchor.localScale;
        if (CurrentStep == Step.HeightSizing)
        {
            return 1f - Mathf.Clamp01(Mathf.Abs(s.y - targetYScale) /
                Mathf.Max(targetYScale * 0.6f, 0.001f));
        }
        if (CurrentStep == Step.WidthSizing)
        {
            float sx = 1f - Mathf.Clamp01(Mathf.Abs(s.x - targetXZScale.x) /
                Mathf.Max(targetXZScale.x * 0.6f, 0.001f));
            float sz = 1f - Mathf.Clamp01(Mathf.Abs(s.z - targetXZScale.y) /
                Mathf.Max(targetXZScale.y * 0.6f, 0.001f));
            return (sx + sz) * 0.5f;
        }
        return 1f;
    }

    private void UpdateProximityColor()
    {
        if (_isTooSmallOn) return;
        float score = GetProximityScore();
        Color target;
        if (score >= readyThreshold)
            target = colorReady;
        else if (score >= readyThreshold * 0.5f)
            target = Color.Lerp(colorWarm, colorReady,
                (score - readyThreshold * 0.5f) / (readyThreshold * 0.5f));
        else
            target = Color.Lerp(colorIdle, colorWarm,
                score / Mathf.Max(readyThreshold * 0.5f, 0.001f));

        if (!_proximityInitialized || target != _appliedProximityColor)
        {
            _appliedProximityColor = target; _proximityInitialized = true;
            ForceApplyColor(target);
        }
        UpdateGhostColor(score);
    }

    private void ForceApplyColor(Color c)
    {
        CacheHighlightOriginal();
        for (int i = 0; i < _highlightMaterials.Count; i++)
            if (_highlightMaterials[i] != null)
                _highlightMaterials[i].SetColor(_highlightColorProperties[i], c);
    }

    // ─────────────────────────────────────────────────
    // Ghost 기단
    // ─────────────────────────────────────────────────

    private void CacheGhostMaterial()
    {
        if (_ghostMatCached || ghostAnchor == null) return;
        Renderer r = ghostAnchor.GetComponentInChildren<Renderer>(true);
        if (r != null) { _ghostMat = r.material; _ghostMatCached = true; }
    }

    private void SetupGhost()
    {
        if (ghostAnchor == null) return;
        ghostAnchor.localScale = new Vector3(targetXZScale.x, targetYScale, targetXZScale.y);
        if (floorAnchor != null) ghostAnchor.position = floorAnchor.position;
        SetGhostActive(true);
        CacheGhostMaterial();
    }

    private void SetGhostActive(bool active)
    {
        if (ghostAnchor != null) ghostAnchor.gameObject.SetActive(active);
    }

    private void UpdateGhostColor(float score)
    {
        if (_ghostMat == null) { CacheGhostMaterial(); return; }
        Color c = Color.Lerp(ghostFarColor, ghostNearColor, score);
        if (_ghostMat.HasProperty("_BaseColor"))     _ghostMat.SetColor("_BaseColor", c);
        else if (_ghostMat.HasProperty("_Color"))    _ghostMat.SetColor("_Color", c);
    }

    // ─────────────────────────────────────────────────
    // 하이라이트 (TooSmall 빨간색)
    // ─────────────────────────────────────────────────

    private void CacheHighlightOriginal()
    {
        if (_highlightCached) return;
        _highlightMaterials.Clear(); _highlightOriginalColors.Clear(); _highlightColorProperties.Clear();
        if (highlightRenderer != null)
            CollectHighlightMaterials(highlightRenderer);
        else if (floorAnchor != null)
        {
            highlightRenderer = FindAutoHighlightRenderer();
            Renderer[] rends  = floorAnchor.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
                if (!IsWarningRenderer(rends[i])) CollectHighlightMaterials(rends[i]);
        }
        _origHighlightColor = _highlightOriginalColors.Count > 0
            ? _highlightOriginalColors[0] : Color.white;
        _highlightCached = _highlightMaterials.Count > 0;
    }

    private void UpdateTooSmall(bool tooSmall)
    {
        if (_isTooSmallOn == tooSmall) return;
        _isTooSmallOn = tooSmall;
        ApplyHighlightColor();
        if (_isTooSmallOn) _proximityInitialized = false;
    }

    private void SetHighlight(bool on)
    {
        if (!_isHighlightOn) return;
        _isHighlightOn = false;
        ApplyHighlightColor();
    }

    private void ApplyHighlightColor()
    {
        CacheHighlightOriginal();
        for (int i = 0; i < _highlightMaterials.Count; i++)
        {
            if (_highlightMaterials[i] == null) continue;
            Color c = _isTooSmallOn ? tooSmallColor : _highlightOriginalColors[i];
            _highlightMaterials[i].SetColor(_highlightColorProperties[i], c);
        }
    }

    // ─────────────────────────────────────────────────
    // 경고 비주얼
    // ─────────────────────────────────────────────────

    private void UpdateWarning()
    {
        if (warningObject == null || floorAnchor == null) return;
        if (CurrentStep == Step.ChusokSummon || CurrentStep == Step.ChusokDrop || CurrentStep == Step.Done)
        { warningObject.SetActive(false); return; }
        if (_isTooSmallOn) { warningObject.SetActive(false); return; }
        Vector3 s = floorAnchor.localScale;
        bool big   = s.x/maxScale.x >= warningRatio || s.y/maxScale.y >= warningRatio || s.z/maxScale.z >= warningRatio;
        bool small = s.x <= minScale.x*(1f+warningBuffer) || s.y <= minScale.y*(1f+warningBuffer) || s.z <= minScale.z*(1f+warningBuffer);
        warningObject.SetActive(big || small);
    }

    private Renderer FindAutoHighlightRenderer()
    {
        if (floorAnchor == null) return null;
        Renderer[] rends = floorAnchor.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < rends.Length; i++) if (!IsWarningRenderer(rends[i])) return rends[i];
        return null;
    }

    private bool IsWarningRenderer(Renderer r)
    {
        if (r == null || warningObject == null) return false;
        Transform wt = warningObject.transform;
        return r.transform == wt || r.transform.IsChildOf(wt);
    }

    private void CollectHighlightMaterials(Renderer renderer)
    {
        if (renderer == null) return;
        Material[] mats = renderer.materials;
        for (int i = 0; i < mats.Length; i++)
        {
            if (mats[i] == null) continue;
            if (mats[i].HasProperty("_BaseColor"))
            { _highlightMaterials.Add(mats[i]); _highlightOriginalColors.Add(mats[i].GetColor("_BaseColor")); _highlightColorProperties.Add("_BaseColor"); }
            else if (mats[i].HasProperty("_Color"))
            { _highlightMaterials.Add(mats[i]); _highlightOriginalColors.Add(mats[i].GetColor("_Color")); _highlightColorProperties.Add("_Color"); }
        }
    }

    // ─────────────────────────────────────────────────
    // 가이드 UI
    // ─────────────────────────────────────────────────

    private void RefreshGuides()
    {
        switch (CurrentStep)
        {
            case Step.HeightSizing:  ShowGuide(guideScaleY);   ShowGuide(guidePushDown); break;
            case Step.WidthSizing:   ShowGuide(guideScaleXZ);  ShowGuide(guidePushDown); break;
            case Step.Done:          ShowGuide(guideDone);      break;
        }
    }

    private void ShowGuide(GameObject guide)
    {
        if (guide == null || _shownGuides.Contains(guide)) return;
        _shownGuides.Add(guide);
        guide.SetActive(true);
        StartCoroutine(HideAfterSeconds(guide, guideDisplayTime));
    }

    private IEnumerator HideAfterSeconds(GameObject go, float sec)
    {
        yield return new WaitForSeconds(sec);
        if (go != null) go.SetActive(false);
    }

    // ─────────────────────────────────────────────────
    // 카메라 전환
    // ─────────────────────────────────────────────────

    private void SwitchCamera(string vcamName)
    {
        if (string.IsNullOrEmpty(vcamName)) return;
        if (cameraManager == null) cameraManager = FindAnyObjectByType<CameraManager>();
        RestoreFloorCameraPose(vcamName);
        if (cameraManager != null) cameraManager.SwitchCameraByName(vcamName);
        else if (logTransitions)
            Debug.LogWarning(string.Format("[FloorController] CameraManager 없음 — '{0}' 전환 실패", vcamName));
    }

    private void RestoreFloorCameraPose(string name)
    {
        FloorCameraPose pose; CinemachineCamera vcam;
        if (!TryGetDefaultFloorCameraPose(name, out pose)) return;
        if (!TryFindFloorCamera(name, out vcam)) return;
        vcam.transform.localPosition = pose.LocalPosition;
        vcam.transform.localRotation = pose.LocalRotation;
    }

    private bool TryGetDefaultFloorCameraPose(string name, out FloorCameraPose pose)
    {
        switch (NormalizeCameraName(name))
        {
            case "Cam_Floor_Top":    pose = DefaultTopCameraPose;     return true;
            case "Cam_Floor_Side":   pose = DefaultSideCameraPose;    return true;
            case "Cam_Floor_Chusok": pose = DefaultChusokCameraPose;  return true;
            default:                 pose = default(FloorCameraPose); return false;
        }
    }

    private bool TryFindFloorCamera(string name, out CinemachineCamera camera)
    {
        camera = null;
        if (string.IsNullOrWhiteSpace(name)) return false;
        string target = NormalizeCameraName(name);
        CinemachineCamera[] all = FindObjectsByType<CinemachineCamera>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] == null) continue;
            if (string.Equals(NormalizeCameraName(all[i].name), target, StringComparison.Ordinal))
            { camera = all[i]; return true; }
        }
        return false;
    }

    private static string NormalizeCameraName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return string.Empty;
        name = name.Trim();
        int idx = name.IndexOf(" (", StringComparison.Ordinal);
        if (idx >= 0 && name.EndsWith(")", StringComparison.Ordinal))
            name = name.Substring(0, idx);
        return name.Trim();
    }

    // ─────────────────────────────────────────────────
    // Leap 로컬 변환 / Easing
    // ─────────────────────────────────────────────────

    private Vector3 LocalDir(Vector3 w)   => leapProvider != null ? leapProvider.transform.InverseTransformDirection(w) : w;
    private Vector3 LocalPoint(Vector3 w) => leapProvider != null ? leapProvider.transform.InverseTransformPoint(w) : w;
    private static float EaseOutCubic(float t) => 1f - Mathf.Pow(1f - t, 3f);
}
