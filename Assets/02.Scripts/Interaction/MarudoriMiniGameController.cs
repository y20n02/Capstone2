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

        private bool _oscillating;
        private bool _judged;
        private bool _fixComplete;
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

            StartCoroutine(RunSequence());
        }

        IEnumerator RunSequence()
        {
            // 1) 마루대공 적층 (카메라는 Start에 머무름)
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

            // 3) 타겟 마루도리 SetActive(true) — 호버 위치에서 바로 등장
            if (targetMarudori != null) targetMarudori.gameObject.SetActive(true);

            // 4) 진동 시작
            StartOscillation();

            // 3) 박수 대기
            while (!_judged)
            {
                bool clapped = false;
                if (useSpaceKeyAsClap && Input.GetKeyDown(KeyCode.Space)) clapped = true;
                if (clapDetector != null && clapDetector.ConsumeClap()) clapped = true;
                if (clapped) JudgeAndStop();
                yield return null;
            }

            // 4) Fix 코루틴(Success/Fail) 완료 대기
            while (!_fixComplete) yield return null;

            // 5) 카메라가 End 위치에서 머무는 시간 (다음 페이즈 카메라로 넘어가기 전 여유)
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
        }

        void Update()
        {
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

            // X축 거리만 판정 (Y는 호버 높이로 일정함)
            float dx = Mathf.Abs(targetMarudori.position.x - _snapWorldPos.x);
            bool success = dx <= successRadius;
            Debug.Log($"[MarudoriMiniGame] 박수 감지 — X 오차={dx:F2}m, 성공범위={successRadius:F2}m → {(success ? "성공(까치)" : "실패(까마귀)")}");

            if (success) StartCoroutine(SuccessSnap());
            else StartCoroutine(FailCorrect());
        }

        IEnumerator SuccessSnap()
        {
            PlayClip(clipSuccessKkachi);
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

            yield return new WaitForSeconds(0.3f);
            yield return FadeInOthers();

            OnSuccess?.Invoke();
            _fixComplete = true;
        }

        IEnumerator FailCorrect()
        {
            PlayClip(clipFailKkamagwi);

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

            // 5) 마루도리 사라짐 → 정확한 위치로 워프 → 다시 등장
            targetMarudori.gameObject.SetActive(false);
            yield return new WaitForSeconds(0.15f);
            targetMarudori.position = _snapWorldPos;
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

#if UNITY_EDITOR
        [ContextMenu("Force Success")]
        private void EditorForceSuccess() { if (Application.isPlaying) { _oscillating = false; _judged = true; StartCoroutine(SuccessSnap()); } }
        [ContextMenu("Force Fail")]
        private void EditorForceFail() { if (Application.isPlaying) { _oscillating = false; _judged = true; StartCoroutine(FailCorrect()); } }
#endif
    }

    /// <summary>
    /// 양손 박수 감지. Leap 손이 빠르게 가까워지면 박수로 판정.
    /// MarudoriMiniGameController가 ConsumeClap()로 체크.
    /// </summary>
    public class ClapDetector : MonoBehaviour
    {
        public Leap.LeapProvider leapProvider;
        [Tooltip("양손 사이 거리가 이 값 이하일 때 박수 후보.")]
        public float clapDistance = 0.1f;
        [Tooltip("양손이 가까워지는 속도가 이 값 이상이어야 박수로 판정 (m/s).")]
        public float clapApproachSpeed = 0.6f;
        [Tooltip("한 번 박수 감지 후 이 시간 동안 추가 감지 차단.")]
        public float cooldown = 0.5f;

        private Vector3 _prevLeft, _prevRight;
        private bool _hasPrev;
        private float _lastClapTime;
        private bool _pendingClap;

        public bool ConsumeClap()
        {
            if (_pendingClap) { _pendingClap = false; return true; }
            return false;
        }

        void Update()
        {
            if (leapProvider == null) return;
            var frame = leapProvider.CurrentFrame;
            if (frame == null || frame.Hands.Count < 2) { _hasPrev = false; return; }

            Vector3 left = Vector3.zero, right = Vector3.zero;
            bool hasL = false, hasR = false;
            foreach (var h in frame.Hands)
            {
                if (h.IsLeft) { left = h.PalmPosition; hasL = true; }
                else { right = h.PalmPosition; hasR = true; }
            }
            if (!hasL || !hasR) { _hasPrev = false; return; }

            float dist = Vector3.Distance(left, right);

            if (_hasPrev && Time.time - _lastClapTime > cooldown)
            {
                float prevDist = Vector3.Distance(_prevLeft, _prevRight);
                float approachSpeed = (prevDist - dist) / Time.deltaTime;
                if (dist < clapDistance && approachSpeed > clapApproachSpeed)
                {
                    _pendingClap = true;
                    _lastClapTime = Time.time;
                }
            }
            _prevLeft = left;
            _prevRight = right;
            _hasPrev = true;
        }
    }
}
