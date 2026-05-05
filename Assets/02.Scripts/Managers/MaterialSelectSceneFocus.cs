using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Hides background scene objects during MaterialSelect so the selector reads
/// like a focused presentation screen instead of showing the whole hanok stage.
/// </summary>
public class MaterialSelectSceneFocus : MonoBehaviour
{
    [Header("Phase")]
    public ScenarioManager.ScenarioPhase focusPhase = ScenarioManager.ScenarioPhase.MaterialSelect;

    [Header("Scene Objects")]
    [Tooltip("Objects to hide while choosing materials. Add hanok_final, completed hanok roots, or scenery roots here.")]
    public GameObject[] hideDuringFocus;

    [Tooltip("Objects to keep visible while choosing materials, such as floor base, showcase pillar, lotus props, or material UI.")]
    public GameObject[] showDuringFocus;

    [Header("Camera")]
    public Camera targetCamera;
    public bool configureCameraBackground = true;
    public Color focusBackgroundColor = new Color(0.025f, 0.035f, 0.04f, 1f);

    [Header("Debug")]
    public bool logTransitions = false;

    private readonly Dictionary<GameObject, bool> _originalActive = new Dictionary<GameObject, bool>();
    private bool _hasCaptured;
    private CameraClearFlags _originalClearFlags;
    private Color _originalBackgroundColor;

    private void Awake()
    {
        if (targetCamera == null) targetCamera = Camera.main;
        CaptureOriginalState();
    }

    private void OnEnable()
    {
        ScenarioManager.OnPhaseChanged += HandlePhaseChanged;
    }

    private void OnDisable()
    {
        ScenarioManager.OnPhaseChanged -= HandlePhaseChanged;
        RestoreOriginalState();
    }

    private void HandlePhaseChanged(ScenarioManager.ScenarioPhase phase)
    {
        bool focused = phase == focusPhase;
        if (logTransitions) Debug.Log($"[MaterialSelectSceneFocus] Focus {(focused ? "on" : "off")} for {phase}");

        if (focused) ApplyFocus();
        else RestoreOriginalState();
    }

    [ContextMenu("Apply Focus Now")]
    public void ApplyFocus()
    {
        CaptureOriginalState();

        SetObjectsActive(hideDuringFocus, false);
        SetObjectsActive(showDuringFocus, true);

        if (configureCameraBackground && targetCamera != null)
        {
            targetCamera.clearFlags = CameraClearFlags.SolidColor;
            targetCamera.backgroundColor = focusBackgroundColor;
        }
    }

    [ContextMenu("Restore Original State")]
    public void RestoreOriginalState()
    {
        if (_hasCaptured)
        {
            foreach (KeyValuePair<GameObject, bool> pair in _originalActive)
            {
                if (pair.Key != null) pair.Key.SetActive(pair.Value);
            }
        }

        if (configureCameraBackground && targetCamera != null)
        {
            targetCamera.clearFlags = _originalClearFlags;
            targetCamera.backgroundColor = _originalBackgroundColor;
        }
    }

    private void CaptureOriginalState()
    {
        if (_hasCaptured) return;
        _hasCaptured = true;

        CaptureObjects(hideDuringFocus);
        CaptureObjects(showDuringFocus);

        if (targetCamera != null)
        {
            _originalClearFlags = targetCamera.clearFlags;
            _originalBackgroundColor = targetCamera.backgroundColor;
        }
    }

    private void CaptureObjects(GameObject[] objects)
    {
        if (objects == null) return;

        for (int i = 0; i < objects.Length; i++)
        {
            GameObject go = objects[i];
            if (go == null || _originalActive.ContainsKey(go)) continue;
            _originalActive.Add(go, go.activeSelf);
        }
    }

    private static void SetObjectsActive(GameObject[] objects, bool active)
    {
        if (objects == null) return;

        for (int i = 0; i < objects.Length; i++)
        {
            if (objects[i] != null) objects[i].SetActive(active);
        }
    }

    [ContextMenu("Auto Fill Common Background Roots")]
    public void AutoFillCommonBackgroundRoots()
    {
        var matches = new List<GameObject>();
        string[] keywords =
        {
            "hanok_final",
            "한옥",
            "완성",
            "AssemblySequencer",
            "Roof",
            "Bracket"
        };

        GameObject[] allObjects = FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < allObjects.Length; i++)
        {
            GameObject go = allObjects[i];
            if (go == null || go.transform.parent != null) continue;

            for (int k = 0; k < keywords.Length; k++)
            {
                if (go.name.IndexOf(keywords[k], System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (!matches.Contains(go) && go != gameObject) matches.Add(go);
                break;
            }
        }

        hideDuringFocus = matches.ToArray();
        Debug.Log($"[MaterialSelectSceneFocus] Auto-filled {hideDuringFocus.Length} background root(s). Check the list before playing.");

#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
#endif
    }
}
