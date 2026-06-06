using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 차경 인터랙션의 고급 파티클 효과를 코드로 동적 생성.
/// Unity ParticleSystem + URP 호환 머티리얼 + HDR 색 (Bloom 호환).
/// </summary>
public static class ParticleEffects
{
    static Material _glowMaterial;
    static Texture2D _softCircleTexture;

    /// <summary>HDR 황금 빛 소프트 글로우 머티리얼 (캐시).</summary>
    static Material GetGlowMaterial()
    {
        if (_glowMaterial != null) return _glowMaterial;

        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) shader = Shader.Find("Particles/Standard Unlit");
        if (shader == null) shader = Shader.Find("Particles/Additive");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");

        _glowMaterial = new Material(shader);

        // URP Particles/Unlit transparent + additive
        if (_glowMaterial.HasProperty("_Surface")) _glowMaterial.SetFloat("_Surface", 1f);
        if (_glowMaterial.HasProperty("_Blend")) _glowMaterial.SetFloat("_Blend", 1f); // Additive
        if (_glowMaterial.HasProperty("_SrcBlend")) _glowMaterial.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        if (_glowMaterial.HasProperty("_DstBlend")) _glowMaterial.SetInt("_DstBlend", (int)BlendMode.One);
        if (_glowMaterial.HasProperty("_ZWrite")) _glowMaterial.SetInt("_ZWrite", 0);
        _glowMaterial.renderQueue = (int)RenderQueue.Transparent;
        _glowMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        _glowMaterial.EnableKeyword("_ALPHAPREMULTIPLY_ON");

        // Soft circle texture (런타임 생성)
        _glowMaterial.mainTexture = GetSoftCircleTexture();
        if (_glowMaterial.HasProperty("_BaseMap")) _glowMaterial.SetTexture("_BaseMap", GetSoftCircleTexture());

        return _glowMaterial;
    }

    /// <summary>중심이 밝고 가장자리 부드러운 원형 텍스처 — 빛 입자용.</summary>
    static Texture2D GetSoftCircleTexture()
    {
        if (_softCircleTexture != null) return _softCircleTexture;
        const int size = 64;
        _softCircleTexture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        _softCircleTexture.wrapMode = TextureWrapMode.Clamp;
        _softCircleTexture.filterMode = FilterMode.Bilinear;
        Color[] pixels = new Color[size * size];
        Vector2 center = new Vector2((size - 1) * 0.5f, (size - 1) * 0.5f);
        float maxDist = size * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), center) / maxDist;
                // 부드러운 falloff: 중심 1.0 → 가장자리 0
                float alpha = Mathf.Clamp01(1f - d);
                alpha = alpha * alpha; // 제곱으로 가장자리 더 부드럽게
                pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
            }
        }
        _softCircleTexture.SetPixels(pixels);
        _softCircleTexture.Apply();
        return _softCircleTexture;
    }

    /// <summary>
    /// 한 점에서 사방으로 빛이 폭발하는 파티클 (Genesis Burst, Grab Pulse 등).
    /// HDR 색 + Bloom 호환.
    /// </summary>
    public static GameObject CreateBurst(Vector3 worldPos, BurstParams p)
    {
        var go = new GameObject(p.name);
        go.transform.position = worldPos;
        var ps = go.AddComponent<ParticleSystem>();
        // AddComponent 직후 playOnAwake로 자동 재생 중이라 duration 설정 시 assert 발생 → 먼저 정지
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.playOnAwake = false;
        main.duration = p.duration;
        main.loop = false;
        main.startLifetime = p.particleLifetime;
        main.startSpeed = new ParticleSystem.MinMaxCurve(p.speedMin, p.speedMax);
        main.startSize = new ParticleSystem.MinMaxCurve(p.sizeMin, p.sizeMax);
        main.startColor = p.color;
        main.maxParticles = p.count + 10;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = p.gravity;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)p.count) });

        var shape = ps.shape;
        shape.shapeType = p.shape;
        shape.radius = p.shapeRadius;

        var colorOverLifetime = ps.colorOverLifetime;
        colorOverLifetime.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new GradientColorKey[] {
                new GradientColorKey(p.color * 1.5f, 0f),
                new GradientColorKey(p.color, 0.5f),
                new GradientColorKey(p.color * 0.6f, 1f)
            },
            new GradientAlphaKey[] {
                new GradientAlphaKey(1f, 0f),
                new GradientAlphaKey(0.7f, 0.4f),
                new GradientAlphaKey(0f, 1f)
            });
        colorOverLifetime.color = new ParticleSystem.MinMaxGradient(gradient);

        var sizeOverLifetime = ps.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        var sizeCurve = new AnimationCurve(
            new Keyframe(0f, 0.3f),
            new Keyframe(0.2f, 1f),
            new Keyframe(0.7f, 0.9f),
            new Keyframe(1f, 0f));
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

        if (p.useTrail)
        {
            var trail = ps.trails;
            trail.enabled = true;
            trail.ratio = 0.5f;
            trail.lifetime = 0.4f;
            trail.minVertexDistance = 0.05f;
            trail.colorOverLifetime = new ParticleSystem.MinMaxGradient(gradient);
            trail.colorOverTrail = new ParticleSystem.MinMaxGradient(p.color);
            trail.widthOverTrail = 0.5f;
        }

        // 회전 (반짝임 효과)
        var rotOverLifetime = ps.rotationOverLifetime;
        rotOverLifetime.enabled = true;
        rotOverLifetime.z = new ParticleSystem.MinMaxCurve(-180f, 180f);

        var renderer = ps.GetComponent<ParticleSystemRenderer>();
        renderer.material = GetGlowMaterial();
        if (p.useTrail) renderer.trailMaterial = GetGlowMaterial();
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.alignment = ParticleSystemRenderSpace.View;

        ps.Play();
        Object.Destroy(go, p.duration + p.particleLifetime + 0.5f);
        return go;
    }

    /// <summary>
    /// 외부에서 그림 중심으로 빛 입자가 모이는 효과 (Magic Entrance).
    /// </summary>
    public static GameObject CreateConvergeFx(Transform target, ConvergeParams p)
    {
        var go = new GameObject(p.name);
        go.transform.position = target.position;
        var ps = go.AddComponent<ParticleSystem>();
        // AddComponent 직후 playOnAwake로 자동 재생 중이라 duration 설정 시 assert 발생 → 먼저 정지
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.playOnAwake = false;
        main.duration = p.duration;
        main.loop = false;
        main.startLifetime = p.particleLifetime;
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(p.sizeMin, p.sizeMax);
        main.startColor = p.color;
        main.maxParticles = p.count + 5;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)p.count) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Donut;
        shape.radius = p.outerRadius;
        shape.donutRadius = 0.05f;

        // 중력처럼 중심으로 끌림 (External Forces 대신 Velocity over Lifetime)
        var velOverLifetime = ps.velocityOverLifetime;
        velOverLifetime.enabled = true;
        velOverLifetime.space = ParticleSystemSimulationSpace.World;
        // 중심으로 끌림은 ColorOverLifetime + 직접 Velocity 어려움 → 코루틴으로 attractor

        // Color
        var colorOverLifetime = ps.colorOverLifetime;
        colorOverLifetime.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new GradientColorKey[] {
                new GradientColorKey(p.color, 0f),
                new GradientColorKey(p.color * 1.5f, 0.7f),
                new GradientColorKey(p.color * 2f, 1f)
            },
            new GradientAlphaKey[] {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(0.8f, 0.3f),
                new GradientAlphaKey(1f, 0.7f),
                new GradientAlphaKey(0f, 1f)
            });
        colorOverLifetime.color = new ParticleSystem.MinMaxGradient(gradient);

        var sizeOverLifetime = ps.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        var sizeCurve = new AnimationCurve(
            new Keyframe(0f, 0.3f),
            new Keyframe(0.6f, 1f),
            new Keyframe(1f, 0f));
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

        // 회전
        var rotOverLifetime = ps.rotationOverLifetime;
        rotOverLifetime.enabled = true;
        rotOverLifetime.z = new ParticleSystem.MinMaxCurve(-90f, 90f);

        var renderer = ps.GetComponent<ParticleSystemRenderer>();
        renderer.material = GetGlowMaterial();
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.alignment = ParticleSystemRenderSpace.View;

        ps.Play();

        // Attractor 동작 — 코루틴으로 each particle 중심으로 끌림 (간단화: ParticleSystem.GetParticles + SetParticles)
        var driver = go.AddComponent<ParticleConvergeAttractor>();
        driver.targetTransform = target;
        driver.duration = p.duration + p.particleLifetime;

        Object.Destroy(go, p.duration + p.particleLifetime + 0.5f);
        return go;
    }

    public struct BurstParams
    {
        public string name;
        public int count;
        public float duration;
        public float particleLifetime;
        public float speedMin, speedMax;
        public float sizeMin, sizeMax;
        public float shapeRadius;
        public float gravity;
        public Color color;
        public ParticleSystemShapeType shape;
        public bool useTrail;
    }

    public struct ConvergeParams
    {
        public string name;
        public int count;
        public float duration;
        public float particleLifetime;
        public float outerRadius;
        public float sizeMin, sizeMax;
        public Color color;
    }
}

