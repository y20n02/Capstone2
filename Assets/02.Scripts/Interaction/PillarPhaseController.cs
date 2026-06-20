using UnityEngine;
using UnityEngine.Events;
using Leap;
using System.Collections;
using System.Collections.Generic;
using Hanok.Managers;
using Hanok.Interaction;

/// <summary>
/// Phase 5 (기둥 배치) 통합 컨트롤러.
/// Com_pro의 HanokPillarManager + PillarHeightController를 Capstone2에 맞게 통합.
///
/// [흐��]
///  ① 카메라 자동 이동 (CameraManager가 처리)
///  ② 첫 기둥(___1)이 주초 위에서 둥둥 떠 있음
///  ③ 오른손 Pinch로 잡고 양손 Y이동으로 길이 조절
///     - 적정 범위 밖 → 빨간 피드백
///     - 적정 범위 안 → 원래 색 복귀
///  ④ 주초 근처에서 Pinch 해제 → 기둥 꽂힘 확정
///  ⑤ 나머지 기둥들이 같은 길이로 착착착착 떨어져 꽂힘
///  ⑥ 완료 → ScenarioManager.AdvancePhase()
///
/// [주의]
///  hanok_final 모델은 메시 버텍스에 위치가 내장되어 있음.
///  Renderer.bounds.center를 "원래 위치"로 사용한다.
/// </summary>
public class PillarPhaseController : MonoBehaviour
{
    // ── 오브젝트 참조 ─────────────────────────────────────────────
    [Header("── 오브젝트 참조 ──")]
    [Tooltip("기둥들의 부모 (hanok_final/기둥)")]
    public Transform pillarGroup;

    [Tooltip("주초들의 부모 (hanok_final/주초)")]
    public Transform stoneGroup;

    [Tooltip("사용자가 직접 배치할 첫 기둥 (비워두면 첫 자식)")]
    public Transform firstPillar;

    [Tooltip("첫 기둥이 꽂힐 목표 주초 (비워두면 첫 자식)")]
    public Transform targetStone;

    // ── 부유 설정 ─────────────────────────────────────────────────
    [Header("── 부유 설정 ──")]
    [Tooltip("주초 위로 띄울 높이 (m)")]
    public float floatHeightOffset = 2.0f;

    [Tooltip("둥둥 흔들림 크기 (m)")]
    public float bobAmount = 0.03f;

    [Tooltip("둥둥 흔들림 속도")]
    public float bobSpeed = 1.8f;

    // ── Pinch 설정 ────────────────────────────────────────────────
    [Header("── Pinch 설정 ──")]
    public float pinchThreshold = 0.85f;
    [Tooltip("Placement only accepts a pinch, not a fist/grab. Hands with GrabStrength above this are ignored.")]
    [Range(0f, 1f)] public float placementMaxGrabStrength = 0.55f;
    [Tooltip("손 이동 → 기둥 이동 민감도 배수 (큰 모델일 때 키움)")]
    public float positionMultiplier = 5f;

    // ── 길이 조절 ─────────────────────────────────────────────────
    [Header("── 길이 조절 (양손 핀치 + 거리) ──")]
    [Tooltip("손 거리 변화 → 길이 변화 매핑 지수 (1=선형, <1=둔감, >1=민감)")]
    public float scaleSensitivity = 0.7f;
    [Tooltip("양손 최소 거리 (m, Leap 로컬). 너무 가까울 때 무시")]
    public float minHandDist = 0.05f;

    [Tooltip("최소 Y 스케일 (짧게)")]
    public float minScaleY = 0.7f;

    [Tooltip("최대 Y 스케일 (길게)")]
    public float maxScaleY = 1.3f;

    [Tooltip("적정 범위 최소 (이보다 짧으면 빨강)")]
    public float validMinScaleY = 0.85f;

    [Tooltip("적정 범위 최대 (이보다 길면 빨강)")]
    public float validMaxScaleY = 1.15f;

    [Tooltip("길이 조절 후, 고정 가능한 범위(흰색)에 이 시간(초)만큼 머물면 망치 가이드가 뜬다. " +
             "조절 횟수가 아니라 '흰색 유지 시간'으로 망치 단계를 트리거. (기둥 전용)")]
    public float holdToTriggerHammer = 1.5f;

    // ── 스냅 설정 ─────────────────────────────────────────────────
    [Header("── 스냅 설정 ──")]
    public float snapRadius  = 5.0f;
    public float snapYRadius = 3.0f;

    // ── 낙하 애니메이션 ───────────────────────────────────────────
    [Header("── 낙하 (착착착착) ──")]
    public float dropStartHeight = 5.0f;
    public float dropDuration    = 0.35f;
    public float dropInterval    = 0.1f;
    public float landBounce      = 0.08f;

    [Header("── 완료 후 ──")]
    public bool autoAdvanceOnComplete = true;
    public float advanceDelay = 1.5f;

