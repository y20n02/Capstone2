using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// 한옥 건축 시뮬레이션 전체 흐름을 관리합니다.
/// 씬의 중심 오브젝트에 부착하세요.
///
/// [단계별 허용 인터랙션]
/// Intro          : 없음 (손 인식 대기)
/// MaterialSelect : Pinch로 재료 선택
/// FoundationSetup: 양손 스케일로 대지 설정 → 망치질 확정
/// PillarPlace    : Pinch+Drag 배치, 양손 Y스케일 조절
/// PillarFix      : 망치질로 기둥 고정
/// RoofAssemble   : Pinch+Drag 지붕 조립 → 망치질 확정
/// Appreciation   : 적층 애니메이션 자동 재생
/// </summary>
public class HanokBuildManager : MonoBehaviour
{
    public static HanokBuildManager Instance { get; private set; }

    [Header("현재 단계")]
    [SerializeField] private BuildPhase _currentPhase = BuildPhase.Intro;
    public BuildPhase CurrentPhase => _currentPhase;

    [Header("단계별 인터랙션 허용 여부")]
    public bool allowPinchDrag   = false;
    public bool allowTwoHandScale = false;
    public bool allowHammer      = false;
    public bool allowHandMenu    = true;

    [Header("이벤트")]
    public UnityEvent<BuildPhase> OnPhaseChanged;

    // 단계별 허용 인터랙션 테이블
    // [BuildPhase] = (pinchDrag, twoHandScale, hammer, handMenu)
    private static readonly (bool, bool, bool, bool)[] _phasePermissions =
    {
        (false, false, false, false), // Intro
        (true,  false, false, true),  // MaterialSelect
        (false, true,  true,  true),  // FoundationSetup
        (true,  true,  false, true),  // PillarPlace
        (false, false, true,  true),  // PillarFix
        (true,  false, true,  true),  // RoofAssemble
        (false, false, false, true),  // Appreciation
    };

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }

    void Start() => ApplyPhase(_currentPhase);

    // ── 단계 전환 API ──────────────────────────────────────────────

    public void GoToPhase(BuildPhase phase)
    {
        if (_currentPhase == phase) return;
        _currentPhase = phase;
        ApplyPhase(phase);
        OnPhaseChanged?.Invoke(phase);
        Debug.Log($"[HanokBuildManager] 단계 전환 → {phase}");
    }

    public void NextPhase()
    {
        int next = (int)_currentPhase + 1;
        if (next <= (int)BuildPhase.Appreciation)
            GoToPhase((BuildPhase)next);
    }

    // ── 인터랙션 허용 조회 ────────────────────────────────────────

    public bool CanPinchDrag    => allowPinchDrag;
    public bool CanTwoHandScale => allowTwoHandScale;
    public bool CanHammer       => allowHammer;
    public bool CanHandMenu     => allowHandMenu;

    // ── 단계 진행 조건 자동 체크 ─────────────────────────────────

    /// <summary>PillarFix 단계: 모든 기둥이 Fixed면 자동으로 다음 단계 이동</summary>
    public void CheckPillarFixComplete()
    {
        if (_currentPhase != BuildPhase.PillarFix) return;

        var pillars = FindObjectsByType<PillarController>(FindObjectsSortMode.None);
        if (pillars.Length == 0) return;

        bool allFixed = true;
        foreach (var p in pillars)
            if (p.State != PillarBuildState.Fixed) { allFixed = false; break; }

        if (allFixed)
        {
            Debug.Log("[HanokBuildManager] 모든 기둥 고정 완료 → RoofAssemble 진입");
            GoToPhase(BuildPhase.RoofAssemble);
        }
    }

    // ── 내부 ──────────────────────────────────────────────────────

    private void ApplyPhase(BuildPhase phase)
    {
        var (pd, ts, hm, menu) = _phasePermissions[(int)phase];
        allowPinchDrag    = pd;
        allowTwoHandScale = ts;
        allowHammer       = hm;
        allowHandMenu     = menu;
    }
}
