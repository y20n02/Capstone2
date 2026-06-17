using UnityEngine;
using Leap;

/// <summary>
/// LeapProvider의 손 위치에 색깔 sphere 마커를 표시.
/// Capsule Hands나 GhostHands가 작동하지 않을 때의 임시 시각화.
/// </summary>
public class LeapHandMarker : MonoBehaviour
{
    [Header("References")]
    [Tooltip("비워두면 자동 검색")]
    public LeapProvider leapProvider;

    [Header("Markers")]
    [Tooltip("손바닥 위치 마커 크기 (m)")]
    public float palmSize = 0.06f;
    [Tooltip("손가락 끝 마커 크기 (m)")]
    public float fingerTipSize = 0.018f;
    public Color leftColor = new Color(0.2f, 0.8f, 1f);
    public Color rightColor = new Color(1f, 0.3f, 0.6f);

    GameObject _leftPalm, _rightPalm;
    // 5 fingers × 2 hands = 10 finger tip markers
    GameObject[] _leftTips = new GameObject[5];
    GameObject[] _rightTips = new GameObject[5];

    // 손 숨김 컨트롤러 — 페이즈 인트로 타이틀/카메라 전환 동안 마커도 함께 숨기기 위해 참조.
    Hanok.Camera.HandHideDuringCameraBlend _handHide;

    void Awake()
    {
        if (leapProvider == null) leapProvider = FindObjectOfType<LeapProvider>();

        _leftPalm = CreateMarker("LeftPalmMarker", leftColor, palmSize);
        _rightPalm = CreateMarker("RightPalmMarker", rightColor, palmSize);
        for (int i = 0; i < 5; i++)
        {
            _leftTips[i] = CreateMarker("LeftFingerTip_" + i, leftColor, fingerTipSize);
            _rightTips[i] = CreateMarker("RightFingerTip_" + i, rightColor, fingerTipSize);
        }

        _handHide = FindAnyObjectByType<Hanok.Camera.HandHideDuringCameraBlend>();
    }

    GameObject CreateMarker(string name, Color color, float size)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = name;
        go.transform.localScale = Vector3.one * size;
        var col = go.GetComponent<Collider>();
        if (col != null) Destroy(col);

        var rend = go.GetComponent<Renderer>();
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Unlit/Color");
        var mat = new Material(shader);
        mat.color = color;
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        rend.sharedMaterial = mat;
        go.SetActive(false);
        return go;
    }

    void LateUpdate()
    {
        HideMarkers();
        if (GuideInputGate.IsLocked) return;
        if (leapProvider == null) return;

        // 손 숨김 구간(페이즈 인트로 타이틀/카메라 전환 등)에는 마커도 숨긴다.
        if (_handHide != null && _handHide.HandsCurrentlyHidden)
        {
            return;
        }

        var frame = leapProvider.CurrentFrame;
        if (frame == null || frame.Hands == null) return;

        foreach (var hand in frame.Hands)
        {
            GameObject palm = hand.IsLeft ? _leftPalm : _rightPalm;
            GameObject[] tips = hand.IsLeft ? _leftTips : _rightTips;

            palm.SetActive(true);
            palm.transform.position = hand.PalmPosition;

            // grab strength에 따라 색 변경 (잡으면 흰색)
            float grab = hand.GrabStrength;
            Color baseColor = hand.IsLeft ? leftColor : rightColor;
            Color cur = Color.Lerp(baseColor, Color.white, grab);
            UpdateMarkerColor(palm, cur);

            // 손바닥 마커만 (Ultraleap 6.x API 호환)
        }
    }

    void HideMarkers()
    {
        if (_leftPalm != null) _leftPalm.SetActive(false);
        if (_rightPalm != null) _rightPalm.SetActive(false);
        for (int i = 0; i < 5; i++)
        {
            if (_leftTips[i] != null) _leftTips[i].SetActive(false);
            if (_rightTips[i] != null) _rightTips[i].SetActive(false);
        }
    }

    void UpdateMarkerColor(GameObject go, Color c)
    {
        var r = go.GetComponent<Renderer>();
        if (r == null) return;
        var mpb = new MaterialPropertyBlock();
        r.GetPropertyBlock(mpb);
        if (r.sharedMaterial.HasProperty("_BaseColor"))
            mpb.SetColor("_BaseColor", c);
        else
            mpb.SetColor("_Color", c);
        r.SetPropertyBlock(mpb);
    }
}
