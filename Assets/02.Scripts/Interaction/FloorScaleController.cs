using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using Leap;
using Hanok.Camera;
using Hanok.Managers;
using Hanok.Interaction;

/// <summary>
/// 기단 스케일링 페이즈 (단일 제스처 통합 버전).
///
/// ── 인터랙션 ─────────────────────────────────────────────────────────────
///  · 양손 동시에 Pinch (엄지+검지) 자세를 취하면 기준 거리 기록
///  · 양손 사이 거리를 늘리거나 줄이면 기단이 균일하게 XYZ 스케일링 (핀치-줌 방식)
///  · 와이어프레임 가이드(목표 크기)에 근접하면 색상 피드백 (흰→노랑→초록)
///  · 목표 크기에 도달한 채 holdLockTime(0.8s) 유지 → Hold-to-Lock 확정
///  · Slam 연출(살짝 꺼졌다 복귀) 후 ScenarioManager.AdvancePhase() 호출
///
/// ── 디자인 의도 ──────────────────────────────────────────────────────────
///  기존의 4단계 분리(HeightSizing → PushDown → WidthSizing → PushDown → 합장)
///  를 단일 제스처로 통합. 사용자는 "줌인 손동작"으로 기단을 키우기만 하면 되고,
///  맞춰지는 순간을 색상/펄스로 자연스럽게 감지하게 한다.
/// </summary>
public class FloorScaleController : MonoBehaviour
{
    // ─────────────────────────────────────────────────
    // Inspector
    // ─────────────────────────────────────────────────

    [Header("── Leap ──")]
    public LeapProvider leapProvider;
    [SerializeField] private HandSmoother handSmoother;

    [Header("── 카메라 ──")]
    public string cameraName = "VC_Foundation_Top";

    [Header("── 스케일 대상 ──")]
    [Tooltip("실제 스케일링 대상 (예: 기단_Anchor)")]
    public Transform floorTarget;

    [Tooltip("World reference point for the foundation guide. If empty, the combined floor bounds center is used.")]
    public Transform referenceAnchor;

    [Tooltip("목표 도달 스케일 (와이어프레임 가이드 크기)")]
    public Vector3 targetScale = new Vector3(1f, 1f, 1f);

    [Tooltip("페이즈 진입 시 floorTarget 의 시작 스케일 (이 값에서 사용자가 키워나감)")]
    public Vector3 startScale = new Vector3(0.4f, 0.4f, 0.4f);

    [Header("── 스케일 제한 (균일 비율) ──")]
    public float minUniformRatio = 0.3f;
    public float maxUniformRatio = 3f;

    [Header("── 핀치 제스처 ──")]
    [Range(0f, 1f)] public float pinchThreshold = 0.85f;
    [Tooltip("양손이 이보다 가까우면 무시 (m, Leap 로컬)")]
    public float minHandDist = 0.05f;
    [Tooltip("거리 비율 → 스케일 비율 매핑 지수 (1=선형, <1=둔감, >1=민감)")]
    public float scaleSensitivity = 1f;

    [Header("── 와이어프레임 가이드 ──")]
    [Tooltip("범위 밖일 때 색 (가이드보다 작거나 큼) — 기본 빨강")]
    public Color wireFarColor = new Color(1f, 0.25f, 0.25f, 0.85f);
    [Tooltip("허용 범위 안일 때 색 (Lock 가능) — 기본 초록")]
    public Color wireNearColor = new Color(0.3f, 1f, 0.45f, 1f);
    [Tooltip("LineRenderer 두께")]
    public float wireLineWidth = 0.08f;
    [Tooltip("와이어프레임 월드 위치 추가 오프셋 (중앙 안 맞을 때 여기서 조정)")]
    public Vector3 wireWorldOffset = Vector3.zero;
    [Tooltip("와이어프레임 큐브 기준 사이즈 (보통 1,1,1 — 메시 바운드와 다르면 조정)")]
    public Vector3 wireBaseSize = Vector3.one;
    [Tooltip("Uniform padding so the guide stays the same aspect ratio as the foundation.")]
    public float wireGuidePadding = 1.08f;

    [Header("── 근접 색상 피드백 ──")]
    [Tooltip("색을 입힐 기단 메시 Renderer (비우면 floorTarget 자식에서 자동 수집)")]
    public Renderer[] floorRenderers;
    public Color colorIdle = Color.white;
    public Color colorWarm = new Color(1f, 0.85f, 0.25f, 1f);
    public Color colorReady = new Color(0.3f, 1f, 0.45f, 1f);
    [Range(0.5f, 1f)] public float readyThreshold = 0.85f;

    [Header("── 망치 확정 ──")]
    [Tooltip("targetScale 대비 허용 오차 비율 (±). 와이어프레임 패딩(1.18)만큼 여유 필요.")]
    [Range(0.02f, 0.5f)]
    public float lockTolerance = 0.25f;
    [Tooltip("망치질로 인정할 최소 하강 속도 (m/s). 낮출수록 민감.")]
    public float hammerVelocity = 0.3f;
    [Range(-1f, 0f)]
    [Tooltip("(미사용) 손바닥 방향 임계값 — 현재 속도만으로 판정")]
    public float hammerPalmDownThreshold = -0.4f;
    [Tooltip("확정에 필요한 망치 타격 횟수")]
    public int hammerHitCount = 3;
    [Tooltip("이 시간(초) 안에 hammerHitCount 를 달성해야 확정")]
    public float hammerTimeWindow = 2f;
    [Tooltip("한 번 인식 후 다음 인식까지 최소 대기 시간(초)")]
    public float hammerCooldown = 0.4f;

    [Header("── Slam 연출 ──")]
    public float slamSinkAmount = 0.12f;
    public float slamDuration = 0.4f;
    public GameObject slamFX;

    [Header("── 단 확정 등장 (망치질 후) ──")]
    [Tooltip("망치질 확정 후, 아래로 쌓인 실제 석축 단이 서서히 또렷해지는(alpha 페이드인) 시간(초). 이 연출이 끝난 뒤에 주초가 낙하한다.")]
    public float revealFadeDuration = 0.6f;
    [Tooltip("석축 단과 함께 서서히 드러낼 추가 오브젝트 (예: Nature 안의 연꽃·연잎). Nature 자체는 즉시 켜지되, 여기 지정한 것만 페이드인된다.")]
    public GameObject[] revealFadeExtras;
    [Tooltip("주초도 상공에 '생길 때' 서서히 드러낼지. ON이면 주초 등장 시 alpha 페이드인 후 낙하한다.")]
    public bool fadeInChusokOnAppear = true;

    [Header("── 주초 낙하 (Lock 후 자동 연출) ──")]
    [Tooltip("주초가 떨어지는 자동배치가 시작될 때 1회 재생할 효과음.")]
    public AudioSource chusokDropSound;
    [Range(0f, 3f)]
    [Tooltip("주초 낙하 효과음 볼륨(1 초과면 증폭). 소리가 안 들리면 키우세요.")]
    public float chusokDropVolume = 2.5f;
    [Tooltip("Lock 직후 카메라 전환 전 탑뷰 유지 시간 (초) — 사용자에게 결과를 잠시 보여줌")]
    public float topViewHoldTime = 1.0f;
    [Tooltip("주초 낙하 시 정면으로 전환할 카메라 이름 (비우면 카메라 유지)")]
    public string chusokFrontCameraName = "VC_Stone_Front";
    [Tooltip("정면 카메라 전환 → 주초 낙하 시작까지의 대기 시간 (초, 카메라 블렌딩 시간)")]
    public float chusokPreDropDelay = 1.2f;
    [Tooltip("주초 부모 (자식들이 chusokList로 자동 수집됨). 비우면 chusokList를 직접 사용.")]
    public Transform chusokParent;
    [Tooltip("주초 Transform 배열. chusokParent 지정 시 자동으로 채워짐.")]
    public Transform[] chusokList;
    [Tooltip("주초 낙하 시작 높이 (목표 위치 위, m)")]
    public float chusokDropHeight = 5f;
    [Tooltip("각 주초가 떨어지는 시간 (초)")]
    public float chusokDropDuration = 0.45f;
    [Tooltip("주초 사이의 시작 간격 (초, 캐스케이드)")]
    public float chusokDelay = 0.08f;
    [Tooltip("안착 후 바운스 폭 (m)")]
    [Range(0f, 0.3f)] public float chusokBounceAmount = 0.06f;
    [Tooltip("바운스 시간 (초)")]
    public float chusokBounceDuration = 0.12f;
    [Tooltip("모든 주초 안착 후 다음 페이즈 진입까지 대기 (초)")]
    public float chusokSettleDelay = 0.4f;
    [Tooltip("Lock 직전에 주초들 비활성화? (기본 true: 낙하 직전에 다시 켜짐)")]
    public bool hideChusokOnEnable = true;