    // ── Leap ──────────────────────────────────────────────────────
    [Header("── Leap Motion ──")]
    public LeapServiceProvider leapProvider;
    [SerializeField] private HandSmoother handSmoother;

    // ── 망치 설정 ─────────────────────────────────────────────────
    [Header("── 망치 확정 ──")]
    [Tooltip("바닥 페이즈와 동일하게 0.3 권장. 값이 클수록 더 강한 휘두름 필요.")]
    public float hammerVelocity   = 0.3f;
    [Tooltip("손바닥이 얼마나 아래를 향해야 하는지. -0.35는 35° 기울임 필요. 0에 가까울수록 관대.")]
    [Range(-1f, 0f)] public float hammerPalmDownThreshold = -0.1f;
    public int   hammerHitCount   = 3;
    public float hammerTimeWindow = 2f;
    public float hammerCooldown   = 0.4f;
    [Tooltip("Delay after hammer lock before placement input is accepted.")]
    public float placeInputDelayAfterHammer = 0.8f;

    [Tooltip("3타 확정 후 스케일 잠금/전환이 일어나기 전 대기 시간. 3번째 망치 효과음/이펙트가 끝까지 들리도록.")]
    public float thirdHitHoldDelay = 0.45f;

    [Header("── 망치 토글 가드 ──")]
    [Tooltip("연결되면 매 프레임 IsHeightValid 값을 hammerModeController.canToggle에 set. 와이어 빨간색이면 토글 거부.")]
    public HammerModeController hammerModeController;

    [Header("── 인트로 게이트 ──")]
    [Tooltip("ON이면 페이즈 인트로 타이틀이 끝날 때까지(OnIntroFinished) 양손 조절·망치 입력을 차단한다. IsIntroActive는 카메라 전환 구간을 안 덮어서 보강 (보아지와 동일 방식).")]
    public bool waitForIntro = true;
    [Tooltip("안전장치: 인트로 완료 신호를 이 시간(초) 안에 못 받으면 자동으로 입력을 연다(영구 잠김 방지).")]
    public float introMaxWait = 12f;

    [Header("── 이벤트 ──")]
    [Tooltip("3타 확정 → 스케일 잠금 직후 발화. 망치 버튼 토글 OFF 등에 사용.")]
    public UnityEvent onScaleLocked;
    [Tooltip("기둥이 주초에 꽂힌(스냅 완료) 직후 발화.")]
    public UnityEvent onPillarPlaced;

    [System.Serializable] public class ScaleAdjustEvent : UnityEngine.Events.UnityEvent<int> { }
    [Tooltip("양손 길이 조절을 새로 잡을 때마다 발화(인자=누적 조절 횟수). 망치 가이드 UI 단계 전환용.")]
    public ScaleAdjustEvent onScaleAdjusted;

    [Header("── 길이 복원 (망치 확정 후) ──")]
    [Tooltip("ON: 양손으로 조절한 기둥 길이를 망치 3타 확정 후 원래(씬에 세팅된) 길이로 은근슬쩍 되돌림. " +
             "보아지 결합이 원래 길이 기준이라 사용. 복원된 길이가 모든 기둥에 적용됨.")]
    public bool revertToOriginalLengthOnLock = true;
    [Tooltip("원래 길이로 되돌아가는 시간(초). 짧을수록 빠르게(덜 은근), 길수록 부드럽게. " +
             "placeInputDelayAfterHammer 보다 작게 두면 잡기 전에 복원 완료.")]
    public float revertDuration = 0.5f;

    [Header("── 자동 배치 (PlacePhase 생략) ──")]
    [Tooltip("ON: 망치 3타 확정 후 핀치로 직접 잡아 배치하는 단계(PlacePhase)를 건너뛰고, 첫 기둥을 자동으로 주초에 스냅 + 나머지 기둥 캐스케이드.")]
    public bool autoPlaceOnLock = true;
    [Tooltip("autoPlaceOnLock=ON일 때, 길이 복원(revertDuration) 완료 후 자동 스냅까지 추가 대기 (초).")]
    public float autoPlaceExtraDelay = 0.2f;

    // ── 내부 상태 ─────────────────────────────────────────────────
    private enum Phase { Init, ScalePhase, PlacePhase, Dragging, Placed, Cascading, Done }
    private Phase _phase = Phase.Init;

    private List<Transform> _pillars       = new List<Transform>();
    private Vector3         _firstOriginalLocalPos;
    private Vector3         _firstBoundsCenter;
    private Vector3         _stoneBoundsCenter;

    private bool    _wasPinching;
    private bool    _introGate;        // 페이즈 진입~인트로 끝까지 입력 차단
    private float   _introGateUntil;   // 안전장치: 이 시각 지나면 신호 없이도 자동 해제
    private Vector3 _grabPalmStart;
    private Vector3 _grabPillarStart;
    private bool    _heldByLeft;
    private float   _placeInputBlockedUntil;
    private bool    _waitingForPlaceRelease;

