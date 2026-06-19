using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using Hanok;
using Hanok.CameraSystem;

namespace Hanok.Interaction
{
    /// <summary>
    /// ⑫ 마루도리·상량식 미니게임
    /// 1) 마루대공 자동 적층 (AutoStackAnimator로 사전 처리)
    /// 2) 타겟 마루도리가 왼쪽↔오른쪽 진동
    /// 3) 사용자 박수 감지 → 진동 정지
    /// 4) 성공 범위 내 → 까치 소리 + 정확한 위치로 스냅
    /// 5) 실패 → 까마귀 소리 + 망치 뚝딱뚝딱 보정 모션 → 정확한 위치로 이동
    /// </summary>
    [DisallowMultipleComponent]
    public class MarudoriMiniGameController : MonoBehaviour
    {
        [Header("── Stack Animator (마루대공) ──")]
        [Tooltip("미니게임 시작 전에 실행될 마루대공 자동 적층 애니메이터.")]
        public AutoStackAnimator marudaegongAnimator;

        [Header("── Target Marudori (진동 대상) ──")]
        [Tooltip("진동하면서 사용자가 박수로 멈출 마루도리 Transform.")]
        public Transform targetMarudori;

        [Tooltip("정확한 최종 위치 (선택). 비워두면 OnEnable 시점 targetMarudori의 위치를 자동 캡처.")]
        public Transform targetSnapPoint;

        [Tooltip("진동 중 마루도리가 떠있을 높이 — 정확한 위치 위로 이만큼 (m).")]
        public float oscillateHeight = 4f;

        [Tooltip("좌우 진동 진폭 (m). 월드 X축 기준.")]
        public float oscillateAmplitude = 3f;

        [Tooltip("좌→우 1회 왕복 시간 (초). 작을수록 빨라짐.")]
        public float oscillatePeriod = 1.5f;

        [Tooltip("성공/실패 후 정확한 위치로 떨어지는 시간 (초).")]
        public float dropDuration = 0.6f;

        [Header("── Success Range ──")]
        [Tooltip("정확한 위치(snap point)에서 이 거리(m) 이내에서 박수치면 성공.")]
        public float successRadius = 0.6f;

        [Header("── Audio ──")]
        public AudioSource audioSource;
        public AudioClip clipSuccessKkachi; // 까치
        public AudioClip clipFailKkamagwi;  // 까마귀
        public AudioClip clipHammerTuk;     // 망치 뚝딱
        [Tooltip("마루도리가 좌우로 흔들리는(스윙) 동안 재생할 루프 효과음 AudioSource.")]
        public AudioSource swingAudioSource;
        [Tooltip("스윙 루프 클립(왔다갔다). 박수 판정 시 일시정지, 실패 후 재시작 시 재개, 성공 시 정지.")]
        public AudioClip swingLoopClip;
        [Range(0f, 1f)]
        [Tooltip("스윙 루프음 볼륨(루프 재생이라 최대 1).")]
        public float swingVolume = 1f;
        [Tooltip("마루도리가 성공해 정확한 위치로 끼워질 때 1회 재생할 효과음.")]
        public AudioClip clipFitted;
        [Range(0f, 3f)]
        [Tooltip("마루도리 끼움음 볼륨(1 초과면 증폭).")]
        public float fittedVolume = 2f;

        [Header("── Hammer (실패 보정용) ──")]
        [Tooltip("실패 시 마루도리 위에 나타나서 뚝딱뚝딱할 망치 GameObject. 항상 인스펙터에서 활성 상태로 두면 OnEnable 시 자동 숨김.")]
        public GameObject correctionHammer;

        [Tooltip("망치 뚝딱 횟수.")]
        public int hammerStrikes = 2;

        [Tooltip("망치질 끝난 후 마루도리가 정확한 위치에 등장하기 전 대기 시간 (초).")]
        public float gapAfterStrikes = 0.4f;

        [Tooltip("뒤로 들어 올리는 시간 (초).")]
        public float strikeRaiseDuration = 0.15f;

        [Tooltip("내려치는 시간 (초). 짧을수록 강한 타격감.")]
        public float strikeHitDuration = 0.08f;

