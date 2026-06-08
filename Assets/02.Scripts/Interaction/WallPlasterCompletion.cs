using System.Collections;
using UnityEngine;
using UnityEngine.Events;

namespace Hanok.Interaction
{
    /// <summary>
    /// PaintableWall 의 칠해진 비율을 주기적으로 측정 →
    /// completionRatio 도달 시 굳는 연출:
    ///   - PaintableWall 알파 1→0 (천천히 사라짐)
    ///   - 한옥 컨트롤러의 "벽" 알파 0→1 (페이드 인)
    ///   - 완료 후 SetActive(false / true) 확정 + OnComplete 이벤트
    /// </summary>
    [DisallowMultipleComponent]
    public class WallPlasterCompletion : MonoBehaviour
    {
        [Header("Source")]
        [Tooltip("페인팅 캔버스 (PaintableWall) — Paintable 컴포넌트 부착된 GameObject")]
        public Paintable paintable;
        [Tooltip("PaintableWall 의 Renderer. mat 알파를 페이드아웃 시킴.")]
        public Renderer paintableRenderer;

        [Header("Target")]
        [Tooltip("최종으로 등장할 한옥 컨트롤러의 '벽' GameObject (부모 — Start 시 활성화).")]
        public GameObject hanokWall;

        [Tooltip("순차적으로 fade in 될 벽 부재들 (위→아래 또는 사용자가 원하는 순서). 비워두면 hanokWall 직접 자식 순서 사용.")]
        public System.Collections.Generic.List<GameObject> sequentialWallParts = new System.Collections.Generic.List<GameObject>();

        [Tooltip("각 부재 fade in 시간 (초).")]
        public float partFadeDuration = 1.5f;

        [Tooltip("부재 사이 간격 (초). 작으면 동시에 겹쳐 등장, 크면 끊김.")]
        public float partGap = 0.4f;

        [Header("Completion Detection")]
        [Tooltip("마스크의 R 채널 평균이 이 값 이상이면 완성 트리거 (0~1).")]
        [Range(0.05f, 1f)] public float completionRatio = 0.6f;

        [Tooltip("측정 주기 (초). 너무 짧으면 부담.")]
        public float sampleInterval = 0.5f;

        [Tooltip("마스크 다운샘플 해상도. 작을수록 빠름.")]
        public int sampleResolution = 64;

        [Tooltip("성공률 측정 시 가장자리 padding 비율 (0~0.3). 마우스 ray가 mesh 경계 밖이면 페인팅이 안 닿아 가장자리에 갈색이 남으므로, 측정에서 이 비율만큼 안쪽만 검사. 0.08 = 가장자리 8% 무시.")]
        [Range(0f, 0.3f)] public float sampleEdgePadding = 0.08f;

        [Header("Fade")]
        [Tooltip("크로스페이드 진행 시간 (초). 굳는 느낌.")]
        public float fadeDuration = 3.0f;

        [Tooltip("완성 후 굳기까지 대기 시간 (초).")]
        public float dryingDuration = 1.5f;

        [Tooltip("PaintableWall fade-out 시 임시 머티리얼 색 (Shader Graph가 알파 지원 안 하므로 swap). 모래색 (Wall.mat BaseColor와 통일).")]
        public Color paintableFadeColor = new Color(0.9245283f, 0.8445852f, 0.68467426f, 1f);

        [Header("Camera Switch (2단계 진입 시)")]
        [Tooltip("외벽 fade-in 직후 잠시 거쳐갈 중간 카메라 이름. 비워두면 스킵.")]
        public string interimCameraName = "VC_Wall3";
        [Tooltip("중간 카메라에 머무는 시간 (초). 블렌드 시간보다 살짝 길게.")]
        public float interimHoldDuration = 0.6f;
        [Tooltip("2단계 시작 시 CameraManager.SwitchCameraByName 으로 전환할 카메라 이름. 예: VC_Wall_End.")]
        public string secondBatchCameraName = "VC_Wall_End";
        [Tooltip("Wall→Wall3→Wall_End 전환 동안 임시로 단축할 CinemachineBrain 블렌드 시간 (초). 0이면 단축 안 함.")]
        public float fastBlendDuration = 0.4f;
        [Tooltip("VC_Wall_End로 전환된 후, OnFadeFinished(다음 페이즈로 진행)까지 추가 대기 시간 (초). 살짝 머물게 하여 급하지 않게.")]
        public float postFinalCameraHold = 1.5f;

