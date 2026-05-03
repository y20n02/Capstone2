using UnityEngine;
using UnityEngine.Events;
using Leap;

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

    [Tooltip("완료 시 자동으로 AdvancePhase 호출 (false면 외부 스크립트가 처리)")]
    public bool autoAdvancePhase = false;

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
        if (completed || leapProvider == null) return;

        bool handPresent = leapProvider.CurrentFrame != null
                           && leapProvider.CurrentFrame.Hands.Count > 0;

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

                if (autoAdvancePhase)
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

    // 진행 상황 (0~1) — 프로그레스 바 UI 등에서 참조 가능
    public float Progress => Mathf.Clamp01(elapsed / scanDuration);
    public bool IsScanning => scanning;
}
