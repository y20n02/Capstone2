using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using Leap;

/// <summary>
/// Phase 3: Adaptation (조작 연습)
/// 1) 공중에 뜬 부자재를 Pinch/Grab으로 집어서
/// 2) 바닥의 표시 위치(TargetZone)에 놓고
/// 3) 머리 위에서 내려치는 Overhead Strike 제스처 1회
/// 완료 시 ScenarioManager.AdvancePhase() 호출.
/// </summary>
public class AdaptationController : MonoBehaviour
{
    public enum Step { Idle, PickUp, Place, Strike, Done }

    [Header("Objects")]
    [Tooltip("플레이어가 집어야 할 3D 부자재 (Rigidbody + Collider + Grabbable)")]
    public Rigidbody materialObject;
    [Tooltip("부자재를 놓을 목표 영역 (Trigger Collider)")]
    public Collider targetZone;
    [Tooltip("목표 위치 시각 표시 (링/데칼 등)")]
    public GameObject targetMarker;

    [Header("UI Guides (각 단계 안내문)")]
    public GameObject guidePickUp;
    public GameObject guidePlace;
    public GameObject guideStrike;
    public GameObject guideDone;

    [Header("Leap")]
    [Tooltip("비워두면 자동으로 LeapProvider 찾음")]
    public LeapProvider leapProvider;

    [Header("Strike Detection")]
    [Tooltip("머리 위로 손이 올라갔다고 판단할 높이 (카메라 기준 상대 Y)")]
    public float raiseAboveHead = 0.25f;
    [Tooltip("내려친 최종 높이 (카메라 기준 상대 Y, 음수)")]
    public float strikeBelow = -0.2f;
    [Tooltip("올린 뒤 내려치기까지 허용 시간")]
    public float strikeTimeWindow = 1.0f;

    [Header("Placement Check")]
    [Tooltip("목표 영역에 들어간 뒤 안정적으로 머무는 시간")]
    public float placeHoldSeconds = 0.8f;

    [Header("Events")]
    public UnityEvent onPickUp;
    public UnityEvent onPlaced;
    public UnityEvent onStrike;
    public UnityEvent onComplete;

    public Step CurrentStep { get; private set; } = Step.Idle;

    Transform head;
    Vector3 initialMaterialPos;
    Quaternion initialMaterialRot;
    bool isHeld;
    float placeTimer;
    bool raised;
    float raisedAt;

    void Awake()
    {
        if (leapProvider == null) leapProvider = FindObjectOfType<LeapProvider>();
        if (Camera.main != null) head = Camera.main.transform;
        if (materialObject != null)
        {
            initialMaterialPos = materialObject.transform.position;
            initialMaterialRot = materialObject.transform.rotation;
        }
    }

    void OnEnable()
    {
        ResetState();
        SetStep(Step.PickUp);
    }

    public void ResetState()
    {
        isHeld = false;
        raised = false;
        placeTimer = 0f;
        if (materialObject != null)
        {
            materialObject.transform.position = initialMaterialPos;
            materialObject.transform.rotation = initialMaterialRot;
            materialObject.linearVelocity = Vector3.zero;
            materialObject.angularVelocity = Vector3.zero;
        }
    }

    void Update()
    {
        if (GuideInputGate.IsLocked) return;

        switch (CurrentStep)
        {
            case Step.PickUp:  TickPickUp();  break;
            case Step.Place:   TickPlace();   break;
            case Step.Strike:  TickStrike();  break;
        }
    }

    // --- Step 1: 집기 ---
    void TickPickUp()
    {
        // Rigidbody가 움직이기 시작하면(잡힘) 다음 단계로
        if (materialObject != null && materialObject.linearVelocity.magnitude > 0.05f)
        {
            isHeld = true;
            onPickUp?.Invoke();
            SetStep(Step.Place);
        }
    }

    // --- Step 2: 놓기 ---
    void TickPlace()
    {
        if (materialObject == null || targetZone == null) return;

        bool inside = targetZone.bounds.Contains(materialObject.transform.position);
        bool resting = materialObject.linearVelocity.magnitude < 0.05f;

        if (inside && resting)
        {
            placeTimer += Time.deltaTime;
            if (placeTimer >= placeHoldSeconds)
            {
                onPlaced?.Invoke();
                SetStep(Step.Strike);
            }
        }
        else
        {
            placeTimer = 0f;
        }
    }

    // --- Step 3: 망치질 (Overhead Strike) ---
    void TickStrike()
    {
        if (leapProvider == null || head == null) return;
        var hands = leapProvider.CurrentFrame.Hands;
        if (hands.Count == 0) return;

        // 어느 손이든 하나가 머리 위로 올라갔다가 빠르게 내려오면 성공
        foreach (var h in hands)
        {
            float relY = h.PalmPosition.y - head.position.y;

            if (!raised && relY > raiseAboveHead)
            {
                raised = true;
                raisedAt = Time.time;
            }
            else if (raised && relY < strikeBelow)
            {
                if (Time.time - raisedAt <= strikeTimeWindow)
                {
                    onStrike?.Invoke();
                    SetStep(Step.Done);
                    return;
                }
                raised = false; // 타임아웃 → 다시 시도
            }
        }

        if (raised && Time.time - raisedAt > strikeTimeWindow)
            raised = false;
    }

    void SetStep(Step next)
    {
        CurrentStep = next;
        if (guidePickUp) guidePickUp.SetActive(next == Step.PickUp);
        if (guidePlace)  guidePlace.SetActive(next == Step.Place);
        if (guideStrike) guideStrike.SetActive(next == Step.Strike);
        if (guideDone)   guideDone.SetActive(next == Step.Done);

        if (next == Step.Done)
        {
            onComplete?.Invoke();
            StartCoroutine(AdvanceAfter(1.2f));
        }
    }

    IEnumerator AdvanceAfter(float delay)
    {
        yield return new WaitForSeconds(delay);
        if (ScenarioManager.Instance != null)
            ScenarioManager.Instance.AdvancePhase();
    }

    // 디버그용: 인스펙터에서 스킵
    [ContextMenu("Debug: Skip to Done")]
    void DebugSkip() => SetStep(Step.Done);
}
