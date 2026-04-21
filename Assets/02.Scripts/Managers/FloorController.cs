using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using Leap;

/// <summary>
/// Phase 4: 기단 생성 및 고정
///
/// Step 1. 크기/높이 조절
///   - 양손 주먹(fist) + 거리 증가  → XZ 스케일 커짐 (비율 고정)
///   - 양손 손펴기(open) + 거리 감소 → XZ 스케일 작아짐 (비율 고정)
///   - 양손 손바닥이 Leap Motion 향(아래) + 손 아래로 → Y 스케일 줄어듦
///   - 양손 손등이 Leap Motion 향(위) + 손 위로    → Y 스케일 늘어남
///   - 최대치/최소치 근접 → warningObject 활성화 (빨간 테두리)
///   - XZ, Y 각각 한 번 이상 조절 → 망치 가이드 UI 등장
///
/// Step 2. 망치로 크기 Fix
///   - Overhead Strike → 크기 확정, 위치 이동 가이드 등장
///
/// Step 3. 위치 이동
///   - Pinch + Drag, 그리드 스냅
///   - 파란 가이드라인(guidePlacing) 활성화
///   - Pinch 해제 → 이펙트 발생
///
/// Step 4. 주춧돌 자동 배치
///   - 기단 Bounds 기반 14개 위치 계산
///   - 따라락 애니메이션 → Phase 5(기둥) 전환
///
/// Inspector 연결:
///   floorAnchor  = 기단_Anchor Transform
///   floorCollider = 기단 메쉬의 Collider
///   chusokList   = 초석 0~13 (14개)
///   warningObject = 빨간 테두리 오브젝트
/// </summary>
public class FloorController : MonoBehaviour
{
    // ─────────────────────────────────────────────────
    // Enums
    // ─────────────────────────────────────────────────

    public enum Step { Sizing, ReadyToFix, Placing, Done }

    private enum XZGestureType { None, Fist, Open }
    private enum YGestureType  { None, Down, Up }

    // ─────────────────────────────────────────────────
    // Inspector
    // ─────────────────────────────────────────────────

    [Header("Leap")]
    [SerializeField] private LeapProvider leapProvider;

    [Header("기단")]
    [Tooltip("기단_Anchor Transform — XZ중앙/Y하단 피벗")]
    public Transform floorAnchor;
    [Tooltip("Pinch 판정용 Collider")]
    public Collider floorCollider;

    [Header("주춧돌")]
    [Tooltip("초석 0~13 순서대로 (14개)")]
    public Transform[] chusokList;
    [Tooltip("4칸×2칸 그리드 (col=5, row=3)")]
    public int gridCol = 5;
    public int gridRow = 3;
    [Tooltip("주춧돌 배치 간격 (초)")]
    public float chusokDelay = 0.07f;

    [Header("스케일 제한")]
    public Vector3 minScale = new Vector3(0.5f, 0.5f, 0.5f);
    public Vector3 maxScale = new Vector3(3f,   2f,   3f);
    [Tooltip("maxScale 대비 이 비율 이상이면 경고")]
    [Range(0.7f, 1f)] public float warningRatio = 0.85f;

    [Header("스케일 속도")]
    public float scaleXZSpeed    = 1.2f;
    public float scaleYSpeed     = 1.5f;
    public float scaleLerpSpeed  = 10f;

    [Header("디버그")]
    [Tooltip("true면 XZ/Y 시도 조건 무시하고 바로 망치 단계로 (UI 없을 때 테스트용)")]
    public bool skipTrialCheck = false;

    [Header("제스처 임계값")]
    [Range(0f, 1f)] public float fistThreshold  = 0.65f;
    [Range(0f, 1f)] public float openThreshold  = 0.25f;
    [Tooltip("손바닥/손등 방향 판정: PalmNormal.y 절댓값이 이 이상이면 Up/Down으로 인식")]
    [Range(0f, 1f)] public float palmOrientThreshold = 0.5f;
    [Tooltip("제스처를 '시도했다'고 인정하는 최소 손 이동량(m)")]
    public float minTrialDelta = 0.005f;

    [Header("위치 이동")]
    public float snapGrid       = 0.3f;
    [Range(0f, 1f)] public float pinchThreshold = 0.85f;
    public float pinchRadius    = 0.2f;

