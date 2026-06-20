using System.Collections;
using UnityEngine;
using UnityEngine.Video;
using Hanok.UI;

namespace Hanok.Interaction
{
    /// <summary>
    /// 망치 가이드 연출 오케스트레이터 (페이드 시퀀스). 기단/기둥 공용.
    /// 안내 버블(ActionButton / Hammer_wait / Hammer_swing)은 각자 CanvasGroup으로 페이드,
    /// 모션영상은 단일 영상 객체(해당 페이즈의 HandVideo)를 클립 교체로 재사용한다.
    ///
    /// 흐름:
    ///  1) base : ActionButton + 기본 모션영상 (MotionDemoVideo가 reveal 후 자동 재생, 트리거 전까지 반복)
    ///  2) 트리거(기단=tier≥triggerCount, 기둥=조절 횟수≥triggerCount) :
    ///        ActionButton + 기본영상 페이드아웃 → Hammer_wait + 망치소환영상 페이드인 → 1회 재생
    ///        (1회 재생 끝나거나 망치 등장하면) 페이드아웃
    ///  3) 망치 등장(HammerModeController.IsHammerMode) :
    ///        Hammer_swing + 망치질영상 페이드인 → 1회 재생 (또는 swingEnd 신호) → 같이 페이드아웃
    ///
    /// 트리거 소스 (둘 중 연결된 것 사용):
    ///  - 기단: FloorScaleController.onTierChanged
    ///  - 기둥: PillarPhaseController.onScaleAdjusted (stage2) + onScaleLocked (3타 확정 → swing 페이드아웃)
    /// </summary>
    [DisallowMultipleComponent]
    public class AdaptationHammerCue : MonoBehaviour
    {
        [Header("Source Controllers (연결된 것 사용)")]
        [Tooltip("기단: 이 컨트롤러의 onTierChanged로 stage2 트리거.")]
        public FloorScaleController floor;
        [Tooltip("기둥: 이 컨트롤러의 onScaleAdjusted로 stage2, onScaleLocked(3타 확정)로 swing 페이드아웃.")]
        public PillarPhaseController pillar;
        public HammerModeController hammerMode;
        [Tooltip("이 값 이상 도달 시 망치 소환 단계로 전환 (기단=tier, 기둥=조절 횟수).")]
        public int triggerCount = 2;

        [Header("모션영상 (단일 영상 객체 재사용)")]
        [Tooltip("기본 모션영상. 트리거 시 비활성화하고 클립을 교체해 망치 영상으로 재사용.")]
        public MotionDemoVideo videoMotion;
        [Tooltip("비워두면 videoMotion.player 사용.")]
        public VideoPlayer videoPlayer;
        [Tooltip("영상 페이드용 CanvasGroup. 비워두면 videoMotion.canvasGroup 사용.")]
        public CanvasGroup videoGroup;

        [Header("안내 버블 CanvasGroup")]
        [Tooltip("기본 안내(ActionButton)의 CanvasGroup.")]
        public CanvasGroup baseActionGroup;
        public CanvasGroup[] baseExtraGroups;
        [Tooltip("Hammer_wait(\"손을 펴고 기다리면…\")의 CanvasGroup.")]
        public CanvasGroup waitGroup;
        [Tooltip("Hammer_swing(\"망치를 세 번 휘둘러…\")의 CanvasGroup.")]
        public CanvasGroup swingGroup;

        [Header("망치 클립")]
        [Tooltip("망치 소환(기다리기) 영상 — Hammer_summon.")]
        public VideoClip summonClip;
        [Tooltip("망치질(스윙) 영상 — Hammer_swing.")]
        public VideoClip swingClip;

        [Header("타이밍")]
        public float fadeDuration = 0.4f;
        [Tooltip("단계 사이 짧은 간격(초).")]
        public float betweenHold = 0.1f;
        [Tooltip("망치가 손에 등장(onEnterHammerMode)한 뒤 '내려쳐 확정' 스윙 UI가 뜨기까지의 딜레이(초). " +
                 "망치가 손에 붙는 모습을 충분히 보여준 뒤 스윙 안내가 나오도록. 망치 날아오는 시간에 맞춰 조절.")]
        public float hammerAttachDelay = 1.0f;

        [Header("Base")]
        [Tooltip("Legacy serialized option. MotionDemoVideo.playCount is no longer overridden here.")]
        public bool loopBaseUntilTrigger = true;
        public bool blockSensorInputDuringCueVideos = true;

        [Header("Debug")]
        public bool logTransitions = false;
#if UNITY_EDITOR
        public bool editorDebugShortcuts = false;
        public bool editorDebugRequiresSelection = false;
#endif

