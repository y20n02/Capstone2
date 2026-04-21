using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// 한옥 체험 시나리오 전체 흐름을 관리한다.
/// 11개 Phase를 순차 진행하며, 각 Phase 진입/종료 시 오브젝트 활성화 및 이벤트를 실행한다.
///
/// 사용법:
///   1. 씬에 빈 오브젝트 생성 → 이 스크립트 붙이기
///   2. Inspector의 phases 배열에 11개 Phase 설정
///      - activateOnEnter: 해당 단계에서 켤 오브젝트들
///      - deactivateOnEnter: 해당 단계에서 끌 오브젝트들
///      - onEnter / onExit: 애니메이션 트리거, UI 전환 등 호출
///      - autoAdvanceAfterSeconds: 0보다 크면 N초 뒤 자동으로 다음 단계로
///   3. 단계 전환은 AdvancePhase() 또는 GoToPhase(ScenarioPhase.X) 호출
///      - 손목 버튼 OnClick → AdvancePhase()
///      - 제스처 인식 스크립트 → AdvancePhase()
///      - 자동 애니메이션 종료 → AdvancePhase()
/// </summary>
public class ScenarioManager : MonoBehaviour
{
    public static ScenarioManager Instance { get; private set; }

    /// <summary>Phase가 바뀔 때 발생. CameraManager 등이 구독한다.</summary>
    public static event Action<ScenarioPhase> OnPhaseChanged;

    public enum ScenarioPhase
    {
        Intro = 0,              // 1.  손 인식 → 스캔
        Prologue = 1,           // 1.5 프로젝트 소개 UI
        MaterialSelect = 2,     // 2.  부자재 및 문양 선택
        Adaptation = 3,         // 3.  조작 적응
        Floor = 4,              // 4.  기단 생성 및 고정
        Pillar = 5,             // 5.  기둥 배치 및 고정
        Bracket = 6,            // 6.  보아지 끼우기 → 대들보 생성
        Roof = 7,               // 7.  지붕 생성 및 고정
        LayerBuild = 8,         // 8.  레이어 빌드 애니메이션 (자동)
        BorrowedScenery = 9,    // 9.  차경 연출 및 공간 진입
        SeasonTime = 10,        // 10. 사계절/낮밤 선택
        WindView = 11,          // 11. 바람 시점 체험
        Review = 12             // 12. 체험 종료 및 회고
    }

    [System.Serializable]
    public class PhaseConfig
    {
        [Tooltip("단계 식별용 (읽기 전용 — 배열 순서 = Phase 순서)")]
        public ScenarioPhase phase;

        [Tooltip("메모/주석용 — 런타임 동작에 영향 없음")]
        public string note;

        [Header("오브젝트 활성화 제어")]
        [Tooltip("이 단계 진입 시 SetActive(true)")]
        public GameObject[] activateOnEnter;

        [Tooltip("이 단계 진입 시 SetActive(false)")]
        public GameObject[] deactivateOnEnter;

        [Header("이벤트")]
        [Tooltip("진입 시 호출 (애니메이션 트리거, UI 전환 등)")]
        public UnityEvent onEnter;

        [Tooltip("종료(다음 단계 진입 직전) 시 호출")]
        public UnityEvent onExit;

        [Header("자동 전환")]
        [Tooltip("0보다 크면 진입 N초 뒤 자동으로 다음 단계 (예: 레이어 빌드 애니메이션)")]
        public float autoAdvanceAfterSeconds = 0f;
    }

    [Header("씬 시작 시 진입할 단계")]
    public ScenarioPhase startPhase = ScenarioPhase.Intro;

    [Header("단계별 설정 (배열 순서 = Phase 순서, 11개)")]
    public PhaseConfig[] phases;

    [Header("디버그")]
    [Tooltip("키보드 1~9,0,- 키로 단계 점프 (에디터 테스트용)")]
    public bool enableDebugKeys = true;

    [Tooltip("현재 단계 로그 출력")]
    public bool logTransitions = true;

    private int currentIndex = -1;
    private Coroutine autoAdvanceCoroutine;

    public ScenarioPhase CurrentPhase =>
        (currentIndex >= 0 && currentIndex < phases.Length) ? phases[currentIndex].phase : ScenarioPhase.Intro;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    void Start()
    {
        GoToPhase(startPhase);
    }

