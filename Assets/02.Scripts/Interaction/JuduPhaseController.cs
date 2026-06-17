using System.Collections;
using System.Collections.Generic;
using Leap;
using UnityEngine;
using UnityEngine.Events;

namespace Hanok.Interaction
{
    /// <summary>
    /// 주두(柱頭) 페이즈.
    /// 흐름:
    /// 1) 사용자가 손을 좌우로 움직임 → 타겟 주두가 Y축 회전 (손 X속도 → 회전 속도)
    /// 2) 목표 각도(±snapTolerance) 안에 들어오면 비주얼/사운드 힌트
    /// 3) 사용자가 그 안에서 잠시 멈추거나(holdTime 동안) 정확히 일치 → 스냅(뚝!)
    /// 4) 스냅 후 망치 토글 UI 자동 활성 → 사용자가 망치질로 끼움
    /// 5) 끼움 완료(N번 hit) → onJuduFitted → 나머지 주두들 위에서 자동 낙하 애니메이션
    /// </summary>
    [DisallowMultipleComponent]
    public class JuduPhaseController : MonoBehaviour
    {
        [Header("Leap")]
        public LeapProvider leapProvider;

        [Header("Scene Objects")]
        [Tooltip("회전 대상 주두 Transform — 사용자가 직접 회전시키는 첫 번째 주두.")]
        public Transform targetJudu;
        [Tooltip("결구 완료 후 자동 낙하할 나머지 주두 GameObject들.")]
        public GameObject[] otherJudus;

        [Header("Hammer Mode 연결")]
        [Tooltip("스냅 완료 후 활성화할 HammerToggleUI GameObject (HammerModeController 포함).")]
        public GameObject hammerToggleUI;
        [Tooltip("HammerModeController — 망치 모드 ON 상태에서 사용자가 망치 swing 시 카운트.")]
        public HammerModeController hammerModeController;

        [Header("Swipe Step Rotation")]
        [Tooltip("ON: 손을 좌우로 스와이프해 주두를 돌린다. 정답은 snapAngleStep 간격 4방향(0·90·180·270) 중 아무 하나. OFF면 아래 '(레거시) 연속 회전'.")]
        public bool useSwipeStepRotation = true;
        [Tooltip("정답까지 필요한 스와이프 횟수. 시작은 정답 사이 정중앙(snapAngleStep/2 = 45도)이고, 매 스와이프 그 1/N(예: 2회면 22.5도)씩 회전해 딱 N번째에 정답에 도달한다. 그 전 횟수에서는 스냅 범위 밖.")]
        public int swipesToAlign = 2;
        [Tooltip("스와이프로 인정할 손바닥 최소 수평 속도(m/s).")]
        public float swipeMinXSpeed = 0.6f;
        [Tooltip("수평 속도가 수직/깊이 속도의 몇 배 이상이어야 스와이프로 인정(오작동 방지).")]
        public float swipeHorizontalDominance = 1.3f;
        [Tooltip("스와이프 1회 처리 후 다음 스와이프까지 쿨다운(초). 한 손짓이 여러 번으로 중복 카운트되는 것을 막는다.")]
        public float swipeCooldown = 0.45f;
        [Tooltip("마지막 스와이프 후 이 시간(초) 동안 입력이 없으면 방향 잠금이 풀려 다음엔 어느 방향이든 새로 시작할 수 있다. 그 전까지는 직전과 반대 방향(손 되돌리는 움직임)을 무시해 제자리 왕복을 막는다.")]
        public float swipeDirectionResetTime = 0.8f;
        [Tooltip("스와이프 1회의 회전 애니메이션 시간(초). 딱 끊기는 느낌.")]
        public float swipeRotateDuration = 0.18f;

