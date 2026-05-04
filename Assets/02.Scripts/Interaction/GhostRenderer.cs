using UnityEngine;

/// <summary>
/// prev_Roof 같은 고스트 가이드 오브젝트에 붙여두면
/// 런타임에 자동으로 반투명 머티리얼로 교체해준다.
/// SetSnapping(true) 호출 시 밝게 펄스하여 스냅 가능 상태를 알린다.
/// 원본 머티리얼은 수정하지 않는다.
/// </summary>
public class GhostRenderer : MonoBehaviour
{
    [Header("기본 고스트")]
    [Range(0f, 1f)]
    public float alpha = 0.35f;
    public Color tint = new Color(0.6f, 0.8f, 1f, 1f); // 푸른빛

    [Header("스냅 가능 상태 (지붕이 목표 근처에 왔을 때)")]
    [Range(0f, 1f)]
    public float snapAlpha = 0.75f;
    public Color snapTint = new Color(1f, 0.95f, 0.4f, 1f); // 골드빛
    public float pulseSpeed = 3f;                            // 펄스 속도

    private Material[] _ghostMats;
    private bool _isSnapping = false;

    void Awake()
    {
        _ghostMats = BuildGhostMaterials();
    }

    void Update()
    {
        if (!_isSnapping || _ghostMats == null) return;

        // 알파 펄스: snapAlpha 기준으로 ±0.15 진동
        float pulse = snapAlpha + Mathf.Sin(Time.time * pulseSpeed) * 0.15f;
        Color c = snapTint;
        c.a = Mathf.Clamp01(pulse);
        foreach (var mat in _ghostMats)
            if (mat != null) mat.SetColor("_BaseColor", c);
    }

    /// <summary>
    /// RoofController에서 IsNearTarget() 결과를 여기로 넘겨준다.
    /// SnapHighlight 필드 대신 이 오브젝트를 직접 쓰면 됨.
    /// </summary>
    public void SetSnapping(bool snapping)
    {
        if (_isSnapping == snapping) return;
        _isSnapping = snapping;

        if (!snapping)
        {
            // 기본 고스트 색으로 복귀
            Color c = tint;
            c.a = alpha;
            foreach (var mat in _ghostMats)
                if (mat != null) mat.SetColor("_BaseColor", c);
        }
    }

    // ──────────────────────────────────────
    // 내부
    // ──────────────────────────────────────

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
