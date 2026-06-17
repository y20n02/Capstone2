using UnityEngine;
using UnityEngine.Events;
using Leap;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Phase 1 (인트로) 전용 트리거.
/// Leap Motion에 손이 감지되면 N초 카운트, 종료 시 ScenarioManager.AdvancePhase() 호출.
///
/// 사용법:
///   1. Phase 1의 activateOnEnter 오브젝트(예: 인트로 가이드 루트)에 붙이기
///   2. scanDuration 에 원하는 시간 입력 (기본 5초)
///   3. onScanStart / onScanComplete 에 스캔 이펙트 on/off 연결 가능
/// </summary>
public class IntroHandDetectTrigger : MonoBehaviour
{
    [Header("스캔 시간 (초)")]
    public float scanDuration = 5f;

    [Tooltip("손이 중간에 사라지면 타이머 리셋")]
    public bool resetOnHandLost = true;

    [Tooltip("스캔 완료 시 자동으로 AdvancePhase 호출. onScanComplete 리스너(예: HanokStackController)가 완료 연출 후 직접 진행하는 경우 false로 두면, 즉시 넘어가 완료 UI를 건너뛰는 문제를 막는다.")]
    public bool autoAdvanceOnComplete = true;

    [Header("마우스 시뮬레이션 (립모션 없이 테스트)")]
    [Tooltip("립모션 손이 없을 때, 마우스 왼쪽 버튼을 누르고 있으면 '손 있음'으로 간주한다. 누르고 있는 동안 스캔 진행 → scanDuration 만큼 유지하면 완료.")]
    public bool mouseFallback = true;

    [Header("이벤트")]
    [Tooltip("손이 처음 감지되어 스캔이 시작될 때 1회 호출 (스캔 이펙트 ON)")]
    public UnityEvent onScanStart;

    [Tooltip("스캔이 리셋될 때 호출 (손 놓쳤을 때 — 이펙트 OFF)")]
    public UnityEvent onScanReset;

    [Tooltip("스캔 완료 시 호출 (보통 비워둬도 됨 — AdvancePhase는 자동 호출)")]
    public UnityEvent onScanComplete;

    private LeapProvider leapProvider;
    private float elapsed = 0f;
    private bool scanning = false;
    private bool completed = false;

    void OnEnable()
    {
        // Phase 재진입 대비 리셋
        elapsed = 0f;
        scanning = false;
        completed = false;
    }

    void Start()
    {
        leapProvider = FindObjectOfType<LeapProvider>();
        if (leapProvider == null)
            Debug.LogWarning("[IntroHandDetectTrigger] LeapProvider를 찾지 못했습니다.");
    }

    void Update()
    {
        if (completed) return;
        if (GuideInputGate.IsLocked)
        {
            if (scanning && resetOnHandLost)
            {
                scanning = false;
                elapsed = 0f;
                onScanReset?.Invoke();
            }
            return;
        }

        bool leapHand = leapProvider != null
                        && leapProvider.CurrentFrame != null
                        && leapProvider.CurrentFrame.Hands.Count > 0;

        // 립모션 손이 없으면 마우스 좌클릭 홀드로 대체 (시연/테스트용)
        bool handPresent = leapHand || (mouseFallback && IsMouseHeld());

        if (handPresent)
        {
            if (!scanning)
            {
                scanning = true;
                elapsed = 0f;
                onScanStart?.Invoke();
            }

            elapsed += Time.deltaTime;

            if (elapsed >= scanDuration)
            {
                completed = true;
                onScanComplete?.Invoke();

                // 완료 연출을 담당하는 리스너(HanokStackController 등)가 있으면 autoAdvanceOnComplete=false로 두고,
                // 그쪽이 'Complete!' 표시 후 직접 AdvancePhase 한다. 여기서 즉시 넘기면 완료 UI를 건너뜀.
                if (autoAdvanceOnComplete)
                {
                    if (ScenarioManager.Instance != null)
                        ScenarioManager.Instance.AdvancePhase();
                    else
                        Debug.LogWarning("[IntroHandDetectTrigger] ScenarioManager.Instance 없음");
                }
            }
        }
        else
        {
            if (scanning && resetOnHandLost)
            {
                scanning = false;
                elapsed = 0f;
                onScanReset?.Invoke();
            }
        }
    }

    // 마우스 왼쪽 버튼 홀드 여부 (Old/New Input System 모두 대응)
    bool IsMouseHeld()
    {
#if ENABLE_INPUT_SYSTEM
        if (Mouse.current != null) return Mouse.current.leftButton.isPressed;
#endif
        return Input.GetMouseButton(0);
    }

    // 진행 상황 (0~1) — 프로그레스 바 UI 등에서 참조 가능
    public float Progress => Mathf.Clamp01(elapsed / scanDuration);
    public bool IsScanning => scanning;
}
