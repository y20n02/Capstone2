using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using Leap;

// 하위 호환 — HandInteractionManager / HanokBuildManager 가 전역 타입으로 참조
public enum PillarBuildState { Idle, Scaling, Placing, Done }

/// <summary>
/// Phase 5: 기둥 크기 조절 → 고정 → 주춧돌 배치
///
/// ScalePhase  : 양손 주먹으로 Y 스케일 조절 (위치 잠금, 그랩 불가)
///               → 한 손 망치 3타 → 스케일 고정 → PlacePhase
///
/// PlacePhase  : 핀치(엄지+검지)로 기둥 잡기 → 드래그
///               → 주춧돌 슬롯 근처에서 놓으면 스냅 배치
///               → 모든 기둥 배치 완료 → ScenarioManager.AdvancePhase()
/// </summary>
public class PillarController : MonoBehaviour
{
    public enum Mode { Idle, ScalePhase, Dragging, PlacePhase, Done }

    // ─────────────────────────────────────────────────
    // Inspector
    // ─────────────────────────────────────────────────

    [Header("Leap")]
    [SerializeField] private LeapProvider leapProvider;

    [Header("기둥 오브젝트")]
    [Tooltip("스케일 조절 기준 기둥 1개 (이 스케일이 모든 기둥에 복사됨)")]
    public Transform scalePillar;
    [Tooltip("씬에 배치할 기둥 목록 (scalePillar 포함 가능)")]
    public Transform[] pillars;
    [Tooltip("각 기둥이 스냅될 주춧돌 Transform (pillars 순서와 동일)")]
    public Transform[] chusokSlots;

    [Header("소환 앵커")]
    [Tooltip("ScalePhase 시작 시 scalePillar 고정 위치")]
    public Transform spawnAnchor;
    [Tooltip("PlacePhase 시 기둥별 시작 위치 (비우면 spawnAnchor 기준 오프셋)")]
    public Transform[] pillarSpawnPoints;

    [Header("Y 스케일 조절")]
    [Tooltip("목표 스케일 (근접 시 하이라이트)")]
    public float targetScaleY = 1f;
    public float targetScaleTolerance = 0.15f;
    public float minScaleY = 0.3f;
    public float maxScaleY = 4f;
    [Tooltip("양손 수직 거리 변화 → 스케일 배율")]
    public float scaleSpeed = 1.4f;
    [Range(0f, 1f)] public float fistThreshold = 0.70f;

    [Header("망치 (ScalePhase 확정)")]
    public float hammerVelocity = 1.5f;
    [Range(-1f, 0f)] public float hammerPalmDownThreshold = -0.4f;
    public int hammerHitCount = 3;
    public float hammerTimeWindow = 2f;
    public float hammerCooldown = 1f;

    [Header("핀치 그랩 (PlacePhase)")]
    [Range(0f, 1f)] public float pinchThreshold = 0.85f;
    [Tooltip("핀치 위치에서 Collider 까지 허용 거리 (m)")]
    public float pinchRadius = 0.25f;
    [Tooltip("이 거리 이내에서 놓으면 슬롯에 스냅 (m)")]
    public float snapDistance = 0.30f;

    [Header("목표 근접 하이라이트 (선택)")]
    public Renderer scaleHighlightRenderer;
    public Color nearTargetColor = new Color(1f, 0.9f, 0.3f, 1f);
    public GhostRenderer[] slotGhosts;

    [Header("가이드 UI (선택)")]
    public GameObject guideScale;
    public GameObject guideHammer;
    public GameObject guidePlace;
    public GameObject guideDone;

    [Header("이벤트")]
    public UnityEvent onScaleLocked;
    public UnityEvent onPillarPlaced;
    public UnityEvent onAllPlaced;

    [Header("디버그")]
    public bool logTransitions = true;

    // ─────────────────────────────────────────────────
    // Runtime
    // ─────────────────────────────────────────────────

    public Mode CurrentMode { get; private set; } = Mode.Idle;

    private float _lastHandVertDist;
    private bool _inScaleGesture;

    private bool _wasHammerDown;
    private float _nextHammerTime;
    private readonly List<float> _hammerHits = new List<float>();

    private int _draggingIndex = -1;
    private Vector3 _dragOffset;
    private bool[] _placedState;
    private int _placedCount;

