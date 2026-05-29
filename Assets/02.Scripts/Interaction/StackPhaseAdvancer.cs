using System.Collections;
using UnityEngine;

namespace Hanok.Interaction
{
    /// <summary>
    /// AutoStackAnimator의 OnStackComplete를 받아 일정 시간 대기 후 ScenarioManager.AdvancePhase 호출.
    /// 자동 cascade 페이즈 마무리용 공통 헬퍼.
    /// </summary>
    [DisallowMultipleComponent]
    public class StackPhaseAdvancer : MonoBehaviour
    {
        [Tooltip("적층 완료를 감시할 AutoStackAnimator.")]
        public AutoStackAnimator animator;

        [Tooltip("완료 후 AdvancePhase 호출 전 대기 (초).")]
        public float advanceDelay = 1f;

        [Tooltip("자동 다음 페이즈 진행.")]
        public bool autoAdvance = true;

        void OnEnable()
        {
            if (animator == null) animator = GetComponentInChildren<AutoStackAnimator>(true);
            if (animator == null) { Debug.LogError($"[StackPhaseAdvancer:{name}] animator 미할당!"); return; }
            animator.OnStackComplete.RemoveListener(HandleComplete);
            animator.OnStackComplete.AddListener(HandleComplete);
        }

        void OnDisable()
        {
            if (animator != null) animator.OnStackComplete.RemoveListener(HandleComplete);
        }

        private void HandleComplete()
        {
            if (!autoAdvance) return;
            StartCoroutine(AdvanceLater());
        }

        private IEnumerator AdvanceLater()
        {
            if (advanceDelay > 0f) yield return new WaitForSeconds(advanceDelay);
            if (ScenarioManager.Instance != null)
            {
                Debug.Log($"[StackPhaseAdvancer:{name}] AdvancePhase 호출");
                ScenarioManager.Instance.AdvancePhase();
            }
        }
    }
}
