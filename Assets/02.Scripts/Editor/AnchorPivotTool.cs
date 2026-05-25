using UnityEngine;
using UnityEditor;

/// <summary>
/// 선택한 오브젝트의 Mesh Bounds 중앙 하단에
/// 빈 Anchor 부모를 자동으로 만들어준다.
/// 사용법: Hierarchy에서 기단 우클릭 → "Create Bottom-Center Anchor"
/// </summary>
public class AnchorPivotTool
{
    [MenuItem("GameObject/Create Bottom-Center Anchor", false, 0)]
    static void CreateBottomCenterAnchor()
    {
        GameObject target = Selection.activeGameObject;
        if (target == null)
        {
            Debug.LogWarning("[AnchorPivotTool] 오브젝트를 먼저 선택하세요.");
            return;
        }

        // 모든 Renderer의 Bounds 합산
        Bounds bounds = GetCombinedBounds(target);

        // 중앙 하단 월드 좌표
        Vector3 bottomCenter = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);

        // Anchor 오브젝트 생성
        GameObject anchor = new GameObject(target.name + "_Anchor");
        Undo.RegisterCreatedObjectUndo(anchor, "Create Anchor");

        // 기존 부모 유지
        anchor.transform.SetParent(target.transform.parent, true);
        anchor.transform.position = bottomCenter;
        anchor.transform.rotation = target.transform.rotation;

        // target을 anchor의 자식으로
        Undo.SetTransformParent(target.transform, anchor.transform, "Reparent to Anchor");

        Debug.Log($"[AnchorPivotTool] '{target.name}' → '{anchor.name}' 생성 완료. 위치: {bottomCenter}");

        Selection.activeGameObject = anchor;
    }

    [MenuItem("GameObject/Create Bottom-Center Anchor", true)]
    static bool Validate() => Selection.activeGameObject != null;

    static Bounds GetCombinedBounds(GameObject go)
    {
        var renderers = go.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
            return new Bounds(go.transform.position, Vector3.one);

        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            b.Encapsulate(renderers[i].bounds);
        return b;
    }
}