    // 첫 기둥 아웃라인 피드백
    private Renderer _pillarRenderer;
    private Material _pillarMat;
    private string   _pillarColorProp;
    private Color    _pillarOriginalColor;
    private bool     _pillarColorCached;
    private PillarScaleOutline _pillarScaleOutline;

    // 양손 핀치 + 거리 → Y 스케일
    private bool  _twoHandTracking;
    private float _twoHandStartDist;
    private float _twoHandStartScaleY;
    private int   _adjustCount;   // 양손 조절을 새로 잡은 횟수 (최소 1회 조절 후에만 망치 hold 트리거 허용)
    private float _validHoldTimer;     // 흰색(고정가능) 범위 연속 유지 시간
    private bool  _hammerCueTriggered; // 망치 가이드 1회만 트리거되도록

    // 원래(씬 세팅) 첫 기둥 길이 — 망치 확정 후 복원용 (최초 진입 시 1회 캡처).
    private float _originalFirstScaleY = 1f;
    private bool  _originalScaleCaptured;

    // 망치 감지
    private bool  _wasHammerDownL;
    private bool  _wasHammerDownR;
    private float _nextHammerTime;
    private readonly List<float> _hammerHits = new List<float>();

    // 손 재인식 시 가짜 타격 방지 (FloorScaleController와 동일 패턴).
    private float _lastSeenTimeL;
    private float _lastSeenTimeR;
    private const float handLostThreshold = 0.15f;
    private const float handReacquireGrace = 0.25f;

    // 초석 글로우
    private Coroutine       _glowRoutine;
    private Renderer[]      _stoneRenderers;
    private MaterialPropertyBlock _mpb;

    // ──────────────────────────────────────────────────────────────

    void Awake()
    {
        _mpb = new MaterialPropertyBlock();

        if (leapProvider == null)
            leapProvider = FindObjectOfType<LeapServiceProvider>();
        if (handSmoother == null)
            handSmoother = HandSmoother.GetOrCreate();
    }

    void OnEnable()
    {
        _phase           = Phase.Init;
        _wasPinching     = true;
        _twoHandTracking = false;
        _wasHammerDownL  = false;
        _wasHammerDownR  = false;
        _nextHammerTime  = 0f;
        _placeInputBlockedUntil = 0f;
        _waitingForPlaceRelease = false;
        _hammerHits.Clear();
        _adjustCount = 0;
        _validHoldTimer = 0f;
        _hammerCueTriggered = false;
        InitPillarPhase();

        if (waitForIntro)
        {
            Hanok.UI.PhaseIntroController.OnIntroFinished += OnPillarIntroFinished;
            _introGate = true;
            _introGateUntil = Time.time + Mathf.Max(0f, introMaxWait);
        }
    }

    void OnDisable()
    {
        Hanok.UI.PhaseIntroController.OnIntroFinished -= OnPillarIntroFinished;
        _introGate = false;
        StopAllCoroutines();
        StopGlow();
        RestorePillarColor();
    }

    // 인트로 타이틀이 끝나는 순간 PhaseIntroController가 호출 — 입력 차단 해제.
    private void OnPillarIntroFinished(ScenarioManager.ScenarioPhase phase)
    {
        _introGate = false;
    }

    /// <summary>동기식 초기화. OnEnable에서 즉시 실행.</summary>
    void InitPillarPhase()
    {
        if (pillarGroup == null || stoneGroup == null)
        {
            Debug.LogError("[PillarPhase] pillarGroup 또는 stoneGroup 미할당!");
            return;
        }

        // 기둥 수집
        _pillars.Clear();
        foreach (Transform child in pillarGroup)
            _pillars.Add(child);

        if (_pillars.Count == 0)
        {
            Debug.LogError("[PillarPhase] 기둥 자식 없음!");
            return;
        }

        // 첫 기둥 설정
        if (firstPillar == null) firstPillar = _pillars[0];
        if (targetStone == null && stoneGroup.childCount > 0) targetStone = stoneGroup.GetChild(0);

        // 원래(씬 세팅) 기둥 길이 1회 캡처 — 사용자가 조절하기 전 값. (이후엔 덮어쓰지 않음)
        if (!_originalScaleCaptured && firstPillar != null)
        {
            _originalFirstScaleY = firstPillar.localScale.y;
            _originalScaleCaptured = true;
        }

        // 주초 렌더러 수집
        if (targetStone != null)
        {
            _stoneRenderers = targetStone.GetComponentsInChildren<Renderer>();
            _stoneBoundsCenter = GetBoundsCenter(targetStone);
        }

        // 원래 위치 저장
        _firstOriginalLocalPos = firstPillar.localPosition;
        _firstBoundsCenter     = GetBoundsCenter(firstPillar);

        // 모든 기둥 숨기기
        foreach (var p in _pillars)
            p.gameObject.SetActive(false);

        // 첫 기둥만 위에 띄우기
        firstPillar.gameObject.SetActive(true);
        firstPillar.localPosition = _firstOriginalLocalPos + Vector3.up * floatHeightOffset;

        _phase = Phase.ScalePhase;
        Debug.Log($"[PillarPhase] ScalePhase 시작! '{firstPillar.name}' 부유 중 — 양손 핀치로 크기 조절 후 망치 3타");
    }