    private Color _origHighlightColor;
    private bool _highlightColorCached;

    // ─────────────────────────────────────────────────
    // Unity Lifecycle
    // ─────────────────────────────────────────────────

    private void Awake()
    {
        if (leapProvider == null) leapProvider = FindAnyObjectByType<LeapProvider>();
        if (leapProvider == null) Debug.LogError("[PillarController] LeapProvider 없음");

        int count = pillars != null ? pillars.Length : 0;
        _placedState = new bool[count];
    }

    private void OnEnable()
    {
        ResetState();
        EnterScalePhase();
    }

    private void OnDisable()
    {
        SetHighlight(false);
        SetAllGhosts(false);
    }

    private void Update()
    {
        if (leapProvider == null || CurrentMode == Mode.Done) return;

        Frame frame = leapProvider.CurrentFrame;
        Hand left = null, right = null;
        foreach (var h in frame.Hands)
        {
            if (h.IsLeft) left = h;
            else right = h;
        }

        switch (CurrentMode)
        {
            case Mode.ScalePhase:
                TickScale(left, right);
                TickHammer(left, right);
                UpdateScaleHighlight();
                break;
            case Mode.PlacePhase:
            case Mode.Dragging:
                TickPlace(left, right);
                break;
        }
    }

    // ─────────────────────────────────────────────────
    // Phase Transitions
    // ─────────────────────────────────────────────────

    private void ResetState()
    {
        _wasHammerDown = false;
        _nextHammerTime = 0f;
        _hammerHits.Clear();
        _inScaleGesture = false;
        _draggingIndex = -1;
        _placedCount = 0;
        int count = pillars != null ? pillars.Length : 0;
        if (_placedState == null || _placedState.Length != count)
            _placedState = new bool[count];
        else
            System.Array.Clear(_placedState, 0, count);
    }

    private void EnterScalePhase()
    {
        if (scalePillar != null && spawnAnchor != null)
        {
            scalePillar.position = spawnAnchor.position;
            scalePillar.rotation = spawnAnchor.rotation;
        }

        for (int i = 0; pillars != null && i < pillars.Length; i++)
        {
            if (pillars[i] == null || pillars[i] == scalePillar) continue;
            Transform sp = (pillarSpawnPoints != null && i < pillarSpawnPoints.Length && pillarSpawnPoints[i] != null)
                ? pillarSpawnPoints[i] : spawnAnchor;
            if (sp != null)
            {
                pillars[i].position = sp.position + Vector3.right * (i * 0.05f);
                pillars[i].rotation = sp.rotation;
            }
        }

        SetMode(Mode.ScalePhase);
        if (logTransitions) Debug.Log("[PillarController] ScalePhase 진입");
    }

    private void LockScale()
    {
        if (scalePillar == null) return;

        Vector3 lockedScale = scalePillar.localScale;
        if (pillars != null)
            foreach (var p in pillars)
                if (p != null) p.localScale = lockedScale;

        SetHighlight(false);
        _wasHammerDown = false;
        _hammerHits.Clear();
        _nextHammerTime = Time.time + hammerCooldown;

        onScaleLocked?.Invoke();
        if (logTransitions) Debug.Log($"[PillarController] 스케일 고정: Y={lockedScale.y:F2} → PlacePhase");

        SetMode(Mode.PlacePhase);
    }

    private void FinishAllPlaced()
    {
        SetAllGhosts(false);
        SetMode(Mode.Done);
        onAllPlaced?.Invoke();
        if (ScenarioManager.Instance != null) ScenarioManager.Instance.AdvancePhase();
        if (logTransitions) Debug.Log("[PillarController] 모든 기둥 배치 완료 → 다음 Phase");
    }

    // ─────────────────────────────────────────────────
    // ScalePhase: 양손 주먹 Y 스케일
    // ─────────────────────────────────────────────────

    private void TickScale(Hand left, Hand right)
    {
        if (scalePillar == null) return;

        bool leftFist  = left  != null && left.GrabStrength  >= fistThreshold;
        bool rightFist = right != null && right.GrabStrength >= fistThreshold;

        if (!leftFist || !rightFist) { _inScaleGesture = false; return; }

        // 수직(Y) 거리 변화로 높이 스케일
        float vertDist = Mathf.Abs(left.PalmPosition.y - right.PalmPosition.y);

        if (!_inScaleGesture) { _lastHandVertDist = vertDist; _inScaleGesture = true; return; }

        float delta = vertDist - _lastHandVertDist;
        Vector3 s = scalePillar.localScale;
        float nextY = Mathf.Clamp(s.y + delta * scaleSpeed, minScaleY, maxScaleY);
        scalePillar.localScale = new Vector3(s.x, nextY, s.z);
        _lastHandVertDist = vertDist;
    }

