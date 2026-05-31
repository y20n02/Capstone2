using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Leap;

namespace Hanok.Managers
{
    /// <summary>
    /// 씬 진입 시 LeapServiceProvider 를 강제로 재초기화 (disable → enable).
    /// 이전 씬에서 LoadScene 으로 인한 race condition 때문에 init 이 망가진 경우 복구.
    ///
    /// custom(부트스트랩) 씬처럼 LoadScene 직후 서비스가 늦게 붙는 경우,
    /// 한 번만 토글하면 서비스가 아직 안 붙은 시점이라 stale 로 굳어버린다.
    /// → 충분히 늦은 시점에 여러 번 토글해서 확실히 살린다.
    /// </summary>
    [DisallowMultipleComponent]
    public class LeapReinitOnSceneLoad : MonoBehaviour
    {
        [Tooltip("ON: Start 직후 자동 재초기화.")]
        public bool autoReinitOnStart = true;

        [Tooltip("첫 재초기화 지연 (초). 서비스가 붙을 시간을 충분히 준다.")]
        public float reinitDelay = 1.0f;

        [Tooltip("토글 반복 횟수. 서비스가 늦게 붙는 경우 대비해 여러 번 토글한다.")]
        public int toggleCount = 3;

        [Tooltip("토글 사이 간격 (초).")]
        public float toggleInterval = 0.8f;

        IEnumerator Start()
        {
            if (!autoReinitOnStart) yield break;
            yield return new WaitForSeconds(reinitDelay);

            int total = Mathf.Max(1, toggleCount);
            for (int i = 0; i < total; i++)
            {
                yield return ReinitOnce();
                if (i < total - 1)
                    yield return new WaitForSeconds(toggleInterval);
            }

            Debug.Log($"[LeapReinit] ServiceProvider 재초기화 {total}회 완료 (delay={reinitDelay}s)");
        }

        /// <summary>ServiceProvider + Hand 모델을 한 번 disable→enable 토글한다.</summary>
        IEnumerator ReinitOnce()
        {
            // 1) ServiceProvider 토글
            var providers = FindObjectsByType<LeapServiceProvider>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var lp in providers) if (lp != null) lp.enabled = false;

            // 2) Hand 시각화 GameObject 토글 (HandBinder, HandModelBase 도 OnEnable 다시 돌아가게)
            var handGOs = new List<GameObject>();
            foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (t == null) continue;
                if (t.name.StartsWith("Generic Hand_") || t.name == "GhostHands")
                {
                    handGOs.Add(t.gameObject);
                    t.gameObject.SetActive(false);
                }
            }

            yield return null;  // 한 프레임 대기
            yield return null;  // 안전 마진

            // 3) 다시 enable (역순)
            foreach (var go in handGOs) if (go != null) go.SetActive(true);
            foreach (var lp in providers) if (lp != null) lp.enabled = true;
        }

        /// <summary>인스펙터/외부에서 수동으로 즉시 1회 재초기화 트리거.</summary>
        [ContextMenu("Reinit Now")]
        public void ReinitNow()
        {
            StartCoroutine(ReinitOnce());
        }
    }
}
