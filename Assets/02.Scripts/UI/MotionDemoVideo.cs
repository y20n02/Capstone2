using System.Collections;
using System.Collections.Generic;
using Hanok.Interaction;
using UnityEngine;
using UnityEngine.Serialization;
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

        [Header("Delayed reveal")]
        [Tooltip("UI groups that appear after the demo video has become opaque.")]
        public CanvasGroup[] revealAfterVideoOpaque;
        [Range(0.5f, 1f)]
        public float revealOpaqueThreshold = 0.99f;
        public float revealAfterOpaqueDelay = 0f;
        public float revealAfterOpaqueFadeDuration = 0.25f;

        [Header("Reveal after hide")]
        [Tooltip("UI groups that appear after this video and its linked groups have faded out.")]
        public CanvasGroup[] revealAfterVideoHidden;
        public float revealAfterHiddenFadeDuration = 0.25f;

        [Header("Reveal at phase start")]
        [Tooltip("UI groups that appear as soon as this video's active phase begins, before the video delay finishes.")]
        public CanvasGroup[] revealAtPhaseStart;

        [Header("Input gate")]
        public bool blockSensorInputWhileVisible = true;
        public bool showBlackBackdropWhileVisible = true;
        public CanvasGroup blackBackdrop;
        [FormerlySerializedAs("hideHeaderChipsWhileVisible")]
        public bool hideGuideBoxesWhileVisible = true;
        [Tooltip("Optional floor controller whose Leap input is locked while this guide is looping.")]
        public FloorScaleController floorInputToGate;
        public bool gateFloorInputUntilLoopCount = false;
        [Min(0)] public int inputUnlockAfterCompletedLoops = 2;
        public bool loopUntilFloorTierChanged = false;
        [Min(1)] public int hideOnFloorTierAtLeast = 2;

        private int _played;
        private bool _running;
        private Coroutine _watch;
        private Coroutine _fade;
        private Coroutine _endWatch;
        private bool _playbackStartObserved;
        private float _lastBoundaryRealtime;
        private bool _boundaryHandled;   // 이번 재생 사이클의 클립 끝을 이미 처리했는지 (이벤트/폴링 중복 방지).
        private Coroutine _delayedReveal;
        private Coroutine _hiddenReveal;
        private bool _floorTierSubscribed;
        private bool _globalInputLockHeld;
        private bool _blackBackdropHeld;
        private readonly List<CanvasGroup> _hiddenGuideBoxes = new List<CanvasGroup>();
        private static CanvasGroup _sharedBlackBackdrop;
        private static int _sharedBlackBackdropUsers;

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
                player.isLooping = false;   // Enabled only while this guide is actively playing.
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
            SetDelayedReveal(0f, false);
            SetHiddenReveal(0f, false);
            SetPhaseStartReveal(0f, false);
        }

        private void OnPhaseChanged(ScenarioManager.ScenarioPhase phase)
        {
            // 어떤 페이즈로 바뀌든 진행 중인 재생/대기는 정리
            StopAll();
            SetDelayedReveal(0f, false);
            SetHiddenReveal(0f, false);
            SetPhaseStartReveal(phase == activePhase ? 1f : 0f, false);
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
            SetDelayedReveal(0f, false);
            SetHiddenReveal(0f, false);
            SetInputGate(ShouldLockInputAtStart());
            SetExtras(0f, false);

            while (canvasGroup != null && canvasGroup.alpha < revealThreshold)
                yield return null;

            AcquirePlaybackGuards();
            SetExtras(1f, true);
            StartDelayedReveal();
            _watch = null;
            StartPlayback();
        }

        private IEnumerator FadeInThenPlay()
        {
            SetDelayedReveal(0f, false);
            SetHiddenReveal(0f, false);
            SetInputGate(ShouldLockInputAtStart());
            AcquirePlaybackGuards();
            SetExtras(0f, false);
            float t = 0f;
            float start = canvasGroup != null ? canvasGroup.alpha : 1f;
            while (t < fadeInDuration)
            {
                t += Time.deltaTime;
                float a = Mathf.Lerp(start, 1f, fadeInDuration <= 0f ? 1f : t / fadeInDuration);
                if (canvasGroup != null) canvasGroup.alpha = a;
                SetExtrasAlpha(a);
                yield return null;
            }
            if (canvasGroup != null) { canvasGroup.alpha = 1f; canvasGroup.interactable = true; canvasGroup.blocksRaycasts = true; }
            SetExtras(1f, true);
            StartDelayedReveal();
            _watch = null;
            StartPlayback();
        }

        private void StartPlayback()
        {
            _played = 0;
            _running = true;
            AcquirePlaybackGuards();
            SetInputGate(ShouldLockInputAtStart());
            if (loopUntilFloorTierChanged)
                SubscribeFloorTierChanged();

            if (player != null)
            {
                _boundaryHandled = false;
                _playbackStartObserved = false;
                _lastBoundaryRealtime = -999f;
                player.Stop();
                player.isLooping = true;
                player.time = 0d;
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
            if (!_running || _boundaryHandled || !_playbackStartObserved) return;

            float minBoundaryInterval = 0.25f;
            if (vp != null && vp.length > 0.01d)
                minBoundaryInterval = Mathf.Min(0.75f, Mathf.Max(0.1f, (float)vp.length * 0.5f));
            if (Time.unscaledTime - _lastBoundaryRealtime < minBoundaryInterval) return;
            _lastBoundaryRealtime = Time.unscaledTime;

            _boundaryHandled = true;
            _played++;

            bool shouldHide = !loopUntilFloorTierChanged && _played >= Mathf.Max(1, playCount);
            bool shouldUnlockInput = gateFloorInputUntilLoopCount && _played >= Mathf.Max(0, inputUnlockAfterCompletedLoops);
            if (shouldUnlockInput && !shouldHide)
                SetInputGate(false);

            if (shouldHide)
            {
                BeginFadeOut();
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
                double time = player.time;
                double length = player.length;
                double endWindow = length > 0.01d ? Mathf.Min(0.08f, Mathf.Max(0.02f, (float)length * 0.1f)) : 0.06d;
                double restartWindow = length > 0.01d ? Mathf.Min(0.25f, Mathf.Max(0.05f, (float)length * 0.2f)) : 0.1d;

                if (!_playbackStartObserved)
                {
                    if (player.isPlaying && length > 0.01d && time < length - endWindow)
                        _playbackStartObserved = true;
                    yield return null;
                    continue;
                }

                if (_boundaryHandled && player.isPlaying && time > restartWindow && time < length - endWindow)
                    _boundaryHandled = false;

                // isPlaying은 클립 끝에서 false가 되며 마지막 프레임에 멈추므로 조건에서 제외 —
                // 재생위치(time)만으로 끝을 판정한다. (isPlaying을 넣었던 게 '1회 재생 후 안 사라짐' 버그였음)
                if (!_boundaryHandled && length > 0.01 && time >= length - endWindow)
                    HandleClipBoundary(player);
                yield return null;
            }
            _endWatch = null;
        }

        private IEnumerator FadeOutAndHide()
        {
            UnsubscribeFloorTierChanged();

            float t = 0f;
            float start = canvasGroup != null ? canvasGroup.alpha : 1f;
            while (t < fadeOutDuration)
            {
                t += Time.deltaTime;
                float a = Mathf.Lerp(start, 0f, fadeOutDuration <= 0f ? 1f : t / fadeOutDuration);
                if (canvasGroup != null) canvasGroup.alpha = a;
                SetExtrasAlpha(a);
                yield return null;
            }
            if (canvasGroup != null) { canvasGroup.alpha = 0f; canvasGroup.interactable = false; canvasGroup.blocksRaycasts = false; }
            SetExtras(0f, false);
            SetInputGate(false);
            ReleasePlaybackGuards(revealHiddenGuideBoxes: true);
            _fade = null;
            StartHiddenReveal();
        }

        private void HideNow()
        {
            if (canvasGroup != null) { canvasGroup.alpha = 0f; canvasGroup.interactable = false; canvasGroup.blocksRaycasts = false; }
            SetExtras(0f, false);
            SetDelayedReveal(0f, false);
            SetHiddenReveal(0f, false);
            SetInputGate(false);
            ReleasePlaybackGuards(revealHiddenGuideBoxes: false);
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

        private void StartDelayedReveal()
        {
            if (revealAfterVideoOpaque == null || revealAfterVideoOpaque.Length == 0) return;
            if (_delayedReveal != null) StopCoroutine(_delayedReveal);
            _delayedReveal = StartCoroutine(DelayedRevealRoutine());
        }

        private IEnumerator DelayedRevealRoutine()
        {
            float threshold = Mathf.Clamp01(revealOpaqueThreshold);
            while (canvasGroup != null && canvasGroup.alpha < threshold)
                yield return null;

            if (revealAfterOpaqueDelay > 0f)
                yield return new WaitForSeconds(revealAfterOpaqueDelay);

            float t = 0f;
            float dur = Mathf.Max(0.0001f, revealAfterOpaqueFadeDuration);
            var starts = new float[revealAfterVideoOpaque.Length];
            for (int i = 0; i < revealAfterVideoOpaque.Length; i++)
                starts[i] = revealAfterVideoOpaque[i] != null ? revealAfterVideoOpaque[i].alpha : 1f;

            while (t < dur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                for (int i = 0; i < revealAfterVideoOpaque.Length; i++)
                {
                    var g = revealAfterVideoOpaque[i];
                    if (g == null) continue;
                    g.alpha = Mathf.Lerp(starts[i], 1f, u);
                }
                yield return null;
            }

            SetDelayedReveal(1f, false);
            _delayedReveal = null;
        }

        private void SetDelayedReveal(float alpha, bool interactable)
        {
            if (revealAfterVideoOpaque == null) return;
            foreach (var g in revealAfterVideoOpaque)
            {
                if (g == null) continue;
                g.alpha = alpha;
                g.interactable = interactable;
                g.blocksRaycasts = interactable;
            }
        }

        private void StartHiddenReveal()
        {
            if ((revealAfterVideoHidden == null || revealAfterVideoHidden.Length == 0) && _hiddenGuideBoxes.Count == 0) return;
            if (_hiddenReveal != null) StopCoroutine(_hiddenReveal);
            _hiddenReveal = StartCoroutine(HiddenRevealRoutine());
        }

        private IEnumerator HiddenRevealRoutine()
        {
            var targets = BuildHiddenRevealTargets();
            if (targets.Count == 0)
            {
                _hiddenReveal = null;
                yield break;
            }

            float t = 0f;
            float dur = Mathf.Max(0.0001f, revealAfterHiddenFadeDuration);
            var starts = new float[targets.Count];
            for (int i = 0; i < targets.Count; i++)
                starts[i] = targets[i] != null ? targets[i].alpha : 1f;

            while (t < dur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                for (int i = 0; i < targets.Count; i++)
                {
                    var g = targets[i];
                    if (g == null) continue;
                    g.alpha = Mathf.Lerp(starts[i], 1f, u);
                }
                yield return null;
            }

            for (int i = 0; i < targets.Count; i++)
            {
                var g = targets[i];
                if (g == null) continue;
                g.alpha = 1f;
                g.interactable = false;
                g.blocksRaycasts = false;
            }
            _hiddenGuideBoxes.Clear();
            _hiddenReveal = null;
        }

        private void SetHiddenReveal(float alpha, bool interactable)
        {
            if (revealAfterVideoHidden == null) return;
            foreach (var g in revealAfterVideoHidden)
            {
                if (g == null) continue;
                g.alpha = alpha;
                g.interactable = interactable;
                g.blocksRaycasts = interactable;
            }
        }

        private void SetPhaseStartReveal(float alpha, bool interactable)
        {
            if (revealAtPhaseStart == null) return;
            foreach (var g in revealAtPhaseStart)
            {
                if (g == null) continue;
                g.alpha = alpha;
                g.interactable = interactable;
                g.blocksRaycasts = interactable;
            }
        }

        private bool ShouldLockInputAtStart()
        {
            return gateFloorInputUntilLoopCount && inputUnlockAfterCompletedLoops > 0;
        }

        private void AcquirePlaybackGuards()
        {
            if (blockSensorInputWhileVisible && !_globalInputLockHeld)
            {
                GuideInputGate.PushLock();
                _globalInputLockHeld = true;
            }

            ShowBlackBackdrop();
            HideRuntimeGuideBoxes();
        }

        private void ReleasePlaybackGuards(bool revealHiddenGuideBoxes)
        {
            if (_globalInputLockHeld)
            {
                GuideInputGate.PopLock();
                _globalInputLockHeld = false;
            }
            HideBlackBackdrop();
            if (!revealHiddenGuideBoxes)
                _hiddenGuideBoxes.Clear();
        }

        private void ShowBlackBackdrop()
        {
            if (!showBlackBackdropWhileVisible || _blackBackdropHeld) return;

            CanvasGroup backdrop = ResolveBlackBackdrop();
            if (backdrop == null) return;

            _sharedBlackBackdropUsers++;
            _blackBackdropHeld = true;
            backdrop.gameObject.SetActive(true);
            backdrop.transform.SetAsFirstSibling();
            backdrop.alpha = 1f;
            backdrop.interactable = false;
            backdrop.blocksRaycasts = false;
        }

        private void HideBlackBackdrop()
        {
            if (!_blackBackdropHeld) return;

            _blackBackdropHeld = false;
            if (_sharedBlackBackdropUsers > 0)
                _sharedBlackBackdropUsers--;

            if (_sharedBlackBackdrop != null && _sharedBlackBackdropUsers <= 0)
            {
                _sharedBlackBackdrop.alpha = 0f;
                _sharedBlackBackdrop.interactable = false;
                _sharedBlackBackdrop.blocksRaycasts = false;
            }
        }

        private CanvasGroup ResolveBlackBackdrop()
        {
            if (blackBackdrop != null)
            {
                _sharedBlackBackdrop = blackBackdrop;
                return _sharedBlackBackdrop;
            }
            if (_sharedBlackBackdrop != null) return _sharedBlackBackdrop;

            Canvas canvas = GetComponentInParent<Canvas>();
            if (canvas == null) canvas = FindAnyObjectByType<Canvas>();
            if (canvas == null) return null;

            foreach (var t in canvas.transform.GetComponentsInChildren<Transform>(true))
            {
                if (t == null || t.name != "BLACK") continue;
                blackBackdrop = t.GetComponent<CanvasGroup>();
                if (blackBackdrop == null)
                    blackBackdrop = t.gameObject.AddComponent<CanvasGroup>();
                _sharedBlackBackdrop = blackBackdrop;
                return _sharedBlackBackdrop;
            }

            return null;
        }

        private void HideRuntimeGuideBoxes()
        {
            if (!hideGuideBoxesWhileVisible || _hiddenGuideBoxes.Count > 0) return;

            Canvas canvas = GetComponentInParent<Canvas>();
            Transform searchRoot = canvas != null ? canvas.transform : transform.root;
            if (searchRoot == null) return;

            foreach (var t in searchRoot.GetComponentsInChildren<Transform>(true))
            {
                if (!IsRuntimeGuideBoxTarget(t)) continue;
                CanvasGroup group = t.GetComponent<CanvasGroup>();
                bool wasVisible = IsCanvasGroupChainVisible(t);
                if (group == null) group = t.gameObject.AddComponent<CanvasGroup>();
                group.alpha = 0f;
                group.interactable = false;
                group.blocksRaycasts = false;
                if (wasVisible)
                    _hiddenGuideBoxes.Add(group);
            }
        }

        private bool IsRuntimeGuideBoxTarget(Transform target)
        {
            if (target == null || !target.gameObject.activeInHierarchy) return false;
            // 가이드 영상 재생 중에는 말풍선(...GuideBox)뿐 아니라 페이즈 타이틀 헤더
            // 배경(TitleBackground)도 같이 숨긴다(배경이 어두워질 때 같이 떠 보이는 문제 방지).
            // 영상이 끝나면 _hiddenGuideBoxes 경로로 다시 복원된다.
            if (!target.name.EndsWith("GuideBox") && target.name != "TitleBackground") return false;
            if (target == transform || transform.IsChildOf(target)) return false;
            return true;
        }

        private bool IsCanvasGroupChainVisible(Transform target)
        {
            const float visibleThreshold = 0.001f;
            for (Transform current = target; current != null; current = current.parent)
            {
                var groups = current.GetComponents<CanvasGroup>();
                for (int i = 0; i < groups.Length; i++)
                {
                    var group = groups[i];
                    if (group != null && group.enabled && group.alpha <= visibleThreshold)
                        return false;
                }
            }

            return true;
        }

        private List<CanvasGroup> BuildHiddenRevealTargets()
        {
            var targets = new List<CanvasGroup>();
            if (revealAfterVideoHidden != null)
            {
                foreach (var group in revealAfterVideoHidden)
                    if (group != null && !targets.Contains(group))
                        targets.Add(group);
            }
            foreach (var group in _hiddenGuideBoxes)
                if (group != null && !targets.Contains(group))
                    targets.Add(group);
            return targets;
        }

        private void BeginFadeOut()
        {
            if (!_running && _fade != null) return;

            _running = false;
            if (player != null)
            {
                player.isLooping = false;
                player.Stop();
            }
            if (_fade != null) StopCoroutine(_fade);
            _fade = StartCoroutine(FadeOutAndHide());
        }

        private void ResolveFloorInputGate()
        {
            if (floorInputToGate == null && (gateFloorInputUntilLoopCount || loopUntilFloorTierChanged))
                floorInputToGate = FindAnyObjectByType<FloorScaleController>();
        }

        private void SetInputGate(bool locked)
        {
            ResolveFloorInputGate();
            if (floorInputToGate == null) return;
            floorInputToGate.SetInputLockedByGuide(locked);
        }

        private void SubscribeFloorTierChanged()
        {
            ResolveFloorInputGate();
            if (floorInputToGate == null || _floorTierSubscribed || floorInputToGate.onTierChanged == null) return;
            floorInputToGate.onTierChanged.AddListener(OnFloorTierChanged);
            _floorTierSubscribed = true;
        }

        private void UnsubscribeFloorTierChanged()
        {
            if (!_floorTierSubscribed || floorInputToGate == null || floorInputToGate.onTierChanged == null) return;
            floorInputToGate.onTierChanged.RemoveListener(OnFloorTierChanged);
            _floorTierSubscribed = false;
        }

        private void OnFloorTierChanged(int tier)
        {
            if (!loopUntilFloorTierChanged || !_running) return;
            if (_played < Mathf.Max(0, inputUnlockAfterCompletedLoops)) return;
            if (tier < Mathf.Max(1, hideOnFloorTierAtLeast)) return;
            BeginFadeOut();
        }

        private void StopAll()
        {
            _running = false;
            if (_watch != null) { StopCoroutine(_watch); _watch = null; }
            if (_fade != null) { StopCoroutine(_fade); _fade = null; }
            if (_endWatch != null) { StopCoroutine(_endWatch); _endWatch = null; }
            if (_delayedReveal != null) { StopCoroutine(_delayedReveal); _delayedReveal = null; }
            if (_hiddenReveal != null) { StopCoroutine(_hiddenReveal); _hiddenReveal = null; }
            UnsubscribeFloorTierChanged();
            SetInputGate(false);
            SetExtras(0f, false);
            ReleasePlaybackGuards(revealHiddenGuideBoxes: false);
            if (player != null)
            {
                player.isLooping = false;
                if (player.isPlaying) player.Stop();
            }
        }
    }
}
