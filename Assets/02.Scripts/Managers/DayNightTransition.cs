using System.Collections;
using UnityEngine;
using UnityEngine.Events;

namespace Hanok.Managers
{
    /// <summary>
    /// OnEnable 시 라이팅을 낮 → 밤으로 부드럽게 전환.
    /// LayerBuild 페이즈 (한옥 360 회전) 와 동시에 진행하면 자연스러움.
    /// </summary>
    [DisallowMultipleComponent]
    public class DayNightTransition : MonoBehaviour
    {
        [System.Serializable]
        public class LightLerp
        {
            public Light light;
            public Color dayColor = Color.white;
            public Color nightColor = new Color(0.3f, 0.4f, 0.7f);
            [Range(0f, 3f)] public float dayIntensity = 1f;
            [Range(0f, 3f)] public float nightIntensity = 0.2f;
        }

        [Header("Timing")]
        [Tooltip("전환 시간 (초). HanokOrbitShowcase.duration 과 같은 값으로 맞추면 회전이 끝날 때 정확히 밤.")]
        public float duration = 14f;
        [Tooltip("시작 지연 (초). 0이면 OnEnable 즉시 시작.")]
        public float startDelay = 0f;
        [Tooltip("ease 곡선. 1=linear, 2=ease-out, 0.5=ease-in.")]
        [Range(0.2f, 4f)] public float easeExponent = 1.5f;

        [Header("Directional Lights (메인+보조 다 등록 권장)")]
        public LightLerp[] lights;

        [Header("Ambient")]
        public bool lerpAmbient = true;
        public Color dayAmbient = new Color(0.55f, 0.55f, 0.55f);
        public Color nightAmbient = new Color(0.12f, 0.15f, 0.25f);

        [Header("Fog")]
        public bool lerpFog = true;
        public Color dayFog = new Color(0.85f, 0.92f, 1.0f);
        public Color nightFog = new Color(0.05f, 0.08f, 0.15f);

        [Header("Skybox Exposure (URP/Procedural/HDRI 지원하는 경우)")]
        public bool lerpSkyboxExposure = false;
        [Range(0f, 2f)] public float daySkyExposure = 1.0f;
        [Range(0f, 2f)] public float nightSkyExposure = 0.2f;
        public string skyboxExposureProperty = "_Exposure";

        [Header("Events")]
        public UnityEvent OnTransitionFinished;

        [Header("Debug")]
        public bool logProgress = false;

        // 원본 상태 저장 (다시 시작할 때 day 값 = 현재 값으로 자동 캡처)
        public bool captureDayValuesOnEnable = true;

        void OnEnable()
        {
            if (captureDayValuesOnEnable) CaptureCurrentAsDay();
            StartCoroutine(Run());
        }

        void CaptureCurrentAsDay()
        {
            if (lights != null)
                foreach (var l in lights) if (l != null && l.light != null)
                { l.dayColor = l.light.color; l.dayIntensity = l.light.intensity; }
            dayAmbient = RenderSettings.ambientLight;
            dayFog = RenderSettings.fogColor;
            if (lerpSkyboxExposure && RenderSettings.skybox != null && RenderSettings.skybox.HasProperty(skyboxExposureProperty))
                daySkyExposure = RenderSettings.skybox.GetFloat(skyboxExposureProperty);
        }

        IEnumerator Run()
        {
            if (startDelay > 0f) yield return new WaitForSeconds(startDelay);

            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / duration);
                float eased = Mathf.Pow(u, easeExponent);

                if (lights != null)
                    foreach (var l in lights) if (l != null && l.light != null)
                    {
                        l.light.color = Color.Lerp(l.dayColor, l.nightColor, eased);
                        l.light.intensity = Mathf.Lerp(l.dayIntensity, l.nightIntensity, eased);
                    }
                if (lerpAmbient) RenderSettings.ambientLight = Color.Lerp(dayAmbient, nightAmbient, eased);
                if (lerpFog) RenderSettings.fogColor = Color.Lerp(dayFog, nightFog, eased);
                if (lerpSkyboxExposure && RenderSettings.skybox != null && RenderSettings.skybox.HasProperty(skyboxExposureProperty))
                    RenderSettings.skybox.SetFloat(skyboxExposureProperty, Mathf.Lerp(daySkyExposure, nightSkyExposure, eased));

                if (logProgress) Debug.Log($"[DayNight] {eased:F2}");
                yield return null;
            }

            OnTransitionFinished?.Invoke();
        }
    }
}