    void Update()
    {
        if (Hanok.UI.PhaseIntroController.IsIntroActive) return; // 인트로 타이틀 동안 입력 차단
        // 페이즈 진입~인트로 끝(OnIntroFinished)까지 차단 — IsIntroActive는 카메라 전환 구간을 안 덮어서 보강.
        if (_introGate)
        {
            if (Time.time >= _introGateUntil) _introGate = false;
            else return;
        }
        if (GuideInputGate.IsLocked)
        {
            _twoHandTracking = false;
            _wasPinching = false;
            return;
        }

        // 와이어 색에 따라 망치 토글 가드 갱신 — 높이 범위 밖이면 toggle 금지.
        if (hammerModeController != null)
            hammerModeController.SetCanToggle(IsHeightValid());

        if (leapProvider == null || _phase == Phase.Done || _phase == Phase.Init || _phase == Phase.Cascading)
            return;

        Frame frame = leapProvider.CurrentFrame;
        if (frame == null) return;

        Hand leftHand  = null;
        Hand rightHand = null;
        foreach (Hand h in frame.Hands)
        {
            if (h.IsLeft) leftHand = h;
            else          rightHand = h;
        }

        switch (_phase)
        {
            case Phase.ScalePhase:
                BobPillar();
                HandleTwoHandScale(leftHand, rightHand);
                TickHammerCueHold();
                TickHammer(leftHand, rightHand);
                UpdateHeightFeedback();
                break;

            case Phase.PlacePhase:
            case Phase.Dragging:
                UpdatePlace(leftHand, rightHand);
                UpdateHeightFeedback();
                break;
        }
    }

    // ── ScalePhase: 기둥 부유 ────────────────────────────────────

    void BobPillar()
    {
        if (firstPillar == null) return;
        float bob = Mathf.Sin(Time.time * bobSpeed) * bobAmount;
        firstPillar.localPosition = _firstOriginalLocalPos + Vector3.up * (floatHeightOffset + bob);
    }

    // ── ScalePhase: 흰색(고정가능) 범위에 일정 시간 머물면 망치 가이드 트리거 ──
    //    조절 횟수가 아니라 '흰색 유지 시간'으로 망치 단계를 띄운다. 최소 1회 조절 후에만 작동.
    void TickHammerCueHold()
    {
        if (_hammerCueTriggered) return;
        if (_adjustCount < 1) { _validHoldTimer = 0f; return; }                       // 한 번도 조절 안 했으면 대기
        if (hammerModeController != null && hammerModeController.IsHammerMode) return; // 이미 망치 모드면 무의미

        if (IsHeightValid())
        {
            _validHoldTimer += Time.deltaTime;
            if (_validHoldTimer >= holdToTriggerHammer)
            {
                _hammerCueTriggered = true;
                Debug.Log($"[PillarPhase] 흰색 범위 {holdToTriggerHammer:F1}s 유지 → 망치 가이드 트리거");
                // AdaptationHammerCue가 onScaleAdjusted(count>=triggerCount)로 시퀀스 시작.
                // triggerCount와 무관하게 hold만으로 확실히 트리거되도록 큰 값 전달.
                onScaleAdjusted?.Invoke(int.MaxValue);
            }
        }
        else
        {
            _validHoldTimer = 0f;   // 흰색 벗어나면 리셋
        }
    }

    // ── ScalePhase: 망치 3타 → 스케일 고정 ──────────────────────

    void TickHammer(Hand left, Hand right)
    {
        if (!IsHeightValid())
        {
            _wasHammerDownL = false;
            _wasHammerDownR = false;
            _hammerHits.Clear();
            return;
        }

        // 손 재인식 grace period 체크 — 손이 사라졌다가 다시 잡힌 직후엔 무시.
        bool leftFreshlyAcquired  = left  != null && (Time.time - _lastSeenTimeL) > handLostThreshold;
        bool rightFreshlyAcquired = right != null && (Time.time - _lastSeenTimeR) > handLostThreshold;

        bool hitL = left  != null && !leftFreshlyAcquired  && DetectHammerStrike(left,  ref _wasHammerDownL);
        bool hitR = right != null && !rightFreshlyAcquired && DetectHammerStrike(right, ref _wasHammerDownR);

        if (leftFreshlyAcquired)  _wasHammerDownL = false;
        if (rightFreshlyAcquired) _wasHammerDownR = false;

        if (left  != null) _lastSeenTimeL = Time.time;
        if (right != null) _lastSeenTimeR = Time.time;

        if (left  == null) _wasHammerDownL = false;
        if (right == null) _wasHammerDownR = false;

        if (hitL || hitR)
        {
            Hand hitHand = hitL && hitR
                ? (left.PalmVelocity.y <= right.PalmVelocity.y ? left : right)
                : hitL ? left : right;
            RegisterHit(hitHand);
        }
    }