    [Header("망치질 (한 손 주먹 3타)")]
    [Tooltip("휘두르기로 인정하는 최소 하향 속도 (m/s)")]
    public float hammerVelocity   = 1.5f;
    [Tooltip("타격 횟수가 이 값 이상이면 Fix 인식")]
    public int   hammerHitCount   = 3;
    [Tooltip("hammerHitCount 타를 이 시간(초) 안에 해야 인식")]
    public float hammerTimeWindow = 2.0f;
    public float hammerCooldown   = 1.0f;

    [Header("경고 비주얼")]
    [Tooltip("스케일 경고 시 켜질 오브젝트 (빨간 테두리 등)")]
    public GameObject warningObject;
    [Tooltip("minScale 대비 이 비율만큼 초과하면 '너무 작음' 경고 (예: 0.2 → min*1.2 이하면 경고)")]
    [Range(0f, 0.5f)] public float warningBuffer = 0.2f;

    [Header("가이드 UI")]
    [Tooltip("XZ 스케일 안내 (미시도 시 표시)")]
    public GameObject guideScaleXZ;
    [Tooltip("Y 스케일 안내 (미시도 시 표시)")]
    public GameObject guideScaleY;
    [Tooltip("망치 모션 안내")]
    public GameObject guideHammer;
    [Tooltip("위치 이동 안내 (파란 가이드라인 포함)")]
    public GameObject guidePlacing;
    [Tooltip("완료 표시")]
    public GameObject guideDone;
    [Tooltip("가이드 UI 표시 시간 (초)")]
    public float guideDisplayTime = 3f;

    [Header("이펙트")]
    [Tooltip("배치 확정 시 재생할 파티클/이펙트 프리팹")]
    public GameObject placeFX;

    [Header("이벤트")]
    public UnityEvent onSizingDone;   // XZ+Y 둘 다 시도 완료
    public UnityEvent onFixed;        // 망치 Fix
    public UnityEvent onPlaced;       // 위치 확정

    // ─────────────────────────────────────────────────
    // Runtime
    // ─────────────────────────────────────────────────

    public Step CurrentStep { get; private set; } = Step.Sizing;

    private bool _triedXZ;
    private bool _triedY;

    // XZ 스케일
    private bool         _inXZGesture;
    private XZGestureType _xzGestureType;
    private float        _lastHandDist;
    private float        _xzRatio; // 초기 X:Z 비율

    // Y 스케일
    private bool        _inYGesture;
    private YGestureType _yGestureType;
    private float       _lastAvgY;

    // 이동
    private bool    _dragging;
    private Vector3 _dragOffset;

    // 망치
    private float _nextHammerTime;
    private bool  _wasHammerDown;
    private readonly List<float> _hammerHitTimes = new List<float>();

    // 가이드 UI (한 번 표시된 것 추적)
    private readonly HashSet<GameObject> _shownGuides = new HashSet<GameObject>();

    // ─────────────────────────────────────────────────
    // Unity Lifecycle
    // ─────────────────────────────────────────────────

    private void Awake()
    {
        if (leapProvider == null)
            leapProvider = FindAnyObjectByType<LeapProvider>();
    }

    private void OnEnable()
    {
        CurrentStep    = Step.Sizing;
        _triedXZ       = false;
        _triedY        = false;
        _inXZGesture   = false;
        _xzGestureType = XZGestureType.None;
        _inYGesture    = false;
        _yGestureType  = YGestureType.None;
        _dragging      = false;
        _wasHammerDown = false;
        _hammerHitTimes.Clear();
        _shownGuides.Clear();

        if (floorAnchor != null)
            _xzRatio = floorAnchor.localScale.x
                     / Mathf.Max(floorAnchor.localScale.z, 0.001f);

        RefreshGuides();
    }

    private void Update()
    {
        if (leapProvider == null || floorAnchor == null) return;
        if (CurrentStep == Step.Done) return;

        Frame frame = leapProvider.CurrentFrame;
        Hand left = null, right = null;
        foreach (var h in frame.Hands)
        {
            if (h.IsLeft) left = h;
            else          right = h;
        }

        switch (CurrentStep)
        {
            case Step.Sizing:
                TickSizing(left, right);
                break;
            case Step.ReadyToFix:
                TickSizing(left, right);      // 망치치기 전까지 계속 크기 조절 가능
                TickReadyToFix(left, right);
                break;
            case Step.Placing:
                TickPlacing(left ?? right);
                break;
        }

        UpdateWarning();
    }

    // ─────────────────────────────────────────────────
    // Step 1: 크기/높이 조절
    // ─────────────────────────────────────────────────

