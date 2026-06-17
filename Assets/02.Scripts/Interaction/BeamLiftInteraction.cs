using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using Leap;

namespace Hanok.Interaction
{
    /// <summary>
    /// 대들보(大樑) 들어올리기 — 두 손바닥으로 보를 받쳐 위로 들어 기둥 머리에 얹는 드롭인 인터랙션.
    ///
    /// <para>
    /// <b>사용법(드롭인):</b> 빈 GameObject 하나에 이 컴포넌트를 붙이고, 인스펙터에서
    /// <see cref="beamTransform"/>(대들보)와 <see cref="seatTarget"/>(기둥 머리 안착 목표)만 끼우면 동작한다.
    /// 손 입력은 씬의 <see cref="LeapProvider"/>를 자동 탐색하며, 립모션이 없을 때를 위해
    /// 좌/우 손 대용 <see cref="leftHandOverride"/>/<see cref="rightHandOverride"/> Transform을 받을 수 있다.
    /// </para>
    ///
    /// <para>
    /// <b>흐름:</b> 두 손이 보 하단 근처에 오고 통손 grasp(핀치 아님)가 잡히면 받치기 잠금 →
    /// 손 수직 이동을 control gain으로 증폭해 보가 lag + 미세 떨림으로 따라 올라옴(무게감) →
    /// 기둥 머리 근처 스냅 존에 들면 자석처럼 자동 안착(정밀 정렬·회전 불필요) →
    /// 안착 순간 <see cref="Managers.EffectManager"/> 먼지/임펄스 재생 →
    /// 손을 떼면 보 윗면 먹글씨(날짜·축원)가 빛으로 페이드인.
    /// </para>
    ///
    /// <para>
    /// <b>실패/복구:</b> 손 트래킹이 <see cref="autoFinishTimeout"/>초 이상 끊기거나 멈추면
    /// 보가 안내 빛에 이끌려 스스로 제자리(기둥 머리)로 자동 마무리한다.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public class BeamLiftInteraction : MonoBehaviour
    {
        // 상태머신: Idle→HandsDetected→Cradling→Lifting→Snapping→Seated→Inscription
        public enum BeamState
        {
            Idle,           // 손 없음 / 대기
            HandsDetected,  // 두 손 인식됨, 아직 안 받침
            Cradling,       // 두 손으로 받치기/grasp 잠금
            Lifting,        // 손 상승 → 보가 증폭되어 따라 올라오는 중
            Snapping,       // 스냅 존 진입 → 자석 안착 진행
            Seated,         // 기둥 머리에 안착 완료, 손 떼기 대기
            Inscription     // 손 떼고 먹글씨 페이드인 (완료)
        }

        // ----------------------------------------------------------------
        // Inspector — 대들보 / 안착 목표
        // ----------------------------------------------------------------

        [Header("── 대들보 / 안착 목표 ──")]
        [Tooltip("들어올릴 대들보 Transform. (필수)")]
        [SerializeField] private Transform beamTransform;

        [Tooltip("대들보의 Rigidbody (선택). 있으면 들어올리는 동안 isKinematic으로 잠가 물리 간섭을 막는다.")]
        [SerializeField] private Rigidbody beamRigidbody;

        [Tooltip("기둥 머리 — 보가 최종 안착할 목표 Transform. 위치+회전을 스냅 기준으로 사용. (필수)")]
        [SerializeField] private Transform seatTarget;

        // ----------------------------------------------------------------
        // Inspector — 손 입력 소스
        // ----------------------------------------------------------------

        [Header("── 손 입력 (립모션 / Ultraleap) ──")]
        [Tooltip("Ultraleap LeapProvider. 비워두면 씬에서 자동 탐색. 손 위치 + grasp 강도를 여기서 읽는다.")]
        [SerializeField] private LeapProvider leapProvider;

        [Tooltip("립모션이 없을 때 사용할 왼손 대용 Transform (선택). 마우스/디버그 리그용.")]
        [SerializeField] private Transform leftHandOverride;

        [Tooltip("립모션이 없을 때 사용할 오른손 대용 Transform (선택). 마우스/디버그 리그용.")]
        [SerializeField] private Transform rightHandOverride;

        [Range(0f, 1f)]
        [Tooltip("Override Transform을 손으로 쓸 때 가정할 grasp 강도. 1이면 항상 받친 것으로 본다.")]
        [SerializeField] private float overrideGraspValue = 1f;

        // ----------------------------------------------------------------
        // Inspector — 받치기(grasp) 판정
        // ----------------------------------------------------------------

        [Header("── 받치기 판정 ──")]
        [Tooltip("두 손이 보 하단으로부터 이 반경(m) 안에 들어와야 받치기 시작.")]
        [SerializeField] private float cradleRadius = 0.35f;

        [Range(0f, 1f)]
        [Tooltip("통손 grasp 강도 임계값(핀치 아님). 양손 모두 이 값 이상이면 받치기 잠금.")]
        [SerializeField] private float graspStrengthThreshold = 0.6f;

        [Range(0f, 1f)]
        [Tooltip("히스테리시스 — 잠긴 뒤 이 값 미만으로 떨어지면 손 뗀 것으로 본다. graspStrengthThreshold보다 낮게.")]
        [SerializeField] private float releaseStrengthThreshold = 0.4f;

        // ----------------------------------------------------------------
        // Inspector — 상승 / 무게감 튜닝
        // ----------------------------------------------------------------

        [Header("── 상승 / 무게감 ──")]
        [Range(1f, 12f)]
        [Tooltip("Control gain — 손 수직 이동을 이 배수로 증폭. 작은 손동작이 큰 상승이 된다.")]
        [SerializeField] private float controlGain = 4f;

        [Range(0.5f, 12f)]
        [Tooltip("보가 목표를 따라오는 속도(lag). 낮을수록 묵직하게 늦게 따라옴(무게감).")]
        [SerializeField] private float liftFollowSpeed = 3.5f;

        [Range(0f, 0.05f)]
        [Tooltip("들어올리는 동안 보에 더해지는 미세 떨림 진폭(m). 무게에 버티는 느낌.")]
        [SerializeField] private float trembleAmplitude = 0.012f;

        [Range(1f, 40f)]
        [Tooltip("미세 떨림 주파수. 클수록 잘게 떨린다.")]
        [SerializeField] private float trembleFrequency = 18f;

        // ----------------------------------------------------------------
        // Inspector — 스냅 안착
        // ----------------------------------------------------------------

        [Header("── 스냅 안착 ──")]
        [Tooltip("보가 기둥 머리(seatTarget)로부터 이 거리(m) 안에 들면 자석 스냅 시작. 정밀 정렬 불필요.")]
        [SerializeField] private float snapDistance = 0.25f;

        [Range(0.1f, 2f)]
        [Tooltip("자석 스냅으로 위치+회전이 정확히 안착되는 데 걸리는 시간(초).")]
        [SerializeField] private float snapDuration = 0.45f;

        // ----------------------------------------------------------------
        // Inspector — 자동 마무리 (실패/복구)
        // ----------------------------------------------------------------

        [Header("── 자동 마무리 (실패/복구) ──")]
        [Tooltip("손 트래킹이 끊기거나 정지한 채 이 시간(초)을 넘으면 보가 스스로 안착하며 마무리.")]
        [SerializeField] private float autoFinishTimeout = 5f;

        [Tooltip("정지 판정 거리(m). 손 중심이 이 거리보다 덜 움직이면 '멈춤'으로 카운트.")]
        [SerializeField] private float idleMoveThreshold = 0.008f;

        [Tooltip("자동 마무리 중 켜질 안내 빛(선택). Light나 빛나는 오브젝트 루트를 넣으면 활성/비활성된다.")]
        [SerializeField] private GameObject guideLight;

        // ----------------------------------------------------------------
        // Inspector — 안착 이펙트 (EffectManager 재사용)
        // ----------------------------------------------------------------

        [Header("── 안착 이펙트 ──")]
        [Tooltip("안착 순간 EffectManager.Instance의 먼지+임펄스(PlayHammerEffect)를 코드로 재생. 수동 연결 불필요.")]
        [SerializeField] private bool playSeatEffect = true;

        [Range(0.5f, 6f)]
        [Tooltip("대들보는 큰 부재이므로 먼지 크기 배율을 1보다 크게. EffectManager.PlayHammerEffect(pos, scale)로 전달.")]
        [SerializeField] private float seatDustScale = 3f;

        [Tooltip("안착 완료(레이어 완성) 시 EffectManager 완성 연출(화면 흔들림+플래시+사운드)도 재생.")]
        [SerializeField] private bool playBuildCompleteEffect = false;

        // ----------------------------------------------------------------
        // Inspector — 무게감 사운드
        // ----------------------------------------------------------------

        [Header("── 사운드 ──")]
        [Tooltip("들어올리는 동안 재생할 strain(끙—) 루프 AudioSource (선택).")]
        [SerializeField] private AudioSource strainAudioSource;

        [Tooltip("strain 루프 클립 (선택). 비우면 strainAudioSource의 기존 clip 사용.")]
        [SerializeField] private AudioClip strainLoopClip;

        [Range(0f, 1f)]
        [Tooltip("strain 루프 최대 볼륨. 들어올린 높이에 비례해 0→이 값으로 커진다.")]
        [SerializeField] private float strainMaxVolume = 0.8f;

        [Tooltip("안착 순간 재생할 추임새(어기영차 등) AudioSource (선택).")]
        [SerializeField] private AudioSource chuimsaeAudioSource;

        [Tooltip("랜덤으로 고를 추임새 클립들 (선택).")]
        [SerializeField] private AudioClip[] chuimsaeClips;

        // ----------------------------------------------------------------
        // Inspector — 먹글씨 (날짜·축원)
        // ----------------------------------------------------------------

        [Header("── 먹글씨 (날짜·축원) ──")]
        [Tooltip("보 윗면에 나타날 먹글씨 오브젝트 (선택). 시작 시 꺼두고, 손 떼면 페이드인.")]
        [SerializeField] private GameObject inscriptionObject;

        [Tooltip("먹글씨 머티리얼을 페이드인할 Renderer (선택). 비우면 inscriptionObject의 자식 Renderer 자동 사용.")]
        [SerializeField] private Renderer inscriptionRenderer;

        [Range(0.2f, 6f)]
        [Tooltip("먹글씨가 빛처럼 떠오르는 페이드인 시간(초).")]
        [SerializeField] private float inscriptionFadeDuration = 2.5f;

        // ----------------------------------------------------------------
        // Inspector — 이벤트
        // ----------------------------------------------------------------

        [Header("── 이벤트 ──")]
        [Tooltip("보가 기둥 머리에 안착한 직후.")]
        public UnityEvent onBeamSeated;

        [Tooltip("먹글씨까지 나타나 전체 인터랙션이 완료된 직후.")]
        public UnityEvent onInscriptionComplete;

        // ----------------------------------------------------------------
        // Inspector — 디버그 (현재 상태 표시)
        // ----------------------------------------------------------------

        [Header("── 디버그 ──")]
        [Tooltip("현재 상태머신 상태 (런타임에 인스펙터로 확인).")]
        [SerializeField] private BeamState _state = BeamState.Idle;

        [Tooltip("콘솔에 상태 전이/수치 로그 출력.")]
        [SerializeField] private bool logState = false;

        /// <summary>현재 상태머신 상태 (외부 읽기 전용).</summary>
        public BeamState CurrentState => _state;

        // ----------------------------------------------------------------
        // Runtime State
        // ----------------------------------------------------------------

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private Vector3 _beamStartPos;          // 받치기 시작 순간의 보 위치
        private float _cradleHandStartY;        // 받치기 시작 순간의 손 중심 Y
        private float _seatRise;                // 보 시작 높이 → 기둥 머리까지 올려야 하는 수직 거리
        private Vector3 _lastHandCenter;        // 정지 판정용 직전 손 중심
        private float _idleTimer;               // 손 끊김/정지 누적 시간
        private float _trembleSeed;             // 떨림 노이즈 오프셋
        private bool _rbWasKinematic;           // 보 Rigidbody 원래 kinematic 값
        private bool _rbCaptured;
        private bool _strainPlaying;

        private struct HandSample
        {
            public bool valid;
            public Vector3 pos;
            public float grab;
        }

        // ----------------------------------------------------------------
        // Unity Lifecycle
        // ----------------------------------------------------------------

        void Awake()
        {
            if (leapProvider == null) leapProvider = FindObjectOfType<LeapProvider>();
            _trembleSeed = (transform.position.x * 7.13f) + (transform.position.z * 3.71f);
        }

        void Start()
        {
            // 먹글씨는 시작 시 숨김
            if (inscriptionObject != null) inscriptionObject.SetActive(false);
            if (guideLight != null) guideLight.SetActive(false);
            SetStrain(false);
            SetState(BeamState.Idle);
        }

        void LateUpdate()
        {
            if (GuideInputGate.IsLocked) return;

            switch (_state)
            {
                case BeamState.Idle:           TickIdle();          break;
                case BeamState.HandsDetected:  TickHandsDetected(); break;
                case BeamState.Cradling:       TickCradleLift();    break;
                case BeamState.Lifting:        TickCradleLift();    break;
                // Snapping / Seated / Inscription 은 코루틴이 진행하므로 별도 tick 없음
            }
        }

        // ----------------------------------------------------------------
        // 상태별 처리
        // ----------------------------------------------------------------

        private void TickIdle()
        {
            var left = SampleHand(true);
            var right = SampleHand(false);
            if (left.valid && right.valid)
                SetState(BeamState.HandsDetected);
        }

        private void TickHandsDetected()
        {
            var left = SampleHand(true);
            var right = SampleHand(false);

            if (!left.valid || !right.valid)
            {
                SetState(BeamState.Idle);
                return;
            }

            if (beamTransform == null) return;

            Vector3 handCenter = (left.pos + right.pos) * 0.5f;
            bool nearBeam = Vector3.Distance(handCenter, beamTransform.position) <= cradleRadius;
            bool grasped = left.grab >= graspStrengthThreshold && right.grab >= graspStrengthThreshold;

            if (nearBeam && grasped)
                BeginCradle(handCenter);
        }

        private void BeginCradle(Vector3 handCenter)
        {
            _beamStartPos = beamTransform.position;
            _cradleHandStartY = handCenter.y;
            _lastHandCenter = handCenter;
            _idleTimer = 0f;

            _seatRise = seatTarget != null
                ? Mathf.Max(0.01f, seatTarget.position.y - _beamStartPos.y)
                : 1f;

            LockRigidbody(true);
            SetStrain(true);
            SetState(BeamState.Cradling);
        }

        private void TickCradleLift()
        {
            if (beamTransform == null || seatTarget == null) return;

            var left = SampleHand(true);
            var right = SampleHand(false);
            bool handsValid = left.valid && right.valid;

            // ── 실패/복구: 손 끊김 또는 정지 누적 → 자동 마무리 ──
            if (!handsValid)
            {
                _idleTimer += Time.deltaTime;
            }
            else
            {
                // 손 뗌(grasp 풀림) → 받치기 해제
                bool stillGrasped = left.grab >= releaseStrengthThreshold && right.grab >= releaseStrengthThreshold;
                if (!stillGrasped)
                {
                    AbortCradle();
                    return;
                }

                Vector3 handCenter = (left.pos + right.pos) * 0.5f;
                float moved = Vector3.Distance(handCenter, _lastHandCenter);
                _idleTimer = moved < idleMoveThreshold ? _idleTimer + Time.deltaTime : 0f;
                _lastHandCenter = handCenter;

                DriveBeam(handCenter);
            }

            if (_idleTimer >= autoFinishTimeout)
            {
                if (logState) Debug.Log("[BeamLift] 트래킹 끊김/정지 → 자동 마무리");
                StartCoroutine(AutoFinishRoutine());
                return;
            }

            // ── 스냅 존 도달 검사 ──
            if (Vector3.Distance(beamTransform.position, seatTarget.position) <= snapDistance)
                StartCoroutine(SnapRoutine());
        }

        /// <summary>손 중심의 수직 이동을 control gain으로 증폭해 보를 목표로 끌어올린다(lag + 떨림).</summary>
        private void DriveBeam(Vector3 handCenter)
        {
            float verticalDelta = (handCenter.y - _cradleHandStartY) * controlGain;
            verticalDelta = Mathf.Max(0f, verticalDelta); // 아래로는 안 내림(들어올리기 전용)

            float liftProgress = Mathf.Clamp01(verticalDelta / _seatRise);

            // 높이는 증폭값으로, 수평은 상승 진행도에 따라 기둥 머리 쪽으로 자연스럽게 유도(정밀 정렬 불필요)
            Vector3 desired = Vector3.Lerp(_beamStartPos, seatTarget.position, liftProgress);
            desired.y = _beamStartPos.y + verticalDelta;

            // 무게감: lag로 늦게 따라오고 + 미세 떨림
            Vector3 follow = Vector3.Lerp(beamTransform.position, desired, Time.deltaTime * liftFollowSpeed);
            follow += Tremble() * (trembleAmplitude * (0.4f + 0.6f * liftProgress));
            beamTransform.position = follow;

            // strain 볼륨 = 상승 높이 비례
            if (_strainPlaying && strainAudioSource != null)
                strainAudioSource.volume = strainMaxVolume * Mathf.Clamp01(0.2f + 0.8f * liftProgress);

            if (_state == BeamState.Cradling && liftProgress > 0.02f)
                SetState(BeamState.Lifting);

            if (logState) Debug.Log($"[BeamLift] progress={liftProgress:F2} idle={_idleTimer:F1}");
        }

        private Vector3 Tremble()
        {
            float t = Time.time * trembleFrequency;
            float x = (Mathf.PerlinNoise(t, _trembleSeed) - 0.5f) * 2f;
            float y = (Mathf.PerlinNoise(_trembleSeed, t) - 0.5f) * 2f;
            float z = (Mathf.PerlinNoise(t + 11.3f, t - 4.7f) - 0.5f) * 2f;
            return new Vector3(x, y, z);
        }

        /// <summary>받치기 도중 손을 떼면 처음 단계로 되돌린다(보는 현재 자리에 남겨둠).</summary>
        private void AbortCradle()
        {
            SetStrain(false);
            LockRigidbody(false);
            _idleTimer = 0f;
            SetState(BeamState.HandsDetected);
        }

        // ----------------------------------------------------------------
        // 스냅 / 안착 / 먹글씨
        // ----------------------------------------------------------------

        private IEnumerator SnapRoutine()
        {
            SetState(BeamState.Snapping);
            SetStrain(false);

            // 안착 이펙트(먼지+임펄스)는 스냅 시작 순간 한 번
            if (playSeatEffect && Managers.EffectManager.Instance != null)
                Managers.EffectManager.Instance.PlayHammerEffect(seatTarget.position, seatDustScale);
            PlayRandomChuimsae();

            Vector3 fromPos = beamTransform.position;
            Quaternion fromRot = beamTransform.rotation;
            float t = 0f;
            while (t < snapDuration)
            {
                t += Time.deltaTime;
                float u = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / snapDuration));
                beamTransform.position = Vector3.Lerp(fromPos, seatTarget.position, u);
                beamTransform.rotation = Quaternion.Slerp(fromRot, seatTarget.rotation, u);
                yield return null;
            }
            beamTransform.position = seatTarget.position;
            beamTransform.rotation = seatTarget.rotation;

