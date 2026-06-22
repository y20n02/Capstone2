#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Assigns hand-picked Sumaksae thumbnail sprites to the material selection UI.
/// Uses the same top-to-bottom order as the option rail in MaterialSelectController.
/// </summary>
public static class MaterialSelectSumaksaeThumbnailSetup
{
    private const string CategoryName = "\uC218\uB9C9\uC0C8";

    private const string Folder = "Assets/06.UI/MaterialSelect/\uC218\uB9C9\uC0C8";
    private const string YeonhwamunPath = Folder + "/\uC5F0\uD654\uBB38.png";
    private const string YellowTilePath = Folder + "/\uD669\uAE30\uC640.png";
    private const string BlueTilePath = Folder + "/\uCCAD\uAE30\uC640.png";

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
        Sprite yellowTile = LoadSprite(YellowTilePath);
        Sprite blueTile = LoadSprite(BlueTilePath);

        if (yeonhwamun == null || yellowTile == null || blueTile == null)
        {
            EditorUtility.DisplayDialog(
                "Missing Sumaksae thumbnails",
                "Put these PNG files in " + Folder + ":\n" +
                "\uC5F0\uD654\uBB38.png\n" +
                "\uD669\uAE30\uC640.png\n" +
                "\uCCAD\uAE30\uC640.png",
                "OK");
            return;
        }

        Sprite[] sprites = { yeonhwamun, yellowTile, blueTile };

        Undo.RecordObject(controller, "Setup Sumaksae thumbnails");

        bool changed = false;
        foreach (MaterialSelectController.MaterialCategory category in controller.categories)
        {
            if (category == null || category.categoryName != CategoryName || category.options == null)
                continue;

            changed |= AssignSpritesByRailOrder(category, sprites);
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

    private static bool AssignSpritesByRailOrder(
        MaterialSelectController.MaterialCategory category,
        Sprite[] sprites)
    {
        bool changed = false;
        int count = Mathf.Min(category.options.Length, sprites.Length);

        for (int i = 0; i < count; i++)
        {
            MaterialSelectController.MaterialOption option = category.options[i];
            if (option == null)
                continue;

            option.sprite = sprites[i];
            changed = true;
            Debug.Log($"[MaterialSelectSumaksaeThumbnailSetup] {CategoryName}[{i}] {option.optionName} -> {sprites[i].name}");
        }

        if (category.options.Length < sprites.Length)
            Debug.LogWarning($"[MaterialSelectSumaksaeThumbnailSetup] Expected {sprites.Length} options, found {category.options.Length}.");

        return changed;
    }
}
#endif