    private void TickSizing(Hand left, Hand right)
    {
        if (left == null || right == null)
        {
            _inXZGesture   = false;
            _xzGestureType = XZGestureType.None;
            _inYGesture    = false;
            _yGestureType  = YGestureType.None;
            return;
        }

        bool leftFist  = left.GrabStrength  >= fistThreshold;
        bool rightFist = right.GrabStrength >= fistThreshold;
        bool leftOpen  = left.GrabStrength  <= openThreshold;
        bool rightOpen = right.GrabStrength <= openThreshold;

        Vector3 lp = left.PalmPosition, rp = right.PalmPosition;
        float horizDist = HorizDist(lp, rp);
        float avgY      = (lp.y + rp.y) * 0.5f;

        // 손바닥 방향:  PalmNormal.y < -threshold → 손바닥이 Leap 방향(아래)
        //               PalmNormal.y > +threshold → 손등이  Leap 방향(위)
        bool bothPalmDown = left.PalmNormal.y  < -palmOrientThreshold
                         && right.PalmNormal.y < -palmOrientThreshold;
        bool bothPalmUp   = left.PalmNormal.y  >  palmOrientThreshold
                         && right.PalmNormal.y >  palmOrientThreshold;

        // ─── XZ 스케일 ───────────────────────────────────────
        bool xzFistActive = leftFist && rightFist;
        bool xzOpenActive = leftOpen && rightOpen;

        if (xzFistActive || xzOpenActive)
        {
            XZGestureType newType = xzFistActive ? XZGestureType.Fist : XZGestureType.Open;

            // 제스처 타입이 바뀌었거나 처음 진입하면 기준 거리 초기화
            if (!_inXZGesture || _xzGestureType != newType)
            {
                _inXZGesture   = true;
                _xzGestureType = newType;
                _lastHandDist  = horizDist;
            }

            float delta = horizDist - _lastHandDist;

            if (xzFistActive && delta > 0f)
            {
                // 주먹 + 거리 증가 → XZ 커짐
                ApplyScaleXZ(delta);
                if (!_triedXZ && delta >= minTrialDelta) { _triedXZ = true; RefreshGuides(); }
            }
            else if (xzOpenActive && delta < 0f)
            {
                // 손펴기 + 거리 감소 → XZ 작아짐
                ApplyScaleXZ(delta);
                if (!_triedXZ && -delta >= minTrialDelta) { _triedXZ = true; RefreshGuides(); }
            }

            _lastHandDist = horizDist;
        }
        else
        {
            _inXZGesture   = false;
            _xzGestureType = XZGestureType.None;
        }

        // ─── Y 스케일 ────────────────────────────────────────
        if (bothPalmDown || bothPalmUp)
        {
            YGestureType newYType = bothPalmDown ? YGestureType.Down : YGestureType.Up;

            // 방향이 바뀌었거나 처음 진입하면 기준 Y 초기화
            if (!_inYGesture || _yGestureType != newYType)
            {
                _inYGesture   = true;
                _yGestureType = newYType;
                _lastAvgY     = avgY;
            }

            float yDelta = avgY - _lastAvgY;

            if (bothPalmDown && yDelta < 0f)
            {
                // 손바닥이 아래 + 손 아래로 → Y 줄어듦
                ApplyScaleY(yDelta);
                if (!_triedY && -yDelta >= minTrialDelta) { _triedY = true; RefreshGuides(); }
            }
            else if (bothPalmUp && yDelta > 0f)
            {
                // 손등이 아래 + 손 위로 → Y 늘어남
                ApplyScaleY(yDelta);
                if (!_triedY && yDelta >= minTrialDelta) { _triedY = true; RefreshGuides(); }
            }

            _lastAvgY = avgY;
        }
        else
        {
            _inYGesture   = false;
            _yGestureType = YGestureType.None;
        }

        // ── 둘 다 시도했으면 망치 가이드 표시 (Step 전환은 한 번만) ──
        if ((skipTrialCheck || (_triedXZ && _triedY)) && CurrentStep == Step.Sizing)
        {
            CurrentStep = Step.ReadyToFix;
            onSizingDone?.Invoke();
            RefreshGuides();
            Debug.Log("[FloorController] XZ·Y 조절 완료 → 망치 가이드 표시 (크기 조절은 계속 가능)");
        }
    }

    // ─────────────────────────────────────────────────
    // Step 2: 망치로 Fix
    // ─────────────────────────────────────────────────

