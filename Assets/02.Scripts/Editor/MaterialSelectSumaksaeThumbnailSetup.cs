#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Assigns hand-picked Sumaksae thumbnail sprites to the material selection UI.
/// Put PNGs in Assets/09.Assets/UI/SumaksaeThumbnails with the expected names.
/// </summary>
public static class MaterialSelectSumaksaeThumbnailSetup
{
    private const string CategoryName = "\uC218\uB9C9\uC0C8";
    private const string YeonhwamunName = "\uC5F0\uD654\uBB38";
    private const string BosanghwamunName = "\uBCF4\uC0C1\uD654\uBB38";
    private const string DaewonsaName = "\uB300\uC6D0\uC0AC";

    private const string Folder = "Assets/09.Assets/UI/SumaksaeThumbnails";
    private const string YeonhwamunPath = Folder + "/sumaksae_yeonhwamun.png";
    private const string BosanghwamunPath = Folder + "/sumaksae_bosanghwamun.png";
    private const string DaewonsaPath = Folder + "/sumaksae_daewonsa.png";

    [MenuItem("Tools/Hanok/Setup Material Select Sumaksae Thumbnails", priority = 56)]
    public static void Setup()
    {
        MaterialSelectController controller = Object.FindFirstObjectByType<MaterialSelectController>();
        if (controller == null)
        {
            EditorUtility.DisplayDialog(
                "MaterialSelectController not found",
                "Open Hanok_Scene and run this menu again.",
                "OK");
            return;
        }

        Sprite yeonhwamun = LoadSprite(YeonhwamunPath);
        Sprite bosanghwamun = LoadSprite(BosanghwamunPath);
        Sprite daewonsa = LoadSprite(DaewonsaPath);

        if (yeonhwamun == null || bosanghwamun == null || daewonsa == null)
        {
            EditorUtility.DisplayDialog(
                "Missing Sumaksae thumbnails",
                "Put these PNG files in " + Folder + ":\n" +
                "sumaksae_yeonhwamun.png\n" +
                "sumaksae_bosanghwamun.png\n" +
                "sumaksae_daewonsa.png",
                "OK");
            return;
        }

        Undo.RecordObject(controller, "Setup Sumaksae thumbnails");

        bool changed = false;
        foreach (MaterialSelectController.MaterialCategory category in controller.categories)
        {
            if (category == null || category.categoryName != CategoryName || category.options == null)
                continue;

            changed |= AssignSprite(category, YeonhwamunName, yeonhwamun);
            changed |= AssignSprite(category, BosanghwamunName, bosanghwamun);
            changed |= AssignSprite(category, DaewonsaName, daewonsa);
        }

        if (changed)
        {
            EditorUtility.SetDirty(controller);
            EditorSceneManager.MarkSceneDirty(controller.gameObject.scene);
        }

        Debug.Log("[MaterialSelectSumaksaeThumbnailSetup] Sumaksae thumbnails connected.");
        EditorUtility.DisplayDialog("Sumaksae thumbnails", "Sumaksae thumbnails connected.", "OK");
    }

    private static Sprite LoadSprite(string path)
    {
        TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null)
        {
            Debug.LogWarning($"[MaterialSelectSumaksaeThumbnailSetup] Missing texture: {path}");
            return null;
        }

        if (importer.textureType != TextureImporterType.Sprite)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();
        }

        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    private static bool AssignSprite(
        MaterialSelectController.MaterialCategory category,
        string optionName,
        Sprite sprite)
    {
        foreach (MaterialSelectController.MaterialOption option in category.options)
        {
            if (option == null || option.optionName != optionName)
                continue;

            option.sprite = sprite;
            Debug.Log($"[MaterialSelectSumaksaeThumbnailSetup] {CategoryName}/{optionName} -> {sprite.name}");
            return true;
        }

        Debug.LogWarning($"[MaterialSelectSumaksaeThumbnailSetup] Option not found: {CategoryName}/{optionName}");
        return false;
    }
}
#endif
