using UnityEngine;
using UnityEngine.UI;

namespace Hanok.UI
{
    /// <summary>
    /// 페이즈 변경 시 Image.sprite 를 자동 교체.
    /// 예: Category Image — 목재 페이즈는 "목재선택", 수막새 페이즈는 "수막새선택아이콘".
    /// 같은 GameObject 위치에 두 가지 sprite 를 페이즈별로 보이게 할 때 사용.
    /// </summary>
    [DisallowMultipleComponent]
    public class PhaseImageSpriteSwap : MonoBehaviour
    {
        [System.Serializable]
        public class Entry
        {
            public ScenarioManager.ScenarioPhase phase;
            public Sprite sprite;
        }

        [Tooltip("교체될 Image. 비워두면 같은 GameObject 의 Image 사용.")]
        public Image target;

        public Entry[] entries;

        [Tooltip("로그 출력.")]
        public bool logChanges = false;

        void Awake()
        {
            if (target == null) target = GetComponent<Image>();
        }

        void OnEnable() { ScenarioManager.OnPhaseChanged += OnPhase; }
        void OnDisable() { ScenarioManager.OnPhaseChanged -= OnPhase; }

        void Start()
        {
            if (ScenarioManager.Instance != null) OnPhase(ScenarioManager.Instance.CurrentPhase);
        }

        void OnPhase(ScenarioManager.ScenarioPhase p)
        {
            if (target == null || entries == null) return;
            foreach (var e in entries)
            {
                if (e == null || e.phase != p) continue;
                if (e.sprite != null)
                {
                    target.sprite = e.sprite;
                    if (logChanges) Debug.Log($"[PhaseImageSpriteSwap] {p} → {e.sprite.name}");
                }
                break;
            }
        }
    }
}
