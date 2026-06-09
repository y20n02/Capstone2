using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace Hanok
{
    /// <summary>
    /// 지정한 root의 자식들을 위에서 하나씩 떨어지는 자동 적층 애니메이션.
    /// 소로/난간/바닥/기와 그룹 등 CSV 없이 즉시 적용 가능한 자동 cascade 패턴.
    /// (서까래는 순서가 중요해서 RafterStackAnimator를 별도로 사용.)
    /// </summary>
    public class AutoStackAnimator : MonoBehaviour
    {
        [Header("── Source ──")]
        [Tooltip("이 Transform의 자식들을 적층 대상으로 수집. 비워두면 자기 자신.")]
        [SerializeField] private Transform stackRoot;

        [Tooltip("Renderer가 붙은 자식만 수집 (구조용 빈 GameObject 무시).")]
        [SerializeField] private bool onlyWithRenderer = true;

        [Tooltip("재귀 탐색. OFF면 직접 자식만, ON이면 모든 후손에서 Renderer 가진 것들.")]
        [SerializeField] private bool recursive = false;

        [Tooltip("이 이름들은 수집에서 제외 (다른 Animator가 처리하는 자식 등).")]
        [SerializeField] private List<string> excludeNames = new List<string>();

        [Tooltip("비워두면 자식 순서 그대로. 채우면 이 순서대로만 (이름 매칭, 밑줄 접두사 자동 시도).")]
        [SerializeField] private List<string> orderedNames = new List<string>();

        [Header("── Motion ──")]
        [Tooltip("시작 시 자식이 위로 띄워질 높이 (m).")]
        [SerializeField] private float startHeightOffset = 10f;

        [Tooltip("자식 하나와 다음 자식 사이 시간차 (초).")]
        [SerializeField] private float cellDelay = 0.05f;

        [Tooltip("한 자식이 시작 위치에서 제자리에 도달할 때까지의 시간 (초).")]
        [SerializeField] private float fallDuration = 0.3f;

        [Tooltip("OnEnable 시 자동 시작.")]
        [SerializeField] private bool playOnEnable = false;

        [Tooltip("PlayStackAnimation 호출 후 실제 낙하 시작 전까지 대기 시간 (초). 카메라 블렌드 등과 동기화용.")]
        [SerializeField] private float startDelay = 0f;

        [Tooltip("Awake 시 자동으로 Prepare (캐싱 + 비활성화).")]
        [SerializeField] private bool prepareOnAwake = true;

        [Header("── Sound / BGM ──")]
        [Tooltip("적층이 시작될 때 1회 재생할 효과음 AudioSource (예: 대들보-나비장 사이 자동적층).")]
        public AudioSource stackSound;
        [Tooltip("적층 시작 효과음 클립.")]
        public AudioClip stackClip;
        [Range(0f, 3f)]
        [Tooltip("적층 효과음 볼륨(1 초과면 증폭).")]
        public float stackVolume = 1.5f;
        [Tooltip("ON이면 적층 진행 중 배경음(BGMManager)을 살짝 낮췄다가 끝나면 복귀.")]
        public bool duckBgmWhileStacking = false;

        [Header("── Events ──")]
        public UnityEvent OnStackComplete;

        [Header("── Debug ──")]
        [SerializeField] private KeyCode debugTriggerKey = KeyCode.None;

        private struct Entry { public Transform t; public Vector3 originalPos; }
        private readonly List<Entry> _entries = new List<Entry>();
        private bool _prepared;
        private Coroutine _running;

        void Awake()
        {
            if (prepareOnAwake) Prepare();
        }

        void OnEnable()
        {
            if (playOnEnable) PlayStackAnimation();
        }

        void OnDisable()
        {
            // 적층 도중 페이즈가 바뀌어도 배경음 덕킹이 풀리도록 복귀.
            if (duckBgmWhileStacking && BGMManager.Instance != null)
                BGMManager.Instance.DuckExit();
        }

        void Update()
        {
            if (debugTriggerKey != KeyCode.None && Input.GetKeyDown(debugTriggerKey))
                PlayStackAnimation();
        }

        public void Prepare()
        {
            if (_prepared) return;
            var root = stackRoot != null ? stackRoot : transform;
            _entries.Clear();

            // 1) 지정 순서 모드: orderedNames 채워져 있으면 그 순서대로만
            if (orderedNames != null && orderedNames.Count > 0)
            {
                int missing = 0;
                foreach (var name in orderedNames)
                {
                    var t = FindByNameWithUnderscores(root, name);
                    if (t != null) AddEntry(t);
                    else { missing++; Debug.LogWarning($"[AutoStackAnimator:{this.name}] 지정 순서에서 못 찾음: '{name}'"); }
                }
                _prepared = true;
                Debug.Log($"[AutoStackAnimator:{this.name}] Ordered mode prepared {_entries.Count}/{orderedNames.Count} entries (missing={missing}).");
                return;
            }

            // 2) 자동 수집 모드
            var excludeSet = excludeNames != null ? new HashSet<string>(excludeNames) : null;
            bool IsExcluded(Transform t)
            {
                if (excludeSet == null) return false;
                if (excludeSet.Contains(t.name)) return true;
                string trimmed = t.name.TrimStart('_');
                return excludeSet.Contains(trimmed);
            }

            if (recursive)
            {
                var rends = root.GetComponentsInChildren<Renderer>(true);
                foreach (var r in rends)
                {
                    if (r.transform == root) continue;
                    if (IsExcluded(r.transform)) continue;
                    AddEntry(r.transform);
                }
            }
            else
            {
                for (int i = 0; i < root.childCount; i++)
                {
                    var c = root.GetChild(i);
                    if (onlyWithRenderer && c.GetComponentInChildren<Renderer>(true) == null) continue;
                    if (IsExcluded(c)) continue;
                    AddEntry(c);
                }
            }

            _prepared = true;
            Debug.Log($"[AutoStackAnimator:{name}] Auto-collected {_entries.Count} entries (root={root.name}).");
        }

        /// <summary>
        /// 이름을 자식 중에서 찾음. 정확한 매칭 우선, 그 다음 0~8개 밑줄 접두사 변형 시도.
        /// </summary>
        private static Transform FindByNameWithUnderscores(Transform root, string name)
        {
            for (int u = 0; u <= 8; u++)
            {
                string candidate = (u == 0 ? "" : new string('_', u)) + name;
                // 직접 자식 우선
                for (int i = 0; i < root.childCount; i++)
                {
                    if (root.GetChild(i).name == candidate) return root.GetChild(i);
                }
            }
            // 재귀 탐색
            for (int u = 0; u <= 8; u++)
            {
                string candidate = (u == 0 ? "" : new string('_', u)) + name;
                var found = FindRecursive(root, candidate);
                if (found != null) return found;
            }
            return null;
        }

        private static Transform FindRecursive(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var r = FindRecursive(root.GetChild(i), name);
                if (r != null) return r;
            }
            return null;
        }

        private void AddEntry(Transform t)
        {
            Vector3 orig = t.position;
            _entries.Add(new Entry { t = t, originalPos = orig });
            t.position = orig + Vector3.up * startHeightOffset;
            t.gameObject.SetActive(false);
        }

        public void PlayStackAnimation()
        {
            if (!_prepared) Prepare();
            if (_running != null) StopCoroutine(_running);
            _running = StartCoroutine(StackCo());
        }

        private IEnumerator StackCo()
        {
            if (startDelay > 0f) yield return new WaitForSeconds(startDelay);

            // 적층 시작 — 효과음 1회 + (옵션) 배경음 구간 덕킹.
            if (stackClip != null && stackSound != null)
                stackSound.PlayOneShot(stackClip, stackVolume);
            if (duckBgmWhileStacking && BGMManager.Instance != null)
                BGMManager.Instance.DuckEnter();

            var delay = new WaitForSeconds(cellDelay);
            for (int i = 0; i < _entries.Count; i++)
            {
                StartCoroutine(FallOne(_entries[i]));
                yield return delay;
            }
            yield return new WaitForSeconds(fallDuration);
            _running = null;

            if (duckBgmWhileStacking && BGMManager.Instance != null)
                BGMManager.Instance.DuckExit();

            OnStackComplete?.Invoke();
        }

        private IEnumerator FallOne(Entry e)
        {
            Vector3 start = e.originalPos + Vector3.up * startHeightOffset;
            Vector3 end = e.originalPos;
            e.t.position = start;
            e.t.gameObject.SetActive(true);

            float elapsed = 0f;
            while (elapsed < fallDuration)
            {
                elapsed += Time.deltaTime;
                float u = Mathf.Clamp01(elapsed / fallDuration);
                float eased = 1f - (1f - u) * (1f - u); // EaseOutQuad
                e.t.position = Vector3.LerpUnclamped(start, end, eased);
                yield return null;
            }
            e.t.position = end;
        }

        public void ResetAndPrepare()
        {
            foreach (var e in _entries) if (e.t != null) e.t.position = e.originalPos;
            _entries.Clear();
            _prepared = false;
            Prepare();
        }

#if UNITY_EDITOR
        [ContextMenu("▶ Play (Runtime Only)")]
        private void EditorPlay()
        {
            if (!Application.isPlaying) { Debug.LogWarning("Play 모드에서만 가능."); return; }
            PlayStackAnimation();
        }
#endif
    }
}
