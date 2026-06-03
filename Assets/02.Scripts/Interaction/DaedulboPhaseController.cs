using System.Collections;
using System.Collections.Generic;
using Leap;
using UnityEngine;

namespace Hanok.Interaction
{
    /// <summary>
    /// 대들보(大樑) 거치 페이즈 — "받쳐 균형 맞추며 내리기만".
    ///
    /// 흐름:
    /// 1) 진입 시 타깃 대들보 조각(targetBeam) 하나만 안착 위치보다 살짝 위에 떠서 둥둥(hover). 나머지 조각(otherBeams)은 숨김.
    /// 2) 사용자가 양손으로 받치면(손에 붙지 않음) — 손을 아래로 내린 만큼 대들보가 묵직하게(lag) 아래로 내려감(내리기만, 위로는 안 됨).
    /// 3) 양손 높이 차이로 대들보가 좌우로 기욺 → 사용자가 균형(수평)을 맞춰야 함.
    /// 4) 주두 높이까지 내려오고 + 수평이면 안착(snap) 성공.
    /// 5) 성공 시 숨겨둔 나머지 대들보 조각들이 서서히 드러나고 → 다음 페이즈로 진행.
    ///
    /// BeamLiftInteraction(손에 붙어 따라오는 방식)은 사용하지 않는다. 손 입력만 LeapProvider로 샘플링.
    /// ※느낌 값(floatHeight·descentHandRange·tilt·hover 등)은 현장(립모션)에서 미세조정 전제 — 전부 인스펙터 노출.
    /// </summary>
    [DisallowMultipleComponent]
    public class DaedulboPhaseController : MonoBehaviour
    {
        [Header("Refs")]
        [Tooltip("들어 내릴 대들보 조각 (예: hanok_final/대들보/___4_4).")]
        public Transform targetBeam;
        [Tooltip("성공 후 서서히 드러낼 나머지 대들보 조각들.")]
        public Transform[] otherBeams;
        [Tooltip("립모션 Provider. 비우면 자동 검색.")]
        public LeapProvider leapProvider;
        [Tooltip("립모션 없을 때 디버그용 왼/오른손 대용 Transform(선택).")]
        public Transform leftHandOverride;
        public Transform rightHandOverride;

        [Header("Start / Hover (둥둥)")]
        [Tooltip("시작 시 안착 위치보다 이만큼(월드 m) 위에 띄움.")]
        public float floatHeight = 3f;
        [Tooltip("둥둥 떠는 진폭(월드 m) / 주기(Hz).")]
        public float hoverAmplitude = 0.4f;
        public float hoverFrequency = 0.8f;

        [Header("받치기 인식")]
        [Tooltip("받치기로 인정할 최소 grasp(0~1). 0이면 손만 보이면 인정.")]
        public float graspThreshold = 0.3f;

        [Header("하강 (내리기만)")]
        [Tooltip("양손 평균을 이만큼(m) 내리면 완전히 안착. 작을수록 민감.")]
        public float descentHandRange = 0.35f;
        [Tooltip("대들보가 목표를 따라오는 지연(작을수록 묵직/느긋).")]
        public float descentLag = 3.5f;

        [Header("균형 (좌우 기울임)")]
        [Tooltip("양손 높이차(m)당 기울기(도). 사용자가 수평 유지해야 안착.")]
        public float tiltSensitivity = 70f;
        [Tooltip("최대 기울기(도).")]
        public float maxTiltDeg = 18f;
        [Tooltip("기울임 축(대들보 로컬). ___4_4는 길이가 X축이라 Z축 시소가 자연스러움.")]
        public Vector3 tiltLocalAxis = new Vector3(0f, 0f, 1f);
        [Tooltip("안착 허용 기울기(도). 이보다 수평이어야 성공.")]
        public float settleTolerance = 6f;
        [Tooltip("내려오는 동안 미세 흔들림(월드 m). 무게감.")]
        public float wobbleAmplitude = 0.35f;

        [Header("안착 / 진행")]
        [Tooltip("안착으로 볼 진행도(0~1).")]
        public float settleProgress = 0.97f;
        [Tooltip("안착 스냅 시간(초).")]
        public float snapDuration = 0.4f;
        [Tooltip("손 끊김/정지 누적 시 자동 마무리까지(초).")]
        public float autoFinishTimeout = 8f;
        [Tooltip("정지로 볼 손 이동 임계(m).")]
        public float idleMoveThreshold = 0.01f;
        [Tooltip("나머지 조각이 하나씩 드러나는 간격(초).")]
        public float revealStagger = 0.22f;
        public bool autoAdvance = true;
        public float advanceDelay = 1.2f;

