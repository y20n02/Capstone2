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
/// Phase 4: 湲곕떒 ?앹꽦 諛?怨좎젙 (移대찓??遺꾪븷 踰꾩쟾)
///
/// Flow:
///   Step 1. HeightSizing  ??Cam_Floor_Side    ??Y ?ㅼ???議곗젅 (?먮컮?????꾨옒)
///   Step 2. WidthSizing   ??Cam_Floor_Top     ??XZ ?ㅼ???議곗젅 (?묒넀 二쇰㉨/?닿린)
///   Step 3. ChusokPlacement ??Cam_Floor_Chusok ??二쇱때???먮룞 諛곗튂 ??Phase 5
///
/// 媛?Step留덈떎 ????二쇰㉨ 3? ?곗냽 ???ㅼ쓬 Step + 移대찓???꾪솚.
/// 紐⑺몴 ?ш린 洹쇱쿂硫?highlightRenderer媛 ?몃??됱쑝濡?蹂??(泥댄뿕 媛?대뱶).
///
/// ?먯씠 Main Camera???먯떇???뚮룄 ?쒖뒪泥섍? ?뺥솗???몄떇?섎룄濡?Leap-濡쒖뺄
/// 怨듦컙?먯꽌 PalmNormal/PalmVelocity瑜??먯젙?쒕떎.
/// </summary>
public class FloorController : MonoBehaviour
{
    // ?????????????????????????????????????????????????
    // Enums
    // ?????????????????????????????????????????????????

    public enum Step { HeightSizing, WidthSizing, ChusokPlacement, Done }

    private enum XZGestureType { None, Fist, Open }
    private enum YGestureType { None, Down, Up }

    // ?????????????????????????????????????????????????
    // Inspector
    // ?????????????????????????????????????????????????

    [Header("Leap")]
    [SerializeField] private LeapProvider leapProvider;
    [Tooltip("???⑤┝ 蹂닿컙 (One Euro Filter). 鍮꾩슦硫??먮룞 ?먯깋?섎ŉ, ?놁쑝硫?raw ?곗씠???ъ슜.")]
    public HandSmoother handSmoother;

    [Header("湲곕떒")]
    [Tooltip("Inspector field.")]
    public Transform floorAnchor;

    [Header("移대찓??(Cinemachine VCam ?대쫫)")]
    public string heightCameraName = "Cam_Floor_Side";
    public string widthCameraName  = "Cam_Floor_Top";
    public string chusokCameraName = "Cam_Floor_Chusok";
    [Tooltip("鍮꾩슦硫??고??꾩뿉 FindAnyObjectByType<CameraManager>()濡??먮룞 ?먯깋")]
    public CameraManager cameraManager;

    [Header("紐⑺몴 ?ш린 (?몃????섏씠?쇱씠???먯젙)")]
    [Tooltip("紐⑺몴 Y ?ㅼ???(??媛?짹ySnapTolerance 踰붿쐞???ㅼ뼱?ㅻ㈃ ?섏씠?쇱씠??")]
    public float targetYScale = 1f;
    public float ySnapTolerance = 0.15f;
    [Tooltip("紐⑺몴 X/Z ?ㅼ?????鍮꾩쑉 怨좎젙 紐⑤뱶?먯꽑 X留??곗엫")]
    public Vector2 targetXZScale = new Vector2(1f, 1f);
    public float xzSnapTolerance = 0.2f;

    [Header("Inspector")]
    [Tooltip("紐⑺몴 ?ш린 洹쇱쿂?????됱씠 諛붾?Renderer (湲곕떒 硫붿돩)")]
    public Renderer highlightRenderer;
    public Color highlightColor = new Color(1f, 0.9f, 0.3f, 1f);

    [Header("?ш린 ?덈Т ?묒쓬 (Fix 嫄곕?)")]
    [Tooltip("XZ ?ㅼ???以??섎굹?쇰룄 ??媛?誘몃쭔?대㈃ 鍮④컺寃??쒖떆?섍퀬 留앹튂吏?Fix瑜?嫄곕?")]
    public float minFixableXZScale = 0.5f;
    public float maxFixableXZScale = 1.3f;
    public float minFixableYScale = 0.1f;
    public float maxFixableYScale = 2f;
    [Tooltip("Inspector field.")]
    public Color tooSmallColor = new Color(1f, 0.25f, 0.25f, 1f);

    [Header("Inspector")]
    [Tooltip("珥덉꽍 0~13 ?쒖꽌?濡?(14媛?")]
    public Transform[] chusokList;
    [Tooltip("4移맡?移?洹몃━??(col=5, row=3)")]
    public int gridCol = 5;
    public int gridRow = 3;
    [Tooltip("二쇱때??諛곗튂 媛꾧꺽 (珥?")]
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