    // ─────────────────────────────────────────────────
    // ScalePhase: 망치 3타 감지
    // ─────────────────────────────────────────────────

    private void TickHammer(Hand left, Hand right)
    {
        if (left != null && right != null) { _hammerHits.Clear(); _wasHammerDown = false; return; }

        Hand hand = left ?? right;
        if (hand == null) return;
        if (DetectHammer(hand)) LockScale();
    }

    private bool DetectHammer(Hand hand)
    {
        if (Time.time < _nextHammerTime) return false;

        bool palmDown    = hand.PalmNormal.y < hammerPalmDownThreshold;
        bool striking    = hand.PalmVelocity.y < -hammerVelocity;
        bool edgeTrigger = palmDown && striking && !_wasHammerDown;
        _wasHammerDown   = palmDown && striking;

        if (edgeTrigger)
        {
            float now = Time.time;
            _hammerHits.Add(now);
            _hammerHits.RemoveAll(t => now - t > hammerTimeWindow);
            if (logTransitions) Debug.Log($"[PillarController] 망치 {_hammerHits.Count}/{hammerHitCount}");
            if (_hammerHits.Count >= hammerHitCount)
            {
                _hammerHits.Clear();
                _nextHammerTime = Time.time + hammerCooldown;
                return true;
            }
        }
        return false;
    }

    // ─────────────────────────────────────────────────
    // PlacePhase: 핀치 그랩 → 드래그 → 스냅
    // ─────────────────────────────────────────────────

    private void TickPlace(Hand left, Hand right)
    {
        Hand activeHand = ChooseHand(left, right);

        if (CurrentMode == Mode.Dragging)
        {
            if (activeHand == null || activeHand.PinchStrength < pinchThreshold * 0.6f)
            {
                TrySnap(_draggingIndex);
                _draggingIndex = -1;
                SetMode(Mode.PlacePhase);
                return;
            }
            Vector3 pinchPos = PinchPos(activeHand);
            if (_draggingIndex >= 0 && pillars[_draggingIndex] != null)
            {
                pillars[_draggingIndex].position = pinchPos + _dragOffset;
                UpdateSlotHighlight(_draggingIndex);
            }
        }
        else
        {
            if (activeHand == null || activeHand.PinchStrength < pinchThreshold) return;
            Vector3 pinchPos = PinchPos(activeHand);
            int idx = FindNearestUnplaced(pinchPos);
            if (idx >= 0)
            {
                _draggingIndex = idx;
                _dragOffset = pillars[idx].position - pinchPos;
                SetMode(Mode.Dragging);
            }
        }
    }

    private Hand ChooseHand(Hand left, Hand right)
    {
        if (left == null) return right;
        if (right == null) return left;
        return left.PinchStrength >= right.PinchStrength ? left : right;
    }

    private int FindNearestUnplaced(Vector3 pinchPos)
    {
        int best = -1; float bestDist = pinchRadius;
        for (int i = 0; pillars != null && i < pillars.Length; i++)
        {
            if (_placedState[i] || pillars[i] == null) continue;
            Collider col = pillars[i].GetComponentInChildren<Collider>();
            float dist = col != null
                ? Vector3.Distance(col.ClosestPoint(pinchPos), pinchPos)
                : Vector3.Distance(pillars[i].position, pinchPos);
            if (dist < bestDist) { bestDist = dist; best = i; }
        }
        return best;
    }

    private void UpdateSlotHighlight(int idx)
    {
        SetAllGhosts(false);
        if (chusokSlots == null) return;
        int slot = FindNearestFreeSlot(pillars[idx].position, idx);
        if (slot >= 0 && slotGhosts != null && slot < slotGhosts.Length && slotGhosts[slot] != null)
        {
            bool snap = Vector3.Distance(pillars[idx].position, chusokSlots[slot].position) <= snapDistance;
            slotGhosts[slot].SetSnapping(snap);
        }
    }