        [Tooltip("타격 후 원자세로 돌아가는 시간 (초).")]
        public float strikeReturnDuration = 0.15f;

        [Tooltip("스윙 각도 — 내려칠 때 앞으로 기울임 (도).")]
        public float strikeAngleX = 35f;

        [Tooltip("스윙 회전 축 (월드 좌표). 망치 머리가 아래로 내려치는 방향으로 돌게 잡으세요. " +
                 "보통 World X (1,0,0) 또는 Z (0,0,1) 중 하나. 옆모습으로 치면 다른 축으로 바꿔보세요.")]
        public Vector3 strikeAxisWorld = new Vector3(1f, 0f, 0f);

        [Tooltip("Y축 고정 회전 — 카메라에 망치 옆모습이 보이게 살짝 돌려놓는 값 (도, 월드 Y). 스윙 내내 유지됨.")]
        public float yOffsetAngle = 20f;

        [Header("── Hit Effect (실패 망치 타격 시) ──")]
        [Tooltip("실패 보정 망치가 내려칠 때마다 터질 타격 이펙트 prefab (예: Hit_1_Yellow).")]
        public GameObject hitEffectPrefab;

        [Tooltip("이펙트 생성 위치 오프셋 (마루도리 위치 기준, 월드).")]
        public Vector3 hitEffectOffset = Vector3.zero;

        [Header("── Input ──")]
        [Tooltip("양손 박수 감지기 (자체 구현 또는 외부 컴포넌트 연결).")]
        public ClapDetector clapDetector;

        [Tooltip("Leap 없이 테스트할 때 Space 키로 박수 대신.")]
        public bool useSpaceKeyAsClap = true;

        [Header("── Camera ──")]
        [Tooltip("이 페이즈에서 사용할 CameraPanDuringPhase. 적층 완료 후 자동 트리거.")]
        public CameraPanDuringPhase cameraPan;

        [Header("── Other Marudori (fade-in) ──")]
        [Tooltip("타겟 외 나머지 마루도리들. 타겟 스냅 후 0→1 스케일로 등장.")]
        public List<Transform> othersToFadeIn = new List<Transform>();

        [Tooltip("나머지 마루도리 등장 애니메이션 시간 (초).")]
        public float fadeInDuration = 0.6f;

        [Header("── Timing ──")]
        [Tooltip("적층 완료 후 카메라 이동 시작까지 대기 (초).")]
        public float gapAfterStack = 0.5f;

        [Tooltip("판정 후 다음 페이즈 진행 전 대기 (초).")]
        public float advanceDelay = 2f;

        [Header("── Events ──")]
        public UnityEvent OnSuccess;
        public UnityEvent OnFail;
        public UnityEvent OnFinished;
        [Tooltip("타겟 마루도리가 화면에 등장한 직후 발화 (RunSequence에서 SetActive(true) 시점).")]
        public UnityEvent onMarudoriAppeared;

        [Header("── Hand Demo Video ──")]
        [Tooltip("마루도리가 흔들리기 시작할 때 재생할 손동작 데모 영상. 비워두면 무시.")]
        public Hanok.UI.MotionDemoVideo handDemoVideo;

        [Header("── Retry & Birds ──")]
        [Tooltip("실패 시 재도전 허용 최대 시도 횟수 (3 = 박수 3번까지 시도, 3번째도 실패면 자동 망치 보정으로 마무리).")]
        public int maxAttempts = 3;
        [Tooltip("성공 시 등장할 까치. 비행 끝나면 자동 비활성(deactivateOnArrive=true 권장).")]
        public MagpieFlyToTarget magpieOnSuccess;
        [Tooltip("실패 시 등장할 까마귀. 비행 끝나면 자동 비활성(deactivateOnArrive=true 권장).")]
        public CrowFlyToTarget crowOnFail;
        [Tooltip("실패 후 까마귀가 지나가고 다음 흔들림 재시작까지 대기 시간(초).")]
        public float retryDelay = 1.2f;

        private bool _oscillating;
        private bool _judged;
        private bool _fixComplete;
        private bool _wasLastSuccess;
        private int _attempts;
        private bool _playedHandDemoThisPhase;

