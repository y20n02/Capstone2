#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// Connects the roof tile texture sets to Tile_Sumaksae_B/D/Y materials through Unity APIs.
/// </summary>
public static class SumaksaeMaterialFixer
{
    private const string FolderPath = "Assets/04.Materials/Materials/Roof Tiles";

    [MenuItem("Tools/Hanok/Fix Sumaksae Materials (Connect Textures)", priority = 50)]
    public static void FixAll()
    {
        int total = 0;
        total += FixOne("Tile_Sumaksae_B", "BSHM");
        total += FixOne("Tile_Sumaksae_D", "DWS");
        total += FixOne("Tile_Sumaksae_Y", "YHM");

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log($"[SumaksaeMaterialFixer] Connected {total} texture slots.");
        EditorUtility.DisplayDialog(
            "Sumaksae materials fixed",
            $"Connected {total} texture slots across Tile_Sumaksae_B/D/Y.",
            "OK");
    }

    private static int FixOne(string matName, string texPrefix)
    {
        string matPath = $"{FolderPath}/{matName}.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            Debug.LogError($"[SumaksaeMaterialFixer] Missing material: {matPath}");
            return 0;
        }

        int count = 0;

        if (TrySetTexture(mat, "_BaseMap", $"{FolderPath}/{texPrefix}_BC.png")) count++;
        if (TrySetTexture(mat, "_MainTex", $"{FolderPath}/{texPrefix}_BC.png")) count++;

        if (TrySetTexture(mat, "_BumpMap", $"{FolderPath}/{texPrefix}_N.png")) count++;
        mat.SetFloat("_BumpScale", 1f);
        mat.EnableKeyword("_NORMALMAP");

        if (TrySetTexture(mat, "_OcclusionMap", $"{FolderPath}/{texPrefix}_AO.png")) count++;
        mat.SetFloat("_OcclusionStrength", 1f);
        mat.EnableKeyword("_OCCLUSIONMAP");

        if (TrySetTexture(mat, "_MetallicGlossMap", $"{FolderPath}/{texPrefix}_R.png")) count++;
        mat.SetFloat("_Metallic", 0f);
        mat.SetFloat("_Smoothness", 0.35f);
        mat.EnableKeyword("_METALLICSPECGLOSSMAP");

        mat.SetColor("_BaseColor", Color.white);
        mat.SetColor("_Color", Color.white);
        mat.SetFloat("_WorkflowMode", 0f);
        mat.DisableKeyword("_SPECULAR_SETUP");

        EditorUtility.SetDirty(mat);
        Debug.Log($"[SumaksaeMaterialFixer] {matName} ({texPrefix}) texture slots connected: {count}");
        return count;
    }

    private static bool TrySetTexture(Material mat, string propertyName, string texturePath)
    {
        Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
        if (tex == null)
        {
            Debug.LogWarning($"[SumaksaeMaterialFixer] Missing texture: {texturePath}");
            return false;
        }

        if (!mat.HasProperty(propertyName))
        {
            Debug.LogWarning($"[SumaksaeMaterialFixer] {mat.name} has no property: {propertyName}");
            return false;
        }

        mat.SetTexture(propertyName, tex);
        return true;
    }
}
#endif
