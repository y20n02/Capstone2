using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// ?쒖삦 嫄댁텞 ?쒕??덉씠???꾩껜 ?먮쫫??愿由ы빀?덈떎.
/// ?ъ쓽 以묒떖 ?ㅻ툕?앺듃??遺李⑺븯?몄슂.
///
/// [?④퀎蹂??덉슜 ?명꽣?숈뀡]
/// Intro          : ?놁쓬 (???몄떇 ?湲?
/// MaterialSelect : Pinch濡??щ즺 ?좏깮
/// FoundationSetup: ?묒넀 ?ㅼ??쇰줈 ?吏 ?ㅼ젙 ??留앹튂吏??뺤젙
/// PillarPlace    : Pinch+Drag 諛곗튂, ?묒넀 Y?ㅼ???議곗젅
/// PillarFix      : 留앹튂吏덈줈 湲곕뫁 怨좎젙
/// RoofAssemble   : Pinch+Drag 吏遺?議곕┰ ??留앹튂吏??뺤젙
/// Appreciation   : ?곸링 ?좊땲硫붿씠???먮룞 ?ъ깮
/// </summary>
public class HanokBuildManager : MonoBehaviour
{
    public static HanokBuildManager Instance { get; private set; }

    [Header("?꾩옱 ?④퀎")]
    [SerializeField] private BuildPhase _currentPhase = BuildPhase.Intro;
    public BuildPhase CurrentPhase => _currentPhase;

    [Header("?④퀎蹂??명꽣?숈뀡 ?덉슜 ?щ?")]
    public bool allowPinchDrag   = false;
    public bool allowTwoHandScale = false;
    public bool allowHammer      = false;
    public bool allowHandMenu    = true;

    [Header("Inspector")]
    public UnityEvent<BuildPhase> OnPhaseChanged;

    // ?④퀎蹂??덉슜 ?명꽣?숈뀡 ?뚯씠釉?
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

    // ?? ?④퀎 ?꾪솚 API ??????????????????????????????????????????????

    public void GoToPhase(BuildPhase phase)
    {
        if (_currentPhase == phase) return;
        _currentPhase = phase;
        ApplyPhase(phase);
        OnPhaseChanged?.Invoke(phase);
        Debug.Log($"[HanokBuildManager] ?④퀎 ?꾪솚 ??{phase}");
    }

    public void NextPhase()
    {
        int next = (int)_currentPhase + 1;
        if (next <= (int)BuildPhase.Appreciation)
            GoToPhase((BuildPhase)next);
    }

    // ?? ?명꽣?숈뀡 ?덉슜 議고쉶 ????????????????????????????????????????

    public bool CanPinchDrag    => allowPinchDrag;
    public bool CanTwoHandScale => allowTwoHandScale;
    public bool CanHammer       => allowHammer;
    public bool CanHandMenu     => allowHandMenu;

    // ?? ?④퀎 吏꾪뻾 議곌굔 ?먮룞 泥댄겕 ?????????????????????????????????

    /// <summary>PillarFix ?④퀎: 紐⑤뱺 湲곕뫁??Fixed硫??먮룞?쇰줈 ?ㅼ쓬 ?④퀎 ?대룞</summary>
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
            Debug.Log("[HanokBuildManager] 紐⑤뱺 湲곕뫁 怨좎젙 ?꾨즺 ??RoofAssemble 吏꾩엯");
            GoToPhase(BuildPhase.RoofAssemble);
        }
    }

    // ?? ?대? ??????????????????????????????????????????????????????

    private void ApplyPhase(BuildPhase phase)
    {
        var (pd, ts, hm, menu) = _phasePermissions[(int)phase];
        allowPinchDrag    = pd;
        allowTwoHandScale = ts;
        allowHammer       = hm;
        allowHandMenu     = menu;
    }
}
