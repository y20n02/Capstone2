using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// 차경의 풍경 3D 오브젝트들을 카메라 가까운 순서로 하나씩 페이드인 시킨다.
///
/// 동작:
///   1. OnEnable에서 sceneryObjects 전부 SetActive(false)
///   2. TriggerReveal() 호출 시 카메라 거리 정렬 후 순차적으로:
///      a. SetActive(true)
///      b. 자식 Renderer 모두의 머티리얼을 임시 transparent 머티리얼로 교체 (원본 백업)
///      c. 빛 파티클 프리팹 Instantiate (있으면)
///      d. 알파 0→1 페이드 (MaterialPropertyBlock)
///      e. 원본 머티리얼로 복원, 임시 머티리얼 destroy
///   3. 모든 오브젝트 완료 시 onAllRevealed 발생
///
/// URP Lit 머티리얼은 Opaque 모드에서 알파를 무시하므로 transparent 변형으로 임시 교체하는 게 안전.
/// GhostRenderer.CreateGhostMaterial 패턴 차용.
/// </summary>
public class SceneryRevealSequence : MonoBehaviour
{
    [Header("등장시킬 풍경 오브젝트들")]
    [Tooltip("plane_sky/mountain/tree는 포함시키지 말 것 — 이미 활성 상태로 시작")]
    public GameObject[] sceneryObjects;

    [Header("정렬")]
    [Tooltip("true: 카메라에서 먼 순서대로 정렬 후 등장 (먼 풍경 먼저). false: Inspector 배열 순서 그대로")]
    public bool autoSortByCameraDistance = true;
    [Tooltip("자동 정렬에 사용할 카메라. 비워두면 Camera.main")]
    public Camera referenceCamera;
    [Tooltip("정렬 기준이 먼→가까움 (true) vs 가까움→먼 (false). 차경 시정에는 먼→가까움 권장")]
    public bool revealFarthestFirst = true;

    [Header("타이밍")]
    [Tooltip("각 오브젝트 페이드 시간 (초)")]
    public float fadeDuration = 0.6f;
    [Tooltip("오브젝트 간 시작 간격 (초)")]
    public float delayBetween = 0.15f;
    [Tooltip("TriggerReveal() 호출 후 첫 항목 등장까지의 지연 (초). 그림 페이드아웃과 오버랩 시 0.2~0.4 권장")]
    public float firstDelay = 0.2f;

    [Header("빛 파티클 (선택)")]
    [Tooltip("각 오브젝트 등장 시 위치에 spawn할 짧은 burst 파티클 프리팹. null이면 파티클 없음")]
    public GameObject lightParticlePrefab;
    [Tooltip("파티클 자동 소멸 시간 (초)")]
    public float particleLifetime = 2f;

    [Header("Scale-up 등장 효과")]
    [Tooltip("true면 작은 크기에서 원래 크기로 튀어오르듯 등장 (EaseOutBack)")]
    public bool useScalePop = true;
    [Tooltip("시작 스케일 비율 (0.7 = 원래 크기의 70%)")]
    [Range(0.1f, 1f)]
    public float popStartScale = 0.7f;
    [Tooltip("오버슈트 강도 (1.0보다 큰 값으로 잠시 커졌다가 안정)")]
    [Range(1f, 1.3f)]
    public float popOvershoot = 1.08f;

    [Header("OnEnable 자동 비활성")]
    [Tooltip("true면 OnEnable에서 sceneryObjects 전부 SetActive(false). 페이즈 단독 실행 편의용.")]
    public bool autoDeactivateOnEnable = true;

    [Header("마지막 plane 교체 (nothing→계절)")]
    [Tooltip("풍경 reveal이 끝난 뒤 끌 plane 오브젝트들 (nothing의 plane_tree/mountain/sky). 런타임 주입.")]
    public GameObject[] planeSwapOut;
    [Tooltip("풍경 reveal이 끝난 뒤 페이드인할 plane 오브젝트들 (계절의 plane_tree/mountain/sky). 런타임 주입.")]
    public GameObject[] planeSwapIn;
    [Tooltip("풍경 reveal 완료 후 plane 교체를 시작하기까지의 지연 (초).")]
    public float planeSwapDelay = 0.15f;
    [Tooltip("true: 계절 plane이 다 떠오른 뒤 nothing plane을 끔(겹침 허용, 빈틈 없음). false: 교체 시작과 동시에 nothing plane을 끔.")]
    public bool hideOldPlanesAfterFade = true;

    [Header("이벤트")]
    public UnityEvent onRevealStarted;
    public UnityEvent onAllRevealed;

    bool _isRevealing = false;
    Coroutine _revealRoutine;

