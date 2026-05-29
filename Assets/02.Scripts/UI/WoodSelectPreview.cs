using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;

namespace Hanok.UI
{
    /// <summary>
    /// 목재 선택 UI 미리보기 패널.
    /// 3개 목재(소나무/느티나무/밤나무) 중 하나를 선택하면,
    /// blockImage / statImage / titleImage 세 Image 의 sprite 가 해당 목재 세트로 교체된다.
    ///
    /// 사용:
    ///   - UI Button OnClick 에서 SelectPine / SelectZelkova / SelectChestnut 호출
    ///   - 또는 ScenarioManager / MaterialSelectController 에서 SelectByIndex(0/1/2)
    /// </summary>
    [DisallowMultipleComponent]
    public class WoodSelectPreview : MonoBehaviour
    {
        [System.Serializable]
        public class WoodPreviewSet
        {
            [Tooltip("이름 (인스펙터 가독성용).")]
            public string label = "소나무";

            [Tooltip("큰 블록 미리보기 sprite. blockImage 에 들어감.")]
            public Sprite blockSprite;

            [Tooltip("스탯 sprite. statImage 에 들어감.")]
            public Sprite statSprite;

            [Tooltip("타이틀/텍스트 sprite. titleImage 에 들어감.")]
            public Sprite titleSprite;
        }

        [Header("UI Image 슬롯 (씬의 UI 요소 드래그)")]
        [Tooltip("큰 블록 (예: '소나무블록 1' 위치).")]
        public Image blockImage;
        [Tooltip("스탯 (예: '소나무스탯' 위치).")]
        public Image statImage;
        [Tooltip("타이틀 텍스트 (예: '소나무텍스트' 위치).")]
        public Image titleImage;

        [Header("목재 세트 — 인덱스 순서: 0=소나무, 1=느티나무, 2=밤나무")]
        public WoodPreviewSet[] woods = new WoodPreviewSet[3];

        [Header("Default")]
        [Tooltip("시작 시 자동 선택할 인덱스. 0=소나무.")]
        public int defaultIndex = 0;

        [Header("Events")]
        public UnityEvent<int> OnSelected;

        [Header("Debug")]
        public bool logSelection = false;

        private int _currentIndex = -1;
        public int CurrentIndex => _currentIndex;

        void Start()
        {
            if (defaultIndex >= 0 && defaultIndex < (woods?.Length ?? 0))
                SelectByIndex(defaultIndex);
        }

        // ────────────────────────────────────────────────
        // UI Button 직접 연결용 진입점 (UnityEvent dropdown 에서 보기 좋게)
        // ────────────────────────────────────────────────

        public void SelectPine()      => SelectByIndex(0);
        public void SelectZelkova()   => SelectByIndex(1);
        public void SelectChestnut()  => SelectByIndex(2);

        /// <summary>인덱스로 목재 전환. 외부 호출 가능.</summary>
        public void SelectByIndex(int index)
        {
            if (woods == null || index < 0 || index >= woods.Length)
            {
                Debug.LogWarning($"[WoodSelectPreview] 잘못된 인덱스 {index}");
                return;
            }
            var set = woods[index];
            if (set == null) return;

            if (blockImage != null && set.blockSprite != null) blockImage.sprite = set.blockSprite;
            if (statImage  != null && set.statSprite  != null) statImage.sprite  = set.statSprite;
            if (titleImage != null && set.titleSprite != null) titleImage.sprite = set.titleSprite;

            _currentIndex = index;
            if (logSelection) Debug.Log($"[WoodSelectPreview] selected [{index}] {set.label}");
            OnSelected?.Invoke(index);
        }
    }
}
