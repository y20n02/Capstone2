using UnityEngine;
using System.Collections;

/// <summary>
/// ?먭린??湲곕뫁) ?ㅻ툕?앺듃??遺李⑺빀?덈떎.
/// 留앹튂吏?3踰덉쑝濡?湲곕뫁癒몃━瑜??곹긽?? 留욎떠 怨좎젙?섎뒗 ?명꽣?숈뀡.
/// X/Z ?꾩튂???덈? 蹂寃쏀븯吏 ?딄퀬 Y異뺣쭔 ?대룞?⑸땲??
/// </summary>
public class PillarCapPlacer : MonoBehaviour
{
    [Header("湲곕뫁癒몃━ ?ㅻ툕?앺듃")]
    [Tooltip("?ъ뿉 諛곗튂??湲곕뫁癒몃━ ?ㅻ툕?앺듃瑜??쒕옒洹명븯?몄슂.")]
    public Transform pillarCap;

    [Header("??? 嫄곕━ ?ㅼ젙 ???????????????????????????")]
    [Tooltip("湲곕뫁癒몃━媛 珥??대젮?ㅻ뒗 嫄곕━ (m)\n1쨌2踰??寃? ??媛믪쓽 1/3???대젮??n3踰??寃? ?섎㉧吏瑜??? ?ㅻ깄")]
    public float totalDropDistance = 0.5f;

    [Tooltip("?寃?1?뚮떦 ?대젮?ㅻ뒗 嫄곕━瑜?吏곸젒 吏??(m)\n0 ?대㈃ totalDropDistance ?먮룞 遺꾨같")]
    public float stepDownDistance = 0f;

    [Tooltip("留앹튂吏?媛먯? ?좏슚 諛섍꼍 (m)")]
    public float detectionRadius = 0.6f;

    [Header("??? ??대컢 ?ㅼ젙 ??????????????????????????")]
    [Tooltip("?꾩쟾??怨좎젙?섍린源뚯? ?꾩슂??留앹튂吏??잛닔")]
    public int requiredStrikes = 3;

    [Tooltip("Inspector field.")]
    public float strikeDuration = 0.3f;

    [Tooltip("3踰덉㎏ 理쒖쥌 ?ㅻ깄 ?쒓컙 (珥?")]
    public float finalSnapDuration = 0.4f;

    [Header("??? ?쇰뱶諛??ㅼ젙 ??????????????????????????")]
    [Tooltip("?寃????꾨줈 ????믪씠 (?댁닔濡??섍껸寃?踰꾪떚???먮굦)")]
    public float bounceAmount = 0.12f;

    [Tooltip("留덉?留??뺤갑 吏꾨룞 媛뺣룄")]
    public float vibIntensity = 0.025f;

    [Header("媛?대뱶 UI (?좏깮)")]
    public GestureGuideUI gestureGuideUI;

    // ?? ?대? ?곹깭 ?????????????????????????????????????????????????
    private int     _strikeCount = 0;
    private bool    _isFixed     = false;
    private bool    _isAnimating = false;

    private float   _startY;   // ?먮뵒??諛곗튂 Y (?쒖옉 ?믪씠)
    private float   _targetY;  // 理쒖쥌 怨좎젙 Y (湲곕뫁 ?곷떒)
    private float   _fixedX;   // X/Z??泥섏쓬遺???앷퉴吏 ??媛믪쑝濡?怨좎젙
    private float   _fixedZ;
    // ??????????????????????????????????????????????????????????????

    void Start()
    {
        if (pillarCap == null)
        {
            Debug.LogWarning("[PillarCapPlacer] pillarCap???ㅼ젙?섏? ?딆븯?듬땲??");
            return;
        }

        // X/Z??湲곕뫁癒몃━???먮뵒??諛곗튂 ?꾩튂濡??곴뎄 怨좎젙
        _fixedX = pillarCap.position.x;
        _fixedZ = pillarCap.position.z;

        // Y: ?쒖옉 ?꾩튂?먯꽌 totalDropDistance留뚰겮 ?꾨옒媛 理쒖쥌 ?꾩튂
        _startY  = pillarCap.position.y;
        _targetY = _startY - totalDropDistance;

        Debug.Log($"[PillarCapPlacer] ?쒖옉Y={_startY:F3}  理쒖쥌Y={_targetY:F3}  珥앹씠??{totalDropDistance:F3}m");
    }

    // ?? ?몃? ?대깽?????????????????????????????????????????????????

    /// <summary>HammerStrikeDetector.OnHammerStrike ?대깽?몄뿉 ?곌껐?섏꽭??</summary>
    public void OnStrikeReceived(Vector3 strikePosition)
    {
        if (_isFixed || _isAnimating || pillarCap == null) return;

        // 湲곕뫁 ???좏슚 諛섍꼍 泥댄겕 (X/Z ?됰㈃留?
        float dist = Vector2.Distance(
            new Vector2(strikePosition.x, strikePosition.z),
            new Vector2(_fixedX, _fixedZ)
        );
        if (dist > detectionRadius) return;

        _strikeCount++;
        Debug.Log($"[PillarCapPlacer] ?寃?{_strikeCount}/{requiredStrikes}");

        if (_strikeCount >= requiredStrikes)
            StartCoroutine(FinalSnapAnimation());
        else
            StartCoroutine(StrikeStepAnimation());
    }

