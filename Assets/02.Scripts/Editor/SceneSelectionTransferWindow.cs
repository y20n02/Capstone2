using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public class SceneSelectionTransferWindow : EditorWindow
{
    private const string DefaultTargetScenePath = "Assets/01.Scenes/Hanok_Scene.unity";

    private SceneAsset targetSceneAsset;
    private bool closeTargetSceneWhenDone;

    [MenuItem("Tools/Scene/Copy Selection To Hanok_Scene")]
    private static void CopySelectionToDefaultScene()
    {
        CopySelectionToScene(DefaultTargetScenePath, false);
    }

    [MenuItem("Tools/Scene/Transfer Selection Window")]
    private static void OpenWindow()
    {
        var window = GetWindow<SceneSelectionTransferWindow>("Scene Transfer");
        window.minSize = new Vector2(360f, 140f);
        window.Show();
    }

    private void OnEnable()
    {
        if (targetSceneAsset == null)
            targetSceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(DefaultTargetScenePath);
    }

    private void OnGUI()
    {
        EditorGUILayout.LabelField("Copy current selection to another scene", EditorStyles.boldLabel);
        EditorGUILayout.Space(6f);

        targetSceneAsset = (SceneAsset)EditorGUILayout.ObjectField("Target Scene", targetSceneAsset, typeof(SceneAsset), false);
        closeTargetSceneWhenDone = EditorGUILayout.Toggle("Close After Copy", closeTargetSceneWhenDone);

        EditorGUILayout.Space(10f);

        using (new EditorGUI.DisabledScope(targetSceneAsset == null))
        {
            if (GUILayout.Button("Copy Selection"))
            {
                string targetPath = AssetDatabase.GetAssetPath(targetSceneAsset);
                CopySelectionToScene(targetPath, closeTargetSceneWhenDone);
            }
        }

        EditorGUILayout.HelpBox(
            "Open Hanook_TEST, select the root objects you want, then run this tool. " +
            "It uses Unity's editor copy/paste flow so multi-object references are kept as safely as possible.",
            MessageType.Info);
    }

    private static void CopySelectionToScene(string targetScenePath, bool closeTargetSceneWhenDone)
    {
        List<GameObject> rootSelection = GetRootSelection();
        if (rootSelection.Count == 0)
        {
            EditorUtility.DisplayDialog("Scene Transfer", "Copy할 GameObject를 먼저 선택해주세요.", "OK");
            return;
        }

        Scene sourceScene = rootSelection[0].scene;
        if (!sourceScene.IsValid())
        {
            EditorUtility.DisplayDialog("Scene Transfer", "선택한 오브젝트의 source scene을 찾을 수 없습니다.", "OK");
            return;
        }

        for (int i = 1; i < rootSelection.Count; i++)
        {
            if (rootSelection[i].scene != sourceScene)
            {
                EditorUtility.DisplayDialog("Scene Transfer", "선택한 오브젝트들이 서로 다른 scene에 섞여 있습니다.", "OK");
                return;
            }
        }

        if (sourceScene.path == targetScenePath)
        {
            EditorUtility.DisplayDialog("Scene Transfer", "source scene과 target scene이 같습니다.", "OK");
            return;
        }

        Scene previousActiveScene = SceneManager.GetActiveScene();
        Object[] previousSelection = Selection.objects;

        Scene targetScene = EditorSceneManager.GetSceneByPath(targetScenePath);
        bool targetAlreadyOpen = targetScene.IsValid() && targetScene.isLoaded;
        if (!targetAlreadyOpen)
            targetScene = EditorSceneManager.OpenScene(targetScenePath, OpenSceneMode.Additive);

        try
        {
            Selection.objects = rootSelection.ToArray();
            Unsupported.CopyGameObjectsToPasteboard();

            SceneManager.SetActiveScene(targetScene);
            Unsupported.PasteGameObjectsFromPasteboard();

            EditorSceneManager.MarkSceneDirty(targetScene);
            EditorSceneManager.SaveScene(targetScene);

            Debug.Log($"[SceneSelectionTransfer] Copied {rootSelection.Count} root object(s) from '{sourceScene.name}' to '{targetScene.name}'.");
        }
        finally
        {
            if (previousActiveScene.IsValid() && previousActiveScene.isLoaded)
                SceneManager.SetActiveScene(previousActiveScene);

            Selection.objects = previousSelection;

            if (!targetAlreadyOpen && closeTargetSceneWhenDone && targetScene.IsValid() && targetScene.isLoaded)
                EditorSceneManager.CloseScene(targetScene, true);
        }
    }

    private static List<GameObject> GetRootSelection()
    {
        GameObject[] selected = Selection.gameObjects;
        var selectedSet = new HashSet<GameObject>(selected);
        var roots = new List<GameObject>();

        for (int i = 0; i < selected.Length; i++)
        {
            GameObject go = selected[i];
            if (go == null || !go.scene.IsValid())
                continue;

            bool childOfAnotherSelection = false;
            Transform parent = go.transform.parent;
            while (parent != null)
            {
                if (selectedSet.Contains(parent.gameObject))
                {
                    childOfAnotherSelection = true;
                    break;
                }
                parent = parent.parent;
            }

            if (!childOfAnotherSelection)
                roots.Add(go);
        }

        return roots;
    }
}
