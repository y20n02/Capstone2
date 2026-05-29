using UnityEngine;
using UnityEngine.Events;

namespace Hanok.UI
{
    /// <summary>
    /// 수막새 종류별 GameObject 토글.
    /// 옵션 버튼 클릭 시 해당 인덱스 GameObject 만 SetActive(true), 나머지는 false.
    /// </summary>
    [DisallowMultipleComponent]
    public class SumaksaeCategoryToggle : MonoBehaviour
    {
        [Tooltip("종류별 카테고리 GameObject. 인덱스 0 = 첫번째 옵션, 1 = 두번째, ...")]
        public GameObject[] categoryGameObjects;

        [Tooltip("Start 시 디폴트로 활성화할 인덱스.")]
        public int defaultIndex = 0;

        [Header("Events")]
        public UnityEvent<int> OnSelected;

        [Header("Debug")]
        public bool logSelection = false;

        private int _currentIndex = -1;
        public int CurrentIndex => _currentIndex;

        void Start()
        {
            if (defaultIndex >= 0 && defaultIndex < (categoryGameObjects?.Length ?? 0))
                SelectByIndex(defaultIndex);
        }

        void OnEnable()
        {
            if (defaultIndex >= 0 && defaultIndex < (categoryGameObjects?.Length ?? 0))
                SelectByIndex(defaultIndex);
        }

        public void SelectByIndex(int index)
        {
            if (!enabled) return;
            if (categoryGameObjects == null) return;
            for (int i = 0; i < categoryGameObjects.Length; i++)
            {
                if (categoryGameObjects[i] == null) continue;
                categoryGameObjects[i].SetActive(i == index);
            }
            _currentIndex = index;
            if (logSelection) Debug.Log($"[SumaksaeCategoryToggle] selected [{index}]");
            OnSelected?.Invoke(index);
        }

        public void SelectIndex0() => SelectByIndex(0);
        public void SelectIndex1() => SelectByIndex(1);
        public void SelectIndex2() => SelectByIndex(2);
        public void SelectIndex3() => SelectByIndex(3);
    }
}