    void Update()
    {
        if (!enableDebugKeys) return;

#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        if (kb == null) return;

        // 1~9 → Phase 0~8, 0 → Phase 9, - → Phase 10, = → Phase 11, \ → Phase 12
        if (kb.digit1Key.wasPressedThisFrame) GoToPhase((ScenarioPhase)0);
        if (kb.digit2Key.wasPressedThisFrame) GoToPhase((ScenarioPhase)1);
        if (kb.digit3Key.wasPressedThisFrame) GoToPhase((ScenarioPhase)2);
        if (kb.digit4Key.wasPressedThisFrame) GoToPhase((ScenarioPhase)3);
        if (kb.digit5Key.wasPressedThisFrame) GoToPhase((ScenarioPhase)4);
        if (kb.digit6Key.wasPressedThisFrame) GoToPhase((ScenarioPhase)5);
        if (kb.digit7Key.wasPressedThisFrame) GoToPhase((ScenarioPhase)6);
        if (kb.digit8Key.wasPressedThisFrame) GoToPhase((ScenarioPhase)7);
        if (kb.digit9Key.wasPressedThisFrame) GoToPhase((ScenarioPhase)8);
        if (kb.digit0Key.wasPressedThisFrame) GoToPhase((ScenarioPhase)9);
        if (kb.minusKey.wasPressedThisFrame)  GoToPhase((ScenarioPhase)10);
        if (kb.equalsKey.wasPressedThisFrame) GoToPhase((ScenarioPhase)11);
        if (kb.backslashKey.wasPressedThisFrame) GoToPhase((ScenarioPhase)12);
        if (kb.spaceKey.wasPressedThisFrame)  AdvancePhase();
#else
        // 1~9 → Phase 0~8, 0 → Phase 9, - → Phase 10, = → Phase 11, \ → Phase 12
        for (int i = 0; i < 9; i++)
        {
            if (Input.GetKeyDown(KeyCode.Alpha1 + i)) GoToPhase((ScenarioPhase)i);
        }
        if (Input.GetKeyDown(KeyCode.Alpha0))    GoToPhase((ScenarioPhase)9);
        if (Input.GetKeyDown(KeyCode.Minus))     GoToPhase((ScenarioPhase)10);
        if (Input.GetKeyDown(KeyCode.Equals))    GoToPhase((ScenarioPhase)11);
        if (Input.GetKeyDown(KeyCode.Backslash)) GoToPhase((ScenarioPhase)12);
        if (Input.GetKeyDown(KeyCode.Space))     AdvancePhase();
#endif
    }

    /// <summary>현재 단계의 다음 단계로 전환. 마지막 단계면 무시.</summary>
    public void AdvancePhase()
    {
        int next = currentIndex + 1;
        if (next >= phases.Length)
        {
            if (logTransitions) Debug.Log("[ScenarioManager] 마지막 단계입니다.");
            return;
        }
        GoToPhase((ScenarioPhase)next);
    }

    /// <summary>특정 Phase로 직접 전환.</summary>
    public void GoToPhase(ScenarioPhase target)
    {
        int targetIndex = FindIndexForPhase(target);
        if (targetIndex < 0)
        {
            Debug.LogWarning($"[ScenarioManager] phases 배열에 {target} 설정이 없습니다.");
            return;
        }

        // 이전 단계 Exit
        if (currentIndex >= 0 && currentIndex < phases.Length)
        {
            phases[currentIndex].onExit?.Invoke();
        }

        if (autoAdvanceCoroutine != null)
        {
            StopCoroutine(autoAdvanceCoroutine);
            autoAdvanceCoroutine = null;
        }

        currentIndex = targetIndex;
        var cfg = phases[currentIndex];

        if (logTransitions)
            Debug.Log($"[ScenarioManager] → {cfg.phase} ({currentIndex + 1}/{phases.Length}) {cfg.note}");

        // 활성화/비활성화
        foreach (var go in cfg.deactivateOnEnter)
            if (go != null) go.SetActive(false);
        foreach (var go in cfg.activateOnEnter)
            if (go != null) go.SetActive(true);

        // onEnter 이벤트
        cfg.onEnter?.Invoke();
        OnPhaseChanged?.Invoke(cfg.phase);

        // 자동 전환
        if (cfg.autoAdvanceAfterSeconds > 0f)
            autoAdvanceCoroutine = StartCoroutine(AutoAdvance(cfg.autoAdvanceAfterSeconds));
    }

    IEnumerator AutoAdvance(float delay)
    {
        yield return new WaitForSeconds(delay);
        autoAdvanceCoroutine = null;
        AdvancePhase();
    }