        [Header("── Retry Tuning ──")]
        [Tooltip("실패 후 어긋난 위치에 머무는 시간(초). 까마귀 등장 직전.")]
        public float failHoldDuration = 0.6f;
        [Tooltip("실패 후 마루도리가 어긋난 위치 → 호버 위치로 다시 올라오는 시간(초).")]
        public float retryRaiseDuration = 0.6f;
        private Vector3 _leftWorld, _rightWorld;
        private Vector3 _snapWorldPos;        // 정확한 최종 위치 (자동 캡처 or targetSnapPoint)
        private float _oscStartTime;
        private Dictionary<Transform, Vector3> _origScales = new Dictionary<Transform, Vector3>();
        private Vector3 _targetMarudoriOrigScale;
        private Vector3 _hammerOrigScale;
        private Vector3 _hammerOrigPos;       // 사용자가 잡아둔 망치 원위치 (이동 안 함)
        private Quaternion _hammerOrigRot;    // 사용자가 잡아둔 망치 원회전

        void OnEnable()
        {
            // clapDetector 미연결 시 자동 탐색 (인스펙터 참조 누락/끊김 방지)
            if (clapDetector == null)
                clapDetector = GetComponent<ClapDetector>() ?? FindObjectOfType<ClapDetector>();

            // 정확한 최종 위치 캡처 (인스펙터에 targetSnapPoint 있으면 그것 사용)
            if (targetSnapPoint != null) _snapWorldPos = targetSnapPoint.position;
            else if (targetMarudori != null) _snapWorldPos = targetMarudori.position;

            // 타겟 마루도리 SetActive(false) + 호버 위치로 미리 워프 (활성 시 그 자리에서 등장)
            if (targetMarudori != null)
            {
                targetMarudori.position = _snapWorldPos + Vector3.up * oscillateHeight;
                targetMarudori.gameObject.SetActive(false);
            }

            // 망치 SetActive(false) — 실패 시에만 등장. 위치/회전은 사용자가 인스펙터에서 잡아둔 그대로 캐싱
            if (correctionHammer != null)
            {
                _hammerOrigPos = correctionHammer.transform.position;
                _hammerOrigRot = correctionHammer.transform.rotation;
                correctionHammer.SetActive(false);
            }

            // 나머지 마루도리 SetActive(false)
            foreach (var t in othersToFadeIn)
            {
                if (t == null) continue;
                t.gameObject.SetActive(false);
            }

            // 까치/까마귀 초기화 — 인스펙터 위치를 home으로 캡처하기 위해 잠깐 활성→Awake 유도→비활성
            // (씬에 active=false로 저장돼있으면 Awake가 안 불려서 _homePosition이 (0,0,0)이 되는 버그 방지)
            if (magpieOnSuccess != null) {
                if (!magpieOnSuccess.gameObject.activeSelf) magpieOnSuccess.gameObject.SetActive(true);
                magpieOnSuccess.ResetToHome();
                magpieOnSuccess.gameObject.SetActive(false);
            }
            if (crowOnFail != null) {
                if (!crowOnFail.gameObject.activeSelf) crowOnFail.gameObject.SetActive(true);
                crowOnFail.ResetToHome();
                crowOnFail.gameObject.SetActive(false);
            }

            _attempts = 0;
            _playedHandDemoThisPhase = false;
            StartCoroutine(RunSequence());
        }