    private void TrySnap(int idx)
    {
        if (idx < 0 || pillars == null || idx >= pillars.Length || pillars[idx] == null) return;
        if (chusokSlots == null || chusokSlots.Length == 0) return;

        int slot = FindNearestFreeSlot(pillars[idx].position, idx);
        if (slot < 0) return;

        if (Vector3.Distance(pillars[idx].position, chusokSlots[slot].position) <= snapDistance)
        {
            pillars[idx].position = chusokSlots[slot].position;
            pillars[idx].rotation = chusokSlots[slot].rotation;
            _placedState[idx] = true;
            _placedCount++;
            SetAllGhosts(false);
            if (logTransitions) Debug.Log($"[PillarController] 기둥[{idx}] 슬롯[{slot}] 스냅 ({_placedCount}/{pillars.Length})");
            onPillarPlaced?.Invoke();
            if (_placedCount >= pillars.Length) FinishAllPlaced();
        }
        else SetAllGhosts(false);
    }

    private int FindNearestFreeSlot(Vector3 pos, int pillarIdx)
    {
        if (chusokSlots == null) return -1;
        if (pillarIdx < chusokSlots.Length && chusokSlots[pillarIdx] != null && !IsSlotTaken(pillarIdx))
            return pillarIdx;
        int best = -1; float bestDist = float.MaxValue;
        for (int i = 0; i < chusokSlots.Length; i++)
        {
            if (chusokSlots[i] == null || IsSlotTaken(i)) continue;
            float d = Vector3.Distance(pos, chusokSlots[i].position);
            if (d < bestDist) { bestDist = d; best = i; }
        }
        return best;
    }

    private bool IsSlotTaken(int slotIdx)
    {
        for (int i = 0; _placedState != null && i < _placedState.Length; i++)
            if (_placedState[i] && i == slotIdx) return true;
        return false;
    }

    // ─────────────────────────────────────────────────
    // 하이라이트 / 고스트
    // ─────────────────────────────────────────────────

    private void UpdateScaleHighlight()
    {
        if (scalePillar == null || scaleHighlightRenderer == null) return;
        SetHighlight(Mathf.Abs(scalePillar.localScale.y - targetScaleY) <= targetScaleTolerance);
    }

    private void SetHighlight(bool on)
    {
        if (scaleHighlightRenderer == null) return;
        if (on)
        {
            if (!_highlightColorCached) { _origHighlightColor = scaleHighlightRenderer.material.color; _highlightColorCached = true; }
            scaleHighlightRenderer.material.color = nearTargetColor;
        }
        else if (_highlightColorCached)
            scaleHighlightRenderer.material.color = _origHighlightColor;
    }

    private void SetAllGhosts(bool on)
    {
        if (slotGhosts == null) return;
        foreach (var g in slotGhosts) if (g != null) g.SetSnapping(on);
    }

    private static Vector3 PinchPos(Hand hand) =>
        (hand.Thumb.TipPosition + hand.Index.TipPosition) * 0.5f;

    private void SetMode(Mode m)
    {
        CurrentMode = m;
        if (guideScale)  guideScale.SetActive(m == Mode.ScalePhase);
        if (guideHammer) guideHammer.SetActive(m == Mode.ScalePhase);
        if (guidePlace)  guidePlace.SetActive(m == Mode.PlacePhase || m == Mode.Dragging);
        if (guideDone)   guideDone.SetActive(m == Mode.Done);
    }

    // ─────────────────────────────────────────────────
    // 하위 호환 스텁 (HandInteractionManager / PillarCapPlacer / PillarScaleKeyboardTester)
    // ─────────────────────────────────────────────────

    public PillarBuildState State { get; private set; } = PillarBuildState.Idle;
    public int GridSlotIndex { get; set; } = -1;

    public void SetState(PillarBuildState state) { State = state; }

    public void AdjustScaleY(float delta)
    {
        if (scalePillar == null) return;
        Vector3 s = scalePillar.localScale;
        float next = Mathf.Clamp(s.y + delta, minScaleY, maxScaleY);
        scalePillar.localScale = new Vector3(s.x, next, s.z);
    }

    public void OnCapFixed() { LockScale(); }
    public void OnHandEnterRange() { }
    public void OnHandExitRange()  { }
}