        [Header("Rotation Input (레거시 연속 회전 — useSwipeStepRotation=OFF일 때만)")]
        [Tooltip("OFF면 손이 어디 있든 좌우 움직임만 감지. ON이면 targetJudu 근처에 있어야 함.")]
        public bool requireHandNear = false;
        [Tooltip("requireHandNear=ON일 때 사용. 손이 이 거리 안에 있어야 회전 입력 인정.")]
        public float handProximityRadius = 0.8f;
        [Tooltip("어느 손 사용. Either면 가장 가까운 손.")]
        public HandSide userHand = HandSide.Either;
        public enum HandSide { Left, Right, Either }
        [Tooltip("손 X속도 → 회전 속도 배율(도/(m/s)). 음수면 반대방향.")]
        public float rotationSensitivity = 90f;
        [Tooltip("회전 최대 속도(도/초). 너무 빠르지 않게 클램프.")]
        public float maxRotationSpeed = 360f;
        [Tooltip("입력 없을 때 회전이 부드럽게 멈추는 감쇠율.")]
        public float rotationDamping = 6f;
        [Tooltip("hand X velocity가 이 값 미만이면 입력 무시 (noise filter).")]
        public float minXVelocity = 0.1f;

        [Header("Target Angle / Snap")]
        [Tooltip("useQuarterTurnSnap=OFF일 때 사용하는 목표 Y 각도.")]
        public float targetAngleY = 0f;
        [Tooltip("ON이면 Y 회전이 90도 간격(…, -180, -90, 0, 90, 180, 270 …)에 맞을 때 방향이 맞은 것으로 본다.")]
        public bool useQuarterTurnSnap = true;
        [Tooltip("방향이 맞는 각도 간격. 주두는 보통 90도.")]
        public float snapAngleStep = 90f;
        [Tooltip("이 안에 들어오면 'near target' 힌트 발화.")]
        public float nearThreshold = 25f;
        [Tooltip("자동 스냅 임계각도(도). 이 안에서 holdTime 동안 머물면 자동 스냅. 0이면 자동 스냅 비활성.")]
        public float snapTolerance = 8f;
        [Tooltip("snapTolerance 안에 holdTime 동안 머물면 자동 스냅(뚝!).")]
        public float snapHoldTime = 0.6f;
        [Tooltip("스냅 애니메이션 시간(초).")]
        public float snapDuration = 0.25f;
        [Tooltip("방향이 맞아 딸깍 스냅된 뒤, 망치 토글 버튼을 띄우기 전 유지 시간.")]
        public float hammerToggleDelayAfterSnap = 3f;
        public bool useInitialRotationOffset = true;
        public float initialRotationOffsetY = 45f;

        [Header("Hammer Tap Insert (스냅 후)")]
        [Tooltip("ON: 스냅 직후 망치 단계를 건너뛰고 자동으로 끼움 완료 처리. 플레이 타임 단축용.")]
        public bool skipHammerMode = true;
        [Tooltip("skipHammerMode=ON일 때 자동 끼움 애니메이션 시간 (초). insertStartOffset에서 최종 위치까지 이만큼 동안 하강.")]
        public float autoInsertDuration = 0.6f;
        [Tooltip("주두 끼움 완료까지 필요한 망치 hit 횟수.")]
        public int requiredHammerTaps = 4;
        [Tooltip("구버전 누적 변위. useFittedPoseAsFinal=OFF일 때만 사용.")]
        public Vector3 totalInsertOffset = new Vector3(0f, -0.25f, 0f);
        [Tooltip("ON이면 씬에 배치된 위치를 최종 결구 위치로 보고, 시작 시 주두를 위로 띄운 뒤 hit 횟수만큼 내려보낸다.")]
        public bool useFittedPoseAsFinal = true;
        [Tooltip("useFittedPoseAsFinal=ON일 때 시작 위치 offset. 최종 위치는 씬에 놓인 원래 localPosition.")]
        public Vector3 insertStartOffset = new Vector3(0f, 0.45f, 0f);
        [Tooltip("hit당 애니메이션 시간(초).")]
        public float perTapInsertDuration = 0.2f;
        [Tooltip("망치 모드에서 손바닥 Y 속도가 이 값보다 빠르게 아래로 향하면 주두 망치질 1회로 처리.")]
        public float hammerStrikeVelocity = 1.2f;

