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
/// 14개 Phase를 순차 진행하며, 각 Phase 진입/종료 시 오브젝트 활성화 및 이벤트를 실행한다.
///
/// 사용법:
///   1. 씬에 빈 오브젝트 생성 → 이 스크립트 붙이기
///   2. Inspector의 phases 배열에 14개 Phase 설정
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

    /// <summary>
    /// 23단계 시나리오 매핑. 주석의 번호(①~㉓)는 project_overview.md 단계 번호.
    /// enum 정수값은 직렬화 호환성 때문에 옛값 유지. 새 단계는 15부터 추가.
    /// </summary>
    public enum ScenarioPhase
    {
        // === 도입부 ===
        Prologue = 1,           // ① 오프닝 시네마틱
        Intro = 0,              // ② 손 인식·로딩

        // === 기초 / 재료 ===
        Adaptation = 3,         // ③ 기단 배치
        MaterialSelect = 2,     // ④ 목재 선택

        // === 골조 ===
        Floor = 4,              // ⑤ 기둥 배치 (옛 이름 유지)
        Pillar = 5,             // ⑥ 보아지 결구 (옛 이름 유지)
        Bracket = 6,            // ⑦ 창방 체결 (옛 이름 유지)
        Roof = 7,               // ⑧ 주두 결합 (옛 이름 유지)
        Daedulbo = 15,          // ⑨ 대들보 거치 — 미구현
        Soro = 16,              // ⑩ 소로·장여·도리 자동 적층
        UpperFrame = 25,        // ⑨/⑩ 사이 보조 — 동자주·종보·중도리 자동 적층
        Cheoma = 26,            // ⑬ 보조 — 추녀+처마 자동 적층 (서까래 직후)
        SumaksaeSelect = 27,    // ⑭ 수막새 문양 선택 (기와 단계 직전)
        Nabijang = 17,          // ⑪ 나비장 결구 — 미구현 (아트팀 연출 대기)
        Marudori = 18,          // ⑫ 마루도리·상량식 — 마루대공 적층 → 마루도리 미니게임
        Rafter = 13,            // ⑬ 서까래 적층

        // === 지붕 / 외장 ===
        TileSelect = 19,        // ⑭ 기와 색상·수막새 선택 — 미구현
        TilePlace = 20,         // ⑮ 기와 배열 — 미구현
        MaruTile = 21,          // ⑯ 마루기와 마감 — 미구현
        Wall = 14,              // ⑰ 벽 미장 (미완성)
        Changhoji = 22,         // ⑱ 창호지 시공 — 미구현
        Nangan = 23,            // ⑲ 난간 디자인 — 미구현

        // === 완성 / 체험 / 마무리 ===
        LayerBuild = 8,         // ⑳ 한옥 완성·360도 로테이션
        BorrowedScenery = 9,    // ㉑ 차경 연출
        Ending = 24,            // ㉒ 엔딩 영상 — 미구현
        Review = 12             // ㉓ 방명록 (옛 이름 유지)

        // 제거됨: SeasonTime, WindView (시나리오에서 빠짐)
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

    [Header("단계별 설정 (배열 순서 = Phase 순서, 14개)")]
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
        // 프로그램 처음부터 재시작 (F5 → 첫 빌드 씬을 통째로 재로드해 모든 상태 리셋).
        // 디버그 키 가드(enableDebugKeys)와 무관하게 항상 작동 — 시연 중 운영자 리셋용.
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.f5Key.wasPressedThisFrame)
#else
        if (Input.GetKeyDown(KeyCode.F5))
#endif
        {
            Time.timeScale = 1f;
            UnityEngine.SceneManagement.SceneManager.LoadScene(0);
            return;
        }

        if (!enableDebugKeys) return;

