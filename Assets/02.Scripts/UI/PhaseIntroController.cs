using System.Collections;
using UnityEngine;

namespace Hanok.UI
{
    /// <summary>
    /// 페이즈 진입 시 두 단계 UI를 순차로 표시한다:
    ///   1) PhaseIntroPanel — 화면 중앙 큰 안내 (페이드인 → hold → 페이드아웃)
    ///   2) InteractionGuidePanel — 좌상 가이드 박스 + 우상 액션 버튼 (페이즈 끝까지 유지)
    /// 페이즈가 바뀌면 가이드 패널은 자동 페이드아웃.
    /// </summary>
    [DisallowMultipleComponent]
    public class PhaseIntroController : MonoBehaviour
    {
        [Header("Panels")]
        [Tooltip("화면 중앙 큰 인트로 패널 (Figma 272:1209).")]
        public PhaseIntroPanel introPanel;
        [Tooltip("좌상 + 우상 인터랙션 가이드 (Figma 272:1265).")]
        public InteractionGuidePanel guidePanel;

        [Header("Data")]
        [Tooltip("페이즈별 텍스트 데이터.")]
        public PhaseIntroData data;

        [Header("Hands")]
        [Tooltip("인트로 타이틀이 떠 있는 동안 체험자 손을 숨길 컨트롤러(보통 Main Camera의 HandHideDuringCameraBlend). 비우면 씬에서 자동 탐색.")]
        public Hanok.Camera.HandHideDuringCameraBlend handHide;

        [Header("Timing")]
        [Tooltip("페이즈 진입 후 인트로 패널 표시까지 지연 (초). 카메라 전환과 겹치지 않게 살짝 늦춤.")]
        public float introShowDelay = 0.4f;
        [Tooltip("인트로 패널 페이드아웃 후 인터랙션 가이드를 띄우기까지 추가 대기 (초). 카메라가 작업 위치로 도착할 시간 확보.")]
        public float guideShowDelay = 0.3f;

        [Header("Post-intro reveal")]
        [Tooltip("인트로 타이틀이 끝난 뒤 페이드인할 페이즈별 UI (예: 목재 선택 캔버스). 컨트롤러 로직은 즉시 켜지되, 보이는 캔버스만 인트로 후에 노출한다. (에셋이 아닌 씬 컴포넌트라 씬 오브젝트 참조 가능)")]
        public PostIntroReveal[] postIntroReveals;

        [Header("Phase Suppress (씬별)")]
        [Tooltip("이 씬에서 인트로/가이드를 띄우지 않을 페이즈들. PhaseIntroData(공유 에셋)는 그대로 두고 씬마다 다르게 끌 때 사용. 예: 한옥씬에서 BorrowedScenery는 곧장 씬 전환만 하므로 인트로 생략.")]
        public ScenarioManager.ScenarioPhase[] suppressIntroPhases;

        [System.Serializable]
        public class PostIntroReveal
        {
            [Tooltip("이 페이즈일 때 적용.")]
            public ScenarioManager.ScenarioPhase phase;
            [Tooltip("인트로 동안 alpha 0으로 숨겼다가 인트로 후 페이드인할 CanvasGroup (예: MaterialSelect_Canvas).")]
            public CanvasGroup canvasGroup;
            [Tooltip("인트로 후 함께 SetActive(true)할 오브젝트 (선택).")]
            public GameObject[] alsoActivate;
            [Tooltip("페이드인 시간(초).")]
            public float fadeDuration = 0.4f;
            [Tooltip("ON이면 인트로 직후 자동 페이드인하지 않고, 외부에서 RevealCurrentPhaseGuideNow()를 호출할 때 비로소 등장한다. 예: 마루도리가 실제로 화면에 나타나는 순간 가이드를 함께 띄우기.")]
            public bool revealManually = false;
        }

        private Coroutine _sequence;
        private ScenarioManager.ScenarioPhase _currentDisplayPhase;