    int FindIndexForPhase(ScenarioPhase p)
    {
        for (int i = 0; i < phases.Length; i++)
            if (phases[i].phase == p) return i;
        return -1;
    }

#if UNITY_EDITOR
    /// <summary>
    /// 기존 phases 배열에서 index 6(Bracket) 자리를 삽입하고
    /// 이후 항목의 phase enum 값만 +1 씩 밀어준다.
    /// 기존 오브젝트 연결·이벤트는 보존된다.
    /// </summary>
    [ContextMenu("Fix Phase Notes (노트 텍스트만 정리)")]
    void FixPhaseNotes()
    {
        string[] notes = {
            "1.  인트로 - 손 인식 + 스캔 (5초)",
            "1.5 프롤로그 - 프로젝트 소개 UI",
            "2.  부자재/문양 선택 - Pinch",
            "3.  조작 적응 - Pinch/Drag/Scale 연습",
            "4.  기단 생성 및 고정 - XZ/Y 스케일 + 망치질",
            "5.  기둥 배치 및 고정 - 망치질",
            "6.  보아지 끼우기 → 대들보 생성 - Pinch Snap",
            "7.  지붕 생성 및 고정 - 망치질",
            "8.  레이어 빌드 애니메이션 (자동)",
            "9.  차경 연출 및 공간 진입 - Push",
            "10. 사계절/낮밤 선택",
            "11. 바람 시점 체험 (자동)",
            "12. 체험 종료 및 회고 (자동)"
        };

        for (int i = 0; i < phases.Length && i < notes.Length; i++)
            phases[i].note = notes[i];

        UnityEditor.EditorUtility.SetDirty(this);
        Debug.Log("[ScenarioManager] Phase 노트 정리 완료.");
    }

    [ContextMenu("Insert Bracket Phase at index 6 (기존 데이터 보존)")]
    void InsertBracketPhase()
    {
        if (phases == null || phases.Length == 0)
        {
            Debug.LogWarning("[ScenarioManager] phases 배열이 비어있습니다. 먼저 Initialize를 실행하세요.");
            return;
        }

        // 이미 Bracket이 있으면 중복 삽입 방지
        foreach (var p in phases)
            if (p.phase == ScenarioPhase.Bracket) { Debug.LogWarning("[ScenarioManager] Bracket Phase가 이미 존재합니다."); return; }

        int insertAt = 6;
        var newPhases = new PhaseConfig[phases.Length + 1];

        // index 0~5 복사 (Intro ~ Floor, 변경 없음)
        for (int i = 0; i < insertAt; i++)
            newPhases[i] = phases[i];

        // index 6: 새 Bracket Phase
        newPhases[insertAt] = new PhaseConfig
        {
            phase = ScenarioPhase.Bracket,
            note = "6. 보아지 끼우기 → 대들보 생성 - Pinch Snap",
            activateOnEnter = new GameObject[0],
            deactivateOnEnter = new GameObject[0],
            onEnter = new UnityEvent(),
            onExit = new UnityEvent()
        };

        // index 7 이후: 기존 데이터 복사 + phase enum 값만 +1
        for (int i = insertAt; i < phases.Length; i++)
        {
            newPhases[i + 1] = phases[i];
            newPhases[i + 1].phase = (ScenarioPhase)(i + 1);
        }

        phases = newPhases;
        UnityEditor.EditorUtility.SetDirty(this);
        Debug.Log("[ScenarioManager] Bracket Phase 삽입 완료. 기존 연결은 보존됐습니다.");
    }

    // Inspector에서 phases 배열 초기화 시 Phase enum 자동 세팅 도와주는 버튼
    [ContextMenu("Initialize Phases (13개 자동 생성)")]
    void InitializePhases()
    {
        phases = new PhaseConfig[13];
        string[] notes = {
            "1.  인트로 - 손 인식 + 스캔 (5초)",
            "1.5 프롤로그 - 프로젝트 소개 UI",
            "2.  부자재/문양 선택 - Pinch",
            "3.  조작 적응 - Pinch/Drag/Scale 연습",
            "4.  기단 생성 및 고정 - XZ/Y 스케일 + 망치질",
            "5.  기둥 배치 및 고정 - 망치질",
            "6.  보아지 끼우기 → 대들보 생성 - Pinch Snap",
            "7.  지붕 생성 및 고정 - 망치질",
            "8.  레이어 빌드 애니메이션 (자동)",
            "9.  차경 연출 및 공간 진입 - Push",
            "10. 사계절/낮밤 선택",
            "11. 바람 시점 체험 (자동)",
            "12. 체험 종료 및 회고 (자동)"
        };
        for (int i = 0; i < 13; i++)
        {
            phases[i] = new PhaseConfig
            {
                phase = (ScenarioPhase)i,
                note = notes[i],
                activateOnEnter = new GameObject[0],
                deactivateOnEnter = new GameObject[0],
                onEnter = new UnityEvent(),
                onExit = new UnityEvent()
            };
        }
        // LayerBuild(index 8)는 애니메이션 끝나면 자동 다음
        phases[8].autoAdvanceAfterSeconds = 4f;

        UnityEditor.EditorUtility.SetDirty(this);
    }
#endif
}
