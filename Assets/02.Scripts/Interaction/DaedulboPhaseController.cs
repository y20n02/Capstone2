using System.Collections;
using UnityEngine;

namespace Hanok.Interaction
{
    /// <summary>
    /// 대들보(大樑) 거치 페이즈 컨트롤러. JuduPhaseController와 동일 패턴:
    /// 실제 대들보 부재를 페이즈 진입 시 최종(안착) 위치에서 살짝 내린 "시작 위치"로 두고,
    /// 사용자가 <see cref="BeamLiftInteraction"/>으로 양손 받쳐 들어올려 기둥 머리에 안착시킨다.
    /// 완료(안착 또는 먹글씨까지) → 안착 위치 확정 후 ScenarioManager.AdvancePhase()로 다음 단계.
    ///
    /// 안전 설계:
    /// - 이 컴포넌트가 붙은 GameObject는 평소 비활성. Daedulbo 페이즈 activateOnEnter로만 켜짐.
    ///   (켜져 있지 않으면 BeamLift도 손을 감시하지 않아 완성 구조의 보를 잘못 붙잡지 않음.)
    /// - OnDisable에서 대들보를 안착 위치로 강제 복원(중간 이탈/실패 시에도 구조 보존).
    /// </summary>
    [DisallowMultipleComponent]
    public class DaedulboPhaseController : MonoBehaviour
    {
        [Header("Refs")]
        [Tooltip("들어올릴 대들보 Transform (보통 hanok_final/대들보). BeamLift.beamTransform와 동일 대상.")]
        public Transform beam;
        [Tooltip("대들보 들어올리기 인터랙션. 비우면 같은 GameObject에서 자동 검색.")]
        public BeamLiftInteraction beamLift;

        [Header("Start Pose")]
        [Tooltip("페이즈 진입 시 대들보를 최종 안착 위치에서 이만큼(m, 월드) 아래로 내려 시작. 사용자가 위로 들어올림.")]
        public float liftStartDrop = 0.6f;

        [Header("Advance")]
        [Tooltip("완료 시 자동으로 다음 페이즈(Soro)로 진행.")]
        public bool autoAdvanceOnComplete = true;
        [Tooltip("완료 후 다음 페이즈까지 대기(초). 여운.")]
        public float advanceDelay = 1.2f;
        [Tooltip("true면 안착 즉시(onBeamSeated) 진행. false면 먹글씨까지(onInscriptionComplete) 후 진행.")]
        public bool advanceOnSeated = false;

        [Header("Debug")]
        public bool logState = true;

        private Vector3 _seatWorldPos;
        private Quaternion _seatWorldRot;
        private bool _cached;
        private bool _advancing;

        private void Awake()
        {
            if (beamLift == null) beamLift = GetComponent<BeamLiftInteraction>();
            CacheSeat();
        }

        private void CacheSeat()
        {
            // 최초 1회 — 이 시점 대들보는 씬 기본(=최종 안착) 위치.
            if (beam != null && !_cached)
            {
                _seatWorldPos = beam.position;
                _seatWorldRot = beam.rotation;
                _cached = true;
            }
        }

        private void OnEnable()
        {
            CacheSeat();
            _advancing = false;

            // 대들보를 시작(낮은) 위치로 — 사용자가 들어올림.
            if (beam != null && _cached)
            {
                beam.position = _seatWorldPos - Vector3.up * liftStartDrop;
                beam.rotation = _seatWorldRot;
                if (logState)
                    Debug.Log($"[DaedulboPhase] 진입 — 대들보 시작 위치로 내림 (drop={liftStartDrop}m). seatY={_seatWorldPos.y:F2} startY={beam.position.y:F2}");
            }

            if (beamLift != null)
            {
                beamLift.onBeamSeated.RemoveListener(OnSeated);
                beamLift.onInscriptionComplete.RemoveListener(OnInscription);
                beamLift.onBeamSeated.AddListener(OnSeated);
                beamLift.onInscriptionComplete.AddListener(OnInscription);
            }
            else if (logState) Debug.LogWarning("[DaedulboPhase] beamLift 참조 없음 — 완료 진행 훅 미연결.");
        }

        private void OnDisable()
        {
            if (beamLift != null)
            {
                beamLift.onBeamSeated.RemoveListener(OnSeated);
                beamLift.onInscriptionComplete.RemoveListener(OnInscription);
            }
            // 안전: 페이즈 이탈 시 대들보 안착 위치 복원.
            if (beam != null && _cached)
            {
                beam.position = _seatWorldPos;
                beam.rotation = _seatWorldRot;
            }
        }

        private void OnSeated()
        {
            if (advanceOnSeated) TryAdvance("onBeamSeated");
        }

        private void OnInscription()
        {
            if (!advanceOnSeated) TryAdvance("onInscriptionComplete");
        }

        private void TryAdvance(string via)
        {
            if (_advancing || !autoAdvanceOnComplete) return;
            _advancing = true;
            if (logState) Debug.Log($"[DaedulboPhase] 완료({via}) → {advanceDelay}s 후 AdvancePhase");
            StartCoroutine(AdvanceAfter());
        }

        private IEnumerator AdvanceAfter()
        {
            // 안착 위치 확정(스냅 미세오차 보정).
            if (beam != null && _cached)
            {
                beam.position = _seatWorldPos;
                beam.rotation = _seatWorldRot;
            }
            if (advanceDelay > 0f) yield return new WaitForSeconds(advanceDelay);
            if (ScenarioManager.Instance != null) ScenarioManager.Instance.AdvancePhase();
            else if (logState) Debug.LogWarning("[DaedulboPhase] ScenarioManager.Instance 없음 — 진행 불가.");
        }
    }
}
