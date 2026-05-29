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

    [Header("── 주초 낙하 (Lock 후 자동 연출) ──")]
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

    [Header("── 디버그 ──")]
    public bool logTransitions = true;

    // ─────────────────────────────────────────────────
    // Runtime
    // ─────────────────────────────────────────────────

    private bool _twoHandPinching;
    private float _pinchStartHandDist;
    private Vector3 _pinchStartScale;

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

        if (floorTarget != null) floorTarget.localScale = startScale;

        // 메시 로컬 중심 + 시각 시작 위치 캐싱 (현재 스케일 적용 상태에서 역산해 1배 위치 추정)
        CacheMeshVisualOrigin();
        // 시작 직후 피벗 보정 — startScale로 작아진 메시가 시각적으로 정상 위치에 오도록
        ApplyPivotCompensation();

        BuildWireframe();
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
    }

    private void Update()
    {
        // 와이어 색에 따라 망치 토글 가드 갱신 — 빨간색(범위 밖)이면 toggle 금지.
        if (hammerModeController != null)
            hammerModeController.SetCanToggle(IsInLockRange());

        if (_locked || leapProvider == null || floorTarget == null) return;

        Frame frame = leapProvider.CurrentFrame;
        Hand left = null, right = null;
        foreach (var h in frame.Hands)
        {
            if (h.IsLeft) left = h;
            else right = h;
        }

        TickPinchScale(left, right);
        UpdateProximityColor();
        TickHammer(left, right);
        SyncWireframePosition();
    }

    // ─────────────────────────────────────────────────
    // 양손 핀치 → 균일 스케일
    // ─────────────────────────────────────────────────

    private void TickPinchScale(Hand left, Hand right)
    {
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

        // 1) 사용자가 양손으로 조절해 둔 현재 크기를 그대로 확정한다.
        ApplyPivotCompensation();

        // 2) Slam (살짝 꺼졌다 복귀)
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
        for (int i = 0; i < chusokList.Length; i++)
        {
            if (chusokList[i] == null) continue;
            Vector3 p = chusokList[i].position;
            targets[i] = new Vector3(p.x, topY + GetChusokBottomOffset(chusokList[i]), p.z);
            starts[i]  = targets[i] + Vector3.up * dropH;
            chusokList[i].position = starts[i];
            chusokList[i].gameObject.SetActive(true);
        }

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
