using System;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using Hanok.Managers;

namespace Hanok.Camera
{
    /// <summary>
    /// Cinemachine Virtual Camera 배열을 관리하며
    /// <see cref="GameManager.HanokState"/>에 따라 활성 카메라를 전환하는 매니저.
    ///
    /// <para>
    /// <b>작동 원리:</b> Cinemachine은 Priority가 가장 높은
    /// <see cref="CinemachineCamera"/>를 자동으로 활성 카메라로 선택한다.
    /// </para>
    ///
    /// <para>
    /// <b>부드러운 전환 설정:</b> CinemachineBrain → Default Blend → Custom Curve → EaseInOut.
    /// 또는 CinemachineBlenderSettings 에셋을 08.Settings에 생성하여 개별 블렌드 곡선 지정.
    /// </para>
    /// </summary>
    public class CameraManager : MonoBehaviour
    {
        // ──────────────────────────────────────────────
        // Inner Types
        // ──────────────────────────────────────────────

        [Serializable]
        public struct StateCameraEntry
        {
            [Tooltip("이 카메라가 활성화될 게임 상태.")]
            public GameManager.HanokState state;

            [Tooltip("해당 상태에서 활성화할 CinemachineCamera.")]
            public CinemachineCamera virtualCamera;
        }

        // ──────────────────────────────────────────────
        // Constants
        // ──────────────────────────────────────────────

        private const int ActivePriority   = 20;
        private const int InactivePriority = 0;

        // ──────────────────────────────────────────────
        // Inspector Fields
        // ──────────────────────────────────────────────

        [Header("카메라 매핑")]
        [Tooltip("각 HanokState에 대응하는 CinemachineCamera를 등록한다.")]
        [SerializeField] private StateCameraEntry[] stateCameraMap;

        [Header("기본 블렌드 시간 참고값 (초)")]
        [SerializeField] 
        //private float defaultBlendDuration = 1.2f;

        // ──────────────────────────────────────────────
        // Runtime State
        // ──────────────────────────────────────────────

        private Dictionary<GameManager.HanokState, CinemachineCamera> _cameraLookup;
        private CinemachineCamera _activeCamera;

        // ──────────────────────────────────────────────
        // Unity Lifecycle
        // ──────────────────────────────────────────────

        private void Awake()
        {
            BuildLookupTable();
        }

        private void OnEnable()
        {
            GameManager.OnStateChanged += SwitchCamera;
        }

        private void OnDisable()
        {
            GameManager.OnStateChanged -= SwitchCamera;
        }

        private void Start()
        {
            if (GameManager.Instance != null)
                SwitchCamera(GameManager.Instance.CurrentState);
        }

        // ──────────────────────────────────────────────
        // Public API
        // ──────────────────────────────────────────────

        /// <summary>
        /// 지정 상태에 매핑된 Virtual Camera를 활성화한다.
        /// <see cref="GameManager.OnStateChanged"/> 이벤트에 자동으로 연결된다.
        /// </summary>
        public void SwitchCamera(GameManager.HanokState newState)
        {
            if (!_cameraLookup.TryGetValue(newState, out CinemachineCamera target))
            {
                Debug.LogWarning($"[CameraManager] 상태 '{newState}'에 매핑된 카메라가 없습니다.");
                return;
            }

            if (target == _activeCamera) return;

            foreach (var entry in stateCameraMap)
                if (entry.virtualCamera != null)
                    entry.virtualCamera.Priority = InactivePriority;

            target.Priority = ActivePriority;
            _activeCamera   = target;

            Debug.Log($"[CameraManager] 카메라 전환 → {target.name} (State: {newState})");
        }

        /// <summary>이름으로 카메라를 직접 활성화한다. 연출 컷 등 임시 전환용.</summary>
        public void SwitchCameraByName(string cameraName)
        {
            foreach (var entry in stateCameraMap)
            {
                if (entry.virtualCamera != null && entry.virtualCamera.name == cameraName)
                {
                    foreach (var e in stateCameraMap)
                        if (e.virtualCamera != null)
                            e.virtualCamera.Priority = InactivePriority;

                    entry.virtualCamera.Priority = ActivePriority;
                    _activeCamera = entry.virtualCamera;
                    return;
                }
            }
            Debug.LogWarning($"[CameraManager] '{cameraName}' 카메라를 찾을 수 없습니다.");
        }

        // ──────────────────────────────────────────────
        // Private
        // ──────────────────────────────────────────────

        private void BuildLookupTable()
        {
            _cameraLookup = new Dictionary<GameManager.HanokState, CinemachineCamera>(stateCameraMap.Length);

            foreach (var entry in stateCameraMap)
            {
                if (entry.virtualCamera == null)
                {
                    Debug.LogWarning($"[CameraManager] 상태 '{entry.state}'에 카메라가 할당되지 않았습니다.");
                    continue;
                }
                if (_cameraLookup.ContainsKey(entry.state))
                {
                    Debug.LogWarning($"[CameraManager] 상태 '{entry.state}'에 카메라가 중복 등록되었습니다.");
                    continue;
                }
                _cameraLookup[entry.state] = entry.virtualCamera;
                entry.virtualCamera.Priority = InactivePriority;
            }
        }
    }
}
