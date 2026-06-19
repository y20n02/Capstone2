using UnityEngine;
using UnityEngine.UI;
using Leap;

/// <summary>
/// ?붾㈃ ?섎떒???꾩옱 ?섑뻾?댁빞 ???쒖뒪泥?媛?대뱶瑜??쒖떆?⑸땲??
/// Canvas (Screen Space - Overlay) ?섏쐞??諛곗튂?섏꽭??
/// </summary>
public class GestureGuideUI : MonoBehaviour
{
    [Header("UI ?붿냼 ?곌껐")]
    [Tooltip("?쒖뒪泥??대쫫 ?띿뒪??(?? '留앹튂吏?)")]
    public Text gestureTitleText;

    [Tooltip("Inspector field.")]
    public Text gestureDescText;

    [Tooltip("吏꾪뻾 ?곹깭 ?띿뒪??(?? '1 / 3 ?꾨즺')")]
    public Text progressText;

    [Tooltip("媛?대뱶 ?⑤꼸 ?꾩껜 (?④린怨??띠쓣 ???ъ슜)")]
    public GameObject guidePanel;

    [Header("Leap Motion")]
    public LeapServiceProvider leapProvider;

    [Header("??誘멸컧吏 ???덈궡")]
    [Tooltip("Inspector field.")]
    public Text handStatusText;

    // ?? 媛?대뱶 ?④퀎 ?뺤쓽 ??????????????????????????????????????????
    private static readonly string[] Titles = new[]
    {
        "?먯쓣 ?붾㈃ ?욎쑝濡?媛?몄삤?몄슂",
        "Place the cap on top of the pillar.",
        "?꾩뿉???꾨옒濡?鍮좊Ⅴ寃??대젮移섏꽭??(留앹튂吏?"
    };

    private static readonly string[] Descriptions = new[]
    {
        "Leap Motion???먯쓣 ?몄떇?섎㈃ ?먮룞?쇰줈 ?ㅼ쓬 ?④퀎濡??섏뼱媛묐땲??",
        "?몃? ?먯씠 ?쒖떆??湲곕뫁 ????20cm ?꾩튂???먯쓣 ?꾩튂?쒗궎?몄슂.",
        "?먮컮?μ쓣 ?꾨옒濡??ν븯寃??섍퀬, 鍮좊Ⅴ寃??대━移섎㈃\n湲곕뫁癒몃━(?쒖삦寃고빀遺)媛 ?ㅻ깄?⑸땲??"
    };
    // ??????????????????????????????????????????????????????????????

    private int _currentStep = 0;
    private int _completedPillars = 0;
    private int _totalPillars = 1; // 湲곕뫁 媛쒖닔??留욊쾶 ?몃??먯꽌 ?ㅼ젙 媛??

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
        if (GuideInputGate.IsLocked)
        {
            handStatusText.text = "손이 인식되지 않습니다";
            handStatusText.color = Color.yellow;
            return;
        }

        Frame frame = leapProvider.CurrentFrame;
        bool handsVisible = frame != null && frame.Hands.Count > 0;

        handStatusText.text = handsVisible
            ? $"?????몄떇 以?({frame.Hands.Count}媛?"
            : "???먯씠 ?몄떇?섏? ?딆뒿?덈떎";

        handStatusText.color = handsVisible ? Color.green : Color.yellow;

        // ?먯씠 ?몄떇?섎㈃ Step 0 ??Step 1 ?먮룞 吏꾪뻾
        if (_currentStep == 0 && handsVisible)
            ShowStep(1);
    }

    /// <summary>留앹튂吏??깃났 ??PillarCapPlacer?먯꽌 ?몄텧</summary>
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

    /// <summary>?ㅼ쓬 ?④퀎濡??대룞 (踰꾪듉 ?깆뿉???몄텧 媛??</summary>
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
        progressText.text = $"湲곕뫁 怨좎젙: {_completedPillars} / {_totalPillars}";
    }

    private void ShowCompletionMessage()
    {
        if (gestureTitleText != null) gestureTitleText.text = "?꾩꽦!";
        if (gestureDescText != null)
            gestureDescText.text = "紐⑤뱺 湲곕뫁??湲곕뫁癒몃━媛 怨좎젙?섏뿀?듬땲??\n嫄댁텞 ?쒕??덉씠?섏쓣 媛먯긽?섏꽭??";
    }

    public void ToggleGuidePanel()
    {
        if (guidePanel != null)
            guidePanel.SetActive(!guidePanel.activeSelf);
    }
}