    private void TickReadyToFix(Hand left, Hand right)
    {
        // 반드시 한 손만 보여야 인식 (두 손 모두 보이면 카운트 리셋)
        bool leftVis  = left  != null;
        bool rightVis = right != null;

        if (leftVis && rightVis)
        {
            ResetHammerCount();
            return;
        }

        Hand hand = left ?? right;
        if (hand == null) return;

        if (DetectHammer(hand)) DoFix();
    }

    private void ResetHammerCount()
    {
        _hammerHitTimes.Clear();
        _wasHammerDown = false;
    }

    private void DoFix()
    {
        CurrentStep = Step.Placing;
        _nextHammerTime = Time.time + hammerCooldown;
        onFixed?.Invoke();
        RefreshGuides();
        Debug.Log("[FloorController] 기단 크기 Fix → 위치 배치 단계");
    }

    // ─────────────────────────────────────────────────
    // Step 3: 위치 이동 (그리드 스냅)
    // ─────────────────────────────────────────────────

    private void TickPlacing(Hand hand)
    {
        if (hand == null) { _dragging = false; return; }

        Vector3 pinchPos = PinchPos(hand);
        float   pinch    = hand.PinchStrength;

        if (_dragging)
        {
            if (pinch < pinchThreshold * 0.6f)
            {
                _dragging = false;
                OnPlaceConfirmed();
                return;
            }
            // 그리드 스냅 이동
            Vector3 raw = pinchPos + _dragOffset;
            floorAnchor.position = new Vector3(
                Snap(raw.x), floorAnchor.position.y, Snap(raw.z));
        }
        else
        {
            if (pinch >= pinchThreshold && IsPinchOnFloor(pinchPos))
            {
                _dragOffset = floorAnchor.position - pinchPos;
                _dragging   = true;
            }
        }
    }

    private void OnPlaceConfirmed()
    {
        // 이펙트
        if (placeFX != null)
            Instantiate(placeFX, floorAnchor.position, Quaternion.identity);

        CurrentStep = Step.Done;
        onPlaced?.Invoke();
        RefreshGuides();

        // 주춧돌 배치 → 다음 Phase
        StartCoroutine(PlaceChusok());
    }

    // ─────────────────────────────────────────────────
    // Step 4: 주춧돌 자동 배치
    // ─────────────────────────────────────────────────

    private IEnumerator PlaceChusok()
    {
        if (chusokList == null || chusokList.Length == 0)
        {
            AdvancePhase();
            yield break;
        }

        List<Vector3> positions = CalcChusokPositions();

        for (int i = 0; i < chusokList.Length && i < positions.Count; i++)
        {
            if (chusokList[i] == null) continue;
            chusokList[i].gameObject.SetActive(true);
            chusokList[i].position = positions[i];
            yield return new WaitForSeconds(chusokDelay);
        }

        yield return new WaitForSeconds(0.5f);
        AdvancePhase();
    }

    /// <summary>기단 Bounds 기준으로 외곽 gridCol×gridRow 위치 계산 (14개)</summary>
    private List<Vector3> CalcChusokPositions()
    {
        Renderer rend = floorAnchor.GetComponentInChildren<Renderer>();
        Bounds b = rend != null
            ? rend.bounds
            : new Bounds(floorAnchor.position, Vector3.one);

        float y = b.max.y; // 기단 상단면
        var list = new List<Vector3>();

        for (int row = 0; row < gridRow; row++)
        {
            for (int col = 0; col < gridCol; col++)
            {
                // 내부 제외, 외곽만
                if (row > 0 && row < gridRow - 1 &&
                    col > 0 && col < gridCol - 1) continue;

                float tx = col / (float)(gridCol - 1);
                float tz = row / (float)(gridRow - 1);
                list.Add(new Vector3(
                    Mathf.Lerp(b.min.x, b.max.x, tx),
                    y,
                    Mathf.Lerp(b.min.z, b.max.z, tz)
                ));
            }
        }
        return list;
    }

    private void AdvancePhase()
    {
        ScenarioManager.Instance?.AdvancePhase();
        Debug.Log("[FloorController] 기단 완료 → Phase 5 (기둥)");
    }

    // ─────────────────────────────────────────────────
    // 스케일 적용
    // ─────────────────────────────────────────────────

