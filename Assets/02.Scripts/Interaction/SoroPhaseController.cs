using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using Hanok;

namespace Hanok.Interaction
{
    /// <summary>
    /// ⑩ 소로 페이즈:
    /// 1) 소로(38개) 자동 적층
    /// 2) 끝나면 장여(12개) 지정 순서로 자동 적층
    /// 3) 둘 다 끝나면 ScenarioManager.AdvancePhase
    /// </summary>
    [DisallowMultipleComponent]
    public class SoroPhaseController : MonoBehaviour
    {
        [Header("── References ──")]
        [Tooltip("소로 자동 적층 (38개).")]
        public AutoStackAnimator soroAnimator;

        [Tooltip("장여 자동 적층 (12개, 지정 순서).")]
        public AutoStackAnimator janyeoAnimator;

        [Header("── Timing ──")]
        [Tooltip("소로 끝나고 장여 시작 전 대기 (초).")]
        public float gapBetween = 0.5f;

        [Tooltip("장여 끝나고 AdvancePhase 호출 전 대기 (초).")]
        public float advanceDelay = 1.0f;

        [Tooltip("자동으로 다음 페이즈 진행.")]
        public bool autoAdvanceOnComplete = true;

        [Header("── Events ──")]
        public UnityEvent OnSoroComplete;
        public UnityEvent OnJanyeoComplete;

        private bool _running;

        void OnEnable()
        {
            if (soroAnimator == null || janyeoAnimator == null)
            {
                Debug.LogError("[SoroPhase] soroAnimator/janyeoAnimator 미할당!");
                return;
            }
            if (_running) return;
            _running = true;
            StartCoroutine(RunSequence());
        }

        void OnDisable()
        {
            StopAllCoroutines();
            _running = false;
        }

        IEnumerator RunSequence()
        {
            // 1) 소로 적층
            bool soroFinished = false;
            soroAnimator.OnStackComplete.AddListener(() => soroFinished = true);
            soroAnimator.PlayStackAnimation();
            while (!soroFinished) yield return null;
            Debug.Log("[SoroPhase] 소로 적층 완료");
            OnSoroComplete?.Invoke();

            // 2) 간격
            if (gapBetween > 0f) yield return new WaitForSeconds(gapBetween);

            // 3) 장여 적층
            bool janyeoFinished = false;
            janyeoAnimator.OnStackComplete.AddListener(() => janyeoFinished = true);
            janyeoAnimator.PlayStackAnimation();
            while (!janyeoFinished) yield return null;
            Debug.Log("[SoroPhase] 장여 적층 완료");
            OnJanyeoComplete?.Invoke();

            // 4) 다음 페이즈
            if (advanceDelay > 0f) yield return new WaitForSeconds(advanceDelay);
            if (autoAdvanceOnComplete && ScenarioManager.Instance != null)
            {
                Debug.Log("[SoroPhase] AdvancePhase 호출");
                ScenarioManager.Instance.AdvancePhase();
            }

            _running = false;
        }
    }
}