    [Header("── 완료 ──")]
    public bool autoAdvanceOnComplete = true;
    public float advanceDelay = 0.6f;

    [Header("── 이벤트 ──")]
    [Tooltip("3타 확정 후 슬램 연출이 시작되기 전 대기 시간. 3번째 망치 효과음/이펙트가 끝까지 들리도록.")]
    public float thirdHitHoldDelay = 0.45f;
    [Tooltip("3타 확정되어 슬램 연출이 시작되는 순간 발화 (thirdHitHoldDelay 이후). 망치 모드 자동 해제 등에 사용.")]
    public UnityEvent onSlamStart;
    [Tooltip("슬램 연출이 다 끝난 직후 발화. 후속 처리(주초 낙하 직전)에 사용.")]
    public UnityEvent onLocked;

    [Header("── 망치 토글 가드 ──")]
    [Tooltip("연결되면 매 프레임 IsInLockRange 값을 hammerModeController.canToggle에 set. 와이어 빨간색이면 토글 거부.")]
    public HammerModeController hammerModeController;

    [Header("── 기단 단(Tier) 모드 ──")]
    [Tooltip("ON: 넓이 스케일 대신, 양손 핀치+상하로 석축 단을 한 단씩 쌓는 높이 방식. 활성 기단(floorTarget)은 항상 맨 위 고정, 단은 아래로 추가됨.")]
    public bool tierMode = true;
    [Tooltip("아래로 추가될 단들 (위→아래 순서). 예: [기단 (1), 기단 (2)]. 활성 기단(맨 위, floorTarget)은 여기 넣지 말 것.")]
    public Transform[] tierObjects;
    [Tooltip("기단 잡은 뒤 양손을 이만큼(m) 위로 끌어올릴 때마다 한 단씩 쌓임(내리면 한 단 제거). 작을수록 민감. 데스크탑 Leap이면 0.03~0.06 권장.")]
    public float tierStepDistance = 0.05f;
    [Tooltip("기단을 '잡았다'고 인정할 최소 PinchStrength (양손 모두).")]
    [Range(0f, 1f)] public float tierPinchThreshold = 0.6f;
    [Tooltip("기단을 잡았을 때(양손 핀치) 살짝 입힐 하이라이트 색.")]
    public Color grabTintColor = new Color(1f, 0.92f, 0.7f, 1f);
    [Tooltip("잡았을 때 색 변화 강도 (0=변화없음, 1=완전 그 색). '살짝'이면 0.2~0.3.")]
    [Range(0f, 1f)] public float grabTintStrength = 0.25f;
    [Tooltip("빌드 중 위로 쌓이는 '기단 복제본'의 노란색.")]
    public Color tierCopyColor = new Color(1f, 0.85f, 0.3f, 1f);
    [Range(0f, 1f)] [Tooltip("복제본이 노란색으로 물드는 강도 (1=완전 노랑).")]
    public float tierCopyTintStrength = 0.6f;
    [Tooltip("복제본 한 개가 위로 쌓일 때 올라가는 Y 간격(world). 기단 한 단 높이(≈8.2)와 맞추면 됨.")]
    public float tierCopyUpSpacing = 8.2f;

    [Header("── 단 쌓기 효과음 ──")]
    [Tooltip("단이 한 단 쌓일 때 재생할 효과음 (예: 짜맞춤.mp3).")]
    public AudioClip tierStackClip;
    [Tooltip("효과음 재생용 AudioSource. 비우면 PlayClipAtPoint로 단 위치에서 재생.")]
    public AudioSource tierStackAudio;
    [Range(0f, 1f)] public float tierStackVolume = 1f;

    [Header("── 단 쌓기 연출 (낙하+먼지+소리) ──")]
    [Tooltip("ON: 새 단이 위에서 쿵 떨어지는 연출 + 먼지/소리. OFF면 순간이동(구버전).")]
    public bool tierDropAnim = true;
    [Tooltip("새 단이 목표 위치 위 이만큼(world)에서 떨어진다.")]
    public float tierDropHeight = 6f;
    [Tooltip("낙하 시간(초). 짧을수록 묵직하게 쿵.")]
    public float tierDropDuration = 0.35f;
    [Tooltip("착지 시 살짝 눌리는 바운스 폭(world). 0이면 바운스 없음.")]
    public float tierLandBounce = 0.25f;
    [Tooltip("바운스 시간(초).")]
    public float tierLandBounceDuration = 0.14f;
    [Tooltip("망치 확정을 허용할 최소 단수. 1=어느 단에서도 확정. 예 3이면 3단까지 올려야 확정 가능.")]
    public int requiredTier = 1;
    [System.Serializable] public class TierEvent : UnityEngine.Events.UnityEvent<int> { }
    [Tooltip("단수가 바뀔 때 발화 (int=새 단수). 먼지 파티클·석재 효과음·설명 UI 연결.")]
    public TierEvent onTierChanged;

    [Header("── 기단 단수 → Nature(지면/물) Y 연동 ──")]
    [Tooltip("기단 단수가 오르면 Y가 내려갈 환경 루트 (예: Nature). 비우면 연동 안 함.")]
    public Transform natureRoot;
    [Tooltip("단 1개당 natureRoot가 내려갈 Y량(world). 기단 한 단 높이와 맞추면 됨(≈8.2). 음수면 반대 방향. " +
             "쌓는 동안 Nature는 꺼져 있고, 확정 시 이 값×(단수-1)만큼 내린 위치로 켜짐.")]
    public float natureYDropPerTier = 8.2f;

    [Header("── 디버그 ──")]
    public bool logTransitions = true;

    [Header("── Guide Input Lock ──")]
    [SerializeField] private bool inputLockedByGuide;
    public bool InputLockedByGuide => inputLockedByGuide;

    // ─────────────────────────────────────────────────
    // Runtime
    // ─────────────────────────────────────────────────

    private bool _twoHandPinching;
    private float _pinchStartHandDist;
    private Vector3 _pinchStartScale;

    // 기단 단(Tier) 모드 런타임
    private int   _currentTier = 1;
    private bool  _tierPinching;
    private bool  _tierTinted;
    private float _tierStartAvgY;
    private float _nextTierLogTime;
    private float _natureBaseY;
    private bool  _natureCaptured;
    private readonly System.Collections.Generic.List<GameObject> _tierCopies = new System.Collections.Generic.List<GameObject>();

    private bool _locked;

    // 망치 감지 상태
    private bool _wasHammerDownL;
    private bool _wasHammerDownR;
    private float _nextHammerTime;
    private readonly List<float> _hammerHits = new List<float>();
    private float _nextVelLogTime;

