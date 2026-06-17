using System.Collections;
using System.Collections.Generic;
using Leap;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using UnityEngine.VFX;

namespace Hanok.Interaction
{
    /// <summary>
    /// 창방(양쪽 끝을 동시에 망치질해서 끼우는 부재) 페이즈.
    /// - 오른쪽 끝: 프로그램이 일정 박자로 자동 망치질 (자동 망치 모델이 위에서 내려옴)
    /// - 왼쪽 끝: 체험자가 손에 망치 들고 같은 박자에 맞춰 침
    /// - 둘이 동시에 치면(timingTolerance 안) 성공 → 창방 안쪽으로 살짝 끼워짐
    /// - 엇박/누락이면 실패 → 창방 살짝 기울어짐 (wobble) 후 회복
    /// - requiredSuccessCount 만큼 성공하면 완료
    /// </summary>
    [DisallowMultipleComponent]
    public class ChangbangController : MonoBehaviour
    {
        [Header("Leap")]
        public LeapProvider leapProvider;

        [Header("Scene Objects")]
        [Tooltip("창방 부재 자체 — 결구 진행 시 안쪽으로 살짝 이동, 실패 시 기울임(Z축 wobble) 적용.")]
        public Transform changbang;
        [Tooltip("이 페이즈 동안 숨길 다른 창방 조각들. 기둥처럼 타겟 하나만 보이게. OnEnable=숨김, OnDisable=복원.")]
        public GameObject[] otherPiecesToHide;
        [Tooltip("이 페이즈 동안 숨길 손 모델 GameObject. 자동망치/사용자망치만 보이게. OnEnable=숨김, OnDisable=복원.")]
        public GameObject[] handVisualsToHide;

        [Header("Split View (선택)")]
        [Tooltip("페이즈 동안 비활성화할 메인 카메라. 보통 Main Camera.")]
        public UnityEngine.Camera mainCameraToDisable;
        [Tooltip("페이즈 동안 활성화할 분할 카메라들 (왼쪽/오른쪽 viewport 미리 설정).")]
        public UnityEngine.Camera[] splitCamerasToEnable;
        [Tooltip("페이즈 동안 활성화할 오버레이 (예: YOU / 컴퓨터 라벨 Canvas).")]
        public GameObject[] overlayToActivate;
        [Tooltip("분할 전환 중 페이드용 검정 풀스크린 Image. 켜져있는 Canvas 위에 놓을 것.")]
        public Image splitFadePanel;
        [Tooltip("페이드 전체 시간(초). 절반은 to-black, 나머지 절반은 from-black.")]
        public float splitFadeDuration = 0.5f;
        [Tooltip("체험자가 망치질해야 하는 왼쪽 끝 위치 (손이 이 위치 근처에서 망치 모션해야 인정).")]
        public Transform leftEnd;
        [Tooltip("자동 망치가 내려치는 오른쪽 끝 위치.")]
        public Transform rightEnd;
        [Tooltip("자동 망치 비주얼 (위에서 내려와서 rightEnd 위치를 침). 시작 시 raisedOffset만큼 위에 위치.")]
        public Transform autoHammerVisual;
        [Tooltip("사용자 망치 비주얼 (leftEnd 위치). 사용자가 손으로 스윙 모션 시 자동으로 같이 휘둘러짐.")]
        public Transform userHammerVisual;

        [Header("Auto Hammer Animation")]
        [Tooltip("자동 망치가 박자 직전 대기하는 높이 (rightEnd 위로 얼마나).")]
        public float raisedOffset = 0.3f;
        [Tooltip("내려치는 데 걸리는 시간(초). 빠른 임팩트.")]
        public float strikeDownDuration = 0.15f;
        [Tooltip("올라가는 데 걸리는 시간(초). 다음 박자까지 부드럽게 — 자동 모드면 OnEnable에서 beatInterval에 맞춰 자동 보정.")]
        public float strikeUpDuration = 0.35f;
        [Tooltip("ON이면 strikeUpDuration을 beatInterval - strikeDownDuration - 0.15s로 자동 조정해서 망치가 cycle 내내 부드럽게 움직임.")]
        public bool autoFitStrikeUp = true;
        [Tooltip("회전 스윙 각도(도). 0이면 평행이동만, >0이면 raised에서 swing back, lowered에서 0도로 swing down.")]
        public float swingAngleDeg = 60f;
        [Tooltip("회전 축(로컬). 보통 (1,0,0) = X축 기준 앞뒤 스윙.")]
        public Vector3 swingAxis = Vector3.right;
        [Tooltip("망치 메시 추가 회전 보정(도). 0,0,0이면 원본 상태. 망치가 옆면으로 친다면 (0,90,0) (0,0,90) (90,0,0) 등 90도씩 시도해서 면이 빔쪽으로 향하게 맞춤. Pivot이 아닌 메시 자식에 적용.")]
        public Vector3 hammerMeshExtraRotation = Vector3.zero;

        [Header("Timing")]
        [Tooltip("자동 망치 박자 간격(초). beatTickSound 클립 길이 + betweenBeatRestTime로 자동 보정.")]
        public float beatInterval = 1.5f;
        [Tooltip("'하나둘' 클립 끝나고 다음 박자까지의 추가 휴식 시간(초). OnEnable에서 beatInterval = max(beatInterval, clipLen + restTime).")]
        public float betweenBeatRestTime = 0.6f;
        [Tooltip("성공 인정 시간 창(초). 0.25면 ±0.25s 폭(=0.5s) 인정. 너무 넓으면 미스인 줄 알았던 swing이 성공으로 카운트되어 자동망치가 일찍 멈추는 현상 발생. 0.15 권장.")]
        public float timingTolerance = 0.15f;
        [Tooltip("성공 누적 N회 → 완료.")]
        public int requiredSuccessCount = 3;
        [Tooltip("자동 망치 내려치기 직전 cue 표시 선행 시간(초). 사용자가 박자를 예측할 수 있게.")]
        public float leadCueTime = 0.5f;
        [Tooltip("시작 시 첫 박자까지 추가로 대기할 시간(초). 페이즈 진입 즉시 치지 않도록.")]
        public float warmupDelay = 1f;