#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        if (kb == null) return;

        // 1~9 -> phase array index 0~8, 0 -> 9, - -> 10, = -> 11, \ -> 12
        if (kb.digit1Key.wasPressedThisFrame) GoToPhaseIndex(0);
        if (kb.digit2Key.wasPressedThisFrame) GoToPhaseIndex(1);
        if (kb.digit3Key.wasPressedThisFrame) GoToPhaseIndex(2);
        if (kb.digit4Key.wasPressedThisFrame) GoToPhaseIndex(3);
        if (kb.digit5Key.wasPressedThisFrame) GoToPhaseIndex(4);
        if (kb.digit6Key.wasPressedThisFrame) GoToPhaseIndex(5);
        if (kb.digit7Key.wasPressedThisFrame) GoToPhaseIndex(6);
        if (kb.digit8Key.wasPressedThisFrame) GoToPhaseIndex(7);
        if (kb.digit9Key.wasPressedThisFrame) GoToPhaseIndex(8);
        if (kb.digit0Key.wasPressedThisFrame) GoToPhaseIndex(9);
        if (kb.minusKey.wasPressedThisFrame)  GoToPhaseIndex(10);
        if (kb.equalsKey.wasPressedThisFrame) GoToPhaseIndex(11);
        if (kb.backslashKey.wasPressedThisFrame) GoToPhaseIndex(12);
        // Space는 마루도리(박수)/마루기와(망치) 입력으로 쓰이므로 그 페이즈에선 페이즈 점프 막음
        if (kb.spaceKey.wasPressedThisFrame && !SpaceIsConsumedByPhase())  AdvancePhase();
        // F = 기단 슬램 강제 발화 (립모션 없이 후처리 테스트용)
        if (kb.fKey.wasPressedThisFrame && CurrentPhase == ScenarioPhase.Adaptation)
            DebugForceFloorSlam();
        // R = 서까래 스와이프 강제 발화
        if (kb.rKey.wasPressedThisFrame && CurrentPhase == ScenarioPhase.Rafter)
            DebugForceRafterSwipe();
#else
        // 1~9 -> phase array index 0~8, 0 -> 9, - -> 10, = -> 11, \ -> 12
        for (int i = 0; i < 9; i++)
        {
            if (Input.GetKeyDown(KeyCode.Alpha1 + i)) GoToPhaseIndex(i);
        }
        if (Input.GetKeyDown(KeyCode.Alpha0))    GoToPhaseIndex(9);
        if (Input.GetKeyDown(KeyCode.Minus))     GoToPhaseIndex(10);
        if (Input.GetKeyDown(KeyCode.Equals))    GoToPhaseIndex(11);
        if (Input.GetKeyDown(KeyCode.Backslash)) GoToPhaseIndex(12);
        // Space는 마루도리(박수)/마루기와(망치) 입력으로 쓰이므로 그 페이즈에선 페이즈 점프 막음
        if (Input.GetKeyDown(KeyCode.Space) && !SpaceIsConsumedByPhase())     AdvancePhase();
        // F = 기단(Adaptation) 페이즈에서 슬램(망치 3타 확정) 연출 강제 발화 — 립모션 없이 페이드아웃 등 후처리 테스트용
        if (Input.GetKeyDown(KeyCode.F) && CurrentPhase == ScenarioPhase.Adaptation)
            DebugForceFloorSlam();
        // R = 서까래(Rafter) 페이즈에서 스와이프 강제 발화 (립모션 없이 적층 트리거)
        if (Input.GetKeyDown(KeyCode.R) && CurrentPhase == ScenarioPhase.Rafter)
            DebugForceRafterSwipe();