        [Header("Auto Drop (완료 후 나머지 주두)")]
        [Tooltip("나머지 주두들이 위에서 시작할 높이 offset.")]
        public float dropStartHeight = 1.2f;
        [Tooltip("개별 주두 낙하 시간.")]
        public float perPieceDropDuration = 0.4f;
        [Tooltip("주두 사이 stagger 간격(초).")]
        public float dropStagger = 0.12f;

        [Header("Audio")]
        public AudioSource hintSound;     // near target 진입 시
        public AudioSource snapSound;     // 스냅 순간
        public AudioSource hammerTapSound; // 매 hit
        public AudioSource completeSound; // 모든 작업 완료
        [Tooltip("스와이프로 주두가 한 스텝 회전할 때마다 재생할 소리.")]
        public AudioSource rotateSound;   // 회전 스텝마다
        [Range(0f, 3f)]
        [Tooltip("주두 회전 효과음 볼륨(1 초과면 증폭).")]
        public float rotateVolume = 1.5f;

        [Header("Events")]
        public UnityEvent onSnapped;
        public UnityEvent onJuduFitted;
        public UnityEvent onAllJuduComplete;

        [Header("Debug")]
        public bool logTransitions = true;

        // ── Runtime State ───────────────────────────────────────
        private enum Phase { Rotating, Snapping, HammerMode, AutoDropping, Done }
        private Phase _phase = Phase.Rotating;
        private float _currentRotationSpeed; // 도/초
        private float _holdTimer;
        private bool _wasNearTarget;
        private int _hammerTapCount;
        private Vector3 _targetJuduStartLocalPos;
        private Quaternion _targetJuduStartLocalRot;
        private float _snapTargetAngleY;
        private Coroutine _activeCoroutine;
        private float _lastHammerSwingTime = -999f;
        private bool _wasHammerDown;
        private const float HammerSwingDebounce = 0.6f;
        // 스와이프 스텝 회전 상태
        private bool _swipeRotating;     // 회전 애니메이션 진행 중
        private float _swipeStepDeg = 22.5f; // 런타임 계산: 스와이프 1회 회전량 = (snapAngleStep/2)/swipesToAlign
        private int _lastSwipeCountThisRun;  // 이번 페이즈에서 인정된 스와이프 횟수(디버그 로그용)
        private float _lastSwipeTime = -999f;
        private int _lastSwipeSign;      // 직전 스와이프 방향(+1 오른쪽 / -1 왼쪽). 0이면 방향 잠금 없음.

        private void Awake()
        {
            if (leapProvider == null) leapProvider = FindAnyObjectByType<LeapProvider>();
            if (targetJudu != null)
            {
                _targetJuduStartLocalPos = targetJudu.localPosition;
                _targetJuduStartLocalRot = targetJudu.localRotation;
            }
        }

        private void OnEnable()
        {
            _phase = Phase.Rotating;
            _currentRotationSpeed = 0f;
            _holdTimer = 0f;
            _wasNearTarget = false;
            _hammerTapCount = 0;
            _wasHammerDown = false;
            _swipeRotating = false;
            _lastSwipeTime = -999f;
            _lastSwipeSign = 0;
            _lastSwipeCountThisRun = 0;
            EnsureTargetIsNotInOthers();
            SetOthersVisible(false);
            if (targetJudu != null)
            {
                if (targetJudu.parent != null)
                    targetJudu.parent.gameObject.SetActive(true);

                targetJudu.gameObject.SetActive(true);
                targetJudu.localPosition = useFittedPoseAsFinal
                    ? _targetJuduStartLocalPos + insertStartOffset
                    : _targetJuduStartLocalPos;
                // 정답은 snapAngleStep 간격 4방향(0·90·180·270 …). 시작은 그 정중앙(가장 안 맞는 위치)으로 틀어 둔다.
                float startOffsetY = useSwipeStepRotation
                    ? snapAngleStep * 0.5f                                  // 90도 간격의 절반 = 45도(어느 정답과도 안 맞는 시작)
                    : (useInitialRotationOffset ? initialRotationOffsetY : 0f);
                // 스와이프 1회 회전량 = 시작 오프셋 / 횟수 → swipesToAlign번째에 정확히 정답 도달(예: 45/2 = 22.5도)
                _swipeStepDeg = (snapAngleStep * 0.5f) / Mathf.Max(1, swipesToAlign);
                targetJudu.localRotation =
                    _targetJuduStartLocalRot * Quaternion.Euler(0f, startOffsetY, 0f);
            }
            // 처음엔 망치 토글 비활성 — 스냅 후 활성
            if (hammerToggleUI != null) hammerToggleUI.SetActive(false);
            StartCoroutine(KeepHammerToggleHiddenOnPhaseStart());
            // 나머지 주두 숨김 — 결구 완료 후 자동 낙하로 등장
        }

