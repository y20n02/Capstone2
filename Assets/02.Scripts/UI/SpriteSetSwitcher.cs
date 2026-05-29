using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;

namespace Hanok.UI
{
    /// <summary>
    /// 범용 sprite 세트 전환 컴포넌트.
    /// UI 구조가 어떻든 인스펙터에서 셋업 가능:
    ///   1) imageSlots: 교체할 Image 들을 슬롯 순서대로 (예: [블록, 텍스트, 영문이름])
    ///   2) sets: 각 옵션 세트의 sprite 리스트 (imageSlots 와 같은 길이로)
    ///   3) 버튼 OnClick 에 SelectIndex0 / 1 / 2 / 3 연결 또는 SelectByIndex(int)
    ///
    /// imageSlots[i] 가 null 이거나 sprites[i] 가 null 이면 그 슬롯은 건드리지 않음.
    /// 슬롯 개수와 옵션 개수는 자유.
    /// </summary>
    [DisallowMultipleComponent]
    public class SpriteSetSwitcher : MonoBehaviour
    {
        [System.Serializable]
        public class SpriteSet
        {
            [Tooltip("이 옵션의 이름 (인스펙터 가독성).")]
            public string label = "Option";

            [Tooltip("imageSlots 의 각 슬롯에 들어갈 sprite. 같은 길이로 채우면 됨. null 은 그 슬롯 건드리지 않음.")]
            public Sprite[] sprites;
        }

        [Header("Image 슬롯 (교체될 Image 컴포넌트들 순서대로)")]
        [Tooltip("예: [BlockImage, StatImage, TitleImage, EnglishNameImage, ...] 자유로운 개수.")]
        public Image[] imageSlots;

        [Header("옵션 세트 (sprite 그룹들)")]
        [Tooltip("각 옵션의 sprites 배열 길이는 imageSlots 와 같게 맞추세요.")]
        public SpriteSet[] sets;

        [Header("Default")]
        [Tooltip("Start 시 자동 선택할 인덱스.")]
        public int defaultIndex = 0;

        [Header("Events")]
        public UnityEvent<int> OnSelected;

        [Header("Debug")]
        public bool logSelection = false;

        private int _currentIndex = -1;
        public int CurrentIndex => _currentIndex;

        void Start()
        {
            if (defaultIndex >= 0 && defaultIndex < (sets?.Length ?? 0))
                SelectByIndex(defaultIndex);
        }

        // 페이즈 토글로 활성화 됐을 때 자동으로 default 옵션 적용
        void OnEnable()
        {
            if (defaultIndex >= 0 && defaultIndex < (sets?.Length ?? 0))
                SelectByIndex(defaultIndex);
        }

        public void SelectByIndex(int index)
        {
            // 비활성 상태일 때 다른 컴포넌트가 같은 슬롯을 점유 — 호출 무시
            if (!enabled) return;
            if (sets == null || index < 0 || index >= sets.Length)
            {
                Debug.LogWarning($"[SpriteSetSwitcher] 잘못된 인덱스 {index} (sets count={sets?.Length ?? 0})");
                return;
            }
            var set = sets[index];
            if (set == null || set.sprites == null) return;

            int n = Mathf.Min(imageSlots?.Length ?? 0, set.sprites.Length);
            for (int i = 0; i < n; i++)
            {
                if (imageSlots[i] != null && set.sprites[i] != null)
                    imageSlots[i].sprite = set.sprites[i];
            }

            _currentIndex = index;
            if (logSelection) Debug.Log($"[SpriteSetSwitcher] '{name}' selected [{index}] {set.label}");
            OnSelected?.Invoke(index);
        }

        // 버튼 OnClick 에서 보기 좋게 — 인덱스별 진입점
        public void SelectIndex0() => SelectByIndex(0);
        public void SelectIndex1() => SelectByIndex(1);
        public void SelectIndex2() => SelectByIndex(2);
        public void SelectIndex3() => SelectByIndex(3);
        public void SelectIndex4() => SelectByIndex(4);
    }
}
