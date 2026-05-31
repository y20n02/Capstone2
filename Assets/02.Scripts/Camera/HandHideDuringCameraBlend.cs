using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

namespace Hanok.Camera
{
    /// <summary>
    /// 카메라 전환(Cinemachine 블렌드) 동안 지정한 손/메뉴 루트를 숨긴다.
    /// 전환 중 손이 화면에서 날뛰어 지저분해 보이는 것 방지. 블렌드가 끝나면 자동 복구.
    ///
    /// 동작: 매 LateUpdate에서 CinemachineBrain.IsBlending 확인 →
    ///   블렌드 시작 시 hideRoots를 SetActive(false), 블렌드 종료 시 끈 것만 다시 SetActive(true).
    /// hideRoots에 손 루트(GhostHands)를 넣으면 하위 손 전체가 한 번에 사라진다(부모가 꺼지면
    /// 자식의 HandEnableDisable이 되살리지 못하므로 전환 내내 안정적으로 숨김).
    /// </summary>
    [DefaultExecutionOrder(10000)]
    public class HandHideDuringCameraBlend : MonoBehaviour
    {
        [Tooltip("CinemachineBrain. 비우면 Camera.main / 씬에서 자동 탐색.")]
        public CinemachineBrain brain;

        [Tooltip("전환 중 숨길 루트들 (예: GhostHands, Attachment Hand Menu).")]
        public GameObject[] hideRoots;

        [Tooltip("이 시간(초) 미만의 아주 짧은 블렌드는 숨기지 않음. 0이면 모든 블렌드에 적용.")]
        public float minBlendDurationToHide = 0f;

        [Tooltip("로그 출력.")]
        public bool logTransitions = false;

        private readonly List<GameObject> _hidden = new List<GameObject>();
        private bool _isHidden;

        private void Awake()
        {
            if (brain == null)
            {
                var cam = UnityEngine.Camera.main;
                if (cam != null) brain = cam.GetComponent<CinemachineBrain>();
                if (brain == null) brain = FindAnyObjectByType<CinemachineBrain>();
            }
        }

        private void LateUpdate()
        {
            if (brain == null) return;

            bool blending = brain.IsBlending;

            // 아주 짧은 컷(블렌드 시간 < 임계값)은 무시.
            if (blending && minBlendDurationToHide > 0f)
            {
                var active = brain.ActiveBlend;
                if (active != null && active.Duration < minBlendDurationToHide)
                    blending = false;
            }

            if (blending)
            {
                if (!_isHidden) BeginHide();
            }
            else if (_isHidden)
            {
                EndHide();
            }
        }

        private void BeginHide()
        {
            _isHidden = true;
            _hidden.Clear();

            if (hideRoots != null)
            {
                foreach (var go in hideRoots)
                {
                    if (go == null || !go.activeSelf) continue;
                    go.SetActive(false);
                    _hidden.Add(go);
                }
            }

            if (logTransitions) Debug.Log($"[HandHide] 카메라 전환 시작 — 손 숨김 ({_hidden.Count}개)");
        }

        private void EndHide()
        {
            _isHidden = false;
            for (int i = 0; i < _hidden.Count; i++)
                if (_hidden[i] != null) _hidden[i].SetActive(true);

            if (logTransitions) Debug.Log($"[HandHide] 전환 완료 — 손 복구 ({_hidden.Count}개)");
            _hidden.Clear();
        }

        private void OnDisable()
        {
            // 컴포넌트/씬 종료 시 숨긴 것 복구 — 영구히 꺼진 채 남지 않게.
            if (_isHidden) EndHide();
        }
    }
}
