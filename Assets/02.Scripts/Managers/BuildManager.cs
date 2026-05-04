using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Hanok.Managers
{
    /// <summary>
    /// 한옥 조립 시뮬레이션의 부재(Module) 순차 활성화를 관리하는 매니저.
    ///
    /// <para>
    /// 한옥 조립은 "레이어(Layer)" 단위로 진행된다.
    /// 각 레이어는 동시에 활성화되는 부재 그룹(예: 같은 높이의 기둥 4개)으로 구성된다.
    /// Leap Motion의 망치질 제스처(<see cref="TriggerNextLayer"/>)가 발생할 때마다
    /// 다음 레이어의 부재들이 활성화되고 등록된 애니메이션이 재생된다.
    /// </para>
    /// </summary>
    public class BuildManager : MonoBehaviour
    {
        // ──────────────────────────────────────────────
        // Singleton
        // ──────────────────────────────────────────────

        /// <summary>씬 전역에서 접근 가능한 싱글톤 인스턴스.</summary>
        public static BuildManager Instance { get; private set; }

        // ──────────────────────────────────────────────
        // Inner Types
        // ──────────────────────────────────────────────

        /// <summary>하나의 조립 레이어를 구성하는 데이터.</summary>
        [System.Serializable]
        public class BuildLayer
        {
            [Tooltip("이 레이어에 속한 한옥 부재 GameObject 목록.")]
            public List<GameObject> modules = new();

            [Tooltip("레이어 활성화 시 재생할 Animator (없으면 null).")]
            public Animator layerAnimator;

            [Tooltip("Animator에서 재생할 Trigger 파라미터 이름.")]
            public string animationTrigger = "Place";

            [Tooltip("이 레이어 활성화 전 대기 시간(초).")]
            [Range(0f, 3f)]
            public float activationDelay = 0f;
        }

        // ──────────────────────────────────────────────
        // Inspector Fields
        // ──────────────────────────────────────────────

        [Header("조립 레이어 설정")]
        [Tooltip("한옥 조립 순서대로 레이어를 추가한다. Index 0이 가장 먼저 배치되는 레이어.")]
        [SerializeField] private List<BuildLayer> buildLayers = new();

        [Header("조립 시작 조건")]
        [Tooltip("true이면 GameManager.Building 상태 진입 시 자동으로 1번째 레이어를 활성화한다.")]
        [SerializeField] private bool activateFirstLayerOnBuildStart = true;

        [Header("완료 처리")]
        [Tooltip("모든 레이어 조립 완료 시 GameManager.EnterDetailing()을 자동 호출할지 여부.")]
        [SerializeField] private bool autoAdvanceOnComplete = true;

        // ──────────────────────────────────────────────
        // Runtime State
        // ──────────────────────────────────────────────

        /// <summary>현재까지 활성화된 레이어의 인덱스. -1이면 초기 상태.</summary>
        public int CurrentLayerIndex { get; private set; } = -1;

        /// <summary>모든 레이어가 완료되었는지 여부.</summary>
        public bool IsComplete => CurrentLayerIndex >= buildLayers.Count - 1;

        private bool _isActivating = false;

        // ──────────────────────────────────────────────
        // Unity Lifecycle
        // ──────────────────────────────────────────────

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void OnEnable()
        {
            GameManager.OnStateChanged += HandleStateChanged;
        }

        private void OnDisable()
        {
            GameManager.OnStateChanged -= HandleStateChanged;
        }

        private void Start()
        {
            HideAllModules();
        }

        // ──────────────────────────────────────────────
        // Public API
        // ──────────────────────────────────────────────

        /// <summary>
        /// 다음 조립 레이어를 활성화한다.
        /// Leap Motion 망치질 제스처 감지 시 <c>HammerMotion.cs</c>에서 호출한다.
        /// </summary>
        public void TriggerNextLayer()
        {
            if (_isActivating)
            {
                Debug.Log("[BuildManager] 이미 레이어 활성화 중입니다. 입력 무시.");
                return;
            }

            if (IsComplete)
            {
                Debug.Log("[BuildManager] 모든 레이어가 완료되었습니다.");
                return;
            }

            if (GameManager.Instance != null &&
                GameManager.Instance.CurrentState != GameManager.HanokState.Building &&
                GameManager.Instance.CurrentState != GameManager.HanokState.Detailing)
            {
                Debug.Log($"[BuildManager] 현재 상태({GameManager.Instance.CurrentState})에서는 조립이 불가합니다.");
                return;
            }

            StartCoroutine(ActivateLayerRoutine(CurrentLayerIndex + 1));
        }

        /// <summary>조립 진행을 초기 상태로 리셋한다.</summary>
        public void ResetBuild()
        {
            StopAllCoroutines();
            _isActivating = false;
            CurrentLayerIndex = -1;
            HideAllModules();
            Debug.Log("[BuildManager] 조립이 초기화되었습니다.");
        }

        // ──────────────────────────────────────────────
        // Private
        // ──────────────────────────────────────────────

        private void HandleStateChanged(GameManager.HanokState newState)
        {
            if (newState == GameManager.HanokState.Building && activateFirstLayerOnBuildStart)
            {
                if (CurrentLayerIndex < 0)
                    TriggerNextLayer();
            }
        }

        private IEnumerator ActivateLayerRoutine(int layerIndex)
        {
            _isActivating = true;

            BuildLayer layer = buildLayers[layerIndex];

            if (layer.activationDelay > 0f)
                yield return new WaitForSeconds(layer.activationDelay);

            foreach (GameObject module in layer.modules)
            {
                if (module != null)
                    module.SetActive(true);
            }

            if (layer.layerAnimator != null && !string.IsNullOrEmpty(layer.animationTrigger))
                layer.layerAnimator.SetTrigger(layer.animationTrigger);

            CurrentLayerIndex = layerIndex;
            Debug.Log($"[BuildManager] 레이어 {layerIndex + 1}/{buildLayers.Count} 활성화 완료.");

            if (IsComplete)
            {
                Debug.Log("[BuildManager] 모든 부재 조립 완료!");
                OnBuildComplete();
            }

            _isActivating = false;
        }

        private void OnBuildComplete()
        {
            if (EffectManager.Instance != null)
                EffectManager.Instance.PlayBuildCompleteEffect();

            if (autoAdvanceOnComplete && GameManager.Instance != null)
                GameManager.Instance.EnterDetailing();
        }

        private void HideAllModules()
        {
            foreach (var layer in buildLayers)
                foreach (var module in layer.modules)
                    if (module != null)
                        module.SetActive(false);
        }

#if UNITY_EDITOR
        [ContextMenu("Debug / 다음 레이어 강제 활성화")]
        private void Debug_TriggerNext() => TriggerNextLayer();

        [ContextMenu("Debug / 전체 리셋")]
        private void Debug_Reset() => ResetBuild();
#endif
    }
}