    private void ApplyScaleXZ(float delta)
    {
        Vector3 s   = floorAnchor.localScale;
        float newX  = Mathf.Clamp(s.x + delta * scaleXZSpeed, minScale.x, maxScale.x);
        float newZ  = newX / Mathf.Max(_xzRatio, 0.001f);
        newZ        = Mathf.Clamp(newZ, minScale.z, maxScale.z);
        if (newZ >= maxScale.z) newX = maxScale.z * _xzRatio;

        Vector3 target = new Vector3(newX, s.y, newZ);
        floorAnchor.localScale = Vector3.Lerp(s, target, Time.deltaTime * scaleLerpSpeed);
    }

    private void ApplyScaleY(float yDelta)
    {
        Vector3 s = floorAnchor.localScale;
        s.y = Mathf.Clamp(s.y + yDelta * scaleYSpeed, minScale.y, maxScale.y);
        floorAnchor.localScale = s;
    }

    // ─────────────────────────────────────────────────
    // 경고 비주얼
    // ─────────────────────────────────────────────────

    private void UpdateWarning()
    {
        if (warningObject == null || floorAnchor == null) return;
        if (CurrentStep == Step.Placing || CurrentStep == Step.Done)
        {
            warningObject.SetActive(false);
            return;
        }
        Vector3 s = floorAnchor.localScale;

        // 너무 큰 경우 (maxScale 근접)
        bool warnBig = s.x / maxScale.x >= warningRatio
                    || s.y / maxScale.y >= warningRatio
                    || s.z / maxScale.z >= warningRatio;

        // 너무 작은 경우 (minScale 근접: minScale * (1 + warningBuffer) 이하)
        bool warnSmall = s.x <= minScale.x * (1f + warningBuffer)
                      || s.y <= minScale.y * (1f + warningBuffer)
                      || s.z <= minScale.z * (1f + warningBuffer);

        warningObject.SetActive(warnBig || warnSmall);
    }

    // ─────────────────────────────────────────────────
    // 망치 감지 (주먹 + 3타 연속)
    // ─────────────────────────────────────────────────

    private bool DetectHammer(Hand hand)
    {
        if (hand == null || Time.time < _nextHammerTime) return false;

        // 주먹 상태여야 함
        if (hand.GrabStrength < fistThreshold)
        {
            _wasHammerDown = false;
            return false;
        }

        // 하향 속도 임계값 초과 → 휘두르기 엣지 감지
        bool striking    = hand.PalmVelocity.y < -hammerVelocity;
        bool edgeTrigger = striking && !_wasHammerDown;
        _wasHammerDown   = striking;

        if (edgeTrigger)
        {
            float now = Time.time;
            _hammerHitTimes.Add(now);
            // 시간 창 밖의 오래된 기록 제거
            _hammerHitTimes.RemoveAll(t => now - t > hammerTimeWindow);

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
    // 가이드 UI 갱신 (한 번만 표시 → guideDisplayTime 초 후 자동 숨김)
    // ─────────────────────────────────────────────────

    private void RefreshGuides()
    {
        switch (CurrentStep)
        {
            case Step.Sizing:
                if (!_triedXZ)       ShowGuide(guideScaleXZ);
                else if (!_triedY)   ShowGuide(guideScaleY);
                break;
            case Step.ReadyToFix:
                ShowGuide(guideHammer);
                break;
            case Step.Placing:
                ShowGuide(guidePlacing);
                break;
            case Step.Done:
                ShowGuide(guideDone);
                break;
        }
    }

    /// <summary>
    /// 가이드 오브젝트를 한 번만 표시하고 guideDisplayTime 초 뒤에 자동으로 끈다.
    /// null이거나 이미 표시한 적 있으면 무시.
    /// </summary>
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
    // 유틸
    // ─────────────────────────────────────────────────

    private float Snap(float v) => Mathf.Round(v / snapGrid) * snapGrid;

    private static float HorizDist(Vector3 a, Vector3 b) =>
        Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

    private static Vector3 PinchPos(Hand h) =>
        (h.Thumb.TipPosition + h.Index.TipPosition) * 0.5f;

    private bool IsPinchOnFloor(Vector3 pos)
    {
        if (floorCollider == null) return true;
        // 기단이 너무 커서 손이 콜라이더에 직접 닿기 어려움
        // → XZ 범위 안에서 Pinch하면 잡히도록 높이(Y) 제한 없이 판정
        Bounds b = floorCollider.bounds;
        const float margin = 0.15f;
        return pos.x >= b.min.x - margin && pos.x <= b.max.x + margin
            && pos.z >= b.min.z - margin && pos.z <= b.max.z + margin;
    }
}