        [Header("User Strike Detection")]
        [Tooltip("왼손 손바닥 Y속도가 이 값보다 빠르게 아래로 향하면 망치 모션으로 인정. 너무 낮으면 미세 움직임도 swing으로 잘못 인식. 1.0~1.5 권장.")]
        public float strikeVelocity = 1.2f;
        [Tooltip("연속된 swing 사이 최소 간격(초). 한 번 휘두른 손동작이 여러 edge로 다중 인식되는 것 방지.")]
        public float swingCooldown = 0.7f;
        [Tooltip("OFF면 손이 어디 있든 휘두르기만 하면 인정. ON이면 손이 leftEnd 근처에 있어야 함.")]
        public bool requireHandNearLeftEnd = false;
        [Tooltip("requireHandNearLeftEnd=ON일 때만 사용. 손이 leftEnd로부터 이 거리 안에 있어야 망치질 인정.")]
        public float leftTargetRadius = 0.25f;
        [Tooltip("어느 손을 사용할지. Either면 가장 가까운 손 사용.")]
        public HandSide userHand = HandSide.Either;

        public enum HandSide { Left, Right, Either }

        [Header("Insert / Wobble Feedback")]
        [Tooltip("성공 시 창방을 안쪽으로 밀어넣는 총 거리. 분할은 requiredSuccessCount번에 걸쳐 균등.")]
        public Vector3 totalInsertOffset = new Vector3(0f, 0f, -0.1f);
        [Tooltip("성공 시 끼워지는 애니메이션 시간(초).")]
        public float insertDuration = 0.25f;
        [Tooltip("실패 시 기울어지는 각도(도, Z축).")]
        public float wobbleAngleOnMiss = 8f;
        [Tooltip("기울임 회복 속도 (높을수록 빨리 펴짐).")]
        public float wobbleRecoverSpeed = 3f;

        [Header("Optional Cue UI")]
        [Tooltip("자동 망치 직전 깜빡일 큐 GameObject (rightEnd 위의 동그라미 등). 없어도 됨.")]
        public GameObject beatCue;

        [Header("Hit FX (선택)")]
        [Tooltip("왼쪽(사용자) 히트존의 ChangbangHitZone — 충격파 트리거.")]
        public ChangbangHitZone leftHitFX;
        [Tooltip("오른쪽(자동) 히트존의 ChangbangHitZone — 충격파 트리거.")]
        public ChangbangHitZone rightHitFX;

        [Header("Hit VFX (VFX Graph)")]
        [Tooltip("플레이어가 박자 타이밍을 맞춰 성공했을 때만 재생할 VFX (예: PlayerHammer_vfx). 미스 때는 안 나옴.")]
        public VisualEffect playerHitVfx;
        [Tooltip("자동 망치가 매 박자 내려칠 때마다 재생할 VFX (예: AutoHammer_vfx). 자동은 항상 정박이라 박자마다 발동.")]
        public VisualEffect autoBeatVfx;

        [Header("Hit VFX Timing (플레이 중 실시간 조절)")]
        [Tooltip("자동 VFX 발동 시점(초) = '박자' 기준 보정. 0 = 박자(망치 스윙 시작) 순간. " +
                 "양수 = 더 늦게, 음수 = 박자보다 '먼저' 발동(VFX가 늦게 보이면 음수로 당겨 맞춤). 플레이 중 인스펙터에서 바로 조절 가능.")]
        [Range(-1f, 1f)] public float autoVfxOffset = 0f;
        [Tooltip("플레이어 VFX 발동 시점(초) = '스윙 인식' 기준 보정. 0 = 스윙 인식 순간. 양수 = 더 늦게. (반응형이라 0보다 일찍은 불가.)")]
        [Range(-1f, 1f)] public float playerVfxOffset = 0f;

        [Header("Optional Audio")]
        [Tooltip("창방 제목 UI가 끝나고 3·2·1 카운트다운이 시작될 때 1회 재생할 사운드.")]
        public AudioSource countdownStartSound;
        [Range(0f, 3f)]
        [Tooltip("창방 카운트다운 시작음 볼륨(1 초과면 증폭).")]
        public float countdownVolume = 1.5f;
        [Tooltip("박자 직전 재생되는 카운트 사운드 (예: '하나! 둘!'). 클립 끝이 박자 시점과 일치하도록 자동으로 preroll 만큼 앞서 재생.")]
        public AudioSource beatTickSound;
        [Tooltip("틱 사운드를 박자보다 얼마나 앞서 시작할지(초). 0이면 AudioClip 길이를 자동 사용 → 클립 끝이 정확히 박자와 일치.")]
        public float beatTickPreroll = 0f;
        public AudioSource hitSound;
        public AudioSource missSound;
        public AudioSource autoStrikeSound;
        [Tooltip("창방 결구 완료 시 1회 재생.")]
        public AudioSource completeSound;
        [Tooltip("3번째 성공 후 완료 사운드 재생까지 대기 시간(초). 마지막 hit 사운드/임팩트가 끝난 후 재생되게.")]
        public float completionDelay = 0.8f;

        [Header("Events")]
        public UnityEvent onSuccessHit;
        public UnityEvent onMissHit;
        public UnityEvent onChangbangComplete;

        [Header("Completion Flow")]
        [Tooltip("완료 후 숨겨둔 다른 창방들을 짧게 자동 등장시킴.")]
        public bool animateOtherPiecesOnComplete = true;
        [Tooltip("다른 창방들이 최종 위치보다 이만큼 위에서 내려오며 나타남.")]
        public Vector3 otherPieceRevealOffset = new Vector3(0f, 0.35f, 0f);
        public float otherPieceRevealDuration = 0.35f;
        public float otherPieceRevealStagger = 0.08f;
        [Tooltip("창방 결구가 끝나면 주두 단계로 이동.")]
        public bool advanceToJuduPhaseOnComplete = true;
        public ScenarioManager.ScenarioPhase juduPhase = ScenarioManager.ScenarioPhase.Roof;
        public float advancePhaseDelay = 0.35f;

