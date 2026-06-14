#if UNITY_EDITOR
using System.Text;
using UnityEngine;
using UnityEngine.VFX;
using UnityEditor;
using UnityEditor.SceneManagement;
using Hanok.Interaction;

/// <summary>
/// 창방(Changbang) 망치 VFX를 현재 열린 씬에 자동 셋업 (다른 PC 이식용).
/// 스크립트(ChangbangController) + 이 파일 + VFX 프리팹 2개 + HitVFX.vfx 만 옮긴 뒤,
/// 창방 페이즈가 있는 씬을 열고 메뉴 "Tools/Hanok/Setup Changbang VFX" 실행.
///
/// 하는 일:
///  - ChangbangPhase(ChangbangController가 붙은 오브젝트) 아래에
///    PlayerHammer_vfx / AutoHammer_vfx 프리팹을 배치(없으면 생성)
///  - ChangbangController.playerHitVfx / autoBeatVfx 에 연결
///  - VFX initialEventName="" (진입 시 자동발동 방지)
///
/// 전제: 대상 씬에 ChangbangController(창방 페이즈)가 있어야 함. HitVFX.vfx 가 프로젝트에 있어야 함.
/// </summary>
public static class ChangbangVfxAutoSetup
{
    const string PREFAB = "Assets/05.Prefabs/ChangbangVfx/";

    [MenuItem("Tools/Hanok/Setup Changbang VFX")]
    public static void Setup()
    {
        var log = new StringBuilder();

        ChangbangController ctrl = null;
        foreach (var c in Object.FindObjectsByType<ChangbangController>(FindObjectsInactive.Include, FindObjectsSortMode.None)) { ctrl = c; break; }
        if (ctrl == null)
        {
            EditorUtility.DisplayDialog("Changbang VFX", "씬에서 ChangbangController를 못 찾았습니다.\n창방 페이즈가 있는 씬을 열고 다시 실행하세요.", "OK");
            return;
        }
        var host = ctrl.gameObject;

        var player = EnsureVfx(host.transform, "PlayerHammer_vfx", PREFAB + "PlayerHammer_vfx.prefab", log);
        var auto   = EnsureVfx(host.transform, "AutoHammer_vfx",   PREFAB + "AutoHammer_vfx.prefab",   log);

        ctrl.playerHitVfx = player;
        ctrl.autoBeatVfx  = auto;
        // 타이밍 오프셋 기본값 (망치 타점에 맞춰 인스펙터에서 조절)
        ctrl.autoVfxOffset = 0f;
        ctrl.playerVfxOffset = 0f;
        EditorUtility.SetDirty(ctrl);
        EditorSceneManager.MarkSceneDirty(host.scene);

        log.AppendLine($"ChangbangController='{host.name}' playerHitVfx={(player != null ? "O" : "X")} autoBeatVfx={(auto != null ? "O" : "X")}");
        Debug.Log("[ChangbangVfxAutoSetup] 완료:\n" + log);
        EditorUtility.DisplayDialog("Changbang VFX",
            "창방 VFX 셋업 완료.\n콘솔 로그 확인 후 Ctrl+S로 저장하세요.", "OK");
    }

    static VisualEffect EnsureVfx(Transform parent, string name, string prefabPath, StringBuilder log)
    {
        GameObject go;
        var existing = parent.Find(name);
        if (existing != null) { go = existing.gameObject; log.AppendLine($"• 재사용: {name}"); }
        else
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null) { log.AppendLine("✗ 프리팹 없음: " + prefabPath); return null; }
            go = (GameObject)Object.Instantiate(prefab, parent, false); // 로컬 transform(위치) 유지
            go.name = name;
            log.AppendLine($"✓ 생성: {name} (프리팹)");
        }
        var ve = go.GetComponent<VisualEffect>();
        if (ve != null) { ve.initialEventName = ""; ve.Stop(); }   // 진입 시 자동발동 방지
        EditorUtility.SetDirty(go);
        return ve;
    }
}
#endif