    // ?? ?좊땲硫붿씠???????????????????????????????????????????????????

    /// <summary>1~2踰덉㎏ ?寃? Y異뺤쑝濡??대젮?ㅺ퀬 ?듯넻 ??/summary>
    private IEnumerator StrikeStepAnimation()
    {
        _isAnimating = true;

        float fromY = pillarCap.position.y;

        // ?대쾲 ?④퀎 紐⑺몴 Y (??긽 ?꾨옒 諛⑺뼢)
        // stepDownDistance > 0 ?대㈃ 洹?媛믩쭔?? ?꾨땲硫?totalDropDistance 洹좊벑 遺꾨같
        float step = stepDownDistance > 0f
            ? stepDownDistance
            : totalDropDistance / requiredStrikes;

        float toY = Mathf.Max(fromY - step, _targetY); // 理쒖쥌 ?꾩튂 ?꾨옒濡쒕뒗 ???대젮媛?

        // ??鍮좊Ⅴ寃??? ?대젮?ㅺ린
        yield return MoveY(fromY, toY, strikeDuration * 0.4f, smooth: true);

        // ???듯넻 ?湲?(?먯젏 以꾩뼱?쒕뒗 3??諛붿슫??
        for (int i = 0; i < 3; i++)
        {
            float decay = 1f - (i / 3f);
            float upY   = toY + bounceAmount * decay;

            yield return MoveY(toY, upY, strikeDuration * 0.18f, smooth: false);
            yield return MoveY(upY, toY, strikeDuration * 0.18f, smooth: false);
        }

        SetY(toY);
        _isAnimating = false;
    }

    /// <summary>留덉?留??寃? 鍮좊Ⅴ寃??? ?ㅻ깄 ???뺤갑 吏꾨룞</summary>
    private IEnumerator FinalSnapAnimation()
    {
        _isAnimating = true;
        _isFixed     = true;

        float fromY = pillarCap.position.y;

        // ??鍮좊Ⅴ寃?理쒖쥌 ?꾩튂濡??ㅻ깄
        yield return MoveY(fromY, _targetY, finalSnapDuration * 0.3f, smooth: true);

        // ???댁쭩 吏?섏낀?ㅺ? ?뚯븘?ㅻ뒗 ?ㅻ쾭?덊듃 (諛뺥엳???먮굦)
        float overshootY = _targetY - bounceAmount * 0.4f;
        yield return MoveY(_targetY, overshootY, finalSnapDuration * 0.1f, smooth: false);
        yield return MoveY(overshootY, _targetY, finalSnapDuration * 0.15f, smooth: false);

        // ??Y異뺣쭔 ?붿쭊??
        float vibDuration = finalSnapDuration * 0.45f;
        float elapsed     = 0f;
        while (elapsed < vibDuration)
        {
            elapsed += Time.deltaTime;
            float decay = 1f - (elapsed / vibDuration);
            float vibY  = _targetY + Random.Range(-vibIntensity, vibIntensity) * decay;
            SetY(vibY);
            yield return null;
        }

        // ?꾩쟾 怨좎젙
        SetY(_targetY);
        pillarCap.SetParent(transform);

        Debug.Log("[PillarCapPlacer] 湲곕뫁癒몃━ ?꾩쟾 怨좎젙 ?꾨즺!");
        gestureGuideUI?.OnPillarCapPlaced();

        // PillarController??怨좎젙 ?꾨즺 ?뚮┝
        GetComponent<PillarController>()?.OnCapFixed();

        _isAnimating = false;
    }

    // ?? ?ы띁 ???????????????????????????????????????????????????????

    /// <summary>Y異뺣쭔 ?대룞?섎뒗 肄붾（?? X/Z??_fixedX/_fixedZ濡?怨좎젙.</summary>
    private IEnumerator MoveY(float fromY, float toY, float duration, bool smooth)
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float raw = Mathf.Clamp01(elapsed / duration);
            float t   = smooth ? Mathf.SmoothStep(0f, 1f, raw) : raw;
            SetY(Mathf.Lerp(fromY, toY, t));
            yield return null;
        }
        SetY(toY);
    }

    /// <summary>X/Z 怨좎젙 ?곹깭濡?Y留??ㅼ젙.</summary>
    private void SetY(float y)
    {
        pillarCap.position = new Vector3(_fixedX, y, _fixedZ);
    }

    public void ResetCap()
    {
        StopAllCoroutines();
        _strikeCount = 0;
        _isFixed     = false;
        _isAnimating = false;
        if (pillarCap != null)
        {
            pillarCap.SetParent(null);
            SetY(_startY);
        }
    }

    void OnDrawGizmosSelected()
    {
        // 媛먯? 諛섍꼍 ?쒖떆
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, detectionRadius);

        // Play 以? 湲곕뫁癒몃━ ?꾩옱 ?꾩튂 ??理쒖쥌 ?꾩튂 ?곌껐??
        if (Application.isPlaying && pillarCap != null)
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(pillarCap.position, new Vector3(_fixedX, _targetY, _fixedZ));
        }
    }
}