        IEnumerator RunSequence()
        {
            // 1) 마루대공 적층
            if (marudaegongAnimator != null)
            {
                bool stackDone = false;
                System.Action onComplete = () => stackDone = true;
                marudaegongAnimator.OnStackComplete.AddListener(() => onComplete());
                marudaegongAnimator.PlayStackAnimation();
                while (!stackDone) yield return null;
            }

            // 2) 카메라 Start → End 이동
            if (gapAfterStack > 0f) yield return new WaitForSeconds(gapAfterStack);
            if (cameraPan != null)
            {
                cameraPan.BeginPan();
                yield return new WaitForSeconds(cameraPan.preDelay + cameraPan.duration + 0.1f);
            }

            // 3) 타겟 마루도리 활성
            if (targetMarudori != null) targetMarudori.gameObject.SetActive(true);
            onMarudoriAppeared?.Invoke();

            // ── 시도 루프 ──
            bool succeeded = false;
            while (!succeeded)
            {
                // 흔들림 시작 (매 시도마다 다시 호버 위치에서 좌우 진동)
                StartOscillation();
                Debug.Log($"[MarudoriMiniGame] 진동 시작 — 박수/Space 대기 중 (시도 {(_attempts + 1)}/{maxAttempts})");

                // 박수 대기
                _judged = false;
                while (!_judged)
                {
                    bool clapped = false;
                    if (useSpaceKeyAsClap && Input.GetKeyDown(KeyCode.Space)) clapped = true;
                    if (clapDetector != null && clapDetector.ConsumeClap()) clapped = true;
                    if (clapped) JudgeAndStop();
                    yield return null;
                }

                // 시도 결과: _fixComplete가 true가 될 때까지(=SuccessSnap/RetryAfterCrow/FailCorrect 완료) 대기
                _fixComplete = false;
                while (!_fixComplete) yield return null;

                // 성공이거나 최종실패(=망치 보정) 후엔 루프 탈출
                bool finalReached = _attempts >= Mathf.Max(1, maxAttempts);
                bool succeededThisRound = _wasLastSuccess;
                if (succeededThisRound || finalReached) succeeded = true;
                // 아니면(=중간 실패) RetryAfterCrow가 이미 마루도리를 호버 위치로 복귀시킨 상태 → 루프 다음 회차에서 StartOscillation
            }

            // 4) 카메라가 End 위치에서 머무는 시간 (다음 페이즈 카메라로 넘어가기 전 여유)
            if (advanceDelay > 0f) yield return new WaitForSeconds(advanceDelay);
            OnFinished?.Invoke();
            if (ScenarioManager.Instance != null) ScenarioManager.Instance.AdvancePhase();
        }

        void StartOscillation()
        {
            if (targetMarudori == null) return;
            // 진동 호버 위치: 정확한 위치 위로 oscillateHeight만큼
            Vector3 hoverPos = _snapWorldPos + Vector3.up * oscillateHeight;
            _leftWorld = hoverPos + Vector3.left * oscillateAmplitude;
            _rightWorld = hoverPos + Vector3.right * oscillateAmplitude;
            // 시작 위치는 중앙 호버 지점
            targetMarudori.position = hoverPos;
            _oscStartTime = Time.time;
            _oscillating = true;

            // 흔들림 시작 — 스윙 루프 효과음 재생/재개(왔다갔다).
            StartSwingSound();

            // 흔들림이 실제로 시작되는 이 시점에 손동작 데모 영상 재생 (인트로 직후가 아니라)
            if (!_playedHandDemoThisPhase && handDemoVideo != null)
            {
                _playedHandDemoThisPhase = true;
                handDemoVideo.PlayDemo();
            }
        }

        void Update()
        {
            if (Hanok.UI.PhaseIntroController.IsIntroActive) return; // 인트로 타이틀 동안 입력 차단
            if (!_oscillating || targetMarudori == null) return;
            float t = (Time.time - _oscStartTime) / oscillatePeriod;
            // sin 진동 (-1 ~ 1)
            float ping = Mathf.Sin(t * Mathf.PI * 2f);
            float u = (ping + 1f) * 0.5f; // 0~1
            targetMarudori.position = Vector3.Lerp(_leftWorld, _rightWorld, u);
        }

        void JudgeAndStop()
        {
            _judged = true;
            _oscillating = false;
            _attempts++;
            PauseSwingSound(); // 박수 쳐서 내려오는 동안 스윙음 일시정지

            // X축 거리만 판정 (Y는 호버 높이로 일정함)
            float dx = Mathf.Abs(targetMarudori.position.x - _snapWorldPos.x);
            bool success = dx <= successRadius;
            bool finalAttempt = _attempts >= Mathf.Max(1, maxAttempts);
            Debug.Log($"[MarudoriMiniGame] 시도 {_attempts}/{maxAttempts} — X 오차={dx:F2}m, 범위={successRadius:F2}m → {(success ? "성공(까치)" : (finalAttempt ? "최종실패(망치)" : "실패(까마귀, 재도전)"))}");

            if (success) StartCoroutine(SuccessSnap());
            else if (!finalAttempt) StartCoroutine(RetryAfterCrow());
            else StartCoroutine(FailCorrect()); // 3번째도 실패 → 기존 망치 뚝딱뚝딱
        }

