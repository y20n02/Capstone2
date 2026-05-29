#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Hanok.Interaction;

/// <summary>
/// ChangbangHitZone에 누적된 HitZoneRing / TelegraphRing / ImpactRing_n 자식들 일괄 정리.
/// [ExecuteAlways] + 재컴파일로 ring이 매번 새로 생성된 채 누적되어 30+ 개가 쌓이는 문제 해결.
/// 컴파일 끝나면 1회 자동 실행 + 메뉴에서도 호출 가능.
/// </summary>
[InitializeOnLoad]
public static class ChangbangHitZoneRingCleaner
{
    static ChangbangHitZoneRingCleaner()
    {
        EditorApplication.delayCall += TryClean;
    }

    [MenuItem("Tools/Hanok/Clean Changbang HitZone Rings")]
    public static void TryClean()
    {
        if (Application.isPlaying) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            EditorApplication.delayCall += TryClean;
            return;
        }

        var zones = Object.FindObjectsByType<ChangbangHitZone>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (zones == null || zones.Length == 0) return;

        int totalRemoved = 0;
        foreach (var zone in zones)
        {
            if (zone == null) continue;
            int removed = CleanRings(zone.transform);
            if (removed > 0)
            {
                EditorSceneManager.MarkSceneDirty(zone.gameObject.scene);
                totalRemoved += removed;
            }
        }

        if (totalRemoved > 0)
        {
            EditorSceneManager.SaveOpenScenes();
            Debug.Log($"[ChangbangHitZoneRingCleaner] {totalRemoved}개 ring 자식 정리 완료. ChangbangHitZone.Awake에서 다시 깨끗하게 생성됨.");
        }
    }

    private static int CleanRings(Transform parent)
    {
        int removed = 0;
        for (int i = parent.childCount - 1; i >= 0; i--)
        {
            var child = parent.GetChild(i);
            if (child == null) continue;
            string n = child.name;
            if (n == "HitZoneRing" || n == "TelegraphRing" || n.StartsWith("ImpactRing_"))
            {
                Undo.DestroyObjectImmediate(child.gameObject);
                removed++;
            }
        }
        return removed;
    }
}
#endif
