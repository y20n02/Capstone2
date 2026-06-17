using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using Leap;

namespace Hanok.Interaction
{
    /// <summary>
    /// OkamiDrawing 의 "그려지는 룩"(같은 drawingPrefab / Brush Shader / depth)을 그대로 재사용하면서,
    /// 입력만 프로젝트 기존 입력 추상화(IHandInputSource) + 립모션 핀치로 구동한다.
    ///
    /// ★ OkamiDrawing.cs 는 절대 건드리지 않는다. 라인 생성/점 추가 로직은 OkamiDrawing 과 동일한 식을
    ///   그대로 옮겨 적었고, 룩을 만드는 요소(drawingPrefab=LineRenderer+Brush Shader, brushDepth/lineDepth)는
    ///   인스펙터에서 OkamiDrawing 과 똑같이 연결한다(값 변경 금지).
    ///
    /// 입력:
    ///   · 위치  = 손 월드위치(IHandInputSource.worldPosition) → 카메라 투영 → 화면좌표(+책영역 보정).
    ///   · 펜다운 = 핀치(립모션 PinchStrength) 우선, 없으면 grab(IHandInputSource.grabStrength = 마우스 좌클릭).
    /// </summary>
    [DisallowMultipleComponent]
    public class OkamiHandSignDriver : MonoBehaviour
    {
        public enum PenGesture { Pinch, Grab, IndexPoint }

        [Header("Drawing — OkamiDrawing 와 동일하게 연결 (값/프리팹 변경 금지)")]
        public Transform brush;              // BrushParent
        public Animator brushAnimator;       // OkamiBrush Animator (휨)
        public GameObject drawingPrefab;     // 동일 DrawingPrefab (LineRenderer + Brush Shader)
        public UnityEngine.Camera viewCamera;            // art_Camera / Camera.main
        public float brushDepth = 0.4f;      // OkamiDrawing 동일
        public float lineDepth = 10f;        // OkamiDrawing 동일
        [Tooltip("그린 선이 올라갈 레이어. 전용 엔딩 카메라가 이 레이어를 렌더(잉크가 영상 위로). InkBrush=10.")]
        public int inkLayer = 10;
        [Tooltip("붓을 카메라 기준으로 세우는 회전(도). 카메라 각도가 달라도 붓 자세 일정. 플레이 중 조절해 맞춘 뒤 알려주면 됨.")]
        public bool orientBrushToCamera = true;
        public Vector3 brushEuler = new Vector3(55f, 180f, 0f);
        [Tooltip("붓 끝 점(New Sprite). 비우면 붓 기울기를 따라가 비스듬해짐. 연결하면 종이와 평행(카메라 정면)으로 고정.")]
        public Transform dot;
        public bool dotFaceCamera = true;
        public Vector3 dotEuler = Vector3.zero;
        [Tooltip("손이 안 보이면 붓도 숨김.")]
        public bool hideBrushWhenNoHand = true;

        [Header("붓 휨 (그리는 동안)")]
        [Tooltip("이동속도 → 휨 세기. 클수록 살짝만 움직여도 많이 휨.")]
        public float bendStrength = 60f;
        [Tooltip("휨 반응속도(0~1). 클수록 즉각적, 작을수록 부드럽게 따라옴.")]
        [Range(0.02f, 1f)] public float bendResponse = 0.2f;

        [Header("Input")]
        [Tooltip("비우면 활성 IHandInputSource 자동검색(Leap 우선).")]
        public MonoBehaviour inputSourceBehaviour;   // IHandInputSource 구현체
        [Tooltip("핀치 강도용. 비우면 자동검색.")]
        public LeapProvider leapProvider;
        [Tooltip("펜다운 제스처. IndexPoint=검지만 폈을 때, Pinch=엄지+검지 모으기, Grab=주먹.")]
        public PenGesture gesture = PenGesture.IndexPoint;
        [Tooltip("켜면 립모션만 사용(마우스 커서 무시).")]
        public bool leapOnly = true;
        public bool preferRightHand = true;
        [Range(0f, 1f)] public float press = 0.7f;    // 펜다운 진입
        [Range(0f, 1f)] public float release = 0.5f;  // 펜업 (히스테리시스)

        [Header("손→화면 보정 (책 영역 맞춤, 정규화)")]
        public Vector2 screenScale = Vector2.one;
        public Vector2 screenOffset = Vector2.zero;

