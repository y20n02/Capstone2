using UnityEngine;
using UnityEngine.Events;

public class CrowFlyToTarget : MonoBehaviour
{
    [Header("Target")]
    public Transform target;

    [Header("Flight Settings")]
    public float flySpeed = 3f;
    public float rotateSpeed = 5f;
    public float arriveDistance = 0.1f;

    [Header("Flight Arc")]
    public float arcHeight = 2f;

    [Header("Animation")]
    public Animation crowAnimation;
    public string flyAnimationName = "crow_flying";

    [Header("Trigger")]
    [Tooltip("ON이면 Start()에서 자동 비행 시작(원래 fly_sample 동작). OFF면 BeginFly()를 외부에서 호출해야 시작.")]
    public bool autoPlayOnStart = true;
    [Tooltip("도착 후 GameObject를 자동 SetActive(false). 마루도리에서 '슉 지나간 뒤 사라짐' 연출에 사용.")]
    public bool deactivateOnArrive = false;
    [Tooltip("도착 직후 OnArrived 호출 후 이 시간(초) 뒤 SetActive(false) (deactivateOnArrive=true일 때만).")]
    public float deactivateDelay = 0.0f;

    [Header("Events")]
    public UnityEvent OnArrived;

    private Vector3 _homePosition;
    private Quaternion _homeRotation;
    private float _journeyLength;
    private float _progress = 0f;
    private bool _isFlying = false;

    private bool _homeCaptured = false;

    void Awake()
    {
        if (!_homeCaptured) {
            _homePosition = transform.position;
            _homeRotation = transform.rotation;
            _homeCaptured = true;
        }
    }

    void OnEnable()
    {
        if (!_homeCaptured) {
            _homePosition = transform.position;
            _homeRotation = transform.rotation;
            _homeCaptured = true;
        }
    }

    void Start()
    {
        if (autoPlayOnStart) BeginFly();
    }

    /// <summary>외부에서 호출 — 현재 위치/회전을 시작점으로 잡고 target까지 비행 시작.</summary>
    public void BeginFly()
    {
        if (target == null) { Debug.LogWarning("[CrowFlyToTarget] target null"); return; }
        _journeyLength = Vector3.Distance(transform.position, target.position);
        if (_journeyLength < 0.001f) { OnArrived?.Invoke(); return; }
        _homePosition = transform.position; // 시작점 = 현재 위치
        _progress = 0f;
        _isFlying = true;

        // SkinnedMeshRenderer 컬링 무시 (날개짓 안 보이는 문제 방지)
        foreach (var smr in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            smr.updateWhenOffscreen = true;

        if (crowAnimation != null && !string.IsNullOrEmpty(flyAnimationName))
        {
            // clip wrapMode가 Default(=Once)면 한 번 재생 후 멈춤 → 런타임 강제 Loop
            var st = crowAnimation[flyAnimationName];
            if (st != null) {
                st.wrapMode = WrapMode.Loop;
                st.speed = 1f;
                st.time = 0f;
            }
            crowAnimation.wrapMode = WrapMode.Loop;
            crowAnimation.Stop();
            crowAnimation.Play(flyAnimationName);
            Debug.Log($"[CrowFly] Play({flyAnimationName}) isPlaying={crowAnimation.IsPlaying(flyAnimationName)} wrap={(st!=null?st.wrapMode.ToString():"?")} len={(st!=null?st.length.ToString("0.00"):"?")}s");
        }
    }

    /// <summary>비행 정지 + 처음 위치/회전으로 복귀.</summary>
    public void ResetToHome()
    {
        // 첫 호출 시점에 아직 home을 못 잡았으면(Awake가 미처 안 불린 경우) 지금 현재 위치를 home으로 캡처
        if (!_homeCaptured) {
            _homePosition = transform.position;
            _homeRotation = transform.rotation;
            _homeCaptured = true;
        }
        _isFlying = false;
        _progress = 0f;
        transform.position = _homePosition;
        transform.rotation = _homeRotation;
    }

    void Update()
    {
        if (!_isFlying || target == null) return;

        _progress += Time.deltaTime * flySpeed / _journeyLength;
        _progress = Mathf.Clamp01(_progress);

        Vector3 flatPosition = Vector3.Lerp(_homePosition, target.position, _progress);

        float heightOffset = Mathf.Sin(_progress * Mathf.PI) * arcHeight;
        Vector3 nextPosition = flatPosition + Vector3.up * heightOffset;

        Vector3 direction = nextPosition - transform.position;

        if (direction != Vector3.zero)
        {
            Quaternion targetRotation = Quaternion.LookRotation(direction);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, rotateSpeed * Time.deltaTime);
        }

        transform.position = nextPosition;

        if (_progress >= 1f)
        {
            _isFlying = false;
            OnArrived?.Invoke();
            if (deactivateOnArrive) StartCoroutine(DeactivateAfter(deactivateDelay));
        }
    }

    System.Collections.IEnumerator DeactivateAfter(float delay)
    {
        if (delay > 0f) yield return new WaitForSeconds(delay);
        gameObject.SetActive(false);
    }
}
