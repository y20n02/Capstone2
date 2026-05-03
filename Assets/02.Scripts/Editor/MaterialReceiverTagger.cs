#if UNITY_EDITOR
using System.Collections.Generic;
using Hanok.Interaction;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Small editor helpers for tagging selected objects as material selection receivers.
/// </summary>
public static class MaterialReceiverTagger
{
    [MenuItem("Tools/Hanok/Tag Selected as 수막새 (MaterialReceiver)", priority = 100)]
    public static void TagSelectedAsSumaksae()
    {
        TagSelected("수막새", includeChildren: true);
    }

    [MenuItem("Tools/Hanok/Tag Selected as 목재 (MaterialReceiver)", priority = 101)]
    public static void TagSelectedAsWood()
    {
        TagSelected("목재", includeChildren: true);
    }

    [MenuItem("Tools/Hanok/Count Receivers in Scene", priority = 250)]
    public static void CountReceivers()
    {
        MaterialReceiver[] receivers = Object.FindObjectsByType<MaterialReceiver>(FindObjectsSortMode.None);
        Dictionary<string, int> counts = new Dictionary<string, int>();
        foreach (MaterialReceiver receiver in receivers)
        {
            if (receiver == null) continue;
            string key = string.IsNullOrEmpty(receiver.categoryKey) ? "(empty)" : receiver.categoryKey;
            counts.TryGetValue(key, out int current);
            counts[key] = current + 1;
        }

        string message = $"Total receivers: {receivers.Length}\n\n";
        foreach (KeyValuePair<string, int> pair in counts)
            message += $"{pair.Key}: {pair.Value}\n";

        Debug.Log("[MaterialReceiverTagger] " + message.Replace("\n", " | "));
        EditorUtility.DisplayDialog("MaterialReceiver count", message, "OK");
    }

    private static void TagSelected(string categoryKey, bool includeChildren)
    {
        GameObject[] selected = Selection.gameObjects;
        if (selected == null || selected.Length == 0)
        {
            EditorUtility.DisplayDialog(
                "No selection",
                "Select one or more GameObjects in the Hierarchy first.",
                "OK");
            return;
        }

        int added = 0;
        int updated = 0;
        foreach (GameObject go in selected)
        {
            if (go == null) continue;

            MaterialReceiver receiver = go.GetComponent<MaterialReceiver>();
            if (receiver == null)
            {
                receiver = Undo.AddComponent<MaterialReceiver>(go);
                added++;
            }
            else
            {
                Undo.RecordObject(receiver, "Update MaterialReceiver");
                updated++;
            }

            receiver.categoryKey = categoryKey;
            receiver.includeChildRenderers = includeChildren;
            receiver.acceptUpdates = true;
            EditorUtility.SetDirty(receiver);
        }

        Debug.Log($"[MaterialReceiverTagger] {categoryKey}: added {added}, updated {updated}");
        EditorUtility.DisplayDialog(
            "MaterialReceiver tagged",
            $"Category: {categoryKey}\nAdded: {added}\nUpdated: {updated}",
            "OK");
    }
}
#endif