        [Header("Trigger Side Effects")]
        [Tooltip("페인팅 완성 트리거 시 SetActive(false) 처리할 GameObject (보통 WallBrush).")]
        public GameObject deactivateOnTrigger;

        [Tooltip("미장 완성 시 alpha 1→0으로 같이 페이드아웃할 CanvasGroup들 (예: WallGuidePanel, WallHandVideo). 영상+가이드 UI를 한 번에 사라지게.")]
        public CanvasGroup[] fadeOutOnComplete;
        [Tooltip("완료 페이드아웃 시간(초).")]
        public float completeFadeDuration = 0.6f;

        [Header("Events")]
        public UnityEvent OnPlasterComplete;
        public UnityEvent OnFadeFinished;

        [Header("미장 완료 시 공개할 레이어 (HanokLayerManager)")]
        [Tooltip("미장이 완료되는 순간(OnPlasterComplete) HanokLayerManager에서 이 이름의 레이어들을 공개한다. 예: 창호지(문/창살 패널 포함). 완성 로테이션이 아니라 '미장 끝나는 시점'에 켜지게 하는 용도.")]
        public string[] revealLayersOnComplete = new[] { "창호지" };

        [Header("Debug")]
        [SerializeField] private float _currentProgress;
        public float CurrentProgress => _currentProgress;
        public bool logProgress = false;

        private float _nextSampleTime;
        private bool _triggered;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId     = Shader.PropertyToID("_Color");

        void Start()
        {
            // 초기 상태: 한옥 벽 부모는 켜놓고, 자식 부재들은 다 끔 (순차 등장 위해)
            if (hanokWall != null) hanokWall.SetActive(true);
            EnsureSequentialList();
            foreach (var p in sequentialWallParts) if (p != null) p.SetActive(false);
        }

        void EnsureSequentialList()
        {
            if (sequentialWallParts != null && sequentialWallParts.Count > 0) return;
            sequentialWallParts = new System.Collections.Generic.List<GameObject>();
            if (hanokWall == null) return;
            // hanokWall 직접 자식 순서 그대로
            foreach (Transform t in hanokWall.transform) sequentialWallParts.Add(t.gameObject);
        }

        void Update()
        {
            if (_triggered || paintable == null) return;
            if (Time.time < _nextSampleTime) return;
            _nextSampleTime = Time.time + sampleInterval;
            StartCoroutine(SampleProgress());
        }

        IEnumerator SampleProgress()
        {
            yield return new WaitForEndOfFrame();
            var mask = paintable.getMask();
            if (mask == null) yield break;

            int res = Mathf.Max(8, sampleResolution);
            var tmp = RenderTexture.GetTemporary(res, res, 0, RenderTextureFormat.ARGB32);
            Graphics.Blit(mask, tmp);
            var prev = RenderTexture.active;
            RenderTexture.active = tmp;
            var tex = new Texture2D(res, res, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, res, res), 0, 0, false);
            tex.Apply(false, false);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(tmp);

            // "칠해진 픽셀" = 색이 검정 이상 (R+G+B 합이 임계값 이상) — paintColor 와 무관하게 동작
            // 가장자리 padding 영역은 제외(마우스/손 ray가 mesh 경계 밖이라 페인팅이 안 닿는 영역).
            var pixels = tex.GetPixels32();
            const int channelSumThreshold = 30;  // 0~765, 약 12% 밝기 이상이면 칠해진 걸로
            int pad = Mathf.Clamp(Mathf.RoundToInt(res * Mathf.Clamp(sampleEdgePadding, 0f, 0.3f)), 0, res/2 - 1);
            int x0 = pad, x1 = res - pad;
            int y0 = pad, y1 = res - pad;
            int paintedCount = 0, totalCount = 0;
            for (int y = y0; y < y1; y++)
            {
                int rowStart = y * res;
                for (int x = x0; x < x1; x++)
                {
                    var p = pixels[rowStart + x];
                    int s = p.r + p.g + p.b;
                    if (s >= channelSumThreshold) paintedCount++;
                    totalCount++;
                }
            }
            _currentProgress = totalCount > 0 ? (float)paintedCount / totalCount : 0f;
            DestroyImmediate(tex);

            if (logProgress) Debug.Log($"[WallPlasterCompletion] progress={_currentProgress:F3}");

