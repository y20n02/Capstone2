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
        Intro           = 0,    // 1.  손 인식 → 스캔
        Prologue        = 1,    // 1.5 프로젝트 소개 UI
        MaterialSelect  = 2,    // 2.  부자재 및 문양 선택
        Floor           = 3,    // 3.  기단 + 주초 (단일 페이즈, 핀치 스케일링 → 주초 자동 낙하)
        Pillar          = 4,    // 4.  기둥 배치 및 고정
        Bracket         = 5,    // 5.  보아지 끼우기 → 대들보 생성
        Roof            = 6,    // 6.  지붕 생성 및 고정
        LayerBuild      = 7,    // 7.  레이어 빌드 애니메이션 (자동)
        BorrowedScenery = 8,    // 8.  차경 연출 및 공간 진입
        SeasonTime      = 9,    // 9.  사계절/낮밤 선택
        WindView        = 10,   // 10. 바람 시점 체험
        Review          = 11    // 11. 체험 종료 및 회고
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

    [Header("단계별 설정 (배열 순서 = Phase 순서, 12개)")]
    public PhaseConfig[] phases;

    [Header("디버그")]
    [Tooltip("키보드 1~9,0,-,= 키로 단계 점프 (에디터 테스트용, 12개 페이즈)")]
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

        // 1~9 → Phase 0~8, 0 → Phase 9, - → Phase 10, = → Phase 11
        // 매핑: 1=Intro, 2=Prologue, 3=Material, 4=Floor(기단+주초), 5=Pillar, 6=Bracket,
        //       7=Roof, 8=LayerBuild, 9=BorrowedScenery, 0=SeasonTime, -=WindView, ==Review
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
        if (kb.spaceKey.wasPressedThisFrame)  AdvancePhase();
#else
        // 1~9 → Phase 0~8, 0 → Phase 9, - → Phase 10, = → Phase 11
        for (int i = 0; i < 9; i++)
        {
            if (Input.GetKeyDown(KeyCode.Alpha1 + i)) GoToPhase((ScenarioPhase)i);
        }
        if (Input.GetKeyDown(KeyCode.Alpha0))    GoToPhase((ScenarioPhase)9);
        if (Input.GetKeyDown(KeyCode.Minus))     GoToPhase((ScenarioPhase)10);
        if (Input.GetKeyDown(KeyCode.Equals))    GoToPhase((ScenarioPhase)11);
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

    /// <summary>특정 Phase로 직접 전환. 디버그 키 점프(예: 4번키 → Floor) 시
    /// 거치지 않은 이전 페이즈 오브젝트들이 그대로 켜져있는 것을 방지하기 위해
    /// 모든 phase의 activateOnEnter를 자동으로 비활성화한 후 현재 phase만 활성화한다.</summary>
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

        // ── 안전 비활성화: 다른 페이즈의 activate에 등록된 오브젝트는 모두 끔 ──
        // (점프 시 거치지 않은 페이즈 잔재 제거)
        var keepActive = new System.Collections.Generic.HashSet<GameObject>();
        if (cfg.activateOnEnter != null)
            foreach (var go in cfg.activateOnEnter)
                if (go != null) keepActive.Add(go);

        foreach (var p in phases)
        {
            if (p?.activateOnEnter == null) continue;
            foreach (var go in p.activateOnEnter)
                if (go != null && !keepActive.Contains(go)) go.SetActive(false);
        }

        // 명시적 deactivateOnEnter (추가 보호)
        if (cfg.deactivateOnEnter != null)
            foreach (var go in cfg.deactivateOnEnter)
                if (go != null) go.SetActive(false);

        // 현재 페이즈 활성화
        if (cfg.activateOnEnter != null)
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
    private static readonly string[] PhaseNotes12 =
    {
        "1.  인트로 - 손 인식 + 스캔 (5초)",
        "1.5 프롤로그 - 프로젝트 소개 UI",
        "2.  부자재/문양 선택 - Pinch",
        "3.  기단 + 주초 - 양손 핀치+벌리기 균일 스케일 → 주초 자동 낙하",
        "4.  기둥 배치 및 고정 - 망치질",
        "5.  보아지 끼우기 → 대들보 생성 - Pinch Snap",
        "6.  지붕 생성 및 고정 - 망치질",
        "7.  레이어 빌드 애니메이션 (자동)",
        "8.  차경 연출 및 공간 진입 - Push",
        "9.  사계절/낮밤 선택",
        "10. 바람 시점 체험 (자동)",
        "11. 체험 종료 및 회고 (자동)"
    };

    [ContextMenu("Fix Phase Notes (노트 텍스트만 정리)")]
    void FixPhaseNotes()
    {
        for (int i = 0; i < phases.Length && i < PhaseNotes12.Length; i++)
            phases[i].note = PhaseNotes12[i];
        UnityEditor.EditorUtility.SetDirty(this);
        Debug.Log("[ScenarioManager] Phase 노트 정리 완료.");
    }

    /// <summary>
    /// 기존 phases 배열에서 Adaptation(옛 enum 값 3) 항목을 제거하고,
    /// 그 뒤 항목의 phase enum 값을 -1 시프트한다.
    /// 새 enum: Adaptation 없음, Floor=3 부터 정렬.
    /// 기존 오브젝트 연결·이벤트는 모두 보존된다.
    /// </summary>
    [ContextMenu("Migrate: Remove Adaptation (Adaptation 제거 + 정수값 -1 시프트)")]
    void MigrateRemoveAdaptation()
    {
        if (phases == null || phases.Length == 0)
        {
            Debug.LogWarning("[ScenarioManager] phases 배열이 비어있습니다.");
            return;
        }

        var list = new List<PhaseConfig>(phases.Length);
        for (int i = 0; i < phases.Length; i++)
        {
            int v = (int)phases[i].phase;
            // 옛 Adaptation 자리 (정수값 3) — 새 enum의 Floor 자리지만,
            // 마이그레이션 직후 한 번만 호출하므로 인덱스 3은 옛 Adaptation으로 간주해 제거.
            if (i == 3 && v == 3) continue;

            // 옛 정수값 4 이상은 -1 시프트
            if (v >= 4) phases[i].phase = (ScenarioPhase)(v - 1);
            list.Add(phases[i]);
        }
        phases = list.ToArray();

        // 노트 새 enum 기준으로 갱신
        for (int i = 0; i < phases.Length && i < PhaseNotes12.Length; i++)
            phases[i].note = PhaseNotes12[i];

        UnityEditor.EditorUtility.SetDirty(this);
        Debug.Log($"[ScenarioManager] Adaptation 제거 마이그레이션 완료. 현재 {phases.Length}개 페이즈.");
    }

    [ContextMenu("Initialize Phases (12개 자동 생성)")]
    void InitializePhases()
    {
        phases = new PhaseConfig[12];
        for (int i = 0; i < 12; i++)
        {
            phases[i] = new PhaseConfig
            {
                phase = (ScenarioPhase)i,
                note = PhaseNotes12[i],
                activateOnEnter = new GameObject[0],
                deactivateOnEnter = new GameObject[0],
                onEnter = new UnityEvent(),
                onExit = new UnityEvent()
            };
        }
        // LayerBuild(index 7)는 애니메이션 끝나면 자동 다음
        phases[7].autoAdvanceAfterSeconds = 4f;

        UnityEditor.EditorUtility.SetDirty(this);
    }
#endif
}
