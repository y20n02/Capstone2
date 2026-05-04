using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Hanok.Managers;

namespace Hanok.Managers
{
    /// <summary>
    /// hanok_final 자식 레이어를 Phase에 맞춰 순차적으로 표시/숨김.
    /// 
    /// Phase 시작 시 해당 Phase까지 쌓인 레이어들이 활성화된다.
    /// 이전에 보였던 레이어는 계속 보임 (건축 누적 표현).
    /// </summary>
    public class HanokLayerManager : MonoBehaviour
    {
        [Header("한옥 모델 루트")]
        [SerializeField] private Transform hanokRoot;

        [Header("Phase별 공개 레이어 설정")]
        [Tooltip("각 Phase에서 처음 보여줄 레이어 이름 목록. 누적 적용됨.")]
        [SerializeField] private PhaseLayerEntry[] phaseLayerEntries;

        [System.Serializable]
        public struct PhaseLayerEntry
        {
            public ScenarioManager.ScenarioPhase phase;
            [Tooltip("이 Phase 진입 시 활성화할 자식 오브젝트 이름들")]
            public string[] layerNames;
        }

        // 이미 공개된 레이어 추적
        private readonly HashSet<string> _revealedLayers = new HashSet<string>();
        private Dictionary<string, Transform> _layerMap;

        // ──────────────────────────────────────────────
        private void Awake()
        {
            BuildLayerMap();
            HideAll();
        }

        private void OnEnable()
        {
            ScenarioManager.OnPhaseChanged += OnPhaseChanged;
        }

        private void OnDisable()
        {
            ScenarioManager.OnPhaseChanged -= OnPhaseChanged;
        }

        // ──────────────────────────────────────────────
        private void BuildLayerMap()
        {
            _layerMap = new Dictionary<string, Transform>();
            if (hanokRoot == null) return;
            foreach (Transform child in hanokRoot)
                if (!_layerMap.ContainsKey(child.name))
                    _layerMap[child.name] = child;
        }

        private void HideAll()
        {
            foreach (var kv in _layerMap)
                kv.Value.gameObject.SetActive(false);
        }

        private void OnPhaseChanged(ScenarioManager.ScenarioPhase phase)
        {
            foreach (var entry in phaseLayerEntries)
            {
                if (entry.phase != phase) continue;
                foreach (var layerName in entry.layerNames)
                    RevealLayer(layerName);
            }
        }

        private void RevealLayer(string layerName)
        {
            if (_revealedLayers.Contains(layerName)) return;
            if (!_layerMap.TryGetValue(layerName, out var t))
            {
                Debug.LogWarning($"[HanokLayerManager] '{layerName}' 레이어를 찾을 수 없습니다.");
                return;
            }
            t.gameObject.SetActive(true);
            _revealedLayers.Add(layerName);
            Debug.Log($"[HanokLayerManager] '{layerName}' 레이어 공개 (Phase: {GetCurrentPhase()})");
        }

        private ScenarioManager.ScenarioPhase GetCurrentPhase()
            => ScenarioManager.Instance != null
                ? ScenarioManager.Instance.CurrentPhase
                : ScenarioManager.ScenarioPhase.Intro;

        // ──────────────────────────────────────────────
        // 에디터 / 외부 API
        // ──────────────────────────────────────────────

        /// <summary>모든 레이어 숨기고 초기화 (테스트용)</summary>
        [ContextMenu("Reset All Layers")]
        public void ResetAllLayers()
        {
            _revealedLayers.Clear();
            HideAll();
        }

        /// <summary>모든 레이어 한번에 표시 (완성 시네마틱 직행용)</summary>
        [ContextMenu("Show All Layers")]
        public void ShowAllLayers()
        {
            foreach (var kv in _layerMap)
            {
                kv.Value.gameObject.SetActive(true);
                _revealedLayers.Add(kv.Key);
            }
        }

        /// <summary>특정 레이어 이름으로 직접 표시 (FloorController 등 외부 호출용)</summary>
        public void RevealLayerByName(string layerName) => RevealLayer(layerName);

        /// <summary>특정 레이어 현재 활성화 여부</summary>
        public bool IsRevealed(string layerName) => _revealedLayers.Contains(layerName);
    }
}
