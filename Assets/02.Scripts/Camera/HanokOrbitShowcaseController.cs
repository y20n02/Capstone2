using System.Collections;
using Hanok.Camera;
using UnityEngine;

public class HanokOrbitShowcaseController : MonoBehaviour
{
    [Header("Camera")]
    public string orbitCameraName = "VC_Final_Orbit";
    public Transform orbitCamera;

    [Header("Target")]
    public Transform target;
    public string fallbackTargetName = "hanok_controller";
    public string boundsFallbackName = "hanok_final";
    public bool preferBoundsCenter = false;

    [Header("Orbit")]
    public float radius = 72f;
    public float height = 5f;
    public float lookAtHeight = 13f;
    public float duration = 14f;
    public float degrees = 360f;
    public bool clockwise = true;

    [Header("Completion")]
    public bool advancePhaseOnComplete = false;
    public bool logTransitions = true;

    private Coroutine _orbitRoutine;

    [Header("Auto Start")]
    [Tooltip("ON: OnEnable 시 자동으로 회전 시작 (페이즈 activateOnEnter 로 활성화될 때 트리거).")]
    public bool autoStartOnEnable = true;

    void OnEnable()
    {
        if (autoStartOnEnable) StartOrbit();
    }

    public void StartOrbit()
    {
        if (_orbitRoutine != null) StopCoroutine(_orbitRoutine);
        _orbitRoutine = StartCoroutine(OrbitRoutine());
    }

    private IEnumerator OrbitRoutine()
    {
        Transform cam = ResolveOrbitCamera();
        Vector3 center = ResolveTargetCenter();
        center.y = 0f;

        if (cam == null)
        {
            Debug.LogWarning("[HanokOrbitShowcase] Orbit camera not found.");
            yield break;
        }

        CameraManager cameraManager = FindAnyObjectByType<CameraManager>();
        if (cameraManager != null)
            cameraManager.SwitchCameraByName(orbitCameraName);

        Vector3 startOffset = cam.position - center;
        startOffset.y = 0f;
        if (startOffset.sqrMagnitude < 0.001f)
            startOffset = new Vector3(0f, 0f, -radius);

        float orbitRadius = radius > 0.001f ? radius : startOffset.magnitude;
        float startAngle = Mathf.Atan2(startOffset.x, startOffset.z) * Mathf.Rad2Deg;
        float direction = clockwise ? 1f : -1f;
        float elapsed = 0f;
        float safeDuration = Mathf.Max(0.01f, duration);

        if (logTransitions)
            Debug.Log("[HanokOrbitShowcase] 360 orbit start");

        while (elapsed < safeDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / safeDuration);
            float smooth = Mathf.SmoothStep(0f, 1f, t);
            float angle = startAngle + degrees * direction * smooth;
            float rad = angle * Mathf.Deg2Rad;

            Vector3 pos = center + new Vector3(Mathf.Sin(rad) * orbitRadius, height, Mathf.Cos(rad) * orbitRadius);
            cam.position = pos;
            cam.LookAt(center + Vector3.up * lookAtHeight);
            yield return null;
        }

        if (logTransitions)
            Debug.Log("[HanokOrbitShowcase] 360 orbit complete");

        _orbitRoutine = null;

        if (advancePhaseOnComplete && ScenarioManager.Instance != null)
            ScenarioManager.Instance.AdvancePhase();
    }

    private Transform ResolveOrbitCamera()
    {
        if (orbitCamera != null) return orbitCamera;

        GameObject found = GameObject.Find(orbitCameraName);
        if (found != null)
            orbitCamera = found.transform;

        return orbitCamera;
    }

    private Vector3 ResolveTargetCenter()
    {
        if (preferBoundsCenter && TryGetBoundsCenter(out Vector3 boundsCenter))
            return boundsCenter;

        if (target == null)
        {
            GameObject found = GameObject.Find(fallbackTargetName);
            if (found != null) target = found.transform;
        }

        if (target != null)
            return target.position;

        return TryGetBoundsCenter(out boundsCenter) ? boundsCenter : Vector3.zero;
    }

    private bool TryGetBoundsCenter(out Vector3 center)
    {
        center = Vector3.zero;

        GameObject boundsObject = GameObject.Find(boundsFallbackName);
        if (boundsObject == null)
            return false;

        Renderer[] renderers = boundsObject.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
        {
            center = boundsObject.transform.position;
            return true;
        }

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            bounds.Encapsulate(renderers[i].bounds);

        center = bounds.center;
        return true;
    }
}
