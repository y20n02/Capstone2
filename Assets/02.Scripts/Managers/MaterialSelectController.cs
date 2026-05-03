using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;

/// <summary>
/// Phase 2 (부자재 선택) 컨트롤러.
/// 3카테고리 (목재 → 수막새 → 창틀) × 3옵션 순차 선택.
///
/// UI 레이아웃:
///   [왼쪽 2/3: 확대 뷰]  [오른쪽 1/3: 썸네일 3개 세로]
///   [하단: 진행 점 ● ● ○  |  다음 버튼]
///
/// 상호작용:
///   - 썸네일 클릭/Pinch → 확대 뷰 교체 + 선택 표시
///   - 다음 버튼 클릭 → 현재 카테고리 확정 + 다음 카테고리로
///   - 3카테고리 모두 확정 → ScenarioManager.AdvancePhase()
///
/// 참고: Unity UI Button은 마우스 클릭과 Ultraleap Physical Hands UI
/// Raycaster 양쪽에서 호출되므로 별도 Pinch 로직은 불필요.
/// </summary>
public class MaterialSelectController : MonoBehaviour
{
    [System.Serializable]
    public class MaterialOption
    {
        [Tooltip("식별용 이름 (예: 소나무, 연꽃문 수막새)")]
        public string optionName;

        [Tooltip("썸네일 + 확대 뷰에 사용할 스프라이트")]
        public Sprite sprite;
    }

    [System.Serializable]
    public class MaterialCategory
    {
        [Tooltip("카테고리 이름 (목재 / 수막새 / 창틀)")]
        public string categoryName;

        [Tooltip("이 카테고리의 선택지 (3개 권장)")]
        public MaterialOption[] options = new MaterialOption[3];

        [HideInInspector] public int selectedIndex = -1;
    }

    [Header("카테고리 설정 (3개: 목재 / 수막새 / 창틀)")]
    public MaterialCategory[] categories = new MaterialCategory[3];

    [Header("UI 참조")]
    [Tooltip("왼쪽 큰 확대 뷰 이미지")]
    public Image previewImage;

    [Tooltip("오른쪽 썸네일 버튼 3개")]
    public Button[] thumbnailButtons = new Button[3];

    [Tooltip("각 썸네일의 Image 컴포넌트 (thumbnailButtons와 같은 순서)")]
    public Image[] thumbnailImages = new Image[3];

    [Tooltip("선택 표시 오브젝트 (테두리 or 체크 마크, 선택 시 활성화)")]
    public GameObject[] selectionMarkers = new GameObject[3];

    [Tooltip("다음 카테고리로 진행하는 버튼")]
    public Button nextButton;

    [Header("진행 인디케이터 (● ● ○)")]
    public Image[] categoryDots;
    public Color dotActive = Color.white;
    public Color dotInactive = new Color(0.3f, 0.3f, 0.3f, 1f);

    [Header("옵션 라벨 (선택적)")]
    [Tooltip("현재 카테고리 이름 표시용. 없으면 생략 가능")]
    public Text categoryTitleLabel;
    [Tooltip("현재 선택 이름 표시용. 없으면 생략 가능")]
    public Text selectedNameLabel;

    [Header("페이드인 연출")]
    [Tooltip("이 Canvas의 CanvasGroup — alpha 0→1 페이드인")]
    public CanvasGroup fadeCanvasGroup;
    public float fadeInDuration = 0.6f;
    [Tooltip("Phase 1 검정이 유지되도록, 페이드 완료 후 비활성할 이전 Phase 루트")]
    public GameObject previousPhaseRoot;

    [Header("완료 이벤트")]
    public UnityEvent onAllSelectionsComplete;

    // 다른 스크립트에서 참조 가능한 선택 결과
    public Dictionary<string, MaterialOption> Selections { get; private set; }
        = new Dictionary<string, MaterialOption>();

    private int currentCategoryIndex = 0;

    void OnEnable()
    {
        ResetState();
        WireButtons();
        LoadCategory(0);

        // Phase 1 검정 위에서 부드럽게 페이드인
        if (fadeCanvasGroup != null)
        {
            fadeCanvasGroup.alpha = 0f;
            StartCoroutine(FadeIn());
        }
    }

    void OnDisable()
    {
        StopAllCoroutines();
    }

