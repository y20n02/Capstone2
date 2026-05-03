using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Events;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Controls the demo phase flow. Each phase can activate/deactivate scene
/// objects, invoke UnityEvents, and optionally advance after a delay.
/// </summary>
public class ScenarioManager : MonoBehaviour
{
    public static ScenarioManager Instance { get; private set; }
    public static event Action<ScenarioPhase> OnPhaseChanged;

    public enum ScenarioPhase
    {
        Intro = 0,
        Prologue = 1,
        MaterialSelect = 2,
        Adaptation = 3,
        Floor = 4,
        Pillar = 5,
        Bracket = 6,
        Roof = 7,
        LayerBuild = 8,
        BorrowedScenery = 9,
        SeasonTime = 10,
        WindView = 11,
        Review = 12
    }

    [Serializable]
    public class PhaseConfig
    {
        [Tooltip("Phase represented by this array entry.")]
        public ScenarioPhase phase;

        [Tooltip("Editor note only.")]
        public string note;

        [Header("Object Activation")]
        [Tooltip("Objects enabled when entering this phase.")]
        public GameObject[] activateOnEnter;

        [Tooltip("Objects disabled when entering this phase.")]
        public GameObject[] deactivateOnEnter;

        [Header("Events")]
        public UnityEvent onEnter;
        public UnityEvent onExit;

        [Header("Auto Advance")]
        [Tooltip("If greater than 0, advance to the next phase after this many seconds.")]
        public float autoAdvanceAfterSeconds = 0f;
    }

    [Header("Start")]
    public ScenarioPhase startPhase = ScenarioPhase.Intro;

    [Header("Phases")]
    public PhaseConfig[] phases;

    [Header("Debug")]
    [Tooltip("1-9 jump to phases 0-8, 0 jumps to phase 9, - to 10, = to 11, backslash to 12.")]
    public bool enableDebugKeys = true;
    public bool logTransitions = true;

    private int currentIndex = -1;
    private Coroutine autoAdvanceCoroutine;

    public ScenarioPhase CurrentPhase =>
        currentIndex >= 0 && currentIndex < phases.Length ? phases[currentIndex].phase : ScenarioPhase.Intro;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
    }

    private void Start()
    {
        GoToPhase(startPhase);
    }

    private void Update()
    {
        if (!enableDebugKeys) return;

#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        if (kb == null) return;

        if (kb.digit1Key.wasPressedThisFrame) GoToPhase(ScenarioPhase.Intro);
        if (kb.digit2Key.wasPressedThisFrame) GoToPhase(ScenarioPhase.Prologue);
        if (kb.digit3Key.wasPressedThisFrame) GoToPhase(ScenarioPhase.MaterialSelect);
        if (kb.digit4Key.wasPressedThisFrame) GoToPhase(ScenarioPhase.Adaptation);
        if (kb.digit5Key.wasPressedThisFrame) GoToPhase(ScenarioPhase.Floor);
        if (kb.digit6Key.wasPressedThisFrame) GoToPhase(ScenarioPhase.Pillar);
        if (kb.digit7Key.wasPressedThisFrame) GoToPhase(ScenarioPhase.Bracket);
        if (kb.digit8Key.wasPressedThisFrame) GoToPhase(ScenarioPhase.Roof);
        if (kb.digit9Key.wasPressedThisFrame) GoToPhase(ScenarioPhase.LayerBuild);
        if (kb.digit0Key.wasPressedThisFrame) GoToPhase(ScenarioPhase.BorrowedScenery);
        if (kb.minusKey.wasPressedThisFrame) GoToPhase(ScenarioPhase.SeasonTime);
        if (kb.equalsKey.wasPressedThisFrame) GoToPhase(ScenarioPhase.WindView);
        if (kb.backslashKey.wasPressedThisFrame) GoToPhase(ScenarioPhase.Review);
        if (kb.spaceKey.wasPressedThisFrame) AdvancePhase();
#else
        if (Input.GetKeyDown(KeyCode.Alpha1)) GoToPhase(ScenarioPhase.Intro);
        if (Input.GetKeyDown(KeyCode.Alpha2)) GoToPhase(ScenarioPhase.Prologue);
        if (Input.GetKeyDown(KeyCode.Alpha3)) GoToPhase(ScenarioPhase.MaterialSelect);
        if (Input.GetKeyDown(KeyCode.Alpha4)) GoToPhase(ScenarioPhase.Adaptation);
        if (Input.GetKeyDown(KeyCode.Alpha5)) GoToPhase(ScenarioPhase.Floor);
        if (Input.GetKeyDown(KeyCode.Alpha6)) GoToPhase(ScenarioPhase.Pillar);
        if (Input.GetKeyDown(KeyCode.Alpha7)) GoToPhase(ScenarioPhase.Bracket);
        if (Input.GetKeyDown(KeyCode.Alpha8)) GoToPhase(ScenarioPhase.Roof);
        if (Input.GetKeyDown(KeyCode.Alpha9)) GoToPhase(ScenarioPhase.LayerBuild);
        if (Input.GetKeyDown(KeyCode.Alpha0)) GoToPhase(ScenarioPhase.BorrowedScenery);
        if (Input.GetKeyDown(KeyCode.Minus)) GoToPhase(ScenarioPhase.SeasonTime);
        if (Input.GetKeyDown(KeyCode.Equals)) GoToPhase(ScenarioPhase.WindView);
        if (Input.GetKeyDown(KeyCode.Backslash)) GoToPhase(ScenarioPhase.Review);
        if (Input.GetKeyDown(KeyCode.Space)) AdvancePhase();
#endif
    }

    public void AdvancePhase()
    {
        int next = currentIndex + 1;
        if (next >= phases.Length)
        {
            if (logTransitions) Debug.Log("[ScenarioManager] Already at final configured phase.");
            return;
        }

        GoToPhase(phases[next].phase);
    }

    public void GoToPhase(ScenarioPhase target)
    {
        int targetIndex = FindIndexForPhase(target);
        if (targetIndex < 0)
        {
            Debug.LogWarning($"[ScenarioManager] Phase is not configured: {target}");
            return;
        }

        if (currentIndex >= 0 && currentIndex < phases.Length)
            phases[currentIndex].onExit?.Invoke();

        if (autoAdvanceCoroutine != null)
        {
            StopCoroutine(autoAdvanceCoroutine);
            autoAdvanceCoroutine = null;
        }

        currentIndex = targetIndex;
        PhaseConfig config = phases[currentIndex];

        if (logTransitions)
            Debug.Log($"[ScenarioManager] Phase -> {config.phase} ({currentIndex + 1}/{phases.Length}) {config.note}");

        SetObjectsActive(config.deactivateOnEnter, false);
        SetObjectsActive(config.activateOnEnter, true);

        config.onEnter?.Invoke();
        OnPhaseChanged?.Invoke(config.phase);

        if (config.autoAdvanceAfterSeconds > 0f)
            autoAdvanceCoroutine = StartCoroutine(AutoAdvance(config.autoAdvanceAfterSeconds));
    }

    private IEnumerator AutoAdvance(float delay)
    {
        yield return new WaitForSeconds(delay);
        autoAdvanceCoroutine = null;
        AdvancePhase();
    }

    private int FindIndexForPhase(ScenarioPhase phase)
    {
        if (phases == null) return -1;

        for (int i = 0; i < phases.Length; i++)
            if (phases[i] != null && phases[i].phase == phase)
                return i;

        return -1;
    }

    private static void SetObjectsActive(GameObject[] objects, bool active)
    {
        if (objects == null) return;

        foreach (GameObject go in objects)
            if (go != null)
                go.SetActive(active);
    }

