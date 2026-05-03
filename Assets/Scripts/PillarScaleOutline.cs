using UnityEngine;

/// <summary>
/// Runtime outline used while the player scales a pillar.
/// Draws a thick bounds box: white while valid, red when the requested scale exceeds limits.
/// </summary>
public class PillarScaleOutline : MonoBehaviour
{
    [Header("Target")]
    public Renderer targetRenderer;

    [Header("Style")]
    public Color normalColor = Color.white;
    public Color invalidColor = new Color(1f, 0.08f, 0.04f, 1f);
    public float lineWidth = 0.018f;
    public float boundsPadding = 0.035f;
    public float visibleHoldTime = 0.18f;

    private readonly LineRenderer[] _lines = new LineRenderer[12];
    private Material _lineMaterial;
    private bool _visible;
    private Color _currentColor;
    private float _hideAt;

    private void Awake()
    {
        if (targetRenderer == null)
            targetRenderer = GetComponentInChildren<Renderer>();

        EnsureLines();
        SetVisible(false);
    }

    private void LateUpdate()
    {
        if (!_visible) return;

        if (Time.time >= _hideAt)
        {
            SetVisible(false);
            return;
        }

        UpdateLinePositions();
    }

    public void Show(bool invalid)
    {
        EnsureLines();
        _currentColor = invalid ? invalidColor : normalColor;
        _hideAt = Time.time + visibleHoldTime;
        ApplyLineStyle();
        SetVisible(true);
        UpdateLinePositions();
    }

    public void Hide()
    {
        SetVisible(false);
    }

    private void EnsureLines()
    {
        if (_lineMaterial == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            _lineMaterial = new Material(shader) { name = "Runtime_PillarScaleOutline" };
        }

        for (int i = 0; i < _lines.Length; i++)
        {
            if (_lines[i] != null) continue;

            GameObject lineObject = new GameObject($"PillarScaleOutline_{i:00}");
            lineObject.transform.SetParent(transform, false);

            LineRenderer line = lineObject.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.allowOcclusionWhenDynamic = false;
            line.textureMode = LineTextureMode.Stretch;
            line.numCapVertices = 4;
            line.numCornerVertices = 4;
            line.material = _lineMaterial;
            _lines[i] = line;
        }

        ApplyLineStyle();
    }

    private void ApplyLineStyle()
    {
        for (int i = 0; i < _lines.Length; i++)
        {
            LineRenderer line = _lines[i];
            if (line == null) continue;

            line.startWidth = lineWidth;
            line.endWidth = lineWidth;
            line.startColor = _currentColor;
            line.endColor = _currentColor;
            line.material.color = _currentColor;
        }
    }

    private void SetVisible(bool visible)
    {
        _visible = visible;
        for (int i = 0; i < _lines.Length; i++)
        {
            if (_lines[i] != null)
                _lines[i].enabled = visible;
        }
    }

    private void UpdateLinePositions()
    {
        if (targetRenderer == null)
            targetRenderer = GetComponentInChildren<Renderer>();
        if (targetRenderer == null) return;

        Bounds bounds = targetRenderer.bounds;
        bounds.Expand(boundsPadding * 2f);

        Vector3 min = bounds.min;
        Vector3 max = bounds.max;

        Vector3 p000 = new Vector3(min.x, min.y, min.z);
        Vector3 p001 = new Vector3(min.x, min.y, max.z);
        Vector3 p010 = new Vector3(min.x, max.y, min.z);
        Vector3 p011 = new Vector3(min.x, max.y, max.z);
        Vector3 p100 = new Vector3(max.x, min.y, min.z);
        Vector3 p101 = new Vector3(max.x, min.y, max.z);
        Vector3 p110 = new Vector3(max.x, max.y, min.z);
        Vector3 p111 = new Vector3(max.x, max.y, max.z);

        SetEdge(0, p000, p100);
        SetEdge(1, p100, p101);
        SetEdge(2, p101, p001);
        SetEdge(3, p001, p000);

        SetEdge(4, p010, p110);
        SetEdge(5, p110, p111);
        SetEdge(6, p111, p011);
        SetEdge(7, p011, p010);

        SetEdge(8, p000, p010);
        SetEdge(9, p100, p110);
        SetEdge(10, p101, p111);
        SetEdge(11, p001, p011);
    }

    private void SetEdge(int index, Vector3 a, Vector3 b)
    {
        if (index < 0 || index >= _lines.Length || _lines[index] == null) return;
        _lines[index].SetPosition(0, a);
        _lines[index].SetPosition(1, b);
    }
}
