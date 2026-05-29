using System.Collections;
using UnityEngine;
using UnityEngine.Events;

namespace Hanok.Interaction
{
    /// <summary>
    /// ⑲ 난간 — 페이즈 진입 시 부재들이 순서대로 fade in.
    /// URP/Lit Opaque 머티리얼도 임시 Transparent 모드로 swap 해서 부드러운 알파 페이드.
    /// </summary>
    [DisallowMultipleComponent]
    public class NanganBuildController : MonoBehaviour
    {
        [Header("순차 fade in 될 부재들 (위→아래 순서)")]
        public GameObject[] parts;

        [Header("Timing")]
        public float partFadeDuration = 1.0f;
        public float partGap = 0.3f;
        public float startDelay = 0.5f;

        [Header("After Complete")]
        public float postBuildHold = 1.0f;
        public bool autoAdvanceOnComplete = true;

        [Header("Events")]
        public UnityEvent OnBuildStarted;
        public UnityEvent<int> OnPartAppeared;
        public UnityEvent OnBuildFinished;

        private bool _started;

        void OnEnable()
        {
            // 페이즈 진입 시 부재들 비활성 + 코루틴 시작
            if (parts != null)
                foreach (var p in parts) if (p != null) p.SetActive(false);
            _started = false;
            StartCoroutine(BuildSequence());
        }

        IEnumerator BuildSequence()
        {
            if (_started) yield break;
            _started = true;
            OnBuildStarted?.Invoke();

            if (startDelay > 0f) yield return new WaitForSeconds(startDelay);

            for (int i = 0; i < (parts?.Length ?? 0); i++)
            {
                var p = parts[i];
                if (p == null) continue;
                yield return StartCoroutine(FadeInPart(p, partFadeDuration));
                OnPartAppeared?.Invoke(i);
                if (i < parts.Length - 1 && partGap > 0f) yield return new WaitForSeconds(partGap);
            }

            if (postBuildHold > 0f) yield return new WaitForSeconds(postBuildHold);
            OnBuildFinished?.Invoke();
            if (autoAdvanceOnComplete && ScenarioManager.Instance != null)
                ScenarioManager.Instance.AdvancePhase();
        }

        IEnumerator FadeInPart(GameObject part, float duration)
        {
            part.SetActive(true);
            var rends = part.GetComponentsInChildren<Renderer>(true);
            var restorers = new System.Collections.Generic.List<System.Action>();
            foreach (var r in rends)
                if (r != null)
                    foreach (var mat in r.materials)
                        if (mat != null) restorers.Add(MakeTransparent(mat));

            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / duration);
                foreach (var r in rends) ApplyAlpha(r, u);
                yield return null;
            }
            foreach (var r in rends) ApplyAlpha(r, 1f);
            foreach (var restore in restorers) restore?.Invoke();
        }

        static void ApplyAlpha(Renderer r, float alpha)
        {
            if (r == null) return;
            foreach (var mat in r.materials)
            {
                if (mat == null) continue;
                if (mat.HasProperty("_BaseColor"))
                { var c = mat.GetColor("_BaseColor"); c.a = alpha; mat.SetColor("_BaseColor", c); }
                else if (mat.HasProperty("_Color"))
                { var c = mat.GetColor("_Color"); c.a = alpha; mat.SetColor("_Color", c); }
            }
        }

        static System.Action MakeTransparent(Material mat)
        {
            float origSurface = mat.HasProperty("_Surface") ? mat.GetFloat("_Surface") : 0f;
            int origSrc = mat.HasProperty("_SrcBlend") ? mat.GetInt("_SrcBlend") : (int)UnityEngine.Rendering.BlendMode.One;
            int origDst = mat.HasProperty("_DstBlend") ? mat.GetInt("_DstBlend") : (int)UnityEngine.Rendering.BlendMode.Zero;
            int origZW = mat.HasProperty("_ZWrite") ? mat.GetInt("_ZWrite") : 1;
            int origQ = mat.renderQueue;

            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
            mat.DisableKeyword("_SURFACE_TYPE_OPAQUE");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;

            return () =>
            {
                if (mat == null) return;
                if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", origSurface);
                if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", origSrc);
                if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", origDst);
                if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", origZW);
                mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.EnableKeyword("_SURFACE_TYPE_OPAQUE");
                mat.renderQueue = origQ;
            };
        }
    }
}
