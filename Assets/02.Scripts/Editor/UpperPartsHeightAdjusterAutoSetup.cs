#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using Hanok.Interaction;

/// <summary>
/// UpperPartsHeightAdjuster 자동 셋업:
/// - HanokLayout GameObject 생성/탐색
/// - pillarRoot = hanok_final/기둥 자동 와이어링
/// - hanok_final 자식 중 "하부 부재" 제외한 나머지 → upperParts 배열
/// - PillarPhaseController.onScaleLocked → ApplyPillarHeightDelta 영속 리스너 자동 추가
/// 이미 셋업된 항목은 idempotent (덮어쓰기 X).
/// </summary>
[InitializeOnLoad]
public static class UpperPartsHeightAdjusterAutoSetup
{
    // 기둥 높이가 변해도 따라가지 않는 하부/독립 부재들 — upperParts에서 제외
    private static readonly HashSet<string> ExcludedNames = new HashSet<string>
    {
        "기단",        // 기단 (foundation platform)
        "주초",        // 주초 (column base stones)
        "기둥",        // 기둥 (pillar — 자기 자신, 보정 대상 아님)
        "바닥",        // 바닥 (ground floor)
        "대청마루",    // 대청마루 (main hall floor — 기단 위에 직접)
    };

    static UpperPartsHeightAdjusterAutoSetup()
    {
        EditorApplication.delayCall += TrySetup;
    }

    [MenuItem("Tools/Hanok/Setup Upper Parts Height Adjuster")]
    public static void TrySetup()
    {
        if (Application.isPlaying) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            EditorApplication.delayCall += TrySetup;
            return;
        }

        bool changed = false;

        // 1) HanokLayout GameObject 찾기/생성
        var layoutGO = FindInActiveScene("HanokLayout");
        if (layoutGO == null)
        {
            layoutGO = new GameObject("HanokLayout");
            Undo.RegisterCreatedObjectUndo(layoutGO, "Create HanokLayout");
            changed = true;
        }
        var adjuster = layoutGO.GetComponent<UpperPartsHeightAdjuster>();
        if (adjuster == null)
        {
            adjuster = layoutGO.AddComponent<UpperPartsHeightAdjuster>();
            changed = true;
        }

        // 2) pillarRoot = hanok_final/기둥
        var hanokFinal = GameObject.Find("hanok_controller/hanok_final");
        if (hanokFinal == null)
        {
            Debug.LogWarning("[UpperPartsHeightAdjusterAutoSetup] 'hanok_controller/hanok_final' 을 찾을 수 없음.");
            if (changed) SaveScene(layoutGO);
            return;
        }
        var pillarTr = hanokFinal.transform.Find("기둥");
        if (pillarTr != null && adjuster.pillarRoot != pillarTr)
        {
            adjuster.pillarRoot = pillarTr;
            changed = true;
        }

        // 안전 기본값 강제 — Awake 캐시 OFF, Phase 진입 시 캐시 ON
        if (adjuster.captureOnAwake)
        {
            adjuster.captureOnAwake = false;
            changed = true;
        }
        if (!adjuster.autoCaptureOnPhaseEnter)
        {
            adjuster.autoCaptureOnPhaseEnter = true;
            changed = true;
        }
        if (adjuster.captureOnPhaseEnter != ScenarioManager.ScenarioPhase.Floor)
        {
            adjuster.captureOnPhaseEnter = ScenarioManager.ScenarioPhase.Floor;
            changed = true;
        }

        // 3) upperParts 자동 수집 — 하부 부재 제외
        var upperParts = new List<Transform>();
        foreach (Transform t in hanokFinal.transform)
        {
            if (ExcludedNames.Contains(t.name)) continue;
            upperParts.Add(t);
        }
        if (!ArrayEquals(adjuster.upperParts, upperParts))
        {
            adjuster.upperParts = upperParts.ToArray();
            changed = true;
        }

        // 4) PillarPhaseController.onScaleLocked → adjuster.ApplyPillarHeightDelta 영속 리스너 자동 제거
        //    scene에 저장된 pillar scale과 designed scale이 매치 안 될 때 부재가 잘못 튕기는 문제 회피
        var ppc = Object.FindAnyObjectByType<PillarPhaseController>(FindObjectsInactive.Include);
        if (ppc != null && ppc.onScaleLocked != null)
        {
            int evtCount = ppc.onScaleLocked.GetPersistentEventCount();
            for (int i = evtCount - 1; i >= 0; i--)
            {
                if (ppc.onScaleLocked.GetPersistentTarget(i) == adjuster &&
                    ppc.onScaleLocked.GetPersistentMethodName(i) == "ApplyPillarHeightDelta")
                {
                    UnityEventTools.RemovePersistentListener(ppc.onScaleLocked, i);
                    EditorUtility.SetDirty(ppc);
                    changed = true;
                    Debug.Log("[UpperPartsHeightAdjusterAutoSetup] PillarPhaseController.onScaleLocked → ApplyPillarHeightDelta 자동 연결 제거 (잘못된 baseline 문제로).");
                }
            }
        }

        // autoCaptureOnPhaseEnter도 OFF로 (자동 shift 끄기)
        if (adjuster.autoCaptureOnPhaseEnter)
        {
            adjuster.autoCaptureOnPhaseEnter = false;
            changed = true;
        }

        if (changed)
        {
            EditorUtility.SetDirty(adjuster);
            EditorSceneManager.MarkSceneDirty(layoutGO.scene);
            EditorSceneManager.SaveOpenScenes();
            Debug.Log($"[UpperPartsHeightAdjusterAutoSetup] 셋업 완료 (upperParts {adjuster.upperParts.Length}개)");
        }
    }

    private static void SaveScene(GameObject anyInScene)
    {
        EditorSceneManager.MarkSceneDirty(anyInScene.scene);
        EditorSceneManager.SaveOpenScenes();
    }

    private static GameObject FindInActiveScene(string name)
    {
        var all = Resources.FindObjectsOfTypeAll<GameObject>();
        return all.FirstOrDefault(g => g.name == name && g.scene.IsValid() && !EditorUtility.IsPersistent(g));
    }

    private static bool ArrayEquals(Transform[] a, List<Transform> b)
    {
        if (a == null) return b.Count == 0;
        if (a.Length != b.Count) return false;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }
}
#endif