    [Header("?ㅼ????쒗븳")]
    public Vector3 minScale = new Vector3(0.5f, 0.5f, 0.5f);
    public Vector3 maxScale = new Vector3(3f, 2f, 3f);
    [Tooltip("maxScale ?鍮???鍮꾩쑉 ?댁긽?대㈃ 寃쎄퀬")]
    [Range(0.7f, 1f)] public float warningRatio = 0.85f;

    [Header("?ㅼ????띾룄")]
    public float scaleXZSpeed = 1.2f;
    public float scaleYSpeed  = 1.5f;
    public float scaleLerpSpeed = 10f;
    public float xzGestureMultiplier = 2.2f;
    public float minXZScaleStep = 0.025f;
    public float scaleXZLerpSpeed = 18f;

    [Header("Inspector")]
    [Range(0f, 1f)] public float fistThreshold = 0.65f;
    [Range(0f, 1f)] public float openThreshold = 0.25f;
    [Tooltip("?먮컮???먮벑 諛⑺뼢 ?먯젙: PalmNormal.y ?덈뙎媛믪씠 ???댁긽?대㈃ Up/Down?쇰줈 ?몄떇 (Leap-濡쒖뺄)")]
    [Range(0f, 1f)] public float palmOrientThreshold = 0.5f;
    [Tooltip("?쒖뒪泥섎? '?쒕룄?덈떎'怨??몄젙?섎뒗 理쒖냼 ???대룞??m)")]
    public float minTrialDelta = 0.005f;

    [Header("留앹튂吏?(????二쇰㉨ 3?)")]
    [Tooltip("?섎몢瑜닿린濡??몄젙?섎뒗 理쒖냼 ?섑뼢 ?띾룄 (m/s, Leap-濡쒖뺄)")]
    public float hammerVelocity = 1.5f;
    [Tooltip("?寃??잛닔媛 ??媛??댁긽?대㈃ Fix ?몄떇")]
    public int hammerHitCount = 3;
    [Tooltip("hammerHitCount ?瑜????쒓컙(珥? ?덉뿉 ?댁빞 ?몄떇")]
    public float hammerTimeWindow = 2.0f;
    public float hammerCooldown = 1.0f;

    [Header("Inspector")]
    [Tooltip("?ㅼ???寃쎄퀬 ??耳쒖쭏 ?ㅻ툕?앺듃 (Warning_Outline ??. Fix 嫄곕? ?곹깭?먯꽌 ?됱씠 鍮④컺寃?源쒕묀??")]
    public GameObject warningObject;
    [Tooltip("warningObject ?덉뿉???됱쓣 蹂寃쏀븷 Renderer (鍮꾩슦硫??먯떇??泥?Renderer ?먮룞 ?ъ슜)")]
    public Renderer warningOutlineRenderer;
    [Tooltip("Fix 嫄곕? ?곹깭?먯꽌 源쒕묀??諛앹? 鍮④컯")]
    public Color warningBlinkBright = new Color(1f, 0.15f, 0.15f, 1f);
    [Tooltip("Fix 嫄곕? ?곹깭?먯꽌 源쒕묀???대몢??鍮④컯")]
    public Color warningBlinkDim    = new Color(0.45f, 0f, 0f, 1f);
    [Tooltip("Inspector field.")]
    public float warningBlinkSpeed = 4f;
    [Range(0f, 0.5f)] public float warningBuffer = 0.2f;

    [Header("媛?대뱶 UI")]
    public GameObject guideScaleXZ;
    public GameObject guideScaleY;
    public GameObject guideHammer;
    public GameObject guideDone;
    public float guideDisplayTime = 3f;

    [Header("Inspector")]
    [Tooltip("Inspector field.")]
    public GameObject placeFX;

    [Header("Inspector")]
    public UnityEvent onHeightFixed;
    public UnityEvent onWidthFixed;
    public UnityEvent onChusokDone;

    [Header("Inspector")]
    public bool logTransitions = true;

    // ?????????????????????????????????????????????????
    // Runtime
    // ?????????????????????????????????????????????????

    public Step CurrentStep { get; private set; } = Step.HeightSizing;

    // Y ?ㅼ???
    private bool _inYGesture;
    private YGestureType _yGestureType;
    private float _lastAvgY;

    // XZ ?ㅼ???
    private bool _inXZGesture;
    private XZGestureType _xzGestureType;
    private float _lastHandDist;
    private float _xzRatio; // 珥덇린 X:Z 鍮꾩쑉

