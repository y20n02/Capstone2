using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 씬에 부착되면 자동으로 URP Bloom + Vignette Volume을 추가/구성.
/// 차경의 빛 입자/HDR 색이 한층 화려하게 빛남.
/// </summary>
[ExecuteAlways]
public class SceneryBloomVolume : MonoBehaviour
{
    [Header("Bloom")]
    public bool enableBloom = true;
    [Range(0f, 3f)] public float bloomIntensity = 1.2f;
    [Range(0f, 2f)] public float bloomThreshold = 0.9f;
    [Range(0f, 1f)] public float bloomScatter = 0.7f;
    public Color bloomTint = new Color(1f, 0.92f, 0.78f, 1f); // 따뜻한 황금톤

    [Header("Vignette (가장자리 어둡게 — 시선 집중)")]
    public bool enableVignette = true;
    [Range(0f, 1f)] public float vignetteIntensity = 0.25f;
    [Range(0.01f, 1f)] public float vignetteSmoothness = 0.4f;

    [Header("Color Grading")]
    public bool enableColorGrading = true;
    [Range(-100f, 100f)] public float saturation = 8f;     // 살짝 진하게
    [Range(-100f, 100f)] public float contrast = 5f;
    public Color colorFilter = new Color(1f, 0.98f, 0.92f); // 따뜻한 톤

    Volume _volume;
    VolumeProfile _profile;

    void OnEnable()
    {
        SetupVolume();
    }

    void OnValidate()
    {
        if (_profile != null) ApplyParameters();
    }

    void SetupVolume()
    {
        _volume = GetComponent<Volume>();
        if (_volume == null) _volume = gameObject.AddComponent<Volume>();
        _volume.isGlobal = true;
        _volume.priority = 10;

        if (_profile == null)
        {
            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _profile.name = "BorrowedScenery_Profile";
        }
        _volume.profile = _profile;

        ApplyParameters();
    }

    void ApplyParameters()
    {
        if (_profile == null) return;

        // Bloom
        Bloom bloom;
        if (!_profile.TryGet(out bloom)) bloom = _profile.Add<Bloom>(true);
        bloom.active = enableBloom;
        bloom.intensity.overrideState = true;
        bloom.intensity.value = bloomIntensity;
        bloom.threshold.overrideState = true;
        bloom.threshold.value = bloomThreshold;
        bloom.scatter.overrideState = true;
        bloom.scatter.value = bloomScatter;
        bloom.tint.overrideState = true;
        bloom.tint.value = bloomTint;
        bloom.highQualityFiltering.overrideState = true;
        bloom.highQualityFiltering.value = true;

        // Vignette
        Vignette vignette;
        if (!_profile.TryGet(out vignette)) vignette = _profile.Add<Vignette>(true);
        vignette.active = enableVignette;
        vignette.intensity.overrideState = true;
        vignette.intensity.value = vignetteIntensity;
        vignette.smoothness.overrideState = true;
        vignette.smoothness.value = vignetteSmoothness;
        vignette.color.overrideState = true;
        vignette.color.value = new Color(0.08f, 0.05f, 0.02f);

        // Color Adjustments
        ColorAdjustments ca;
        if (!_profile.TryGet(out ca)) ca = _profile.Add<ColorAdjustments>(true);
        ca.active = enableColorGrading;
        ca.saturation.overrideState = true;
        ca.saturation.value = saturation;
        ca.contrast.overrideState = true;
        ca.contrast.value = contrast;
        ca.colorFilter.overrideState = true;
        ca.colorFilter.value = colorFilter;
    }
}
