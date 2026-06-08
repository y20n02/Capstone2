#if UNITY_EDITOR
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;
using UnityEditor;
using UnityEditor.SceneManagement;
using Hanok.UI;
using Hanok.Interaction;

/// <summary>
/// 기단/기둥 망치 가이드 cue를 현재 열린 씬에 자동 셋업 (다른 PC 이식용).
/// 스크립트 + 버블 프리팹 + 망치 에셋만 옮긴 뒤, 대상 씬을 열고
/// 메뉴 "Tools/Hanok/Setup Hammer Cues" 실행 → 버블 프리팹 배치 + cue 배선 재현.
///
/// 버블은 대상 PC의 ActionButton을 복제하지 않고 패키지에 포함된 프리팹을 그대로 인스턴스화하므로,
/// 대상 PC의 UI가 조금 달라도 버블은 원본 그대로 나온다.
///
/// 전제(대상 씬에 같은 이름으로 존재해야 함): 3Phase_Floor, 5Phase_Pillar, HammerToggleUI,
///   AdaptationHandVideo, FloorHandVideo, AdaptationGuidePanel, FloorGuidePanel.
/// </summary>
public static class HammerCueAutoSetup
{
    const string ADAPT  = "Assets/09.Assets/UI/PerPhase/Adaptation/";
    const string PREFAB = "Assets/05.Prefabs/HammerCue/";

    [MenuItem("Tools/Hanok/Setup Hammer Cues (기단+기둥)")]
    public static void Setup()
    {
        var log = new StringBuilder();

        var summon    = AssetDatabase.LoadAssetAtPath<VideoClip>(ADAPT + "Hammer_summon.webm");
        var swingClip = AssetDatabase.LoadAssetAtPath<VideoClip>(ADAPT + "Hammer_swing.webm");
        if (summon == null || swingClip == null)
            log.AppendLine("⚠ 망치 영상 누락 (경로 확인): " + ADAPT);

        HammerModeController hm = null;
        foreach (var h in Object.FindObjectsByType<HammerModeController>(FindObjectsInactive.Include, FindObjectsSortMode.None)) { hm = h; break; }

        // ── 기단 (Adaptation) ──
        CreateBubble("AdaptationGuidePanel", "Hammer_wait",  PREFAB + "HammerBubble_Adapt_wait.prefab",  log);
        CreateBubble("AdaptationGuidePanel", "Hammer_swing", PREFAB + "HammerBubble_Adapt_swing.prefab", log);
        WireCue("3Phase_Floor", FindComp<FloorScaleController>("3Phase_Floor"), null, hm,
                "AdaptationHandVideo", "AdaptationGuidePanel", summon, swingClip, log);

        // ── 기둥 (Floor) ──
        CreateBubble("FloorGuidePanel", "Hammer_wait",  PREFAB + "HammerBubble_Floor_wait.prefab",  log);
        CreateBubble("FloorGuidePanel", "Hammer_swing", PREFAB + "HammerBubble_Floor_swing.prefab", log);
        WireCue("5Phase_Pillar", null, FindComp<PillarPhaseController>("5Phase_Pillar"), hm,
                "FloorHandVideo", "FloorGuidePanel", summon, swingClip, log);

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        log.Insert(0, "[HammerCueAutoSetup] 완료:\n");
        Debug.Log(log.ToString());
        EditorUtility.DisplayDialog("Hammer Cue Setup",
            "기단/기둥 망치 cue 셋업 완료.\n콘솔 로그 확인 후 Ctrl+S로 저장하세요.", "OK");
    }

    static void WireCue(string hostName, FloorScaleController floor, PillarPhaseController pillar,
                        HammerModeController hammerMode, string videoName, string panel,
                        VideoClip summon, VideoClip swing, StringBuilder log)
    {
        var host = FindGO(hostName);
        if (host == null) { log.AppendLine("✗ 호스트 없음: " + hostName); return; }
        var cue = host.GetComponent<AdaptationHammerCue>();
        if (cue == null) cue = host.AddComponent<AdaptationHammerCue>();

        MotionDemoVideo vid = null;
        foreach (var v in Object.FindObjectsByType<MotionDemoVideo>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (v.gameObject.name == videoName) { vid = v; break; }

        cue.floor            = floor;
        cue.pillar           = pillar;
        cue.hammerMode       = hammerMode;
        cue.triggerCount     = 2;
        cue.videoMotion      = vid;
        cue.videoPlayer      = vid != null ? vid.GetComponent<VideoPlayer>() : null;
        cue.videoGroup       = vid != null ? vid.GetComponent<CanvasGroup>() : null;
        cue.baseActionGroup  = FindCG(panel + "/ActionButton");
        cue.waitGroup        = FindCG(panel + "/Hammer_wait");
        cue.swingGroup       = FindCG(panel + "/Hammer_swing");
        cue.summonClip       = summon;
        cue.swingClip        = swing;
        cue.fadeDuration     = 0.4f;
        cue.betweenHold      = 0.1f;
        cue.loopBaseUntilTrigger = true;
        EditorUtility.SetDirty(cue);

        log.AppendLine($"✓ {hostName}: video={(vid != null ? "O" : "X")} base={(cue.baseActionGroup != null ? "O" : "X")} " +
                       $"wait={(cue.waitGroup != null ? "O" : "X")} swing={(cue.swingGroup != null ? "O" : "X")} " +
                       $"hammer={(hammerMode != null ? "O" : "X")} clips={((summon != null && swing != null) ? "O" : "X")}");
    }

    static void CreateBubble(string panelPath, string name, string prefabPath, StringBuilder log)
    {
        var panel = FindGO(panelPath);
        if (panel == null) { log.AppendLine("✗ 패널 없음: " + panelPath); return; }

        var existing = panel.transform.Find(name);
        if (existing != null) { log.AppendLine($"• 버블 이미 있음(재사용): {panelPath}/{name}"); return; }

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab == null) { log.AppendLine("✗ 프리팹 없음: " + prefabPath); return; }

        // instantiateInWorldSpace=false → 프리팹에 저장된 로컬 RectTransform(패널 기준 위치)을 그대로 유지
        var go = (GameObject)Object.Instantiate(prefab, panel.transform, false);
        go.name = name;
        EditorUtility.SetDirty(go);
        log.AppendLine($"✓ 버블 생성: {panelPath}/{name} (프리팹)");
    }

    // ── helpers ──
    static GameObject FindGO(string suffix)
    {
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (PathOf(t).EndsWith(suffix)) return t.gameObject;
        return null;
    }
    static CanvasGroup FindCG(string suffix) { var go = FindGO(suffix); return go != null ? go.GetComponent<CanvasGroup>() : null; }
    static T FindComp<T>(string suffix) where T : Component { var go = FindGO(suffix); return go != null ? go.GetComponent<T>() : null; }
    static string PathOf(Transform t) { string p = t.name; var x = t; while (x.parent != null) { x = x.parent; p = x.name + "/" + p; } return p; }
}
#endif
