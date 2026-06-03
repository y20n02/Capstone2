using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Hanok.Interaction
{
    /// <summary>
    /// AutoStackAnimator의 OnStackComplete를 받아 일정 시간 대기 후 ScenarioManager.AdvancePhase 호출.
    /// 자동 cascade 페이즈 마무리용 공통 헬퍼.
    ///
    /// extraAnimators가 있으면 메인+추가 모두의 OnStackComplete가 발화해야 AdvancePhase 호출.
    /// (한 페이즈에서 여러 그룹 동시 적층할 때 마지막에 끝나는 그룹 기준으로 진행)
    /// </summary>
    [DisallowMultipleComponent]
    public class StackPhaseAdvancer : MonoBehaviour
    {
        [Tooltip("적층 완료를 감시할 메인 AutoStackAnimator.")]
        public AutoStackAnimator animator;

        [Tooltip("추가로 감시할 AutoStackAnimator들. 모두 완료돼야 AdvancePhase 호출 (한 페이즈에서 여러 그룹 동시 적층용).")]
        public List<AutoStackAnimator> extraAnimators = new List<AutoStackAnimator>();

        [Tooltip("완료 후 AdvancePhase 호출 전 대기 (초).")]
        public float advanceDelay = 1f;

        [Tooltip("자동 다음 페이즈 진행.")]
        public bool autoAdvance = true;

        private int _completedCount;
        private int _totalCount;

        void OnEnable()
        {
            if (animator == null) animator = GetComponentInChildren<AutoStackAnimator>(true);
            if (animator == null) { Debug.LogError($"[StackPhaseAdvancer:{name}] animator 미할당!"); return; }

            _completedCount = 0;
            _totalCount = 1 + CountValid(extraAnimators);

            animator.OnStackComplete.RemoveListener(HandleComplete);
            animator.OnStackComplete.AddListener(HandleComplete);
            foreach (var a in extraAnimators)
            {
                if (a == null) continue;
                a.OnStackComplete.RemoveListener(HandleComplete);
                a.OnStackComplete.AddListener(HandleComplete);
            }
        }

        void OnDisable()
        {
            if (animator != null) animator.OnStackComplete.RemoveListener(HandleComplete);
            if (extraAnimators != null)
                foreach (var a in extraAnimators) if (a != null) a.OnStackComplete.RemoveListener(HandleComplete);
        }

        private int CountValid(List<AutoStackAnimator> list)
        {
            if (list == null) return 0;
            int n = 0; foreach (var a in list) if (a != null) n++;
            return n;
        }

        private void HandleComplete()
        {
            _completedCount++;
            Debug.Log($"[StackPhaseAdvancer:{name}] 적층 완료 {_completedCount}/{_totalCount}");
            if (_completedCount < _totalCount) return;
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