        [Header("Audio (선택)")]
        public AudioSource strainAudioSource;
        public float strainMaxVolume = 0.8f;

        [Header("Debug")]
        public bool logState = true;

        // ── runtime ──
        private enum St { Hover, Descending, Settling, Done }
        private St _st;
        private Vector3 _seatPos; private Quaternion _seatRot; private bool _cached;
        private Vector3 _floatPos;
        private float _startAvgHandY; private bool _descentAnchored;
        private float _progress; private float _roll;
        private float _idleTimer; private Vector3 _lastHandCenter;
        private float _seed; private bool _advancing;

        private void Awake()
        {
            if (leapProvider == null) leapProvider = FindAnyObjectByType<LeapProvider>();
            CacheSeat();
            _seed = (transform.position.x * 5.13f) + (transform.position.z * 2.71f);
        }

        private void CacheSeat()
        {
            if (targetBeam != null && !_cached)
            {
                _seatPos = targetBeam.position;
                _seatRot = targetBeam.rotation;
                _cached = true;
            }
        }

        private void OnEnable()
        {
            CacheSeat();
            _advancing = false; _progress = 0f; _roll = 0f; _idleTimer = 0f; _descentAnchored = false;
            _st = St.Hover;

            // 나머지 조각 숨김
            if (otherBeams != null)
                foreach (var b in otherBeams) if (b != null) b.gameObject.SetActive(false);

            // 타깃을 살짝 위에 띄움
            if (targetBeam != null && _cached)
            {
                _floatPos = _seatPos + Vector3.up * floatHeight;
                targetBeam.position = _floatPos;
                targetBeam.rotation = _seatRot;
                if (logState) Debug.Log($"[DaedulboPhase] 진입 — 타깃 띄움 floatY={_floatPos.y:F2} seatY={_seatPos.y:F2}");
            }
            SetStrain(false);
        }

        private void OnDisable()
        {
            // 안전: 다음 페이즈엔 대들보 다 보이고 제자리
            if (targetBeam != null && _cached) { targetBeam.position = _seatPos; targetBeam.rotation = _seatRot; }
            if (otherBeams != null)
                foreach (var b in otherBeams) if (b != null) b.gameObject.SetActive(true);
            SetStrain(false);
        }

        private void LateUpdate()
        {
            if (targetBeam == null || !_cached) return;
            switch (_st)
            {
                case St.Hover:      TickHover();      break;
                case St.Descending: TickDescend();    break;
            }
        }

        // 1) 둥둥 + 받치기 대기
        private void TickHover()
        {
            float bob = Mathf.Sin(Time.time * hoverFrequency * Mathf.PI * 2f) * hoverAmplitude;
            targetBeam.position = _floatPos + Vector3.up * bob;
            targetBeam.rotation = _seatRot;

            if (TryHands(out float lY, out float rY, out var center, out bool grasped) && grasped)
            {
                _startAvgHandY = (lY + rY) * 0.5f;
                _lastHandCenter = center; _idleTimer = 0f; _descentAnchored = true;
                SetStrain(true);
                _st = St.Descending;
                if (logState) Debug.Log("[DaedulboPhase] 받치기 시작 — 하강/균형 단계");
            }
        }

        // 2~4) 받치며 균형 맞춰 내리기만
        private void TickDescend()
        {
            bool ok = TryHands(out float lY, out float rY, out var center, out bool grasped);

            if (!ok || !grasped)
            {
                // 손 떼면 그 자리 유지(받쳐야 내려감). 누적되면 자동 마무리.
                _idleTimer += Time.deltaTime;
                ApplyBeam(keepRoll: true);
                if (_idleTimer >= autoFinishTimeout) StartCoroutine(SnapAndFinish(autoHelp: true));
                return;
            }

            float moved = Vector3.Distance(center, _lastHandCenter);
            _idleTimer = moved < idleMoveThreshold ? _idleTimer + Time.deltaTime : 0f;
            _lastHandCenter = center;

            // 내리기만: 손 평균을 내린 만큼 진행, 단조 증가
            float avgY = (lY + rY) * 0.5f;
            float target = Mathf.Clamp01((_startAvgHandY - avgY) / Mathf.Max(0.01f, descentHandRange));
            _progress = Mathf.Max(_progress, target);

            // 균형: 손 높이차 → roll
            float rollTarget = Mathf.Clamp((lY - rY) * tiltSensitivity, -maxTiltDeg, maxTiltDeg);
            _roll = Mathf.Lerp(_roll, rollTarget, Time.deltaTime * 8f);

            ApplyBeam(keepRoll: false);

            if (strainAudioSource != null) strainAudioSource.volume = strainMaxVolume * Mathf.Clamp01(0.2f + 0.8f * _progress);

            if (_idleTimer >= autoFinishTimeout) { StartCoroutine(SnapAndFinish(autoHelp: true)); return; }

            // 안착: 바닥까지 내려옴 + 수평
            if (_progress >= settleProgress && Mathf.Abs(_roll) <= settleTolerance)
            {
                _st = St.Settling;
                StartCoroutine(SnapAndFinish(autoHelp: false));
            }
        }