        [Header("Intro Countdown")]
        [Tooltip("ON이면 손이 잡힌 직후 규칙 안내 → 3,2,1 → 시작! 후 박자 시작.")]
        public bool useIntroCountdown = true;
        [Tooltip("규칙 안내 텍스트가 표시되는 시간(초).")]
        public float introMessageDuration = 2.0f;
        [Tooltip("3/2/1 한 칸당 시간(초).")]
        public float countdownStepDuration = 0.8f;
        [Tooltip("시작! 표시 시간(초).")]
        public float goLabelDuration = 0.6f;
        [Tooltip("규칙 텍스트 사라진 후 분할 뷰 + YOU/컴퓨터 라벨이 자리잡을 시간(초). 그 다음 카운트다운 시작.")]
        public float splitTransitionPause = 0.7f;
        [Tooltip("(레거시) 3D world TextMesh. 화면 고정 UI가 필요하면 countdownLabelUI 사용 권장.")]
        public TextMesh countdownLabel;
        [Tooltip("화면 고정 UI Text (Screen Space - Overlay Canvas 안에 둠). 우선순위 높음.")]
        public Text countdownLabelUI;
        [TextArea] public string introText = "박자에 맞춰\n양쪽 끝을 동시에 망치질!";
        [Tooltip("인트로 규칙 안내를 텍스트 대신 이 이미지로 표시 (예: 창방타이틀텍스트 PNG). 셋되면 introText 대신 이 이미지를 introMessageDuration 동안 표시.")]
        public UnityEngine.UI.Image introTitleImage;
        [Tooltip("3,2,1 카운트다운을 텍스트 대신 이미지로. [0]=숫자1, [1]=숫자2, [2]=숫자3 오브젝트(각각 layer+main 포함). 셋되면 숫자 텍스트 대신 사용.")]
        public GameObject[] countdownNumberImages;
        [Tooltip("'시작!' 을 텍스트 대신 이미지로. 셋되면 goText 대신 이 오브젝트를 표시.")]
        public GameObject goImage;
        public string goText = "시작!";

        [Header("Debug")]
        public bool logTransitions = true;
        public bool startPausedUntilHandSeen = true;
        [Tooltip("ON이면 T 키로 플레이어 망치질을 시뮬레이션(립모션 없이 타이밍 테스트). " +
                 "손이 없어 페이즈가 멈춰있으면 첫 T가 페이즈를 시작시키고, 이후 T는 박자에 맞춰 망치질.")]
        public bool debugTestKeyT = true;

        // ── Runtime ─────────────────────────────────────────────
        private float _nextAutoHitTime;
        /// <summary>다음 자동 박자 시각(Time.time). HitZone 비주얼이 수축 타이밍 계산용으로 읽음.</summary>
        public float NextAutoHitTime => _nextAutoHitTime;
        private bool _hammerCommittedThisBeat;
        private bool _wasStrikingUser;
        private int  _successCount;
        private float _currentWobble;
        private Vector3 _changbangStartLocalPos;
        private Coroutine _autoHammerRoutine;
        private Vector3 _autoHammerStartLocalPos;
        private Quaternion _autoHammerStartLocalRot;
        private Coroutine _userHammerRoutine;
        private Vector3 _userHammerStartLocalPos;
        private Quaternion _userHammerStartLocalRot;
        private Coroutine _introRoutine;
        private bool _introDone;
        private bool _tickPlayedThisBeat;
        private bool _autoVfxFired;   // 이번 박자에 자동 VFX를 이미 발동했는지 (예측 발동 중복 방지)
        private float _lastSwingTime = -999f;
        private Quaternion _autoHammerMeshOriginalRot;
        private Quaternion _userHammerMeshOriginalRot;
        private bool _hammerMeshRotationCached;
        private bool _completed;
        private bool _started;

        // 손 재인식 grace
        private float _userLastSeenTime;
        private const float handLostThreshold = 0.15f;

        private void Awake()
        {
            if (leapProvider == null) leapProvider = FindAnyObjectByType<LeapProvider>();
            if (changbang != null) _changbangStartLocalPos = changbang.localPosition;

            // 망치 pivot의 base 회전을 강제로 identity로 (스트라이크 포즈). 스윙은 여기서 -swingAngle로 raised.
            // 이전에 scene에서 pivot이 raised pose로 저장되어 있어서 swing 범위가 어긋났던 버그 방지.
            if (autoHammerVisual != null)
            {
                autoHammerVisual.localRotation = Quaternion.identity;
                _autoHammerStartLocalPos = autoHammerVisual.localPosition;
                _autoHammerStartLocalRot = Quaternion.identity;
            }
            if (userHammerVisual != null)
            {
                userHammerVisual.localRotation = Quaternion.identity;
                _userHammerStartLocalPos = userHammerVisual.localPosition;
                _userHammerStartLocalRot = Quaternion.identity;
            }
            ApplyHammerMeshCorrection();
            Debug.Log($"[ChangbangController] Awake — requiredSuccessCount={requiredSuccessCount} beatInterval={beatInterval} timingTolerance={timingTolerance}");
            ShowCue(false);
        }

        private void OnEnable()
        {
            _started = false;
            _completed = false;
            _introDone = !useIntroCountdown;
            _successCount = 0;
            _currentWobble = 0f;
            _hammerCommittedThisBeat = false;
            _tickPlayedThisBeat = false;
            _autoVfxFired = false;
            _lastSwingTime = -999f;

            // 박자 간격을 클립 길이 + 휴식시간으로 자동 보정 (사용자 설정값이 더 크면 보존)
            if (beatTickSound != null && beatTickSound.clip != null)
            {
                float minInterval = beatTickSound.clip.length + Mathf.Max(0f, betweenBeatRestTime);
                beatInterval = Mathf.Max(beatInterval, minInterval);
            }

            if (changbang != null) changbang.localPosition = _changbangStartLocalPos;

            // 자동 망치 transform 초기 상태로 리셋 (이전 swing 중간에 페이즈 재진입 대비)
            if (_autoHammerRoutine != null) { StopCoroutine(_autoHammerRoutine); _autoHammerRoutine = null; }
            if (autoHammerVisual != null)
            {
                autoHammerVisual.localPosition = _autoHammerStartLocalPos;
                autoHammerVisual.localRotation = _autoHammerStartLocalRot * Quaternion.AngleAxis(-swingAngleDeg, swingAxis.sqrMagnitude < 0.0001f ? Vector3.right : swingAxis);
            }
            if (_userHammerRoutine != null) { StopCoroutine(_userHammerRoutine); _userHammerRoutine = null; }
            if (userHammerVisual != null)
            {
                userHammerVisual.localPosition = _userHammerStartLocalPos;
                userHammerVisual.localRotation = _userHammerStartLocalRot * Quaternion.AngleAxis(-swingAngleDeg, swingAxis.sqrMagnitude < 0.0001f ? Vector3.right : swingAxis);
            }

            // strikeUpDuration 자동 보정 — 망치가 cycle 거의 끝까지 부드럽게 올라가도록
            if (autoFitStrikeUp)
            {
                float fit = beatInterval - strikeDownDuration - 0.15f;
                if (fit > 0.2f) strikeUpDuration = fit;
            }

            _nextAutoHitTime = Time.time + warmupDelay + beatInterval;
            SetOtherPiecesVisible(false);
            SetHandVisualsVisible(false);
            SetSplitViewActive(!useIntroCountdown);
            SetVisualsActive(true);
            SetLabel("");

            // VFX는 트리거(성공/박자) 때만 재생 — 진입 시 정지 상태로
            if (playerHitVfx != null) playerHitVfx.Stop();
            if (autoBeatVfx != null) autoBeatVfx.Stop();
        }