        private IEnumerator KeepHammerToggleHiddenOnPhaseStart()
        {
            yield return null;
            if (_phase == Phase.Rotating && hammerToggleUI != null)
                hammerToggleUI.SetActive(false);
        }

        private void OnDisable()
        {
            if (_activeCoroutine != null) { StopCoroutine(_activeCoroutine); _activeCoroutine = null; }
            // 페이즈 떠날 때 나머지 주두 복원 (실패 시에도)
            SetOthersVisible(true);
        }

        private void Update()
        {
            if (Hanok.UI.PhaseIntroController.IsIntroActive) return; // 인트로 타이틀 동안 입력 차단
            if (GuideInputGate.IsLocked)
            {
                _wasHammerDown = false;
                _holdTimer = 0f;
                return;
            }

            if (_phase == Phase.Rotating)
            {
                if (useSwipeStepRotation)
                {
                    UpdateSwipeStepRotation(); // 회전 입력만 담당
                    CheckRangeSnap();          // 스냅 판정은 매 프레임 독립적으로
                }
                else UpdateRotation();
            }
            else if (_phase == Phase.HammerMode) UpdateHammerInput();
        }

        private void LateUpdate()
        {
            if (_phase == Phase.Rotating || _phase == Phase.Snapping || _phase == Phase.HammerMode)
                EnforceTargetOnlyVisible();
        }

        // ── Phase 1: Rotation ───────────────────────────────────
        private void UpdateRotation()
        {
            if (targetJudu == null) return;

            float inputVelX = 0f;
            var hand = FindUserHand();
            if (hand != null && Mathf.Abs(hand.PalmVelocity.x) >= minXVelocity)
            {
                inputVelX = hand.PalmVelocity.x;
            }

            // 회전 속도 갱신 (입력 있으면 가속, 없으면 감쇠)
            float targetSpeed = -inputVelX * rotationSensitivity;
            targetSpeed = Mathf.Clamp(targetSpeed, -maxRotationSpeed, maxRotationSpeed);
            float lerpRate = (Mathf.Abs(inputVelX) > 0f) ? 12f : rotationDamping;
            _currentRotationSpeed = Mathf.Lerp(_currentRotationSpeed, targetSpeed, Time.deltaTime * lerpRate);

            // 적용
            float deltaAngle = _currentRotationSpeed * Time.deltaTime;
            targetJudu.Rotate(0f, deltaAngle, 0f, Space.Self);

            float currentY = targetJudu.localEulerAngles.y;
            float targetY = GetNearestValidSnapAngle(currentY);
            float diff = Mathf.Abs(Mathf.DeltaAngle(currentY, targetY));

            // near threshold 진입 hint
            bool nearNow = diff <= nearThreshold;
            if (nearNow && !_wasNearTarget)
            {
                if (hintSound != null) hintSound.Play();
            }
            _wasNearTarget = nearNow;

            // snap 조건
            if (snapTolerance > 0f && diff <= snapTolerance)
            {
                _holdTimer += Time.deltaTime;
                if (_holdTimer >= snapHoldTime)
                {
                    TriggerSnap();
                }
            }
            else
            {
                _holdTimer = 0f;
            }
        }

