using UnityEngine;
using UnityEngine.UI;
using Leap;

/// <summary>
/// 화면 하단에 현재 수행해야 할 제스처 가이드를 표시합니다.
/// Canvas (Screen Space - Overlay) 하위에 배치하세요.
/// </summary>
public class GestureGuideUI : MonoBehaviour
{
    [Header("UI 요소 연결")]
    [Tooltip("제스처 이름 텍스트 (예: '망치질')")]
    public Text gestureTitleText;

    [Tooltip("상세 설명 텍스트")]
    public Text gestureDescText;

    [Tooltip("진행 상태 텍스트 (예: '1 / 3 완료')")]
    public Text progressText;

    [Tooltip("가이드 패널 전체 (숨기고 싶을 때 사용)")]
    public GameObject guidePanel;

    [Header("Leap Motion")]
    public LeapServiceProvider leapProvider;

    [Header("손 미감지 시 안내")]
    [Tooltip("손이 인식되지 않을 때 표시할 텍스트")]
    public Text handStatusText;

    // ── 가이드 단계 정의 ──────────────────────────────────────────
    private static readonly string[] Titles = new[]
    {
        "손을 화면 앞으로 가져오세요",
        "기둥 위에 손을 올려주세요",
        "위에서 아래로 빠르게 내려치세요 (망치질)"
    };

    private static readonly string[] Descriptions = new[]
    {
        "Leap Motion이 손을 인식하면 자동으로 다음 단계로 넘어갑니다.",
        "노란 원이 표시된 기둥 위 약 20cm 위치에 손을 위치시키세요.",
        "손바닥을 아래로 향하게 하고, 빠르게 내리치면\n기둥머리(한옥결합부)가 스냅됩니다."
    };
    // ──────────────────────────────────────────────────────────────

    private int _currentStep = 0;
    private int _completedPillars = 0;
    private int _totalPillars = 1; // 기둥 개수에 맞게 외부에서 설정 가능

    void Awake()
    {
        if (leapProvider == null)
            leapProvider = FindAnyObjectByType<LeapServiceProvider>();
    }

    void Start()
    {
        ShowStep(0);
    }

    void Update()
    {
        UpdateHandStatus();
    }

    private void UpdateHandStatus()
    {
        if (handStatusText == null || leapProvider == null) return;

        Frame frame = leapProvider.CurrentFrame;
        bool handsVisible = frame != null && frame.Hands.Count > 0;

        handStatusText.text = handsVisible
            ? $"✋ 손 인식 중 ({frame.Hands.Count}개)"
            : "⚠ 손이 인식되지 않습니다";

        handStatusText.color = handsVisible ? Color.green : Color.yellow;

        // 손이 인식되면 Step 0 → Step 1 자동 진행
        if (_currentStep == 0 && handsVisible)
            ShowStep(1);
    }

    /// <summary>망치질 성공 시 PillarCapPlacer에서 호출</summary>
    public void OnPillarCapPlaced()
    {
        _completedPillars++;
        UpdateProgress();

        if (_completedPillars >= _totalPillars)
        {
            ShowCompletionMessage();
        }
    }

    public void ShowStep(int stepIndex)
    {
        if (stepIndex < 0 || stepIndex >= Titles.Length) return;
        _currentStep = stepIndex;

        if (gestureTitleText != null) gestureTitleText.text = Titles[stepIndex];
        if (gestureDescText != null)  gestureDescText.text  = Descriptions[stepIndex];

        UpdateProgress();
    }

    /// <summary>다음 단계로 이동 (버튼 등에서 호출 가능)</summary>
    public void NextStep()
    {
        ShowStep(_currentStep + 1);
    }

    public void SetTotalPillars(int count)
    {
        _totalPillars = count;
        UpdateProgress();
    }

    private void UpdateProgress()
    {
        if (progressText == null) return;
        progressText.text = $"기둥 고정: {_completedPillars} / {_totalPillars}";
    }

    private void ShowCompletionMessage()
    {
        if (gestureTitleText != null) gestureTitleText.text = "완성!";
        if (gestureDescText != null)
            gestureDescText.text = "모든 기둥에 기둥머리가 고정되었습니다.\n건축 시뮬레이션을 감상하세요.";
    }

    public void ToggleGuidePanel()
    {
        if (guidePanel != null)
            guidePanel.SetActive(!guidePanel.activeSelf);
    }
}
