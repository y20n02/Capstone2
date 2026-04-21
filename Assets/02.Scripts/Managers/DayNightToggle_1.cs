using System.Collections;
using UnityEngine;

/// <summary>
/// 낮/밤 스카이박스 전환
/// 버튼 OnClick에 ToggleDayNight() 연결
/// </summary>
public class DayNightToggle : MonoBehaviour
{
    [Header("스카이박스 머티리얼")]
    public Material daySkybox;
    public Material nightSkybox;

    [Header("Directional Light")]
    public Light sunLight;

    [Header("낮 설정")]
    public float dayLightIntensity = 1.2f;
    public Color dayLightColor = new Color(1f, 0.95f, 0.8f);
    public Color dayAmbientColor = new Color(0.5f, 0.5f, 0.6f);

    [Header("밤 설정")]
    public float nightLightIntensity = 0.05f;
    public Color nightLightColor = new Color(0.2f, 0.2f, 0.4f);
    public Color nightAmbientColor = new Color(0.02f, 0.02f, 0.08f);

    [Header("전환 속도 (초)")]
    public float transitionDuration = 2.0f;

    private bool isDay = true;
    private bool isTransitioning = false;

    void Start()
    {
        if (sunLight != null)
            RenderSettings.sun = sunLight;

        RenderSettings.skybox = daySkybox;
        ApplyLighting(true);
    }

    public void ToggleDayNight()
    {
        if (isTransitioning) return;
        isDay = !isDay;
        StartCoroutine(Transition(isDay));
    }

    IEnumerator Transition(bool toDay)
    {
        isTransitioning = true;

        float elapsed = 0f;
        float startIntensity = sunLight != null ? sunLight.intensity : 1f;
        float targetIntensity = toDay ? dayLightIntensity : nightLightIntensity;
        Color startLightColor = sunLight != null ? sunLight.color : Color.white;
        Color targetLightColor = toDay ? dayLightColor : nightLightColor;
        Color startAmbient = RenderSettings.ambientLight;
        Color targetAmbient = toDay ? dayAmbientColor : nightAmbientColor;
        bool skyboxSwapped = false;

        while (elapsed < transitionDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / transitionDuration);
            float smooth = Mathf.SmoothStep(0f, 1f, t);

            if (sunLight != null)
            {
                sunLight.intensity = Mathf.Lerp(startIntensity, targetIntensity, smooth);
                sunLight.color = Color.Lerp(startLightColor, targetLightColor, smooth);
            }
            RenderSettings.ambientLight = Color.Lerp(startAmbient, targetAmbient, smooth);

            // 조명이 가장 어두울 때 (50%) 스카이박스 교체 → 티 안 남
            if (!skyboxSwapped && t >= 0.5f)
            {
                RenderSettings.skybox = toDay ? daySkybox : nightSkybox;
                DynamicGI.UpdateEnvironment();
                skyboxSwapped = true;
            }

            yield return null;
        }

        ApplyLighting(toDay);
        isTransitioning = false;
    }

    void ApplyLighting(bool isDay)
    {
        if (sunLight != null)
        {
            RenderSettings.sun = sunLight;
            sunLight.intensity = isDay ? dayLightIntensity : nightLightIntensity;
            sunLight.color = isDay ? dayLightColor : nightLightColor;
        }
        RenderSettings.ambientLight = isDay ? dayAmbientColor : nightAmbientColor;
        RenderSettings.skybox = isDay ? daySkybox : nightSkybox;
        DynamicGI.UpdateEnvironment();
    }
}