        /// <summary>
        /// 인트로 타이틀 시퀀스가 끝나(또는 인트로가 없어) 후속 UI를 노출하는 순간 발생.
        /// 차경 계절 그림/창틀 등장 같은 페이즈 연출 트리거에 사용. 인자는 끝난 페이즈.
        /// </summary>
        public static event System.Action<ScenarioManager.ScenarioPhase> OnIntroFinished;

        /// <summary>
        /// 인트로 타이틀(중앙 패널)이 떠 있는 동안 true. 각 페이즈 입력 컨트롤러가
        /// Update 맨 앞에서 이 값을 확인해, true면 손 모션 입력을 무시하면 된다.
        /// (인트로 동안 손을 시각적으로 숨기는 SetHandsHiddenForIntro와 동기화됨)
        /// </summary>
        public static bool IsIntroActive { get; private set; }

        private void OnEnable()
        {
            ScenarioManager.OnPhaseChanged += HandlePhaseChanged;
        }

        private void OnDisable()
        {
            ScenarioManager.OnPhaseChanged -= HandlePhaseChanged;
            IsIntroActive = false;
            // 비활성화 도중 인트로 숨김이 남아있지 않도록 복구 (이미 찾아둔 경우에만).
            if (handHide != null) handHide.SetIntroHide(false);
        }

        /// <summary>
        /// 인트로 타이틀 표시 동안 체험자 손을 숨기거나(true) 복구한다(false).
        /// 컨트롤러 참조가 비어 있으면 씬에서 1회 탐색해 캐시한다.
        /// 실제 복구 여부는 HandHideDuringCameraBlend가 ForceHide/카메라 블렌드와 합성해 결정한다.
        /// </summary>
        private void SetHandsHiddenForIntro(bool hidden)
        {
            IsIntroActive = hidden; // 입력 게이트 — 인트로 타이틀 동안 모션 입력 차단
            if (handHide == null) handHide = FindAnyObjectByType<Hanok.Camera.HandHideDuringCameraBlend>();
            if (handHide != null) handHide.SetIntroHide(hidden);
        }

        private void HandlePhaseChanged(ScenarioManager.ScenarioPhase phase)
        {
            // 이전 페이즈의 가이드는 즉시 페이드아웃
            if (guidePanel != null && guidePanel.gameObject.activeSelf) guidePanel.Hide();
            if (_sequence != null) StopCoroutine(_sequence);
            // 이전 페이즈의 인트로 카드가 남아있으면 즉시 숨김 (전환 중 카메라 따라 도는 잔상 방지)
            if (introPanel != null) introPanel.HideImmediate();

            // 진행 중이던 인트로가 중간에 끊겨 손이 숨겨진 채 남지 않도록 방어적으로 복구.
            // (새 페이즈가 인트로를 다시 띄우면 ShowSequence에서 곧바로 다시 숨김)
            SetHandsHiddenForIntro(false);

            // 이전 페이즈의 전용 오버레이(목재 캔버스, 기둥 가이드 등)를 모두 숨김. 현재 페이즈 것은 인트로 후 다시 노출.
            HideAllPostIntroReveals();

            // 이 씬에서 억제 대상 페이즈면 인트로/가이드 생략 (PhaseIntroData는 공유 에셋이라 씬별 제어는 여기서).
            if (suppressIntroPhases != null && System.Array.IndexOf(suppressIntroPhases, phase) >= 0) return;

            if (data == null) return;
            var entry = data.Find(phase);
            if (entry == null) return;

            _currentDisplayPhase = phase;
            _sequence = StartCoroutine(ShowSequence(entry));
        }