    bool DetectHammerStrike(Hand hand, ref bool wasDown)
    {
        SmoothedHand smooth = SmoothHand(hand);
        if (!smooth.IsValid) return false;

        bool palmDown = smooth.PalmNormal.y < hammerPalmDownThreshold;
        bool fastDown = smooth.PalmVelocity.y < -hammerVelocity;
        bool striking = palmDown && fastDown;
        bool triggered = striking && !wasDown && Time.time >= _nextHammerTime;
        wasDown = striking;
        return triggered;
    }

    void RegisterHit(Hand hand)
    {
        _nextHammerTime = Time.time + hammerCooldown;
        PlayHammerFeedback(hand);
        _hammerHits.Add(Time.time);
        _hammerHits.RemoveAll(t => Time.time - t > hammerTimeWindow);
        Debug.Log($"[PillarPhase] 망치 {_hammerHits.Count}/{hammerHitCount}");
        if (_hammerHits.Count >= hammerHitCount)
        {
            _hammerHits.Clear();
            // 3번째 망치 효과음이 끝까지 들리도록 잠시 대기 후 잠금.
            StartCoroutine(DelayedLockScale());
        }
    }

    IEnumerator DelayedLockScale()
    {
        if (thirdHitHoldDelay > 0f)
            yield return new WaitForSeconds(thirdHitHoldDelay);
        LockScaleAndEnterPlace();
    }

    void PlayHammerFeedback(Hand hand)
    {
        if (EffectManager.Instance == null) return;

        SmoothedHand smooth = SmoothHand(hand);
        Vector3 position = smooth.IsValid
            ? smooth.PalmPosition
            : firstPillar != null ? firstPillar.position : transform.position;
        EffectManager.Instance.PlayHammerEffect(position);
    }

    void LockScaleAndEnterPlace()
    {
        _twoHandTracking = false;
        _wasPinching     = true;
        _placeInputBlockedUntil = Time.time + placeInputDelayAfterHammer;
        _waitingForPlaceRelease = true;
        _pillarScaleOutline?.Hide();
        _phase = Phase.PlacePhase;

        // 망치 3타 확정 → 외부 훅 (예: 망치 토글 OFF).
        if (onScaleLocked != null) onScaleLocked.Invoke();
        Debug.Log($"[PillarPhase] 스케일 고정! Y={firstPillar.localScale.y:F2} → PlacePhase (핀치로 잡아 주초에 배치)");

        // 조절한 길이를 원래(씬 세팅) 길이로 은근슬쩍 복원 — 보아지 결합이 원래 길이 기준이라.
        // 이후 PlaceBurstAndCascade의 confirmedScaleY가 이 복원된 값을 읽어 모든 기둥에 적용됨.
        if (revertToOriginalLengthOnLock)
            StartCoroutine(RevertFirstPillarLength());

        if (_glowRoutine != null) StopCoroutine(_glowRoutine);
        _glowRoutine = StartCoroutine(StoneGlowRoutine());

        // 자동 배치 모드 — PlacePhase 입력 받지 않고 자동으로 스냅 + 캐스케이드
        if (autoPlaceOnLock)
            StartCoroutine(AutoPlaceRoutine());
    }

    IEnumerator AutoPlaceRoutine()
    {
        // 길이 복원이 끝날 시간 대기 (revertDuration + 여유)
        float wait = (revertToOriginalLengthOnLock ? revertDuration : 0f) + autoPlaceExtraDelay;
        if (wait > 0f) yield return new WaitForSeconds(wait);

        // 첫 기둥을 주초(원위치)에 스냅
        firstPillar.localPosition = _firstOriginalLocalPos;
        _phase = Phase.Placed;
        StopGlow();
        Debug.Log("[PillarPhase] 자동 배치 — 주초에 스냅 + 나머지 기둥 캐스케이드");
        if (onPillarPlaced != null) onPillarPlaced.Invoke();
        yield return PlaceBurstAndCascade();
    }

    /// <summary>망치 확정 후 첫 기둥 길이를 원래(씬 세팅) 길이로 부드럽게 복원.</summary>
    IEnumerator RevertFirstPillarLength()
    {
        if (firstPillar == null) yield break;
        float fromY = firstPillar.localScale.y;
        float toY   = _originalFirstScaleY;
        if (Mathf.Approximately(fromY, toY)) yield break;

        float dur = Mathf.Max(0.01f, revertDuration);
        float t = 0f;
        while (t < dur)
        {
            t += Time.deltaTime;
            Vector3 s = firstPillar.localScale;
            s.y = Mathf.SmoothStep(fromY, toY, t / dur);   // 이징된 보간 (은근슬쩍)
            firstPillar.localScale = s;
            yield return null;
        }
        Vector3 sf = firstPillar.localScale;
        sf.y = toY;
        firstPillar.localScale = sf;
        Debug.Log($"[PillarPhase] 기둥 길이 원래값으로 복원: Y {fromY:F2} → {toY:F2}");
    }