        // ── 회전 입력 (스와이프 스텝) ────────────────────────────
        // 손을 한 번 좌우로 스와이프할 때마다 _swipeStepDeg(= 시작오프셋/swipesToAlign)만큼 딱 끊어 회전한다.
        // 회전만 담당하고 스냅 판정은 하지 않는다(→ 스냅은 CheckRangeSnap이 매 프레임 독립 처리).
        // 손을 원위치로 되돌리는 '반대 방향' 움직임은 무시해 제자리 왕복을 막는다.
        private void UpdateSwipeStepRotation()
        {
            if (targetJudu == null || _swipeRotating) return;

            var hand = FindUserHand();
            if (hand == null) { _lastSwipeSign = 0; return; } // 손 사라지면 방향 잠금 해제

            // 마지막 스와이프 후 한참 입력이 없으면 방향 잠금 해제(다음엔 어느 방향이든 새로 시작 가능)
            if (_lastSwipeSign != 0 && Time.time - _lastSwipeTime > swipeDirectionResetTime)
                _lastSwipeSign = 0;

            if (Time.time - _lastSwipeTime < swipeCooldown) return;

            Vector3 vel = hand.PalmVelocity;
            float speedX = Mathf.Abs(vel.x);
            if (speedX < swipeMinXSpeed) return;

            float speedYZ = Mathf.Max(Mathf.Abs(vel.y), Mathf.Abs(vel.z));
            bool horizontalDominant = speedYZ < 0.01f || speedX / speedYZ >= swipeHorizontalDominance;
            if (!horizontalDominant) return;

            int sign = vel.x > 0f ? +1 : -1;                      // 손 미는 방향

            // 직전 스와이프와 반대 방향 = 손을 되돌리는 동작 → 무시 (제자리 왕복 방지)
            if (_lastSwipeSign != 0 && sign != _lastSwipeSign) return;

            float deltaDeg = -sign * _swipeStepDeg;               // 손 방향에 따라 한 스텝(±)
            _lastSwipeTime = Time.time;
            _lastSwipeSign = sign;
            if (logTransitions) Debug.Log($"[JuduPhaseController] 스와이프 {_lastSwipeCountThisRun + 1}회 sign={sign} Δ{deltaDeg:F1}° → 회전");
            _lastSwipeCountThisRun++;
            StartCoroutine(SwipeRotateStep(deltaDeg));
        }

        // 스와이프 1회 = _swipeStepDeg 만큼 부드럽게 회전(애니메이션만).
        private IEnumerator SwipeRotateStep(float deltaDeg)
        {
            _swipeRotating = true;
            _holdTimer = 0f; // 회전이 시작되면 스냅 홀드 타이머 리셋
            // 주두가 돌아가는 순간 효과음 (PlayOneShot으로 볼륨 증폭 가능)
            if (rotateSound != null && rotateSound.clip != null)
                rotateSound.PlayOneShot(rotateSound.clip, rotateVolume);
            Quaternion fromRot = targetJudu.localRotation;
            Quaternion toRot = fromRot * Quaternion.Euler(0f, deltaDeg, 0f);

            float dur = Mathf.Max(0.01f, swipeRotateDuration);
            float e = 0f;
            while (e < dur)
            {
                e += Time.deltaTime;
                float t = Mathf.Clamp01(e / dur);
                float et = 1f - (1f - t) * (1f - t); // ease-out
                targetJudu.localRotation = Quaternion.Slerp(fromRot, toRot, et);
                yield return null;
            }
            targetJudu.localRotation = toRot;
            _swipeRotating = false;
            if (logTransitions)
            {
                float cy = targetJudu.localEulerAngles.y;
                Debug.Log($"[JuduPhaseController] 회전완료 currentY={cy:F1}° (가까운 정답 {GetNearestValidSnapAngle(cy):F1}°, diff {Mathf.Abs(Mathf.DeltaAngle(cy, GetNearestValidSnapAngle(cy))):F1}°)");
            }
        }

