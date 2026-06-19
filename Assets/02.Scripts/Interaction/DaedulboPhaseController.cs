using System.Collections;
using Leap;
using UnityEngine;

namespace Hanok.Interaction
{
    /// <summary>
    /// 대들보(大樑) 거치 페이즈 — "양손으로 받쳐 가운데 시소 균형 맞추며 내려 안착".
    ///
    /// - 손이 없으면 대들보 조각(___4_4)이 안착 위치 살짝 위에서 둥둥 떠 있다(hover).
    /// - 양손으로 받치면 손에 붙지 않고, 손을 내린 만큼 대들보 "가운데를 중심으로" 무겁게 내려온다.
    /// - 좌/우 손 높이 차이로 대들보가 가운데를 축으로 시소처럼 기운다 → 양손을 수평으로 맞춰 균형.
    /// - 안착 높이 + 수평(균형)이 맞으면 정위치에 딱 안착 → 나머지 조각 등장 → 다음 페이즈.
    /// - 손을 놓으면 다시 둥둥 떠오른다.
    ///
    /// 회전축은 대들보 "기하 중심"(렌더러 bounds 중심). transform pivot이 멀리 떨어져 있어도
    /// 중심 기준으로 회전/이동하도록 수학적으로 보정(리페어런트 없음).
    /// ※느낌 값은 전부 인스펙터 노출 = 현장/라이브 튜닝.
    /// </summary>
    [DisallowMultipleComponent]
    public class DaedulboPhaseController : MonoBehaviour
    {
        [Header("Refs")]
        [Tooltip("받쳐 내릴 대들보 조각 (hanok_final/대들보/___4_4).")]
        public Transform targetBeam;
        [Tooltip("성공 후 서서히 드러낼 나머지 대들보 조각들.")]
        public Transform[] otherBeams;
        [Tooltip("립모션 Provider. 비우면 자동 검색.")]
        public LeapProvider leapProvider;
        [Tooltip("립모션 없을 때 디버그용 왼/오른손 대용 Transform(선택).")]
        public Transform leftHandOverride;
        public Transform rightHandOverride;

        [Header("Camera")]
        [Tooltip("진입 시 전환할 카메라 이름(CameraManager.SwitchCameraByName).")]
        public string cameraName = "VC_Daedulbo";

        [Header("Float / Hover (손 없을 때 둥둥)")]
        [Tooltip("안착 위치보다 이만큼(월드 m) 위에서 시작/복귀.")]
        public float floatHeight = 3f;
        [Tooltip("둥둥 진폭(m)/주기(Hz).")]
        public float hoverAmplitude = 0.4f;
        public float hoverFrequency = 0.7f;
        [Tooltip("손 놓았을 때 다시 떠오르는 속도.")]
        public float refloatSpeed = 2.5f;

        [Header("받치기 / 하강")]
        [Tooltip("받치기로 인정할 최소 grasp(0~1). 0이면 손만 보이면 인정.")]
        public float graspThreshold = 0.3f;
        [Tooltip("양손 평균을 이만큼(m) 내리면 안착 높이까지 내려옴.")]
        public float descentHandRange = 0.35f;
        [Tooltip("대들보가 목표 높이를 따라오는 지연(작을수록 묵직).")]
        public float descentLag = 4f;

        [Header("시소 균형 (가운데 중심)")]
        [Tooltip("좌우 손 높이차(m)당 기울기(도).")]
        public float tiltSensitivity = 80f;
        [Tooltip("최대 기울기(도).")]
        public float maxTiltDeg = 20f;
        [Tooltip("시소 회전축(대들보 로컬). ___4_4은 길이가 X축 → Z축이 시소.")]
        public Vector3 seesawLocalAxis = new Vector3(0f, 0f, 1f);
        [Tooltip("기울기 반응 속도.")]
        public float tiltLerp = 8f;

        [Header("안착 / 진행")]
        [Tooltip("안착 높이 허용 오차(m).")]
        public float snapHeightTolerance = 0.25f;
        [Tooltip("안착 허용 기울기(도). 이보다 수평이어야 성공.")]
        public float levelTolerance = 5f;
        [Tooltip("안착으로 인정하기까지 정위치+수평 유지 시간(초).")]
        public float settleHoldTime = 0.4f;
        [Tooltip("정렬이 순간 빗나갈 때 안착 타이머를 깎는 속도 배수(0=즉시 리셋, 1=빗나간 시간만큼, 2=2배 빨리). 손 트래킹 떨림에 관대해져 진행이 덜 끊긴다.")]
        public float settleDecayRate = 2f;
        [Tooltip("안착 스냅 시간(초).")]
        public float snapDuration = 0.35f;
        [Tooltip("나머지 조각이 하나씩 드러나는 간격(초).")]
        public float revealStagger = 0.22f;
        public bool autoAdvance = true;
        public float advanceDelay = 1.2f;