    // 손 재인식 시 가짜 타격 방지 — 손이 사라졌다가 다시 잡힐 때 PalmVelocity가 비정상적으로 큼.
    // 마지막으로 손이 보였던 시간을 기록해서 일정 시간(handReacquireGracePeriod) 내엔 타격 무시.
    private float _lastSeenTimeL;
    private float _lastSeenTimeR;
    private const float handLostThreshold = 0.15f;   // 이 시간 이상 손이 없었으면 "잃었다"고 판단
    private const float handReacquireGrace = 0.25f;  // 재인식 후 이만큼은 타격 무시

    private LineRenderer _wireRenderer;
    private GameObject _wireGO;
    private Material _wireMat;

    // ── 메시 시각 위치 캐싱 (피벗과 메시 중심이 다를 때 보정용) ──
    // floorTarget.position은 모델링 좌표 피벗(예: -544)이지만, 메시 자체는 hanok_controller 근처에서 보임.
    // _meshLocalCenter: floorTarget 로컬 좌표 기준 메시 중심 (스케일 1배 환산)
    // _meshVisualOrigin: 메시가 항상 머무르길 원하는 world 위치 (= 1배 스케일 시 메시 중심)
    private Vector3 _meshLocalCenter;
    private Vector3 _meshVisualOrigin;
    private Vector3 _baseMeshSize;          // localScale=1일 때의 메시 사이즈 (world)
    private bool _meshOriginCached;

    private readonly List<Material> _floorMats = new List<Material>();
    private readonly List<string> _floorColorProps = new List<string>();
    private readonly List<Color> _floorOrigColors = new List<Color>();
    private bool _floorMatsCached;

    // ─────────────────────────────────────────────────
    // Unity Lifecycle
    // ─────────────────────────────────────────────────

    private void Awake()
    {
        if (leapProvider == null) leapProvider = FindAnyObjectByType<LeapProvider>();
        if (handSmoother == null) handSmoother = HandSmoother.GetOrCreate();
        if (natureRoot != null && !_natureCaptured)
        {
            _natureBaseY = natureRoot.position.y;   // 1단 기준 Y (씬 authored)
            _natureCaptured = true;
        }
    }

    private void OnEnable()
    {
        _twoHandPinching = false;
        _locked = false;
        _wasHammerDownL = false;
        _wasHammerDownR = false;
        _nextHammerTime = 0f;
        _hammerHits.Clear();
        _meshOriginCached = false;

        if (tierMode)
        {
            // 단 모드: 기단 스케일/와이어프레임 사용 안 함. 활성 기단(맨 위)은 그대로 두고 1단으로 시작.
            _tierPinching = false;
            _tierTinted = false;
            _currentTier = 1;
            ClearTierCopies();
            if (tierObjects != null)
                foreach (var t in tierObjects) if (t != null) t.gameObject.SetActive(false);  // 아래쪽 실제 단 OFF (확정 전)
            ApplyTier(1, silent: true);   // 복제본 0개 = 1단
            HideNature();   // 쌓는 동안 Nature(물/지면) 숨김 — 확정 시 단수에 맞춰 다시 켬.
        }
        else
        {
            if (floorTarget != null) floorTarget.localScale = startScale;
            // 메시 로컬 중심 + 시각 시작 위치 캐싱 (현재 스케일 적용 상태에서 역산해 1배 위치 추정)
            CacheMeshVisualOrigin();
            // 시작 직후 피벗 보정 — startScale로 작아진 메시가 시각적으로 정상 위치에 오도록
            ApplyPivotCompensation();
            BuildWireframe();
        }
        CacheFloorMats();
        CollectChusok();
        if (hideChusokOnEnable) SetChusokActive(false);
        SwitchCamera();
        if (logTransitions) Debug.Log("[FloorScaleController] 시작 — 양손 핀치+벌리기로 기단 키우세요");
    }

    private void OnDisable()
    {
        if (_wireGO != null)
        {
            Destroy(_wireGO);
            _wireGO = null;
            _wireRenderer = null;
        }
        RestoreFloorColor();
        ClearTierCopies();   // 위로 쌓던 노란 복제본 정리

        // 안전: 단 모드에서 Nature가 꺼진 채 페이즈를 떠나면 현재 단수로 다시 켜둠 (영구히 꺼지는 것 방지).
        if (tierMode && natureRoot != null && !natureRoot.gameObject.activeSelf)
            RevealNatureAtCurrentTier();
    }

    private void Update()
    {
        if (Hanok.UI.PhaseIntroController.IsIntroActive) return; // 인트로 타이틀 동안 입력 차단
        bool guideLocked = inputLockedByGuide || GuideInputGate.IsLocked;

        // 와이어 색에 따라 망치 토글 가드 갱신 — 빨간색(범위 밖)이면 toggle 금지.
        if (hammerModeController != null)
            hammerModeController.SetCanToggle(!guideLocked && IsInLockRange());

        if (guideLocked)
        {
            ReleaseTierGrab();
            _twoHandPinching = false;
            ResetHammerHits();
            return;
        }

        if (_locked || leapProvider == null || floorTarget == null) return;

        Frame frame = leapProvider.CurrentFrame;
        Hand left = null, right = null;
        foreach (var h in frame.Hands)
        {
            if (h.IsLeft) left = h;
            else right = h;
        }

        if (tierMode)
        {
            // 망치 버튼으로 망치 모드를 켰을 때만 망치 확정 인식. 평소엔 단 조절만.
            // (망치 모드 OFF 상태에서 손 흔들림이 망치질로 오인식돼 시작하자마자 확정되던 버그 방지)
            bool hammerOn = hammerModeController != null && hammerModeController.IsHammerMode;
            if (hammerOn)
            {
                ReleaseTierGrab();      // 망치 모드 중엔 단 조절 멈춤 (손 잡혀 단수 튀는 것 방지)
                TickHammer(left, right);
            }
            else
            {
                TickTierRaise(left, right);
                ResetHammerHits();      // 망치 모드 꺼지면 누적된 타격/상태 초기화
            }
        }
        else
        {
            TickPinchScale(left, right);
            UpdateProximityColor();
            TickHammer(left, right);
            SyncWireframePosition();
        }
    }

    // ─────────────────────────────────────────────────
    // 기단 단(Tier) 모드 — 양손 핀치 + 상하 이동 → 석축 단 쌓기
    // ─────────────────────────────────────────────────

    private void TickTierRaise(Hand left, Hand right)
    {
        // ── 디버그: 0.4초마다 손/핀치/끌어올린 양 출력 (logTransitions ON일 때) ──
        if (logTransitions && Time.time >= _nextTierLogTime)
        {
            _nextTierLogTime = Time.time + 0.4f;
            float lp = left  != null ? SmoothHand(left).PinchStrength  : -1f;
            float rp = right != null ? SmoothHand(right).PinchStrength : -1f;
            string deltaStr = "-";
            if (_tierPinching && left != null && right != null)
                deltaStr = ((SmoothHand(left).PalmPosition.y + SmoothHand(right).PalmPosition.y) * 0.5f - _tierStartAvgY).ToString("F3");
            Debug.Log($"[Tier] L핀치={lp:F2} R핀치={rp:F2} (잡기≥{tierPinchThreshold:F2}) | 잡음={_tierPinching} 끌어올림={deltaStr}m (한단={tierStepDistance:F2}m) 현재={_currentTier}단");
        }

        if (left == null || right == null) { ReleaseTierGrab(); return; }

        SmoothedHand sl = SmoothHand(left);
        SmoothedHand sr = SmoothHand(right);
        if (!sl.IsValid || !sr.IsValid) { ReleaseTierGrab(); return; }

        // 양손 모두 핀치 = 기단을 '잡은' 상태.
        bool bothPinch = sl.PinchStrength >= tierPinchThreshold && sr.PinchStrength >= tierPinchThreshold;
        if (!bothPinch) { ReleaseTierGrab(); return; }

        float avgY = (sl.PalmPosition.y + sr.PalmPosition.y) * 0.5f;

        if (!_tierPinching)
        {
            // 막 잡은 순간 — 기준 Y 기록 + 기단 살짝 하이라이트.
            _tierPinching = true;
            _tierStartAvgY = avgY;
            if (!_tierTinted) { ApplyGrabTint(); _tierTinted = true; }
            if (logTransitions) Debug.Log("[Tier] ✊ 기단 잡음 — 위로 끌어올리면 한 단씩 쌓임 (내리면 빠짐)");
            return;
        }

        // 잡은 뒤 끌어올린/내린 양. 한 단 거리 넘을 때마다 한 단씩 쌓기/빼기 (기준 리셋).
        float delta = avgY - _tierStartAvgY;
        int maxTier = (tierObjects != null ? tierObjects.Length : 0) + 1;

        if (delta >= tierStepDistance && _currentTier < maxTier)
        {
            ApplyTier(_currentTier + 1, silent: false);
            _tierStartAvgY = avgY;
        }
        else if (delta <= -tierStepDistance && _currentTier > 1)
        {
            ApplyTier(_currentTier - 1, silent: false);
            _tierStartAvgY = avgY;
        }
    }