        private void OnDisable()
        {
            SetOtherPiecesVisible(true);
            SetHandVisualsVisible(true);
            SetSplitViewActive(false);
            SetVisualsActive(false); // 히트존/망치는 ChangbangPhase 외부에 parented됐을 수 있어서 명시 숨김
            if (_introRoutine != null) StopCoroutine(_introRoutine);
            _introRoutine = null;
            SetLabel("");
        }

        /// <summary>
        /// LeftEnd/RightEnd(히트존 링) + AutoHammer/UserHammer 비주얼들의 활성 토글.
        /// Group63 자식으로 재부모화돼서 ChangbangPhase 라이프사이클에 묶이지 않으므로 명시적으로 처리.
        /// </summary>
        private void SetVisualsActive(bool active)
        {
            if (leftEnd != null) leftEnd.gameObject.SetActive(active);
            if (rightEnd != null) rightEnd.gameObject.SetActive(active);
            if (autoHammerVisual != null) autoHammerVisual.gameObject.SetActive(active);
            if (userHammerVisual != null) userHammerVisual.gameObject.SetActive(active);
        }

        private void SetLabel(string s)
        {
            if (countdownLabelUI != null)
            {
                countdownLabelUI.text = s;
                if (countdownLabelUI.transform.parent != null)
                    countdownLabelUI.transform.parent.gameObject.SetActive(!string.IsNullOrEmpty(s));
                else
                    countdownLabelUI.gameObject.SetActive(!string.IsNullOrEmpty(s));
            }
            if (countdownLabel != null) countdownLabel.text = s;
        }

        private void ShowCountdownNumber(int n)
        {
            // 카운트다운 캔버스 켜고 텍스트는 비움 → 숫자 이미지만 표시
            if (countdownLabelUI != null)
            {
                if (countdownLabelUI.transform.parent != null) countdownLabelUI.transform.parent.gameObject.SetActive(true);
                else countdownLabelUI.gameObject.SetActive(true);
                countdownLabelUI.text = "";
            }
            if (countdownNumberImages != null)
                for (int i = 0; i < countdownNumberImages.Length; i++)
                    if (countdownNumberImages[i] != null) countdownNumberImages[i].SetActive((i + 1) == n);
        }

        private void HideCountdownNumbers()
        {
            if (countdownNumberImages != null)
                foreach (var go in countdownNumberImages) if (go != null) go.SetActive(false);
        }

#if UNITY_EDITOR
        [ContextMenu("Create Countdown UI Canvas")]
        private void CreateCountdownUICanvas()
        {
            // 기존 자식 Canvas 제거
            var existing = transform.Find("CountdownCanvas");
            if (existing != null) UnityEditor.Undo.DestroyObjectImmediate(existing.gameObject);

            var canvasGO = new GameObject("CountdownCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGO.transform.SetParent(transform, false);
            var canvas = canvasGO.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = canvasGO.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            var textGO = new GameObject("CountdownText", typeof(RectTransform));
            textGO.transform.SetParent(canvasGO.transform, false);
            var rt = textGO.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, 80f);
            rt.sizeDelta = new Vector2(1200f, 400f);

            var txt = textGO.AddComponent<Text>();
            txt.text = "";
            txt.alignment = TextAnchor.MiddleCenter;
            txt.fontSize = 96;
            txt.color = Color.white;
            txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            // 외곽선
            var outline = textGO.AddComponent<Outline>();
            outline.effectColor = Color.black;
            outline.effectDistance = new Vector2(2f, -2f);
            // 그림자
            var shadow = textGO.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.5f);
            shadow.effectDistance = new Vector2(3f, -3f);

            countdownLabelUI = txt;
            canvasGO.SetActive(false); // 비활성 상태로 시작 (SetLabel이 토글)

            UnityEditor.EditorUtility.SetDirty(this);
            Debug.Log("[ChangbangController] Countdown UI Canvas 생성 완료. countdownLabelUI 자동 연결됨.");
        }
#endif

        private IEnumerator IntroCountdownRoutine()
        {
            // 1) 풀스크린 메인카메라로 규칙 안내 (이미지 셋되면 이미지, 없으면 텍스트)
            SetSplitViewActive(false);
            if (introTitleImage != null)
            {
                introTitleImage.transform.parent.gameObject.SetActive(true);
                introTitleImage.gameObject.SetActive(true);
            }
            else SetLabel(introText);
            yield return new WaitForSeconds(introMessageDuration);
            if (introTitleImage != null)
            {
                introTitleImage.gameObject.SetActive(false);
                introTitleImage.transform.parent.gameObject.SetActive(false);
            }
            else SetLabel("");

            // 2) 풀스크린 → 2분할 페이드 전환 (검정 페이드 중 카메라 swap)
            yield return StartCoroutine(FadeToSplitRoutine(true));
            yield return new WaitForSeconds(splitTransitionPause);

            // 3) 3, 2, 1 (이미지 셋되면 이미지, 없으면 텍스트)
            // 제목 UI가 끝나고 카운트다운 UI가 나오는 순간 — 카운트다운 시작음 (PlayOneShot으로 볼륨 증폭 가능).
            if (countdownStartSound != null && countdownStartSound.clip != null)
                countdownStartSound.PlayOneShot(countdownStartSound.clip, countdownVolume);
            bool useNumImages = countdownNumberImages != null && countdownNumberImages.Length >= 3;
            for (int n = 3; n >= 1; n--)
            {
                if (useNumImages) ShowCountdownNumber(n);
                else SetLabel(n.ToString());
                yield return new WaitForSeconds(countdownStepDuration);
            }
            HideCountdownNumbers();

            // 4) 시작! (이미지 셋되면 이미지, 없으면 텍스트)
            if (goImage != null)
            {
                if (countdownLabelUI != null)
                {
                    if (countdownLabelUI.transform.parent != null) countdownLabelUI.transform.parent.gameObject.SetActive(true);
                    else countdownLabelUI.gameObject.SetActive(true);
                    countdownLabelUI.text = "";
                }
                goImage.SetActive(true);
            }
            else SetLabel(goText);
            yield return new WaitForSeconds(goLabelDuration);
            if (goImage != null) goImage.SetActive(false);
            else SetLabel("");

            // 5) 게임 시작
            _introDone = true;
            _nextAutoHitTime = Time.time + warmupDelay + beatInterval;
            _introRoutine = null;
        }

