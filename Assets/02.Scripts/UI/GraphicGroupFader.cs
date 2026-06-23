using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Hanok.UI
{
    /// <summary>
    /// 한 번에 여러 UI 그래픽(Image/TMP/RawImage 등)을 페이드인/아웃한다.
    /// CanvasGroup이 없는 GameObject들도 자식까지 일괄 처리할 수 있어,
    /// 가이드 UI의 일부만 사라지게 하는 케이스에 적합.
    ///
    /// 사용: 인스펙터의 roots에 GuideBox/HeaderChip/BodyText/GuideConnector를 드래그.
    /// 그리고 FloorScaleController.onSlamStart 같은 UnityEvent에 FadeOut()을 등록.
    /// </summary>
    [DisallowMultipleComponent]
    public class GraphicGroupFader : MonoBehaviour
    {
        [Tooltip("페이드 대상 루트들 — 각 루트 + 자식 Graphic 모두 페이드.")]
        public Transform[] roots;

        [Tooltip("페이드 시간(초).")]
        public float duration = 0.5f;

        [Tooltip("페이드아웃 끝나면 GameObject들 SetActive(false). 다시 켜려면 false.")]
        public bool deactivateAfterFadeOut = false;

        Coroutine _routine;

        public void FadeOut() => Run(0f);
        public void FadeIn() => Run(1f);
        public void SetAlpha(float alpha)
        {
            if (_routine != null)
            {
                StopCoroutine(_routine);
                _routine = null;
            }

            float target = Mathf.Clamp01(alpha);
            if (target > 0.001f)
                SetRootsActive(true);

            var graphics = CollectGraphics();
            var groups = CollectCanvasGroups();
            for (int i = 0; i < graphics.Count; i++)
            {
                var g = graphics[i];
                if (g == null) continue;
                var c = g.color;
                c.a = target;
                g.color = c;
            }
            for (int i = 0; i < groups.Count; i++)
            {
                var group = groups[i];
                if (group != null)
                    group.alpha = target;
            }

            if (target <= 0.001f && deactivateAfterFadeOut)
                SetRootsActive(false);
        }

#if UNITY_EDITOR
        [ContextMenu("▶ Test FadeOut")]
        void TestFadeOut() => FadeOut();
        [ContextMenu("▶ Test FadeIn")]
        void TestFadeIn() => FadeIn();
        [ContextMenu("⟲ Reset Alpha to 1")]
        void ResetAlpha()
        {
            if (roots == null) return;
            foreach (var r in roots)
            {
                if (r == null) continue;
                foreach (var g in r.GetComponentsInChildren<Graphic>(true))
                {
                    var c = g.color; c.a = 1f; g.color = c;
                }
                foreach (var group in r.GetComponentsInChildren<CanvasGroup>(true))
                    group.alpha = 1f;
            }
            var ownGroup = GetComponent<CanvasGroup>();
            if (ownGroup != null) ownGroup.alpha = 1f;
        }
#endif

        void Run(float targetAlpha)
        {
            if (_routine != null) StopCoroutine(_routine);
            if (targetAlpha > 0.001f)
                SetRootsActive(true);
            _routine = StartCoroutine(FadeRoutine(targetAlpha));
        }

        IEnumerator FadeRoutine(float target)
        {
            var graphics = CollectGraphics();
            var groups = CollectCanvasGroups();
            if (graphics.Count == 0 && groups.Count == 0) yield break;

            var startAlphas = new float[graphics.Count];
            for (int i = 0; i < graphics.Count; i++) startAlphas[i] = graphics[i].color.a;
            var startGroupAlphas = new float[groups.Count];
            for (int i = 0; i < groups.Count; i++) startGroupAlphas[i] = groups[i].alpha;

            float t = 0f;
            float dur = Mathf.Max(0.001f, duration);
            while (t < dur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                for (int i = 0; i < graphics.Count; i++)
                {
                    var g = graphics[i];
                    if (g == null) continue;
                    var c = g.color;
                    c.a = Mathf.Lerp(startAlphas[i], target, u);
                    g.color = c;
                }
                for (int i = 0; i < groups.Count; i++)
                {
                    var group = groups[i];
                    if (group != null)
                        group.alpha = Mathf.Lerp(startGroupAlphas[i], target, u);
                }
                yield return null;
            }

            // 최종값 보장
            for (int i = 0; i < graphics.Count; i++)
            {
                var g = graphics[i];
                if (g == null) continue;
                var c = g.color;
                c.a = target;
                g.color = c;
            }
            for (int i = 0; i < groups.Count; i++)
            {
                var group = groups[i];
                if (group != null)
                    group.alpha = target;
            }

            if (target <= 0.001f && deactivateAfterFadeOut)
                foreach (var r in roots) if (r != null) r.gameObject.SetActive(false);

            _routine = null;
        }

        List<Graphic> CollectGraphics()
        {
            var list = new List<Graphic>();
            if (roots == null) return list;
            foreach (var r in roots)
            {
                if (r == null) continue;
                list.AddRange(r.GetComponentsInChildren<Graphic>(true));
            }
            return list;
        }

        List<CanvasGroup> CollectCanvasGroups()
        {
            var list = new List<CanvasGroup>();
            var own = GetComponent<CanvasGroup>();
            if (own != null)
                list.Add(own);

            if (roots == null) return list;
            foreach (var r in roots)
            {
                if (r == null) continue;
                foreach (var group in r.GetComponentsInChildren<CanvasGroup>(true))
                {
                    if (group != null && !list.Contains(group))
                        list.Add(group);
                }
            }
            return list;
        }

        void SetRootsActive(bool active)
        {
            if (roots == null) return;
            foreach (var r in roots)
                if (r != null)
                    r.gameObject.SetActive(active);
        }
    }
}
