using UnityEngine;
using UnityEngine.Events;
using Leap;
using Hanok.Interaction;

/// <summary>
/// Phase 6: 吏遺??앹꽦 諛?怨좎젙 (A?????뚰솚/怨좎뒪???ㅻ깄)
///
/// <para><b>?먮쫫</b></para>
/// 1. Phase 吏꾩엯(OnEnable) ??roofObject瑜?spawnAnchor ?꾩튂/?ㅼ??쇰줈 由ъ뀑
/// 2. ghostTarget(諛섑닾紐?媛?대뱶) ?꾩튂 洹쇱쿂濡?Drag + ?ㅼ???留욎텛湲?
/// 3. 洹쇱쿂?먯꽌 留앹튂吏???targetAnchor ?꾩튂/?ㅼ??쇰줈 ?ㅻ깄 ??Fix ???ㅼ쓬 Phase
///
/// <para><b>?쒖뒪泥?/b></para>
/// - ????Pinch ??吏遺??좏깮 ??Drag ?대룞
/// - ?묒넀 二쇰㉨ ?????ъ씠 嫄곕━ 蹂?붾줈 Uniform ?ㅼ???
/// - ????癒몃━ ?????꾨옒濡??대젮移섍린 ??Fix ??ScenarioManager.AdvancePhase()
///
/// <para><b>蹂대쪟</b></para>
/// - ?묒넀 roll 李⑥씠濡?吏遺?媛곷룄 ?쒖뼱??吏遺뺤씠 ?⑥닚 Transform ?뚯쟾 ??곸씠 ?꾨땲?쇱꽌 蹂대쪟.
/// </summary>
public class RoofController : MonoBehaviour
{
    public enum Mode { Idle, Drag, ScaleUniform, Fixed }

    [Header("Leap")]
    [SerializeField] private LeapProvider leapProvider;
    [Tooltip("???⑤┝ 蹂닿컙 (One Euro Filter). 鍮꾩슦硫??먮룞 ?먯깋/?앹꽦??")]
    public HandSmoother handSmoother;

    [Header("Inspector")]
    public Transform roofObject;
    [Tooltip("Pinch ?좏깮 ?먯젙??Collider (吏遺뺢낵 媛숈? ?ㅻ툕?앺듃?щ룄 ??")]
    public Collider roofCollider;

    [Header("?뚰솚 / 紐⑺몴 ?꾩튂 (A??")]
    [Tooltip("Phase 吏꾩엯 ??吏遺뺤씠 ?깆옣???꾩튂 (?ъ슜????怨듭쨷 異붿쿇)")]
    public Transform spawnAnchor;
    [Tooltip("?뚰솚 ???곸슜??珥덇린 ?ㅼ???(x=y=z)")]
    public float spawnUniformScale = 0.4f;
    [Tooltip("Inspector field.")]
    public Transform targetAnchor;
    [Tooltip("???ㅼ???遺洹쇱뿉 留욎쑝硫?'紐⑺몴 ?ш린'濡??먯젙")]
    public float targetUniformScale = 1f;
    [Tooltip("紐⑺몴???嫄곕━媛 ??媛??대궡硫??ㅻ깄 ?덉슜 (m)")]
    public float snapDistance = 0.6f;
    [Tooltip("紐⑺몴 ?ㅼ??쇨낵??李④? ??媛??대궡硫??ㅻ깄 ?덉슜 (鍮꾩쑉 0~1)")]
    public float snapScaleTolerance = 0.3f;
    [Tooltip("?ㅻ깄 議곌굔 遺덉땐議???留앹튂吏덊븯硫?洹??먮━?먯꽌 Fix ?좎? ?щ?")]
    public bool allowFixWithoutSnap = true;
    [Tooltip("prev_Roof??遺숈뼱?덈뒗 GhostRenderer ???ㅻ깄 媛????怨⑤뱶 ?꾩뒪")]
    public GhostRenderer ghostRenderer;

    [Header("Pinch / Drag")]
    [Range(0f, 1f)] public float pinchSelectThreshold = 0.85f;
    [Tooltip("Pinch ?꾩튂?먯꽌 Collider源뚯? ?덉슜 嫄곕━(m)")]
    public float pinchSelectRadius = 0.15f;

    [Header("Inspector")]
    [Range(0f, 1f), Tooltip("??媛??댁긽?대㈃ '二쇰㉨'")] public float fistThreshold = 0.8f;

    [Header("?ㅼ???誘쇨컧??/ ?쒗븳")]
    public float scaleUniformSpeed = 1.2f;
    public float minUniformScale = 0.4f;
    public float maxUniformScale = 4f;

    [Header("留앹튂吏?Fix) 媛먯?")]
    public float hammerDownVelocity = 1.5f;
    [Range(-1f, 0f)] public float hammerPalmDownThreshold = -0.4f;
    public float hammerCooldown = 1.0f;

    [Header("媛?대뱶 UI (?좏깮)")]
    public GameObject guidePinchDrag;
    public GameObject guideScaleUniform;
    public GameObject guideHammer;
    public GameObject guideFixed;

    [Header("Inspector")]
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
        if (leapProvider == null) Debug.LogError("[RoofController] LeapProvider媛 ?ъ뿉 ?놁뒿?덈떎.");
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

        // raw ???꾪꽣留곷맂 SmoothedHand. handSmoother ?놁쑝硫?raw 洹몃?濡??⑥뒪?ㅻ（.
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

    /// <summary>HandSmoother媛 ?놁쓣 ??raw ?곗씠?곕? SmoothedHand 紐⑥뼇?쇰줈 洹몃?濡?媛먯떬??</summary>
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
            Debug.Log("[RoofController] 紐⑺몴 洹쇱쿂/?ш린 議곌굔 遺덉땐議???Fix 嫄곕?");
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
            ? "[RoofController] 吏遺??ㅻ깄 Fix ?꾨즺 ???ㅼ쓬 Phase"
            : "[RoofController] 吏遺?Fix ?꾨즺(?ㅻ깄 ?놁쓬) ???ㅼ쓬 Phase");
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
