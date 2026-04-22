using System;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using Hanok.Managers;

namespace Hanok.Camera
{
    /// <summary>
    /// Cinemachine Virtual Camera 배열을 관리하는 매니저.
    ///
    /// <para><b>두 가지 매핑을 지원한다:</b></para>
    /// <list type="bullet">
    ///   <item>stateCameraMap  — GameManager.HanokState 기준 (전역 상태)</item>
    ///   <item>phaseCameraMap  — ScenarioManager.ScenarioPhase 기준 (세부 단계)</item>
    /// </list>
    /// Phase 매핑이 등록된 Phase에서는 Phase 카메라가 우선 적용된다.
    /// Phase가 끝나면 이전 State 카메라로 자동 복귀한다.
    ///
    /// <para>
    /// <b>부드러운 전환:</b> CinemachineBrain → Default Blend → EaseInOut.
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

        [Serializable]
        public struct PhaseCameraEntry
        {
            [Tooltip("이 카메라가 활성화될 시나리오 Phase.")]
            public ScenarioManager.ScenarioPhase phase;
            [Tooltip("해당 Phase에서 활성화할 CinemachineCamera.")]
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

        [Header("State 카메라 매핑 (전역 상태)")]
        [Tooltip("각 HanokState에 대응하는 CinemachineCamera를 등록한다.")]
        [SerializeField] private StateCameraEntry[] stateCameraMap;

        [Header("Phase 카메라 매핑 (세부 단계 — 등록된 Phase만 전환)")]
        [Tooltip("특정 Phase에서만 쓸 전용 카메라. 보아지 단계 클로즈업 등.")]
        [SerializeField] private PhaseCameraEntry[] phaseCameraMap;

        // ──────────────────────────────────────────────
        // Runtime State
        // ──────────────────────────────────────────────

        private Dictionary<GameManager.HanokState, CinemachineCamera> _stateLookup;
        private Dictionary<ScenarioManager.ScenarioPhase, CinemachineCamera> _phaseLookup;
        private CinemachineCamera _activeCamera;

        // ──────────────────────────────────────────────
        // Unity Lifecycle
        // ──────────────────────────────────────────────

        private void Awake()
        {
            BuildLookupTables();
        }

        private void OnEnable()
        {
            GameManager.OnStateChanged += OnStateChanged;
            if (ScenarioManager.Instance != null)
                ScenarioManager.OnPhaseChanged += OnPhaseChanged;
        }

        private void OnDisable()
        {
            GameManager.OnStateChanged -= OnStateChanged;
            ScenarioManager.OnPhaseChanged -= OnPhaseChanged;
        }

        private void Start()
        {
            // ScenarioManager 구독 (Awake 타이밍 문제 대비)
            ScenarioManager.OnPhaseChanged += OnPhaseChanged;

            if (GameManager.Instance != null)
                OnStateChanged(GameManager.Instance.CurrentState);
        }

        // ──────────────────────────────────────────────
        // Public API
        // ──────────────────────────────────────────────

        /// <summary>HanokState에 매핑된 카메라로 전환. OnStateChanged 이벤트에 자동 연결.</summary>
        public void OnStateChanged(GameManager.HanokState newState)
        {
            if (!_stateLookup.TryGetValue(newState, out CinemachineCamera target))
            {
                Debug.LogWarning($"[CameraManager] State '{newState}'에 매핑된 카메라가 없습니다.");
                return;
            }
            Activate(target);
            Debug.Log($"[CameraManager] 카메라 전환 → {target.name} (State: {newState})");
        }

        /// <summary>
        /// ScenarioPhase에 매핑된 카메라로 전환.
        /// 등록되지 않은 Phase면 현재 카메라를 유지한다.
        /// </summary>
        public void OnPhaseChanged(ScenarioManager.ScenarioPhase newPhase)
        {
            if (!_phaseLookup.TryGetValue(newPhase, out CinemachineCamera target))
                return; // 이 Phase에 전용 카메라 없음 → 유지

            Activate(target);
            Debug.Log($"[CameraManager] 카메라 전환 → {target.name} (Phase: {newPhase})");
        }

        /// <summary>이름으로 카메라를 직접 활성화한다. 연출 컷 등 임시 전환용.
        /// 매핑에 등록되지 않은 VCam도 씬 전체에서 찾아 활성화한다.</summary>
        public void SwitchCameraByName(string cameraName)
        {
            string normalizedTarget = NormalizeCameraName(cameraName);

            // 1) 등록된 매핑에서 먼저 검색
            foreach (var entry in stateCameraMap)
            {
                if (entry.virtualCamera != null && NormalizeCameraName(entry.virtualCamera.name) == normalizedTarget)
                { Activate(entry.virtualCamera); return; }
            }
            foreach (var entry in phaseCameraMap)
            {
                if (entry.virtualCamera != null && NormalizeCameraName(entry.virtualCamera.name) == normalizedTarget)
                { Activate(entry.virtualCamera); return; }
            }

            // 2) 씬 전체에서 직접 검색 (Phase당 VCam이 여러 개인 경우 대응)
            var allVCams = FindObjectsByType<CinemachineCamera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var vcam in allVCams)
            {
                if (vcam != null && NormalizeCameraName(vcam.name) == normalizedTarget)
                { Activate(vcam); return; }
            }

            Debug.LogWarning($"[CameraManager] '{cameraName}' 카메라를 찾을 수 없습니다.");
        }

        // ──────────────────────────────────────────────
        // Private
        // ──────────────────────────────────────────────

        private static string NormalizeCameraName(string cameraName)
        {
            if (string.IsNullOrWhiteSpace(cameraName))
                return string.Empty;

            cameraName = cameraName.Trim();
            int duplicateSuffixIndex = cameraName.IndexOf(" (", StringComparison.Ordinal);
            if (duplicateSuffixIndex >= 0 && cameraName.EndsWith(")", StringComparison.Ordinal))
                cameraName = cameraName.Substring(0, duplicateSuffixIndex);

            return cameraName.Trim();
        }

        private void Activate(CinemachineCamera target)
        {
            if (target == _activeCamera) return;

            // 매핑에 등록된 VCam 전부 Inactive
            foreach (var e in stateCameraMap)
                if (e.virtualCamera != null) e.virtualCamera.Priority = InactivePriority;
            foreach (var e in phaseCameraMap)
                if (e.virtualCamera != null) e.virtualCamera.Priority = InactivePriority;

            // 매핑 바깥의 이전 활성 카메라도 Inactive로 내려야 한다
            if (_activeCamera != null && _activeCamera != target)
                _activeCamera.Priority = InactivePriority;

            target.Priority = ActivePriority;
            _activeCamera   = target;
        }

        private void BuildLookupTables()
        {
            _stateLookup = new Dictionary<GameManager.HanokState, CinemachineCamera>();
            foreach (var entry in stateCameraMap)
            {
                if (entry.virtualCamera == null) continue;
                if (_stateLookup.ContainsKey(entry.state)) continue;
                _stateLookup[entry.state] = entry.virtualCamera;
                entry.virtualCamera.Priority = InactivePriority;
            }

            _phaseLookup = new Dictionary<ScenarioManager.ScenarioPhase, CinemachineCamera>();
            foreach (var entry in phaseCameraMap)
            {
                if (entry.virtualCamera == null) continue;
                if (_phaseLookup.ContainsKey(entry.phase)) continue;
                _phaseLookup[entry.phase] = entry.virtualCamera;
                entry.virtualCamera.Priority = InactivePriority;
            }
        }
    }
}