        // ── 스냅 판정 (회전과 독립, 매 프레임) ────────────────────
        // 현재 각도가 90도 간격 4방향(0·90·180·270) 중 '가장 가까운 정답' ±snapTolerance 범위에
        // 들어와 snapHoldTime 동안 머물면 스냅 → 다음 단계. 네 방향 중 아무 하나라도 맞으면 정답.
        private void CheckRangeSnap()
        {
            if (_phase != Phase.Rotating || targetJudu == null) return;
            if (_swipeRotating) { _holdTimer = 0f; return; } // 회전 애니메이션 중엔 판정 보류

            float currentY = targetJudu.localEulerAngles.y;
            float targetY = GetNearestValidSnapAngle(currentY); // 4방향 중 가장 가까운 정답
            float diff = Mathf.Abs(Mathf.DeltaAngle(currentY, targetY));

            bool nearNow = diff <= nearThreshold;
            if (nearNow && !_wasNearTarget && hintSound != null) hintSound.Play();
            _wasNearTarget = nearNow;

            if (diff <= Mathf.Max(1f, snapTolerance))
            {
                _holdTimer += Time.deltaTime;
                if (_holdTimer >= snapHoldTime)
                {
                    if (logTransitions) Debug.Log($"[JuduPhaseController] 스냅 범위 진입 diff={diff:F1}° ≤ {Mathf.Max(1f, snapTolerance):F1}° (hold {snapHoldTime:F2}s) → 스냅!");
                    TriggerSnap();
                }
            }
            else
            {
                _holdTimer = 0f;
            }
        }

        private float NormalizeAngle(float a)
        {
            a = a % 360f;
            if (a < 0f) a += 360f;
            return a;
        }

        private float GetNearestValidSnapAngle(float currentY)
        {
            if (!useQuarterTurnSnap)
                return NormalizeAngle(targetAngleY);

            float step = Mathf.Max(1f, Mathf.Abs(snapAngleStep));
            return Mathf.Round(currentY / step) * step;
        }

        private Hand FindUserHand()
        {
            if (GuideInputGate.IsLocked) return null;

            var frame = leapProvider != null ? leapProvider.CurrentFrame : null;
            if (frame == null || frame.Hands == null) return null;
            Hand best = null;
            float bestScore = float.PositiveInfinity;
            foreach (var h in frame.Hands)
            {
                bool match = userHand switch
                {
                    HandSide.Left => h.IsLeft,
                    HandSide.Right => !h.IsLeft,
                    _ => true
                };
                if (!match) continue;
                if (requireHandNear && targetJudu != null)
                {
                    float d = Vector3.Distance(h.PalmPosition, targetJudu.position);
                    if (d > handProximityRadius) continue;
                    if (d < bestScore) { bestScore = d; best = h; }
                }
                else
                {
                    best = h; break;
                }
            }
            return best;
        }

        // ── Phase 2: Snap ───────────────────────────────────────
        private void TriggerSnap()
        {
            if (_phase != Phase.Rotating) return;
            _phase = Phase.Snapping;
            _snapTargetAngleY = GetNearestValidSnapAngle(targetJudu.localEulerAngles.y);
            if (logTransitions) Debug.Log("[JuduPhaseController] ★ 회전 일치 — 스냅!");
            if (_activeCoroutine != null) StopCoroutine(_activeCoroutine);
            _activeCoroutine = StartCoroutine(SnapRoutine());
        }

        private IEnumerator SnapRoutine()
        {
            Quaternion fromRot = targetJudu.localRotation;
            Vector3 fromEuler = fromRot.eulerAngles;
            Vector3 toEuler = new Vector3(fromEuler.x, _snapTargetAngleY, fromEuler.z);
            Quaternion toRot = Quaternion.Euler(toEuler);

            float e = 0f;
            while (e < snapDuration)
            {
                e += Time.deltaTime;
                float t = Mathf.Clamp01(e / snapDuration);
                float et = 1f - (1f - t) * (1f - t);
                targetJudu.localRotation = Quaternion.Slerp(fromRot, toRot, et);
                yield return null;
            }
            targetJudu.localRotation = toRot;

            PlaySnapCompleteSound();
            onSnapped?.Invoke();

            if (skipHammerMode)
            {
                // 망치 단계 생략 — 바로 자동 끼움
                if (logTransitions) Debug.Log("[JuduPhaseController] skipHammerMode=ON → 자동 끼움 진행");
                yield return AutoFitRoutine();
            }
            else
            {
                if (hammerToggleDelayAfterSnap > 0f)
                    yield return new WaitForSeconds(hammerToggleDelayAfterSnap);
                EnterHammerMode();
            }
        }

