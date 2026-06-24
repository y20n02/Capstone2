using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace Hanok.Managers
{
    /// <summary>
    /// 엔딩 흐름: 차경(借景) 연출 종료 → 엔딩 영상 재생 → 마지막 프레임 freeze(책) →
    /// 그 위에 립모션 먹 사인(OkamiHandSignDriver) → 완료되면 시작 씬으로 복귀.
    ///
    /// 트리거: BorrowedSceneryController.onComplete (기존 ReturnToStartAfterScenery 와 같은 신호).
    /// 복귀:   기존 ReturnToStartAfterScenery.ReturnNow() 재사용(검정 페이드 + Leap provider 정리 + 씬 로드).
    ///         (그래서 ReturnToStartAfterScenery.autoReturnOnComplete = false 로 두어 자동복귀를 끈다.)
    ///
    /// 부착: BorrowedSceneryManager(차경 컨트롤러와 같은 GO) 권장.
    /// </summary>
    [DisallowMultipleComponent]
    public class EndingSequenceController : MonoBehaviour
    {
        public static event System.Action OnEndingVideoStarted;

        [Header("트리거")]
        [Tooltip("차경 연출 컨트롤러. 비우면 자동검색.")]
        public BorrowedSceneryController scenery;
        [Tooltip("풍경 reveal 완료(onComplete) 후 엔딩 영상으로 넘어가기 전 감상 시간(초). 차경을 충분히 본 뒤 엔딩으로.")]
        public float appreciateDelay = 8f;

        [Header("엔딩 영상")]
        [Tooltip("영상 책 레이어 루트(전용 엔딩 카메라 + 영상 Quad). 시퀀스 시작 시 활성.")]
        public GameObject videoLayer;
        public VideoPlayer endingVideo;
        [Tooltip("영상을 비출 월드 Quad의 Renderer (잉크보다 뒤). 머티리얼 메인텍스처에 영상 RT를 꽂는다.")]
        public Renderer videoSurface;
        [Tooltip("(대안) UI RawImage 표시. videoSurface 또는 이것 중 하나만 쓰면 됨.")]
        public RawImage videoDisplay;
        [Tooltip("영상 페이드인용 (선택).")]
        public CanvasGroup videoGroup;
        [Tooltip("임시 placeholder 클립. 나중에 진짜 엔딩 영상으로 교체만 하면 됨. (endingVideo.clip 에 이미 있으면 비워도 됨)")]
        public VideoClip videoClip;
        public float videoFadeIn = 0.6f;
        [Tooltip("클립이 아예 없을 때 빈 화면 대기(초) — placeholder 테스트용.")]
        public float emptyVideoHold = 2f;
        [Tooltip("Ending video horizontal correction. Keep on when seasonal videos appear mirrored.")]
        public bool flipVideoHorizontal = true;

        [Header("사인")]
        [Tooltip("OkamiBrush 리그 + 그리기 부모. 평소엔 비활성, 영상 끝나면 켠다.")]
        public GameObject signLayer;
        [Tooltip("서명용 밝은 종이(한지) 면. 어두운 먹이 보이도록 잉크 뒤에 깐다. 진짜 영상 책에 직접 서명할 거면 비워두거나 꺼도 됨.")]
        public GameObject signSurface;
        public Hanok.Interaction.OkamiHandSignDriver signDriver;
        [Tooltip("영상 freeze 후 사인 시작까지 텀(초).")]
        public float signStartDelay = 0.4f;

        [Header("Sign Guide UI")]
        [Tooltip("Fade-in guide image shown while signing is available.")]
        public CanvasGroup signGuideGroup;
        public GameObject signGuideWorldRoot;
        public Renderer signGuideWorldRenderer;
        public float signGuideFadeIn = 0.5f;
        public float signGuideFadeOut = 0.25f;

        [Header("복귀")]
        [Tooltip("비우면 자동검색. 시퀀스 끝에서 ReturnNow() 호출.")]
        public ReturnToStartAfterScenery returnHelper;
        [Tooltip("사인 완료 후 복귀 시작까지 여운(초).")]
        public float afterSignHold = 1.2f;

        [Header("Ending BGM")]
        [Tooltip("Scene BGM fader to fade out when the signing finishes. If empty, it is found automatically.")]
        public SceneBGMFader endingBgm;
        public bool fadeOutBgmOnSignFinished = true;
        public float signFinishedBgmFadeOut = 3f;

        bool _ran;
        RenderTexture _rt;
        Coroutine _signGuideRoutine;

        void OnEnable()
        {
            if (scenery == null) scenery = FindObjectOfType<BorrowedSceneryController>(true);
            if (scenery != null)
            {
                scenery.onComplete.RemoveListener(Begin);
                scenery.onComplete.AddListener(Begin);
            }
            else
            {
                Debug.LogWarning("[EndingSequence] BorrowedSceneryController 를 찾지 못했습니다.", this);
            }

            if (returnHelper == null) returnHelper = FindObjectOfType<ReturnToStartAfterScenery>(true);
            if (returnHelper != null) returnHelper.autoReturnOnComplete = false; // 복귀는 이 시퀀스가 책임짐

            if (endingBgm == null) endingBgm = FindObjectOfType<SceneBGMFader>(true);
            ResolveSignGuide();
            if (signLayer != null) signLayer.SetActive(false);
            if (signSurface != null) signSurface.SetActive(false);
            if (signDriver != null) signDriver.enabled = false;
            SetSignGuideInstant(0f, true);
        }

        void OnDisable()
        {
            if (scenery != null) scenery.onComplete.RemoveListener(Begin);
        }

        void OnDestroy()
        {
            if (_rt != null) { _rt.Release(); Destroy(_rt); _rt = null; }
        }

        public void Begin()
        {
            BeginInternal(false);
        }

        void BeginInternal(bool skipDelay)
        {
            if (_ran) return;
            _ran = true;
            StartCoroutine(Run(skipDelay));
        }

        /// <summary>플레이 중 차경을 끝까지 안 봐도 엔딩을 바로 트리거(테스트용, 감상 지연 건너뜀). 컴포넌트 우클릭 메뉴.</summary>
        [ContextMenu("Debug: Begin Ending Now")]
        public void DebugBeginNow() { BeginInternal(true); }

        /// <summary>테스트: 50초 영상 건너뛰고 곧장 책 프레임 위 서명 단계로.</summary>
        [ContextMenu("Debug: Skip To Sign (영상 건너뛰기)")]
        public void DebugSkipToSign()
        {
            if (_ran) return;
            _ran = true;
            if (videoLayer != null) videoLayer.SetActive(true);     // 엔딩 카메라 ON
            FreezeEndingCamera();                                   // 카메라 고정
            if (signSurface != null) signSurface.SetActive(true);   // 책 프레임
            if (signLayer != null) signLayer.SetActive(true);
            if (signDriver != null)
            {
                signDriver.onFinished.RemoveListener(OnSignFinished);
                signDriver.onFinished.AddListener(OnSignFinished);
                signDriver.enabled = true;
            }
            ShowSignGuide();
        }

        IEnumerator Run(bool skipDelay)
        {
            // 0) 차경 감상 텀
            if (!skipDelay && appreciateDelay > 0f) yield return new WaitForSeconds(appreciateDelay);

            // 1) 엔딩 영상
            yield return PlayVideoToEnd();

            // 2) 마지막 프레임 freeze (책 화면 유지)
            if (endingVideo != null) endingVideo.Pause();

            // 3) 사인 ON
            if (signStartDelay > 0f) yield return new WaitForSeconds(signStartDelay);
            if (signSurface != null) signSurface.SetActive(true);   // 밝은 한지(먹 대비)
            if (signLayer != null) signLayer.SetActive(true);
            if (signDriver != null)
            {
                signDriver.onFinished.RemoveListener(OnSignFinished);
                signDriver.onFinished.AddListener(OnSignFinished);
                signDriver.enabled = true;
            }
            ShowSignGuide();
        }

        void OnSignFinished()
        {
            HideSignGuide();
            FadeOutEndingBgm();
            StartCoroutine(AfterSign());
        }

        void FadeOutEndingBgm()
        {
            if (!fadeOutBgmOnSignFinished) return;
            if (endingBgm == null) endingBgm = FindObjectOfType<SceneBGMFader>(true);
            if (endingBgm != null)
                endingBgm.FadeOutAndStop(signFinishedBgmFadeOut);
        }

        IEnumerator AfterSign()
        {
            if (afterSignHold > 0f) yield return new WaitForSeconds(afterSignHold);
            if (returnHelper != null) returnHelper.ReturnNow();
            else Debug.LogWarning("[EndingSequence] returnHelper 가 없어 복귀하지 못했습니다.", this);
        }

        /// <summary>엔딩 카메라를 차경 카메라(art_Camera) 무빙에서 분리해 고정 — 서명 중 화면 흔들림 방지.</summary>
        void FreezeEndingCamera()
        {
            if (videoLayer != null && videoLayer.transform.parent != null)
                videoLayer.transform.SetParent(null, true);   // 현재 월드 포즈 유지하며 분리
        }

        IEnumerator PlayVideoToEnd()
        {
            if (videoGroup != null) videoGroup.alpha = 0f;
            if (videoLayer != null) videoLayer.SetActive(true);   // 전용 엔딩 카메라 + 영상 Quad 켬
            FreezeEndingCamera();                                  // 차경 카메라 무빙에서 분리(고정)

            var vp = endingVideo;
            if (vp == null)
            {
                Debug.LogWarning("[EndingSequence] endingVideo 미할당 → 영상 스킵");
                yield break;
            }
            if (videoClip != null) vp.clip = videoClip;

            if (vp.clip == null)
            {
                // 클립이 없으면 빈 화면 잠깐 대기 (placeholder)
                if (videoGroup != null) videoGroup.alpha = 1f;
                if (emptyVideoHold > 0f) yield return new WaitForSeconds(emptyVideoHold);
                yield break;
            }

            int w = (int)vp.clip.width, h = (int)vp.clip.height;
            if (w == 0 || h == 0) { w = 1920; h = 1080; }
            _rt = new RenderTexture(w, h, 0);
            _rt.Create();
            // 초기 garbage 방지: 검정으로 클리어
            var prevRT = RenderTexture.active; RenderTexture.active = _rt; GL.Clear(true, true, Color.black); RenderTexture.active = prevRT;

            vp.renderMode = VideoRenderMode.RenderTexture;
            vp.targetTexture = _rt;
            vp.isLooping = false;
            vp.playOnAwake = false;
            if (videoSurface != null && videoSurface.sharedMaterial != null)
            {
                var m = videoSurface.material;
                ApplyVideoTexture(m, _rt);
            }
            if (videoDisplay != null)
            {
                videoDisplay.texture = _rt;
                videoDisplay.uvRect = flipVideoHorizontal
                    ? new Rect(1f, 0f, -1f, 1f)
                    : new Rect(0f, 0f, 1f, 1f);
                videoDisplay.color = Color.black;
            }

            bool ended = false;
            VideoPlayer.EventHandler cb = (v) => { ended = true; };
            vp.loopPointReached += cb;

            vp.Prepare();
            while (!vp.isPrepared) yield return null;

            if (videoDisplay != null) videoDisplay.color = Color.white;

            if (videoGroup != null)
            {
                float t = 0f;
                while (t < videoFadeIn) { t += Time.deltaTime; videoGroup.alpha = Mathf.Clamp01(t / videoFadeIn); yield return null; }
                videoGroup.alpha = 1f;
            }

            vp.Play();
            OnEndingVideoStarted?.Invoke();

            double clipLength = vp.clip != null ? vp.clip.length : 0d;
            while (!ended)
            {
                ulong frameCount = vp.frameCount;
                ulong nearEndFrame = frameCount > 2UL ? frameCount - 2UL : 0UL;
                if (frameCount > 0UL && vp.frame >= 0 && (ulong)vp.frame >= nearEndFrame)
                    break;

                if (clipLength > 0d && vp.time >= clipLength - 0.05d)
                    break;

                if (!vp.isPlaying && vp.time > 0d)
                    break;

                yield return null;
            }
            vp.loopPointReached -= cb;
        }

        void ApplyVideoTexture(Material material, Texture texture)
        {
            if (material == null) return;

            material.mainTexture = texture;

            Vector2 scale = flipVideoHorizontal ? new Vector2(-1f, 1f) : Vector2.one;
            Vector2 offset = flipVideoHorizontal ? new Vector2(1f, 0f) : Vector2.zero;

            if (material.HasProperty("_MainTex"))
            {
                material.SetTexture("_MainTex", texture);
                material.SetTextureScale("_MainTex", scale);
                material.SetTextureOffset("_MainTex", offset);
            }

            if (material.HasProperty("_BaseMap"))
            {
                material.SetTexture("_BaseMap", texture);
                material.SetTextureScale("_BaseMap", scale);
                material.SetTextureOffset("_BaseMap", offset);
            }
        }

        void ShowSignGuide()
        {
            ResolveSignGuide();
            if (signGuideGroup == null && signGuideWorldRoot == null) return;
            PrepareSignGuideCanvas();
            FadeSignGuide(1f, signGuideFadeIn, false);
        }

        void HideSignGuide()
        {
            ResolveSignGuide();
            if (signGuideGroup == null && signGuideWorldRoot == null) return;
            FadeSignGuide(0f, signGuideFadeOut, true);
        }

        void SetSignGuideInstant(float alpha, bool inactive)
        {
            ResolveSignGuide();
            if (signGuideGroup != null)
            {
                signGuideGroup.alpha = alpha;
                signGuideGroup.interactable = false;
                signGuideGroup.blocksRaycasts = false;
                signGuideGroup.gameObject.SetActive(!inactive);
            }
            SetSignGuideWorldAlpha(alpha);
            if (signGuideWorldRoot != null) signGuideWorldRoot.SetActive(!inactive);
        }

        void FadeSignGuide(float target, float duration, bool deactivateAtEnd)
        {
            if (_signGuideRoutine != null) StopCoroutine(_signGuideRoutine);
            _signGuideRoutine = StartCoroutine(FadeSignGuideRoutine(target, duration, deactivateAtEnd));
        }

        IEnumerator FadeSignGuideRoutine(float target, float duration, bool deactivateAtEnd)
        {
            PrepareSignGuideCanvas();
            ResolveSignGuideWorld();

            if (signGuideGroup != null)
            {
                signGuideGroup.gameObject.SetActive(true);
                signGuideGroup.interactable = false;
                signGuideGroup.blocksRaycasts = false;
            }
            if (signGuideWorldRoot != null) signGuideWorldRoot.SetActive(true);

            float start = signGuideGroup != null ? signGuideGroup.alpha : GetSignGuideWorldAlpha();
            float dur = Mathf.Max(0.001f, duration);
            float t = 0f;
            while (t < dur)
            {
                t += Time.unscaledDeltaTime;
                float alpha = Mathf.Lerp(start, target, Mathf.Clamp01(t / dur));
                if (signGuideGroup != null) signGuideGroup.alpha = alpha;
                SetSignGuideWorldAlpha(alpha);
                yield return null;
            }

            if (signGuideGroup != null) signGuideGroup.alpha = target;
            SetSignGuideWorldAlpha(target);
            if (deactivateAtEnd)
            {
                if (signGuideGroup != null) signGuideGroup.gameObject.SetActive(false);
                if (signGuideWorldRoot != null) signGuideWorldRoot.SetActive(false);
            }
            _signGuideRoutine = null;
        }

        void ResolveSignGuide()
        {
            if (signGuideGroup != null)
            {
                ResolveSignGuideWorld();
                return;
            }

            foreach (var group in FindObjectsOfType<CanvasGroup>(true))
            {
                if (group != null && group.name == "SignGuide")
                {
                    signGuideGroup = group;
                    ResolveSignGuideWorld();
                    return;
                }
            }

            ResolveSignGuideWorld();
        }

        void ResolveSignGuideWorld()
        {
            if (signGuideWorldRoot == null)
            {
                foreach (var tr in FindObjectsOfType<Transform>(true))
                {
                    if (tr != null && tr.name == "SignGuideWorldQuad")
                    {
                        signGuideWorldRoot = tr.gameObject;
                        break;
                    }
                }
            }

            if (signGuideWorldRenderer == null && signGuideWorldRoot != null)
                signGuideWorldRenderer = signGuideWorldRoot.GetComponent<Renderer>();
        }

        float GetSignGuideWorldAlpha()
        {
            ResolveSignGuideWorld();
            if (signGuideWorldRenderer == null) return 0f;

            var material = signGuideWorldRenderer.material;
            if (material.HasProperty("_BaseColor")) return material.GetColor("_BaseColor").a;
            if (material.HasProperty("_Color")) return material.GetColor("_Color").a;
            return 1f;
        }

        void SetSignGuideWorldAlpha(float alpha)
        {
            ResolveSignGuideWorld();
            if (signGuideWorldRenderer == null) return;

            var material = signGuideWorldRenderer.material;
            Color color = Color.white;
            if (material.HasProperty("_BaseColor")) color = material.GetColor("_BaseColor");
            else if (material.HasProperty("_Color")) color = material.GetColor("_Color");

            color.a = alpha;
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
        }

        void PrepareSignGuideCanvas()
        {
            if (signGuideGroup == null) return;

            var canvas = signGuideGroup.GetComponentInParent<Canvas>(true);
            if (canvas != null)
            {
                canvas.gameObject.SetActive(true);
                if (canvas.renderMode == RenderMode.WorldSpace)
                {
                    var cam = signDriver != null && signDriver.viewCamera != null
                        ? signDriver.viewCamera
                        : UnityEngine.Camera.main;
                    if (canvas.worldCamera == null && cam != null) canvas.worldCamera = cam;
                }
                else
                {
                    canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                }
                canvas.sortingOrder = Mathf.Max(canvas.sortingOrder, 32750);
            }

            signGuideGroup.transform.SetAsLastSibling();
            Canvas.ForceUpdateCanvases();
        }
    }
}
