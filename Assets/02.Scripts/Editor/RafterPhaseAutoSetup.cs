#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Hanok.Interaction;

/// <summary>
/// Registers the existing RafterPhaseController as a ScenarioManager phase.
/// Intended order: Roof/Judu -> Rafter -> LayerBuild.
/// </summary>
[InitializeOnLoad]
public static class RafterPhaseAutoSetup
{
    static RafterPhaseAutoSetup()
    {
        EditorApplication.delayCall += TrySetup;
    }

    [MenuItem("Tools/Hanok/Setup Rafter Phase")]
    public static void TrySetup()
    {
        if (Application.isPlaying) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            EditorApplication.delayCall += TrySetup;
            return;
        }

        var ctrl = Object.FindAnyObjectByType<RafterPhaseController>(FindObjectsInactive.Include);
        if (ctrl == null)
        {
            Debug.LogWarning("[RafterPhaseAutoSetup] RafterPhaseController를 찾지 못했습니다. RafterPhase 오브젝트를 먼저 만들어주세요.");
            return;
        }

        var sm = Object.FindAnyObjectByType<ScenarioManager>(FindObjectsInactive.Include);
        if (sm == null)
        {
            Debug.LogWarning("[RafterPhaseAutoSetup] ScenarioManager를 찾지 못했습니다.");
            return;
        }

        bool changed = false;
        changed |= EnsureRafterPhaseExists(sm);
        changed |= WireRafterPhase(sm, ctrl.gameObject);

        if (changed)
        {
            EditorUtility.SetDirty(sm);
            EditorUtility.SetDirty(ctrl);
            EditorSceneManager.MarkSceneDirty(sm.gameObject.scene);
            EditorSceneManager.SaveOpenScenes();
            Debug.Log("[RafterPhaseAutoSetup] RafterPhase를 ScenarioManager에 등록했습니다.");
        }
    }

    private static bool EnsureRafterPhaseExists(ScenarioManager sm)
    {
        if (sm.phases == null || sm.phases.Length == 0)
        {
            Debug.LogWarning("[RafterPhaseAutoSetup] ScenarioManager.phases가 비어 있습니다. Initialize Phases를 먼저 실행해주세요.");
            return false;
        }

        for (int i = 0; i < sm.phases.Length; i++)
        {
            if (sm.phases[i] != null && sm.phases[i].phase == ScenarioManager.ScenarioPhase.Rafter)
                return false;
        }

        int roofIndex = FindPhaseIndex(sm, ScenarioManager.ScenarioPhase.Roof);
        int insertAt = roofIndex >= 0 ? roofIndex + 1 : Mathf.Min(8, sm.phases.Length);

        var newPhases = new ScenarioManager.PhaseConfig[sm.phases.Length + 1];
        for (int i = 0; i < insertAt; i++)
            newPhases[i] = sm.phases[i];

        newPhases[insertAt] = new ScenarioManager.PhaseConfig
        {
            phase = ScenarioManager.ScenarioPhase.Rafter,
            note = "7.5 서까래 적층 - Swipe",
            activateOnEnter = new GameObject[0],
            deactivateOnEnter = new GameObject[0],
            onEnter = new UnityEngine.Events.UnityEvent(),
            onExit = new UnityEngine.Events.UnityEvent()
        };

        for (int i = insertAt; i < sm.phases.Length; i++)
            newPhases[i + 1] = sm.phases[i];

        sm.phases = newPhases;
        return true;
    }

    private static bool WireRafterPhase(ScenarioManager sm, GameObject rafterPhase)
    {
        bool changed = false;
        int rafterIndex = FindPhaseIndex(sm, ScenarioManager.ScenarioPhase.Rafter);
        if (rafterIndex < 0) return false;

        var phase = sm.phases[rafterIndex];
        var active = new List<GameObject>(phase.activateOnEnter ?? new GameObject[0]);
        if (!active.Contains(rafterPhase))
        {
            active.Add(rafterPhase);
            phase.activateOnEnter = active.ToArray();
            changed = true;
        }

        if (string.IsNullOrEmpty(phase.note) || !phase.note.Contains("서까래"))
        {
            phase.note = "7.5 서까래 적층 - Swipe";
            changed = true;
        }

        for (int i = 0; i < sm.phases.Length; i++)
        {
            if (sm.phases[i] == null || sm.phases[i].deactivateOnEnter == null) continue;

            var inactive = new List<GameObject>(sm.phases[i].deactivateOnEnter);
            if (inactive.RemoveAll(go => go == rafterPhase) > 0)
            {
                sm.phases[i].deactivateOnEnter = inactive.ToArray();
                changed = true;
            }
        }

        return changed;
    }

    private static int FindPhaseIndex(ScenarioManager sm, ScenarioManager.ScenarioPhase phase)
    {
        if (sm.phases == null) return -1;

        for (int i = 0; i < sm.phases.Length; i++)
        {
            if (sm.phases[i] != null && sm.phases[i].phase == phase)
                return i;
        }

        return -1;
    }
}
#endif
