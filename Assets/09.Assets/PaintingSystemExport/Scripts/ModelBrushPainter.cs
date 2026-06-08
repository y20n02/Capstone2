using UnityEngine;

public class ModelBrushPainter : MonoBehaviour
{
    public Transform brushTip;
    public float rayDistance = 0.2f;
    public LayerMask paintMask = ~0;

    public Color paintColor = Color.red;
    public Texture2D brushTexture;

    [Range(.005f, .5f)]
    public float brushSize = .05f;

    [Range(.01f, 1f)]
    public float strength = .6f;

    [Range(.001f, .1f)]
    public float spacing = .01f;

    [Header("Audio (미장 칠 소리)")]
    [Tooltip("실제로 벽에 칠해지는 동안 재생할 소리(loop 권장). ray가 Paintable에 맞는 동안만 재생되고, 벗어나면 멈춘다.")]
    public AudioSource paintAudio;

    Paintable currentPaintable;
    Vector2 previousUV;
    bool hasPreviousUV;

    void Update()
    {
        if (brushTip == null)
        {
            StopPaintSound();
            return;
        }

        Ray ray = new Ray(brushTip.position, brushTip.forward);

        Debug.DrawRay(ray.origin, ray.direction * rayDistance, Color.red);

        if (!Physics.Raycast(ray, out RaycastHit hit, rayDistance, paintMask))
        {
            hasPreviousUV = false;
            currentPaintable = null;
            StopPaintSound();
            return;
        }

        Debug.DrawRay(ray.origin, ray.direction * hit.distance, Color.green);

        Paintable paintable = hit.collider.GetComponent<Paintable>();
        if (paintable == null)
            paintable = hit.collider.GetComponentInParent<Paintable>();

        if (paintable == null)
        {
            hasPreviousUV = false;
            currentPaintable = null;
            StopPaintSound();
            return;
        }

        // 실제로 벽에 칠하는 중 — 미장 소리 재생
        PlayPaintSound();

        Vector2 currentUV = hit.textureCoord;

        if (!hasPreviousUV || currentPaintable != paintable)
        {
            PaintManager.instance.paintUV(
                paintable,
                currentUV,
                brushSize,
                strength,
                paintColor,
                brushTexture
            );

            previousUV = currentUV;
            currentPaintable = paintable;
            hasPreviousUV = true;
            return;
        }

        float distance = Vector2.Distance(previousUV, currentUV);
        int steps = Mathf.Max(
            1,
            Mathf.CeilToInt(distance / Mathf.Max(spacing, brushSize * .2f))
        );

        for (int i = 1; i <= steps; i++)
        {
            Vector2 uv = Vector2.Lerp(previousUV, currentUV, i / (float)steps);

            PaintManager.instance.paintUV(
                paintable,
                uv,
                brushSize,
                strength,
                paintColor,
                brushTexture
            );
        }

        previousUV = currentUV;
        currentPaintable = paintable;
    }

    void OnDisable() { StopPaintSound(); }
    void PlayPaintSound() { if (paintAudio != null && !paintAudio.isPlaying) paintAudio.Play(); }
    void StopPaintSound() { if (paintAudio != null && paintAudio.isPlaying) paintAudio.Stop(); }
}