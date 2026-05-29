using System.Collections;
using UnityEngine;
using Leap;

namespace Hanok.Managers
{
    /// <summary>
    /// 씬 진입 시 LeapServiceProvider 를 강제로 재초기화 (disable → enable).
    /// 이전 씬에서 LoadScene 으로 인한 race condition 때문에 init 이 망가진 경우 복구.
    /// </summary>
    [DisallowMultipleComponent]
    public class LeapReinitOnSceneLoad : MonoBehaviour
    {
        [Tooltip("ON: Start 직후 자동 재초기화.")]
        public bool autoReinitOnStart = true;

        [Tooltip("재초기화 지연 (초).")]
        public float reinitDelay = 0.2f;

        IEnumerator Start()
        {
            if (!autoReinitOnStart) yield break;
            yield return new WaitForSeconds(reinitDelay);

            // 1) ServiceProvider 토글
            var providers = FindObjectsByType<LeapServiceProvider>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var lp in providers) if (lp != null) lp.enabled = false;

            // 2) Hand 시각화 GameObject 토글 (HandBinder, HandModelBase 도 OnEnable 다시 도라가게)
            var handGOs = new System.Collections.Generic.List<GameObject>();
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

            Debug.Log($"[LeapReinit] ServiceProvider {providers.Length}개 + Hand 모델 {handGOs.Count}개 재초기화 완료");
        }
    }
}