        [Header("Sound")]
        [Tooltip("대들보가 정위치에 스냅(안착) 완료될 때 재생할 효과음 AudioSource (대들보자동적층).")]
        public AudioSource beamSnapSound;
        [Tooltip("대들보 스냅 완료 효과음 클립.")]
        public AudioClip beamSnapClip;
        [Range(0f, 3f)]
        [Tooltip("대들보 스냅 완료음 볼륨(1 초과면 증폭).")]
        public float beamSnapVolume = 1.5f;

        [Header("Debug")]
        public bool logState = true;

        // runtime
        private bool _phaseActive, _cached, _advancing;
        private Vector3 _seatPos; private Quaternion _seatRot;
        private Vector3 _geomCenterSeat; private Vector3 _localGeomOffset;
        private float _floatCenterY, _seatCenterY;
        private float _centerY, _centerYSmooth, _angle;
        private float _settleTimer;

        private void Awake()
        {
            if (leapProvider == null) leapProvider = FindAnyObjectByType<LeapProvider>();
        }

        private void OnEnable()
        {
            _phaseActive = true; _cached = false; _advancing = false; _settleTimer = 0f; _angle = 0f;

            // 나머지 조각 숨김 (대들보 그룹이 곧 공개돼도 이들은 꺼둔다)
            if (otherBeams != null)
                foreach (var b in otherBeams) if (b != null) b.gameObject.SetActive(false);

            // 카메라 전환 (명시적)
            var cm = FindAnyObjectByType<Hanok.Camera.CameraManager>();
            if (cm != null && !string.IsNullOrEmpty(cameraName)) cm.SwitchCameraByName(cameraName);
            else if (logState && cm == null) Debug.LogWarning("[DaedulboPhase] CameraManager 못 찾음 — 카메라 전환 스킵");
        }

        private void OnDisable()
        {
            // 안전: 안착 위치 복원 + 나머지 활성(다음 페이즈엔 다 보이게)
            if (_cached && targetBeam != null) { targetBeam.position = _seatPos; targetBeam.rotation = _seatRot; }
            if (otherBeams != null)
                foreach (var b in otherBeams) if (b != null) b.gameObject.SetActive(true);
            _phaseActive = false;
        }

        private void LateUpdate()
        {
            if (Hanok.UI.PhaseIntroController.IsIntroActive) return; // 인트로 타이틀 동안 입력 차단
            if (!_phaseActive || targetBeam == null) return;
            if (!targetBeam.gameObject.activeInHierarchy) return; // 공개 전 대기
            if (GuideInputGate.IsLocked) return;

            if (!_cached) CacheSeat();
            if (_advancing) return;

            bool hands = TryHands(out float lY, out float rY, out bool grasped);
            bool supporting = hands && grasped;

            float targetCenterY, targetAngle;
            if (supporting)
            {
                // 손을 startY 대비 내린 만큼 안착 높이까지 (가운데 중심으로 내려옴)
                if (_startAvgY == 0f) _startAvgY = (lY + rY) * 0.5f; // 받치기 시작 첫 프레임에 기준 높이 캡처(안착 타이머와 무관)
                float avg = (lY + rY) * 0.5f;
                float prog = Mathf.Clamp01((_startAvgY - avg) / Mathf.Max(0.01f, descentHandRange));
                targetCenterY = Mathf.Lerp(_floatCenterY, _seatCenterY, prog);
                targetAngle = Mathf.Clamp((lY - rY) * tiltSensitivity, -maxTiltDeg, maxTiltDeg);
            }
            else
            {
                _startAvgY = 0f;
                targetCenterY = _floatCenterY;   // 손 놓으면 다시 떠오름
                targetAngle = 0f;
            }

            _centerY = supporting
                ? targetCenterY
                : Mathf.MoveTowards(_centerY, targetCenterY, refloatSpeed * Time.deltaTime);
            _centerYSmooth = Mathf.Lerp(_centerYSmooth, _centerY, Time.deltaTime * descentLag);
            _angle = Mathf.Lerp(_angle, targetAngle, Time.deltaTime * tiltLerp);

            float bob = supporting ? 0f : Mathf.Sin(Time.time * hoverFrequency * Mathf.PI * 2f) * hoverAmplitude;
            ApplyPose(_centerYSmooth + bob, _angle);

            // 안착 판정: 정위치(높이) + 수평 유지
            bool atSeat = Mathf.Abs(_centerYSmooth - _seatCenterY) <= snapHeightTolerance;
            bool level = Mathf.Abs(_angle) <= levelTolerance;
            if (supporting && atSeat && level)
            {
                _settleTimer += Time.deltaTime;
                if (_settleTimer >= settleHoldTime) StartCoroutine(SnapAndFinish());
            }
            // 순간적인 트래킹 떨림으로 한 프레임 빗나가도 진행도를 0으로 날리지 않고 천천히 깎는다(유예).
            else _settleTimer = Mathf.Max(0f, _settleTimer - Time.deltaTime * settleDecayRate);
        }

