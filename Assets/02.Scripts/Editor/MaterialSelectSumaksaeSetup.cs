#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Assigns the imported Sumaksae FBX prefabs to the Phase 2 material selection controller.
/// </summary>
public static class MaterialSelectSumaksaeSetup
{
    private const string CategoryName = "\uC218\uB9C9\uC0C8";
    private const string YeonhwamunName = "\uC5F0\uD654\uBB38";
    private const string BosanghwamunName = "\uBCF4\uC0C1\uD654\uBB38";
    private const string DaewonsaName = "\uB300\uC6D0\uC0AC";

    private const string YeonhwamunPath = "Assets/03.Models/Roof_Tiles/Tile_Sumaksae_Yeonhwamun.fbx";
    private const string BosanghwamunPath = "Assets/03.Models/Roof_Tiles/Tile_Sumaksae_Bosanghwamun.fbx";
    private const string DaewonsaPath = "Assets/03.Models/Roof_Tiles/Tile_Sumaksae_Daewonsa.fbx";

    [MenuItem("Tools/Hanok/Setup Material Select Sumaksae Prefabs", priority = 55)]
    public static void Setup()
    {
        MaterialSelectController controller = Object.FindFirstObjectByType<MaterialSelectController>();
        if (controller == null)
        {
            EditorUtility.DisplayDialog(
                "MaterialSelectController not found",
                "Open Hanok_Scene and select/run this menu again.",
                "OK");
            return;
        }

        GameObject yeonhwamun = LoadPrefab(YeonhwamunPath);
        GameObject bosanghwamun = LoadPrefab(BosanghwamunPath);
        GameObject daewonsa = LoadPrefab(DaewonsaPath);
        if (yeonhwamun == null || bosanghwamun == null || daewonsa == null)
            return;

        Undo.RecordObject(controller, "Setup Sumaksae material select prefabs");

        bool changed = false;
        foreach (MaterialSelectController.MaterialCategory category in controller.categories)
        {
            if (category == null || category.categoryName != CategoryName || category.options == null)
                continue;

            changed |= AssignOption(category, YeonhwamunName, yeonhwamun);
            changed |= AssignOption(category, BosanghwamunName, bosanghwamun);
            changed |= AssignOption(category, DaewonsaName, daewonsa);
        }

        controller.replaceShowcaseWithOptionPrefab = true;
        controller.copyOptionPrefabMeshToShowcase = true;
        controller.showcasePrefabScale = new Vector3(0.09f, 0.09f, 0.09f);
        changed = true;

        EditorUtility.SetDirty(controller);
        EditorSceneManager.MarkSceneDirty(controller.gameObject.scene);

        string message = changed
            ? "Sumaksae optionPrefab fields are now connected. Play Phase 2 and select the Sumaksae category."
            : "Could not find the Sumaksae category/options on MaterialSelectController.";

        Debug.Log($"[MaterialSelectSumaksaeSetup] {message}");
        EditorUtility.DisplayDialog("Sumaksae setup", message, "OK");
    }

    private static GameObject LoadPrefab(string path)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab != null)
            return prefab;

        Debug.LogError($"[MaterialSelectSumaksaeSetup] Missing prefab: {path}");
        EditorUtility.DisplayDialog("Missing Sumaksae prefab", path, "OK");
        return null;
    }

    private static bool AssignOption(
        MaterialSelectController.MaterialCategory category,
        string optionName,
        GameObject prefab)
    {
        foreach (MaterialSelectController.MaterialOption option in category.options)
        {
            if (option == null || option.optionName != optionName)
                continue;

            option.optionPrefab = prefab;
            Debug.Log($"[MaterialSelectSumaksaeSetup] {CategoryName}/{optionName} -> {prefab.name}");
            return true;
        }

        Debug.LogWarning($"[MaterialSelectSumaksaeSetup] Option not found: {CategoryName}/{optionName}");
        return false;
    }
}
#endif