        private bool _started;
        private bool _videoEnded;
        private bool _hammerAppeared;
        private bool _swingComplete;
        private bool _cueInputLockHeld;

#if UNITY_EDITOR
        private void Update()
        {
            if (!Application.isPlaying || !editorDebugShortcuts) return;

            bool startCue = false;
            bool hammerAppeared = false;
            bool swingComplete = false;
#if ENABLE_INPUT_SYSTEM
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard != null)
            {
                startCue = keyboard.f6Key.wasPressedThisFrame;
                hammerAppeared = keyboard.f7Key.wasPressedThisFrame;
                swingComplete = keyboard.f8Key.wasPressedThisFrame;
            }
#else
            startCue = Input.GetKeyDown(KeyCode.F6);
            hammerAppeared = Input.GetKeyDown(KeyCode.F7);
            swingComplete = Input.GetKeyDown(KeyCode.F8);
#endif
            if (startCue) DebugStartCue();
            if (hammerAppeared) DebugHammerAppeared();
            if (swingComplete) DebugSwingComplete();
        }

        private bool ShouldHandleEditorDebugShortcut()
        {
            var selected = UnityEditor.Selection.activeTransform;
            if (selected != null)
            {
                bool selectedThisCue = selected == transform || selected.IsChildOf(transform) || transform.IsChildOf(selected);
                if (selectedThisCue) return true;
            }

            if (!editorDebugRequiresSelection)
                return floor != null;

            return false;
        }

        [ContextMenu("Debug/Start hammer cue")]
        private void DebugStartCue()
        {
            if (!ShouldHandleEditorDebugShortcut()) return;
            if (!Application.isPlaying || _started) return;
            ResolveRefs();
            _started = true;
            StartCoroutine(Sequence());
        }

        [ContextMenu("Debug/Hammer appeared")]
        private void DebugHammerAppeared()
        {
            if (!Application.isPlaying) return;
            _hammerAppeared = true;
        }

        [ContextMenu("Debug/Swing complete")]
        private void DebugSwingComplete()
        {
            if (!Application.isPlaying) return;
            _swingComplete = true;
        }
#endif

        private void OnEnable()
        {
            ResolveRefs();
            _started = false;
            _videoEnded = false;
            _hammerAppeared = false;
            _swingComplete = false;

            // 재진입 대비: base 영상 컴포넌트 복구 + 트리거 전까지 반복
            if (videoMotion != null)
            {
                videoMotion.enabled = true;
            }

            // 망치 버블은 시작 시 숨김 (base만 보이게)
            SetGroupInstant(waitGroup, 0f, false);
            SetGroupInstant(swingGroup, 0f, false);

            if (floor != null)
            {
                floor.onTierChanged.RemoveListener(OnCountChanged);
                floor.onTierChanged.AddListener(OnCountChanged);
            }
            if (pillar != null)
            {
                pillar.onScaleAdjusted.RemoveListener(OnCountChanged);
                pillar.onScaleAdjusted.AddListener(OnCountChanged);
                pillar.onScaleLocked.RemoveListener(OnSwingComplete);
                pillar.onScaleLocked.AddListener(OnSwingComplete);
            }
            if (hammerMode != null)
            {
                hammerMode.onEnterHammerMode.RemoveListener(OnHammerAppear);
                hammerMode.onEnterHammerMode.AddListener(OnHammerAppear);
            }
            if (videoPlayer != null)
            {
                videoPlayer.loopPointReached -= OnVideoEnd;
                videoPlayer.loopPointReached += OnVideoEnd;
            }
        }

        private void OnDisable()
        {
            if (floor != null) floor.onTierChanged.RemoveListener(OnCountChanged);
            if (pillar != null)
            {
                pillar.onScaleAdjusted.RemoveListener(OnCountChanged);
                pillar.onScaleLocked.RemoveListener(OnSwingComplete);
            }
            if (hammerMode != null) hammerMode.onEnterHammerMode.RemoveListener(OnHammerAppear);
            if (videoPlayer != null) videoPlayer.loopPointReached -= OnVideoEnd;
            StopAllCoroutines();
            ReleaseCueInputLock();
        }

        private void ResolveRefs()
        {
            if (videoMotion != null)
            {
                if (videoPlayer == null)
                    videoPlayer = videoMotion.player != null ? videoMotion.player : videoMotion.GetComponent<VideoPlayer>();
                if (videoGroup == null)
                    videoGroup = videoMotion.canvasGroup != null ? videoMotion.canvasGroup : videoMotion.GetComponent<CanvasGroup>();
            }
        }

        private void OnCountChanged(int count)
        {
            if (_started || count < triggerCount) return;
            _started = true;
            if (logTransitions) Debug.Log($"[AdaptationHammerCue] count {count} 도달 → 망치 시퀀스 시작");
            StartCoroutine(Sequence());
        }

        private void OnHammerAppear() { _hammerAppeared = true; }
        private void OnSwingComplete() { _swingComplete = true; }
        private void OnVideoEnd(VideoPlayer vp) { _videoEnded = true; }