    // ── PlacePhase: 핀치 그랩 → 드래그 → 스냅 ───────────────────

    void UpdatePlace(Hand left, Hand right)
    {
        if (firstPillar == null) return;

        if (Time.time < _placeInputBlockedUntil)
            return;

        if (_waitingForPlaceRelease)
        {
            bool leftReleased = IsPlacePinchReleased(left);
            bool rightReleased = IsPlacePinchReleased(right);
            if (leftReleased && rightReleased)
            {
                _waitingForPlaceRelease = false;
                _wasPinching = false;
            }
            return;
        }

        if (_phase == Phase.Dragging)
        {
            Hand heldHand = _heldByLeft ? left : right;
            if (!IsPlacementPinchHeld(heldHand, pinchThreshold * 0.6f))
            {
                // 핀치 해제 → 스냅 시도
                _wasPinching = false;
                if (IsInSnapZone())
                {
                    firstPillar.localPosition = _firstOriginalLocalPos;
                    _phase = Phase.Placed;
                    Debug.Log("[PillarPhase] 기둥 꽂힘! → 낙하 시작");
                    StopGlow();
                    StartCoroutine(PlaceBurstAndCascade());
                    // 주초 스냅 완료 → 외부 훅 (예: 망치 토글 OFF).
                    if (onPillarPlaced != null) onPillarPlaced.Invoke();
                }
                else
                {
                    // 주초 밖 → 부유 위치로 복귀
                    _phase = Phase.PlacePhase;
                    Debug.Log("[PillarPhase] 주초에서 멀어요 — 더 가까이 가져가세요.");
                }
                return;
            }
            // 드래그
            SmoothedHand heldSmooth = SmoothHand(heldHand);
            if (!heldSmooth.IsValid) return;

            Vector3 palmDelta = heldSmooth.PalmPosition - _grabPalmStart;
            firstPillar.position = _grabPillarStart + palmDelta * positionMultiplier;
            return;
        }

        // PlacePhase: 핀치 시작 감지
        bool leftPinch  = IsPlacementPinchHeld(left, pinchThreshold);
        bool rightPinch = IsPlacementPinchHeld(right, pinchThreshold);

        if (!leftPinch && !rightPinch) { _wasPinching = false; return; }
        if (_wasPinching) return;

        _wasPinching    = true;
        _heldByLeft     = leftPinch && (!rightPinch || left.PinchStrength >= right.PinchStrength);
        Hand h          = _heldByLeft ? left : right;
        SmoothedHand smooth = SmoothHand(h);
        if (!smooth.IsValid) return;
        _grabPalmStart  = smooth.PalmPosition;
        _grabPillarStart = firstPillar.position;
        _phase          = Phase.Dragging;
        Debug.Log($"[PillarPhase] 기둥 잡음 ({(_heldByLeft ? "왼손" : "오른손")})");
    }

    // ── 높이 피드백 ───────────────────────────────────────────────

    bool IsPlacementPinchHeld(Hand hand, float threshold)
    {
        return hand != null
               && hand.PinchStrength >= threshold
               && hand.GrabStrength <= placementMaxGrabStrength;
    }

    bool IsPlacePinchReleased(Hand hand)
    {
        return hand == null
               || hand.PinchStrength < pinchThreshold * 0.6f
               || hand.GrabStrength > placementMaxGrabStrength;
    }

    void UpdatePillarFeedback()
    {
        if (firstPillar == null) return;
        if (!_pillarColorCached) CachePillarColor();
        if (_pillarScaleOutline == null) return;

        if (_phase == Phase.ScalePhase)
            _pillarScaleOutline.Show(!IsHeightValid());
        else if (_phase == Phase.Dragging)
            _pillarScaleOutline.Show(!IsInSnapZone());
        else
            _pillarScaleOutline.Hide();
    }

    void UpdateHeightFeedback() => UpdatePillarFeedback();

    void CachePillarColor()
    {
        if (firstPillar == null) return;
        _pillarRenderer = GetPillarBodyRenderer(firstPillar);
        if (_pillarRenderer == null) { _pillarColorCached = true; return; }

        _pillarRenderer.SetPropertyBlock(null);

        _pillarScaleOutline = firstPillar.GetComponent<PillarScaleOutline>();
        if (_pillarScaleOutline == null)
            _pillarScaleOutline = firstPillar.gameObject.AddComponent<PillarScaleOutline>();
        _pillarScaleOutline.targetRenderer = _pillarRenderer;

        _pillarMat = _pillarRenderer.material;
        _pillarColorProp = _pillarMat.HasProperty("_BaseColor") ? "_BaseColor"
                         : _pillarMat.HasProperty("_Color") ? "_Color" : null;
        if (_pillarColorProp != null)
            _pillarOriginalColor = _pillarMat.GetColor(_pillarColorProp);
        _pillarColorCached = true;
    }