            if (_currentProgress >= completionRatio)
            {
                _triggered = true;
                if (deactivateOnTrigger != null) deactivateOnTrigger.SetActive(false);
                RevealCompletionLayers();   // 미장 완료 순간 창호지/문 레이어 공개 (로테이션 전)
                OnPlasterComplete?.Invoke();
                StartCoroutine(FadeOutUIsOnComplete());   // 영상 + 가이드 UI 페이드아웃
                StartCoroutine(DryingAndCrossfade());
            }
        }

        // 미장 완료 순간, 지정한 레이어들을 HanokLayerManager로 공개 (예: 창호지/문) — 완성 로테이션보다 먼저.
        void RevealCompletionLayers()
        {
            if (revealLayersOnComplete == null || revealLayersOnComplete.Length == 0) return;
            var lm = FindAnyObjectByType<Hanok.Managers.HanokLayerManager>();
            if (lm == null) { Debug.LogWarning("[WallPlasterCompletion] HanokLayerManager 못 찾음 — 레이어 공개 스킵"); return; }
            foreach (var n in revealLayersOnComplete)
                if (!string.IsNullOrEmpty(n)) lm.RevealLayerByName(n);
        }

        IEnumerator DryingAndCrossfade()
        {
            if (dryingDuration > 0f) yield return new WaitForSeconds(dryingDuration);

            // 부모 보장
            if (hanokWall != null) hanokWall.SetActive(true);
            EnsureSequentialList();

            // 1) 첫 부재 (외벽) — PaintableWall fade-out 과 동시에 fade-in
            if (sequentialWallParts.Count > 0 && sequentialWallParts[0] != null)
            {
                StartCoroutine(FadeOutPaintable(partFadeDuration));
                yield return StartCoroutine(FadeInPart(sequentialWallParts[0], partFadeDuration));
            }
            else
            {
                // 외벽 없으면 paintable 만 fade out
                yield return StartCoroutine(FadeOutPaintable(partFadeDuration));
            }

            // 1.5) 빠른 카메라 전환을 위해 CinemachineBrain 블렌드 시간 임시 단축
            var cm = UnityEngine.Object.FindAnyObjectByType<Hanok.Camera.CameraManager>();
            var brain = UnityEngine.Object.FindAnyObjectByType<Unity.Cinemachine.CinemachineBrain>();
            Unity.Cinemachine.CinemachineBlendDefinition savedBlend = default;
            bool blendOverridden = false;
            if (brain != null && fastBlendDuration > 0f)
            {
                savedBlend = brain.DefaultBlend;
                var fast = brain.DefaultBlend;
                fast.Time = fastBlendDuration;
                brain.DefaultBlend = fast;
                blendOverridden = true;
            }

            // 1.6) 중간 경유 카메라(VC_Wall3) — 외벽이 굳고 한 박자 머문 뒤 다음 컷
            if (!string.IsNullOrEmpty(interimCameraName))
            {
                if (cm != null) { cm.SwitchCameraByName(interimCameraName); Debug.Log($"[WallPlasterCompletion] 중간 카메라 → {interimCameraName}"); }
                else Debug.LogWarning("[WallPlasterCompletion] CameraManager 못 찾음 — 중간 카메라 전환 스킵");
                if (interimHoldDuration > 0f) yield return new WaitForSeconds(interimHoldDuration);
            }

            // 2) gap 후, 나머지 부재들 한꺼번에 fade in + 최종 카메라 전환
            if (partGap > 0f) yield return new WaitForSeconds(partGap);

            // 최종 카메라(VC_Wall_End) 전환 — CameraManager 가 매핑된 모든 VC priority 를 관리하므로
            // priority 직접 set 대신 SwitchCameraByName 호출이 정답.
            if (!string.IsNullOrEmpty(secondBatchCameraName))
            {
                if (cm != null) { cm.SwitchCameraByName(secondBatchCameraName); Debug.Log($"[WallPlasterCompletion] 최종 카메라 → {secondBatchCameraName}"); }
                else Debug.LogWarning("[WallPlasterCompletion] CameraManager 못 찾음 — 최종 카메라 전환 스킵");
            }

            // 블렌드가 끝날 시간 보장 후 원래 블렌드 시간 복원 (다음 페이즈는 원래 속도로)
            if (blendOverridden && brain != null)
            {
                yield return new WaitForSeconds(fastBlendDuration + 0.1f);
                brain.DefaultBlend = savedBlend;
            }

            var remaining = new System.Collections.Generic.List<Coroutine>();
            for (int i = 1; i < sequentialWallParts.Count; i++)
            {
                var part = sequentialWallParts[i];
                if (part == null) continue;
                remaining.Add(StartCoroutine(FadeInPart(part, partFadeDuration)));
            }
            foreach (var co in remaining) yield return co;

            // VC_Wall_End 화면 살짝 머물고 다음 페이즈로
            if (postFinalCameraHold > 0f) yield return new WaitForSeconds(postFinalCameraHold);

            OnFadeFinished?.Invoke();
        }

