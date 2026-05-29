#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using Hanok.Interaction;

/// <summary>
/// JuduPhase GameObject 자동 생성/셋업.
/// - hanok_controller/hanok_final/주두 그룹 탐색
/// - 첫 번째 주두 자식 → targetJudu, 나머지 → otherJudus
/// - HammerToggleUI / HammerModeController 와이어링
/// - HammerStrikeDetector.OnHammerStrike → JuduPhaseController.OnHammerTap 영속 리스너 추가
/// - ScenarioManager phase[7] (Roof enum) 에 JuduPhase 활성/HammerToggleUI 비활성 등록
/// 이미 셋업된 경우 idempotent.
/// </summary>
[InitializeOnLoad]
public static class JuduPhaseAutoSetup
{
    static JuduPhaseAutoSetup()
    {
        EditorApplication.delayCall += TrySetup;
    }

    [MenuItem("Tools/Hanok/Setup Judu Phase")]
    public static void TrySetup()
    {
        if (Application.isPlaying) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) { EditorApplication.delayCall += TrySetup; return; }

        var ctrl = FindOrCreateJuduPhase();
        if (ctrl == null) return;

        bool changed = false;
        changed |= WireJuduTargets(ctrl);
        changed |= WireHammerRefs(ctrl);
        changed |= WireLeapProvider(ctrl);
        changed |= WireScenarioManager(ctrl);
        changed |= WireHammerStrikeListener(ctrl);

        if (changed)
        {
            EditorUtility.SetDirty(ctrl);
            EditorSceneManager.MarkSceneDirty(ctrl.gameObject.scene);
            EditorSceneManager.SaveOpenScenes();
            Debug.Log("[JuduPhaseAutoSetup] JuduPhase 셋업 완료.");
        }
    }

    private static JuduPhaseController FindOrCreateJuduPhase()
    {
        var existing = Object.FindObjectsByType<JuduPhaseController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (existing != null && existing.Length > 0) return existing[0];

        // 새 GameObject 생성
        var go = new GameObject("JuduPhase");
        go.SetActive(false);
        Undo.RegisterCreatedObjectUndo(go, "Create JuduPhase");
        return go.AddComponent<JuduPhaseController>();
    }

    // 타겟 주두로 사용할 자식 이름. 못 찾으면 첫 번째 자식 사용.
    private const string PreferredTargetJuduName = "__7_3_Anchor";

    private static bool WireJuduTargets(JuduPhaseController ctrl)
    {
        bool changed = false;
        var juduGroup = GameObject.Find("hanok_controller/hanok_final/주두");
        if (juduGroup == null)
        {
            Debug.LogWarning("[JuduPhaseAutoSetup] '주두' 그룹을 찾을 수 없음. targetJudu 수동 설정 필요.");
            return false;
        }

        var children = new List<Transform>();
        foreach (Transform t in juduGroup.transform) children.Add(t);
        if (children.Count == 0) return false;

        // 선호 타겟 이름으로 우선 탐색
        Transform preferred = children.FirstOrDefault(t => t.name == PreferredTargetJuduName);
        if (preferred == null)
        {
            Debug.LogWarning($"[JuduPhaseAutoSetup] '{PreferredTargetJuduName}'를 찾을 수 없어 targetJudu 자동 변경을 건너뜀.");
            return false;
        }
        Transform desiredTarget = preferred;

        if (ctrl.targetJudu != desiredTarget)
        {
            ctrl.targetJudu = desiredTarget;
            changed = true;
        }

        // 나머지 주두들 = 타겟 제외 전체
        var others = new List<GameObject>();
        foreach (var t in children)
        {
            if (t == ctrl.targetJudu) continue;
            others.Add(t.gameObject);
        }
        if (ctrl.otherJudus == null || ctrl.otherJudus.Length != others.Count ||
            !others.SequenceEqual(ctrl.otherJudus))
        {
            ctrl.otherJudus = others.ToArray();
            changed = true;
        }
        return changed;
    }

    private static bool WireHammerRefs(JuduPhaseController ctrl)
    {
        bool changed = false;
        if (ctrl.hammerToggleUI == null || ctrl.hammerModeController == null)
        {
            var hmcAll = Resources.FindObjectsOfTypeAll<HammerModeController>();
            HammerModeController hmc = null;
            foreach (var c in hmcAll)
            {
                if (c.gameObject.scene.IsValid() && !EditorUtility.IsPersistent(c))
                {
                    hmc = c; break;
                }
            }
            if (hmc != null)
            {
                if (ctrl.hammerToggleUI == null) { ctrl.hammerToggleUI = hmc.gameObject; changed = true; }
                if (ctrl.hammerModeController == null) { ctrl.hammerModeController = hmc; changed = true; }
            }
        }
        return changed;
    }

    private static bool WireLeapProvider(JuduPhaseController ctrl)
    {
        if (ctrl.leapProvider != null) return false;
        var lp = Object.FindAnyObjectByType<Leap.LeapProvider>();
        if (lp != null) { ctrl.leapProvider = lp; return true; }
        return false;
    }

    private static bool WireScenarioManager(JuduPhaseController ctrl)
    {
        var sm = Object.FindAnyObjectByType<ScenarioManager>();
        if (sm == null || sm.phases == null || sm.phases.Length <= 7) return false;

        var phase7 = sm.phases[7]; // Roof enum slot
        bool changed = false;
        var act = new List<GameObject>(phase7.activateOnEnter ?? new GameObject[0]);
        if (!act.Contains(ctrl.gameObject)) { act.Add(ctrl.gameObject); changed = true; }
        phase7.activateOnEnter = act.ToArray();

        // phase[7]의 note 업데이트
        if (string.IsNullOrEmpty(phase7.note) || !phase7.note.Contains("주두"))
        {
            phase7.note = "7.  주두 회전 + 망치질로 끼움";
            changed = true;
        }

        if (changed) EditorUtility.SetDirty(sm);
        return changed;
    }

    private static bool WireHammerStrikeListener(JuduPhaseController ctrl)
    {
        // HammerStrikeDetector 찾기
        var detector = Object.FindAnyObjectByType<HammerStrikeDetector>(FindObjectsInactive.Include);
        if (detector == null) return false;

        // 영속 리스너 중복 체크
        int count = detector.OnHammerStrike.GetPersistentEventCount();
        for (int i = 0; i < count; i++)
        {
            if (detector.OnHammerStrike.GetPersistentTarget(i) == ctrl &&
                detector.OnHammerStrike.GetPersistentMethodName(i) == "OnHammerTap")
                return false;
        }

        UnityEventTools.AddVoidPersistentListener(detector.OnHammerStrike, ctrl.OnHammerTap);
        EditorUtility.SetDirty(detector);
        return true;
    }
}
#endif
