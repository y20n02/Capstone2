using UnityEngine;

namespace Hanok.Interaction
{
    /// <summary>
    /// 이 컴포넌트가 활성화된 동안 지정된 GameObject들을 숨긴다.
    /// OnEnable 시 SetActive(false), OnDisable 시 원래 상태 복원.
    /// 페이즈 컨테이너에 부착해서 해당 페이즈 동안만 손 시각화 등을 숨기는 용도.
    /// </summary>
    [DisallowMultipleComponent]
    public class HideObjectsOnEnable : MonoBehaviour
    {
        [Tooltip("이 컴포넌트가 활성화된 동안 SetActive(false)할 GameObject들. OnDisable에서 원상 복원.")]
        public GameObject[] objectsToHide;

        private bool[] _originalActive;

        private void OnEnable()
        {
            if (objectsToHide == null) return;
            _originalActive = new bool[objectsToHide.Length];
            for (int i = 0; i < objectsToHide.Length; i++)
            {
                var go = objectsToHide[i];
                if (go == null) continue;
                _originalActive[i] = go.activeSelf;
                go.SetActive(false);
            }
        }

        private void OnDisable()
        {
            if (objectsToHide == null || _originalActive == null) return;
            for (int i = 0; i < objectsToHide.Length && i < _originalActive.Length; i++)
            {
                var go = objectsToHide[i];
                if (go != null) go.SetActive(_originalActive[i]);
            }
        }
    }
}