        private IEnumerator ShowSequence(PhaseIntroData.Entry entry)
        {
            // 1) 인트로 패널 — sprite 있으면 PNG로, 없으면 텍스트로
            bool hasIntroContent = entry.introSprite != null || !(string.IsNullOrWhiteSpace(entry.title) && string.IsNullOrWhiteSpace(entry.body));
            bool showIntro = !entry.skip && introPanel != null && hasIntroContent;
            if (showIntro)
            {
                if (introShowDelay > 0f) yield return new WaitForSeconds(introShowDelay);
                // 카메라 전환(Cinemachine 블렌드)이 끝날 때까지 대기 — PhaseUI_Canvas가 ScreenSpace-Camera라
                // 블렌드 도중 인트로 카드를 띄우면 카드가 카메라를 따라 회전하며 깜빡임(특히 차경처럼 긴 전환).
                yield return WaitForCameraSettle();
                SetHandsHiddenForIntro(true);   // 블렌드가 끝난 뒤, 타이틀이 뜨는 순간 체험자 손 숨김
                introPanel.Show(entry.title, entry.body, entry.introSprite, entry.introSpriteScale);

                float introTotal = introPanel.fadeInDuration + introPanel.holdDuration + introPanel.fadeOutDuration;
                yield return new WaitForSeconds(introTotal);
                SetHandsHiddenForIntro(false);  // 타이틀이 끝나는 순간 손 복구 (연출 ForceHide가 살아있으면 계속 숨김 유지)
            }
            else
            {
                yield return WaitForCameraSettle();
                if (entry.phase == ScenarioManager.ScenarioPhase.Roof)
                    yield return new WaitForSeconds(1.4f);
            }

            // 1.5) 인트로 후 후속 UI 노출 (예: 목재 선택 캔버스 페이드인)
            RevealPostIntro(entry.phase);

            // 인트로 타이틀이 끝나는 순간 — 페이즈 연출 트리거 (차경: 4계절 그림 + 창틀 등장)
            OnIntroFinished?.Invoke(entry.phase);

            // 2) 인터랙션 가이드 패널 — sprite 있으면 PNG로, 없으면 텍스트로
            bool hasGuideContent = entry.guideSprite != null || !string.IsNullOrWhiteSpace(entry.guideBody);
            bool showGuide = !entry.skipGuide && guidePanel != null && hasGuideContent;
            if (showGuide)
            {
                if (guideShowDelay > 0f) yield return new WaitForSeconds(guideShowDelay);
                string actionLabel = string.IsNullOrWhiteSpace(entry.guideActionLabel)
                    ? $"{entry.guideHeaderChip} 모션 설명"
                    : entry.guideActionLabel;
                guidePanel.Show(entry.title, entry.guideHeaderChip, entry.guideBody, actionLabel,
                                entry.guideSprite, entry.actionSprite, entry.guideBoxOffset, entry.guideTitleSprite,
                                !entry.hideGuideBox, entry.actionButtonOffset, entry.guideBoxBgSprite,
                                entry.actionBubbleSprite, entry.connectorSprite);
            }

            _sequence = null;
        }

        /// <summary>카메라 전환(Cinemachine 블렌드)이 끝날 때까지 대기. 블렌드가 없으면 즉시 반환.</summary>
        private IEnumerator WaitForCameraSettle()
        {
            yield return null;
            var brain = UnityEngine.Object.FindAnyObjectByType<Unity.Cinemachine.CinemachineBrain>();
            if (brain == null) yield break;
            float guard = 0f;
            while (brain.IsBlending && guard < 3f) { guard += Time.deltaTime; yield return null; }
            yield return null;
        }

        private PostIntroReveal FindReveal(ScenarioManager.ScenarioPhase phase)
        {
            if (postIntroReveals == null) return null;
            foreach (var r in postIntroReveals) if (r != null && r.phase == phase) return r;
            return null;
        }

        private void HidePostIntroReveal(ScenarioManager.ScenarioPhase phase)
        {
            var r = FindReveal(phase);
            if (r == null || r.canvasGroup == null) return;
            StartCoroutine(FadeOutCanvas(r.canvasGroup, r.fadeDuration));
        }

        private void HideAllPostIntroReveals()
        {
            if (postIntroReveals == null) return;
            foreach (var r in postIntroReveals)
            {
                if (r == null || r.canvasGroup == null) continue;
                StartCoroutine(FadeOutCanvas(r.canvasGroup, r.fadeDuration));
            }
        }