        private void SetOtherPiecesVisible(bool visible)
        {
            if (otherPiecesToHide == null) return;
            for (int i = 0; i < otherPiecesToHide.Length; i++)
            {
                var go = otherPiecesToHide[i];
                if (go != null && go.activeSelf != visible) go.SetActive(visible);
            }
        }

        private void SetHandVisualsVisible(bool visible)
        {
            if (handVisualsToHide == null) return;
            for (int i = 0; i < handVisualsToHide.Length; i++)
            {
                var go = handVisualsToHide[i];
                if (go != null && go.activeSelf != visible) go.SetActive(visible);
            }
        }

        private IEnumerator FadeToSplitRoutine(bool toSplit)
        {
            float half = Mathf.Max(0.01f, splitFadeDuration * 0.5f);

            // Fade to black
            if (splitFadePanel != null)
            {
                splitFadePanel.gameObject.SetActive(true);
                if (splitFadePanel.transform.parent != null) splitFadePanel.transform.parent.gameObject.SetActive(true);
                yield return FadeImageAlpha(splitFadePanel, 0f, 1f, half);
            }
            else
            {
                yield return new WaitForSeconds(half);
            }

            // Swap cameras while black
            SetSplitViewActive(toSplit);

            // Fade from black
            if (splitFadePanel != null)
            {
                yield return FadeImageAlpha(splitFadePanel, 1f, 0f, half);
                splitFadePanel.gameObject.SetActive(false);
            }
            else
            {
                yield return new WaitForSeconds(half);
            }
        }

        private IEnumerator FadeImageAlpha(Image img, float from, float to, float dur)
        {
            float e = 0f;
            Color c = img.color;
            while (e < dur)
            {
                e += Time.deltaTime;
                float t = Mathf.Clamp01(e / dur);
                c.a = Mathf.Lerp(from, to, t);
                img.color = c;
                yield return null;
            }
            c.a = to;
            img.color = c;
        }

        private void SetSplitViewActive(bool active)
        {
            // 분할로 갈 때: 메인 카메라의 현재 pose를 복사해서 각 split cam이 자기 끝쪽으로 평행이동
            if (active && mainCameraToDisable != null && splitCamerasToEnable != null && leftEnd != null && rightEnd != null)
            {
                MatchSplitCamerasToMain();
            }

            if (mainCameraToDisable != null) mainCameraToDisable.enabled = !active;
            if (splitCamerasToEnable != null)
            {
                for (int i = 0; i < splitCamerasToEnable.Length; i++)
                {
                    var c = splitCamerasToEnable[i];
                    if (c != null) { c.gameObject.SetActive(active); c.enabled = active; }
                }
            }
            if (overlayToActivate != null)
            {
                for (int i = 0; i < overlayToActivate.Length; i++)
                {
                    var go = overlayToActivate[i];
                    if (go != null) go.SetActive(active);
                }
            }
        }

        private void MatchSplitCamerasToMain()
        {
            var main = mainCameraToDisable;
            Vector3 beamCenter = (leftEnd.position + rightEnd.position) * 0.5f;
            Vector3 mainOffsetFromCenter = main.transform.position - beamCenter;

            for (int i = 0; i < splitCamerasToEnable.Length; i++)
            {
                var c = splitCamerasToEnable[i];
                if (c == null) continue;
                Transform target = (i == 0) ? leftEnd : rightEnd;

                // 렌더 설정 복제 (한 번 더 — 메인이 바뀌었을 수 있음)
                c.clearFlags = main.clearFlags;
                c.backgroundColor = main.backgroundColor;
                c.cullingMask = main.cullingMask;
                c.fieldOfView = main.fieldOfView;
                c.nearClipPlane = main.nearClipPlane;
                c.farClipPlane = main.farClipPlane;

                // 메인의 시점 각도 유지, 위치는 각 끝쪽으로 평행이동
                c.transform.position = target.position + mainOffsetFromCenter * 0.7f;

                // 메인 forward와 "타겟 보기" 방향을 절반 블렌드 → 연속성 + 약간 끝쪽 포커스
                Vector3 lookDir = (target.position - c.transform.position).normalized;
                Vector3 blended = Vector3.Slerp(main.transform.forward, lookDir, 0.5f).normalized;
                c.transform.rotation = Quaternion.LookRotation(blended, Vector3.up);
            }
        }

        private void Update()
        {
            if (_completed) return;

            // T 키 디버그 — 립모션 없이 플레이어 망치질 시뮬 (early-return 게이트보다 먼저 검사)
            if (debugTestKeyT)
            {
#if ENABLE_INPUT_SYSTEM
                bool tDown = UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.tKey.wasPressedThisFrame;
#else
                bool tDown = Input.GetKeyDown(KeyCode.T);
#endif
                if (tDown) DebugTriggerUserSwing();
            }

            if (GuideInputGate.IsLocked)
            {
                _wasStrikingUser = false;
                return;
            }

            // 손이 한 번이라도 잡혀야 시작 (페이즈 진입 직후 손 없으면 박자 안 시작)
            if (startPausedUntilHandSeen && !_started)
            {
                if (HasHand()) { _started = true; _nextAutoHitTime = Time.time + warmupDelay + beatInterval; }
                else return;
            }

            // 인트로 카운트다운 (손 잡힌 직후 1회 재생)
            if (useIntroCountdown && !_introDone)
            {
                if (_introRoutine == null) _introRoutine = StartCoroutine(IntroCountdownRoutine());
                return;
            }

            UpdateAutoHammerSchedule();
            UpdateUserStrike();
            UpdateWobbleRecovery();
        }

