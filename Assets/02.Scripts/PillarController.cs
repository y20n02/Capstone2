using UnityEngine;

using Hanok.Managers;

/// <summary>
/// 湲곕뫁 ?꾨━??猷⑦듃??遺李?
/// ?곹깭 愿由? FeedbackManager ?곕룞, ?ㅼ???罹먯뒪耳?대뱶瑜??대떦?⑸땲??
///
/// [??怨꾩링 援ъ“]
/// ?먭린??(PillarController)       ?????ㅽ겕由쏀듃
///   ?붴?? 湲곕뫁癒몃━ (PillarCapPlacer) ???먯떇?쇰줈 諛곗튂?섎㈃ ?ㅼ????먮룞 cascade
/// </summary>
[RequireComponent(typeof(PillarCapPlacer))]
public class PillarController : MonoBehaviour
{
    [Header("Inspector")]
    [Tooltip("Inspector field.")]
    public Renderer pillarRenderer;

    [Header("Y異??ㅼ????쒗븳")]
    public float minScaleY = 0.5f;
    public float maxScaleY = 4.0f;

    [Header("Scale Feedback")]
    [Tooltip("White/red bounds outline shown while the pillar height is being adjusted.")]
    public PillarScaleOutline scaleOutline;

    // ?? ?곹깭 ??????????????????????????????????????????????????????
    public PillarBuildState State      { get; private set; } = PillarBuildState.Idle;
    public int              GridSlotIndex { get; set; }      = -1;

    /// <summary>?ㅼ???蹂寃???諛쒖깮 ??吏遺????곕룞 ?붿냼媛 援щ룆?⑸땲??</summary>
    public event System.Action<float> OnScaleYChanged;

    private PillarCapPlacer _capPlacer;
    private int             _strikeCount = 0;

    void Awake()
    {
        _capPlacer = GetComponent<PillarCapPlacer>();

        // ?뚮뜑???먮룞 ?먯깋
        if (pillarRenderer == null)
            pillarRenderer = GetComponentInChildren<Renderer>();

        if (scaleOutline == null)
            scaleOutline = GetComponent<PillarScaleOutline>();
        if (scaleOutline == null)
            scaleOutline = gameObject.AddComponent<PillarScaleOutline>();
        scaleOutline.targetRenderer = pillarRenderer;

        ApplyFeedback(FeedbackState.Idle);
    }

    // ?? ?곹깭 ?꾪솚 ?????????????????????????????????????????????????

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

    // ?? 留앹튂吏?吏꾪뻾 ???????????????????????????????????????????????

    /// <summary>HammerStrikeDetector.OnHammerStrike ?????⑥닔???곌껐?섏꽭??</summary>
    public void OnStrikeReceived(Vector3 strikePos)
    {
        // ?섏씠利?泥댄겕
        if (HanokBuildManager.Instance != null &&
            !HanokBuildManager.Instance.CanHammer) return;

        // PillarCapPlacer???寃??꾨떖
        _capPlacer?.OnStrikeReceived(strikePos);

        // Play hammer hit VFX/SFX at the detected strike point.
        EffectManager.Instance?.PlayHammerEffect(strikePos);

        // ?寃??쒓컙 ???뚮옒???쇰뱶諛?
        FeedbackManager.Instance?.HitFlash(pillarRenderer);

        // 吏꾪뻾???됱긽 ?낅뜲?댄듃
        _strikeCount++;
        int required = _capPlacer ? _capPlacer.requiredStrikes : 3;
        FeedbackManager.Instance?.ShowProgress(pillarRenderer, _strikeCount, required);
    }

    /// <summary>PillarCapPlacer 怨좎젙 ?꾨즺 ???몄텧?⑸땲??</summary>
    public void OnCapFixed()
    {
        State = PillarBuildState.Fixed;
        FeedbackManager.Instance?.Flash(pillarRenderer, success: true, () =>
            ApplyFeedback(FeedbackState.Fixed));

        HanokBuildManager.Instance?.CheckPillarFixComplete();
    }

    // ?? ?꾩튂 ?대룞 ?????????????????????????????????????????????????

    public void MoveTo(Vector3 worldPos)
    {
        if (State != PillarBuildState.Held) return;
        transform.position = worldPos;
    }

    // ?? Y異??ㅼ???(cascade) ??????????????????????????????????????

    /// <summary>
    /// 湲곕뫁 ?믪씠 議곗젅. 湲곕뫁癒몃━媛 ?먯떇?대㈃ ?먮룞?쇰줈 ?곕씪?듬땲??
    /// </summary>
    public void AdjustScaleY(float delta)
    {
        if (State == PillarBuildState.Fixed) return;

        float requestedY = transform.localScale.y + delta;
        float newY = Mathf.Clamp(requestedY, minScaleY, maxScaleY);
        bool outOfRange = requestedY < minScaleY || requestedY > maxScaleY;

        transform.localScale = new Vector3(
            transform.localScale.x,
            newY,
            transform.localScale.z
        );

        scaleOutline?.Show(outOfRange);
        OnScaleYChanged?.Invoke(newY);
    }

    // ?? 踰붿쐞 媛먯? ?????????????????????????????????????????????????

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

    // ?? ?대? ??????????????????????????????????????????????????????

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