/// <summary>
/// ParticleSystem의 입자들을 매 프레임 attractTarget 위치로 끌어당김.
/// CreateConvergeFx에서 사용.
/// </summary>
public class ParticleConvergeAttractor : MonoBehaviour
{
    public Transform targetTransform;
    public float duration = 1.5f;
    public float attractStrength = 8f;
    public float spiralStrength = 3f;    // 0 = 직선 끌림, >0 = spiral
    public float damping = 0.93f;         // 감속 (낮을수록 천천히 정착)
    ParticleSystem _ps;
    ParticleSystem.Particle[] _buffer;
    float _elapsed;

    void Awake()
    {
        _ps = GetComponent<ParticleSystem>();
        _buffer = new ParticleSystem.Particle[128];
    }

    void LateUpdate()
    {
        if (_ps == null || targetTransform == null) return;
        _elapsed += Time.deltaTime;
        if (_elapsed >= duration) return;

        int count = _ps.GetParticles(_buffer);
        Vector3 target = targetTransform.position;
        float dt = Time.deltaTime;
        // 시간이 갈수록 attractor 강도 증가 (점점 빨리 모임)
        float t = _elapsed / duration;
        float attractScale = Mathf.Lerp(1f, 2.5f, t);

        for (int i = 0; i < count; i++)
        {
            Vector3 toCenter = target - _buffer[i].position;
            float dist = toCenter.magnitude;
            if (dist > 0.001f)
            {
                Vector3 dir = toCenter / dist;
                // Tangent — spiral 방향 (target 평면에서 회전)
                Vector3 tangent = Vector3.Cross(dir, Vector3.up).normalized;
                if (tangent.sqrMagnitude < 0.0001f)
                    tangent = Vector3.Cross(dir, Vector3.right).normalized;

                Vector3 force = dir * attractStrength * attractScale
                              + tangent * spiralStrength;
                _buffer[i].velocity += force * dt;
                _buffer[i].velocity *= damping;
            }
        }
        _ps.SetParticles(_buffer, count);
    }
}
