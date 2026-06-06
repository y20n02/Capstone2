using UnityEngine;
using UnityEngine.Events;
using System.Collections;

public class MagpieFlyToTarget : MonoBehaviour
{
    [Header("Target")]
    public Transform target;

    [Header("Move Settings")]
    public float flySpeed = 3f;
    public float rotateSpeed = 5f;
    public float arriveDistance = 0.2f;
    public float arcHeight = 1.5f;

    [Header("Animator")]
    public Animator animator;
    public string takeoffStateName = "takeoff";
    public string flyStateName = "fly";
    public string landingStateName = "landing";
    public string idleStateName = "idle";
    [Tooltip("takeoff → fly 전환까지 대기 시간(초).")]
    public float takeoffToFlyDelay = 0.4f;
    [Tooltip("landing → idle 전환까지 대기 시간(초).")]
    public float landingToIdleDelay = 0.5f;

    [Header("Trigger")]
    [Tooltip("ON이면 Start()에서 자동 비행 시작(원래 fly_sample 동작). OFF면 BeginFly() 호출 필요.")]
    public bool autoPlayOnStart = true;
    [Tooltip("도착 후 GameObject를 자동 SetActive(false). 마루도리에서 '슉 지나간 뒤 사라짐' 연출에 사용.")]
    public bool deactivateOnArrive = false;
    [Tooltip("도착 직후 OnArrived 호출 후 이 시간(초) 뒤 SetActive(false) (deactivateOnArrive=true일 때만).")]
    public float deactivateDelay = 0.0f;

    [Header("Events")]
    public UnityEvent OnArrived;

    private Vector3 _homePosition;
    private Quaternion _homeRotation;
    private bool _homeCaptured = false;
    private float _journeyLength;
    private float _progress = 0f;
    private bool _isFlying = false;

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
        // Awake가 한 번도 안 불렸으면(씬에 active=false 저장된 케이스) 첫 활성 시 캡처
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

    /// <summary>외부에서 호출 — 현재 위치/회전을 시작점으로 잡고 takeoff → fly 시작.</summary>
    public void BeginFly()
    {
        if (target == null) { Debug.LogWarning("[MagpieFlyToTarget] target null"); return; }
        _journeyLength = Vector3.Distance(transform.position, target.position);
        if (_journeyLength < 0.001f) { OnArrived?.Invoke(); return; }
        _homePosition = transform.position;
        _progress = 0f;

        // 모든 SkinnedMeshRenderer가 카메라 컬링과 무관하게 매 프레임 갱신되도록 (날개짓 안 보이는 문제 방지)
        foreach (var smr in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            smr.updateWhenOffscreen = true;

        // animator 강제 재시작 — SetActive 직후/Awake 직후 안전하게 첫 state 진입
        if (animator != null)
        {
            animator.enabled = true;
            animator.Rebind();
            animator.Update(0f);
            if (!string.IsNullOrEmpty(takeoffStateName))
                animator.Play(takeoffStateName, 0, 0f);
            animator.Update(0f); // 즉시 첫 프레임 반영
        }

        StopAllCoroutines();
        StartCoroutine(StartFlyingAfterTakeoff(takeoffToFlyDelay));
    }

    public void ResetToHome()
    {
        // 첫 호출 시점에 아직 home을 못 잡았으면(Awake가 미처 안 불린 경우) 지금 현재 위치를 home으로 캡처
        if (!_homeCaptured) {
            _homePosition = transform.position;
            _homeRotation = transform.rotation;
            _homeCaptured = true;
        }
        StopAllCoroutines();
        _isFlying = false;
        _progress = 0f;
        transform.position = _homePosition;
        transform.rotation = _homeRotation;
    }

    IEnumerator StartFlyingAfterTakeoff(float delay)
    {
        if (delay > 0f) yield return new WaitForSeconds(delay);

        if (animator != null && !string.IsNullOrEmpty(flyStateName))
            animator.Play(flyStateName, 0, 0f);

        _isFlying = true;
    }

    void Update()
    {
        if (!_isFlying || target == null) return;

        if (_journeyLength <= 0.001f)
        {
            transform.position = target.position;
            ArriveAndLand();
            return;
        }

        _progress += Time.deltaTime * flySpeed / _journeyLength;
        _progress = Mathf.Clamp01(_progress);

        Vector3 flatPos = Vector3.Lerp(_homePosition, target.position, _progress);
        float height = Mathf.Sin(_progress * Mathf.PI) * arcHeight;
        Vector3 nextPos = flatPos + Vector3.up * height;

        Vector3 dir = nextPos - transform.position;
        if (dir.sqrMagnitude > 0.0001f)
        {
            Quaternion lookRot = Quaternion.LookRotation(dir);
            transform.rotation = Quaternion.Slerp(transform.rotation, lookRot, rotateSpeed * Time.deltaTime);
        }

        transform.position = nextPos;

        if (Vector3.Distance(transform.position, target.position) <= arriveDistance || _progress >= 1f)
        {
            transform.position = target.position;
            ArriveAndLand();
        }
    }

    void ArriveAndLand()
    {
        _isFlying = false;

        if (animator != null && !string.IsNullOrEmpty(landingStateName))
        {
            animator.Play(landingStateName);
            StartCoroutine(PlayIdleAfterLanding(landingToIdleDelay));
        }

        OnArrived?.Invoke();
        if (deactivateOnArrive) StartCoroutine(DeactivateAfter(deactivateDelay));
    }

    IEnumerator PlayIdleAfterLanding(float delay)
    {
        if (delay > 0f) yield return new WaitForSeconds(delay);

        if (animator != null && !string.IsNullOrEmpty(idleStateName))
            animator.Play(idleStateName);
    }

    IEnumerator DeactivateAfter(float delay)
    {
        if (delay > 0f) yield return new WaitForSeconds(delay);
        gameObject.SetActive(false);
    }
}