    // 留앹튂
    private float _nextHammerTime;
    private bool _wasHammerDown;
    private readonly List<float> _hammerHitTimes = new List<float>();

    // 媛?대뱶 UI (??踰??쒖떆??寃?異붿쟻)
    private readonly HashSet<GameObject> _shownGuides = new HashSet<GameObject>();

    // ?섏씠?쇱씠???곹깭
    private Color _origHighlightColor;
    private bool _highlightCached;
    private bool _isHighlightOn;
    private bool _isTooSmallOn;
    private readonly List<Material> _highlightMaterials = new List<Material>();
    private readonly List<Color> _highlightOriginalColors = new List<Color>();
    private readonly List<string> _highlightColorProperties = new List<string>();
    private readonly List<Vector2> _chusokBaseXZ = new List<Vector2>();
    private bool _chusokBaseXZCached;

    // 寃쎄퀬 ?뚮몢由?癒명떚由ъ뼹 罹먯떆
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

    // ?????????????????????????????????????????????????
    // Unity Lifecycle
    // ?????????????????????????????????????????????????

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

        // raw Hand ??SmoothedHand (One Euro Filter). HandSmoother ?놁쑝硫?raw 洹몃?濡??⑥뒪?ㅻ（.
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

    /// <summary>HandSmoother媛 ?놁쓣 ??raw ?곗씠?곕? 洹몃?濡?SmoothedHand 紐⑥뼇?쇰줈 媛먯떬??</summary>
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

    // ?????????????????????????????????????????????????
    // Step 1: Height (Y ?ㅼ???
    // ?????????????????????????????????????????????????

    private void TickHeightSizing(SmoothedHand left, SmoothedHand right)
    {
        if (!left.IsValid || !right.IsValid)
        {
            _inYGesture = false;
            _yGestureType = YGestureType.None;
            return;
        }

        // Leap-濡쒖뺄 怨듦컙?먯꽌 PalmNormal Y ?먯젙
        Vector3 lNormL = LocalDir(left.PalmNormal);
        Vector3 rNormL = LocalDir(right.PalmNormal);
        bool bothPalmDown = lNormL.y < -palmOrientThreshold && rNormL.y < -palmOrientThreshold;
        bool bothPalmUp   = lNormL.y >  palmOrientThreshold && rNormL.y >  palmOrientThreshold;

        // Leap-濡쒖뺄 怨듦컙?먯꽌 ???꾩튂??Y ?됯퇏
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
            Debug.Log("[FloorController] Height Fix ??WidthSizing ?꾪솚");

        CurrentStep = Step.WidthSizing;
        _nextHammerTime = Time.time + hammerCooldown;
        _hammerHitTimes.Clear();

        SwitchCamera(widthCameraName);
        onHeightFixed?.Invoke();
        if (placeFX != null) Instantiate(placeFX, floorAnchor.position, Quaternion.identity);

        SetHighlight(false);
        RefreshGuides();
    }

    // ?????????????????????????????????????????????????
    // Step 2: Width (XZ ?ㅼ???
    // ?????????????????????????????????????????????????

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

        // Leap-濡쒖뺄 怨듦컙???섑룊 嫄곕━ (Leap X쨌Z ?됰㈃)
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
        // ?ш린媛 ?덈Т ?묒쑝硫?Fix 嫄곕?
        if (IsXZFixBlocked())
        {
            if (logTransitions)
            {
                Vector3 s = floorAnchor.localScale;
                Debug.Log($"[FloorController] XZ ?ㅼ????덈Т ?묒쓬 (x={s.x:F2}, z={s.z:F2}, min={minFixableXZScale}) ??Fix 嫄곕?");
            }
            _nextHammerTime = Time.time + hammerCooldown;
            _hammerHitTimes.Clear();
            _wasHammerDown = false;
            return;
        }

        if (logTransitions)
            Debug.Log("[FloorController] Width Fix ??ChusokPlacement ?꾪솚");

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

