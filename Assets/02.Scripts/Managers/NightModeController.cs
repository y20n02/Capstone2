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
        [Tooltip("#78949D")]
        public Color mainNightColor = new Color32(0x78, 0x94, 0x9D, 0xFF);
        public float mainNightIntensity = 0.6f;

        [Header("Directional Light - sub")]
        public Light subLight;
        [Tooltip("#EA73E4")]
        public Color subNightColor = new Color32(0xEA, 0x73, 0xE4, 0xFF);
        public float subNightIntensity = 0.3f;

        [Header("Global Volume (Bloom)")]
        [Tooltip("Bloom 이 들어있는 Volume. 비우면 Bloom 조정 안 함.")]
        public Volume globalVolume;
        public float bloomThreshold = 1f;
        public float bloomIntensity = 2f;
        public float bloomScatter = 0.5f;

        [Header("Fog")]
        public bool applyFog = true;
        [Tooltip("#464646")]
        public Color fogNightColor = new Color32(0x46, 0x46, 0x46, 0xFF);
        public float fogNightDensity = 0.001f;

        [Header("전환 (부드러운 페이드)")]
        [Tooltip("낮↔밤 전환 시간(초). 0이면 즉시 전환. 라이트 색/강도·Fog·Bloom이 이 시간에 걸쳐 보간됨.")]
        public float transitionDuration = 3f;
        [Tooltip("스카이박스/연등을 전환 진행률 이 지점(0~1)에서 교체. 0.5면 절반쯤 어두워졌을 때 바뀜.")]
        [Range(0f, 1f)] public float swapAtProgress = 0.5f;

        [Header("디버그")]
        public bool logTransitions = true;

        Coroutine _fadeRoutine;

        // ── 캐시 (낮 복원용) ──
        bool _applied;
        Material _savedSkybox;
        Color _mainColor; float _mainIntensity;
        Color _subColor; float _subIntensity;
        bool _fogEnabled; Color _fogColor; float _fogDensity; FogMode _fogMode;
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
            if (applyFog)
            {
                _fogEnabled = RenderSettings.fog;
                _fogColor = RenderSettings.fogColor;
                _fogDensity = RenderSettings.fogDensity;
                _fogMode = RenderSettings.fogMode;
            }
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

            Color mTo = toNight ? mainNightColor : _mainColor;
            float miTo = toNight ? mainNightIntensity : _mainIntensity;
            Color sTo = toNight ? subNightColor : _subColor;
            float siTo = toNight ? subNightIntensity : _subIntensity;
            Color fTo = toNight ? fogNightColor : _fogColor;
            float fdTo = toNight ? fogNightDensity : _fogDensity;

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

            bool swapTriggered = false;   // ray/연등 토글 + 연등 강하 시작 여부
            float t = 0f;
            while (t < total)
            {
                t += Time.deltaTime;

                // 1) 라이트/Fog/Bloom (0 ~ lightDur)
                float kl = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / lightDur));
                if (mainLight != null) { mainLight.color = Color.Lerp(mFrom, mTo, kl); mainLight.intensity = Mathf.Lerp(miFrom, miTo, kl); }
                if (subLight != null) { subLight.color = Color.Lerp(sFrom, sTo, kl); subLight.intensity = Mathf.Lerp(siFrom, siTo, kl); }
                if (applyFog) { RenderSettings.fogColor = Color.Lerp(fFrom, fTo, kl); RenderSettings.fogDensity = Mathf.Lerp(fdFrom, fdTo, kl); }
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
            if (applyFog) { RenderSettings.fogColor = fTo; RenderSettings.fogDensity = fdTo; if (!toNight) RenderSettings.fog = _fogEnabled; }
            WriteBloom(btTo, biTo, bsTo);
            if (useBlend && blendSkybox.HasProperty(blendProperty)) blendSkybox.SetFloat(blendProperty, blendTo);
            if (!toNight) RestoreBloomOverrideState();
            if (!swapTriggered) { if (toNight) SwapToNightObjects(useBlend); else SwapToDayObjects(useBlend); }
            // 낮 복원 + 블렌드 모드면 원래 낮 스카이박스로 되돌림 (정리)
            if (!toNight && useBlend) RenderSettings.skybox = _savedSkybox;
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
                if (applyFog) { RenderSettings.fog = true; RenderSettings.fogColor = fogNightColor; RenderSettings.fogDensity = fogNightDensity; }
                SetBloomOverride(true); WriteBloom(bloomThreshold, bloomIntensity, bloomScatter);
                if (useBlend) { RenderSettings.skybox = blendSkybox; if (blendSkybox.HasProperty(blendProperty)) blendSkybox.SetFloat(blendProperty, 1f); }
                SwapToNightObjects(useBlend);
            }
            else
            {
                if (mainLight != null) { mainLight.color = _mainColor; mainLight.intensity = _mainIntensity; }
                if (subLight != null) { subLight.color = _subColor; subLight.intensity = _subIntensity; }
                if (applyFog) { RenderSettings.fog = _fogEnabled; RenderSettings.fogColor = _fogColor; RenderSettings.fogDensity = _fogDensity; RenderSettings.fogMode = _fogMode; }
                WriteBloom(_bloomThreshold, _bloomIntensity, _bloomScatter); RestoreBloomOverrideState();
                if (useBlend && blendSkybox.HasProperty(blendProperty)) blendSkybox.SetFloat(blendProperty, 0f);
                SwapToDayObjects(useBlend);
                if (useBlend) RenderSettings.skybox = _savedSkybox;
            }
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