        private bool HasHand()
        {
            if (GuideInputGate.IsLocked) return false;

            var frame = leapProvider != null ? leapProvider.CurrentFrame : null;
            return frame != null && frame.Hands != null && frame.Hands.Count > 0;
        }

        // ── 자동 망치 박자 ───────────────────────────────────────
        private void UpdateAutoHammerSchedule()
        {
            float now = Time.time;

            // 자동 VFX 발동 — '박자' + autoVfxOffset 시점. offset<=0이면 박자 전/정각에 미리(예측) 발동.
            if (autoBeatVfx != null && autoVfxOffset <= 0f && !_autoVfxFired && now >= _nextAutoHitTime + autoVfxOffset)
            {
                StartCoroutine(FireVfxBurst(autoBeatVfx, 0f));
                _autoVfxFired = true;
            }

            // cue 표시: 박자 직전 leadCueTime 동안 ON
            bool inCueWindow = (now >= _nextAutoHitTime - leadCueTime) && (now < _nextAutoHitTime);
            ShowCue(inCueWindow);

            // 틱 사운드 재생 — 클립 끝이 박자와 일치하도록 preroll만큼 앞서 시작
            if (!_tickPlayedThisBeat && beatTickSound != null && beatTickSound.clip != null)
            {
                float preroll = beatTickPreroll > 0.0001f ? beatTickPreroll : beatTickSound.clip.length;
                if (now >= _nextAutoHitTime - preroll)
                {
                    beatTickSound.Play();
                    _tickPlayedThisBeat = true;
                }
            }
            else if (!_tickPlayedThisBeat && beatTickSound == null)
            {
                // 사운드 없으면 cue 윈도우 시작에 플래그만 세움 (visual cue와 동기)
                if (inCueWindow) _tickPlayedThisBeat = true;
            }

            if (now >= _nextAutoHitTime)
            {
                if (logTransitions) Debug.Log($"[ChangbangController] ♪ beat fire @{now:F2} (success {_successCount}/{requiredSuccessCount})");

                // 자동 망치 내려치기
                if (autoHammerVisual != null)
                {
                    if (_autoHammerRoutine != null) StopCoroutine(_autoHammerRoutine);
                    _autoHammerRoutine = StartCoroutine(AutoHammerStrikeRoutine());
                }
                if (autoStrikeSound != null) autoStrikeSound.Play();
                if (rightHitFX != null) rightHitFX.PlayImpact(ChangbangHitZone.ImpactKind.Auto);
                _autoVfxFired = false;   // 다음 박자 예측 발동 허용
                if (autoBeatVfx != null && autoVfxOffset > 0f) StartCoroutine(FireVfxBurst(autoBeatVfx, autoVfxOffset)); // 양수면 박자 뒤 발동

                // 사용자가 아무 시도도 안 했으면 silent 통과 (빨간 미스 FX 안 띄움).

                _hammerCommittedThisBeat = false;
                _tickPlayedThisBeat = false;
                _nextAutoHitTime = now + beatInterval;
                ShowCue(false);
            }
        }

        private IEnumerator AutoHammerStrikeRoutine()
        {
            Vector3 raisedPos = _autoHammerStartLocalPos;
            Vector3 loweredPos = _autoHammerStartLocalPos + Vector3.down * raisedOffset;
            Quaternion raisedRot = _autoHammerStartLocalRot * Quaternion.AngleAxis(-swingAngleDeg, swingAxis.sqrMagnitude < 0.0001f ? Vector3.right : swingAxis);
            Quaternion loweredRot = _autoHammerStartLocalRot;

            // 내려치기 (ease-in)
            float e = 0f;
            while (e < strikeDownDuration)
            {
                e += Time.deltaTime;
                float t = Mathf.Clamp01(e / strikeDownDuration);
                float et = t * t;
                autoHammerVisual.localPosition = Vector3.Lerp(raisedPos, loweredPos, et);
                autoHammerVisual.localRotation = Quaternion.Slerp(raisedRot, loweredRot, et);
                yield return null;
            }
            autoHammerVisual.localPosition = loweredPos;
            autoHammerVisual.localRotation = loweredRot;

            yield return new WaitForSeconds(0.05f);

            // 올라가기 (ease-out)
            e = 0f;
            while (e < strikeUpDuration)
            {
                e += Time.deltaTime;
                float t = Mathf.Clamp01(e / strikeUpDuration);
                float et = 1f - (1f - t) * (1f - t);
                autoHammerVisual.localPosition = Vector3.Lerp(loweredPos, raisedPos, et);
                autoHammerVisual.localRotation = Quaternion.Slerp(loweredRot, raisedRot, et);
                yield return null;
            }
            autoHammerVisual.localPosition = raisedPos;
            autoHammerVisual.localRotation = raisedRot;
        }

        // ── 체험자 망치 감지 ─────────────────────────────────────
        private void UpdateUserStrike()
        {
            if (_hammerCommittedThisBeat) return; // 한 박자에 한 번만 인정
            if (leapProvider == null) return;

            Hand user = FindUserHand();
            if (user == null) { _wasStrikingUser = false; return; }

            // 재인식 grace
            bool freshlyAcquired = (Time.time - _userLastSeenTime) > handLostThreshold;
            _userLastSeenTime = Time.time;
            if (freshlyAcquired) { _wasStrikingUser = false; return; }

            // 거리 체크는 옵션
            if (requireHandNearLeftEnd && leftEnd != null)
            {
                float dist = Vector3.Distance(user.PalmPosition, leftEnd.position);
                if (dist > leftTargetRadius) { _wasStrikingUser = false; return; }
            }

            bool striking = user.PalmVelocity.y < -strikeVelocity;
            bool edge = striking && !_wasStrikingUser;
            _wasStrikingUser = striking;

            if (edge)
            {
                // 같은 손동작이 여러 edge로 인식되는 것 방지 — 마지막 swing 후 cooldown 지나야 인정
                if (Time.time - _lastSwingTime < swingCooldown)
                {
                    Debug.Log($"[ChangbangController] 🖐 edge ignored (cooldown {(Time.time - _lastSwingTime):F2}s < {swingCooldown:F2}s)");
                    return;
                }
                Debug.Log($"[ChangbangController] 🖐 user EDGE detected @{Time.time:F3} (palmVel.y={user.PalmVelocity.y:F2})");
                DoUserSwing();
            }
        }