        [Header("완료 — 손 빼면 완료 + 안전 캡")]
        [Tooltip("그린 뒤 손이 립모션에서 사라지면(마우스는 우클릭으로 손 끔) 이 시간(초) 뒤 완료.")]
        public float handAwaySeconds = 2.5f;
        [Tooltip("첫 획 이후 이 시간(초) 지나면 손을 안 빼도 무조건 마무리(무인 전시 안전장치). 0이면 끔.")]
        public float maxSignSeconds = 75f;
        [Tooltip("손이 계속 있어도 이만큼(초) 입력 없으면 완료. 기본 0(끔), 보조용.")]
        public float idleFinishSeconds = 0f;
        [Tooltip("테스트: 이 키로 즉시 완료.")]
        public KeyCode finishKey = KeyCode.Return;
        public KeyCode clearKey = KeyCode.R;
        public UnityEvent onFinished = new UnityEvent();

        public bool IsFinished => _finished;

        IHandInputSource _src;
        readonly List<LineRenderer> _lines = new List<LineRenderer>();
        LineRenderer _cur;
        int _vc;
        bool _latched, _stroke, _hasLast, _everDrew, _finished;
        bool _leapHandNow, _sawLeapHand;
        Vector2 _lastScreen;
        float _idle, _noHand, _sinceFirst;

        void OnEnable()
        {
            _everDrew = false; _idle = 0f; _noHand = 0f; _sinceFirst = 0f; _latched = false; _finished = false; _stroke = false; _cur = null;
            _leapHandNow = false; _sawLeapHand = false;
            ResolveSource();
            if (leapProvider == null) leapProvider = FindAnyObjectByType<LeapProvider>();
            if (viewCamera == null) viewCamera = UnityEngine.Camera.main;
        }

        void ResolveSource()
        {
            _src = inputSourceBehaviour as IHandInputSource;
            if (_src != null) return;
            IHandInputSource leap = null, any = null;
            foreach (var mb in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (mb is IHandInputSource s && s.IsActive)
                {
                    if (any == null) any = s;
                    if (mb.GetType().Name.IndexOf("Leap", System.StringComparison.OrdinalIgnoreCase) >= 0) { leap = s; break; }
                }
            }
            _src = leap ?? any;
        }

        void Update()
        {
            if (Input.GetKeyDown(clearKey)) ClearAll();
            if (GuideInputGate.IsLocked)
            {
                _stroke = false;
                _cur = null;
                _hasLast = false;
                _latched = false;
                _leapHandNow = false;
                if (brushAnimator != null) brushAnimator.SetBool("isDrawing", false);
                return;
            }

            var cam = viewCamera != null ? viewCamera : UnityEngine.Camera.main;
            if (cam == null) return;
            if (_src == null) ResolveSource();

            bool got = TryGetScreen(cam, out Vector2 sp, out bool penDown);

            // 손 있음 판정 (립모션 손을 한 번이라도 봤으면 그 뒤론 립모션 손 기준)
            if (_leapHandNow) _sawLeapHand = true;
            bool handPresent = _sawLeapHand ? _leapHandNow : got;
            // 손 안 보이면 붓도 숨김
            if (hideBrushWhenNoHand && brush != null && brush.gameObject.activeSelf != handPresent)
                brush.gameObject.SetActive(handPresent);

            // 붓 따라가기 (OkamiDrawing 동일 식)
            if (got && brush != null)
            {
                Vector3 t = new Vector3(sp.x, sp.y, brushDepth);
                brush.position = Vector3.Lerp(brush.position, cam.ScreenToWorldPoint(t), 0.5f);
            }
            // 붓 자세를 카메라 기준으로 (카메라 각도 무관하게 일정한 붓 포즈)
            if (brush != null && orientBrushToCamera)
                brush.rotation = cam.transform.rotation * Quaternion.Euler(brushEuler);
            // 붓 끝 점은 종이와 평행(카메라 정면)으로 — 붓 기울기와 무관
            if (dot != null && dotFaceCamera)
                dot.rotation = cam.transform.rotation * Quaternion.Euler(dotEuler);

            // 휨 애니메이션 (마우스축 대신 화면 이동속도)
            if (brushAnimator != null)
            {
                float vx = 0f, vy = 0f;
                if (got && _hasLast)
                {
                    vx = (sp.x - _lastScreen.x) / Mathf.Max(1f, Screen.width) * bendStrength;
                    vy = (sp.y - _lastScreen.y) / Mathf.Max(1f, Screen.height) * bendStrength;
                }
                brushAnimator.SetFloat("X", Mathf.Lerp(brushAnimator.GetFloat("X"), Mathf.Clamp(vx, -1f, 1f), bendResponse));
                brushAnimator.SetFloat("Y", Mathf.Lerp(brushAnimator.GetFloat("Y"), Mathf.Clamp(vy, -1f, 1f), bendResponse));
                brushAnimator.SetBool("isDrawing", got && penDown);
            }

            // 그리기 (OkamiDrawing 동일: 다운엣지에 라인 생성, 홀드 중 점 추가)
            if (got && penDown)
            {
                if (!_stroke && drawingPrefab != null)
                {
                    var go = Instantiate(drawingPrefab);
                    SetLayerRecursively(go, inkLayer);
                    _cur = go.GetComponentInChildren<LineRenderer>();
                    _vc = 0;
                    if (_cur != null) _lines.Add(_cur);
                    _stroke = true;
                }
                if (_cur != null)
                {
                    _cur.positionCount = ++_vc;
                    _cur.SetPosition(_vc - 1, cam.ScreenToWorldPoint(new Vector3(sp.x, sp.y, lineDepth)));
                }
                _everDrew = true; _idle = 0f;
            }
            else { _stroke = false; _cur = null; }

            if (got) { _lastScreen = sp; _hasLast = true; }
            else _hasLast = false;

            // 완료 판정: 손 빼면 완료 + 안전 캡 (+ 보조 idle)
            if (_everDrew)
            {
                _sinceFirst += Time.deltaTime;
                _noHand = handPresent ? 0f : _noHand + Time.deltaTime;
                _idle = (got && penDown) ? 0f : _idle + Time.deltaTime;

                if (handAwaySeconds > 0f && _noHand >= handAwaySeconds) Finish();
                else if (maxSignSeconds > 0f && _sinceFirst >= maxSignSeconds) Finish();
                else if (idleFinishSeconds > 0f && _idle >= idleFinishSeconds) Finish();
            }
            if (Input.GetKeyDown(finishKey)) Finish();
        }