    public void SetInputLockedByGuide(bool locked)
    {
        if (inputLockedByGuide == locked) return;

        inputLockedByGuide = locked;
        if (locked)
        {
            ReleaseTierGrab();
            _twoHandPinching = false;
            ResetHammerHits();
        }
    }

    /// <summary>단수 적용 — 추가 단(tierObjects) 활성/비활성. 활성 기단(맨 위)은 건드리지 않음.</summary>
    private void ApplyTier(int tier, bool silent)
    {
        int maxTier = (tierObjects != null ? tierObjects.Length : 0) + 1;
        tier = Mathf.Clamp(tier, 1, maxTier);
        _currentTier = tier;

        // 빌드 중엔 '위로 쌓이는 노란 복제본'으로 미리보기. (실제 아래쪽 단은 확정 시 CommitTiersDownward에서 배치)
        UpdateTierCopies(tier);

        if (!silent)
        {
            if (logTransitions) Debug.Log($"[FloorScaleController] 기단 {tier}단 (복제본 {tier - 1}개 위로 쌓임)");
            PlayTierStackSound();          // 단 쌓일 때 '짜맞춤' 효과음
            onTierChanged?.Invoke(tier);   // 먼지 파티클 · 석재 효과음 · 설명 UI 훅
        }
    }

    /// <summary>단이 한 단 쌓일 때 효과음 재생.</summary>
    private void PlayTierStackSound()
    {
        if (tierStackClip == null) return;
        if (tierStackAudio != null)
            tierStackAudio.PlayOneShot(tierStackClip, tierStackVolume);
        else
            AudioSource.PlayClipAtPoint(tierStackClip,
                floorTarget != null ? floorTarget.position : transform.position, tierStackVolume);
    }

    /// <summary>빌드 미리보기 — (tier-1)개의 노란 기단 복제본을 위로 쌓는다(테트리스).</summary>
    private void UpdateTierCopies(int tier)
    {
        if (floorTarget == null) return;
        int want = Mathf.Max(0, tier - 1);

        // 초과분 제거
        while (_tierCopies.Count > want)
        {
            int last = _tierCopies.Count - 1;
            if (_tierCopies[last] != null)
            {
                if (Application.isPlaying) Destroy(_tierCopies[last]);
                else DestroyImmediate(_tierCopies[last]);
            }
            _tierCopies.RemoveAt(last);
        }
        // 부족분 추가 — 활성 기단 위로 한 칸씩 쌓기 (위에서 쿵 떨어지는 연출)
        while (_tierCopies.Count < want)
        {
            int idx = _tierCopies.Count; // 0,1,...
            GameObject copy = Instantiate(floorTarget.gameObject, floorTarget.parent);
            copy.name = "기단_복제_" + (idx + 1);
            copy.transform.rotation = floorTarget.rotation;
            copy.transform.localScale = floorTarget.localScale;
            Vector3 landPos = floorTarget.position + Vector3.up * (tierCopyUpSpacing * (idx + 1));
            TintCopyYellow(copy);
            copy.SetActive(true);
            _tierCopies.Add(copy);

            if (Application.isPlaying && tierDropAnim)
                StartCoroutine(DropTierCopy(copy.transform, landPos));
            else
                copy.transform.position = landPos;
        }
    }

    /// <summary>새 단 복제본이 목표 위치 위에서 쿵 떨어지며 먼지+소리 — 프로토타입 순간이동 제거.</summary>
    private IEnumerator DropTierCopy(Transform copy, Vector3 landPos)
    {
        if (copy == null) yield break;
        Vector3 startPos = landPos + Vector3.up * tierDropHeight;
        copy.position = startPos;

        float dur = Mathf.Max(0.01f, tierDropDuration);
        float t = 0f;
        while (t < dur)
        {
            if (copy == null) yield break;
            t += Time.deltaTime;
            copy.position = Vector3.Lerp(startPos, landPos, EaseOutCubic(Mathf.Clamp01(t / dur)));
            yield return null;
        }
        copy.position = landPos;

        // 착지 먼지 + 석재 타격음 (기단 윗면 근처)
        if (Hanok.Managers.EffectManager.Instance != null)
        {
            Vector3 fxPos = landPos;
            var r = copy.GetComponentInChildren<Renderer>();
            if (r != null) fxPos.y = r.bounds.min.y;   // 단 바닥(맞닿는 면)에서 먼지
            Hanok.Managers.EffectManager.Instance.PlayHammerEffect(fxPos);
        }

        // 착지 바운스 (살짝 눌렸다 복귀)
        if (tierLandBounce > 0.001f)
        {
            float bDur = Mathf.Max(0.01f, tierLandBounceDuration);
            float e = 0f;
            while (e < bDur)
            {
                if (copy == null) yield break;
                e += Time.deltaTime;
                copy.position = landPos + Vector3.down *
                    (tierLandBounce * Mathf.Sin(Mathf.Clamp01(e / bDur) * Mathf.PI));
                yield return null;
            }
            copy.position = landPos;
        }
    }

