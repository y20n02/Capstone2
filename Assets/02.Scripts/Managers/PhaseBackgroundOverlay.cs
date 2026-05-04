using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Full-screen background overlay that fades in for configured scenario phases.
/// Use it for clean presentation screens such as MaterialSelect.
/// </summary>
public class PhaseBackgroundOverlay : MonoBehaviour
{
    [Serializable]
    public class PhaseBgEntry
    {
        public ScenarioManager.ScenarioPhase phase;
        [Tooltip("Background color for this phase.")]
        public Color color = Color.white;
        [Range(0f, 1f), Tooltip("Maximum overlay alpha.")]
        public float alpha = 0.96f;
    }

    [Header("Phase Settings")]
    [Tooltip("Overlay fades in for phases listed here, and fades out for all others.")]
    public List<PhaseBgEntry> phaseSettings = new List<PhaseBgEntry>();

    [Header("UI References")]
    public CanvasGroup canvasGroup;
    public Image backgroundImage;

    [Header("Fade")]
    public float fadeInTime = 0.5f;
    public float fadeOutTime = 0.35f;

    [Header("Debug")]
    public bool logTransitions = false;

    private Coroutine _fadeRoutine;

    private void Awake()
    {
        if (canvasGroup != null) canvasGroup.alpha = 0f;
    }

    private void OnEnable()
    {
        ScenarioManager.OnPhaseChanged += HandlePhaseChanged;
    }

    private void OnDisable()
    {
        ScenarioManager.OnPhaseChanged -= HandlePhaseChanged;
    }

    private void HandlePhaseChanged(ScenarioManager.ScenarioPhase phase)
    {
        PhaseBgEntry entry = FindEntry(phase);
        if (entry != null)
        {
            if (logTransitions) Debug.Log($"[PhaseBackgroundOverlay] Fade in for {phase}");
            if (backgroundImage != null) backgroundImage.color = entry.color;
            FadeTo(entry.alpha, fadeInTime);
        }
        else
        {
            if (logTransitions) Debug.Log($"[PhaseBackgroundOverlay] Fade out for {phase}");
            FadeTo(0f, fadeOutTime);
        }
    }

    private PhaseBgEntry FindEntry(ScenarioManager.ScenarioPhase phase)
    {
        if (phaseSettings == null) return null;
        for (int i = 0; i < phaseSettings.Count; i++)
        {
            PhaseBgEntry entry = phaseSettings[i];
            if (entry != null && entry.phase == phase) return entry;
        }
        return null;
    }

    private void FadeTo(float targetAlpha, float duration)
    {
        if (_fadeRoutine != null) StopCoroutine(_fadeRoutine);
        _fadeRoutine = StartCoroutine(FadeRoutine(targetAlpha, duration));
    }

    private IEnumerator FadeRoutine(float targetAlpha, float duration)
    {
        if (canvasGroup == null) yield break;

        float startAlpha = canvasGroup.alpha;
        if (duration <= 0f)
        {
            canvasGroup.alpha = targetAlpha;
            yield break;
        }

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            canvasGroup.alpha = Mathf.Lerp(startAlpha, targetAlpha, t);
            yield return null;
        }

        canvasGroup.alpha = targetAlpha;
    }

    [ContextMenu("Build Default Overlay")]
    public void BuildDefaultOverlay()
    {
        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null) canvas = FindAnyObjectByType<Canvas>();
        if (canvas == null)
        {
            var canvasGO = new GameObject("Canvas",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster));
            canvas = canvasGO.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            CanvasScaler scaler = canvasGO.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
        }

        var panelGO = new GameObject("PhaseBackgroundPanel",
            typeof(RectTransform),
            typeof(CanvasGroup),
            typeof(Image));
        panelGO.transform.SetParent(canvas.transform, false);
        panelGO.transform.SetAsFirstSibling();

        RectTransform rt = panelGO.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        canvasGroup = panelGO.GetComponent<CanvasGroup>();
        canvasGroup.alpha = 0f;
        canvasGroup.blocksRaycasts = false;
        canvasGroup.interactable = false;

        backgroundImage = panelGO.GetComponent<Image>();
        backgroundImage.color = Color.white;
        backgroundImage.raycastTarget = false;

        Debug.Log("[PhaseBackgroundOverlay] Default overlay built.");

#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
#endif
    }

    [ContextMenu("Populate Default Phases")]
    public void PopulateDefaultPhases()
    {
        if (phaseSettings == null) phaseSettings = new List<PhaseBgEntry>();
        phaseSettings.Clear();
        phaseSettings.Add(new PhaseBgEntry
        {
            phase = ScenarioManager.ScenarioPhase.MaterialSelect,
            color = Color.white,
            alpha = 0.96f
        });

        Debug.Log("[PhaseBackgroundOverlay] Default phase settings populated.");
    }

    [ContextMenu("Build All (UI + Phases)")]
    public void BuildAll()
    {
        BuildDefaultOverlay();
        PopulateDefaultPhases();
    }
}