        private IEnumerator AutoFitRoutine()
        {
            // 시작 위치(insertStartOffset 적용 상태) → 원래 localPos로 부드럽게 하강
            if (targetJudu != null && useFittedPoseAsFinal)
            {
                Vector3 from = targetJudu.localPosition;
                Vector3 to = _targetJuduStartLocalPos;
                float e = 0f;
                while (e < autoInsertDuration)
                {
                    e += Time.deltaTime;
                    float u = Mathf.Clamp01(e / autoInsertDuration);
                    float eu = 1f - (1f - u) * (1f - u);
                    targetJudu.localPosition = Vector3.Lerp(from, to, eu);
                    yield return null;
                }
                targetJudu.localPosition = to;
            }

            if (hammerTapSound != null) hammerTapSound.Play();

            _phase = Phase.AutoDropping;
            if (logTransitions) Debug.Log("[JuduPhaseController] ★ 주두 자동 끼움 완료");
            onJuduFitted?.Invoke();
            yield return AutoDropRoutine();
        }

        private void PlaySnapCompleteSound()
        {
            if (snapSound != null)
            {
                snapSound.Play();
                return;
            }

            if (completeSound != null)
                completeSound.Play();
        }

        // ── Phase 3: Hammer Mode ─────────────────────────────────
        private void EnterHammerMode()
        {
            _phase = Phase.HammerMode;
            _hammerTapCount = 0;
            if (logTransitions) Debug.Log("[JuduPhaseController] 망치 모드 진입");
            if (hammerToggleUI != null) hammerToggleUI.SetActive(true);
            // HammerModeController에 옵션 — 가드 풀어주기
            if (hammerModeController != null) hammerModeController.SetCanToggle(true);
        }

        /// <summary>
        /// 외부에서 호출 — 사용자가 망치질 한 번 했을 때.
        /// HammerStrikeDetector 등에서 UnityEvent로 연결하거나 이 메서드 직접 호출.
        /// </summary>
        public void OnHammerTap()
        {
            if (_phase != Phase.HammerMode) return;
            if (hammerModeController != null && !hammerModeController.IsHammerMode) return;
            if (Time.time - _lastHammerSwingTime < HammerSwingDebounce) return;
            _lastHammerSwingTime = Time.time;

            _hammerTapCount++;
            if (logTransitions) Debug.Log($"[JuduPhaseController] 망치 hit {_hammerTapCount}/{requiredHammerTaps}");
            if (hammerTapSound != null) hammerTapSound.Play();

            // 주두 살짝 내려감
            if (_activeCoroutine != null) StopCoroutine(_activeCoroutine);
            _activeCoroutine = StartCoroutine(InsertStep());

            if (_hammerTapCount >= requiredHammerTaps)
            {
                _phase = Phase.AutoDropping;
                if (logTransitions) Debug.Log("[JuduPhaseController] ★ 주두 끼움 완료");
                onJuduFitted?.Invoke();
                StartCoroutine(AutoDropRoutine());
            }
        }

        private void UpdateHammerInput()
        {
            if (hammerModeController != null && !hammerModeController.IsHammerMode)
            {
                _wasHammerDown = false;
                return;
            }

            var hand = FindUserHand();
            if (hand == null)
            {
                _wasHammerDown = false;
                return;
            }

            bool hammerDown = hand.PalmVelocity.y < -hammerStrikeVelocity;
            if (hammerDown && !_wasHammerDown)
                OnHammerTap();

            _wasHammerDown = hammerDown;
        }

        private IEnumerator InsertStep()
        {
            if (targetJudu == null) yield break;
            Vector3 from = targetJudu.localPosition;
            Vector3 to;
            if (useFittedPoseAsFinal)
            {
                float progress = Mathf.Clamp01(_hammerTapCount / (float)Mathf.Max(1, requiredHammerTaps));
                to = _targetJuduStartLocalPos + Vector3.LerpUnclamped(insertStartOffset, Vector3.zero, progress);
            }
            else
            {
                Vector3 step = totalInsertOffset / Mathf.Max(1, requiredHammerTaps);
                to = from + step;
            }

            float e = 0f;
            while (e < perTapInsertDuration)
            {
                e += Time.deltaTime;
                float t = Mathf.Clamp01(e / perTapInsertDuration);
                float et = 1f - (1f - t) * (1f - t);
                targetJudu.localPosition = Vector3.Lerp(from, to, et);
                yield return null;
            }
            targetJudu.localPosition = to;
        }

