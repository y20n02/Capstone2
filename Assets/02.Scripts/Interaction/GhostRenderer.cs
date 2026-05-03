using UnityEngine;

/// <summary>
/// prev_Roof 媛숈? 怨좎뒪??媛?대뱶 ?ㅻ툕?앺듃??遺숈뿬?먮㈃
/// ?고??꾩뿉 ?먮룞?쇰줈 諛섑닾紐?癒명떚由ъ뼹濡?援먯껜?댁???
/// SetSnapping(true) ?몄텧 ??諛앷쾶 ?꾩뒪?섏뿬 ?ㅻ깄 媛???곹깭瑜??뚮┛??
/// ?먮낯 癒명떚由ъ뼹? ?섏젙?섏? ?딅뒗??
/// </summary>
public class GhostRenderer : MonoBehaviour
{
    [Header("Inspector")]
    [Range(0f, 1f)]
    public float alpha = 0.35f;
    public Color tint = new Color(0.6f, 0.8f, 1f, 1f); // ?몃Ⅸ鍮?

    [Header("?ㅻ깄 媛???곹깭 (吏遺뺤씠 紐⑺몴 洹쇱쿂???붿쓣 ??")]
    [Range(0f, 1f)]
    public float snapAlpha = 0.75f;
    public Color snapTint = new Color(1f, 0.95f, 0.4f, 1f); // 怨⑤뱶鍮?
    public float pulseSpeed = 3f;                            // ?꾩뒪 ?띾룄

    private Material[] _ghostMats;
    private bool _isSnapping = false;

    void Awake()
    {
        _ghostMats = BuildGhostMaterials();
    }

    void Update()
    {
        if (!_isSnapping || _ghostMats == null) return;

        // ?뚰뙆 ?꾩뒪: snapAlpha 湲곗??쇰줈 짹0.15 吏꾨룞
        float pulse = snapAlpha + Mathf.Sin(Time.time * pulseSpeed) * 0.15f;
        Color c = snapTint;
        c.a = Mathf.Clamp01(pulse);
        foreach (var mat in _ghostMats)
            if (mat != null) mat.SetColor("_BaseColor", c);
    }

    /// <summary>
    /// RoofController?먯꽌 IsNearTarget() 寃곌낵瑜??ш린濡??섍꺼以??
    /// SnapHighlight ?꾨뱶 ??????ㅻ툕?앺듃瑜?吏곸젒 ?곕㈃ ??
    /// </summary>
    public void SetSnapping(bool snapping)
    {
        if (_isSnapping == snapping) return;
        _isSnapping = snapping;

        if (!snapping)
        {
            // 湲곕낯 怨좎뒪???됱쑝濡?蹂듦?
            Color c = tint;
            c.a = alpha;
            foreach (var mat in _ghostMats)
                if (mat != null) mat.SetColor("_BaseColor", c);
        }
    }

    // ??????????????????????????????????????
    // ?대?
    // ??????????????????????????????????????

    Material[] BuildGhostMaterials()
    {
        var renderers = GetComponentsInChildren<Renderer>();
        var allMats = new System.Collections.Generic.List<Material>();

        foreach (var r in renderers)
        {
            var mats = new Material[r.sharedMaterials.Length];
            for (int i = 0; i < mats.Length; i++)
                mats[i] = CreateGhostMaterial(r.sharedMaterials[i]);
            r.materials = mats;
            allMats.AddRange(mats);
        }

        return allMats.ToArray();
    }

    Material CreateGhostMaterial(Material original)
    {
        var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));

        mat.SetFloat("_Surface", 1);
        mat.SetFloat("_Blend", 0);
        mat.SetFloat("_AlphaClip", 0);
        mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");

        if (original != null && original.HasProperty("_BaseMap"))
            mat.SetTexture("_BaseMap", original.GetTexture("_BaseMap"));
        else if (original != null && original.HasProperty("_MainTex"))
            mat.SetTexture("_BaseMap", original.GetTexture("_MainTex"));

        Color c = tint;
        c.a = alpha;
        mat.SetColor("_BaseColor", c);

        return mat;
    }
}
