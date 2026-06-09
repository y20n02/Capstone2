using System.Collections;
using UnityEngine;

namespace Hanok.Managers
{
    /// <summary>
    /// 한 씬의 배경음악(BGM)을 씬 진입 시 페이드인하고, 씬 종료 시 페이드아웃한다.
    /// 차경(借景) 씬처럼 ScenarioManager(페이즈) 없이 독립적으로 도는 씬용
    /// — 페이즈 연동 BGM은 BGMManager가 담당하므로 역할이 겹치지 않는다.
    ///
    /// 동작:
    ///  · Start()  → clip 재생 + 볼륨 0 → targetVolume 페이드인 (루프)
    ///  · 씬 종료  → SceneFadeOutLoader가 화면 페이드(검정)를 시작하는 순간 신호를 받아,
    ///               화면이 검게 변하는 시간에 맞춰 BGM도 함께 페이드아웃 후 정지.
    ///
    /// SceneFadeOutLoader.OnFadeStarted(화면 페이드 시간)을 구독하므로,
    /// ReturnToHanokLoader 처럼 SceneFadeOutLoader로 씬을 떠나면 별도 연결 없이 BGM이 함께 사라진다.
    /// (SceneFadeOutLoader의 preDelay 감상 구간 동안은 BGM이 그대로 유지된다.)
    /// 수동으로 끄고 싶으면 FadeOutAndStop()을 버튼/UnityEvent에 연결해도 된다.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    [DisallowMultipleComponent]
    public class SceneBGMFader : MonoBehaviour
    {
        [Header("── BGM 클립 ──")]
        [Tooltip("씬 진입 시 페이드인되어 루프 재생할 BGM.")]
        public AudioClip clip;

        [Header("── 볼륨 / 페이드 ──")]
        [Range(0f, 1f)]
        [Tooltip("페이드인이 도달할 목표 볼륨.")]
        public float targetVolume = 0.6f;
        [Tooltip("씬 진입 페이드인 시간(초).")]
        public float fadeInDuration = 2f;
        [Tooltip("씬 종료 페이드아웃 시간(초). SceneFadeOutLoader로 종료되면 그쪽 화면 페이드 시간에 자동으로 맞춰진다.")]
        public float fadeOutDuration = 1.5f;

        [Header("── 동작 ──")]
        [Tooltip("Start()에서 자동으로 재생+페이드인.")]
        public bool playOnStart = true;
        [Tooltip("루프 재생.")]
        public bool loop = true;

        private AudioSource _src;
        private Coroutine _fade;

        private void Awake()
        {
            _src = GetComponent<AudioSource>();
            _src.playOnAwake = false;
            _src.loop = loop;
            _src.spatialBlend = 0f;   // 2D — 리스너(카메라) 위치와 무관하게 일정한 볼륨으로 깔리는 BGM
            _src.volume = 0f;
            if (clip != null) _src.clip = clip;
        }

        private void OnEnable()  { SceneFadeOutLoader.OnFadeStarted += HandleSceneFadeStarted; }
        private void OnDisable() { SceneFadeOutLoader.OnFadeStarted -= HandleSceneFadeStarted; }

        private void Start()
        {
            if (playOnStart) PlayAndFadeIn();
        }

        // ───────────── Public API ─────────────

        /// <summary>BGM 재생 시작 + 페이드인.</summary>
        public void PlayAndFadeIn()
        {
            if (clip == null) { Debug.LogWarning("[SceneBGMFader] clip이 비어 있습니다.", this); return; }
            if (_src.clip != clip) _src.clip = clip;
            _src.loop = loop;
            if (!_src.isPlaying) { _src.volume = 0f; _src.Play(); }
            StartFade(FadeTo(targetVolume, fadeInDuration, stopAtEnd: false));
        }

        /// <summary>설정된 fadeOutDuration으로 페이드아웃 후 정지. (버튼/UnityEvent 수동 연결용)</summary>
        public void FadeOutAndStop() => FadeOutAndStop(fadeOutDuration);

        /// <summary>지정한 시간(초)으로 페이드아웃 후 정지.</summary>
        public void FadeOutAndStop(float dur)
        {
            if (!isActiveAndEnabled) return;
            StartFade(FadeTo(0f, dur, stopAtEnd: true));
        }

        // ───────────── Internal ─────────────

        // SceneFadeOutLoader가 화면 페이드(검정)를 시작하는 순간 호출됨.
        private void HandleSceneFadeStarted(float screenFadeDuration)
        {
            // 화면이 검게 변하는 시간에 맞춰 BGM도 같이 사라지게 — 값이 들어오면 그걸, 아니면 자체 설정값.
            float dur = screenFadeDuration > 0.0001f ? screenFadeDuration : fadeOutDuration;
            FadeOutAndStop(dur);
        }

        private void StartFade(IEnumerator routine)
        {
            if (_fade != null) StopCoroutine(_fade);   // 이전 페이드 중단 → 겹침 방지
            _fade = StartCoroutine(routine);
        }

        private IEnumerator FadeTo(float to, float dur, bool stopAtEnd)
        {
            float from = _src.volume;
            if (dur <= 0.0001f)
            {
                _src.volume = to;
            }
            else
            {
                float t = 0f;
                while (t < dur)
                {
                    t += Time.deltaTime;
                    _src.volume = Mathf.Lerp(from, to, t / dur);
                    yield return null;
                }
                _src.volume = to;
            }
            if (stopAtEnd) _src.Stop();
            _fade = null;
        }
    }
}