    private void TintCopyYellow(GameObject go)
    {
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            if (r is LineRenderer) continue;
            Material[] mats = r.materials;
            for (int i = 0; i < mats.Length; i++)
            {
                Material m = mats[i];
                if (m == null) continue;
                string prop = m.HasProperty("_BaseColor") ? "_BaseColor" : (m.HasProperty("_Color") ? "_Color" : null);
                if (prop == null) continue;
                m.SetColor(prop, Color.Lerp(m.GetColor(prop), tierCopyColor, tierCopyTintStrength));
            }
        }
    }

    private void ClearTierCopies()
    {
        for (int i = 0; i < _tierCopies.Count; i++)
        {
            if (_tierCopies[i] == null) continue;
            if (Application.isPlaying) Destroy(_tierCopies[i]);
            else DestroyImmediate(_tierCopies[i]);
        }
        _tierCopies.Clear();
    }

    /// <summary>확정 — 위로 쌓던 노란 복제본 제거하고, 미리 세팅된 아래쪽 실제 단(기단(1)/(2)) 중 단수에 해당하는 것을 가려낸다.
    /// 켜야 할 단은 여기서 SetActive하지 않고 리스트로 반환(페이드인이 켜는 역할 담당), 꺼야 할 단만 즉시 끈다.</summary>
    private List<GameObject> CommitTiersDownward()
    {
        ClearTierCopies();
        var toReveal = new List<GameObject>();
        if (tierObjects != null)
        {
            for (int i = 0; i < tierObjects.Length; i++)
            {
                if (tierObjects[i] == null) continue;
                bool on = _currentTier >= (i + 2);   // [0]=2단, [1]=3단
                if (on) toReveal.Add(tierObjects[i].gameObject);    // 켜는 건 FadeInObjects가 담당
                else tierObjects[i].gameObject.SetActive(false);
            }
        }
        if (logTransitions) Debug.Log($"[FloorScaleController] 확정 — 아래쪽 {_currentTier}단 배치 (복제본 제거)");
        return toReveal;
    }

    private void HideNature()
    {
        if (natureRoot != null) natureRoot.gameObject.SetActive(false);
    }

    /// <summary>확정 시 호출 — Nature를 현재 단수에 맞는 Y로 옮긴 뒤 다시 켠다.</summary>
    private void RevealNatureAtCurrentTier()
    {
        if (natureRoot == null) return;
        if (!_natureCaptured) { _natureBaseY = natureRoot.position.y; _natureCaptured = true; }
        Vector3 p = natureRoot.position;
        p.y = _natureBaseY - (_currentTier - 1) * natureYDropPerTier;
        natureRoot.position = p;
        natureRoot.gameObject.SetActive(true);
        if (logTransitions) Debug.Log($"[FloorScaleController] Nature 켜짐 (Y={p.y:F1}, {_currentTier}단)");
    }

    // ─────────────────────────────────────────────────
    // 양손 핀치 → 균일 스케일
    // ─────────────────────────────────────────────────

    private void TickPinchScale(Hand left, Hand right)
    {
        // 망치 모드 ON이면 크기조절(양손 핀치 줌) 비활성 — 망치질 중 두 손이 잡혀 기단 크기가
        // 갑자기 튀는 것 방지. (망치 3타 확정 TickHammer는 Update에서 계속 동작.)
        if (hammerModeController != null && hammerModeController.IsHammerMode)
        {
            _twoHandPinching = false;
            return;
        }

        if (left == null || right == null)
        {
            _twoHandPinching = false;
            return;
        }

        SmoothedHand smoothLeft = SmoothHand(left);
        SmoothedHand smoothRight = SmoothHand(right);
        if (!smoothLeft.IsValid || !smoothRight.IsValid)
        {
            _twoHandPinching = false;
            return;
        }

        bool both = smoothLeft.PinchStrength >= pinchThreshold
                    && smoothRight.PinchStrength >= pinchThreshold;

        Vector3 lP = LocalPoint(smoothLeft.PalmPosition);
        Vector3 rP = LocalPoint(smoothRight.PalmPosition);
        float dist = Vector3.Distance(lP, rP);
        if (dist < minHandDist) dist = minHandDist;

        if (both)
        {
            if (!_twoHandPinching)
            {
                _twoHandPinching = true;
                _pinchStartHandDist = dist;
                _pinchStartScale = floorTarget.localScale;
            }
            else
            {
                float ratio = dist / Mathf.Max(_pinchStartHandDist, 0.001f);
                if (Mathf.Abs(scaleSensitivity - 1f) > 0.001f)
                    ratio = Mathf.Pow(ratio, scaleSensitivity);

                float lim = Mathf.Clamp(ratio, minUniformRatio, maxUniformRatio);
                // XZ 평면만 스케일링. Y(두께/높이)는 시작 시점 그대로 유지
                Vector3 newScale = new Vector3(
                    _pinchStartScale.x * lim,
                    _pinchStartScale.y,
                    _pinchStartScale.z * lim);
                floorTarget.localScale = newScale;
                ApplyPivotCompensation();
            }
        }
        else
        {
            _twoHandPinching = false;
        }
    }

    /// <summary>
    /// 메시 시각 중심을 _meshVisualOrigin에 고정하기 위해 floorTarget.position을 보정.
    /// 메시 visual = floorTarget.position + (_meshLocalCenter × localScale) 이므로,
    /// 이게 _meshVisualOrigin이 되도록 floorTarget.position 역산.
    /// </summary>
    private void ApplyPivotCompensation()
    {
        if (!_meshOriginCached || floorTarget == null) return;
        Vector3 cur = floorTarget.localScale;
        Vector3 scaledOffset = new Vector3(
            _meshLocalCenter.x * cur.x,
            _meshLocalCenter.y * cur.y,
            _meshLocalCenter.z * cur.z);
        floorTarget.position = _meshVisualOrigin - scaledOffset;
    }

    /// <summary>
    /// 현재 floorTarget.localScale 상태에서 bounds.center를 역산해
    /// 메시의 로컬 중심(_meshLocalCenter)과 1배 스케일 시 시각 위치(_meshVisualOrigin)를 캐싱한다.
    /// </summary>
    private void CacheMeshVisualOrigin()
    {
        if (floorTarget == null) return;
        Bounds bounds;
        if (!TryGetCombinedBounds(floorTarget, out bounds))
        {
            _meshLocalCenter = Vector3.zero;
            _meshVisualOrigin = referenceAnchor != null ? referenceAnchor.position : floorTarget.position;
            _baseMeshSize = Vector3.one;
            _meshOriginCached = true;
            return;
        }

        Vector3 cur = floorTarget.localScale;
        Vector3 visualCenter = bounds.center;
        Vector3 worldOffset = visualCenter - floorTarget.position; // 현 스케일 적용된 offset
        _meshLocalCenter = new Vector3(
            worldOffset.x / Mathf.Max(cur.x, 0.0001f),
            worldOffset.y / Mathf.Max(cur.y, 0.0001f),
            worldOffset.z / Mathf.Max(cur.z, 0.0001f));

        // 1배 스케일 시 메시가 위치할 곳 (= 정상 모델 위치)
        _meshVisualOrigin = floorTarget.position + _meshLocalCenter;

        // 1배 메시 사이즈
        Vector3 boundsSize = bounds.size;
        _baseMeshSize = new Vector3(
            boundsSize.x / Mathf.Max(cur.x, 0.0001f),
            boundsSize.y / Mathf.Max(cur.y, 0.0001f),
            boundsSize.z / Mathf.Max(cur.z, 0.0001f));
        _meshOriginCached = true;
    }

    // ─────────────────────────────────────────────────
    // 근접 점수 / 색상 피드백
    // ─────────────────────────────────────────────────

    private static bool TryGetCombinedBounds(Transform root, out Bounds bounds)
    {
        bounds = default;
        if (root == null) return false;

        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        bool hasBounds = false;
        foreach (Renderer renderer in renderers)
        {
            if (renderer == null || renderer is LineRenderer) continue;

            if (!hasBounds)
            {
                bounds = renderer.bounds;
                hasBounds = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        return hasBounds;
    }

    private float GetProximityScore()
    {
        Vector3 s = floorTarget.localScale;
        float dx = Mathf.Abs(s.x - targetScale.x) / Mathf.Max(targetScale.x, 0.001f);
        float dy = Mathf.Abs(s.y - targetScale.y) / Mathf.Max(targetScale.y, 0.001f);
        float dz = Mathf.Abs(s.z - targetScale.z) / Mathf.Max(targetScale.z, 0.001f);
        float avg = (dx + dy + dz) / 3f;
        return 1f - Mathf.Clamp01(avg);
    }

    private void UpdateProximityColor()
    {
        // 와이어프레임 색만 변경 — 허용 범위 안이면 wireNearColor(초록), 밖이면 wireFarColor(빨강)
        if (_wireRenderer == null) return;
        Color c = IsInLockRange() ? wireNearColor : wireFarColor;
        _wireRenderer.startColor = c;
        _wireRenderer.endColor = c;
    }

    /// <summary>현재 floorTarget.localScale이 targetScale의 ±lockTolerance 범위 안인지.</summary>
    private bool IsInLockRange()
    {
        if (tierMode)
            return _currentTier >= Mathf.Max(1, requiredTier);   // 최소 단수 충족 시에만 망치 확정 허용

        if (floorTarget == null) return false;
        float ratio = floorTarget.localScale.x / Mathf.Max(targetScale.x, 0.001f);
        return Mathf.Abs(ratio - 1f) <= lockTolerance;
    }

    // ─────────────────────────────────────────────────
    // 망치 확정
    // ─────────────────────────────────────────────────

    private void TickHammer(Hand left, Hand right)
    {
        if (_locked) return;

        // 손 재인식 grace period 체크 — 손이 사라졌다가 다시 잡힌 직후엔 강제 false 반환.
        bool leftFreshlyAcquired  = left  != null && (Time.time - _lastSeenTimeL) > handLostThreshold;
        bool rightFreshlyAcquired = right != null && (Time.time - _lastSeenTimeR) > handLostThreshold;

        bool hitL = left  != null && !leftFreshlyAcquired  && DetectHammerStrike(left,  ref _wasHammerDownL);
        bool hitR = right != null && !rightFreshlyAcquired && DetectHammerStrike(right, ref _wasHammerDownR);

        // 재인식 시 wasDown 상태 강제 리셋 — 이전 상태가 오염시키지 못하게.
        if (leftFreshlyAcquired)  _wasHammerDownL = false;
        if (rightFreshlyAcquired) _wasHammerDownR = false;

        // 손 보일 때마다 최신 시간 기록.
        if (left  != null) _lastSeenTimeL = Time.time;
        if (right != null) _lastSeenTimeR = Time.time;

        if (left  == null) _wasHammerDownL = false;
        if (right == null) _wasHammerDownR = false;

        if (hitL) RegisterHit(left);
        if (hitR) RegisterHit(right);
    }

    /// <summary>망치 모드가 꺼졌을 때 — 누적 타격/하강 상태 초기화 (잘못 쌓인 카운트 제거).</summary>
    private void ResetHammerHits()
    {
        if (_hammerHits.Count > 0) _hammerHits.Clear();
        _wasHammerDownL = false;
        _wasHammerDownR = false;
    }

    private bool DetectHammerStrike(Hand hand, ref bool wasDown)
    {
        SmoothedHand smooth = SmoothHand(hand);
        if (!smooth.IsValid) return false;

        bool fastDown  = smooth.PalmVelocity.y < -hammerVelocity;
        bool triggered = fastDown && !wasDown && Time.time >= _nextHammerTime;
        wasDown = fastDown;   // 쿨타임과 무관하게 항상 실제 상태 추적
        return triggered;
    }

    private void RegisterHit(Hand hand)
    {
        _nextHammerTime = Time.time + hammerCooldown;
        _hammerHits.Add(Time.time);
        if (EffectManager.Instance != null)
            EffectManager.Instance.PlayHammerEffect(GetHammerEffectPosition(hand));

        // 시간 창 밖의 오래된 타격 제거
        _hammerHits.RemoveAll(t => Time.time - t > hammerTimeWindow);
        if (logTransitions)
            Debug.Log($"[FloorScaleController] 망치 타격 {_hammerHits.Count}/{hammerHitCount}");
        if (_hammerHits.Count >= hammerHitCount)
        {
            _hammerHits.Clear();
            _locked = true;
            StartCoroutine(LockSequence());
        }
    }

    private Vector3 GetHammerEffectPosition(Hand hand)
    {
        if (hand == null)
            return floorTarget != null ? floorTarget.position : transform.position;

        SmoothedHand smooth = SmoothHand(hand);
        Vector3 position = smooth.IsValid ? smooth.PalmPosition : hand.PalmPosition;
        position.y = GetFloorTopY() + 0.04f;
        return position;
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

    private IEnumerator LockSequence()
    {
        if (logTransitions) Debug.Log("[FloorScaleController] ★ 망치 3타 확정 — Slam 연출 시작");

        // 3번째 망치 효과음/이펙트가 끝까지 재생되도록 잠시 대기.
        if (thirdHitHoldDelay > 0f)
            yield return new WaitForSeconds(thirdHitHoldDelay);

        // 연출 시작 시점에 발화 — 망치 모드 자동 OFF 등 후처리 훅.
        if (onSlamStart != null) onSlamStart.Invoke();

        // tier 모드: 확정 시 위로 쌓던 노란 복제본 제거 → 아래쪽 실제 단 가려냄 → Nature 단수 맞춰 켜기.
        List<GameObject> revealTiers = null;
        if (tierMode)
        {
            revealTiers = CommitTiersDownward();   // 켤 단은 아직 SetActive 안 함 (페이드인이 켬)
            RevealNatureAtCurrentTier();           // Nature(지면/물)는 기존처럼 즉시 켬
        }

        // 1) 사용자가 양손으로 조절해 둔 현재 크기를 그대로 확정한다.
        ApplyPivotCompensation();

        // 1-b) tier 모드: 아래로 쌓인 실제 석축 단 + 추가 오브젝트(Nature 안 연꽃·연잎)를 함께 서서히(alpha 0→1)
        //      등장시키고, '다 나타날 때까지' 대기. 이 대기 덕분에 페이드인이 끝난 뒤에야 주초 낙하가 시작된다 — 서로 꼬이지 않음.
        if (tierMode)
        {
            var fadeList = revealTiers ?? new List<GameObject>();
            if (revealFadeExtras != null)
                foreach (var extra in revealFadeExtras)
                    if (extra != null) fadeList.Add(extra);
            if (fadeList.Count > 0)
                yield return StartCoroutine(FadeInObjects(fadeList, revealFadeDuration));
        }

        // 2) Slam (살짝 꺼졌다 복귀) — tier 모드에선 기단(=건물)이 움직이면 안 되므로 스킵.
        if (!tierMode)
        {
            Vector3 startPos = floorTarget.position;
            Vector3 sinkPos = startPos + Vector3.down * slamSinkAmount;
            float e = 0f;
            float sinkT = slamDuration * 0.30f;
            while (e < sinkT)
            {
                e += Time.deltaTime;
                floorTarget.position = Vector3.Lerp(startPos, sinkPos,
                    EaseOutCubic(Mathf.Clamp01(e / sinkT)));
                yield return null;
            }
            if (slamFX != null) Instantiate(slamFX, floorTarget.position, Quaternion.identity);

            e = 0f;
            float riseT = slamDuration * 0.70f;
            while (e < riseT)
            {
                e += Time.deltaTime;
                floorTarget.position = Vector3.Lerp(sinkPos, startPos,
                    EaseOutCubic(Mathf.Clamp01(e / riseT)));
                yield return null;
            }
            floorTarget.position = startPos;
        }

        // 3) 와이어프레임 페이드아웃
        if (_wireRenderer != null)
        {
            float fadeT = 0f;
            Color startC = _wireRenderer.startColor;
            Color endC = new Color(startC.r, startC.g, startC.b, 0f);
            while (fadeT < 0.3f)
            {
                fadeT += Time.deltaTime;
                Color c = Color.Lerp(startC, endC, fadeT / 0.3f);
                _wireRenderer.startColor = c;
                _wireRenderer.endColor = c;
                yield return null;
            }
        }

        if (onLocked != null) onLocked.Invoke();

        // 4) 주초 낙하 시퀀스 (내부에서 등장 → 탑뷰 유지 → 카메라 전환+낙하 동시 처리)
        yield return StartCoroutine(DropChusokSequence());

        if (advanceDelay > 0f) yield return new WaitForSeconds(advanceDelay);

        if (autoAdvanceOnComplete && ScenarioManager.Instance != null)
        {
            if (logTransitions) Debug.Log("[FloorScaleController] AdvancePhase 호출");
            ScenarioManager.Instance.AdvancePhase();
        }
    }

    // ─────────────────────────────────────────────────
    // 주초 낙하 (Lock 후 자동)
    // ─────────────────────────────────────────────────

    private void CollectChusok()
    {
        if (chusokParent == null) return;
        // chusokList가 비어있거나 부모와 자식 수가 다르면 자동 채움
        if (chusokList == null || chusokList.Length != chusokParent.childCount)
        {
            chusokList = new Transform[chusokParent.childCount];
            for (int i = 0; i < chusokParent.childCount; i++)
                chusokList[i] = chusokParent.GetChild(i);
        }
    }

    private void SetChusokActive(bool active)
    {
        if (chusokList == null) return;
        for (int i = 0; i < chusokList.Length; i++)
            if (chusokList[i] != null) chusokList[i].gameObject.SetActive(active);
    }

    private IEnumerator DropChusokSequence()
    {
        if (chusokList == null || chusokList.Length == 0)
        {
            if (logTransitions) Debug.Log("[FloorScaleController] 주초 없음 — 낙하 스킵");
            yield break;
        }

        if (logTransitions) Debug.Log($"[FloorScaleController] 주초 {chusokList.Length}개 등장");

        // 1) 각 주초의 목표 위치 + 시작 위치 계산, 시작 위치(상공)에 미리 배치 (탑뷰에서 등장)
        float topY = GetFloorTopY();
        float dropH = Mathf.Max(0.01f, chusokDropHeight);
        var targets = new Vector3[chusokList.Length];
        var starts  = new Vector3[chusokList.Length];
        var chusokGOs = new List<GameObject>();
        for (int i = 0; i < chusokList.Length; i++)
        {
            if (chusokList[i] == null) continue;
            Vector3 p = chusokList[i].position;
            targets[i] = new Vector3(p.x, topY + GetChusokBottomOffset(chusokList[i]), p.z);
            starts[i]  = targets[i] + Vector3.up * dropH;
            chusokList[i].position = starts[i];
            chusokList[i].gameObject.SetActive(true);
            chusokGOs.Add(chusokList[i].gameObject);
        }

        // 1-b) 주초가 상공에 '생길 때' 서서히 드러나도록 alpha 페이드인 (옵션). 다 드러난 뒤 탑뷰 유지/낙하로 진행.
        if (fadeInChusokOnAppear && chusokGOs.Count > 0)
            yield return StartCoroutine(FadeInObjects(chusokGOs, revealFadeDuration));

        // 2) 탑뷰 유지 — 주초들이 상공에 떠있는 모습을 위에서 감상
        if (topViewHoldTime > 0f)
            yield return new WaitForSeconds(topViewHoldTime);

        // 3) 카메라 정면 전환 + 주초 낙하 동시 시작
        if (!string.IsNullOrEmpty(chusokFrontCameraName))
        {
            var cm = FindAnyObjectByType<CameraManager>();
            if (cm != null) cm.SwitchCameraByName(chusokFrontCameraName);
            if (logTransitions) Debug.Log($"[FloorScaleController] 카메라 전환 → {chusokFrontCameraName} + 주초 낙하 시작");
        }

        // 주초가 떨어지는 자동배치 시작 — 효과음 1회 (PlayOneShot으로 볼륨 증폭 가능).
        if (chusokDropSound != null && chusokDropSound.clip != null)
            chusokDropSound.PlayOneShot(chusokDropSound.clip, chusokDropVolume);

        int started = 0;
        for (int i = 0; i < chusokList.Length; i++)
        {
            if (chusokList[i] == null) continue;
            StartCoroutine(DropOneChusok(chusokList[i], starts[i], targets[i]));
            started++;
            if (chusokDelay > 0f) yield return new WaitForSeconds(chusokDelay);
        }

        // 4) 마지막 주초까지 안착 + 바운스 + 정착 대기
        float tail = chusokDropDuration
                   + (chusokBounceAmount > 0.001f ? chusokBounceDuration : 0f)
                   + Mathf.Max(0f, chusokSettleDelay);
        yield return new WaitForSeconds(tail);
    }

    private IEnumerator DropOneChusok(Transform chusok, Vector3 startPos, Vector3 target)
    {
        if (chusok == null) yield break;

        // 이미 startPos에 배치되어 있음 (DropChusokSequence에서 prepare됨)
        float dur = Mathf.Max(0.01f, chusokDropDuration);
        float t = 0f;
        while (t < dur)
        {
            t += Time.deltaTime;
            chusok.position = Vector3.Lerp(startPos, target, EaseOutCubic(Mathf.Clamp01(t / dur)));
            yield return null;
        }
        chusok.position = target;

        // 바운스
        if (chusokBounceAmount > 0.001f)
        {
            float bDur = Mathf.Max(0.01f, chusokBounceDuration);
            float e = 0f;
            while (e < bDur)
            {
                e += Time.deltaTime;
                chusok.position = target + Vector3.up *
                    (-chusokBounceAmount * Mathf.Sin(Mathf.Clamp01(e / bDur) * Mathf.PI));
                yield return null;
            }
            chusok.position = target;
        }
    }

    private float GetFloorTopY()
    {
        if (floorTarget == null) return 0f;
        Renderer r = floorTarget.GetComponentInChildren<Renderer>();
        return r != null ? r.bounds.max.y : floorTarget.position.y;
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

    // ─────────────────────────────────────────────────
    // 단 확정 등장 (alpha 페이드인) — NanganBuildController와 동일한 검증된 패턴
    // ─────────────────────────────────────────────────

    /// <summary>대상들을 켜고 머티리얼 alpha 0→1로 서서히 등장시킨 뒤, 머티리얼 설정을 원래(Opaque)대로 복원한다.</summary>
    private IEnumerator FadeInObjects(List<GameObject> objects, float duration)
    {
        var rends = new List<Renderer>();
        var restorers = new List<System.Action>();
        foreach (var go in objects)
        {
            if (go == null) continue;
            go.SetActive(true);
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || r is LineRenderer) continue;
                rends.Add(r);
                foreach (var mat in r.materials)
                    if (mat != null) restorers.Add(MakeMaterialTransparent(mat));
            }
        }

        // 첫 프레임 팝 방지 — 렌더 전에 alpha 0을 깔아둔다.
        foreach (var r in rends) SetRendererAlpha(r, 0f);

        float dur = Mathf.Max(0.0001f, duration);
        float t = 0f;
        while (t < dur)
        {
            t += Time.deltaTime;
            float u = Mathf.Clamp01(t / dur);
            foreach (var r in rends) SetRendererAlpha(r, u);
            yield return null;
        }
        foreach (var r in rends) SetRendererAlpha(r, 1f);

        // 머티리얼을 원래 Opaque 상태로 복원 — 렌더 상태가 꼬이지 않게.
        foreach (var restore in restorers) restore?.Invoke();
    }

    private static void SetRendererAlpha(Renderer r, float alpha)
    {
        if (r == null) return;
        foreach (var mat in r.materials)
        {
            if (mat == null) continue;
            if (mat.HasProperty("_BaseColor"))
            { var c = mat.GetColor("_BaseColor"); c.a = alpha; mat.SetColor("_BaseColor", c); }
            else if (mat.HasProperty("_Color"))
            { var c = mat.GetColor("_Color"); c.a = alpha; mat.SetColor("_Color", c); }
        }
    }

    /// <summary>URP Lit/Simple Lit 머티리얼을 임시로 투명(알파 블렌드)으로 전환. 반환된 Action 호출 시 원상 복원.</summary>
    private static System.Action MakeMaterialTransparent(Material mat)
    {
        float origSurface = mat.HasProperty("_Surface") ? mat.GetFloat("_Surface") : 0f;
        int origSrc = mat.HasProperty("_SrcBlend") ? mat.GetInt("_SrcBlend") : (int)UnityEngine.Rendering.BlendMode.One;
        int origDst = mat.HasProperty("_DstBlend") ? mat.GetInt("_DstBlend") : (int)UnityEngine.Rendering.BlendMode.Zero;
        int origZW = mat.HasProperty("_ZWrite") ? mat.GetInt("_ZWrite") : 1;
        int origQ = mat.renderQueue;

        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
        if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
        mat.DisableKeyword("_SURFACE_TYPE_OPAQUE");
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;

        return () =>
        {
            if (mat == null) return;
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", origSurface);
            if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", origSrc);
            if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", origDst);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", origZW);
            mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.EnableKeyword("_SURFACE_TYPE_OPAQUE");
            mat.renderQueue = origQ;
        };
    }

    // ─────────────────────────────────────────────────
    // 와이어프레임 (로컬 1×1×1 큐브)
    // ─────────────────────────────────────────────────

    private void BuildWireframe()
    {
        if (floorTarget == null) return;
        if (_wireGO != null) Destroy(_wireGO);

        _wireGO = new GameObject("FloorTargetWireframe");
        // 와이어프레임을 root scene에 두고 world 좌표로 메시 시각 중심에 위치
        // (floorTarget의 피벗이 메시와 동떨어진 경우에도 정확히 메시 위에 그려지게 함)
        _wireGO.transform.SetParent(null, worldPositionStays: false);
        _wireGO.transform.position = GetWireframeCenter();
        _wireGO.transform.rotation = floorTarget.rotation;

        // 와이어프레임 사이즈 = 1배 메시 사이즈 × 목표 균일 비율 × 추가 보정값
        // (LineRenderer의 -0.5~+0.5 큐브가 transform.scale에 곱해져 실제 사이즈가 됨)
        float k = targetScale.x; // 균일 스케일이라 한 축만 사용해도 OK
        _wireGO.transform.localScale = new Vector3(
            _baseMeshSize.x * k * wireBaseSize.x * wireGuidePadding,
            _baseMeshSize.y * k * wireBaseSize.y,
            _baseMeshSize.z * k * wireBaseSize.z * wireGuidePadding);

        _wireRenderer = _wireGO.AddComponent<LineRenderer>();
        _wireRenderer.useWorldSpace = false;
        _wireRenderer.loop = false;
        _wireRenderer.startWidth = wireLineWidth;
        _wireRenderer.endWidth = wireLineWidth;
        _wireRenderer.numCornerVertices = 0;
        _wireRenderer.numCapVertices = 0;
        _wireRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _wireRenderer.receiveShadows = false;

        Shader sh = Shader.Find("Sprites/Default");
        if (sh == null) sh = Shader.Find("Unlit/Color");
        _wireMat = new Material(sh);
        _wireMat.color = wireFarColor;
        _wireRenderer.material = _wireMat;
        _wireRenderer.startColor = wireFarColor;
        _wireRenderer.endColor = wireFarColor;

        Vector3[] pts = WireframeCubePoints();
        _wireRenderer.positionCount = pts.Length;
        _wireRenderer.SetPositions(pts);
    }

    /// <summary>로컬 좌표 -0.5~+0.5 큐브의 모든 변을 한 줄로 연결한 polyline.</summary>
    private static Vector3[] WireframeCubePoints()
    {
        Vector3 v0 = new Vector3(-0.5f, -0.5f, -0.5f);
        Vector3 v1 = new Vector3( 0.5f, -0.5f, -0.5f);
        Vector3 v2 = new Vector3( 0.5f, -0.5f,  0.5f);
        Vector3 v3 = new Vector3(-0.5f, -0.5f,  0.5f);
        Vector3 v4 = new Vector3(-0.5f,  0.5f, -0.5f);
        Vector3 v5 = new Vector3( 0.5f,  0.5f, -0.5f);
        Vector3 v6 = new Vector3( 0.5f,  0.5f,  0.5f);
        Vector3 v7 = new Vector3(-0.5f,  0.5f,  0.5f);
        return new Vector3[]
        {
            v0, v1, v2, v3, v0,           // 바닥 사각형
            v4, v5, v1, v5,               // 상단 일부 + 수직 변
            v6, v2, v6,
            v7, v3, v7, v4
        };
    }

    private Vector3 GetWireframeCenter()
    {
        Vector3 base_ = _meshOriginCached ? _meshVisualOrigin : (floorTarget != null ? floorTarget.position : Vector3.zero);
        return base_ + wireWorldOffset;
    }

    private void SyncWireframePosition()
    {
        if (_wireGO == null) return;
        _wireGO.transform.position = GetWireframeCenter();
    }

    private void ApplyWireColor(float score)
    {
        if (_wireRenderer == null) return;
        Color c = Color.Lerp(wireFarColor, wireNearColor, score);
        _wireRenderer.startColor = c;
        _wireRenderer.endColor = c;
    }

    // ─────────────────────────────────────────────────
    // 기단 메시 색상
    // ─────────────────────────────────────────────────

    private void CacheFloorMats()
    {
        if (_floorMatsCached) return;
        _floorMats.Clear();
        _floorColorProps.Clear();
        _floorOrigColors.Clear();

        Renderer[] rends = (floorRenderers != null && floorRenderers.Length > 0)
            ? floorRenderers
            : (floorTarget != null ? floorTarget.GetComponentsInChildren<Renderer>(true) : new Renderer[0]);

        foreach (var r in rends)
        {
            if (r == null) continue;
            Material[] mats = r.materials;
            for (int i = 0; i < mats.Length; i++)
            {
                Material m = mats[i];
                if (m == null) continue;
                string prop = m.HasProperty("_BaseColor") ? "_BaseColor"
                            : m.HasProperty("_Color") ? "_Color" : null;
                if (prop == null) continue;
                _floorMats.Add(m);
                _floorColorProps.Add(prop);
                _floorOrigColors.Add(m.GetColor(prop));
            }
        }
        _floorMatsCached = true;
    }

    private void ApplyFloorColor(Color c)
    {
        for (int i = 0; i < _floorMats.Count; i++)
        {
            if (_floorMats[i] == null) continue;
            _floorMats[i].SetColor(_floorColorProps[i], c);
        }
    }

    private void RestoreFloorColor()
    {
        for (int i = 0; i < _floorMats.Count; i++)
        {
            if (_floorMats[i] == null) continue;
            _floorMats[i].SetColor(_floorColorProps[i], _floorOrigColors[i]);
        }
    }

    /// <summary>기단 잡았을 때 — 원래 색에서 grabTintColor 쪽으로 살짝 블렌드.</summary>
    private void ApplyGrabTint()
    {
        for (int i = 0; i < _floorMats.Count; i++)
        {
            if (_floorMats[i] == null) continue;
            Color tinted = Color.Lerp(_floorOrigColors[i], grabTintColor, grabTintStrength);
            _floorMats[i].SetColor(_floorColorProps[i], tinted);
        }
    }

    /// <summary>기단 잡기 해제 — 핀치 플래그 내리고 하이라이트 복원.</summary>
    private void ReleaseTierGrab()
    {
        _tierPinching = false;
        if (_tierTinted) { RestoreFloorColor(); _tierTinted = false; }
    }

    // ─────────────────────────────────────────────────
    // 카메라 / 헬퍼
    // ─────────────────────────────────────────────────

    private void SwitchCamera()
    {
        if (string.IsNullOrEmpty(cameraName)) return;
        var cm = FindAnyObjectByType<CameraManager>();
        if (cm != null) cm.SwitchCameraByName(cameraName);
    }

    private Vector3 LocalPoint(Vector3 w) =>
        leapProvider != null ? leapProvider.transform.InverseTransformPoint(w) : w;

    private static float EaseOutCubic(float t) => 1f - Mathf.Pow(1f - t, 3f);
}