    // 머티리얼 백업: 각 Renderer → 원본 sharedMaterials 배열
    readonly Dictionary<Renderer, Material[]> _materialBackup = new Dictionary<Renderer, Material[]>();
    // 만든 임시 머티리얼 추적 (Destroy용)
    readonly List<Material> _tempMaterials = new List<Material>();

    void OnEnable()
    {
        if (autoDeactivateOnEnable)
            DeactivateAll();
    }

    void OnDisable()
    {
        if (_revealRoutine != null)
        {
            StopCoroutine(_revealRoutine);
            _revealRoutine = null;
        }
        RestoreAllMaterials();
    }

    public void DeactivateAll()
    {
        if (sceneryObjects == null) return;
        foreach (var go in sceneryObjects)
            if (go != null) go.SetActive(false);
    }

    [ContextMenu("Trigger Reveal")]
    public void TriggerReveal()
    {
        if (_isRevealing) return;
        if (sceneryObjects == null || sceneryObjects.Length == 0) return;
        _revealRoutine = StartCoroutine(RevealSequence());
    }

    [ContextMenu("Force All Active (디버그)")]
    public void DebugForceAllActive()
    {
        foreach (var go in sceneryObjects)
            if (go != null) go.SetActive(true);
    }

    IEnumerator RevealSequence()
    {
        _isRevealing = true;
        onRevealStarted?.Invoke();

        var ordered = OrderObjects();

        if (firstDelay > 0f)
            yield return new WaitForSeconds(firstDelay);

        for (int i = 0; i < ordered.Count; i++)
        {
            var go = ordered[i];
            if (go == null) continue;

            StartCoroutine(RevealOne(go));
            if (i < ordered.Count - 1)
                yield return new WaitForSeconds(delayBetween);
        }

        // 마지막 페이드까지 완료 대기
        yield return new WaitForSeconds(fadeDuration + 0.05f);

        // 풍경 등장이 끝나면 plane_tree/mountain/sky를 nothing→계절 것으로 교체
        yield return StartCoroutine(PlaneSwapRoutine());

        _isRevealing = false;
        onAllRevealed?.Invoke();
        _revealRoutine = null;
    }

    IEnumerator RevealOne(GameObject go, bool allowScalePop = true, bool spawnParticle = true)
    {
        // 빛 파티클: prefab 있으면 사용, 없으면 자동 생성
        if (spawnParticle)
        {
            if (lightParticlePrefab != null)
            {
                var fx = Instantiate(lightParticlePrefab, go.transform.position, Quaternion.identity);
                if (particleLifetime > 0f)
                    Destroy(fx, particleLifetime);
            }
            else
            {
                // ParticleSystem 기반 햇살 burst
                ParticleEffects.CreateBurst(go.transform.position, new ParticleEffects.BurstParams
                {
                    name = "SceneryLightBurst",
                    count = 24,
                    duration = 0.15f,
                    particleLifetime = particleLifetime > 0 ? particleLifetime : 1.8f,
                    speedMin = 1.0f, speedMax = 2.5f,
                    sizeMin = 0.06f, sizeMax = 0.18f,
                    shapeRadius = 0.08f,
                    gravity = -0.2f, // 위로 떠오름
                    color = new Color(1.9f, 1.5f, 0.8f, 1f), // HDR 햇살
                    shape = ParticleSystemShapeType.Sphere,
                    useTrail = false
                });
            }
        }

        // 원래 스케일 백업
        Vector3 originalScale = go.transform.localScale;
        bool doPop = useScalePop && allowScalePop;
        if (doPop)
            go.transform.localScale = originalScale * popStartScale;

        // 활성화 + transparent 머티리얼로 교체
        go.SetActive(true);
        var renderers = go.GetComponentsInChildren<Renderer>(includeInactive: false);
        var tempMatsForObject = ApplyTransparentMaterials(renderers);

        // 알파 0→1 페이드 + scale pop 동시 진행
        float elapsed = 0f;
        var mpb = new MaterialPropertyBlock();
        while (elapsed < fadeDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / fadeDuration);
            float easedFade = 1f - Mathf.Pow(1f - t, 4f); // EaseOutQuart
            SetRenderersAlpha(renderers, mpb, easedFade);

            if (doPop)
            {
                // EaseOutBack: 살짝 오버슈트 후 안정
                float easedScale = EaseOutBack(t);
                float currentScaleFactor = Mathf.Lerp(popStartScale, 1f, easedScale);
                go.transform.localScale = originalScale * currentScaleFactor;
            }
            yield return null;
        }
        SetRenderersAlpha(renderers, mpb, 1f);
        if (doPop) go.transform.localScale = originalScale;

