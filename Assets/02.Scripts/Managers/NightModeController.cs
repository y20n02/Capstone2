using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_RENDER_PIPELINE_UNIVERSAL || true
using UnityEngine.Rendering.Universal;
#endif

namespace Hanok.Managers
{
    /// <summary>
    /// 360도 로테이션 구간에서만 "밤" 분위기를 적용하고, 끝나면 낮으로 자동 복원한다.
    ///
    /// 핵심 안전장치:
    ///  · Apply() 시점의 현재(낮) 값을 모두 캐싱했다가 Restore()에서 그대로 되돌린다.
    ///    → 건축(낮) 씬 값이 영구히 바뀌는 일이 절대 없다.
    ///  · 이 컴포넌트를 로테이션 오브젝트(HanokOrbitShowcase) 에 붙이고
    ///    applyOnEnable/restoreOnDisable 를 쓰면, 로테이션 페이즈에 켜질 때만 밤이 된다.
    ///
    /// 적용 항목 (Notion '지혜_로테이션 세팅값' 밤 ver 기준):
    ///  - Skybox 머티리얼 교체 (nightSkybox)
    ///  - ray_particle OFF / 연등 ON
    ///  - Directional Light_main: #78949D, intensity 0.6
    ///  - Directional Light_sub : #EA73E4, intensity 0.3
    ///  - Global Volume Bloom: threshold 1, intensity 2, scatter 0.5
    ///  - Fog: color #464646, density 0.001
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class NightModeController : MonoBehaviour
    {
        [System.Serializable]
        public class NamedLightTarget
        {
            public string lightName;
            public Color nightColor = Color.white;
            public float nightIntensity = 1f;
        }

        struct NamedLightState
        {
            public Light light;
            public Color dayColor;
            public float dayIntensity;
            public Color fadeFromColor;
            public float fadeFromIntensity;
            public Color nightColor;
            public float nightIntensity;
        }

        struct NightSurfaceState
        {
            public Renderer renderer;
            public bool dayGameObjectActive;
            public bool dayRendererEnabled;
            public Material[] daySharedMaterials;
            public Material[] runtimeMaterials;
            public Color[] dayBaseColors;
            public Color[] dayEmissionColors;
            public Color[] nightBaseColors;
            public Color[] nightEmissionColors;
        }

        struct AdditionalNightLightState
        {
            public Light light;
            public bool dayEnabled;
            public float dayIntensity;
            public float fadeFromIntensity;
            public float nightIntensity;
        }

        [Header("자동 적용 (로테이션 오브젝트에 붙였을 때)")]
        [Tooltip("OnEnable 시 자동으로 밤 적용. (로테이션 페이즈 활성화 시 트리거)")]
        public bool applyOnEnable = true;
        [Tooltip("OnDisable 시 자동으로 낮 복원.")]
        public bool restoreOnDisable = true;

        [Header("Skybox")]
        [Tooltip("밤 스카이박스 머티리얼 (Night Moon Burst). 비우면 스카이박스는 건드리지 않음.")]
        public Material nightSkybox;

        [Tooltip("낮↔밤 큐브맵을 부드럽게 섞는 블렌드 머티리얼(Skybox/CubemapBlend). " +
                 "지정하면 스카이박스가 즉시 교체되지 않고 _Blend(0→1)로 크로스페이드된다.")]
        public Material blendSkybox;
        [Tooltip("블렌드 머티리얼의 _Blend 프로퍼티 이름.")]
        public string blendProperty = "_Blend";
        [Tooltip("페이드 시작 후 이 시간(초) 뒤에 스카이박스 크로스페이드 + 연등 강하를 시작. " +
                 "라이트/Fog가 먼저 어두워지고, 잠시 뒤 하늘이 바뀌며 연등이 내려오는 느낌.")]
        public float skyboxStartDelay = 2f;
        [Tooltip("스카이박스 크로스페이드에 걸리는 시간(초).")]
        public float skyboxBlendDuration = 2.5f;

        [Header("토글 오브젝트")]
        [Tooltip("밤에 끌 오브젝트들 (예: ray_particle).")]
        public GameObject[] disableAtNight;
        [Tooltip("밤에 켤 오브젝트들 (예: 연등).")]
        public GameObject[] enableAtNight;

        [Header("연등 강하 연출")]
        [Tooltip("연등 부모 (자식들이 위에서 내려옴). 비우면 강하 연출 없이 그냥 켜짐.")]
        public Transform lanternParent;
        [Tooltip("각 연등이 최종 위치보다 이만큼(world Y) 위에서 대기하다 내려온다. 카메라에 안 보일 만큼 크게(예: 50).")]
        public float lanternDropHeight = 50f;
        [Tooltip("연등 하나가 내려오는 시간(초).")]
        public float lanternDropDuration = 1.2f;
        [Tooltip("연등들 사이 시작 간격(초). 0이면 동시에.")]
        public float lanternDropStagger = 0.15f;

        [Header("Directional Light - main")]
        public Light mainLight;
        [Tooltip("night_light package final value")]
        public Color mainNightColor = new Color(0.25f, 0.35f, 0.6f, 1f);
        public float mainNightIntensity = 0.15f;

        [Header("Directional Light - sub")]
        public Light subLight;
        [Tooltip("night_light package final value")]
        public Color subNightColor = new Color(0.5f, 0.33031f, 0.09591186f, 0.5f);
        public float subNightIntensity = 0.2f;

        [Header("Additional Night Lights")]
        [Tooltip("Optional named lights captured from the night_light package. Matching scene lights fade with the main night transition.")]
        public bool applyNamedLightTargets = true;
        public NamedLightTarget[] namedLightTargets = DefaultNamedLightTargets();

        [Header("Night Surface Material")]
        [Tooltip("Selected hanji renderers fade toward this material during the night transition.")]
        public bool applyNightSurfaceMaterials = true;
        public Material nightSurfaceMaterial;
        public Renderer[] nightSurfaceRenderers;
        public string[] nightSurfaceObjectNames = DefaultNightSurfaceObjectNames();
        [Range(0f, 1f)] public float nightSurfaceStartProgress = 0f;
        [Range(0f, 1f)] public float nightSurfaceEndProgress = 1f;

        [Header("Additional Night Light Root")]
        [Tooltip("Imported night_light lighting group. It stays inactive by day and fades in during the night transition.")]
        public GameObject additionalNightLightRoot;
        public string additionalNightLightRootName = "밤라이팅추가";
        public bool fadeAdditionalNightLightRoot = true;

        [Header("Global Volume (Bloom)")]
        [Tooltip("Bloom 이 들어있는 Volume. 비우면 Bloom 조정 안 함.")]
        public Volume globalVolume;
        public float bloomThreshold = 1f;
        public float bloomIntensity = 2f;
        public float bloomScatter = 0.5f;

        [Header("Fog")]
        public bool applyFog = true;
        [Tooltip("night_light package final value")]
        public Color fogNightColor = new Color(0.05f, 0.07f, 0.15f, 1f);
        public float fogNightDensity = 0.001f;

        [Header("Ambient")]
        public bool applyAmbient = true;
        public Color ambientNightSkyColor = new Color(0.08f, 0.1f, 0.18f, 1f);
        public Color ambientNightEquatorColor = new Color(0.114f, 0.125f, 0.133f, 1f);
        public Color ambientNightGroundColor = new Color(0.047f, 0.043f, 0.035f, 1f);
        public float ambientNightIntensity = 1.16f;

        [Header("전환 (부드러운 페이드)")]
        [Tooltip("낮↔밤 전환 시간(초). 0이면 즉시 전환. 라이트 색/강도·Fog·Bloom이 이 시간에 걸쳐 보간됨.")]
        public float transitionDuration = 3f;
        [Tooltip("스카이박스/연등을 전환 진행률 이 지점(0~1)에서 교체. 0.5면 절반쯤 어두워졌을 때 바뀜.")]
        [Range(0f, 1f)] public float swapAtProgress = 0.5f;

        [Header("디버그")]
        public bool logTransitions = true;

        static NamedLightTarget[] DefaultNamedLightTargets()
        {
            return new[]
            {
                new NamedLightTarget
                {
                    lightName = "Directional Light_suub2",
                    nightColor = new Color(0.24842021f, 0.10524208f, 0.78039217f, 0.6509804f),
                    nightIntensity = 0.09f
                },
                new NamedLightTarget
                {
                    lightName = "Directional Light_sub (1)",
                    nightColor = new Color(0.5f, 0.33031f, 0.09591186f, 1f),
                    nightIntensity = 0.49f
                },
                new NamedLightTarget
                {
                    lightName = "Directional Light_sub (2)",
                    nightColor = new Color(0.5f, 0.33031f, 0.09591186f, 1f),
                    nightIntensity = 0.002f
                }
            };
        }

        static string[] DefaultNightSurfaceObjectNames()
        {
            return new[]
            {
                "한지",
                "한지 (1)",
                "한지 (2)",
                "한지 (5)",
                "한지 (6)",
                "한지 (7)",
                "한지 (8)",
                "한지 (9)",
                "한지 (10)",
                "한지 (11)",
                "한지 (12)"
            };
        }

        Coroutine _fadeRoutine;

        // ── 캐시 (낮 복원용) ──
        bool _applied;
        Material _savedSkybox;
        Color _mainColor; float _mainIntensity;
        Color _subColor; float _subIntensity;
        readonly System.Collections.Generic.List<NamedLightState> _namedLightStates = new System.Collections.Generic.List<NamedLightState>();
        readonly System.Collections.Generic.List<NightSurfaceState> _nightSurfaceStates = new System.Collections.Generic.List<NightSurfaceState>();
        readonly System.Collections.Generic.List<AdditionalNightLightState> _additionalNightLightStates = new System.Collections.Generic.List<AdditionalNightLightState>();
        bool _additionalNightRootWasActive;
        bool _fogEnabled; Color _fogColor; float _fogDensity; FogMode _fogMode;
        AmbientMode _ambientMode;
        Color _ambientSkyColor; Color _ambientEquatorColor; Color _ambientGroundColor; float _ambientIntensity;
        float _bloomThreshold, _bloomIntensity, _bloomScatter;
        bool _bloomThOver, _bloomInOver, _bloomScOver;
        readonly System.Collections.Generic.List<GameObject> _disabledByUs = new System.Collections.Generic.List<GameObject>();
        readonly System.Collections.Generic.List<GameObject> _enabledByUs = new System.Collections.Generic.List<GameObject>();

        void OnEnable()
        {
            if (applyOnEnable) ApplyNight();
        }

        void OnDisable()
        {
            if (restoreOnDisable) RestoreDay();
        }

        [ContextMenu("Apply Night")]
        public void ApplyNight()
        {
            if (_applied) return;
            _applied = true;

            // 낮(현재) 값 캐싱 — 복원 기준
            _savedSkybox = RenderSettings.skybox;
            if (mainLight != null) { _mainColor = mainLight.color; _mainIntensity = mainLight.intensity; }
            if (subLight != null) { _subColor = subLight.color; _subIntensity = subLight.intensity; }
            ResolveNamedLightTargets();
            PrepareNightSurfaceMaterials();
            PrepareAdditionalNightLights();
            if (applyFog)
            {
                _fogEnabled = RenderSettings.fog;
                _fogColor = RenderSettings.fogColor;
                _fogDensity = RenderSettings.fogDensity;
                _fogMode = RenderSettings.fogMode;
            }
            if (applyAmbient) CacheAmbient();
            CacheBloom();

            // 밤으로 페이드 (낮값 → 밤값)
            StartFade(toNight: true);
            if (logTransitions) Debug.Log("[NightMode] 밤 전환 시작 (로테이션)");
        }

        [ContextMenu("Restore Day")]
        public void RestoreDay()
        {
            if (!_applied) return;
            _applied = false;

            // 밤 → 낮(캐싱값)으로 페이드
            StartFade(toNight: false);
            if (logTransitions) Debug.Log("[NightMode] 낮 복원 시작");
        }

        // ─────────────────────────────────────────────
        // 페이드 전환
        // ─────────────────────────────────────────────

        void StartFade(bool toNight)
        {
            if (_fadeRoutine != null) StopCoroutine(_fadeRoutine);

            // 비활성 GameObject에선 코루틴이 못 돌므로 즉시 적용 (OnDisable에서 복원 호출되는 경우 대비).
            if (!isActiveAndEnabled || transitionDuration <= 0.01f)
            {
                ApplyImmediate(toNight);
                return;
            }
            _fadeRoutine = StartCoroutine(FadeRoutine(toNight));
        }

        System.Collections.IEnumerator FadeRoutine(bool toNight)
        {
            // 시작/끝 값
            Color mFrom = mainLight != null ? mainLight.color : Color.white;
            float miFrom = mainLight != null ? mainLight.intensity : 0f;
            Color sFrom = subLight != null ? subLight.color : Color.white;
            float siFrom = subLight != null ? subLight.intensity : 0f;
            Color fFrom = RenderSettings.fogColor;
            float fdFrom = RenderSettings.fogDensity;
            Color aSkyFrom = RenderSettings.ambientSkyColor;
            Color aEquatorFrom = RenderSettings.ambientEquatorColor;
            Color aGroundFrom = RenderSettings.ambientGroundColor;
            float aIntensityFrom = RenderSettings.ambientIntensity;

            Color mTo = toNight ? mainNightColor : _mainColor;
            float miTo = toNight ? mainNightIntensity : _mainIntensity;
            Color sTo = toNight ? subNightColor : _subColor;
            float siTo = toNight ? subNightIntensity : _subIntensity;
            Color fTo = toNight ? fogNightColor : _fogColor;
            float fdTo = toNight ? fogNightDensity : _fogDensity;
            Color aSkyTo = toNight ? ambientNightSkyColor : _ambientSkyColor;
            Color aEquatorTo = toNight ? ambientNightEquatorColor : _ambientEquatorColor;
            Color aGroundTo = toNight ? ambientNightGroundColor : _ambientGroundColor;
            float aIntensityTo = toNight ? ambientNightIntensity : _ambientIntensity;

            // Bloom 시작/끝
            float btFrom, biFrom, bsFrom;
            ReadBloom(out btFrom, out biFrom, out bsFrom);
            float btTo = toNight ? bloomThreshold : _bloomThreshold;
            float biTo = toNight ? bloomIntensity : _bloomIntensity;
            float bsTo = toNight ? bloomScatter : _bloomScatter;

            if (applyFog) RenderSettings.fog = true;
            SetBloomOverride(true);

            // 블렌드 스카이박스 모드: 페이드 내내 _Blend(0↔1)로 크로스페이드
            bool useBlend = blendSkybox != null;
            float blendFrom = 0f, blendTo = 0f;
            if (useBlend)
            {
                blendFrom = blendSkybox.HasProperty(blendProperty) ? blendSkybox.GetFloat(blendProperty) : (toNight ? 0f : 1f);
                blendTo = toNight ? 1f : 0f;
                RenderSettings.skybox = blendSkybox;   // 블렌드 머티리얼로 전환 (텍스처는 낮/밤 둘 다 들고 있음)
            }

            // 밤 전환이면: 로테이션 시작 즉시 연등을 켜고 위에서 바로 내려오기 시작.
            if (toNight) { EnableAndParkLanterns(); DescendLanterns(); }

            // 스카이박스/연등은 별도 타임라인: skyboxStartDelay 뒤에 시작해서 skyboxBlendDuration 동안 진행.
            // 라이트/Fog/Bloom 은 transitionDuration 동안 진행. 전체 코루틴은 둘 중 늦게 끝나는 시점까지.
            float skyStart = Mathf.Max(0f, skyboxStartDelay);
            float skyDur = Mathf.Max(0.01f, skyboxBlendDuration);
            float lightDur = Mathf.Max(0.01f, transitionDuration);
            float total = Mathf.Max(lightDur, skyStart + skyDur);
            CaptureNamedLightFadeStarts();
            CaptureAdditionalNightLightFadeStarts();

            bool swapTriggered = false;   // ray/연등 토글 + 연등 강하 시작 여부
            float t = 0f;
            while (t < total)
            {
                t += Time.deltaTime;

                // 1) 라이트/Fog/Bloom (0 ~ lightDur)
                float kl = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / lightDur));
                if (mainLight != null) { mainLight.color = Color.Lerp(mFrom, mTo, kl); mainLight.intensity = Mathf.Lerp(miFrom, miTo, kl); }
                if (subLight != null) { subLight.color = Color.Lerp(sFrom, sTo, kl); subLight.intensity = Mathf.Lerp(siFrom, siTo, kl); }
                ApplyNamedLightTargets(kl, toNight);
                ApplyNightSurfaceMaterials(kl, toNight);
                ApplyAdditionalNightLights(kl, toNight);
                if (applyFog) { RenderSettings.fogColor = Color.Lerp(fFrom, fTo, kl); RenderSettings.fogDensity = Mathf.Lerp(fdFrom, fdTo, kl); }
                if (applyAmbient) WriteAmbient(Color.Lerp(aSkyFrom, aSkyTo, kl), Color.Lerp(aEquatorFrom, aEquatorTo, kl), Color.Lerp(aGroundFrom, aGroundTo, kl), Mathf.Lerp(aIntensityFrom, aIntensityTo, kl));
                WriteBloom(Mathf.Lerp(btFrom, btTo, kl), Mathf.Lerp(biFrom, biTo, kl), Mathf.Lerp(bsFrom, bsTo, kl));

                // 2) 스카이박스 크로스페이드 (skyStart ~ skyStart+skyDur)
                if (t >= skyStart)
                {
                    float ks = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - skyStart) / skyDur));
                    if (useBlend && blendSkybox.HasProperty(blendProperty)) blendSkybox.SetFloat(blendProperty, Mathf.Lerp(blendFrom, blendTo, ks));

                    // 스카이박스가 바뀌기 시작하는 그 순간: ray 토글 + 연등 하강 시작 (동기화)
                    if (!swapTriggered)
                    {
                        swapTriggered = true;
                        if (toNight) SwapToNightObjects(useBlend);  // 연등은 시작 시 이미 하강 시작함
                        else SwapToDayObjects(useBlend);
                    }
                }
                yield return null;
            }

            // 최종 확정
            if (mainLight != null) { mainLight.color = mTo; mainLight.intensity = miTo; }
            if (subLight != null) { subLight.color = sTo; subLight.intensity = siTo; }
            ApplyNamedLightTargets(1f, toNight);
            ApplyNightSurfaceMaterials(1f, toNight);
            ApplyAdditionalNightLights(1f, toNight);
            if (applyFog) { RenderSettings.fogColor = fTo; RenderSettings.fogDensity = fdTo; if (!toNight) RenderSettings.fog = _fogEnabled; }
            if (applyAmbient) { WriteAmbient(aSkyTo, aEquatorTo, aGroundTo, aIntensityTo); if (!toNight) RenderSettings.ambientMode = _ambientMode; }
            WriteBloom(btTo, biTo, bsTo);
            if (useBlend && blendSkybox.HasProperty(blendProperty)) blendSkybox.SetFloat(blendProperty, blendTo);
            if (!toNight) RestoreBloomOverrideState();
            if (!swapTriggered) { if (toNight) SwapToNightObjects(useBlend); else SwapToDayObjects(useBlend); }
            // 낮 복원 + 블렌드 모드면 원래 낮 스카이박스로 되돌림 (정리)
            if (!toNight && useBlend) RenderSettings.skybox = _savedSkybox;
            CompleteAdditionalNightLightTransition(toNight);
            if (!toNight) RestoreNightSurfaceMaterials();
            _fadeRoutine = null;
        }

        /// <summary>페이드 없이 즉시 적용 (transitionDuration 0 또는 비활성 시).</summary>
        void ApplyImmediate(bool toNight)
        {
            bool useBlend = blendSkybox != null;
            if (toNight)
            {
                if (mainLight != null) { mainLight.color = mainNightColor; mainLight.intensity = mainNightIntensity; }
                if (subLight != null) { subLight.color = subNightColor; subLight.intensity = subNightIntensity; }
                ApplyNamedLightTargets(1f, true);
                ApplyNightSurfaceMaterials(1f, true);
                ApplyAdditionalNightLights(1f, true);
                if (applyFog) { RenderSettings.fog = true; RenderSettings.fogColor = fogNightColor; RenderSettings.fogDensity = fogNightDensity; }
                if (applyAmbient) WriteAmbient(ambientNightSkyColor, ambientNightEquatorColor, ambientNightGroundColor, ambientNightIntensity);
                SetBloomOverride(true); WriteBloom(bloomThreshold, bloomIntensity, bloomScatter);
                if (useBlend) { RenderSettings.skybox = blendSkybox; if (blendSkybox.HasProperty(blendProperty)) blendSkybox.SetFloat(blendProperty, 1f); }
                SwapToNightObjects(useBlend);
            }
            else
            {
                if (mainLight != null) { mainLight.color = _mainColor; mainLight.intensity = _mainIntensity; }
                if (subLight != null) { subLight.color = _subColor; subLight.intensity = _subIntensity; }
                ApplyNamedLightTargets(1f, false);
                ApplyNightSurfaceMaterials(1f, false);
                ApplyAdditionalNightLights(1f, false);
                if (applyFog) { RenderSettings.fog = _fogEnabled; RenderSettings.fogColor = _fogColor; RenderSettings.fogDensity = _fogDensity; RenderSettings.fogMode = _fogMode; }
                if (applyAmbient) { WriteAmbient(_ambientSkyColor, _ambientEquatorColor, _ambientGroundColor, _ambientIntensity); RenderSettings.ambientMode = _ambientMode; }
                WriteBloom(_bloomThreshold, _bloomIntensity, _bloomScatter); RestoreBloomOverrideState();
                if (useBlend && blendSkybox.HasProperty(blendProperty)) blendSkybox.SetFloat(blendProperty, 0f);
                SwapToDayObjects(useBlend);
                if (useBlend) RenderSettings.skybox = _savedSkybox;
            }
            CompleteAdditionalNightLightTransition(toNight);
            if (!toNight) RestoreNightSurfaceMaterials();
        }

        void SwapToNightObjects(bool skipSkybox = false)
        {
            if (!skipSkybox && nightSkybox != null) RenderSettings.skybox = nightSkybox;
            _disabledByUs.Clear();
            if (disableAtNight != null)
                foreach (var go in disableAtNight)
                    if (go != null && go.activeSelf) { go.SetActive(false); _disabledByUs.Add(go); }
            _enabledByUs.Clear();
            if (enableAtNight != null)
                foreach (var go in enableAtNight)
                    if (go != null && !go.activeSelf) { go.SetActive(true); _enabledByUs.Add(go); }
        }

        void SwapToDayObjects(bool skipSkybox = false)
        {
            if (!skipSkybox) RenderSettings.skybox = _savedSkybox;
            foreach (var go in _disabledByUs) if (go != null) go.SetActive(true);
            foreach (var go in _enabledByUs) if (go != null) go.SetActive(false);
            _disabledByUs.Clear();
            _enabledByUs.Clear();
        }

        // ── 연등 강하 ──
        void ResolveNamedLightTargets()
        {
            _namedLightStates.Clear();
            if (!applyNamedLightTargets) return;

            NamedLightTarget[] targets = (namedLightTargets != null && namedLightTargets.Length > 0)
                ? namedLightTargets
                : DefaultNamedLightTargets();
            Light[] sceneLights = Resources.FindObjectsOfTypeAll<Light>();

            foreach (NamedLightTarget target in targets)
            {
                if (target == null || string.IsNullOrEmpty(target.lightName)) continue;

                foreach (Light light in sceneLights)
                {
                    if (light == null || light == mainLight || light == subLight) continue;
                    if (!light.gameObject.scene.IsValid()) continue;
                    if (light.name != target.lightName) continue;
                    if (_namedLightStates.Exists(state => state.light == light)) continue;

                    _namedLightStates.Add(new NamedLightState
                    {
                        light = light,
                        dayColor = light.color,
                        dayIntensity = light.intensity,
                        fadeFromColor = light.color,
                        fadeFromIntensity = light.intensity,
                        nightColor = target.nightColor,
                        nightIntensity = target.nightIntensity
                    });
                }
            }
        }

        void CaptureNamedLightFadeStarts()
        {
            for (int i = 0; i < _namedLightStates.Count; i++)
            {
                NamedLightState state = _namedLightStates[i];
                if (state.light != null)
                {
                    state.fadeFromColor = state.light.color;
                    state.fadeFromIntensity = state.light.intensity;
                    _namedLightStates[i] = state;
                }
            }
        }

        void ApplyNamedLightTargets(float progress, bool toNight)
        {
            if (!applyNamedLightTargets) return;

            float k = Mathf.Clamp01(progress);
            for (int i = 0; i < _namedLightStates.Count; i++)
            {
                NamedLightState state = _namedLightStates[i];
                if (state.light == null) continue;

                Color targetColor = toNight ? state.nightColor : state.dayColor;
                float targetIntensity = toNight ? state.nightIntensity : state.dayIntensity;
                state.light.color = Color.Lerp(state.fadeFromColor, targetColor, k);
                state.light.intensity = Mathf.Lerp(state.fadeFromIntensity, targetIntensity, k);
            }
        }

        void PrepareNightSurfaceMaterials()
        {
            RestoreNightSurfaceMaterials();
            if (!applyNightSurfaceMaterials || nightSurfaceMaterial == null) return;

            System.Collections.Generic.List<Renderer> targets = ResolveNightSurfaceRenderers();
            if (targets.Count == 0) return;

            Color targetBaseColor = ReadMaterialColor(nightSurfaceMaterial, "_BaseColor", ReadMaterialColor(nightSurfaceMaterial, "_Color", Color.white));
            Color targetEmissionColor = ReadMaterialColor(nightSurfaceMaterial, "_EmissionColor", targetBaseColor);

            foreach (Renderer renderer in targets)
            {
                if (renderer == null) continue;

                bool dayGameObjectActive = renderer.gameObject.activeSelf;
                bool dayRendererEnabled = renderer.enabled;
                bool revealFromOff = !dayGameObjectActive || !dayRendererEnabled;
                if (!renderer.gameObject.activeSelf) renderer.gameObject.SetActive(true);
                renderer.enabled = true;

                Material[] dayMaterials = renderer.sharedMaterials;
                Material[] runtimeMaterials = new Material[dayMaterials.Length];
                Color[] dayBaseColors = new Color[dayMaterials.Length];
                Color[] dayEmissionColors = new Color[dayMaterials.Length];
                Color[] nightBaseColors = new Color[dayMaterials.Length];
                Color[] nightEmissionColors = new Color[dayMaterials.Length];

                for (int i = 0; i < dayMaterials.Length; i++)
                {
                    Material dayMaterial = dayMaterials[i];
                    Material runtimeMaterial = dayMaterial != null
                        ? new Material(dayMaterial)
                        : new Material(nightSurfaceMaterial);
                    runtimeMaterial.name = renderer.name + "_NightSurfaceRuntime";

                    Color dayBaseColor = ReadMaterialColor(runtimeMaterial, "_BaseColor", ReadMaterialColor(runtimeMaterial, "_Color", Color.white));
                    Color dayEmissionColor = ReadMaterialColor(runtimeMaterial, "_EmissionColor", Color.black);
                    if (revealFromOff)
                    {
                        dayBaseColor.a = 0f;
                        dayEmissionColor = Color.black;
                    }

                    dayBaseColors[i] = dayBaseColor;
                    dayEmissionColors[i] = dayEmissionColor;
                    nightBaseColors[i] = targetBaseColor;
                    nightEmissionColors[i] = targetEmissionColor;
                    runtimeMaterials[i] = runtimeMaterial;
                }

                renderer.materials = runtimeMaterials;
                _nightSurfaceStates.Add(new NightSurfaceState
                {
                    renderer = renderer,
                    dayGameObjectActive = dayGameObjectActive,
                    dayRendererEnabled = dayRendererEnabled,
                    daySharedMaterials = dayMaterials,
                    runtimeMaterials = runtimeMaterials,
                    dayBaseColors = dayBaseColors,
                    dayEmissionColors = dayEmissionColors,
                    nightBaseColors = nightBaseColors,
                    nightEmissionColors = nightEmissionColors
                });
            }

            ApplyNightSurfaceMaterials(0f, true);
        }

        System.Collections.Generic.List<Renderer> ResolveNightSurfaceRenderers()
        {
            System.Collections.Generic.List<Renderer> targets = new System.Collections.Generic.List<Renderer>();

            if (nightSurfaceRenderers != null)
            {
                foreach (Renderer renderer in nightSurfaceRenderers)
                {
                    AddNightSurfaceRenderer(targets, renderer);
                }
            }

            string[] names = (nightSurfaceObjectNames != null && nightSurfaceObjectNames.Length > 0)
                ? nightSurfaceObjectNames
                : DefaultNightSurfaceObjectNames();

            Renderer[] renderers = Resources.FindObjectsOfTypeAll<Renderer>();
            foreach (Renderer renderer in renderers)
            {
                if (renderer == null || !renderer.gameObject.scene.IsValid()) continue;
                foreach (string objectName in names)
                {
                    if (string.IsNullOrEmpty(objectName)) continue;
                    if (renderer.name != objectName) continue;

                    AddNightSurfaceRenderer(targets, renderer);
                    break;
                }
            }

            return targets;
        }

        void AddNightSurfaceRenderer(System.Collections.Generic.List<Renderer> targets, Renderer renderer)
        {
            if (renderer == null || !renderer.gameObject.scene.IsValid()) return;
            if (targets.Contains(renderer)) return;
            targets.Add(renderer);
        }

        void ApplyNightSurfaceMaterials(float progress, bool toNight)
        {
            if (!applyNightSurfaceMaterials || _nightSurfaceStates.Count == 0) return;

            float start = Mathf.Clamp01(nightSurfaceStartProgress);
            float end = Mathf.Clamp01(nightSurfaceEndProgress);
            if (end <= start) end = Mathf.Min(1f, start + 0.001f);

            float localProgress = Mathf.InverseLerp(start, end, Mathf.Clamp01(progress));
            float k = toNight ? localProgress : 1f - localProgress;

            for (int i = 0; i < _nightSurfaceStates.Count; i++)
            {
                NightSurfaceState state = _nightSurfaceStates[i];
                if (state.renderer == null || state.runtimeMaterials == null) continue;

                for (int m = 0; m < state.runtimeMaterials.Length; m++)
                {
                    Material material = state.runtimeMaterials[m];
                    if (material == null) continue;

                    Color baseColor = Color.Lerp(state.dayBaseColors[m], state.nightBaseColors[m], k);
                    Color emissionColor = Color.Lerp(state.dayEmissionColors[m], state.nightEmissionColors[m], k);
                    WriteMaterialColor(material, "_BaseColor", baseColor);
                    WriteMaterialColor(material, "_Color", baseColor);
                    WriteMaterialColor(material, "_EmissionColor", emissionColor);
                    if (emissionColor.maxColorComponent > 0.001f) material.EnableKeyword("_EMISSION");
                }
            }
        }

        void RestoreNightSurfaceMaterials()
        {
            if (_nightSurfaceStates.Count == 0) return;

            for (int i = 0; i < _nightSurfaceStates.Count; i++)
            {
                NightSurfaceState state = _nightSurfaceStates[i];
                if (state.renderer != null && state.daySharedMaterials != null)
                {
                    state.renderer.sharedMaterials = state.daySharedMaterials;
                    state.renderer.enabled = state.dayRendererEnabled;
                    state.renderer.gameObject.SetActive(state.dayGameObjectActive);
                }

                if (state.runtimeMaterials == null) continue;
                foreach (Material material in state.runtimeMaterials)
                {
                    if (material == null) continue;
                    if (Application.isPlaying) Destroy(material);
                    else DestroyImmediate(material);
                }
            }

            _nightSurfaceStates.Clear();
        }

        static Color ReadMaterialColor(Material material, string propertyName, Color fallback)
        {
            if (material != null && material.HasProperty(propertyName)) return material.GetColor(propertyName);
            return fallback;
        }

        static void WriteMaterialColor(Material material, string propertyName, Color value)
        {
            if (material != null && material.HasProperty(propertyName)) material.SetColor(propertyName, value);
        }

        void PrepareAdditionalNightLights()
        {
            _additionalNightLightStates.Clear();
            if (!fadeAdditionalNightLightRoot) return;

            if (additionalNightLightRoot == null) additionalNightLightRoot = FindSceneGameObject(additionalNightLightRootName);
            if (additionalNightLightRoot == null) return;

            _additionalNightRootWasActive = additionalNightLightRoot.activeSelf;
            Light[] lights = additionalNightLightRoot.GetComponentsInChildren<Light>(true);
            foreach (Light light in lights)
            {
                if (light == null) continue;
                _additionalNightLightStates.Add(new AdditionalNightLightState
                {
                    light = light,
                    dayEnabled = light.enabled,
                    dayIntensity = light.intensity,
                    fadeFromIntensity = 0f,
                    nightIntensity = light.intensity
                });
            }

            additionalNightLightRoot.SetActive(true);
            for (int i = 0; i < _additionalNightLightStates.Count; i++)
            {
                AdditionalNightLightState state = _additionalNightLightStates[i];
                if (state.light == null) continue;
                state.light.enabled = true;
                state.light.intensity = 0f;
            }
        }

        GameObject FindSceneGameObject(string objectName)
        {
            if (string.IsNullOrEmpty(objectName)) return null;

            GameObject[] gameObjects = Resources.FindObjectsOfTypeAll<GameObject>();
            foreach (GameObject go in gameObjects)
            {
                if (go == null || !go.scene.IsValid()) continue;
                if (go.name == objectName) return go;
            }

            return null;
        }

        void CaptureAdditionalNightLightFadeStarts()
        {
            for (int i = 0; i < _additionalNightLightStates.Count; i++)
            {
                AdditionalNightLightState state = _additionalNightLightStates[i];
                if (state.light != null) state.fadeFromIntensity = state.light.intensity;
                _additionalNightLightStates[i] = state;
            }
        }

        void ApplyAdditionalNightLights(float progress, bool toNight)
        {
            if (!fadeAdditionalNightLightRoot || additionalNightLightRoot == null || _additionalNightLightStates.Count == 0) return;

            if (!additionalNightLightRoot.activeSelf) additionalNightLightRoot.SetActive(true);
            float k = Mathf.Clamp01(progress);

            for (int i = 0; i < _additionalNightLightStates.Count; i++)
            {
                AdditionalNightLightState state = _additionalNightLightStates[i];
                if (state.light == null) continue;

                if (toNight) state.light.enabled = true;
                float targetIntensity = toNight ? state.nightIntensity : 0f;
                state.light.intensity = Mathf.Lerp(state.fadeFromIntensity, targetIntensity, k);
            }
        }

        void CompleteAdditionalNightLightTransition(bool toNight)
        {
            if (!fadeAdditionalNightLightRoot || additionalNightLightRoot == null || _additionalNightLightStates.Count == 0) return;

            if (toNight)
            {
                additionalNightLightRoot.SetActive(true);
                for (int i = 0; i < _additionalNightLightStates.Count; i++)
                {
                    AdditionalNightLightState state = _additionalNightLightStates[i];
                    if (state.light == null) continue;
                    state.light.enabled = true;
                    state.light.intensity = state.nightIntensity;
                }
                return;
            }

            additionalNightLightRoot.SetActive(_additionalNightRootWasActive);
            for (int i = 0; i < _additionalNightLightStates.Count; i++)
            {
                AdditionalNightLightState state = _additionalNightLightStates[i];
                if (state.light == null) continue;

                state.light.enabled = _additionalNightRootWasActive ? state.dayEnabled : true;
                state.light.intensity = _additionalNightRootWasActive ? state.dayIntensity : state.nightIntensity;
            }
        }

        void CacheAmbient()
        {
            _ambientMode = RenderSettings.ambientMode;
            _ambientSkyColor = RenderSettings.ambientSkyColor;
            _ambientEquatorColor = RenderSettings.ambientEquatorColor;
            _ambientGroundColor = RenderSettings.ambientGroundColor;
            _ambientIntensity = RenderSettings.ambientIntensity;
        }

        void WriteAmbient(Color sky, Color equator, Color ground, float intensity)
        {
            RenderSettings.ambientSkyColor = sky;
            RenderSettings.ambientEquatorColor = equator;
            RenderSettings.ambientGroundColor = ground;
            RenderSettings.ambientIntensity = intensity;
        }

        readonly System.Collections.Generic.Dictionary<Transform, Vector3> _lanternHome = new System.Collections.Generic.Dictionary<Transform, Vector3>();
        readonly System.Collections.Generic.List<Coroutine> _lanternRoutines = new System.Collections.Generic.List<Coroutine>();

        float LanternLocalDrop(Transform t)
        {
            float scaleY = t.parent != null ? Mathf.Max(0.0001f, Mathf.Abs(t.parent.lossyScale.y)) : 1f;
            return lanternDropHeight / scaleY;
        }

        Vector3 LanternHome(Transform child)
        {
            // 최초 1회만 authored 홈 위치 기록 (이후엔 그 값 재사용 — 반복돼도 안 어긋남)
            if (!_lanternHome.TryGetValue(child, out Vector3 home))
            {
                home = child.localPosition;
                _lanternHome[child] = home;
            }
            return home;
        }

        /// <summary>연등 ON + 최종 위치보다 위(카메라 밖)로 즉시 올려둔다. (하강 전 대기)</summary>
        void EnableAndParkLanterns()
        {
            if (lanternParent == null) return;
            foreach (var r in _lanternRoutines) if (r != null) StopCoroutine(r);
            _lanternRoutines.Clear();

            // 홈 위치는 켜기 전에 먼저 기록(authored 값 보존), 그 다음 ON + 위로 올림
            foreach (Transform child in lanternParent) LanternHome(child);
            if (!lanternParent.gameObject.activeSelf)
            {
                lanternParent.gameObject.SetActive(true);
                if (!_enabledByUs.Contains(lanternParent.gameObject)) _enabledByUs.Add(lanternParent.gameObject);
            }
            foreach (Transform child in lanternParent)
                child.localPosition = LanternHome(child) + Vector3.up * LanternLocalDrop(child);
        }

        /// <summary>대기 중인 연등들을 제자리로 스르륵 하강시킨다. (스카이박스 전환 타이밍에 호출)</summary>
        void DescendLanterns()
        {
            if (lanternParent == null || !isActiveAndEnabled) return;
            foreach (var r in _lanternRoutines) if (r != null) StopCoroutine(r);
            _lanternRoutines.Clear();

            if (lanternDropDuration <= 0.01f)
            {
                foreach (Transform child in lanternParent) child.localPosition = LanternHome(child);
                return;
            }

            int i = 0;
            foreach (Transform child in lanternParent)
            {
                _lanternRoutines.Add(StartCoroutine(DescendOne(child, LanternHome(child), i * Mathf.Max(0f, lanternDropStagger))));
                i++;
            }
        }

        System.Collections.IEnumerator DescendOne(Transform t, Vector3 homeLocal, float delay)
        {
            if (t == null) yield break;
            Vector3 startLocal = t.localPosition;   // 이미 EnableAndParkLanterns에서 위로 올려둔 위치
            if (delay > 0f) yield return new WaitForSeconds(delay);

            float dur = Mathf.Max(0.01f, lanternDropDuration);
            float e = 0f;
            while (e < dur)
            {
                if (t == null) yield break;
                e += Time.deltaTime;
                float k = 1f - Mathf.Pow(1f - Mathf.Clamp01(e / dur), 3f); // EaseOutCubic
                t.localPosition = Vector3.Lerp(startLocal, homeLocal, k);
                yield return null;
            }
            t.localPosition = homeLocal;
        }

        // ── Bloom 헬퍼 ──
        bool TryBloom(out Bloom bloom)
        {
            bloom = null;
            if (globalVolume == null || globalVolume.profile == null) return false;
            return globalVolume.profile.TryGet(out bloom);
        }

        /// <summary>현재(낮) Bloom 값 + override 상태 캐싱.</summary>
        void CacheBloom()
        {
            if (!TryBloom(out Bloom bloom)) return;
            _bloomThOver = bloom.threshold.overrideState;
            _bloomInOver = bloom.intensity.overrideState;
            _bloomScOver = bloom.scatter.overrideState;
            _bloomThreshold = bloom.threshold.value;
            _bloomIntensity = bloom.intensity.value;
            _bloomScatter = bloom.scatter.value;
        }

        void ReadBloom(out float th, out float inten, out float sc)
        {
            th = _bloomThreshold; inten = _bloomIntensity; sc = _bloomScatter;
            if (TryBloom(out Bloom bloom)) { th = bloom.threshold.value; inten = bloom.intensity.value; sc = bloom.scatter.value; }
        }

        void WriteBloom(float th, float inten, float sc)
        {
            if (!TryBloom(out Bloom bloom)) return;
            bloom.threshold.value = th; bloom.intensity.value = inten; bloom.scatter.value = sc;
        }

        void SetBloomOverride(bool on)
        {
            if (!TryBloom(out Bloom bloom)) return;
            bloom.threshold.overrideState = on; bloom.intensity.overrideState = on; bloom.scatter.overrideState = on;
        }

        void RestoreBloomOverrideState()
        {
            if (!TryBloom(out Bloom bloom)) return;
            bloom.threshold.overrideState = _bloomThOver;
            bloom.intensity.overrideState = _bloomInOver;
            bloom.scatter.overrideState = _bloomScOver;
        }
    }
}