        /// <summary>플레이어 망치질 1회 실행 — 망치 비주얼 스윙 + 타이밍 판정(성공/미스). 실제 스윙/디버그 키 공용.</summary>
        private void DoUserSwing()
        {
            _lastSwingTime = Time.time;
            _hammerCommittedThisBeat = true;
            if (userHammerVisual != null)
            {
                if (_userHammerRoutine != null) StopCoroutine(_userHammerRoutine);
                _userHammerRoutine = StartCoroutine(HammerSwingRoutine(userHammerVisual, _userHammerStartLocalPos, _userHammerStartLocalRot));
            }
            EvaluateUserHit(Time.time);
        }

        /// <summary>T 키 디버그: 립모션 없이 플레이어 망치질 시뮬. 페이즈가 멈춰있으면 먼저 시작시킴.</summary>
        private void DebugTriggerUserSwing()
        {
            if (_completed) return;

            // 손 없이 멈춰있던 경우 — 첫 T로 페이즈 시작
            if (startPausedUntilHandSeen && !_started)
            {
                _started = true;
                _nextAutoHitTime = Time.time + warmupDelay + beatInterval;
                Debug.Log("[ChangbangController] (DEBUG-T) 페이즈 시작 (손 없이)");
                return;
            }
            if (useIntroCountdown && !_introDone) { Debug.Log("[ChangbangController] (DEBUG-T) 인트로 중 — 잠시 후 다시"); return; }
            if (_hammerCommittedThisBeat) { Debug.Log("[ChangbangController] (DEBUG-T) 이번 박자 이미 침"); return; }

            Debug.Log("[ChangbangController] (DEBUG-T) 플레이어 망치질 시뮬");
            DoUserSwing();
        }

        private IEnumerator HammerSwingRoutine(Transform pivot, Vector3 raisedPos, Quaternion raisedRotBase)
        {
            Vector3 loweredPos = raisedPos + Vector3.down * raisedOffset;
            Quaternion raisedRot = raisedRotBase * Quaternion.AngleAxis(-swingAngleDeg, swingAxis.sqrMagnitude < 0.0001f ? Vector3.right : swingAxis);
            Quaternion loweredRot = raisedRotBase;

            float e = 0f;
            while (e < strikeDownDuration)
            {
                e += Time.deltaTime;
                float t = Mathf.Clamp01(e / strikeDownDuration);
                float et = t * t;
                pivot.localPosition = Vector3.Lerp(raisedPos, loweredPos, et);
                pivot.localRotation = Quaternion.Slerp(raisedRot, loweredRot, et);
                yield return null;
            }
            pivot.localPosition = loweredPos;
            pivot.localRotation = loweredRot;
            yield return new WaitForSeconds(0.05f);

            e = 0f;
            while (e < strikeUpDuration)
            {
                e += Time.deltaTime;
                float t = Mathf.Clamp01(e / strikeUpDuration);
                float et = 1f - (1f - t) * (1f - t);
                pivot.localPosition = Vector3.Lerp(loweredPos, raisedPos, et);
                pivot.localRotation = Quaternion.Slerp(loweredRot, raisedRot, et);
                yield return null;
            }
            pivot.localPosition = raisedPos;
            pivot.localRotation = raisedRot;
        }

        private Hand FindUserHand()
        {
            if (GuideInputGate.IsLocked) return null;

            var frame = leapProvider.CurrentFrame;
            if (frame == null || frame.Hands == null) return null;

            Hand best = null;
            float bestScore = float.PositiveInfinity;
            foreach (var h in frame.Hands)
            {
                bool match = userHand switch
                {
                    HandSide.Left => h.IsLeft,
                    HandSide.Right => !h.IsLeft,
                    _ => true
                };
                if (!match) continue;

                if (leftEnd != null)
                {
                    float d = Vector3.Distance(h.PalmPosition, leftEnd.position);
                    if (d < bestScore) { bestScore = d; best = h; }
                }
                else { best = h; break; }
            }
            return best;
        }

        private void EvaluateUserHit(float hitTime)
        {
            // 가장 가까운 자동 박자와의 시간 차 (다음 박자 or 직전 박자)
            float prevBeat = _nextAutoHitTime - beatInterval;
            float toPrev = Mathf.Abs(hitTime - prevBeat);
            float toNext = Mathf.Abs(_nextAutoHitTime - hitTime);
            float minDelta = Mathf.Min(toPrev, toNext);
            bool hit = minDelta <= timingTolerance;
            // 다음(=자동 망치가 아직 안 친) 박자에 맞춘 타격인지. 마지막 성공 시 자동 망치 누락 보정에 사용.
            bool matchedNextBeat = toNext <= toPrev;

            if (logTransitions)
                Debug.Log($"[ChangbangController] user swing Δ={minDelta:F3}s tol={timingTolerance:F3}s → {(hit ? "SUCCESS" : "MISS")}");

            if (hit) OnSuccess(matchedNextBeat);
            else OnMiss();
        }

        // ── 성공/실패 처리 ───────────────────────────────────────
        private void OnSuccess(bool matchedNextBeat)
        {
            _successCount++;
            Debug.Log($"[ChangbangController] ✓ SUCCESS count NOW={_successCount}/{requiredSuccessCount}  (will complete? {(_successCount >= requiredSuccessCount)})");
            if (hitSound != null) hitSound.Play();
            _currentWobble = Mathf.Max(0f, Mathf.Abs(_currentWobble) - 4f) * Mathf.Sign(_currentWobble);

            StartCoroutine(InsertChangbangStep());
            if (leftHitFX != null) leftHitFX.PlayImpact(ChangbangHitZone.ImpactKind.Success);
            if (playerHitVfx != null) StartCoroutine(FireVfxBurst(playerHitVfx, Mathf.Max(0f, playerVfxOffset)));
            onSuccessHit?.Invoke();

            if (_successCount >= requiredSuccessCount && !_completed)
            {
                _completed = true;
                if (logTransitions) Debug.Log("[ChangbangController] ★ 창방 결구 완료");

                // 마지막 타격이 '다음 박자'(자동 망치가 아직 안 친 박자)에 맞춰 완료된 경우,
                // _completed=true로 Update가 멈추면 그 박자의 자동 망치 내려치기가 누락되어
                // 자동 망치만 raised 상태로 멈춘다. 마저 한 번 내려쳐 '양쪽 동시 타격'으로 마무리.
                if (matchedNextBeat && Time.time < _nextAutoHitTime)
                    FireFinalAutoStrike();

                StartCoroutine(CompletionRoutine());
            }
        }

