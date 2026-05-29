using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// 마우스 입력으로 손 위치/grab 시뮬레이션.
/// 클로드 코드가 립모션 없이 테스트할 수 있도록.
///
/// 사용법:
///   1. 씬에 부착
///   2. mainCamera 슬롯 연결 (없으면 Camera.main)
///   3. 마우스 위치 → 가상 손 월드 위치 (카메라 정면 일정 거리에 매핑)
///   4. 마우스 좌클릭 누르고 있음 = grabStrength 1.0 (주먹)
///   5. 우클릭 = 손 비활성 (트래킹 끊김 시뮬레이션)
///
/// PaintingFrame은 IHandInputSource를 통해 이 데이터 사용 가능.
/// </summary>
public class MouseHandInput : MonoBehaviour, IHandInputSource
{
    [Header("Camera")]
    [Tooltip("기준 카메라. 비워두면 Camera.main")]
    public Camera mainCamera;

    [Header("Hand Position Mapping")]
    [Tooltip("마우스 → 가상 손 거리 (카메라 forward 방향, m)")]
    public float handDistance = 0.35f;
    [Tooltip("마우스 X 이동 → 가상 손 좌우 범위 (m, 화면 절반당)")]
    public float horizontalRange = 0.3f;
    [Tooltip("마우스 Y 이동 → 가상 손 상하 범위 (m, 화면 절반당)")]
    public float verticalRange = 0.25f;
    [Tooltip("부드러운 손 이동 (0=즉시, 1=고정)")]
    [Range(0f, 0.95f)] public float smoothing = 0.25f;

    [Header("Grab")]
    [Tooltip("좌클릭 시 grab 강도가 도달할 최대값")]
    [Range(0f, 1f)] public float maxGrabStrength = 1.0f;
    [Tooltip("grab strength 변화 속도 (1/s)")]
    public float grabRampSpeed = 8f;

    [Header("Activation")]
    [Tooltip("true면 활성. false면 손 없음 시뮬레이션")]
    public bool active = true;
    [Tooltip("우클릭 토글: 손 활성/비활성")]
    public bool toggleActiveWithRightClick = true;

    [Header("외부 시뮬레이션 (자동 테스트용)")]
    [Tooltip("true면 마우스 무시하고 simulatedPosition/simulatedGrab 사용. Claude/스크립트가 자동 테스트할 때.")]
    public bool useSimulatedInput = false;
    public Vector3 simulatedWorldPos;
    [Range(0f, 1f)] public float simulatedGrab = 0f;

    [Header("Visualization")]
    [Tooltip("씬 뷰에서 가상 손 위치 표시")]
    public bool drawGizmos = true;

    // enabled + active 둘 다 검사 — 컴포넌트 체크박스 끄거나 active 필드 끄면 비활성
    public bool IsActive => isActiveAndEnabled && active;

    Vector3 _targetWorldPos;
    Vector3 _currentWorldPos;
    float _currentGrab = 0f;

    void Awake()
    {
        if (mainCamera == null) mainCamera = Camera.main;
    }

    void Update()
    {
        if (mainCamera == null)
        {
            mainCamera = Camera.main;
            if (mainCamera == null) return;
        }

        // 외부 시뮬레이션 모드 — 마우스 무시하고 simulated 값 사용
        if (useSimulatedInput)
        {
            _currentWorldPos = Vector3.Lerp(_currentWorldPos, simulatedWorldPos, 1f - Mathf.Pow(smoothing, Time.deltaTime * 60f));
            _currentGrab = Mathf.MoveTowards(_currentGrab, simulatedGrab, grabRampSpeed * Time.deltaTime);
            return;
        }

        // 우클릭으로 활성 토글
        if (toggleActiveWithRightClick && GetRightMouseDown())
            active = !active;

        if (!active) { _currentGrab = 0f; return; }

        // 마우스 위치 → 카메라 정면 평면 위 가상 손 위치
        Vector2 mouse = GetMousePosition();
        float nx = (mouse.x / Screen.width) - 0.5f;   // -0.5 ~ 0.5
        float ny = (mouse.y / Screen.height) - 0.5f;

        Vector3 camPos = mainCamera.transform.position;
        Vector3 forward = mainCamera.transform.forward;
        Vector3 right = mainCamera.transform.right;
        Vector3 up = mainCamera.transform.up;

        _targetWorldPos = camPos + forward * handDistance
                         + right * (nx * 2f * horizontalRange)
                         + up * (ny * 2f * verticalRange);

        _currentWorldPos = Vector3.Lerp(_currentWorldPos, _targetWorldPos, 1f - Mathf.Pow(smoothing, Time.deltaTime * 60f));

        // 좌클릭 → 주먹
        float target = GetLeftMouseHeld() ? maxGrabStrength : 0f;
        _currentGrab = Mathf.MoveTowards(_currentGrab, target, grabRampSpeed * Time.deltaTime);
    }

    public HandInputData GetRightHand()
    {
        return new HandInputData
        {
            worldPosition = _currentWorldPos,
            grabStrength = _currentGrab,
            isValid = (useSimulatedInput || active) && mainCamera != null,
            isLeft = false,
            rotation = mainCamera != null ? Quaternion.LookRotation(mainCamera.transform.forward, mainCamera.transform.up) : Quaternion.identity
        };
    }

    public HandInputData GetLeftHand()
    {
        return new HandInputData { isValid = false };
    }

    // ──────────────────────────────────────────
    // Input system 호환 (Old/New)
    // ──────────────────────────────────────────

    Vector2 GetMousePosition()
    {
#if ENABLE_INPUT_SYSTEM
        if (Mouse.current != null) return Mouse.current.position.ReadValue();
#endif
        return Input.mousePosition;
    }

    bool GetLeftMouseHeld()
    {
#if ENABLE_INPUT_SYSTEM
        if (Mouse.current != null) return Mouse.current.leftButton.isPressed;
#endif
        return Input.GetMouseButton(0);
    }

    bool GetRightMouseDown()
    {
#if ENABLE_INPUT_SYSTEM
        if (Mouse.current != null) return Mouse.current.rightButton.wasPressedThisFrame;
#endif
        return Input.GetMouseButtonDown(1);
    }

#if UNITY_EDITOR
    void OnDrawGizmos()
    {
        if (!drawGizmos || !Application.isPlaying || !active) return;
        Gizmos.color = Color.Lerp(Color.cyan, Color.white, _currentGrab);
        Gizmos.DrawWireSphere(_currentWorldPos, 0.04f);
        Gizmos.DrawLine(_currentWorldPos, _currentWorldPos + Vector3.up * 0.1f);
    }
#endif
}
