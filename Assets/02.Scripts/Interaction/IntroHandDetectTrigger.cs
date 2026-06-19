using UnityEngine;
using UnityEngine.Events;
using Leap;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Phase 1 (인트로) 전용 트리거.
/// Leap Motion에 손이 감지되면 진행도를 채우고(정방향 build), 손을 떼면
/// (rewindOnHandLost가 켜져 있을 때) 진행도를 0을 향해 거꾸로 감는다(역재생).
/// scanDuration 동안 손을 유지해 진행도가 가득 차면 onScanComplete →
/// ScenarioManager.AdvancePhase() 로 다음 단계로 넘어간다.
///
/// 사용법:
///   1. Phase 1의 activateOnEnter 오브젝트(예: 인트로 가이드 루트)에 붙이기
///   2. scanDuration 에 원하는 시간 입력 (기본 5초)
///   3. onScanStart / onScanReset / onScanComplete 에 연출 on/off 연결 가능
///   4. 손을 떼면 거꾸로 재생(해제)시키려면 rewindOnHandLost 체크
/// </summary>
public class IntroHandDetectTrigger : MonoBehaviour
{
    [Header("스캔 시간 (초)")]
    public float scanDuration = 5f;

    [Header("손 떼면 거꾸로 감기 (역재생)")]
    [Tooltip("켜면: 손을 떼도 즉시 리셋되지 않고 진행도가 0을 향해 거꾸로 감긴다(역재생). " +
             "다시 손을 올리면 그 지점부터 이어서 진행하고, 0에 도달하면 onScanReset 호출(idle 복귀). " +
             "끄면 아래 '손 놓치면 리셋' 동작을 따른다.")]
    public bool rewindOnHandLost = false;

    [Tooltip("되감기 속도 배수. 1 = 쌓을 때와 같은 속도로 역재생, 2 = 2배 빠르게 해제. rewindOnHandLost가 켜져 있을 때만 적용.")]
    public float rewindSpeedMultiplier = 1f;

    [Tooltip("손이 중간에 사라지면 타이머 리셋. (rewindOnHandLost가 꺼져 있을 때만 적용)")]
    public bool resetOnHandLost = true;

    [Tooltip("스캔 완료 시 자동으로 AdvancePhase 호출. onScanComplete 리스너(예: HanokStackController)가 완료 연출 후 직접 진행하는 경우 false로 두면, 즉시 넘어가 완료 UI를 건너뛰는 문제를 막는다.")]
    public bool autoAdvanceOnComplete = true;

    [Header("마우스 시뮬레이션 (립모션 없이 테스트)")]
    [Tooltip("립모션 손이 없을 때, 마우스 왼쪽 버튼을 누르고 있으면 '손 있음'으로 간주한다. 누르고 있는 동안 스캔 진행 → scanDuration 만큼 유지하면 완료. 버튼을 떼면 손을 뗀 것으로 간주(역재생).")]
    public bool mouseFallback = true;

    [Header("스캔 사운드")]
    [Tooltip("스캔 중 재생할 효과음 AudioSource(스캐닝). 스캔 시작 시 루프 재생, 완료/리셋 시 정지.")]
    public AudioSource scanSound;
    [Tooltip("스캔 효과음 클립(스캐닝).")]
    public AudioClip scanClip;
    [Range(0f, 1f)]
    [Tooltip("스캔 효과음 볼륨(루프 재생이라 최대 1).")]
    public float scanVolume = 1f;

    [Header("이벤트")]
    [Tooltip("손이 처음 감지되어 스캔이 시작될 때 1회 호출 (스캔 이펙트 ON)")]
    public UnityEvent onScanStart;

    [Tooltip("스캔이 완전히 리셋될 때 호출 (손 놓침 또는 역재생이 0에 도달 — 이펙트 OFF / idle 복귀)")]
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
                StartScanSound(); // 손 인식 → 스캔 시작, '스캐닝' 효과음 루프
                onScanStart?.Invoke();
            }

            // 손이 있으면 진행도를 채운다 (정방향 build)
            elapsed += Time.deltaTime;

            if (elapsed >= scanDuration)
            {
                elapsed = scanDuration;
                completed = true;
                StopScanSound(); // 스캔 완료 → 효과음 정지
                onScanComplete?.Invoke();

                // 완료 연출을 담당하는 리스너(HanokStackController 등)가 있으면 autoAdvanceOnComplete=false로 두고,
                // 그쪽이 완료 표시 후 직접 AdvancePhase 한다. 여기서 즉시 넘기면 완료 UI를 건너뜀.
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
            if (!scanning) return;

            if (rewindOnHandLost)
            {
                // 손을 떼면 즉시 리셋하지 않고 진행도를 0을 향해 거꾸로 감는다 (역재생).
                // scanning 은 유지되므로, 다시 손을 올리면 그 지점부터 이어서 build 된다.
                elapsed -= Time.deltaTime * Mathf.Max(0.01f, rewindSpeedMultiplier);

                if (elapsed <= 0f)
                {
                    elapsed = 0f;
                    scanning = false;
                    StopScanSound(); // 역재생이 0에 도달 → 효과음 정지
                    onScanReset?.Invoke();   // 완전히 되감겨 idle로 복귀
                }
            }
            else if (resetOnHandLost)
            {
                // 기존 동작: 손을 놓치면 즉시 리셋
                scanning = false;
                elapsed = 0f;
                StopScanSound(); // 손 놓침 → 효과음 정지
                onScanReset?.Invoke();
            }
            // rewind / reset 둘 다 꺼져 있으면 현재 진행도에서 일시정지 (scanning 유지)
        }
    }

    void StartScanSound()
    {
        if (scanSound == null) return;
        if (scanClip != null) scanSound.clip = scanClip;
        scanSound.loop = true;
        scanSound.volume = scanVolume;
        if (!scanSound.isPlaying) scanSound.Play();
    }

    void StopScanSound()
    {
        if (scanSound != null && scanSound.isPlaying) scanSound.Stop();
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