        bool TryGetScreen(UnityEngine.Camera cam, out Vector2 sp, out bool penDown)
        {
            sp = default; penDown = false;
            if (!ReadHand(out Vector3 world, out float strength)) return false;
            Vector3 s = cam.WorldToScreenPoint(world);
            if (s.z <= 0f) return false;
            float nx = Mathf.Clamp01((s.x / Mathf.Max(1f, Screen.width)) * screenScale.x + screenOffset.x);
            float ny = Mathf.Clamp01((s.y / Mathf.Max(1f, Screen.height)) * screenScale.y + screenOffset.y);
            sp = new Vector2(nx * Screen.width, ny * Screen.height);
            if (strength >= press) _latched = true;
            else if (strength <= release) _latched = false;
            penDown = _latched;
            return true;
        }

        bool ReadHand(out Vector3 world, out float strength)
        {
            world = default; strength = 0f;
            _leapHandNow = false;
            if (GuideInputGate.IsLocked) return false;

            // 립모션 손 (제스처별 펜다운)
            if (leapProvider != null)
            {
                var f = leapProvider.CurrentFrame;
                if (f != null && f.Hands != null && f.Hands.Count > 0)
                {
                    Hand pick = null;
                    foreach (var hnd in f.Hands) { if (hnd.IsLeft != preferRightHand) { pick = hnd; break; } }
                    if (pick == null) pick = f.Hands[0];
                    _leapHandNow = true;

                    if (gesture == PenGesture.IndexPoint)
                    {
                        // 검지만 폈을 때 = 펜다운, 위치는 검지 끝
                        world = pick.Index.TipPosition;
                        bool pose = pick.Index.IsExtended
                                    && !pick.Middle.IsExtended
                                    && !pick.Ring.IsExtended
                                    && !pick.Pinky.IsExtended;
                        strength = pose ? 1f : 0f;
                    }
                    else if (gesture == PenGesture.Grab)
                    {
                        world = pick.PalmPosition;
                        strength = pick.GrabStrength;
                    }
                    else // Pinch
                    {
                        world = pick.PalmPosition;
                        strength = pick.PinchStrength;
                    }
                    return true;
                }
            }

            // 마우스(테스트용) — leapOnly면 사용 안 함
            if (!leapOnly && _src != null && _src.IsActive)
            {
                HandInputData h = preferRightHand ? _src.GetRightHand() : _src.GetLeftHand();
                if (!h.isValid) h = preferRightHand ? _src.GetLeftHand() : _src.GetRightHand();
                if (h.isValid) { world = h.worldPosition; strength = h.grabStrength; return true; }
            }
            return false;
        }

        static void SetLayerRecursively(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform c in go.transform) SetLayerRecursively(c.gameObject, layer);
        }

        public void ClearAll()
        {
            foreach (var lr in _lines) if (lr != null) Destroy(lr.gameObject);
            _lines.Clear();
            _cur = null; _vc = 0; _everDrew = false; _idle = 0f; _finished = false;
        }

        [ContextMenu("Finish")]
        public void Finish()
        {
            if (_finished) return;
            _finished = true;
            onFinished?.Invoke();
        }
    }
}