        // ── Phase 4: Auto Drop ───────────────────────────────────
        private IEnumerator AutoDropRoutine()
        {
            // 망치 토글 비활성
            if (hammerToggleUI != null) hammerToggleUI.SetActive(false);

            if (otherJudus == null || otherJudus.Length == 0)
            {
                FinishAll();
                yield break;
            }

            // 각 주두를 활성화하고 시작 높이로 올림
            var data = new (Transform t, Vector3 finalPos)[otherJudus.Length];
            for (int i = 0; i < otherJudus.Length; i++)
            {
                var go = otherJudus[i];
                if (go == null) continue;
                go.SetActive(true);
                var tr = go.transform;
                Vector3 finalPos = tr.localPosition;
                tr.localPosition = finalPos + Vector3.up * dropStartHeight;
                data[i] = (tr, finalPos);
            }

            // 순차 낙하
            for (int i = 0; i < data.Length; i++)
            {
                if (data[i].t == null) continue;
                StartCoroutine(DropOne(data[i].t, data[i].finalPos));
                if (dropStagger > 0f) yield return new WaitForSeconds(dropStagger);
            }

            yield return new WaitForSeconds(perPieceDropDuration + 0.2f);
            FinishAll();
        }

        private IEnumerator DropOne(Transform t, Vector3 finalPos)
        {
            Vector3 from = t.localPosition;
            float e = 0f;
            while (e < perPieceDropDuration)
            {
                e += Time.deltaTime;
                float pct = Mathf.Clamp01(e / perPieceDropDuration);
                // ease-in (가속하며 떨어짐)
                float et = pct * pct;
                t.localPosition = Vector3.Lerp(from, finalPos, et);
                yield return null;
            }
            t.localPosition = finalPos;
        }

        private void FinishAll()
        {
            _phase = Phase.Done;
            if (completeSound != null) completeSound.Play();
            onAllJuduComplete?.Invoke();
            if (logTransitions) Debug.Log("[JuduPhaseController] ★★ 주두 페이즈 종료");
        }

        // ── Helpers ──────────────────────────────────────────────
        private void SetOthersVisible(bool visible)
        {
            if (otherJudus == null) return;
            GameObject targetGo = targetJudu != null ? targetJudu.gameObject : null;
            for (int i = 0; i < otherJudus.Length; i++)
            {
                var go = otherJudus[i];
                if (go == null || go == targetGo) continue;
                if (go != null && go.activeSelf != visible) go.SetActive(visible);
            }
        }

        private void EnforceTargetOnlyVisible()
        {
            EnsureTargetIsNotInOthers();

            if (targetJudu != null)
            {
                if (targetJudu.parent != null && !targetJudu.parent.gameObject.activeSelf)
                    targetJudu.parent.gameObject.SetActive(true);

                if (!targetJudu.gameObject.activeSelf)
                    targetJudu.gameObject.SetActive(true);
            }

            SetOthersVisible(false);
        }

        private void EnsureTargetIsNotInOthers()
        {
            if (targetJudu == null || otherJudus == null || otherJudus.Length == 0) return;

            GameObject targetGo = targetJudu.gameObject;
            bool hasTargetInOthers = false;
            for (int i = 0; i < otherJudus.Length; i++)
            {
                if (otherJudus[i] == targetGo)
                {
                    hasTargetInOthers = true;
                    break;
                }
            }

            if (!hasTargetInOthers) return;

            var filtered = new List<GameObject>(otherJudus.Length);
            for (int i = 0; i < otherJudus.Length; i++)
            {
                var go = otherJudus[i];
                if (go != null && go != targetGo)
                    filtered.Add(go);
            }
            otherJudus = filtered.ToArray();
        }
    }
}