#endif
    }

    void DebugForceFloorSlam()
    {
        var floor = FindObjectOfType<FloorScaleController>();
        if (floor != null && floor.onSlamStart != null)
        {
            floor.onSlamStart.Invoke();
            Debug.Log("[ScenarioManager DEBUG] F키 → FloorScaleController.onSlamStart 강제 발화");
        }
    }

    void DebugForceRafterSwipe()
    {
        var rafter = FindObjectOfType<Hanok.Interaction.RafterPhaseController>();
        if (rafter != null) rafter.DebugForceSwipe();
        else Debug.LogWarning("[ScenarioManager DEBUG] RafterPhaseController 못 찾음");
    }

    /// <summary>현재 페이즈가 Space 키를 자체 입력으로 쓰면 true (디버그 페이즈 점프 막음).</summary>
    bool SpaceIsConsumedByPhase()
    {
        return CurrentPhase == ScenarioPhase.Marudori
            || CurrentPhase == ScenarioPhase.MaruTile;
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
        GoToPhase(phases[next].phase);
    }

    private void GoToPhaseIndex(int index)
    {
        if (phases == null || index < 0 || index >= phases.Length)
        {
            Debug.LogWarning($"[ScenarioManager] phase index {index} 설정이 없습니다.");
            return;
        }

        GoToPhase(phases[index].phase);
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
        RaisePhaseChanged(cfg.phase);

        // 자동 전환
        if (cfg.autoAdvanceAfterSeconds > 0f)
            autoAdvanceCoroutine = StartCoroutine(AutoAdvance(cfg.autoAdvanceAfterSeconds));
    }

    /// <summary>
    /// OnPhaseChanged 구독자를 개별 try-catch로 호출한다.
    /// 씬 재로드로 파괴됐는데 구독 해제가 안 된 stale 핸들러가 예외(MissingReferenceException)를
    /// 던져도 나머지 구독자 호출이 끊기지 않게 격리하고, 죽은 핸들러는 발견 즉시 구독에서 떼어낸다.
    /// 차경 씬을 다녀와 한옥 씬이 재로드돼도 시나리오가 처음부터 끝까지 정상 진행되도록 보장한다.
    /// </summary>
    private static void RaisePhaseChanged(ScenarioPhase phase)
    {
        var handlers = OnPhaseChanged;
        if (handlers == null) return;
        foreach (var d in handlers.GetInvocationList())
        {
            var cb = (Action<ScenarioPhase>)d;
            // 파괴된 MonoBehaviour 구독자(죽은 핸들러)는 호출하지 않고 구독에서 떼어낸다.
            if (d.Target is UnityEngine.Object obj && obj == null)
            {
                OnPhaseChanged -= cb;
                continue;
            }
            try { cb(phase); }
            catch (System.Exception e) { Debug.LogException(e); }
        }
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
    /// 이후 항목의 기존 데이터를 보존한다.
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
            "7.5 서까래 적층 - Swipe",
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

        // index 7 이후: 기존 데이터 보존
        for (int i = insertAt; i < phases.Length; i++)
        {
            newPhases[i + 1] = phases[i];
        }

        phases = newPhases;
        UnityEditor.EditorUtility.SetDirty(this);
        Debug.Log("[ScenarioManager] Bracket Phase 삽입 완료. 기존 연결은 보존됐습니다.");
    }

    // Inspector에서 phases 배열 초기화 시 Phase enum 자동 세팅 도와주는 버튼
    [ContextMenu("Initialize Phases (23개 자동 생성)")]
    void InitializePhases()
    {
        ScenarioPhase[] order = {
            ScenarioPhase.Prologue,         // ①
            ScenarioPhase.Intro,            // ②
            ScenarioPhase.Adaptation,       // ③
            ScenarioPhase.MaterialSelect,   // ④
            ScenarioPhase.Floor,            // ⑤
            ScenarioPhase.Pillar,           // ⑥
            ScenarioPhase.Bracket,          // ⑦
            ScenarioPhase.Roof,             // ⑧
            ScenarioPhase.Daedulbo,         // ⑨
            ScenarioPhase.Soro,             // ⑩
            ScenarioPhase.Nabijang,         // ⑪
            ScenarioPhase.Marudori,         // ⑫
            ScenarioPhase.Rafter,           // ⑬
            ScenarioPhase.TileSelect,       // ⑭
            ScenarioPhase.TilePlace,        // ⑮
            ScenarioPhase.MaruTile,         // ⑯
            ScenarioPhase.Wall,             // ⑰
            ScenarioPhase.Changhoji,        // ⑱
            ScenarioPhase.Nangan,           // ⑲
            ScenarioPhase.LayerBuild,       // ⑳ (360도 회전)
            ScenarioPhase.BorrowedScenery,  // ㉑
            ScenarioPhase.Ending,           // ㉒
            ScenarioPhase.Review            // ㉓
        };

        phases = new PhaseConfig[order.Length];
        string[] notes = {
            "① 오프닝 시네마틱",
            "② 손 인식·로딩",
            "③ 기단 배치",
            "④ 목재 선택 (소나무/느티/참)",
            "⑤ 기둥 배치·고정 (망치질)",
            "⑥ 보아지 결구",
            "⑦ 창방 체결 (좌우 동시 망치)",
            "⑧ 주두 결합 (90도 회전)",
            "⑨ 대들보 거치",
            "⑩ 소로 고정",
            "⑪ 나비장 결구",
            "⑫ 마루도리·상량식",
            "⑬ 서까래 적층 (스와이프)",
            "⑭ 기와 색상·수막새 선택",
            "⑮ 기와 배열",
            "⑯ 마루기와 마감",
            "⑰ 벽 미장 (TNTC PaintingSystem)",
            "⑱ 창호지 시공",
            "⑲ 난간 디자인 선택",
            "⑳ 한옥 완성·360도 로테이션",
            "㉑ 차경 연출",
            "㉒ 엔딩 영상",
            "㉓ 방명록"
        };
        for (int i = 0; i < phases.Length; i++)
        {
            phases[i] = new PhaseConfig
            {
                phase = order[i],
                note = notes[i],
                activateOnEnter = new GameObject[0],
                deactivateOnEnter = new GameObject[0],
                onEnter = new UnityEvent(),
                onExit = new UnityEvent()
            };
        }
        // LayerBuild(index 9)는 애니메이션 끝나면 자동 다음
        phases[9].autoAdvanceAfterSeconds = 4f;

        UnityEditor.EditorUtility.SetDirty(this);
    }
#endif
}