        /// <summary>실패(최종 아님) — 어긋난 위치로 낙하 → 잠시 머무름 → 까마귀 슉 → 호버 위치로 복귀.</summary>
        IEnumerator RetryAfterCrow()
        {
            // 1) 박수 친 X 위치에서 그대로 어긋난 자리로 낙하 (FailCorrect 앞부분과 동일한 느낌)
            Vector3 fromHover = targetMarudori.position;
            Vector3 missedPos = new Vector3(fromHover.x, _snapWorldPos.y, _snapWorldPos.z);
            float td = 0f;
            while (td < dropDuration)
            {
                td += Time.deltaTime;
                float u = Mathf.Clamp01(td / dropDuration);
                targetMarudori.position = Vector3.Lerp(fromHover, missedPos, u * u);
                yield return null;
            }
            targetMarudori.position = missedPos;

            // 2) 어긋난 자리에 잠시 머무름 (관람객이 "아 안 맞았네" 느낌)
            yield return new WaitForSeconds(failHoldDuration);

            // 3) 까마귀 까악 + 슉
            PlayClip(clipFailKkamagwi);
            if (crowOnFail != null) {
                crowOnFail.gameObject.SetActive(true);
                crowOnFail.ResetToHome();
                crowOnFail.BeginFly();
            }
            yield return new WaitForSeconds(retryDelay);
            OnFail?.Invoke();

            // 4) 마루도리를 다시 호버 위치(중앙 상공)로 부드럽게 올림
            Vector3 fromDown = targetMarudori.position;
            Vector3 hoverPos = _snapWorldPos + Vector3.up * oscillateHeight;
            float tu = 0f;
            float dur = Mathf.Max(0.01f, retryRaiseDuration);
            while (tu < dur)
            {
                tu += Time.deltaTime;
                float u = Mathf.Clamp01(tu / dur);
                float eased = 1f - (1f - u) * (1f - u); // EaseOut
                targetMarudori.position = Vector3.Lerp(fromDown, hoverPos, eased);
                yield return null;
            }
            targetMarudori.position = hoverPos;

            _wasLastSuccess = false;
            _fixComplete = true; // RunSequence 루프가 다음 시도로 넘어가게
        }

        IEnumerator SuccessSnap()
        {
            StopSwingSound(); // 성공 — 스윙음 종료
            PlayClip(clipSuccessKkachi);
            // 성공 — 까치 슉
            if (magpieOnSuccess != null) {
                magpieOnSuccess.gameObject.SetActive(true);
                magpieOnSuccess.ResetToHome();
                magpieOnSuccess.BeginFly();
            }
            // 위에서 정확한 위치로 부드럽게 떨어짐 (EaseIn 가속)
            Vector3 from = targetMarudori.position;
            float t = 0f;
            while (t < dropDuration)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dropDuration);
                float eased = u * u; // EaseIn (가속 낙하)
                targetMarudori.position = Vector3.Lerp(from, _snapWorldPos, eased);
                yield return null;
            }
            targetMarudori.position = _snapWorldPos;

            // 정확한 위치에 끼워지는 순간 — 끼움 효과음 (PlayOneShot으로 볼륨 증폭 가능).
            if (clipFitted != null && audioSource != null)
                audioSource.PlayOneShot(clipFitted, fittedVolume);

            yield return new WaitForSeconds(0.3f);
            yield return FadeInOthers();