#if UNITY_EDITOR
    [ContextMenu("Initialize Phases")]
    private void InitializePhases()
    {
        phases = new PhaseConfig[13];
        string[] notes =
        {
            "Intro - hand scan",
            "Prologue - project introduction",
            "Material Select - choose material/pattern",
            "Adaptation - interaction practice",
            "Floor - foundation scale and chusok",
            "Pillar - one pillar plus auto arrange",
            "Bracket/Beam - beam landing",
            "Roof - simplified roof interaction",
            "Layer Build - automatic roof completion",
            "Borrowed Scenery - scroll 2D to 3D",
            "Season/Time - optional one season",
            "Wind View - deferred",
            "Review - deferred"
        };

        for (int i = 0; i < phases.Length; i++)
        {
            phases[i] = new PhaseConfig
            {
                phase = (ScenarioPhase)i,
                note = notes[i],
                activateOnEnter = Array.Empty<GameObject>(),
                deactivateOnEnter = Array.Empty<GameObject>(),
                onEnter = new UnityEvent(),
                onExit = new UnityEvent()
            };
        }

        UnityEditor.EditorUtility.SetDirty(this);
    }

    [ContextMenu("Fix Phase Notes")]
    private void FixPhaseNotes()
    {
        if (phases == null || phases.Length == 0) InitializePhases();

        string[] notes =
        {
            "Intro - hand scan",
            "Prologue - project introduction",
            "Material Select - choose material/pattern",
            "Adaptation - interaction practice",
            "Floor - foundation scale and chusok",
            "Pillar - one pillar plus auto arrange",
            "Bracket/Beam - beam landing",
            "Roof - simplified roof interaction",
            "Layer Build - automatic roof completion",
            "Borrowed Scenery - scroll 2D to 3D",
            "Season/Time - optional one season",
            "Wind View - deferred",
            "Review - deferred"
        };

        for (int i = 0; i < phases.Length && i < notes.Length; i++)
            phases[i].note = notes[i];

        UnityEditor.EditorUtility.SetDirty(this);
    }
#endif
}
