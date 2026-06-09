using System.Collections;
using UnityEngine;
using UnityEngine.Video;

namespace Hanok.UI
{
    /// <summary>
    /// 모션 데모 영상을 정해진 횟수만큼 반복 재생한 뒤 페이드아웃해서 사라지게 한다.
    /// 두 가지 트리거 모드:
    ///   - autoPlayOnReveal=true : 페이즈 진입 후 postIntroReveals가 CanvasGroup을 페이드인하면 자동 재생 (기단/기둥).
    ///   - autoPlayOnReveal=false: 외부에서 PlayDemo()를 호출할 때만 재생 (예: 마루도리가 실제로 흔들리기 시작할 때).
    /// 재생이 끝나면 자신 + hideWithVideo(액션버튼 등)를 같이 페이드아웃.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CanvasGroup))]
    public class MotionDemoVideo : MonoBehaviour
    {
        [Header("Refs")]
        public VideoPlayer player;
        public CanvasGroup canvasGroup;

        [Header("Settings")]
        [Tooltip("이 페이즈에 들어오면(또는 그 페이즈에서 PlayDemo 호출 시) 모션 데모 재생.")]
        public ScenarioManager.ScenarioPhase activePhase = ScenarioManager.ScenarioPhase.Adaptation;
        [Tooltip("반복 재생 횟수.")]
        public int playCount = 3;
        [Tooltip("재생 시작 시 페이드인 시간(초). (수동 모드 PlayDemo에서 사용)")]
        public float fadeInDuration = 0.4f;
        [Tooltip("마지막 재생 후 페이드아웃 시간(초).")]
        public float fadeOutDuration = 0.5f;
        [Tooltip("자동 모드 reveal 판정 alpha 임계값 (postIntroReveals가 0→1로 올릴 때).")]
        public float revealThreshold = 0.5f;
        [Tooltip("true=페이즈 진입 후 자동 재생(기단/기둥). false=외부에서 PlayDemo() 호출 시에만 재생(마루도리 흔들림 시작 등).")]
        public bool autoPlayOnReveal = true;
        [Tooltip("영상이 N회 재생 후 사라질 때 같이 페이드아웃할 추가 UI (예: 액션버튼 모션설명 버블). 각자 CanvasGroup 필요.")]
        public CanvasGroup[] hideWithVideo;

        private int _played;
        private bool _running;
        private Coroutine _watch;
        private Coroutine _fade;
        private Coroutine _endWatch;
        private bool _boundaryHandled;   // 이번 재생 사이클의 클립 끝을 이미 처리했는지 (이벤트/폴링 중복 방지).

        private void Reset()
        {
            canvasGroup = GetComponent<CanvasGroup>();
            player = GetComponent<VideoPlayer>();
        }

        private void Awake()
        {
            if (canvasGroup == null) canvasGroup = GetComponent<CanvasGroup>();
            if (player == null) player = GetComponent<VideoPlayer>();
            if (player != null)
            {
                player.isLooping = false;   // 카운트를 위해 루프는 스크립트가 직접
                player.playOnAwake = false;
                player.loopPointReached -= OnClipEnded;
                player.loopPointReached += OnClipEnded;
            }
        }

        private void OnEnable() { ScenarioManager.OnPhaseChanged += OnPhaseChanged; }
        private void OnDisable()
        {
            ScenarioManager.OnPhaseChanged -= OnPhaseChanged;
            StopAll();
        }

        private void OnPhaseChanged(ScenarioManager.ScenarioPhase phase)
        {
            // 어떤 페이즈로 바뀌든 진행 중인 재생/대기는 정리
            StopAll();
            if (phase == activePhase && autoPlayOnReveal)
                _watch = StartCoroutine(WaitRevealThenPlay());
            else if (!autoPlayOnReveal)
                HideNow(); // 수동 모드: 트리거(PlayDemo) 전 / 페이즈 밖에선 항상 숨김
        }

        /// <summary>외부 트리거(예: 마루도리 흔들림 시작)에서 호출 — 페이드인 후 N회 재생, 끝나면 페이드아웃.</summary>
        public void PlayDemo()
        {
            if (!isActiveAndEnabled) return;
            StopAll();
            _watch = StartCoroutine(FadeInThenPlay());
        }

        private IEnumerator WaitRevealThenPlay()
        {
            SetExtras(1f, true); // 새 사이클 시작: 같이 사라질 UI 다시 보이게 (페이즈 재진입 대비)
            // 인트로가 끝나고 postIntroReveals가 CanvasGroup alpha를 올릴 때까지 대기
            while (canvasGroup != null && canvasGroup.alpha < revealThreshold)
                yield return null;
            _watch = null;
            StartPlayback();
        }

