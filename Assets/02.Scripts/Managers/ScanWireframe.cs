using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ?ㅼ틪 ?꾪솚 ?좉?
/// 踰꾪듉 1踰? ?꾨옒?믪쐞 ?ㅼ틪?섎ŉ ??댁뼱?꾨젅?꾩쑝濡??꾪솚
/// 踰꾪듉 2踰? ?꾟넂?꾨옒 ?ㅼ틪?섎ŉ ?먮옒 紐⑥뒿?쇰줈 蹂듭썝
/// </summary>
public class ScanWireframeToggle : MonoBehaviour
{
    [Header("????ㅻ툕?앺듃")]
    public GameObject[] targetRoots;

    [Header("Inspector")]
    public Shader scanShader;

    [Header("??댁뼱?꾨젅???ㅼ젙")]
    public Color wireColor = new Color(0.3f, 0.8f, 1.0f, 1.0f);
    public float wireThickness = 2.0f;
    public float glowIntensity = 2.5f;

    [Header("?ㅼ틪 ?ㅼ젙")]
    public float scanDuration = 1.5f;
    public float scanMinY = 0f;
    public float scanMaxY = 8f;
    public Color scanLineColor = Color.white;
    public float scanLineIntensity = 4f;

    private bool isWireframe = false;
    private bool isScanning = false;
    private Dictionary<Renderer, Material[]> originalMaterials = new();
    private Dictionary<Renderer, Material[]> scanMaterials = new();
    private List<Renderer> allRenderers = new();

    void Start()
    {
        CacheRenderers();
    }

    void CacheRenderers()
    {
        foreach (var root in targetRoots)
        {
            if (root == null) continue;
            var renderers = root.GetComponentsInChildren<Renderer>();
            foreach (var r in renderers)
            {
                originalMaterials[r] = r.sharedMaterials;
                allRenderers.Add(r);

                var mats = r.sharedMaterials;
                var scanMats = new Material[mats.Length];
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = new Material(scanShader);
                    m.SetColor("_WireColor", wireColor);
                    m.SetFloat("_WireThickness", wireThickness);
                    m.SetFloat("_GlowIntensity", glowIntensity);
                    m.SetFloat("_ScanMin", scanMinY);
                    m.SetFloat("_ScanMax", scanMaxY);
                    m.SetColor("_ScanLineColor", scanLineColor);
                    m.SetFloat("_ScanLineIntensity", scanLineIntensity);

                    if (mats[i] != null)
                    {
                        if (mats[i].HasProperty("_MainTex"))
                            m.SetTexture("_MainTex", mats[i].GetTexture("_MainTex"));
                        if (mats[i].HasProperty("_Color"))
                            m.SetColor("_Color", mats[i].GetColor("_Color"));
                    }
                    scanMats[i] = m;
                }
                scanMaterials[r] = scanMats;
            }
        }
    }

    public void ToggleWireframe()
    {
        if (isScanning) return;
        if (!isWireframe) StartCoroutine(ScanIn());
        else StartCoroutine(ScanOut());
    }

    IEnumerator ScanIn()
    {
        isScanning = true;
        ApplyScanMaterials(reverse: false, progress: 0f);

        float elapsed = 0f;
        while (elapsed < scanDuration)
        {
            elapsed += Time.deltaTime;
            SetProgress(Mathf.Clamp01(elapsed / scanDuration));
            yield return null;
        }

        SetProgress(1f);
        isWireframe = true;
        isScanning = false;
    }

    IEnumerator ScanOut()
    {
        isScanning = true;
        ApplyScanMaterials(reverse: true, progress: 0f);

        float elapsed = 0f;
        while (elapsed < scanDuration)
        {
            elapsed += Time.deltaTime;
            SetProgress(Mathf.Clamp01(elapsed / scanDuration));
            yield return null;
        }

        RestoreOriginalMaterials();
        isWireframe = false;
        isScanning = false;
    }

    void ApplyScanMaterials(bool reverse, float progress)
    {
        foreach (var r in allRenderers)
        {
            if (!scanMaterials.ContainsKey(r)) continue;
            foreach (var m in scanMaterials[r])
            {
                m.SetFloat("_Reverse", reverse ? 1f : 0f);
                m.SetFloat("_ScanProgress", progress);
            }
            r.materials = scanMaterials[r];
        }
    }

    void SetProgress(float t)
    {
        foreach (var r in allRenderers)
        {
            if (!scanMaterials.ContainsKey(r)) continue;
            foreach (var m in scanMaterials[r])
                m.SetFloat("_ScanProgress", t);
        }
    }

    void RestoreOriginalMaterials()
    {
        foreach (var r in allRenderers)
        {
            if (originalMaterials.ContainsKey(r))
                r.materials = originalMaterials[r];
        }
    }
}