        private bool HammerOn => _hammerAppeared || (hammerMode != null && hammerMode.IsHammerMode);

        private IEnumerator Sequence()
        {
            // base 영상 컴포넌트 인계 (자동 재생/페이드 중단)
            if (videoMotion != null) videoMotion.enabled = false;

            // 1) base 페이드아웃 (기본 영상 + ActionButton)
            yield return Fade(BaseGroups(), 0f);
            if (betweenHold > 0f) yield return new WaitForSeconds(betweenHold);

            // 2) 망치 소환(기다리기) — Hammer_wait + 소환영상 1회 (망치 등장 시 조기 종료)
            if (logTransitions) Debug.Log("[AdaptationHammerCue] Stage 2 (망치 소환)");
            yield return PlayClipOnce(summonClip, waitGroup, () => HammerOn);

            // 3) 망치 등장 대기 (아직 안 떴으면) — 등장(onEnterHammerMode) 후 망치가 손에 '붙는' 모습을
            //    충분히 보여준 다음에 스윙 안내가 뜨도록 hammerAttachDelay만큼 대기.
            while (!HammerOn) yield return null;
            float attachWait = Mathf.Max(betweenHold, hammerAttachDelay);
            if (attachWait > 0f) yield return new WaitForSeconds(attachWait);

            // 4) 망치질 — Hammer_swing + 스윙영상 1회 (3타 확정 onScaleLocked 시 조기 종료) → 같이 페이드아웃
            if (logTransitions) Debug.Log("[AdaptationHammerCue] Stage 3 (망치질)");
            yield return PlayClipOnce(swingClip, swingGroup, () => _swingComplete);
        }

        /// <summary>클립을 1회 재생 — 영상+버블 페이드인 → (재생 종료 또는 extraBreak) → 페이드아웃.</summary>
        private CanvasGroup[] BaseGroups()
        {
            int extraCount = baseExtraGroups != null ? baseExtraGroups.Length : 0;
            var groups = new CanvasGroup[2 + extraCount];
            groups[0] = videoGroup;
            groups[1] = baseActionGroup;
            for (int i = 0; i < extraCount; i++)
                groups[2 + i] = baseExtraGroups[i];
            return groups;
        }

        private IEnumerator PlayClipOnce(VideoClip clip, CanvasGroup bubble, System.Func<bool> extraBreak)
        {
            if (blockSensorInputDuringCueVideos)
                AcquireCueInputLock();

            _videoEnded = false;
            if (videoPlayer != null)
            {
                videoPlayer.isLooping = false;
                if (clip != null) videoPlayer.clip = clip;
                videoPlayer.frame = 0;
                videoPlayer.Play();
            }

            // 영상 + 버블 페이드인
            yield return Fade(StageGroups(bubble), 1f);

            // 1회 재생 종료(또는 extraBreak) 대기
            while (!_videoEnded)
            {
                if (extraBreak != null && extraBreak()) break;
                yield return null;
            }

            // 영상 + 버블 페이드아웃
            yield return Fade(StageGroups(bubble), 0f);
            if (videoPlayer != null) videoPlayer.Stop();
            ReleaseCueInputLock();
        }

        private void AcquireCueInputLock()
        {
            if (_cueInputLockHeld) return;
            GuideInputGate.PushLock();
            _cueInputLockHeld = true;
        }

        private void ReleaseCueInputLock()
        {
            if (!_cueInputLockHeld) return;
            GuideInputGate.PopLock();
            _cueInputLockHeld = false;
        }

        private CanvasGroup[] StageGroups(CanvasGroup bubble)
        {
            int extraCount = baseExtraGroups != null ? baseExtraGroups.Length : 0;
            var groups = new CanvasGroup[2 + extraCount];
            groups[0] = videoGroup;
            groups[1] = bubble;
            for (int i = 0; i < extraCount; i++)
                groups[2 + i] = baseExtraGroups[i];
            return groups;
        }

        private IEnumerator Fade(CanvasGroup[] groups, float target)
        {
            float dur = Mathf.Max(0.0001f, fadeDuration);
            int n = groups.Length;
            var starts = new float[n];
            for (int i = 0; i < n; i++) starts[i] = groups[i] != null ? groups[i].alpha : target;

            float t = 0f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                for (int i = 0; i < n; i++)
                    if (groups[i] != null) groups[i].alpha = Mathf.Lerp(starts[i], target, u);
                yield return null;
            }
            bool on = target > 0.5f;
            for (int i = 0; i < n; i++)
                if (groups[i] != null) { groups[i].alpha = target; groups[i].interactable = on; groups[i].blocksRaycasts = on; }
        }

        private void SetGroupInstant(CanvasGroup g, float alpha, bool on)
        {
            if (g == null) return;
            g.alpha = alpha;
            g.interactable = on;
            g.blocksRaycasts = on;
        }
    }
}
