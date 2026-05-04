#if UNITY_EDITOR
using System.Collections.Generic;
using Hanok.Interaction;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tags Hanok wooden structure parts so the material selection result is applied to them.
/// </summary>
public static class WoodMaterialReceiverSetup
{
    private const string WoodCategory = "\uBAA9\uC7AC";

    private static readonly string[] WoodNameKeywords =
    {
        "\uAE30\uB465",       // 기둥
        "\uBCF4\uC544\uC9C0", // 보아지
        "\uC8FC\uB450",       // 주두
        "\uCC3D\uBC29",       // 창방
        "\uB300\uB4E4\uBCF4", // 대들보
        "\uC885\uBCF4",       // 종보
        "\uC911\uB3C4\uB9AC", // 중도리
        "\uB3C4\uB9AC",       // 도리
        "\uB3D9\uC790\uC8FC", // 동자주
        "\uB9C8\uB8E8\uB300\uACF5", // 마루대공
        "\uB9C8\uB8E8\uB3C4\uB9AC", // 마루도리
        "\uB098\uBE44\uC7A5", // 나비장
        "\uC11C\uAE4C\uB798", // 서까래
        "\uCD94\uB140",       // 추녀
        "\uB09C\uAC04",       // 난간
        "\uCC3D\uD2C0",       // 창틀
        "\uB204\uB9C8\uB8E8", // 누마루
        "\uBCBD\uB77C"        // 벽라
    };

    private static readonly string[] ExcludeKeywords =
    {
        "\uC218\uB9C9\uC0C8", // 수막새
        "\uAE30\uC640",       // 기와
        "\uC9C0\uBD95",       // 지붕
        "\uCD08\uC11D",       // 초석
        "\uC8FC\uCD94",       // 주추
        "MaterialShowcase",
        "\uBD80\uC790\uC7AC"  // 부자재 preview
    };

    [MenuItem("Tools/Hanok/Setup Wood Material Receivers", priority = 57)]
    public static void Setup()
    {
        Renderer[] renderers = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        HashSet<GameObject> targets = new HashSet<GameObject>();

        foreach (Renderer renderer in renderers)
        {
            if (renderer == null) continue;
            GameObject root = FindNamedWoodRoot(renderer.transform);
            if (root != null)
                targets.Add(root);
        }

        int added = 0;
        int updated = 0;
        foreach (GameObject target in targets)
        {
            MaterialReceiver receiver = target.GetComponent<MaterialReceiver>();
            if (receiver == null)
            {
                receiver = Undo.AddComponent<MaterialReceiver>(target);
                added++;
            }
            else
            {
                Undo.RecordObject(receiver, "Update wood MaterialReceiver");
                updated++;
            }

            receiver.categoryKey = WoodCategory;
            receiver.includeChildRenderers = true;
            receiver.acceptUpdates = true;
            EditorUtility.SetDirty(receiver);
        }

        Selection.objects = new List<Object>(targets).ToArray();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        string message = $"Wood receivers tagged: {targets.Count}\nAdded: {added}, Updated: {updated}";
        Debug.Log("[WoodMaterialReceiverSetup] " + message);
        EditorUtility.DisplayDialog("Wood MaterialReceivers", message, "OK");
    }

    private static GameObject FindNamedWoodRoot(Transform start)
    {
        Transform current = start;
        while (current != null)
        {
            string objectName = current.name;
            if (ContainsAny(objectName, ExcludeKeywords))
                return null;

            if (ContainsAny(objectName, WoodNameKeywords))
                return current.gameObject;

            current = current.parent;
        }

        return null;
    }

    private static bool ContainsAny(string value, string[] keywords)
    {
        if (string.IsNullOrEmpty(value)) return false;
        foreach (string keyword in keywords)
        {
            if (!string.IsNullOrEmpty(keyword) && value.Contains(keyword))
                return true;
        }
        return false;
    }
}
#endif