        private float _startAvgY;

        private void CacheSeat()
        {
            _seatPos = targetBeam.position; _seatRot = targetBeam.rotation;
            // 기하 중심 = 모든 자식 렌더러 bounds 합
            Bounds b = default; bool has = false;
            foreach (var r in targetBeam.GetComponentsInChildren<Renderer>(true))
            {
                if (!has) { b = r.bounds; has = true; } else b.Encapsulate(r.bounds);
            }
            _geomCenterSeat = has ? b.center : _seatPos;
            _localGeomOffset = Quaternion.Inverse(_seatRot) * (_geomCenterSeat - _seatPos);
            _seatCenterY = _geomCenterSeat.y;
            _floatCenterY = _seatCenterY + floatHeight;
            _centerY = _floatCenterY; _centerYSmooth = _floatCenterY;
            _cached = true;
            if (logState) Debug.Log($"[DaedulboPhase] cache: geomCenter={_geomCenterSeat:F2} floatY={_floatCenterY:F2} seatY={_seatCenterY:F2}");
        }

        // 기하 중심을 targetCenterY/축회전 angle에 맞춰 배치 (중심 기준 회전)
        private void ApplyPose(float centerY, float angle)
        {
            Quaternion R = _seatRot * Quaternion.AngleAxis(angle, seesawLocalAxis.normalized);
            Vector3 targetCenter = new Vector3(_geomCenterSeat.x, centerY, _geomCenterSeat.z);
            targetBeam.rotation = R;
            targetBeam.position = targetCenter - R * _localGeomOffset;
        }

        private IEnumerator SnapAndFinish()
        {
            if (_advancing) yield break;
            _advancing = true;
            if (logState) Debug.Log("[DaedulboPhase] 정위치+수평 → 안착 스냅");

            Vector3 fromP = targetBeam.position; Quaternion fromR = targetBeam.rotation;
            float t = 0f;
            while (t < snapDuration)
            {
                t += Time.deltaTime;
                float u = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / snapDuration));
                targetBeam.position = Vector3.Lerp(fromP, _seatPos, u);
                targetBeam.rotation = Quaternion.Slerp(fromR, _seatRot, u);
                yield return null;
            }
            targetBeam.position = _seatPos; targetBeam.rotation = _seatRot;
            // 대들보 스냅(안착) 완료 — 효과음 (대들보자동적층).
            if (beamSnapClip != null && beamSnapSound != null)
                beamSnapSound.PlayOneShot(beamSnapClip, beamSnapVolume);
            if (Hanok.Managers.EffectManager.Instance != null)
                Hanok.Managers.EffectManager.Instance.PlayHammerEffect(_geomCenterSeat, 3f);

            // 나머지 조각 서서히 등장
            if (otherBeams != null)
                foreach (var b in otherBeams)
                {
                    if (b == null) continue;
                    b.gameObject.SetActive(true);
                    if (Hanok.Managers.EffectManager.Instance != null)
                        Hanok.Managers.EffectManager.Instance.PlayHammerEffect(b.position, 1.5f);
                    if (revealStagger > 0f) yield return new WaitForSeconds(revealStagger);
                }
            if (logState) Debug.Log("[DaedulboPhase] 나머지 대들보 등장 완료 → 다음 페이즈");

            if (autoAdvance)
            {
                if (advanceDelay > 0f) yield return new WaitForSeconds(advanceDelay);
                if (ScenarioManager.Instance != null) ScenarioManager.Instance.AdvancePhase();
            }
        }

        private bool TryHands(out float leftY, out float rightY, out bool grasped)
        {
            leftY = rightY = 0f; grasped = false;
            if (GuideInputGate.IsLocked) return false;

            Vector3 lp = Vector3.zero, rp = Vector3.zero; float lg = 0f, rg = 0f; bool hasL = false, hasR = false;
            var frame = leapProvider != null ? leapProvider.CurrentFrame : null;
            if (frame != null && frame.Hands != null)
                foreach (var h in frame.Hands)
                {
                    if (h.IsLeft && !hasL) { lp = h.PalmPosition; lg = h.GrabStrength; hasL = true; }
                    else if (!h.IsLeft && !hasR) { rp = h.PalmPosition; rg = h.GrabStrength; hasR = true; }
                }
            if (!hasL && leftHandOverride != null && leftHandOverride.gameObject.activeInHierarchy) { lp = leftHandOverride.position; lg = 1f; hasL = true; }
            if (!hasR && rightHandOverride != null && rightHandOverride.gameObject.activeInHierarchy) { rp = rightHandOverride.position; rg = 1f; hasR = true; }
            if (!hasL || !hasR) return false;
            leftY = lp.y; rightY = rp.y;
            grasped = lg >= graspThreshold && rg >= graspThreshold;
            return true;
        }
    }
}