            OnSuccess?.Invoke();
            _wasLastSuccess = true;
            _fixComplete = true;
        }

        IEnumerator FailCorrect()
        {
            PlayClip(clipFailKkamagwi);
            // 최종 실패 — 까마귀 슉 (망치 보정과 동시 진행)
            if (crowOnFail != null) {
                crowOnFail.gameObject.SetActive(true);
                crowOnFail.ResetToHome();
                crowOnFail.BeginFly();
            }

            // 1) 어긋난 위치로 낙하 (X 어긋남 유지, Y만 내림)
            Vector3 fromHover = targetMarudori.position;
            Vector3 missedPos = new Vector3(fromHover.x, _snapWorldPos.y, _snapWorldPos.z);
            float td = 0f;
            while (td < dropDuration)
            {
                td += Time.deltaTime;
                float u = Mathf.Clamp01(td / dropDuration);
                targetMarudori.position = Vector3.Lerp(fromHover, missedPos, u * u);
                yield return null;
            }
            targetMarudori.position = missedPos;
            yield return new WaitForSeconds(0.4f);

            // 2) 망치 SetActive(true) — 위치/회전은 사용자가 잡아둔 그대로
            if (correctionHammer != null)
            {
                correctionHammer.transform.position = _hammerOrigPos;
                correctionHammer.transform.rotation = _hammerOrigRot;
                correctionHammer.SetActive(true);
            }
            yield return new WaitForSeconds(0.2f);

            // 3) 망치 뚝딱뚝딱 (회전만)
            for (int i = 0; i < hammerStrikes; i++)
            {
                yield return HammerStrikeOnce();
                PlayClip(clipHammerTuk);
            }

            // 4) 망치질 끝난 후 짧은 딜레이
            yield return new WaitForSeconds(gapAfterStrikes);

            // 5) 마루도리 사라짐 → 정확한 위치에서 이펙트 터짐 → 그 자리에 다시 등장
            targetMarudori.gameObject.SetActive(false);
            yield return new WaitForSeconds(0.15f);
            targetMarudori.position = _snapWorldPos;
            // 옮겨지기 직전 정확한 위치에서 이펙트 한 번 터뜨리고, 살짝 뒤 마루도리 등장
            SpawnHitEffect(_snapWorldPos + hitEffectOffset);
            yield return new WaitForSeconds(0.12f);
            targetMarudori.gameObject.SetActive(true);

            yield return new WaitForSeconds(0.3f);

            // 6) 망치 회전 원위치 + SetActive(false)
            if (correctionHammer != null)
            {
                correctionHammer.transform.rotation = _hammerOrigRot;
                correctionHammer.SetActive(false);
            }

            yield return new WaitForSeconds(0.2f);
            yield return FadeInOthers();

            OnFail?.Invoke();
            _wasLastSuccess = false; // 최종 실패도 끝은 끝(루프 탈출)
            _fixComplete = true;
        }

        /// <summary>
        /// 망치 스윙 1회 — 위치는 그대로, 회전만 변경.
        /// X축으로 뒤로 들었다가(raise) → 앞으로 빠르게 내려치고(hit) → 원자세 복귀(return).
        /// Y축 살짝 흔들기 추가.
        /// </summary>
        IEnumerator HammerStrikeOnce()
        {
            if (correctionHammer == null) { Debug.LogWarning("[MarudoriMiniGame] correctionHammer null"); yield break; }
            var h = correctionHammer.transform;

            // Y축 고정 오프셋 (월드 Y, 카메라에 옆모습 보이게)
            Quaternion yOffsetRot = Quaternion.AngleAxis(yOffsetAngle, Vector3.up);

            // 베이스 = Y 오프셋 적용된 원자세 (월드 Y로 회전 — 좌측 곱)
            Quaternion baseRot = yOffsetRot * _hammerOrigRot;

            // 스윙 축은 월드 좌표 (좌측 곱). 망치 머리가 아래로 가는 방향으로 회전
            Vector3 axis = strikeAxisWorld.sqrMagnitude < 1e-4f ? Vector3.right : strikeAxisWorld.normalized;
            Quaternion raisedRot = Quaternion.AngleAxis(-strikeAngleX, axis) * baseRot;        // 뒤로 들기
            Quaternion hitRot = Quaternion.AngleAxis(strikeAngleX * 0.4f, axis) * baseRot;     // 앞으로 내려친 자세
            Quaternion restRot = baseRot;

            // 위치는 항상 원위치 고정
            h.position = _hammerOrigPos;

            // (a) 뒤로 들기 (ease-out)
            float e = 0f;
            while (e < strikeRaiseDuration)
            {
                e += Time.deltaTime;
                float u = Mathf.Clamp01(e / strikeRaiseDuration);
                float eu = 1f - (1f - u) * (1f - u);
                h.rotation = Quaternion.Slerp(restRot, raisedRot, eu);
                yield return null;
            }
            h.rotation = raisedRot;

            // (b) 내려치기 (ease-in 가속)
            e = 0f;
            while (e < strikeHitDuration)
            {
                e += Time.deltaTime;
                float u = Mathf.Clamp01(e / strikeHitDuration);
                float eu = u * u;
                h.rotation = Quaternion.Slerp(raisedRot, hitRot, eu);
                yield return null;
            }
            h.rotation = hitRot;
            yield return new WaitForSeconds(0.05f);

            // (c) 원자세 복귀
            e = 0f;
            while (e < strikeReturnDuration)
            {
                e += Time.deltaTime;
                float u = Mathf.Clamp01(e / strikeReturnDuration);
                h.rotation = Quaternion.Slerp(hitRot, restRot, u);
                yield return null;
            }
            h.rotation = restRot;
        }

        IEnumerator ScaleLerp(Transform t, Vector3 from, Vector3 to, float dur)
        {
            float e = 0f;
            while (e < dur)
            {
                e += Time.deltaTime;
                float u = Mathf.Clamp01(e / dur);
                float eased = 1f - (1f - u) * (1f - u);
                t.localScale = Vector3.LerpUnclamped(from, to, eased);
                yield return null;
            }
            t.localScale = to;
        }

        IEnumerator FadeInOthers()
        {
            // 나머지 마루도리들 SetActive(true) — 약간 시차를 두고 하나씩
            float gap = Mathf.Max(0.01f, fadeInDuration / Mathf.Max(1, othersToFadeIn.Count));
            foreach (var tr in othersToFadeIn)
            {
                if (tr == null) continue;
                tr.gameObject.SetActive(true);
                yield return new WaitForSeconds(gap);
            }
        }

        void PlayClip(AudioClip clip)
        {
            if (clip == null || audioSource == null) return;
            audioSource.PlayOneShot(clip);
        }

        // ── 스윙 루프음 (왔다갔다) — 재생/일시정지/정지 ──
        void StartSwingSound()
        {
            if (swingAudioSource == null) return;
            if (swingLoopClip != null && swingAudioSource.clip != swingLoopClip)
                swingAudioSource.clip = swingLoopClip;
            swingAudioSource.loop = true;
            swingAudioSource.volume = swingVolume;
            if (!swingAudioSource.isPlaying)
            {
                swingAudioSource.UnPause();                              // 일시정지였으면 이어서
                if (!swingAudioSource.isPlaying) swingAudioSource.Play(); // 처음이면 새로 재생
            }
        }

        void PauseSwingSound()
        {
            if (swingAudioSource != null && swingAudioSource.isPlaying) swingAudioSource.Pause();
        }

        void StopSwingSound()
        {
            if (swingAudioSource != null) swingAudioSource.Stop();
        }

        void SpawnHitEffect(Vector3 worldPos)
        {
            if (hitEffectPrefab == null) return;
            var fx = Instantiate(hitEffectPrefab, worldPos, Quaternion.identity);
            fx.SetActive(true);
            // 파티클: looping OFF + Play, 가장 긴 수명 추적 후 자동 파괴
            float life = 2f;
            var pss = fx.GetComponentsInChildren<ParticleSystem>(true);
            foreach (var ps in pss)
            {
                var main = ps.main;
                main.loop = false;
                ps.Play(true);
                float l = main.duration + main.startLifetime.constantMax;
                if (l > life) life = l;
            }
            Destroy(fx, life + 0.5f);
        }

#if UNITY_EDITOR
        [ContextMenu("Force Success")]
        private void EditorForceSuccess() { if (Application.isPlaying) { _oscillating = false; _judged = true; StartCoroutine(SuccessSnap()); } }
        [ContextMenu("Force Fail")]
        private void EditorForceFail() { if (Application.isPlaying) { _oscillating = false; _judged = true; StartCoroutine(FailCorrect()); } }
#endif
    }
}
