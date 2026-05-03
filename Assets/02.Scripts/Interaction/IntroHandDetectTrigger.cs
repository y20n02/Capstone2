using UnityEngine;
using UnityEngine.Events;
using Leap;

/// <summary>
/// Phase 1 (?명듃濡? ?꾩슜 ?몃━嫄?
/// Leap Motion???먯씠 媛먯??섎㈃ N珥?移댁슫?? 醫낅즺 ??ScenarioManager.AdvancePhase() ?몄텧.
///
/// ?ъ슜踰?
///   1. Phase 1??activateOnEnter ?ㅻ툕?앺듃(?? ?명듃濡?媛?대뱶 猷⑦듃)??遺숈씠湲?
///   2. scanDuration ???먰븯???쒓컙 ?낅젰 (湲곕낯 5珥?
///   3. onScanStart / onScanComplete ???ㅼ틪 ?댄럺??on/off ?곌껐 媛??
/// </summary>
public class IntroHandDetectTrigger : MonoBehaviour
{
    [Header("?ㅼ틪 ?쒓컙 (珥?")]
    public float scanDuration = 5f;

    [Tooltip("?먯씠 以묎컙???щ씪吏硫???대㉧ 由ъ뀑")]
    public bool resetOnHandLost = true;

    [Header("Inspector")]
    [Tooltip("?먯씠 泥섏쓬 媛먯??섏뼱 ?ㅼ틪???쒖옉????1???몄텧 (?ㅼ틪 ?댄럺??ON)")]
    public UnityEvent onScanStart;

    [Tooltip("?ㅼ틪??由ъ뀑?????몄텧 (???볦낀???????댄럺??OFF)")]
    public UnityEvent onScanReset;

    [Tooltip("?ㅼ틪 ?꾨즺 ???몄텧 (蹂댄넻 鍮꾩썙?щ룄 ????AdvancePhase???먮룞 ?몄텧)")]
    public UnityEvent onScanComplete;

    private LeapProvider leapProvider;
    private float elapsed = 0f;
    private bool scanning = false;
    private bool completed = false;

    void OnEnable()
    {
        // Phase ?ъ쭊???鍮?由ъ뀑
        elapsed = 0f;
        scanning = false;
        completed = false;
    }

    void Start()
    {
        leapProvider = FindObjectOfType<LeapProvider>();
        if (leapProvider == null)
            Debug.LogWarning("[IntroHandDetectTrigger] LeapProvider瑜?李얠? 紐삵뻽?듬땲??");
    }

    void Update()
    {
        if (completed || leapProvider == null) return;

        bool handPresent = leapProvider.CurrentFrame != null
                           && leapProvider.CurrentFrame.Hands.Count > 0;

        if (handPresent)
        {
            if (!scanning)
            {
                scanning = true;
                elapsed = 0f;
                onScanStart?.Invoke();
            }

            elapsed += Time.deltaTime;

            if (elapsed >= scanDuration)
            {
                completed = true;
                onScanComplete?.Invoke();

                if (ScenarioManager.Instance != null)
                    ScenarioManager.Instance.AdvancePhase();
                else
                    Debug.LogWarning("[IntroHandDetectTrigger] ScenarioManager.Instance ?놁쓬");
            }
        }
        else
        {
            if (scanning && resetOnHandLost)
            {
                scanning = false;
                elapsed = 0f;
                onScanReset?.Invoke();
            }
        }
    }

    // 吏꾪뻾 ?곹솴 (0~1) ???꾨줈洹몃젅??諛?UI ?깆뿉??李몄“ 媛??
    public float Progress => Mathf.Clamp01(elapsed / scanDuration);
    public bool IsScanning => scanning;
}
