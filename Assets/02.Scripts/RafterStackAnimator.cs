using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
#if UNITY_EDITOR
using UnityEditor;
#endif

public class RafterStackAnimator : MonoBehaviour
{
    [Header("Data")]
    [Tooltip("RafterStackOrder.csv (order,group,item)")]
    [SerializeField] private TextAsset orderCsv;

    [Tooltip("탐색 시작 루트. 비워두면 GameObject.Find로 그룹을 탐색합니다.")]
    [SerializeField] private Transform searchRoot;

    [Header("Motion")]
    [Tooltip("시작 시 서까래가 위로 띄워질 높이 (m). 임시값, 추후 조절.")]
    [SerializeField] private float startHeightOffset = 2.0f;

    [Tooltip("n번째와 n+1번째 서까래 등장 사이의 시간차 (초).")]
    [SerializeField] private float cellDelay = 0.02f;

    [Tooltip("한 서까래가 시작 위치에서 제자리에 도달할 때까지의 시간 (초).")]
    [SerializeField] private float fallDuration = 0.3f;

    [Tooltip("Awake 시 자동으로 캐싱 + 위로 이동 + 비활성화.")]
    [SerializeField] private bool prepareOnAwake = true;

    [Header("Events")]
    [Tooltip("모든 서까래 낙하 완료 후 발사 (페이즈 전환 등에 연결).")]
    public UnityEvent OnStackAnimationComplete;

    [Header("Debug")]
    [Tooltip("이 키를 누르면 PlayStackAnimation() 실행. None이면 비활성.")]
    [SerializeField] private KeyCode debugTriggerKey = KeyCode.R;

    private struct Entry
    {
        public Transform t;
        public Vector3 originalPos;
    }

    private readonly List<Entry> _entries = new List<Entry>();
    private bool _prepared;
    private Coroutine _running;

    private void Awake()
    {
        if (prepareOnAwake) Prepare();
    }

    private void Update()
    {
        if (debugTriggerKey != KeyCode.None && Input.GetKeyDown(debugTriggerKey))
        {
            Debug.Log($"[RafterStackAnimator] Debug key '{debugTriggerKey}' pressed — PlayStackAnimation()");
            PlayStackAnimation();
        }
    }

    public void Prepare()
    {
        if (_prepared) return;
        if (orderCsv == null)
        {
            Debug.LogError("[RafterStackAnimator] orderCsv 미지정");
            return;
        }

        _entries.Clear();
        var lines = orderCsv.text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim('\r', ' ', '\t');
            if (line.Length == 0) continue;
            if (i == 0 && line.StartsWith("order")) continue;

            var parts = line.Split(',');
            if (parts.Length < 2) continue;

            string groupName = parts[1].Trim();
            string itemName = parts.Length > 2 ? parts[2].Trim() : "";
            if (groupName.Length == 0) continue;

            Transform groupT = FindByName(searchRoot, groupName);
            if (groupT == null)
            {
                Debug.LogWarning($"[RafterStackAnimator] 그룹 못 찾음: {groupName} (line {i + 1})");
                continue;
            }

            Transform target;
            if (itemName.Length == 0)
            {
                target = groupT;
            }
            else
            {
                target = FindItemUnderGroup(groupT, itemName);
                if (target == null)
                {
                    Debug.LogWarning($"[RafterStackAnimator] {groupName} 하위에서 못 찾음: {itemName} (line {i + 1})");
                    continue;
                }
            }

            Vector3 orig = target.position;
            _entries.Add(new Entry { t = target, originalPos = orig });

            target.position = orig + Vector3.up * startHeightOffset;
            target.gameObject.SetActive(false);
        }

        _prepared = true;
        Debug.Log($"[RafterStackAnimator] Prepared {_entries.Count} entries.");
    }

    public void PlayStackAnimation()
    {
        if (!_prepared) Prepare();
        if (_running != null) StopCoroutine(_running);
        _running = StartCoroutine(StackCo());
    }

    private IEnumerator StackCo()
    {
        var delay = new WaitForSeconds(cellDelay);
        for (int i = 0; i < _entries.Count; i++)
        {
            StartCoroutine(FallOne(_entries[i]));
            yield return delay;
        }
        // 마지막 서까래가 낙하 완료될 때까지 대기 후 이벤트 발사
        yield return new WaitForSeconds(fallDuration);
        _running = null;
        OnStackAnimationComplete?.Invoke();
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
            float eased = 1f - (1f - u) * (1f - u); // EaseOutQuad, no bounce
            e.t.position = Vector3.LerpUnclamped(start, end, eased);
            yield return null;
        }
        e.t.position = end;
    }

