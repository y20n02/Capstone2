using System.Collections;
using Hanok.UI;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Hanok.Interaction
{
    /// <summary>
    /// 서까래(椽) 적층 페이즈.
    /// 흐름:
    ///  1) OnEnable → 서까래들을 위로 띄우고 비활성화 (Prepare)
    ///  2) 좌→우 스와이프 감지
    ///  3) 적층 애니메이션 재생 (168칸 순차 낙하)
    ///  4) 애니메이션 완료 → onRafterComplete 발사 + (옵션) ScenarioManager.AdvancePhase
    /// </summary>
    [DisallowMultipleComponent]
    public class RafterPhaseController : MonoBehaviour
    {
        [Header("── References ──")]
        [Tooltip("서까래 적층 애니메이터.")]
        public RafterStackAnimator stackAnimator;

        [Tooltip("좌→우 스와이프 감지기. 비워두면 자식에서 자동 탐색.")]
        public LeapHandSwipeDetector swipeDetector;

        [Tooltip("서까래 적층 완료 후 이어서 적층할 후속 애니메이터 (예: 추녀+처마 CheomaPhase의 AutoStackAnimator). 비워두면 스킵.")]
        public Hanok.AutoStackAnimator postRafterAnimator;

        [Tooltip("서까래 완료와 추녀+처마 적층 시작 사이 대기 (초).")]
        public float postRafterDelay = 0.6f;

        [Header("── Behavior ──")]
        [Tooltip("OnEnable 직후 자동으로 Prepare (서까래 위로 띄우기 + 비활성화).")]
        public bool prepareOnEnable = true;

        [Tooltip("스와이프 트리거 활성화 전 대기 시간 (페이즈 진입 직후 카메라 이동 등 고려).")]
        public float swipeEnableDelay = 0.5f;

        [Tooltip("애니메이션 완료 후 다음 페이즈 자동 진행.")]
        public bool autoAdvanceOnComplete = true;

        [Tooltip("AdvancePhase 호출 전 추가 대기 시간 (마지막 서까래 보고 음미할 시간).")]
        public float advanceDelay = 1.5f;

        [Header("── Sound ──")]
        [Tooltip("서까래가 스와이프 후 따라락 내려오기 시작할 때 재생할 효과음 AudioSource.")]
        public AudioSource rafterDropSound;
        [Tooltip("서까래 내려오는 효과음 클립.")]
        public AudioClip rafterDropClip;
        [Range(0f, 3f)]
        [Tooltip("서까래 효과음 볼륨(1 초과면 증폭).")]
        public float rafterDropVolume = 1.5f;

        [Header("Guide UI")]
        [Tooltip("Rafter guide panel fader. If empty, the controller searches for RafterGuidePanel.")]
        public GraphicGroupFader guideFader;

        [Tooltip("Show the rafter guide when this phase becomes ready.")]
        public bool showGuideOnEnable = true;

        [Tooltip("Extra delay before showing the rafter guide after this phase starts.")]
        public float guideShowDelay = 0.75f;

        [Tooltip("Hide the rafter guide once the swipe starts.")]
        public bool hideGuideOnSwipe = false;

        [Tooltip("Guide elements that stay hidden until the rafter swipe is detected, e.g. GuideBox and GuideConnector.")]
        public Transform[] revealGuideOnSwipeRoots;

        [Tooltip("Fade duration for the guide elements revealed after swipe.")]
        public float revealGuideOnSwipeDuration = 0.6f;

        [Header("── Events ──")]
        [Tooltip("스와이프 감지되어 적층 시작 직후.")]
        public UnityEvent onStackStarted;

        [Tooltip("적층 애니메이션 완료 직후.")]
        public UnityEvent onRafterComplete;

        // ── 내부 상태 ────────────────────────────────────────────────
        private enum Phase { Idle, WaitingForSwipe, Animating, Done }
        private Phase _phase = Phase.Idle;
        private Coroutine _enableSwipeRoutine;
        private Coroutine _showGuideRoutine;
        private Coroutine _revealGuideRoutine;
        private bool _guideShown;

        void Awake()
        {
            if (stackAnimator == null) stackAnimator = GetComponentInChildren<RafterStackAnimator>(true);
            if (swipeDetector == null) swipeDetector = GetComponentInChildren<LeapHandSwipeDetector>(true);
        }

        void OnEnable()
        {
            if (stackAnimator == null)
            {
                Debug.LogError("[RafterPhase] stackAnimator 미할당!");
                return;
            }
            if (swipeDetector == null)
            {
                Debug.LogError("[RafterPhase] swipeDetector 미할당!");
                return;
            }

            _phase = Phase.Idle;
            _guideShown = false;
            HideSwipeGuideElementsImmediate();

            // 1) 서까래 준비 (위로 띄우기 + 비활성화)
            if (prepareOnEnable)
            {
                stackAnimator.Prepare();
            }

            // 2) 애니메이션 완료 콜백 연결
            stackAnimator.OnStackAnimationComplete.RemoveListener(HandleAnimationComplete);
            stackAnimator.OnStackAnimationComplete.AddListener(HandleAnimationComplete);

            // 3) 스와이프 콜백 연결 (지연 후 활성화)
            swipeDetector.OnSwipeDetected.RemoveListener(HandleSwipe);
            swipeDetector.OnSwipeDetected.AddListener(HandleSwipe);
            swipeDetector.enabled = false;

            if (_enableSwipeRoutine != null) StopCoroutine(_enableSwipeRoutine);
            _enableSwipeRoutine = StartCoroutine(EnableSwipeAfterDelay());

            PhaseIntroController.OnIntroFinished -= HandleIntroFinished;
            PhaseIntroController.OnIntroFinished += HandleIntroFinished;

            if (showGuideOnEnable)
            {
                HideGuideImmediate();
                if (_showGuideRoutine != null) StopCoroutine(_showGuideRoutine);
                _showGuideRoutine = StartCoroutine(ShowGuideWhenReady());
            }
        }

        void OnDisable()
        {
            PhaseIntroController.OnIntroFinished -= HandleIntroFinished;

            if (stackAnimator != null)
                stackAnimator.OnStackAnimationComplete.RemoveListener(HandleAnimationComplete);
            if (swipeDetector != null)
            {
                swipeDetector.OnSwipeDetected.RemoveListener(HandleSwipe);
                swipeDetector.enabled = false;
            }
            if (_enableSwipeRoutine != null)
            {
                StopCoroutine(_enableSwipeRoutine);
                _enableSwipeRoutine = null;
            }
            if (_showGuideRoutine != null)
            {
                StopCoroutine(_showGuideRoutine);
                _showGuideRoutine = null;
            }
            if (_revealGuideRoutine != null)
            {
                StopCoroutine(_revealGuideRoutine);
                _revealGuideRoutine = null;
            }
            HideGuideImmediate();
            HideSwipeGuideElementsImmediate();
        }

        IEnumerator EnableSwipeAfterDelay()
        {
            if (swipeEnableDelay > 0f)
                yield return new WaitForSeconds(swipeEnableDelay);

            swipeDetector.enabled = true;
            _phase = Phase.WaitingForSwipe;
            Debug.Log("[RafterPhase] 스와이프 대기 중 — 손을 왼쪽 → 오른쪽으로 스와이프하세요.");
        }

        IEnumerator ShowGuideWhenReady()
        {
            if (guideShowDelay > 0f)
                yield return new WaitForSeconds(guideShowDelay);

            while (PhaseIntroController.IsIntroActive)
                yield return null;

            _showGuideRoutine = null;
            ShowGuide();
        }

        void HandleSwipe()
        {
            if (_phase != Phase.WaitingForSwipe) return;

            _phase = Phase.Animating;
            swipeDetector.enabled = false; // 중복 트리거 방지
            Debug.Log("[RafterPhase] 스와이프 감지 → 적층 시작");

            // 서까래가 따라락 내려오기 시작 — 효과음.
            if (rafterDropClip != null && rafterDropSound != null)
                rafterDropSound.PlayOneShot(rafterDropClip, rafterDropVolume);

            if (hideGuideOnSwipe)
                ResolveGuideFader()?.FadeOut();
            else
                FadeInSwipeGuideElements();

            onStackStarted?.Invoke();
            stackAnimator.PlayStackAnimation();
        }

        void HandleIntroFinished(ScenarioManager.ScenarioPhase phase)
        {
            if (phase == ScenarioManager.ScenarioPhase.Rafter && showGuideOnEnable)
                ShowGuide();
        }

        void ShowGuide()
        {
            if (_guideShown) return;

            GraphicGroupFader fader = ResolveGuideFader();
            if (fader == null)
            {
                Debug.LogWarning("[RafterPhase] RafterGuidePanel fader not found.");
                return;
            }

            fader.FadeIn();
            _guideShown = true;
        }

        void HideGuideImmediate()
        {
            GraphicGroupFader fader = ResolveGuideFader();
            if (fader == null) return;

            fader.SetAlpha(0f);
            _guideShown = false;
        }

        void HideSwipeGuideElementsImmediate()
        {
            SetSwipeGuideElementsAlpha(0f);
        }

        void FadeInSwipeGuideElements()
        {
            if (revealGuideOnSwipeRoots == null || revealGuideOnSwipeRoots.Length == 0) return;
            if (_revealGuideRoutine != null) StopCoroutine(_revealGuideRoutine);
            _revealGuideRoutine = StartCoroutine(FadeSwipeGuideElements(1f));
        }

        IEnumerator FadeSwipeGuideElements(float target)
        {
            System.Collections.Generic.List<Graphic> graphics = CollectSwipeGuideGraphics();
            System.Collections.Generic.List<CanvasGroup> groups = CollectSwipeGuideCanvasGroups();
            if (graphics.Count == 0 && groups.Count == 0)
            {
                _revealGuideRoutine = null;
                yield break;
            }

            SetSwipeGuideRootsActive(true);

            float[] graphicStarts = new float[graphics.Count];
            for (int i = 0; i < graphics.Count; i++)
                graphicStarts[i] = graphics[i] != null ? graphics[i].color.a : 0f;

            float[] groupStarts = new float[groups.Count];
            for (int i = 0; i < groups.Count; i++)
                groupStarts[i] = groups[i] != null ? groups[i].alpha : 0f;

            float elapsed = 0f;
            float duration = Mathf.Max(0.001f, revealGuideOnSwipeDuration);
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float k = Mathf.Clamp01(elapsed / duration);
                ApplySwipeGuideAlpha(graphics, graphicStarts, groups, groupStarts, target, k);
                yield return null;
            }

            SetSwipeGuideElementsAlpha(target);
            _revealGuideRoutine = null;
        }

        void SetSwipeGuideElementsAlpha(float alpha)
        {
            float target = Mathf.Clamp01(alpha);
            if (target > 0.001f) SetSwipeGuideRootsActive(true);

            System.Collections.Generic.List<Graphic> graphics = CollectSwipeGuideGraphics();
            System.Collections.Generic.List<CanvasGroup> groups = CollectSwipeGuideCanvasGroups();
            for (int i = 0; i < graphics.Count; i++)
            {
                Graphic graphic = graphics[i];
                if (graphic == null) continue;
                Color color = graphic.color;
                color.a = target;
                graphic.color = color;
            }

            for (int i = 0; i < groups.Count; i++)
            {
                CanvasGroup group = groups[i];
                if (group != null) group.alpha = target;
            }
        }

        void ApplySwipeGuideAlpha(System.Collections.Generic.List<Graphic> graphics, float[] graphicStarts,
            System.Collections.Generic.List<CanvasGroup> groups, float[] groupStarts, float target, float progress)
        {
            for (int i = 0; i < graphics.Count; i++)
            {
                Graphic graphic = graphics[i];
                if (graphic == null) continue;
                Color color = graphic.color;
                color.a = Mathf.Lerp(graphicStarts[i], target, progress);
                graphic.color = color;
            }

            for (int i = 0; i < groups.Count; i++)
            {
                CanvasGroup group = groups[i];
                if (group != null) group.alpha = Mathf.Lerp(groupStarts[i], target, progress);
            }
        }

        System.Collections.Generic.List<Graphic> CollectSwipeGuideGraphics()
        {
            var graphics = new System.Collections.Generic.List<Graphic>();
            if (revealGuideOnSwipeRoots == null) return graphics;

            foreach (Transform root in revealGuideOnSwipeRoots)
            {
                if (root == null) continue;
                graphics.AddRange(root.GetComponentsInChildren<Graphic>(true));
            }

            return graphics;
        }

        System.Collections.Generic.List<CanvasGroup> CollectSwipeGuideCanvasGroups()
        {
            var groups = new System.Collections.Generic.List<CanvasGroup>();
            if (revealGuideOnSwipeRoots == null) return groups;

            foreach (Transform root in revealGuideOnSwipeRoots)
            {
                if (root == null) continue;
                foreach (CanvasGroup group in root.GetComponentsInChildren<CanvasGroup>(true))
                {
                    if (group != null && !groups.Contains(group)) groups.Add(group);
                }
            }

            return groups;
        }

        void SetSwipeGuideRootsActive(bool active)
        {
            if (revealGuideOnSwipeRoots == null) return;
            foreach (Transform root in revealGuideOnSwipeRoots)
            {
                if (root != null) root.gameObject.SetActive(active);
            }
        }

        GraphicGroupFader ResolveGuideFader()
        {
            if (guideFader != null) return guideFader;

            GraphicGroupFader[] faders = FindObjectsByType<GraphicGroupFader>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (GraphicGroupFader fader in faders)
            {
                if (fader != null && fader.name == "RafterGuidePanel")
                {
                    guideFader = fader;
                    return guideFader;
                }
            }

            return null;
        }

        /// <summary>디버그용 — 립모션 없이 스와이프 강제 트리거.</summary>
        public void DebugForceSwipe()
        {
            if (_phase != Phase.WaitingForSwipe)
            {
                Debug.LogWarning($"[RafterPhase DEBUG] 현재 상태가 WaitingForSwipe가 아님 ({_phase}) — 무시");
                return;
            }
            Debug.Log("[RafterPhase DEBUG] 강제 스와이프 발화");
            HandleSwipe();
        }

        void HandleAnimationComplete()
        {
            if (_phase != Phase.Animating) return;

            _phase = Phase.Done;
            Debug.Log("[RafterPhase] 적층 애니메이션 완료");

            onRafterComplete?.Invoke();

            if (postRafterAnimator != null)
                StartCoroutine(PostRafterThenAdvance());
            else if (autoAdvanceOnComplete)
                StartCoroutine(AdvanceAfterDelay());
        }

        IEnumerator PostRafterThenAdvance()
        {
            if (postRafterDelay > 0f) yield return new WaitForSeconds(postRafterDelay);

            // 추녀+처마 적층 시작 + 완료 대기
            bool done = false;
            System.Action onDone = () => done = true;
            postRafterAnimator.OnStackComplete.AddListener(() => onDone());
            postRafterAnimator.PlayStackAnimation();
            Debug.Log("[RafterPhase] 추녀+처마 적층 시작");
            while (!done) yield return null;
            Debug.Log("[RafterPhase] 추녀+처마 적층 완료");

            if (autoAdvanceOnComplete) yield return AdvanceAfterDelay();
        }

        IEnumerator AdvanceAfterDelay()
        {
            yield return new WaitForSeconds(advanceDelay);
            if (ScenarioManager.Instance != null)
            {
                Debug.Log("[RafterPhase] ScenarioManager.AdvancePhase() 호출");
                ScenarioManager.Instance.AdvancePhase();
            }
            else
            {
                Debug.LogWarning("[RafterPhase] ScenarioManager.Instance 없음 — 자동 진행 스킵.");
            }
        }

#if UNITY_EDITOR
        [ContextMenu("Force Trigger Swipe (Test)")]
        private void ForceTriggerSwipe() => HandleSwipe();
#endif
    }
}
