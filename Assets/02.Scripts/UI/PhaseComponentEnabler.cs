using UnityEngine;

namespace Hanok.UI
{
    /// <summary>
    /// 페이즈 변경 시 컴포넌트들을 자동 enable/disable.
    /// 같은 GameObject 가 여러 페이즈에서 재사용될 때 (예: MaterialSelect_Canvas 가 목재/수막새 페이즈 다 씀),
    /// 페이즈별로 어떤 컴포넌트만 활성화할지 인스펙터에서 매핑.
    /// </summary>
    [DisallowMultipleComponent]
    public class PhaseComponentEnabler : MonoBehaviour
    {
        [System.Serializable]
        public class Entry
        {
            public ScenarioManager.ScenarioPhase phase;
            [Tooltip("이 페이즈일 때 enabled = true 로 set 할 컴포넌트들.")]
            public Behaviour[] enableWhenActive;
            [Tooltip("이 페이즈일 때 enabled = false 로 set 할 컴포넌트들.")]
            public Behaviour[] disableWhenActive;
        }

        public Entry[] entries;

        [Tooltip("로그 출력.")]
        public bool logChanges = false;

        void OnEnable() { ScenarioManager.OnPhaseChanged += OnPhase; }
        void OnDisable() { ScenarioManager.OnPhaseChanged -= OnPhase; }

        void Start()
        {
            // 시작 시 현재 페이즈 한 번 적용
            if (ScenarioManager.Instance != null) OnPhase(ScenarioManager.Instance.CurrentPhase);
        }

        void OnPhase(ScenarioManager.ScenarioPhase p)
        {
            if (entries == null) return;
            foreach (var e in entries)
            {
                if (e == null || e.phase != p) continue;
                if (e.enableWhenActive != null)
                    foreach (var t in e.enableWhenActive) if (t != null) t.enabled = true;
                if (e.disableWhenActive != null)
                    foreach (var t in e.disableWhenActive) if (t != null) t.enabled = false;
                if (logChanges) Debug.Log($"[PhaseComponentEnabler] {p}: applied entry");
            }
        }
    }
}
