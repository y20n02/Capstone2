using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Phase 0 (Intro) UI 전담 컨트롤러.
/// IntroHandDetectTrigger의 Progress(0~1) 값을 읽어 원 채우기 피드백을 구동한다.
///
/// 상태 흐름:
///   Idle     → 대기 화면 표시, 링 숨김
///   Scanning → 링 등장, fillAmount = Progress
///   Complete → 링 초록 점등 → 페이드 아웃 → Phase 자동 전환
/// </summary>
public class IntroUIController : MonoBehaviour
{
    // ── 참조 ──────────────────────────────────────────────
    [Header("손 인식 트리거")]
    public IntroHandDetectTrigger handTrigger;

    [Header("대기 화면")]
    [Tooltip("손 감지 전 보여줄 루트 오브젝트 (배경 이미지 포함)")]
    public GameObject idleScreen;

    [Header("원 채우기 UI")]
    [Tooltip("링 그룹 루트 (스캔 중에만 표시)")]
    public GameObject ringGroup;
    [Tooltip("링 배경 이미지 (항상 표시)")]
    public Image ringBgImage;
    [Tooltip("채우기 이미지 — Image Type: Filled / Fill Method: Radial360 설정 필요")]
    public Image ringFillImage;

    [Header("안내 텍스트")]
    public TextMeshProUGUI guideText;
    [Tooltip("대기 중 텍스트")]
    public string idleMessage    = "손을 립모션 위에 올려주세요";
    [Tooltip("스캔 중 텍스트")]
    public string scanningMessage = "잠시 유지해주세요...";
    [Tooltip("완료 텍스트")]
    public string completeMessage = "인식 완료!";

    [Header("색상")]
    public Color ringIdleColor    = new Color(1f, 1f, 1f, 0.25f);
    public Color ringScanColor    = new Color(1f, 1f, 1f, 1f);
    public Color ringCompleteColor= new Color(0.3f, 1f, 0.4f, 1f);

    [Header("완료 연출")]
    [Tooltip("완료 후 페이드 아웃까지 대기 시간 (초)")]
    public float completePauseDuration = 0.6f;
    [Tooltip("페이드 아웃 지속 시간 (초)")]
    public float fadeDuration = 0.5f;

    [Header("페이드 패널 (선택)")]
    [Tooltip("전체 화면 검정 패널 — 페이드 아웃용, 없으면 생략")]
    public Image fadePanel;

    // ── 내부 상태 ──────────────────────────────────────────
    private enum UIState { Idle, Scanning, Complete }
    private UIState state = UIState.Idle;
    private Coroutine completeRoutine;

    // ─────────────────────────────────────────────────────
    void OnEnable()
    {
        SetState(UIState.Idle);

        // 트리거 이벤트 연결
        if (handTrigger != null)
        {
            handTrigger.onScanStart.AddListener(OnScanStart);
            handTrigger.onScanReset.AddListener(OnScanReset);
            handTrigger.onScanComplete.AddListener(OnScanComplete);
        }
    }

    void OnDisable()
    {
        if (handTrigger != null)
        {
            handTrigger.onScanStart.RemoveListener(OnScanStart);
            handTrigger.onScanReset.RemoveListener(OnScanReset);
            handTrigger.onScanComplete.RemoveListener(OnScanComplete);
        }
    }

    void Update()
    {
        if (state == UIState.Scanning && handTrigger != null)
        {
            // 매 프레임 fillAmount 갱신
            if (ringFillImage != null)
                ringFillImage.fillAmount = handTrigger.Progress;
        }
    }

    // ── 이벤트 콜백 ────────────────────────────────────────
    void OnScanStart()
    {
        if (state == UIState.Complete) return;
        SetState(UIState.Scanning);
    }

    void OnScanReset()
    {
        if (state == UIState.Complete) return;
        SetState(UIState.Idle);
    }

    void OnScanComplete()
    {
        if (completeRoutine != null) StopCoroutine(completeRoutine);
        completeRoutine = StartCoroutine(CompleteSequence());
    }

    // ── 상태 전환 ──────────────────────────────────────────
    void SetState(UIState next)
    {
        state = next;

        switch (state)
        {
            case UIState.Idle:
                SetActive(idleScreen, true);
                SetActive(ringGroup, true);

                if (ringFillImage  != null) ringFillImage.fillAmount  = 0f;
                if (ringFillImage  != null) ringFillImage.color        = ringIdleColor;
                if (ringBgImage    != null) ringBgImage.color          = ringIdleColor;
                SetGuide(idleMessage);
                break;

            case UIState.Scanning:
                SetActive(idleScreen, true);
                SetActive(ringGroup, true);

                if (ringFillImage  != null) ringFillImage.color = ringScanColor;
                if (ringBgImage    != null) ringBgImage.color   = new Color(1f, 1f, 1f, 0.15f);
                SetGuide(scanningMessage);
                break;

            case UIState.Complete:
                if (ringFillImage  != null) { ringFillImage.fillAmount = 1f; ringFillImage.color = ringCompleteColor; }
                if (ringBgImage    != null) ringBgImage.color = ringCompleteColor;
                SetGuide(completeMessage);
                break;
        }
    }

    // ── 완료 연출 코루틴 ───────────────────────────────────
    IEnumerator CompleteSequence()
    {
        SetState(UIState.Complete);

        // 완료 상태 잠깐 유지
        yield return new WaitForSeconds(completePauseDuration);

        // 페이드 패널이 있으면 페이드 아웃
        if (fadePanel != null)
        {
            fadePanel.gameObject.SetActive(true);
            float t = 0f;
            Color c = fadePanel.color;
            c.a = 0f;
            fadePanel.color = c;

            while (t < fadeDuration)
            {
                t += Time.deltaTime;
                c.a = Mathf.Clamp01(t / fadeDuration);
                fadePanel.color = c;
                yield return null;
            }
        }

        completeRoutine = null;
        // ScenarioManager.AdvancePhase()는 IntroHandDetectTrigger에서 자동 호출됨
    }

    // ── 유틸 ───────────────────────────────────────────────
    void SetActive(GameObject go, bool active)
    {
        if (go != null) go.SetActive(active);
    }

    void SetGuide(string msg)
    {
        if (guideText != null) guideText.text = msg;
    }
}