        private IEnumerator FadeOutCanvas(CanvasGroup cg, float dur)
        {
            if (cg == null) yield break;
            // 이미 안 보이면 코루틴 낭비 안 함 (시작 시 깜빡임 방지)
            if (cg.alpha <= 0.001f)
            {
                cg.alpha = 0f; cg.interactable = false; cg.blocksRaycasts = false;
                yield break;
            }
            cg.interactable = false;
            cg.blocksRaycasts = false;
            float t = 0f;
            float start = cg.alpha;
            float d = Mathf.Max(0.001f, dur);
            while (t < d)
            {
                t += Time.deltaTime;
                cg.alpha = Mathf.Lerp(start, 0f, t / d);
                yield return null;
            }
            cg.alpha = 0f;
        }

        private void RevealPostIntro(ScenarioManager.ScenarioPhase phase)
        {
            if (postIntroReveals == null) return;
            // 한 페이즈에 여러 reveal 항목이 있을 수 있음 (예: SumaksaeSelect → 가이드 패널 + 선택 캔버스).
            // 매칭되는 항목을 모두 페이드인한다.
            foreach (var r in postIntroReveals)
            {
                if (r == null || r.phase != phase) continue;
                if (r.revealManually) continue; // 외부 트리거(예: 마루도리 등장) 대기 — 여기선 자동으로 띄우지 않음
                if (r.alsoActivate != null)
                    foreach (var go in r.alsoActivate) if (go != null) go.SetActive(true);
                if (r.canvasGroup != null) StartCoroutine(FadeInCanvas(r.canvasGroup, r.fadeDuration));
            }
        }

        private IEnumerator FadeInCanvas(CanvasGroup cg, float dur)
        {
            float t = 0f;
            while (t < dur) { t += Time.deltaTime; cg.alpha = Mathf.Clamp01(dur <= 0f ? 1f : t / dur); yield return null; }
            cg.alpha = 1f;
            cg.interactable = true;
            cg.blocksRaycasts = true;
        }

        /// <summary>
        /// 외부(그림 스냅 등)에서 현재 페이즈의 후속 reveal UI(차경 창틀 가이드 등 canvasGroup)를 페이드아웃한다.
        /// alsoActivate(손 입력/고스트핸드)는 유지한다. 인자 없는 UnityEvent에 연결 가능.
        /// </summary>
        public void HideCurrentReveal()
        {
            HideReveal(_currentDisplayPhase);
        }

        /// <summary>지정 페이즈의 reveal canvasGroup을 페이드아웃.</summary>
        public void HideReveal(ScenarioManager.ScenarioPhase phase)
        {
            var r = FindReveal(phase);
            if (r != null && r.canvasGroup != null)
                StartCoroutine(FadeOutCanvas(r.canvasGroup, r.fadeDuration));
        }

        /// <summary>
        /// revealManually=ON인 현재 페이즈의 후속 UI(가이드 패널 등)를 지금 페이드인한다.
        /// 외부(예: MarudoriMiniGameController.onMarudoriAppeared)에서 부재가 실제 등장하는 순간 호출하면
        /// 가이드가 부재 등장과 함께 뜬다. 인자 없는 UnityEvent에 그대로 연결 가능.
        /// </summary>
        public void RevealCurrentPhaseGuideNow()
        {
            RevealPhaseGuideNow(_currentDisplayPhase);
        }

        /// <summary>지정 페이즈의 후속 UI(가이드 패널 등)를 지금 페이드인한다(revealManually 여부와 무관).</summary>
        public void RevealPhaseGuideNow(ScenarioManager.ScenarioPhase phase)
        {
            if (postIntroReveals == null) return;
            foreach (var r in postIntroReveals)
            {
                if (r == null || r.phase != phase) continue;
                if (r.alsoActivate != null)
                    foreach (var go in r.alsoActivate) if (go != null) go.SetActive(true);
                if (r.canvasGroup != null) StartCoroutine(FadeInCanvas(r.canvasGroup, r.fadeDuration));
            }
        }

#if UNITY_EDITOR
        [ContextMenu("Test Show Current Phase")]
        private void TestShow()
        {
            if (ScenarioManager.Instance != null)
                HandlePhaseChanged(ScenarioManager.Instance.CurrentPhase);
        }
#endif
    }
}
