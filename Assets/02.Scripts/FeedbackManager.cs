using UnityEngine;
using System.Collections;

/// <summary>
/// 紐⑤뱺 ?명꽣?숈뀡???쒓컖 ?쇰뱶諛깆쓣 ?대떦?⑸땲??
/// ?됱긽 泥닿퀎:
///   ?곗깋  = Idle       / ?섎뒛??= InRange
///   ?뚮옉  = Held        / ?몃옉   = SnapReady
///   珥덈줉  = Success     / 鍮④컯   = Fail
///   湲덉깋  = Fixed (?꾩꽦)
///
/// [?ъ슜踰? FeedbackManager.Instance.Flash(renderer, FeedbackType.Success);
/// </summary>
public class FeedbackManager : MonoBehaviour
{
    public static FeedbackManager Instance { get; private set; }

    [Header("Inspector")]
    public Color colorIdle      = new Color(1.00f, 1.00f, 1.00f, 1f);
    public Color colorInRange   = new Color(0.50f, 0.85f, 1.00f, 1f); // ?섎뒛??
    public Color colorHeld      = new Color(0.20f, 0.60f, 1.00f, 1f); // ?뚮옉
    public Color colorSnapReady = new Color(1.00f, 0.92f, 0.20f, 1f); // ?몃옉
    public Color colorSuccess   = new Color(0.20f, 1.00f, 0.40f, 1f); // 珥덈줉
    public Color colorFail      = new Color(1.00f, 0.25f, 0.20f, 1f); // 鍮④컯
    public Color colorFixed     = new Color(1.00f, 0.80f, 0.20f, 1f); // 湲덉깋

    [Header("?뚮옒???ㅼ젙")]
    [Tooltip("Flash ?좊땲硫붿씠??吏???쒓컙 (珥?")]
    public float flashDuration = 0.5f;

    [Header("吏꾪뻾??留?(?좏깮)")]
    [Tooltip("湲곕뫁 怨좎젙 吏꾪뻾??留??꾨━??(?놁쑝硫??됱긽留??ъ슜)")]
    public GameObject progressRingPrefab;

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        if (_mpb == null) _mpb = new MaterialPropertyBlock();
    }

    // ?? 怨듦컻 API ??????????????????????????????????????????????????

    /// <summary>?뚮뜑???됱긽???곹깭??留욊쾶 利됱떆 蹂寃?</summary>
    public void SetState(Renderer rend, FeedbackState state)
    {
        if (rend == null) return;
        SetColor(rend, StateToColor(state));
    }

    /// <summary>源쒕묀???뚮옒??(?깃났=珥덈줉, ?ㅽ뙣=鍮④컯).</summary>
    public void Flash(Renderer rend, bool success, System.Action onComplete = null)
    {
        if (rend == null) return;
        StartCoroutine(FlashRoutine(rend, success ? colorSuccess : colorFail, onComplete));
    }

    /// <summary>留앹튂吏??寃??쇰뱶諛?(?곗깋 ?쒓컙 ?뚮옒??.</summary>
    public void HitFlash(Renderer rend)
    {
        if (rend == null) return;
        StartCoroutine(HitFlashRoutine(rend));
    }

    /// <summary>吏꾪뻾???쒖떆 (0/3 ??1/3 ??2/3 ???꾩꽦).</summary>
    public void ShowProgress(Renderer rend, int current, int total)
    {
        if (rend == null) return;

        // 吏꾪뻾?꾩뿉 ?곕씪 ?됱씠 ?곗깋 ???몃옉 ??二쇳솴 ??珥덈줉?쇰줈 蹂??
        float t = (float)current / total;
        Color progressColor = Color.Lerp(colorIdle, colorSuccess, t);

        // 留덉?留??寃⑹씠硫?湲덉깋 ?뚮옒??
        if (current >= total)
            StartCoroutine(FlashRoutine(rend, colorFixed, null));
        else
            SetColor(rend, progressColor);
    }

    /// <summary>?ㅻ깄 媛??援ъ뿭 吏꾩엯 ?쇰뱶諛?(?꾩뒪 ?④낵).</summary>
    public void StartSnapPulse(Renderer rend)
    {
        if (rend == null) return;
        StopCoroutine("SnapPulseRoutine");
        StartCoroutine(SnapPulseRoutine(rend));
    }

    public void StopSnapPulse(Renderer rend)
    {
        if (rend == null) return;
        StopCoroutine("SnapPulseRoutine");
        SetColor(rend, colorIdle);
    }

    // ?? ?대? 肄붾（?????????????????????????????????????????????????

    private IEnumerator FlashRoutine(Renderer rend, Color flashColor, System.Action onComplete)
    {
        Color original = GetColor(rend);

        // 鍮좊Ⅴ寃??뚮옒???됱쑝濡?
        float elapsed = 0f;
        float halfTime = flashDuration * 0.3f;
        while (elapsed < halfTime)
        {
            elapsed += Time.deltaTime;
            SetColor(rend, Color.Lerp(original, flashColor, elapsed / halfTime));
            yield return null;
        }
        SetColor(rend, flashColor);

        yield return new WaitForSeconds(flashDuration * 0.2f);

        // ?먮옒 ?됱쑝濡?蹂듦?
        elapsed = 0f;
        while (elapsed < halfTime)
        {
            elapsed += Time.deltaTime;
            SetColor(rend, Color.Lerp(flashColor, original, elapsed / halfTime));
            yield return null;
        }
        SetColor(rend, original);

        onComplete?.Invoke();
    }

    private IEnumerator HitFlashRoutine(Renderer rend)
    {
        Color original = GetColor(rend);
        SetColor(rend, Color.white);
        yield return new WaitForSeconds(0.06f);
        SetColor(rend, original);
    }

    private IEnumerator SnapPulseRoutine(Renderer rend)
    {
        while (true)
        {
            float elapsed = 0f;
            while (elapsed < 0.6f)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.PingPong(elapsed * 2f, 1f);
                SetColor(rend, Color.Lerp(colorIdle, colorSnapReady, t));
                yield return null;
            }
        }
    }

    // ?? ?ы띁 ??????????????????????????????????????????????????????

    private static MaterialPropertyBlock _mpb;

    private void SetColor(Renderer rend, Color color)
    {
        _mpb.SetColor("_BaseColor", color);      // URP Lit
        _mpb.SetColor("_EmissionColor", color * 0.15f); // ????諛쒓킅
        rend.SetPropertyBlock(_mpb);
    }

    private Color GetColor(Renderer rend)
    {
        rend.GetPropertyBlock(_mpb);
        return _mpb.HasColor("_BaseColor") ? _mpb.GetColor("_BaseColor") : Color.white;
    }

    public Color StateToColor(FeedbackState state) => state switch
    {
        FeedbackState.Idle      => colorIdle,
        FeedbackState.InRange   => colorInRange,
        FeedbackState.Held      => colorHeld,
        FeedbackState.SnapReady => colorSnapReady,
        FeedbackState.Success   => colorSuccess,
        FeedbackState.Fail      => colorFail,
        FeedbackState.Fixed     => colorFixed,
        _                       => colorIdle
    };
}

public enum FeedbackState
{
    Idle, InRange, Held, SnapReady, Success, Fail, Fixed
}