    void RestorePillarColor()
    {
        if (_pillarScaleOutline != null) _pillarScaleOutline.Hide();
        if (_pillarMat == null || _pillarColorProp == null) return;
        _pillarMat.SetColor(_pillarColorProp, _pillarOriginalColor);
        // Unity의 파괴된 오브젝트는 C# ?. 로 안 걸러지므로 명시적 != null 체크
        if (_pillarRenderer != null) _pillarRenderer.SetPropertyBlock(null);
    }

    Renderer GetPillarBodyRenderer(Transform root)
    {
        if (root == null) return null;
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null || r is LineRenderer) continue;
            return r;
        }
        return null;
    }

    bool IsHeightValid()
    {
        float scaleY = firstPillar.localScale.y;
        return scaleY >= validMinScaleY && scaleY <= validMaxScaleY;
    }

    // ── 양손 Y이동 → 스케일 ──────────────────────────────────────

    void HandleTwoHandScale(Hand left, Hand right)
    {
        // 망치 모드 ON이면 높이 조절 비활성 — 망치질 중 두 손이 잡혀 기둥 높이가 튀는 것 방지.
        // (망치 3타 확정 TickHammer는 Update에서 계속 동작.)
        if (hammerModeController != null && hammerModeController.IsHammerMode)
        {
            _twoHandTracking = false;
            return;
        }

        if (left == null || right == null || firstPillar == null)
        {
            _twoHandTracking = false;
            return;
        }

        // 양손 모두 핀치 상태일 때만 길이 조절 인식
        bool leftPinch  = left.PinchStrength  >= pinchThreshold;
        bool rightPinch = right.PinchStrength >= pinchThreshold;
        if (!leftPinch || !rightPinch)
        {
            _twoHandTracking = false;
            return;
        }

        SmoothedHand smoothLeft = SmoothHand(left);
        SmoothedHand smoothRight = SmoothHand(right);
        if (!smoothLeft.IsValid || !smoothRight.IsValid)
        {
            _twoHandTracking = false;
            return;
        }

        float dist = Vector3.Distance(smoothLeft.PalmPosition, smoothRight.PalmPosition);
        if (dist < minHandDist) dist = minHandDist;

        if (!_twoHandTracking)
        {
            _twoHandTracking    = true;
            _twoHandStartDist   = dist;
            _twoHandStartScaleY = firstPillar.localScale.y;
            _adjustCount++;   // 최소 1회 조절했음만 표시 — 망치 가이드 트리거는 흰색 hold(TickHammerCueHold)가 담당
            return;
        }

        // 손 거리 비율 → Y 스케일 비율 (sensitivity 지수 적용)
        float ratio = dist / Mathf.Max(_twoHandStartDist, 0.0001f);
        if (Mathf.Abs(scaleSensitivity - 1f) > 0.001f)
            ratio = Mathf.Pow(ratio, scaleSensitivity);

        float newY = Mathf.Clamp(_twoHandStartScaleY * ratio, minScaleY, maxScaleY);
        Vector3 s = firstPillar.localScale;
        firstPillar.localScale = new Vector3(s.x, newY, s.z);
    }

    // ── 스냅존 판정 ───────────────────────────────────────────────

    bool IsInSnapZone()
    {
        if (targetStone == null || firstPillar == null) return false;

        Vector3 pillarCenter = GetBoundsCenter(firstPillar);
        float xzDist = Vector2.Distance(
            new Vector2(pillarCenter.x, pillarCenter.z),
            new Vector2(_stoneBoundsCenter.x, _stoneBoundsCenter.z));

        return xzDist < snapRadius;
    }

    // ── 배치 확정 + 낙하 ─────────────────────────────────────────

    IEnumerator PlaceBurstAndCascade()
    {
        // 초석 버스트 효과
        if (_stoneRenderers != null && _stoneRenderers.Length > 0)
        {
            SetStoneColor(Color.white, Color.white * 2f);
            yield return new WaitForSeconds(0.05f);

            float elapsed = 0f;
            while (elapsed < 0.25f)
            {
                elapsed += Time.deltaTime;
                float t = elapsed / 0.25f;
                Color c = Color.Lerp(new Color(1f, 0.95f, 0.4f), Color.white, t);
                SetStoneColor(c, c * Mathf.Lerp(2f, 0f, t));
                yield return null;
            }
            SetStoneColor(Color.white, Color.black);
        }

        // 기둥 꽂힘 피드백
        var rend = firstPillar.GetComponentInChildren<Renderer>();
        if (rend != null)
            FeedbackManager.Instance?.Flash(rend, true);

        yield return new WaitForSeconds(0.3f);

        // 나머지 기둥 캐스케이드
        _phase = Phase.Cascading;
        float confirmedScaleY = firstPillar.localScale.y;

        foreach (var p in _pillars)
        {
            if (p == firstPillar) continue;

            // 같은 높이 적용
            Vector3 s = p.localScale;
            p.localScale = new Vector3(s.x, confirmedScaleY, s.z);

            Vector3 originalLocal = p.localPosition;  // (0,0,0) 보통
            p.gameObject.SetActive(true);
            p.localPosition = originalLocal + Vector3.up * dropStartHeight;

            StartCoroutine(DropOne(p, originalLocal));
            yield return new WaitForSeconds(dropInterval);
        }

        yield return new WaitForSeconds(dropDuration + 0.5f);
        _phase = Phase.Done;
        Debug.Log("[PillarPhase] 모든 기둥 배치 완료!");

        if (autoAdvanceOnComplete)
        {
            yield return new WaitForSeconds(advanceDelay);
            if (ScenarioManager.Instance != null)
                ScenarioManager.Instance.AdvancePhase();
        }
    }

    IEnumerator DropOne(Transform pillar, Vector3 targetLocalPos)
    {
        Vector3 startLocal = pillar.localPosition;
        float elapsed = 0f;

        while (elapsed < dropDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, elapsed / dropDuration);
            pillar.localPosition = Vector3.Lerp(startLocal, targetLocalPos, t);
            yield return null;
        }
        pillar.localPosition = targetLocalPos;

        // 착지 바운스
        Vector3 bounceUp = targetLocalPos + Vector3.up * landBounce;
        yield return LerpLocalPos(pillar, targetLocalPos, bounceUp, 0.05f);
        yield return LerpLocalPos(pillar, bounceUp, targetLocalPos, 0.09f);
        pillar.localPosition = targetLocalPos;
    }

    IEnumerator LerpLocalPos(Transform t, Vector3 from, Vector3 to, float dur)
    {
        float elapsed = 0f;
        while (elapsed < dur)
        {
            elapsed += Time.deltaTime;
            t.localPosition = Vector3.Lerp(from, to, Mathf.Clamp01(elapsed / dur));
            yield return null;
        }
    }

    // ── 초석 글로우 ───────────────────────────────────────────────

    IEnumerator StoneGlowRoutine()
    {
        if (_stoneRenderers == null || _stoneRenderers.Length == 0) yield break;

        while (true)
        {
            float t = (Mathf.Sin(Time.time * 3.5f) + 1f) * 0.5f;
            Color c = Color.Lerp(Color.white, new Color(1f, 0.88f, 0.1f), t);
            SetStoneColor(c, c * 0.9f);
            yield return null;
        }
    }

    void SetStoneColor(Color baseColor, Color emissionColor)
    {
        if (_stoneRenderers == null) return;
        _mpb.SetColor("_BaseColor", baseColor);
        _mpb.SetColor("_EmissionColor", emissionColor);
        foreach (var r in _stoneRenderers)
        {
            if (r == null) continue;
            r.material.EnableKeyword("_EMISSION");
            r.SetPropertyBlock(_mpb);
        }
    }

    void StopGlow()
    {
        if (_glowRoutine != null) { StopCoroutine(_glowRoutine); _glowRoutine = null; }
        SetStoneColor(Color.white, Color.black);
    }

    // ── 헬퍼 ──────────────────────────────────────────────────────

    Vector3 GetBoundsCenter(Transform t)
    {
        var renderers = t.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return t.position;

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            bounds.Encapsulate(renderers[i].bounds);
        return bounds.center;
    }

    private SmoothedHand SmoothHand(Hand hand)
    {
        return handSmoother != null ? handSmoother.SmoothCached(hand) : RawPassthrough(hand);
    }

    private static SmoothedHand RawPassthrough(Hand hand)
    {
        SmoothedHand result = default;
        if (hand == null) return result;
        result.IsValid = true;
        result.IsLeft = hand.IsLeft;
        result.Confidence = hand.Confidence;
        result.PalmPosition = hand.PalmPosition;
        result.PalmNormal = hand.PalmNormal;
        result.PalmVelocity = hand.PalmVelocity;
        result.PinchStrength = hand.PinchStrength;
        result.GrabStrength = hand.GrabStrength;
        result.ThumbTipPosition = hand.Thumb.TipPosition;
        result.IndexTipPosition = hand.Index.TipPosition;
        return result;
    }

#if UNITY_EDITOR
    void OnDrawGizmosSelected()
    {
        if (targetStone != null)
        {
            Gizmos.color = Color.yellow;
            var center = GetBoundsCenter(targetStone);
            Gizmos.DrawWireSphere(center, snapRadius);
        }
    }
#endif
}
