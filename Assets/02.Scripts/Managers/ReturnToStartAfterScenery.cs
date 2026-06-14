using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Hanok.Managers
{
    /// <summary>
    /// 차경(借景) 연출이 끝나면 일정 시간 뒤 검정 페이드 후 "맨처음" 씬으로 복귀시킨다.
    /// (박물관 무인 루프: 차경 풍경 감상 → 다음 관람자를 위해 시작 씬으로 자동 회귀)
    ///
    /// 짝 개념: 들어올 때는 메인 씬의 SceneFadeOutLoader가 custom_season_pati를 로드.
    ///          나갈 때는 이 컴포넌트가 같은 페이드 방식으로 시작 씬을 로드.
    ///
    /// 트리거: BorrowedSceneryController.onComplete (풍경 reveal까지 전부 끝난 순간).
    /// 사용법: custom_season_pati 씬의 BorrowedSceneryManager(컨트롤러와 같은 GO)에 부착.
    ///         scenery 비워두면 런타임에 자동 검색.
    /// </summary>
    [DisallowMultipleComponent]
    public class ReturnToStartAfterScenery : MonoBehaviour
    {
        [Header("트리거")]
        [Tooltip("차경 연출 컨트롤러. 비워두면 런타임에 자동 검색. onComplete를 구독한다.")]
        public BorrowedSceneryController scenery;

        [Header("복귀 대상 / 타이밍")]
        [Tooltip("돌아갈 시작 씬 이름 (Build Settings에 등록·enabled 되어 있어야 함).")]
        public string targetSceneName = "Hanok_Scene_final";

        [Tooltip("풍경이 다 나타난 뒤(onComplete) 복귀를 시작하기까지의 감상 시간 (초).")]
        public float returnDelay = 10f;

        [Tooltip("onComplete 시 스스로 복귀할지. 엔딩 시퀀스(EndingSequenceController)가 복귀를 책임지면 false로 두고, 시퀀스 끝에서 ReturnNow()를 호출한다.")]
        public bool autoReturnOnComplete = true;

        [Header("페이드")]
        public float fadeDuration = 1.5f;
        public Color fadeColor = Color.black;
        [Tooltip("페이드 끝나고 씬 로드까지 추가 정지 시간.")]
        public float postFadeHold = 0.2f;
        [Tooltip("자동 생성 Canvas sort order. 다른 UI보다 위.")]
        public int autoCanvasSortOrder = 32760;

        bool _triggered;

        void OnEnable()
        {
            if (scenery == null) scenery = GetComponent<BorrowedSceneryController>();
            if (scenery == null) scenery = FindObjectOfType<BorrowedSceneryController>(true);
            if (scenery != null)
            {
                scenery.onComplete.RemoveListener(HandleComplete);
                scenery.onComplete.AddListener(HandleComplete);
            }
            else
            {
                Debug.LogWarning("[ReturnToStartAfterScenery] BorrowedSceneryController를 찾지 못했습니다. scenery 참조를 연결하세요.", this);
            }
        }

        void OnDisable()
        {
            if (scenery != null) scenery.onComplete.RemoveListener(HandleComplete);
        }

        void HandleComplete()
        {
            if (!autoReturnOnComplete) return;   // 엔딩 시퀀스가 복귀를 책임지는 경우
            if (_triggered) return;          // 중복 방지 (onComplete 재발화 대비)
            _triggered = true;
            StartCoroutine(ReturnRoutine());
        }

        /// <summary>지연 없이 즉시 복귀 (디버그/외부 트리거용).</summary>
        [ContextMenu("Debug: Return Now")]
        public void ReturnNow()
        {
            if (_triggered) return;
            _triggered = true;
            StartCoroutine(ReturnRoutine(0f));
        }

        IEnumerator ReturnRoutine() { yield return ReturnRoutine(returnDelay); }

        IEnumerator ReturnRoutine(float delay)
        {
            if (delay > 0f) yield return new WaitForSeconds(delay);

            Image fade = CreateFadeImage();
            Color start = fadeColor; start.a = 0f;
            Color end = fadeColor; end.a = 1f;
            fade.color = start;

            float t = 0f;
            while (t < fadeDuration)
            {
                t += Time.deltaTime;
                float u = fadeDuration > 0f ? Mathf.Clamp01(t / fadeDuration) : 1f;
                Color c = fadeColor; c.a = u;
                fade.color = c;
                yield return null;
            }
            fade.color = end;

            if (postFadeHold > 0f) yield return new WaitForSeconds(postFadeHold);

            // Leap SDK race condition 회피 — 씬 전환 직전 LeapProvider 들 disable
            // (비동기 콜백이 destroyed 객체 참조하는 MissingReferenceException 방지)
            DisableAllLeapProviders();

            if (!string.IsNullOrEmpty(targetSceneName))
                SceneManager.LoadScene(targetSceneName);
        }

        static void DisableAllLeapProviders()
        {
            var lpType = System.Type.GetType("Leap.LeapProvider, Ultraleap.Tracking.Core");
            if (lpType == null) return;
            var found = UnityEngine.Object.FindObjectsByType(lpType, FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var obj in found)
            {
                var beh = obj as Behaviour;
                if (beh != null) beh.enabled = false;
            }
        }

        Image CreateFadeImage()
        {
            var canvasGO = new GameObject("[ReturnFadeCanvas]");
            // 씬 전환 직전까지 살아있어야 하므로 부모 없이(루트) 생성 — 이 GO가 꺼져도 페이드 유지
            var canvas = canvasGO.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = autoCanvasSortOrder;
            canvasGO.AddComponent<CanvasScaler>();
            canvasGO.AddComponent<GraphicRaycaster>();

            var imgGO = new GameObject("[ReturnFadeImage]");
            imgGO.transform.SetParent(canvasGO.transform, false);
            var img = imgGO.AddComponent<Image>();
            var rt = img.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            img.raycastTarget = false;
            var c = fadeColor; c.a = 0f;
            img.color = c;
            return img;
        }
    }
}