            OnSeated();
        }

        private IEnumerator AutoFinishRoutine()
        {
            SetState(BeamState.Snapping);
            SetStrain(false);
            if (guideLight != null) guideLight.SetActive(true);

            Vector3 fromPos = beamTransform.position;
            Quaternion fromRot = beamTransform.rotation;
            // 자동 마무리는 안내 빛에 이끌리듯 조금 더 느긋하게
            float duration = Mathf.Max(snapDuration, 1.2f);
            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float u = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / duration));
                beamTransform.position = Vector3.Lerp(fromPos, seatTarget.position, u);
                beamTransform.rotation = Quaternion.Slerp(fromRot, seatTarget.rotation, u);
                yield return null;
            }
            beamTransform.position = seatTarget.position;
            beamTransform.rotation = seatTarget.rotation;

            if (guideLight != null) guideLight.SetActive(false);
            if (playSeatEffect && Managers.EffectManager.Instance != null)
                Managers.EffectManager.Instance.PlayHammerEffect(seatTarget.position, seatDustScale);

            OnSeated();
        }

        private void OnSeated()
        {
            LockRigidbody(false);
            SetState(BeamState.Seated);

            if (playBuildCompleteEffect && Managers.EffectManager.Instance != null)
                Managers.EffectManager.Instance.PlayBuildCompleteEffect();

            onBeamSeated?.Invoke();

            // 손을 떼면 먹글씨 페이드인. 손 뗄 때까지 기다렸다가 진행.
            StartCoroutine(WaitReleaseThenInscribe());
        }

        private IEnumerator WaitReleaseThenInscribe()
        {
            // 양손 grasp가 모두 풀리거나 손이 사라질 때까지 대기 (이미 풀려 있으면 즉시 통과)
            float safety = 0f;
            while (safety < autoFinishTimeout)
            {
                var left = SampleHand(true);
                var right = SampleHand(false);
                bool released = (!left.valid || left.grab < releaseStrengthThreshold)
                             && (!right.valid || right.grab < releaseStrengthThreshold);
                if (released) break;
                safety += Time.deltaTime;
                yield return null;
            }

            yield return StartCoroutine(InscriptionRoutine());
        }

        private IEnumerator InscriptionRoutine()
        {
            SetState(BeamState.Inscription);

            if (inscriptionObject == null)
            {
                onInscriptionComplete?.Invoke();
                yield break;
            }

            inscriptionObject.SetActive(true);
            var rends = inscriptionRenderer != null
                ? new[] { inscriptionRenderer }
                : inscriptionObject.GetComponentsInChildren<Renderer>(true);

            // 머티리얼 인스턴스를 한 번만 확보한다. (매 프레임 r.materials 호출 시
            // 호출마다 새 인스턴스가 생성돼 페이드 동안 누수가 발생하므로 루프 밖에서 캐싱)
            var fadeMats = new List<Material>();
            foreach (var r in rends)
                if (r != null) fadeMats.AddRange(r.materials);

            float t = 0f;
            while (t < inscriptionFadeDuration)
            {
                t += Time.deltaTime;
                float a = Mathf.Clamp01(t / inscriptionFadeDuration);
                foreach (var m in fadeMats) SetMaterialAlpha(m, a);
                yield return null;
            }
            foreach (var m in fadeMats) SetMaterialAlpha(m, 1f);

            onInscriptionComplete?.Invoke();
            if (logState) Debug.Log("[BeamLift] 먹글씨 완료 — 인터랙션 종료");
        }

        // ----------------------------------------------------------------
        // 손 입력 샘플링 (LeapProvider 우선, 없으면 Transform override)
        // ----------------------------------------------------------------

        private HandSample SampleHand(bool wantLeft)
        {
            if (GuideInputGate.IsLocked)
                return new HandSample { valid = false };

            // 1) 립모션
            if (leapProvider != null)
            {
                var frame = leapProvider.CurrentFrame;
                if (frame != null)
                {
                    for (int i = 0; i < frame.Hands.Count; i++)
                    {
                        var h = frame.Hands[i];
                        if (h.IsLeft != wantLeft) continue;
                        return new HandSample
                        {
                            valid = true,
                            pos = h.PalmPosition,
                            grab = h.GrabStrength
                        };
                    }
                }
            }

            // 2) Transform override 폴백
            Transform ov = wantLeft ? leftHandOverride : rightHandOverride;
            if (ov != null && ov.gameObject.activeInHierarchy)
            {
                return new HandSample
                {
                    valid = true,
                    pos = ov.position,
                    grab = overrideGraspValue
                };
            }

            return new HandSample { valid = false };
        }

        // ----------------------------------------------------------------
        // 헬퍼
        // ----------------------------------------------------------------

        private void SetState(BeamState next)
        {
            if (_state == next) return;
            if (logState) Debug.Log($"[BeamLift] {_state} → {next}");
            _state = next;
        }

        private void SetStrain(bool on)
        {
            if (strainAudioSource == null) { _strainPlaying = on; return; }

            if (on)
            {
                if (strainLoopClip != null) strainAudioSource.clip = strainLoopClip;
                strainAudioSource.loop = true;
                strainAudioSource.volume = strainMaxVolume * 0.2f;
                if (!strainAudioSource.isPlaying) strainAudioSource.Play();
            }
            else if (strainAudioSource.isPlaying)
            {
                strainAudioSource.Stop();
            }
            _strainPlaying = on;
        }

        private void PlayRandomChuimsae()
        {
            if (chuimsaeAudioSource == null) return;
            if (chuimsaeClips != null && chuimsaeClips.Length > 0)
            {
                int idx = Random.Range(0, chuimsaeClips.Length);
                chuimsaeAudioSource.PlayOneShot(chuimsaeClips[idx]);
            }
            else if (chuimsaeAudioSource.clip != null)
            {
                chuimsaeAudioSource.PlayOneShot(chuimsaeAudioSource.clip);
            }
        }

        private void LockRigidbody(bool locked)
        {
            if (beamRigidbody == null) return;
            if (locked)
            {
                if (!_rbCaptured) { _rbWasKinematic = beamRigidbody.isKinematic; _rbCaptured = true; }
                beamRigidbody.isKinematic = true;
            }
            else if (_rbCaptured)
            {
                beamRigidbody.isKinematic = _rbWasKinematic;
            }
        }

        private static void SetMaterialAlpha(Material mat, float alpha)
        {
            if (mat == null) return;
            if (mat.HasProperty(BaseColorId))
            {
                var c = mat.GetColor(BaseColorId); c.a = alpha; mat.SetColor(BaseColorId, c);
            }
            else if (mat.HasProperty(ColorId))
            {
                var c = mat.GetColor(ColorId); c.a = alpha; mat.SetColor(ColorId, c);
            }
        }

#if UNITY_EDITOR
        [ContextMenu("Force Seat (Test)")]
        private void EditorForceSeat()
        {
            if (!Application.isPlaying) { Debug.LogWarning("Play 모드에서만"); return; }
            if (beamTransform == null || seatTarget == null) { Debug.LogWarning("beam/seat 미할당"); return; }
            StopAllCoroutines();
            StartCoroutine(SnapRoutine());
        }
#endif
    }
}
