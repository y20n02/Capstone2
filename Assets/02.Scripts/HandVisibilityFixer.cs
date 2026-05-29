using UnityEngine;
using Leap;
using System.Collections;
using System.Reflection;

/// <summary>
/// Keeps the Ultraleap GhostHands prefab wired to the active Leap provider.
/// Some package components reset during play-mode startup, so this retries
/// after the first couple of frames.
/// </summary>
public class HandVisibilityFixer : MonoBehaviour
{
    [Header("Hand Model Objects")]
    public GameObject handLeft;
    public GameObject handRight;

    [Header("Leap Provider")]
    [Tooltip("The LeapServiceProvider used by the GhostHands prefab.")]
    public LeapProvider leapProvider;

    [Header("Service Connection")]
    [Tooltip("Force the desktop provider to connect to the local Ultraleap service endpoint.")]
    public bool forceLocalServiceConnection = true;
    public string serviceIP = "127.0.0.1";
    public string servicePort = "12345";

    void Awake()
    {
        ResolveReferences();
        ConfigureServiceConnection();
        ForceActivateHands();
        ForceReconnectProvider();
    }

    IEnumerator Start()
    {
        yield return null;
        yield return null;

        PrepareProviderFrames();
        ResolveReferences();
        ForceActivateHands();
        ForceReconnectProvider();
    }

    private void ResolveReferences()
    {
        if (leapProvider == null)
            leapProvider = FindAnyObjectByType<LeapServiceProvider>();

        if (handLeft == null || handRight == null)
            AutoFindHandModels();
    }

    private void ConfigureServiceConnection()
    {
        if (!forceLocalServiceConnection) return;

        var serviceProvider = leapProvider as LeapServiceProvider;
        if (serviceProvider == null) return;

        serviceProvider._useInterpolation = false;
        serviceProvider.SetTargetServiceIPPortToConnectTo(serviceIP, servicePort);
        ResetProviderFrameBuffers(serviceProvider);
        Debug.Log($"[HandVisibilityFixer] Forced Leap service connection to {serviceIP}:{servicePort}.");
    }

    private void PrepareProviderFrames()
    {
        var serviceProvider = leapProvider as LeapServiceProvider;
        if (serviceProvider == null) return;

        serviceProvider._useInterpolation = false;
        ResetProviderFrameBuffers(serviceProvider);
    }

    private void ResetProviderFrameBuffers(LeapServiceProvider serviceProvider)
    {
        var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var method = typeof(LeapServiceProvider).GetMethod("ClearCurrentFrames", flags);
        method?.Invoke(serviceProvider, null);
    }

    private void AutoFindHandModels()
    {
        foreach (Transform child in GetComponentsInChildren<Transform>(includeInactive: true))
        {
            if (handLeft == null && child.name.Contains("Left"))
                handLeft = child.gameObject;
            else if (handRight == null && child.name.Contains("Right"))
                handRight = child.gameObject;
        }
    }

    private void ForceActivateHands()
    {
        if (handLeft != null && !handLeft.activeSelf)
        {
            handLeft.SetActive(true);
            Debug.Log("[HandVisibilityFixer] Forced Generic Hand_Left active.");
        }
        if (handRight != null && !handRight.activeSelf)
        {
            handRight.SetActive(true);
            Debug.Log("[HandVisibilityFixer] Forced Generic Hand_Right active.");
        }
    }

    private void ForceReconnectProvider()
    {
        if (leapProvider == null) return;

        var toggles = GetComponentsInChildren<HandEnableDisable>(includeInactive: true);
        foreach (var toggle in toggles)
        {
            if (toggle == null) continue;
            SetHandEnableDisableProvider(toggle);
        }

        var handModels = GetComponentsInChildren<HandModelBase>(includeInactive: true);
        foreach (var model in handModels)
        {
            model.leapProvider = leapProvider;
            Debug.Log($"[HandVisibilityFixer] Reconnected {model.name} to {leapProvider.name}.");
        }
    }

    private void SetHandEnableDisableProvider(HandEnableDisable toggle)
    {
        var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var field = typeof(HandEnableDisable).GetField("leapProvider", flags);
        if (field != null) field.SetValue(toggle, leapProvider);
    }
}
