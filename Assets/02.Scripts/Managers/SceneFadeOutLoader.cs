using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Hanok.Managers
{
    /// <summary>
    /// OnEnable 시 검정 풀스크린으로 알파 0→1 페이드아웃 → 끝나면 LoadScene.
    /// fadeImage 비워두면 런타임에 자동으로 Canvas+Image 생성.
    /// </summary>
    [DisallowMultipleComponent]
    public class SceneFadeOutLoader : MonoBehaviour
    {
        [Header("Target")]
        [Tooltip("로드할 씬 이름. Build Settings 에 등록되어 있어야 함.")]
        public string targetSceneName = "custom";

        [Header("Timing")]
        [Tooltip("페이드 시작 전 대기(초). 차경 풍경을 잠시 감상시키는 등의 용도. 0이면 즉시 페이드.")]
        public float preDelay = 0f;

        [Header("Fade")]
        public float fadeDuration = 1.5f;
        public Color fadeColor = Color.black;
        [Tooltip("페이드 끝나고 씬 로드까지 추가 정지 시간.")]
        public float postFadeHold = 0.2f;

        [Header("UI (비워두면 자동 생성)")]
        public Image fadeImage;
        public Canvas fadeCanvas;

        [Tooltip("자동 생성 시 sort order. 다른 UI 보다 위에 있어야 함.")]
        public int autoCanvasSortOrder = 32760;

        /// <summary>
        /// 씬을 떠나며 화면 페이드(검정)가 "시작되는 순간" 발생. 인자는 화면 페이드 시간(초).
        /// 차경 BGM(SceneBGMFader) 등이 이 신호를 받아 화면과 동기화해 페이드아웃한다.
        /// preDelay(감상 구간) 동안은 아직 발생하지 않으므로 그 사이 BGM은 유지된다.
        /// </summary>
        public static event System.Action<float> OnFadeStarted;

        void OnEnable() { StartCoroutine(FadeAndLoad()); }

        IEnumerator FadeAndLoad()
        {
            EnsureFadeImage();

            if (preDelay > 0f) yield return new WaitForSeconds(preDelay); // 감상 등 대기 (페이드 이미지는 alpha 0이라 투명)

            // 화면 페이드(검정) 시작을 외부에 알림 — 차경 BGM 등이 화면과 동기화해 페이드아웃하도록.
            OnFadeStarted?.Invoke(fadeDuration);

            // alpha 0 → 1
            Color start = fadeColor; start.a = 0f;
            Color end   = fadeColor; end.a = 1f;
            fadeImage.color = start;

            float t = 0f;
            while (t < fadeDuration)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / fadeDuration);
                Color c = fadeColor; c.a = u;
                fadeImage.color = c;
                yield return null;
            }
            fadeImage.color = end;

            if (postFadeHold > 0f) yield return new WaitForSeconds(postFadeHold);

            // Leap SDK race condition 회피 — 씬 전환 직전 LeapProvider 들 disable
            // (비동기 콜백이 destroyed 객체 참조하는 MissingReferenceException 방지)
            DisableAllLeapProviders();

            if (!string.IsNullOrEmpty(targetSceneName))
                SceneManager.LoadScene(targetSceneName);
        }

        static void DisableAllLeapProviders()
        {
            // Leap.LeapProvider 가 베이스 클래스 — ServiceProvider/PhysicalHandsManager 등 다 잡힘
            var lpType = System.Type.GetType("Leap.LeapProvider, Ultraleap.Tracking.Core");
            if (lpType == null) return;
            var found = UnityEngine.Object.FindObjectsByType(lpType, FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var obj in found)
            {
                var beh = obj as Behaviour;
                if (beh != null) beh.enabled = false;
            }
        }

        void EnsureFadeImage()
        {
            if (fadeImage != null) return;

            // Canvas
            if (fadeCanvas == null)
            {
                var go = new GameObject("[FadeCanvas]");
                go.transform.SetParent(transform, false);
                fadeCanvas = go.AddComponent<Canvas>();
                fadeCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
                fadeCanvas.sortingOrder = autoCanvasSortOrder;
                go.AddComponent<CanvasScaler>();
                go.AddComponent<GraphicRaycaster>();
            }

            // Image
            var imgGO = new GameObject("[FadeImage]");
            imgGO.transform.SetParent(fadeCanvas.transform, false);
            fadeImage = imgGO.AddComponent<Image>();
            var rt = fadeImage.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            fadeImage.raycastTarget = false;
            var c = fadeColor; c.a = 0f;
            fadeImage.color = c;
        }
    }
}