        private void ApplyBeam(bool keepRoll)
        {
            Vector3 desired = Vector3.Lerp(_floatPos, _seatPos, _progress);
            // 무게감: lag로 늦게 따라오고 + 미세 떨림(진행할수록·기울수록 더)
            Vector3 follow = Vector3.Lerp(targetBeam.position, desired, Time.deltaTime * descentLag);
            float wob = wobbleAmplitude * (0.3f + 0.7f * _progress);
            follow += Wobble() * wob;
            targetBeam.position = follow;
            targetBeam.rotation = _seatRot * Quaternion.AngleAxis(_roll, tiltLocalAxis.normalized);
        }

        private Vector3 Wobble()
        {
            float t = Time.time * 9f;
            return new Vector3(
                (Mathf.PerlinNoise(t, _seed) - 0.5f) * 2f,
                (Mathf.PerlinNoise(_seed, t) - 0.5f) * 2f,
                (Mathf.PerlinNoise(t + 7.1f, t - 3.3f) - 0.5f) * 2f);
        }

        // 5) 안착 스냅 → 나머지 등장 → 진행
        private IEnumerator SnapAndFinish(bool autoHelp)
        {
            if (_advancing) yield break;
            _advancing = true; _st = St.Settling;
            SetStrain(false);
            if (logState) Debug.Log($"[DaedulboPhase] 안착 {(autoHelp ? "(자동마무리)" : "성공")} → 스냅");

            Vector3 fromP = targetBeam.position; Quaternion fromR = targetBeam.rotation;
            float dur = autoHelp ? Mathf.Max(snapDuration, 1f) : snapDuration;
            float t = 0f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float u = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / dur));
                targetBeam.position = Vector3.Lerp(fromP, _seatPos, u);
                targetBeam.rotation = Quaternion.Slerp(fromR, _seatRot, u);
                yield return null;
            }
            targetBeam.position = _seatPos; targetBeam.rotation = _seatRot;

            // 안착 이펙트(있으면)
            if (Managers.EffectManager.Instance != null)
                Managers.EffectManager.Instance.PlayHammerEffect(_seatPos, 3f);

            yield return StartCoroutine(RevealOthers());

            _st = St.Done;
            if (autoAdvance)
            {
                if (advanceDelay > 0f) yield return new WaitForSeconds(advanceDelay);
                if (ScenarioManager.Instance != null) ScenarioManager.Instance.AdvancePhase();
                else if (logState) Debug.LogWarning("[DaedulboPhase] ScenarioManager.Instance 없음");
            }
        }

        private IEnumerator RevealOthers()
        {
            if (otherBeams == null) yield break;
            foreach (var b in otherBeams)
            {
                if (b == null) continue;
                b.gameObject.SetActive(true);
                if (Managers.EffectManager.Instance != null)
                    Managers.EffectManager.Instance.PlayHammerEffect(b.position, 1.5f);
                if (revealStagger > 0f) yield return new WaitForSeconds(revealStagger);
            }
            if (logState) Debug.Log("[DaedulboPhase] 나머지 대들보 조각 등장 완료");
        }

        // ── 손 샘플링 (LeapProvider 우선, 없으면 override) ──
        private bool TryHands(out float leftY, out float rightY, out Vector3 center, out bool grasped)
        {
            leftY = rightY = 0f; center = Vector3.zero; grasped = false;
            Vector3 lp = Vector3.zero, rp = Vector3.zero; float lg = 0f, rg = 0f;
            bool hasL = false, hasR = false;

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
            leftY = lp.y; rightY = rp.y; center = (lp + rp) * 0.5f;
            grasped = lg >= graspThreshold && rg >= graspThreshold;
            return true;
        }

        private void SetStrain(bool on)
        {
            if (strainAudioSource == null) return;
            if (on) { if (!strainAudioSource.isPlaying) { strainAudioSource.loop = true; strainAudioSource.Play(); } }
            else if (strainAudioSource.isPlaying) strainAudioSource.Stop();
        }
    }
}
