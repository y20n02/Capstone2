using UnityEngine;

/// <summary>
/// 기둥 프리팹 루트에 부착.
/// 상태 관리, FeedbackManager 연동, 스케일 캐스케이드를 담당합니다.
///
/// [씬 계층 구조]
/// 원기둥 (PillarController)       ← 이 스크립트
///   └── 기둥머리 (PillarCapPlacer) ← 자식으로 배치하면 스케일 자동 cascade
/// </summary>
[RequireComponent(typeof(PillarCapPlacer))]
public class PillarController : MonoBehaviour
{
    [Header("렌더러")]
    [Tooltip("기둥 본체 메시 렌더러")]
    public Renderer pillarRenderer;

    [Header("Y축 스케일 제한")]
    public float minScaleY = 0.5f;
    public float maxScaleY = 4.0f;

    // ── 상태 ──────────────────────────────────────────────────────
    public PillarBuildState State      { get; private set; } = PillarBuildState.Idle;
    public int              GridSlotIndex { get; set; }      = -1;

    /// <summary>스케일 변경 시 발생 — 지붕 등 연동 요소가 구독합니다.</summary>
    public event System.Action<float> OnScaleYChanged;

    private PillarCapPlacer _capPlacer;
    private int             _strikeCount = 0;

    void Awake()
    {
        _capPlacer = GetComponent<PillarCapPlacer>();

        // 렌더러 자동 탐색
        if (pillarRenderer == null)
            pillarRenderer = GetComponentInChildren<Renderer>();

        ApplyFeedback(FeedbackState.Idle);
    }

    // ── 상태 전환 ─────────────────────────────────────────────────

    public void SetState(PillarBuildState newState)
    {
        if (State == PillarBuildState.Fixed) return;
        State = newState;

        FeedbackState fb = newState switch
        {
            PillarBuildState.Idle    => FeedbackState.Idle,
            PillarBuildState.InRange => FeedbackState.InRange,
            PillarBuildState.Held    => FeedbackState.Held,
            PillarBuildState.Placed  => FeedbackState.SnapReady,
            PillarBuildState.Fixed   => FeedbackState.Fixed,
            _                        => FeedbackState.Idle
        };
        ApplyFeedback(fb);
    }

    // ── 망치질 진행 ───────────────────────────────────────────────

    /// <summary>HammerStrikeDetector.OnHammerStrike → 이 함수에 연결하세요.</summary>
    public void OnStrikeReceived(Vector3 strikePos)
    {
        // 페이즈 체크
        if (HanokBuildManager.Instance != null &&
            !HanokBuildManager.Instance.CanHammer) return;

        // PillarCapPlacer에 타격 전달
        _capPlacer?.OnStrikeReceived(strikePos);

        // 타격 순간 흰 플래시 피드백
        FeedbackManager.Instance?.HitFlash(pillarRenderer);

        // 진행도 색상 업데이트
        _strikeCount++;
        int required = _capPlacer ? _capPlacer.requiredStrikes : 3;
        FeedbackManager.Instance?.ShowProgress(pillarRenderer, _strikeCount, required);
    }

    /// <summary>PillarCapPlacer 고정 완료 시 호출됩니다.</summary>
    public void OnCapFixed()
    {
        State = PillarBuildState.Fixed;
        FeedbackManager.Instance?.Flash(pillarRenderer, success: true, () =>
            ApplyFeedback(FeedbackState.Fixed));

        HanokBuildManager.Instance?.CheckPillarFixComplete();
    }

    // ── 위치 이동 ─────────────────────────────────────────────────

    public void MoveTo(Vector3 worldPos)
    {
        if (State != PillarBuildState.Held) return;
        transform.position = worldPos;
    }

    // ── Y축 스케일 (cascade) ──────────────────────────────────────

    /// <summary>
    /// 기둥 높이 조절. 기둥머리가 자식이면 자동으로 따라옵니다.
    /// </summary>
    public void AdjustScaleY(float delta)
    {
        if (State == PillarBuildState.Fixed) return;

        float newY = Mathf.Clamp(
            transform.localScale.y + delta,
            minScaleY, maxScaleY
        );
        transform.localScale = new Vector3(
            transform.localScale.x,
            newY,
            transform.localScale.z
        );

        OnScaleYChanged?.Invoke(newY);
    }

    // ── 범위 감지 ─────────────────────────────────────────────────

    public void OnHandEnterRange()
    {
        if (State == PillarBuildState.Idle)
            SetState(PillarBuildState.InRange);
    }

    public void OnHandExitRange()
    {
        if (State == PillarBuildState.InRange)
            SetState(PillarBuildState.Idle);
    }

    // ── 내부 ──────────────────────────────────────────────────────

    private void ApplyFeedback(FeedbackState state)
    {
        if (pillarRenderer == null) return;
        FeedbackManager.Instance?.SetState(pillarRenderer, state);
    }

#if UNITY_EDITOR
    void OnDrawGizmosSelected()
    {
        UnityEditor.Handles.Label(
            transform.position + Vector3.up * 0.2f,
            $"[{State}]  slot:{GridSlotIndex}  scaleY:{transform.localScale.y:F2}"
        );
    }
#endif
}