    // ?????????????????????????????????????????????????
    // Step 3: 二쇱때???먮룞 諛곗튂
    // ?????????????????????????????????????????????????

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
            Debug.Log($"[FloorController] 二쇱때??諛곗튂 ?쒖옉 ({validCount}媛? delay={chusokDelay:F2}, drop={chusokDropDuration:F2})");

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
            Debug.Log("[FloorController] 湲곕떒 ?꾨즺 ??Phase 5 (湲곕뫁)");
    }

    /// <summary>湲곕떒 Bounds 湲곗??쇰줈 ?멸낸 gridCol횞gridRow ?꾩튂 怨꾩궛 (14媛?</summary>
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
            if (current.name.StartsWith("珥덉꽍", StringComparison.Ordinal))
                namedCandidate = current;

            if (current.parent != null && current.parent.name.Contains("Chusok", StringComparison.Ordinal))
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

    // ?????????????????????????????????????????????????
    // 留앹튂 媛먯? (怨듯넻)
    // ?????????????????????????????????????????????????

    private void TickHammer(SmoothedHand left, SmoothedHand right, System.Action onHammerFixed)
    {
        // ?묒넀 ??蹂댁씠硫?留앹튂 移댁슫??由ъ뀑 (?ш린 議곗젅 以?
        if (left.IsValid && right.IsValid)
        {
            _hammerHitTimes.Clear();
            _wasHammerDown = false;
            return;
        }

        // ???먮쭔 蹂댁씠??寃쎌슦留?留앹튂 ?꾨낫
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

        // Leap-濡쒖뺄 怨듦컙???꾨옒 諛⑺뼢 ?띾룄 (?꾪꽣留곷맂 ?꾩튂 湲곕컲)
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
                Debug.Log($"[FloorController] 留앹튂 ?寃?{_hammerHitTimes.Count}/{hammerHitCount}");

            if (_hammerHitTimes.Count >= hammerHitCount)
            {
                _hammerHitTimes.Clear();
                _nextHammerTime = Time.time + hammerCooldown;
                return true;
            }
        }

        return false;
    }

    // ?????????????????????????????????????????????????
    // ?ㅼ????곸슜
    // ?????????????????????????????????????????????????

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

    // ?????????????????????????????????????????????????
    // 紐⑺몴 ?ш린 ?먯젙 + ?섏씠?쇱씠??
    // ?????????????????????????????????????????????????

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

    /// <summary>?몃?/?대??먯꽌 ?섏씠?쇱씠?몃? 媛뺤젣濡?爰쇱빞 ?????ъ슜 (Fix/OnEnable ??.</summary>
    private void SetHighlight(bool on)
    {
        if (!_isHighlightOn) return;
        _isHighlightOn = false;
        ApplyHighlightColor();
    }

    /// <summary>
    /// ?꾩옱 ?곹깭 議고빀(TooSmall / Target / Normal)??留욎떠 ?섏씠?쇱씠???됱쓣 ?곸슜?쒕떎.
    /// ?곗꽑?쒖쐞: TooSmall(鍮④컯) &gt; Target(?몃옉) &gt; Normal(?먮낯).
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

    // ?????????????????????????????????????????????????
    // 寃쎄퀬 鍮꾩＜??
    // ?????????????????????????????????????????????????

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

        // _isTooSmallOn = Fix 嫄곕? ?꾧퀎媛?誘몃쭔 (XZ < minFixableXZScale ??
        bool show = _isTooSmallOn || warnBig || warnSmall;
        warningObject.SetActive(show);

        if (show) ApplyWarningBlink();
    }

    /// <summary>warningObject??Renderer 癒명떚由ъ뼹 ?됱쓣 鍮④컙?됱쑝濡?源쒕묀?닿쾶 ?쒕떎.</summary>
    private void ApplyWarningBlink()
    {
        CacheWarningMaterials();
        if (_warningMats == null || _warningMats.Length == 0) return;

        // sin wave瑜?[0,1]濡??뺢퇋?????대몢??鍮④컯 ??諛앹? 鍮④컯 蹂닿컙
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

    /// <summary>warningObject??紐⑤뱺 Renderer 癒명떚由ъ뼹??instance濡?蹂듭젣쨌罹먯떆.</summary>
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
            Material[] mats = r.materials;   // instances (deep copies ???먮낯 蹂댁〈)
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

    // ?????????????????????????????????????????????????
    // 媛?대뱶 UI
    // ?????????????????????????????????????????????????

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

    // ?????????????????????????????????????????????????
    // 移대찓???꾪솚
    // ?????????????????????????????????????????????????

    private void SwitchCamera(string vcamName)
    {
        if (string.IsNullOrEmpty(vcamName)) return;
        if (cameraManager == null)
            cameraManager = FindAnyObjectByType<CameraManager>();

        RestoreFloorCameraPose(vcamName);

        if (cameraManager != null)
            cameraManager.SwitchCameraByName(vcamName);
        else if (logTransitions)
            Debug.LogWarning($"[FloorController] CameraManager ?놁쓬 ??'{vcamName}' ?꾪솚 ?ㅽ뙣");
    }

    // ?????????????????????????????????????????????????
    // Leap-濡쒖뺄 怨듦컙 蹂??(?먯씠 Main Camera ?먯떇???뚮룄 ?뺥솗)
    // ?????????????????????????????????????????????????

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
