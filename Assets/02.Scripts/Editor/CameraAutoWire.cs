
#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using Unity.Cinemachine;
using Hanok.Camera;
using Hanok.Managers;
using System.Reflection;

/// <summary>
/// CameraManager의 phaseCameraMap을 씬의 VirtualCamera 이름으로 자동 연결하는 에디터 유틸.
/// CameraManager 인스펙터 상단 버튼 또는 메뉴 Tools > Hanok > Wire Cameras 로 실행.
/// </summary>
[CustomEditor(typeof(CameraManager))]
public class CameraAutoWireEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("── 자동 연결 ──────────────────", EditorStyles.boldLabel);

        if (GUILayout.Button("🎥 Phase 카메라 자동 연결 (phaseCameraMap)", GUILayout.Height(36)))
            WirePhaseCameras((CameraManager)target);

        if (GUILayout.Button("🔭 State 카메라 자동 연결 (stateCameraMap)", GUILayout.Height(36)))
            WireStateCameras((CameraManager)target);
    }

    // ─────────────────────────────────────────────────────────────
    // Phase → Camera 매핑 테이블 (ScenarioPhase 이름 → VC 오브젝트 이름)
    // ─────────────────────────────────────────────────────────────
    private static readonly (ScenarioManager.ScenarioPhase phase, string vcName)[] PhaseMap =
    {
        (ScenarioManager.ScenarioPhase.Prologue,         "VC_Intro"),
        (ScenarioManager.ScenarioPhase.Intro,            "VC_Intro"),
        (ScenarioManager.ScenarioPhase.Adaptation,       "VC_Material"),
        (ScenarioManager.ScenarioPhase.MaterialSelect,   "VC_Material"),
        (ScenarioManager.ScenarioPhase.Floor,            "VC_Foundation_Top"),
        (ScenarioManager.ScenarioPhase.Pillar,           "VC_Pillar_Low"),
        (ScenarioManager.ScenarioPhase.Bracket,          "VC_Assembly_Side"),
        (ScenarioManager.ScenarioPhase.Roof,             "VC_Eave_Work"),
        (ScenarioManager.ScenarioPhase.Rafter,           "VC_Rafter"),
        (ScenarioManager.ScenarioPhase.Wall,             "VC_WallPlaster"),
        (ScenarioManager.ScenarioPhase.LayerBuild,       "VC_Complete_Wide"),
        (ScenarioManager.ScenarioPhase.BorrowedScenery,  "VC_ChaGyeong_Path"),
        (ScenarioManager.ScenarioPhase.Review,           "VC_Final_Orbit"),
        // 미구현 단계는 카메라 미할당 (Daedulbo/Soro/Nabijang/Marudori/TileSelect/TilePlace/MaruTile/Changhoji/Nangan/Ending)
    };

    private static void WirePhaseCameras(CameraManager manager)
    {
        Undo.RecordObject(manager, "Auto-Wire Phase Cameras");

        // Reflection으로 private SerializedField 접근
        var field = typeof(CameraManager).GetField("phaseCameraMap",
            BindingFlags.NonPublic | BindingFlags.Instance);
        if (field == null)
        {
            Debug.LogError("[CameraAutoWire] phaseCameraMap 필드를 찾을 수 없습니다.");
            return;
        }

        // 씬의 모든 CinemachineCamera 수집 (이름 → 오브젝트 딕셔너리)
        var allVCams = Object.FindObjectsByType<CinemachineCamera>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        var vcDict = new System.Collections.Generic.Dictionary<string, CinemachineCamera>();
        foreach (var vc in allVCams)
            if (!vcDict.ContainsKey(vc.name)) vcDict[vc.name] = vc;

        // 매핑 배열 생성
        var entries = new CameraManager.PhaseCameraEntry[PhaseMap.Length];
        int wired = 0, missing = 0;
        for (int i = 0; i < PhaseMap.Length; i++)
        {
            entries[i].phase = PhaseMap[i].phase;
            if (vcDict.TryGetValue(PhaseMap[i].vcName, out var vc))
            {
                entries[i].virtualCamera = vc;
                wired++;
            }
            else
            {
                Debug.LogWarning($"[CameraAutoWire] '{PhaseMap[i].vcName}' 카메라를 씬에서 찾지 못했습니다. (Phase: {PhaseMap[i].phase})");
                missing++;
            }
        }

        field.SetValue(manager, entries);
        EditorUtility.SetDirty(manager);

        Debug.Log($"[CameraAutoWire] phaseCameraMap 연결 완료 — {wired}개 연결, {missing}개 누락");
        EditorUtility.DisplayDialog("자동 연결 완료",
            $"phaseCameraMap 자동 연결 완료!\n연결됨: {wired}개\n누락: {missing}개\n\nCtrl+S로 씬 저장하세요.", "OK");
    }

    private static void WireStateCameras(CameraManager manager)
    {
        Undo.RecordObject(manager, "Auto-Wire State Cameras");

        var field = typeof(CameraManager).GetField("stateCameraMap",
            BindingFlags.NonPublic | BindingFlags.Instance);
        if (field == null)
        {
            Debug.LogError("[CameraAutoWire] stateCameraMap 필드를 찾을 수 없습니다.");
            return;
        }

        var allVCams = Object.FindObjectsByType<CinemachineCamera>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        var vcDict = new System.Collections.Generic.Dictionary<string, CinemachineCamera>();
        foreach (var vc in allVCams) if (!vcDict.ContainsKey(vc.name)) vcDict[vc.name] = vc;

        // State 매핑 테이블 (필요시 확장)
        var stateMap = new (GameManager.HanokState state, string vcName)[]
        {
            (GameManager.HanokState.Intro,        "VC_Intro"),
            (GameManager.HanokState.Building,     "VC_Pillar_Wide"),
            (GameManager.HanokState.Detailing,    "VC_Assembly_Side"),
            (GameManager.HanokState.InteriorView, "VC_Final_Orbit"),
        };

        var entries = new CameraManager.StateCameraEntry[stateMap.Length];
        int wired = 0;
        for (int i = 0; i < stateMap.Length; i++)
        {
            entries[i].state = stateMap[i].state;
            if (vcDict.TryGetValue(stateMap[i].vcName, out var vc))
            {
                entries[i].virtualCamera = vc;
                wired++;
            }
        }

        field.SetValue(manager, entries);
        EditorUtility.SetDirty(manager);
        Debug.Log($"[CameraAutoWire] stateCameraMap 연결 완료 — {wired}개");
        EditorUtility.DisplayDialog("자동 연결 완료",
            $"stateCameraMap 자동 연결 완료!\n연결됨: {wired}개\n\nCtrl+S로 씬 저장하세요.", "OK");
    }
}

// ─────────────────────────────────────────────────────────────────────────────
// 메뉴 경로로도 실행 가능
// ─────────────────────────────────────────────────────────────────────────────
public static class CameraAutoWireMenu
{
    [MenuItem("Tools/Hanok/Wire Phase Cameras")]
    public static void WirePhaseCamerasMenu()
    {
        var manager = Object.FindFirstObjectByType<CameraManager>();
        if (manager == null) { Debug.LogError("[CameraAutoWire] 씬에 CameraManager가 없습니다."); return; }

        // 리플렉션으로 내부 메서드 호출 (에디터 클래스 재사용)
        var method = typeof(CameraAutoWireEditor).GetMethod("WirePhaseCameras",
            BindingFlags.NonPublic | BindingFlags.Static);
        method?.Invoke(null, new object[] { manager });
    }
}
#endif