        /// <summary>마지막 성공이 자동 박자보다 일찍 들어와 완료된 경우, 자동 망치가 그 박자를 마저 내려치게 한다.</summary>
        private void FireFinalAutoStrike()
        {
            if (autoHammerVisual != null)
            {
                if (_autoHammerRoutine != null) StopCoroutine(_autoHammerRoutine);
                _autoHammerRoutine = StartCoroutine(AutoHammerStrikeRoutine());
            }
            if (autoStrikeSound != null) autoStrikeSound.Play();
            if (rightHitFX != null) rightHitFX.PlayImpact(ChangbangHitZone.ImpactKind.Auto);
            if (autoBeatVfx != null) StartCoroutine(FireVfxBurst(autoBeatVfx, Mathf.Max(0f, autoVfxOffset)));
        }

        private void ApplyHammerMeshCorrection()
        {
            // 망치 mesh 자식의 회전을 보정 (Pivot이 아니라 자식 메시에 적용 — 스윙 애니메이션과 분리).
            if (!_hammerMeshRotationCached)
            {
                if (autoHammerVisual != null && autoHammerVisual.childCount > 0)
                    _autoHammerMeshOriginalRot = autoHammerVisual.GetChild(0).localRotation;
                if (userHammerVisual != null && userHammerVisual.childCount > 0)
                    _userHammerMeshOriginalRot = userHammerVisual.GetChild(0).localRotation;
                _hammerMeshRotationCached = true;
            }

            Quaternion offset = Quaternion.Euler(hammerMeshExtraRotation);
            if (autoHammerVisual != null && autoHammerVisual.childCount > 0)
                autoHammerVisual.GetChild(0).localRotation = _autoHammerMeshOriginalRot * offset;
            if (userHammerVisual != null && userHammerVisual.childCount > 0)
                userHammerVisual.GetChild(0).localRotation = _userHammerMeshOriginalRot * offset;
        }

        private IEnumerator CompletionRoutine()
        {
            yield return new WaitForSeconds(completionDelay);
            if (completeSound != null) completeSound.Play();

            if (animateOtherPiecesOnComplete)
                yield return StartCoroutine(RevealOtherPiecesRoutine());
            else
                SetOtherPiecesVisible(true);

            onChangbangComplete?.Invoke();

            if (advanceToJuduPhaseOnComplete && ScenarioManager.Instance != null)
            {
                if (advancePhaseDelay > 0f)
                    yield return new WaitForSeconds(advancePhaseDelay);

                ScenarioManager.Instance.GoToPhase(juduPhase);
            }
        }

        private IEnumerator RevealOtherPiecesRoutine()
        {
            if (otherPiecesToHide == null || otherPiecesToHide.Length == 0)
                yield break;

            var pieces = new List<(Transform t, Vector3 finalLocalPos)>();
            for (int i = 0; i < otherPiecesToHide.Length; i++)
            {
                GameObject go = otherPiecesToHide[i];
                if (go == null) continue;

                Transform tr = go.transform;
                Vector3 finalLocalPos = tr.localPosition;
                tr.localPosition = finalLocalPos + otherPieceRevealOffset;
                go.SetActive(true);
                pieces.Add((tr, finalLocalPos));
            }

            float stagger = Mathf.Max(0f, otherPieceRevealStagger);
            for (int i = 0; i < pieces.Count; i++)
            {
                StartCoroutine(RevealOneOtherPiece(pieces[i].t, pieces[i].finalLocalPos));
                if (stagger > 0f)
                    yield return new WaitForSeconds(stagger);
            }

            yield return new WaitForSeconds(Mathf.Max(0.01f, otherPieceRevealDuration));
        }

        private IEnumerator RevealOneOtherPiece(Transform target, Vector3 finalLocalPos)
        {
            if (target == null) yield break;

            Vector3 from = target.localPosition;
            float elapsed = 0f;
            float duration = Mathf.Max(0.01f, otherPieceRevealDuration);
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float eased = 1f - Mathf.Pow(1f - t, 3f);
                target.localPosition = Vector3.LerpUnclamped(from, finalLocalPos, eased);
                yield return null;
            }

            target.localPosition = finalLocalPos;
        }

        private void OnMiss()
        {
            if (logTransitions) Debug.Log("[ChangbangController] 미스");
            if (missSound != null) missSound.Play();
            // 좌우 번갈아 기울이기 (현재 방향과 반대로 wobble 적용)
            float dir = _currentWobble >= 0f ? 1f : -1f;
            _currentWobble += wobbleAngleOnMiss * dir;
            if (leftHitFX != null) leftHitFX.PlayImpact(ChangbangHitZone.ImpactKind.Miss);
            onMissHit?.Invoke();
        }

        private IEnumerator InsertChangbangStep()
        {
            if (changbang == null) yield break;
            Vector3 from = changbang.localPosition;
            Vector3 stepOffset = totalInsertOffset / Mathf.Max(1, requiredSuccessCount);
            Vector3 to = from + stepOffset;
            float e = 0f;
            while (e < insertDuration)
            {
                e += Time.deltaTime;
                float t = Mathf.Clamp01(e / insertDuration);
                changbang.localPosition = Vector3.Lerp(from, to, 1f - (1f - t) * (1f - t));
                yield return null;
            }
            changbang.localPosition = to;
        }

        private void UpdateWobbleRecovery()
        {
            // wobble 카운터만 감쇠 (회전 적용 안함 — Group63 pivot이 멀어서 회전이 큰 변위 일으키는 문제 회피).
            _currentWobble = Mathf.Lerp(_currentWobble, 0f, wobbleRecoverSpeed * Time.deltaTime);
        }

        // ── Hit VFX 타이밍 ───────────────────────────────────────
        /// <summary>delay 뒤 VFX 버스트 1회 발동 (단발 버스트 그래프). SendEvent("OnPlay")로 명시 트리거.</summary>
        private IEnumerator FireVfxBurst(VisualEffect vfx, float delay)
        {
            if (vfx == null) yield break;
            if (delay > 0f) yield return new WaitForSeconds(delay);
            if (vfx != null) vfx.SendEvent("OnPlay");
        }

        // ── Cue UI ───────────────────────────────────────────────
        private void ShowCue(bool on)
        {
            if (beatCue != null && beatCue.activeSelf != on)
                beatCue.SetActive(on);
        }
    }
}