#if UNITY_EDITOR
    private double _editorAnimStart;

    [ContextMenu("▶ Test In Editor (No Play)")]
    private void TestInEditor()
    {
        if (Application.isPlaying)
        {
            Debug.LogWarning("[RafterStackAnimator] Play 모드에서는 R 키를 사용하세요.");
            return;
        }
        if (orderCsv == null)
        {
            Debug.LogError("[RafterStackAnimator] orderCsv 미지정");
            return;
        }

        // 에디터 테스트는 매번 강제로 재초기화 (씬 상태나 핫리로드 이슈 회피)
        EditorApplication.update -= EditorAnimUpdate;
        foreach (var e in _entries)
        {
            if (e.t != null) e.t.position = e.originalPos;
        }
        _entries.Clear();
        _prepared = false;

        Prepare();

        if (_entries.Count == 0)
        {
            Debug.LogWarning($"[RafterStackAnimator] 캐싱된 엔트리가 없습니다. orderCsv={(orderCsv != null ? orderCsv.name : "null")}, searchRoot={(searchRoot != null ? searchRoot.name : "null")}");
            return;
        }

        _editorAnimStart = EditorApplication.timeSinceStartup;
        EditorApplication.update -= EditorAnimUpdate;
        EditorApplication.update += EditorAnimUpdate;
        Debug.Log("[RafterStackAnimator] Editor 테스트 시작.");
    }

    [ContextMenu("Reset Positions (Restore Original)")]
    private void ResetPositions()
    {
        EditorApplication.update -= EditorAnimUpdate;
        foreach (var e in _entries)
        {
            if (e.t == null) continue;
            e.t.position = e.originalPos;
            e.t.gameObject.SetActive(true);
        }
        _entries.Clear();
        _prepared = false;
        SceneView.RepaintAll();
        Debug.Log("[RafterStackAnimator] 위치/활성 상태 복원.");
    }

    private void EditorAnimUpdate()
    {
        double now = EditorApplication.timeSinceStartup;
        double elapsed = now - _editorAnimStart;

        bool anyPending = false;
        for (int i = 0; i < _entries.Count; i++)
        {
            var e = _entries[i];
            if (e.t == null) continue;

            double startTime = i * cellDelay;
            double endTime = startTime + fallDuration;

            if (elapsed < startTime)
            {
                anyPending = true;
                continue;
            }

            if (!e.t.gameObject.activeSelf) e.t.gameObject.SetActive(true);

            Vector3 startPos = e.originalPos + Vector3.up * startHeightOffset;
            Vector3 endPos = e.originalPos;

            if (elapsed >= endTime)
            {
                e.t.position = endPos;
            }
            else
            {
                float u = (float)((elapsed - startTime) / fallDuration);
                float eased = 1f - (1f - u) * (1f - u);
                e.t.position = Vector3.LerpUnclamped(startPos, endPos, eased);
                anyPending = true;
            }
        }

        SceneView.RepaintAll();

        if (!anyPending)
        {
            EditorApplication.update -= EditorAnimUpdate;
            Debug.Log("[RafterStackAnimator] Editor 테스트 완료.");
        }
    }

    private void OnDisable()
    {
        EditorApplication.update -= EditorAnimUpdate;
    }
#endif

    // 그룹 직접 자식 우선 → 못 찾으면 재귀 탐색. 언더스코어 prefix (0~6개) 변형도 모두 시도.
    private static Transform FindItemUnderGroup(Transform groupT, string itemName)
    {
        // 직접 자식부터 (가장 흔한 케이스: groupT.____1 형태)
        for (int u = 0; u <= 8; u++)
        {
            string candidate = (u == 0 ? "" : new string('_', u)) + itemName;
            for (int i = 0; i < groupT.childCount; i++)
            {
                if (groupT.GetChild(i).name == candidate) return groupT.GetChild(i);
            }
        }
        // 재귀 탐색 (자식의 자식까지)
        for (int u = 0; u <= 8; u++)
        {
            string candidate = (u == 0 ? "" : new string('_', u)) + itemName;
            var found = FindByName(groupT, candidate);
            if (found != null && found != groupT) return found;
        }
        return null;
    }

    private static Transform FindByName(Transform root, string name)
    {
        if (root == null)
        {
            var go = GameObject.Find(name);
            return go != null ? go.transform : null;
        }
        if (root.name == name) return root;
        for (int i = 0; i < root.childCount; i++)
        {
            var found = FindByName(root.GetChild(i), name);
            if (found != null) return found;
        }
        return null;
    }
}