    IEnumerator FadeIn()
    {
        if (fadeCanvasGroup == null) yield break;

        float t = 0f;
        while (t < fadeInDuration)
        {
            t += Time.deltaTime;
            fadeCanvasGroup.alpha = Mathf.Clamp01(t / fadeInDuration);
            yield return null;
        }
        fadeCanvasGroup.alpha = 1f;

        // 페이드 완료 → 뒤에 깔린 이전 Phase 정리
        if (previousPhaseRoot != null)
            previousPhaseRoot.SetActive(false);
    }

    void ResetState()
    {
        currentCategoryIndex = 0;
        foreach (var c in categories) c.selectedIndex = -1;
        Selections.Clear();
    }

    void WireButtons()
    {
        if (nextButton != null)
        {
            nextButton.onClick.RemoveAllListeners();
            nextButton.onClick.AddListener(OnNextPressed);
        }

        for (int i = 0; i < thumbnailButtons.Length; i++)
        {
            int idx = i; // 클로저 캡처
            var btn = thumbnailButtons[i];
            if (btn == null) continue;
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(() => OnThumbnailClicked(idx));
        }
    }

    void LoadCategory(int index)
    {
        if (index < 0 || index >= categories.Length)
        {
            Debug.LogWarning($"[MaterialSelect] 잘못된 카테고리 인덱스: {index}");
            return;
        }

        currentCategoryIndex = index;
        var cat = categories[index];

        // 썸네일 갱신
        for (int i = 0; i < thumbnailImages.Length; i++)
        {
            if (thumbnailImages[i] == null || thumbnailButtons[i] == null) continue;

            if (i < cat.options.Length && cat.options[i] != null && cat.options[i].sprite != null)
            {
                thumbnailImages[i].sprite = cat.options[i].sprite;
                thumbnailButtons[i].gameObject.SetActive(true);
            }
            else
            {
                thumbnailButtons[i].gameObject.SetActive(false);
            }

            if (selectionMarkers != null && i < selectionMarkers.Length && selectionMarkers[i] != null)
                selectionMarkers[i].SetActive(false);
        }

        // 프리뷰: 첫 옵션으로 초기화
        if (cat.options.Length > 0 && cat.options[0] != null && cat.options[0].sprite != null)
        {
            previewImage.sprite = cat.options[0].sprite;
        }

        // 라벨
        if (categoryTitleLabel != null) categoryTitleLabel.text = cat.categoryName;
        if (selectedNameLabel != null) selectedNameLabel.text = "";

        // 다음 버튼은 선택 전까진 비활성
        if (nextButton != null) nextButton.interactable = false;

        UpdateDots();
    }

    void OnThumbnailClicked(int thumbnailIndex)
    {
        var cat = categories[currentCategoryIndex];
        if (thumbnailIndex < 0 || thumbnailIndex >= cat.options.Length) return;
        if (cat.options[thumbnailIndex] == null || cat.options[thumbnailIndex].sprite == null) return;

        cat.selectedIndex = thumbnailIndex;
        previewImage.sprite = cat.options[thumbnailIndex].sprite;

        for (int i = 0; i < selectionMarkers.Length; i++)
        {
            if (selectionMarkers[i] != null)
                selectionMarkers[i].SetActive(i == thumbnailIndex);
        }

        if (selectedNameLabel != null)
            selectedNameLabel.text = cat.options[thumbnailIndex].optionName;

        if (nextButton != null) nextButton.interactable = true;
    }

    void OnNextPressed()
    {
        var cat = categories[currentCategoryIndex];
        if (cat.selectedIndex < 0) return;

        Selections[cat.categoryName] = cat.options[cat.selectedIndex];
        Debug.Log($"[MaterialSelect] {cat.categoryName} 선택: {cat.options[cat.selectedIndex].optionName}");

        int nextIndex = currentCategoryIndex + 1;

        if (nextIndex >= categories.Length)
        {
            // 모든 카테고리 완료
            Debug.Log("[MaterialSelect] 모든 부자재 선택 완료");
            onAllSelectionsComplete?.Invoke();

            if (ScenarioManager.Instance != null)
                ScenarioManager.Instance.AdvancePhase();
            return;
        }

        LoadCategory(nextIndex);
    }

    void UpdateDots()
    {
        if (categoryDots == null) return;
        for (int i = 0; i < categoryDots.Length; i++)
        {
            if (categoryDots[i] == null) continue;
            categoryDots[i].color = (i == currentCategoryIndex) ? dotActive : dotInactive;
        }
    }
}