        private IEnumerator FadeInThenPlay()
        {
            SetExtras(1f, true);
            float t = 0f;
            float start = canvasGroup != null ? canvasGroup.alpha : 1f;
            while (t < fadeInDuration)
            {
                t += Time.deltaTime;
                if (canvasGroup != null) canvasGroup.alpha = Mathf.Lerp(start, 1f, fadeInDuration <= 0f ? 1f : t / fadeInDuration);
                yield return null;
            }
            if (canvasGroup != null) { canvasGroup.alpha = 1f; canvasGroup.interactable = true; canvasGroup.blocksRaycasts = true; }
            _watch = null;
            StartPlayback();
        }

        private void StartPlayback()
        {
            _played = 0;
            _running = true;
            if (player != null)
            {
                _boundaryHandled = false;
                player.frame = 0;
                player.Play();
                // loopPointReached 이벤트가 일부 환경(RawImage 렌더 등)에서 누락돼 영상이 마지막
                // 프레임에 멈춘 채 안 사라지는 문제 보강 — 재생 위치로도 클립 끝을 감지한다.
                if (_endWatch != null) StopCoroutine(_endWatch);
                _endWatch = StartCoroutine(WatchPlaybackEnd());
            }
        }

        private void OnClipEnded(VideoPlayer vp)
        {
            if (!_running) return;
            HandleClipBoundary(vp);
        }

        /// <summary>클립 1회 종료 처리 — loopPointReached 이벤트와 재생위치 폴링 중 먼저 감지한 쪽이 호출.
        /// _boundaryHandled로 같은 사이클의 중복 처리를 막는다.</summary>
        private void HandleClipBoundary(VideoPlayer vp)
        {
            if (!_running || _boundaryHandled) return;
            _boundaryHandled = true;
            _played++;
            if (_played >= Mathf.Max(1, playCount))
            {
                _running = false;
                vp.Stop();
                if (_fade != null) StopCoroutine(_fade);
                _fade = StartCoroutine(FadeOutAndHide());
            }
            else
            {
                vp.frame = 0;
                vp.Play();
                _boundaryHandled = false;   // 다음 반복 사이클을 위해 해제.
            }
        }

        /// <summary>재생 위치를 감시해 loopPointReached가 누락돼도 클립 끝을 직접 감지한다.</summary>
        private IEnumerator WatchPlaybackEnd()
        {
            // 준비/길이 정보가 유효해질 때까지 대기.
            while (player != null && (!player.isPrepared || player.length <= 0.01))
                yield return null;

            while (_running && player != null)
            {
                // isPlaying은 클립 끝에서 false가 되며 마지막 프레임에 멈추므로 조건에서 제외 —
                // 재생위치(time)만으로 끝을 판정한다. (isPlaying을 넣었던 게 '1회 재생 후 안 사라짐' 버그였음)
                if (!_boundaryHandled && player.length > 0.01 && player.time >= player.length - 0.06)
                    HandleClipBoundary(player);
                yield return null;
            }
            _endWatch = null;
        }

        private IEnumerator FadeOutAndHide()
        {
            float t = 0f;
            float start = canvasGroup != null ? canvasGroup.alpha : 1f;
            while (t < fadeOutDuration)
            {
                t += Time.deltaTime;
                float a = Mathf.Lerp(start, 0f, fadeOutDuration <= 0f ? 1f : t / fadeOutDuration);
                if (canvasGroup != null) canvasGroup.alpha = a;
                SetExtrasAlpha(a);   // 연결된 UI(액션버튼 등)도 같이 페이드아웃
                yield return null;
            }
            if (canvasGroup != null) { canvasGroup.alpha = 0f; canvasGroup.interactable = false; canvasGroup.blocksRaycasts = false; }
            SetExtras(0f, false);
            _fade = null;
        }

        private void HideNow()
        {
            if (canvasGroup != null) { canvasGroup.alpha = 0f; canvasGroup.interactable = false; canvasGroup.blocksRaycasts = false; }
            SetExtras(0f, false);
        }

        private void SetExtras(float alpha, bool interactable)
        {
            if (hideWithVideo == null) return;
            foreach (var g in hideWithVideo)
            {
                if (g == null) continue;
                g.alpha = alpha;
                g.interactable = interactable;
                g.blocksRaycasts = interactable;
            }
        }

        private void SetExtrasAlpha(float alpha)
        {
            if (hideWithVideo == null) return;
            foreach (var g in hideWithVideo) if (g != null) g.alpha = alpha;
        }

        private void StopAll()
        {
            _running = false;
            if (_watch != null) { StopCoroutine(_watch); _watch = null; }
            if (_fade != null) { StopCoroutine(_fade); _fade = null; }
            if (_endWatch != null) { StopCoroutine(_endWatch); _endWatch = null; }
            if (player != null && player.isPlaying) player.Stop();
        }
    }
}