        /// <summary>미장 완성 시 영상/가이드 UI(CanvasGroup들)를 alpha 1→0으로 함께 페이드아웃.</summary>
        IEnumerator FadeOutUIsOnComplete()
        {
            if (fadeOutOnComplete == null || fadeOutOnComplete.Length == 0) yield break;
            float dur = Mathf.Max(0.01f, completeFadeDuration);
            var starts = new float[fadeOutOnComplete.Length];
            for (int i = 0; i < fadeOutOnComplete.Length; i++)
                starts[i] = fadeOutOnComplete[i] != null ? fadeOutOnComplete[i].alpha : 0f;
            float t = 0f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                for (int i = 0; i < fadeOutOnComplete.Length; i++)
                {
                    var cg = fadeOutOnComplete[i];
                    if (cg == null) continue;
                    cg.alpha = Mathf.Lerp(starts[i], 0f, u);
                }
                yield return null;
            }
            foreach (var cg in fadeOutOnComplete)
            {
                if (cg == null) continue;
                cg.alpha = 0f; cg.interactable = false; cg.blocksRaycasts = false;
            }
        }

        IEnumerator FadeOutPaintable(float duration)
        {
            if (paintableRenderer == null) yield break;

            // Shader Graph "Paintable" 은 알파 노출 안 함 →
            // 임시로 URP/Lit Transparent 머티리얼로 swap, alpha 페이드, 그리고 Renderer disable.
            var origMats = paintableRenderer.sharedMaterials;
            var litShader = Shader.Find("Universal Render Pipeline/Lit");
            if (litShader == null) litShader = Shader.Find("Standard");
            var fadeMat = new Material(litShader);
            // Transparent surface 설정 (URP/Lit 용)
            if (fadeMat.HasProperty("_Surface")) fadeMat.SetFloat("_Surface", 1f);
            if (fadeMat.HasProperty("_Blend"))   fadeMat.SetFloat("_Blend", 0f);
            if (fadeMat.HasProperty("_SrcBlend"))fadeMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (fadeMat.HasProperty("_DstBlend"))fadeMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (fadeMat.HasProperty("_ZWrite"))  fadeMat.SetInt("_ZWrite", 0);
            fadeMat.DisableKeyword("_SURFACE_TYPE_OPAQUE");
            fadeMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            fadeMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            if (fadeMat.HasProperty("_BaseColor")) fadeMat.SetColor("_BaseColor", paintableFadeColor);
            if (fadeMat.HasProperty("_Color"))     fadeMat.SetColor("_Color", paintableFadeColor);
            if (fadeMat.HasProperty("_Smoothness")) fadeMat.SetFloat("_Smoothness", 0f);

            // 같은 submesh 수만큼 fadeMat 인스턴스 적용
            var newMats = new Material[origMats.Length];
            for (int i = 0; i < newMats.Length; i++) newMats[i] = fadeMat;
            paintableRenderer.materials = newMats;

            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / duration);
                float a = 1f - u;
                var c = paintableFadeColor; c.a = a;
                if (fadeMat.HasProperty("_BaseColor")) fadeMat.SetColor("_BaseColor", c);
                if (fadeMat.HasProperty("_Color"))     fadeMat.SetColor("_Color", c);
                yield return null;
            }

            // 페이드 끝 → Renderer 만 끔 (GameObject 는 살려서 코루틴 보존)
            paintableRenderer.enabled = false;
        }

        IEnumerator FadeInPart(GameObject part, float duration)
        {
            part.SetActive(true);
            // 모든 자식 렌더러: 머티리얼 인스턴스를 임시 Transparent 모드로 전환
            var rends = part.GetComponentsInChildren<Renderer>(true);
            var restorers = new System.Collections.Generic.List<System.Action>();
            foreach (var r in rends)
            {
                if (r == null) continue;
                var mats = r.materials; // instances
                foreach (var mat in mats)
                {
                    if (mat == null) continue;
                    restorers.Add(SetURPMaterialTransparent(mat));
                }
            }

            // alpha 0 → 1
            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / duration);
                foreach (var r in rends) ApplyAlphaToRenderer(r, u);
                yield return null;
            }
            // 알파 풀로 + Opaque 모드로 복원
            foreach (var r in rends) ApplyAlphaToRenderer(r, 1f);
            foreach (var restore in restorers) restore?.Invoke();
        }

        static void BoostCameraPriority(GameObject vc, int priority)
        {
            if (vc == null) return;
            // Cinemachine v3 (CinemachineCamera)
            var cmCam = vc.GetComponent("Unity.Cinemachine.CinemachineCamera");
            if (cmCam != null)
            {
                var prop = cmCam.GetType().GetProperty("Priority");
                if (prop != null) { prop.SetValue(cmCam, priority); return; }
            }
            // Cinemachine v2 (CinemachineVirtualCamera)
            var cmVCam = vc.GetComponent("Cinemachine.CinemachineVirtualCamera");
            if (cmVCam != null)
            {
                var prop = cmVCam.GetType().GetProperty("Priority");
                if (prop != null) { prop.SetValue(cmVCam, priority); return; }
                var f = cmVCam.GetType().GetField("m_Priority");
                if (f != null) { f.SetValue(cmVCam, priority); return; }
            }
        }

        // URP/Lit 등 셰이더 머티리얼을 임시로 Transparent surface로 바꿈. 복원 액션 반환.
        static System.Action SetURPMaterialTransparent(Material mat)
        {
            // 저장
            float origSurface = mat.HasProperty("_Surface") ? mat.GetFloat("_Surface") : 0f;
            int origSrc       = mat.HasProperty("_SrcBlend") ? mat.GetInt("_SrcBlend") : (int)UnityEngine.Rendering.BlendMode.One;
            int origDst       = mat.HasProperty("_DstBlend") ? mat.GetInt("_DstBlend") : (int)UnityEngine.Rendering.BlendMode.Zero;
            int origZWrite    = mat.HasProperty("_ZWrite") ? mat.GetInt("_ZWrite") : 1;
            int origQueue     = mat.renderQueue;

            // Transparent 로 변환
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend"))   mat.SetFloat("_Blend", 0f); // Alpha
            if (mat.HasProperty("_SrcBlend"))mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend"))mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite"))  mat.SetInt("_ZWrite", 0);
            mat.DisableKeyword("_SURFACE_TYPE_OPAQUE");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;

            // 복원 액션
            return () =>
            {
                if (mat == null) return;
                if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", origSurface);
                if (mat.HasProperty("_SrcBlend"))mat.SetInt("_SrcBlend", origSrc);
                if (mat.HasProperty("_DstBlend"))mat.SetInt("_DstBlend", origDst);
                if (mat.HasProperty("_ZWrite"))  mat.SetInt("_ZWrite", origZWrite);
                mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                mat.EnableKeyword("_SURFACE_TYPE_OPAQUE");
                mat.renderQueue = origQueue;
            };
        }

        static void ApplyAlpha(GameObject root, float alpha)
        {
            var rends = root.GetComponentsInChildren<Renderer>(true);
            foreach (var r in rends) ApplyAlphaToRenderer(r, alpha);
        }

        static void ApplyAlphaToRenderer(Renderer r, float alpha)
        {
            if (r == null) return;
            // material[] 사용 (인스턴스, 모든 mat에 적용)
            var mats = r.materials;
            foreach (var mat in mats)
            {
                if (mat == null) continue;
                if (mat.HasProperty(BaseColorId))
                {
                    var c = mat.GetColor(BaseColorId);
                    c.a = alpha;
                    mat.SetColor(BaseColorId, c);
                }
                else if (mat.HasProperty(ColorId))
                {
                    var c = mat.GetColor(ColorId);
                    c.a = alpha;
                    mat.SetColor(ColorId, c);
                }
            }
        }

#if UNITY_EDITOR
        [ContextMenu("Force Complete (Test)")]
        private void EditorForceComplete()
        {
            if (!Application.isPlaying) { Debug.LogWarning("Play 모드에서만"); return; }
            _triggered = true;
            OnPlasterComplete?.Invoke();
            StartCoroutine(DryingAndCrossfade());
        }
#endif
    }
}