        // 원본 머티리얼로 복원
        RestoreMaterials(renderers);
        DestroyTempMaterials(tempMatsForObject);
    }

    /// <summary>
    /// 풍경 reveal 마지막에 교체할 plane을 지정한다.
    /// swapIn(계절 plane)은 즉시 꺼둬서 reveal이 끝난 뒤 페이드인으로 등장하게 한다.
    /// </summary>
    public void SetPlaneSwap(GameObject[] swapOut, GameObject[] swapIn)
    {
        planeSwapOut = swapOut;
        planeSwapIn = swapIn;
        if (planeSwapIn != null)
            foreach (var go in planeSwapIn)
                if (go != null) go.SetActive(false);
    }

    /// <summary>
    /// 풍경 등장이 끝난 뒤 plane_tree/mountain/sky를 nothing→계절 것으로 교체한다.
    /// 계절 plane은 페이드인으로 등장하고(배경 평면이라 scale pop·파티클은 끔),
    /// nothing plane은 꺼서 자연스럽게 바뀐다.
    /// </summary>
    IEnumerator PlaneSwapRoutine()
    {
        bool hasIn = planeSwapIn != null && planeSwapIn.Length > 0;
        bool hasOut = planeSwapOut != null && planeSwapOut.Length > 0;
        if (!hasIn && !hasOut) yield break;

        if (planeSwapDelay > 0f)
            yield return new WaitForSeconds(planeSwapDelay);

        // 계절 plane 페이드인 (한꺼번에 교체 — 배경 평면이라 순차 등장/팝/파티클 불필요)
        if (hasIn)
            foreach (var go in planeSwapIn)
                if (go != null) StartCoroutine(RevealOne(go, allowScalePop: false, spawnParticle: false));

        // 교체 시작과 동시에 nothing plane을 끄는 옵션
        if (hasOut && !hideOldPlanesAfterFade)
            foreach (var go in planeSwapOut)
                if (go != null) go.SetActive(false);

        // 계절 plane 페이드 완료 대기
        yield return new WaitForSeconds(fadeDuration + 0.05f);

        // 페이드가 끝난 뒤 nothing plane을 끔 (빈틈 없는 교체)
        if (hasOut && hideOldPlanesAfterFade)
            foreach (var go in planeSwapOut)
                if (go != null) go.SetActive(false);
    }

    // 살짝 오버슈트 후 안정 (1.0 → popOvershoot → 1.0)
    float EaseOutBack(float t)
    {
        float c1 = popOvershoot - 1f;
        float c3 = c1 * 2.7f;
        return 1f + c3 * Mathf.Pow(t - 1f, 3f) + (c1 * 2.7f + c1) * Mathf.Pow(t - 1f, 2f);
    }

    /// <summary>
    /// 풍경 등장 위치에서 따뜻한 빛이 사방으로 퍼지는 효과 (햇살이 깨우는 느낌).
    /// </summary>
    IEnumerator AutoLightBurst(Vector3 worldPos, float lifetime)
    {
        if (lifetime <= 0f) lifetime = 2.0f;
        const int sphereCount = 18;
        const float burstRadius = 1.2f;
        const float startSize = 0.12f;

        var spheres = new GameObject[sphereCount];
        var directions = new Vector3[sphereCount];
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Unlit/Color");

        Color warmGold = new Color(1f, 0.88f, 0.55f, 1f); // 따뜻한 황금빛 햇살

        for (int i = 0; i < sphereCount; i++)
        {
            var s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            s.name = "BurstParticle";
            var col = s.GetComponent<Collider>();
            if (col != null) Destroy(col);
            s.transform.position = worldPos;
            s.transform.localScale = Vector3.one * startSize;
            var r = s.GetComponent<Renderer>();
            var m = new Material(shader);
            m.color = warmGold;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", warmGold);
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
            if (m.HasProperty("_SrcBlend")) m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
            if (m.HasProperty("_ZWrite")) m.SetInt("_ZWrite", 0);
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            r.sharedMaterial = m;
            spheres[i] = s;
            directions[i] = Random.onUnitSphere;
        }

        float elapsed = 0f;
        while (elapsed < lifetime)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / lifetime);
            // 빛이 빠르게 퍼졌다가 천천히 사라짐 (햇살이 비춤)
            float radiusEase = 1f - Mathf.Pow(1f - t, 4f);
            float alphaEase = Mathf.Pow(1f - t, 1.5f);
            for (int i = 0; i < sphereCount; i++)
            {
                if (spheres[i] == null) continue;
                spheres[i].transform.position = worldPos + directions[i] * burstRadius * radiusEase;
                spheres[i].transform.localScale = Vector3.one * startSize * (1f + radiusEase * 1.5f);
                var r = spheres[i].GetComponent<Renderer>();
                if (r != null)
                {
                    Color c = warmGold;
                    c.a = alphaEase;
                    var mpb = new MaterialPropertyBlock();
                    r.GetPropertyBlock(mpb);
                    mpb.SetColor("_BaseColor", c);
                    r.SetPropertyBlock(mpb);
                }
            }
            yield return null;
        }
        for (int i = 0; i < sphereCount; i++)
            if (spheres[i] != null) Destroy(spheres[i]);
    }

    List<GameObject> OrderObjects()
    {
        var list = new List<GameObject>(sceneryObjects.Length);
        foreach (var go in sceneryObjects)
            if (go != null) list.Add(go);

        if (autoSortByCameraDistance)
        {
            var cam = referenceCamera != null ? referenceCamera : Camera.main;
            if (cam != null)
            {
                Vector3 camPos = cam.transform.position;
                list.Sort((a, b) =>
                {
                    float da = Vector3.SqrMagnitude(a.transform.position - camPos);
                    float db = Vector3.SqrMagnitude(b.transform.position - camPos);
                    return revealFarthestFirst ? db.CompareTo(da) : da.CompareTo(db);
                });
            }
        }
        return list;
    }

    // ──────────────────────────────────────────
    // 머티리얼 스왑 / 복원 (GhostRenderer 패턴 차용)
    // ──────────────────────────────────────────

    List<Material> ApplyTransparentMaterials(Renderer[] renderers)
    {
        var created = new List<Material>();
        foreach (var r in renderers)
        {
            if (r == null) continue;
            if (!_materialBackup.ContainsKey(r))
                _materialBackup[r] = r.sharedMaterials;

            var srcMats = r.sharedMaterials;
            var transparentMats = new Material[srcMats.Length];
            for (int i = 0; i < srcMats.Length; i++)
            {
                var t = CreateTransparentVariant(srcMats[i]);
                transparentMats[i] = t;
                created.Add(t);
                _tempMaterials.Add(t);
            }
            r.materials = transparentMats;
        }
        return created;
    }

    void SetRenderersAlpha(Renderer[] renderers, MaterialPropertyBlock mpb, float alpha)
    {
        int baseColorProp = Shader.PropertyToID("_BaseColor");
        int colorProp = Shader.PropertyToID("_Color");
        foreach (var r in renderers)
        {
            if (r == null) continue;
            r.GetPropertyBlock(mpb);
            var mats = r.sharedMaterials;
            // _BaseColor 우선, 없으면 _Color
            bool useBase = mats.Length > 0 && mats[0] != null && mats[0].HasProperty(baseColorProp);
            int prop = useBase ? baseColorProp : colorProp;
            Color c = mpb.GetColor(prop);
            if (c == default(Color)) c = Color.white;
            c.a = alpha;
            mpb.SetColor(prop, c);
            r.SetPropertyBlock(mpb);
        }
    }

    void RestoreMaterials(Renderer[] renderers)
    {
        foreach (var r in renderers)
        {
            if (r == null) continue;
            if (_materialBackup.TryGetValue(r, out var backup))
            {
                r.sharedMaterials = backup;
                _materialBackup.Remove(r);
            }
            // MPB 초기화 (알파 잔존 방지)
            r.SetPropertyBlock(null);
        }
    }

    void RestoreAllMaterials()
    {
        foreach (var kvp in _materialBackup)
        {
            if (kvp.Key != null)
            {
                kvp.Key.sharedMaterials = kvp.Value;
                kvp.Key.SetPropertyBlock(null);
            }
        }
        _materialBackup.Clear();
        DestroyTempMaterials(_tempMaterials);
        _tempMaterials.Clear();
    }

    void DestroyTempMaterials(List<Material> mats)
    {
        foreach (var m in mats)
        {
            if (m != null) Destroy(m);
        }
        if (mats == _tempMaterials)
            mats.Clear();
        // else: 호출자가 created 리스트를 별도로 관리 — _tempMaterials와 동기화는 아래에서 처리
    }

    Material CreateTransparentVariant(Material original)
    {
        if (original == null) return null;

        // URP Lit이 가장 일반적. Shader는 원본의 shader를 그대로 쓰되 transparent 모드로 설정.
        var mat = new Material(original);

        // URP Lit/SimpleLit/Unlit의 transparent 모드 키워드/프로퍼티 세팅 (GhostRenderer 패턴)
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
        if (mat.HasProperty("_AlphaClip")) mat.SetFloat("_AlphaClip", 0f);
        if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.DisableKeyword("_ALPHATEST_ON");
        mat.EnableKeyword("_ALPHABLEND_ON");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");

        // 시작 알파 0
        int baseColorProp = Shader.PropertyToID("_BaseColor");
        int colorProp = Shader.PropertyToID("_Color");
        if (mat.HasProperty(baseColorProp))
        {
            Color c = mat.GetColor(baseColorProp);
            c.a = 0f;
            mat.SetColor(baseColorProp, c);
        }
        else if (mat.HasProperty(colorProp))
        {
            Color c = mat.GetColor(colorProp);
            c.a = 0f;
            mat.SetColor(colorProp, c);
        }

        return mat;
    }
}
