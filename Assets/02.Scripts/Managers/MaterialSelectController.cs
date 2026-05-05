using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;

/// <summary>
/// Phase 2 (遺?먯옱 ?좏깮) 而⑦듃濡ㅻ윭.
/// 3移댄뀒怨좊━ (紐⑹옱 ???섎쭑????李쏀?) 횞 3?듭뀡 ?쒖감 ?좏깮.
///
/// UI ?덉씠?꾩썐:
///   [?쇱そ 2/3: ?뺣? 酉?  [?ㅻⅨ履?1/3: ?몃꽕??3媛??몃줈]
///   [?섎떒: 吏꾪뻾 ???????? |  ?ㅼ쓬 踰꾪듉]
///
/// ?곹샇?묒슜:
///   - ?몃꽕???대┃/Pinch ???뺣? 酉?援먯껜 + ?좏깮 ?쒖떆
///   - ?ㅼ쓬 踰꾪듉 ?대┃ ???꾩옱 移댄뀒怨좊━ ?뺤젙 + ?ㅼ쓬 移댄뀒怨좊━濡?
///   - 3移댄뀒怨좊━ 紐⑤몢 ?뺤젙 ??ScenarioManager.AdvancePhase()
///
/// 李멸퀬: Unity UI Button? 留덉슦???대┃怨?Ultraleap Physical Hands UI
/// Raycaster ?묒そ?먯꽌 ?몄텧?섎?濡?蹂꾨룄 Pinch 濡쒖쭅? 遺덊븘??
/// </summary>
public class MaterialSelectController : MonoBehaviour
{
    private static readonly Dictionary<Texture2D, Sprite> TexturePreviewSprites = new Dictionary<Texture2D, Sprite>();

    [System.Serializable]
    public class MaterialOption
    {
        [Tooltip("옵션 이름 (예: 느티나무, 보상화문, 세살)")]
        public string optionName;

        [Tooltip("썸네일/프리뷰용 2D 스프라이트 (옵션)")]
        public Sprite sprite;

        [Tooltip("선택 시 가운데 모델에 swap할 머티리얼. 비우면 머티리얼 변경 X.")]
        public Material material3D;

        [Tooltip("이 옵션을 표현할 커스텀 prefab (수막새/창호 같이 메시 자체로 보여줄 때). " +
                 "비우면 자동으로 구체에 material3D 입혀서 표시.")]
        public GameObject optionPrefab;
    }

    [System.Serializable]
    public class MaterialCategory
    {
        [Tooltip("移댄뀒怨좊━ ?대쫫 (紐⑹옱 / ?섎쭑??/ 李쏀?)")]
        public string categoryName;

        [Tooltip("??移댄뀒怨좊━???좏깮吏 (3媛?沅뚯옣)")]
        public MaterialOption[] options = new MaterialOption[3];

        [HideInInspector] public int selectedIndex = -1;
    }

    [System.Serializable]
    public class MaterialApplyTargetGroup
    {
        [Tooltip("Must match MaterialCategory.categoryName. Example: 목재, 수막새, 창호지")]
        public string categoryName;

        [Tooltip("Drag parent objects here. All child renderers will receive the selected material.")]
        public Transform[] targetRoots;

        [Tooltip("Optional direct renderers, useful when only a few meshes should change.")]
        public Renderer[] targetRenderers;

        [Tooltip("Include inactive child renderers under targetRoots.")]
        public bool includeInactive = true;

        [Tooltip("-1 applies the material to every material slot. 0/1/etc applies only that slot.")]
        public int materialSlot = -1;

        [Tooltip("If enabled, selecting an option immediately updates the actual target objects. If disabled, Next applies it.")]
        public bool applyOnPreview = false;
    }

    [System.Serializable]
    public class ShowcaseCategoryGroup
    {
        [Tooltip("Must match MaterialCategory.categoryName. Example: 목재, 수막새, 창호지")]
        public string categoryName;

        [Tooltip("Only these showcase objects stay visible while this category is active.")]
        public GameObject[] showcaseObjects;
    }

    [Header("移댄뀒怨좊━ ?ㅼ젙 (3媛? 紐⑹옱 / ?섎쭑??/ 李쏀?)")]
    public MaterialCategory[] categories = new MaterialCategory[3];

    [Header("UI 李몄“")]
    [Tooltip("?쇱そ ???뺣? 酉??대?吏")]
    public Image previewImage;

    [Tooltip("Inspector field.")]
    public Button[] thumbnailButtons = new Button[3];

    [Tooltip("媛??몃꽕?쇱쓽 Image 而댄룷?뚰듃 (thumbnailButtons? 媛숈? ?쒖꽌)")]
    public Image[] thumbnailImages = new Image[3];

    [Tooltip("?좏깮 ?쒖떆 ?ㅻ툕?앺듃 (?뚮몢由?or 泥댄겕 留덊겕, ?좏깮 ???쒖꽦??")]
    public GameObject[] selectionMarkers = new GameObject[3];

    [Tooltip("?ㅼ쓬 移댄뀒怨좊━濡?吏꾪뻾?섎뒗 踰꾪듉")]
    public Button nextButton;

    [Header("吏꾪뻾 ?몃뵒耳?댄꽣 (??????")]
    public Image[] categoryDots;
    public Color dotActive = Color.white;
    public Color dotInactive = new Color(0.3f, 0.3f, 0.3f, 1f);

    [Header("?듭뀡 ?쇰꺼 (?좏깮??")]
    [Tooltip("Inspector field.")]
    public Text categoryTitleLabel;
    [Tooltip("Inspector field.")]
    public Text selectedNameLabel;

    [Header("Reference UI Labels")]
    public Text[] categoryRailLabels = new Text[3];
    public Text[] optionNameLabels = new Text[3];

    [Header("Reference UI Style")]
    [Tooltip("Optional font applied to generated uGUI Text. Drag a .ttf/.otf imported as Font here.")]
    public Font uiFont;
    public bool buildWhiteBackground = true;
    public Color referenceBackgroundColor = new Color(0.025f, 0.035f, 0.04f, 1f);
    public Color referenceTextColor = Color.white;
    public Color referenceMutedTextColor = new Color(1f, 1f, 1f, 0.72f);
    public Color referencePanelColor = new Color(0.02f, 0.035f, 0.04f, 0.76f);
    public Color referenceLineColor = new Color(0.96f, 0.82f, 0.48f, 0.45f);
    public Color referenceGoldColor = new Color(1f, 0.78f, 0.38f, 1f);
    public bool buildDimBackdrop = true;
    public Color dimBackdropColor = new Color(0.01f, 0.015f, 0.018f, 0.72f);

    [Header("3D 프리뷰 (가운데 모델)")]
    [Tooltip("선택 시 머티리얼을 swap 할 Renderer들 (예: 부자재_기둥 메시)")]
    public Renderer[] target3DRenderers;

    [Tooltip("3D 모델 자동 회전시킬 Transform (없으면 회전 X)")]
    public Transform showcaseTransform;

    [Tooltip("회전 속도 (도/초). 0이면 정지.")]
    public float showcaseRotationSpeed = 30f;

    [Header("Showcase Prefab Swap")]
    [Tooltip("옵션에 optionPrefab이 있으면 가운데 쇼케이스를 이 prefab으로 교체합니다. 수막새/창호처럼 형태가 다른 선택에 사용.")]
    public bool replaceShowcaseWithOptionPrefab = true;

    [Tooltip("켜면 prefab을 새로 생성하지 않고, 기존 가운데 showcase 오브젝트의 Mesh/Material만 optionPrefab에서 복사합니다. 위치 조정이 쉬워 수막새에 권장.")]
    public bool copyOptionPrefabMeshToShowcase = true;

    [Tooltip("optionPrefab 인스턴스를 붙일 부모. 비우면 기존 showcaseTransform의 부모를 사용.")]
    public Transform showcasePrefabParent;

    [Tooltip("Prefab 쇼케이스의 로컬 스케일 배율.")]
    public Vector3 showcasePrefabScale = Vector3.one;

    [Tooltip("카테고리 변경 시 첫 번째 유효 옵션을 가운데에 미리 보여줌.")]
    public bool previewFirstOptionOnCategoryLoad = true;

    [Header("Actual Material Apply Targets")]
    [Tooltip("Final targets changed by each category selection. Keep target3DRenderers for the center preview only.")]
    public MaterialApplyTargetGroup[] categoryApplyTargets;

    [Header("Category Showcase Visibility")]
    [Tooltip("Category-specific center showcase objects. Example: 목재 -> 부자재_기둥, 수막새 -> 수막새.")]
    public ShowcaseCategoryGroup[] categoryShowcaseGroups;

    [Header("3D 옵션 픽커 (구체/메시)")]
    [Tooltip("옵션 구체/메시들을 배치할 부모 Transform (없으면 이 GameObject 사용)")]
    public Transform optionSpawnParent;

    [Tooltip("옵션들 사이 간격 (m)")]
    public float optionSpacing = 0.5f;

    [Tooltip("옵션 배치 방향. (1,0,0)=오른쪽으로 일렬, (0,1,0)=위로 세로, (0,0,1)=앞으로")]
    public Vector3 optionLayoutDirection = new Vector3(1f, 0f, 0f);

    [Tooltip("기본 구체 크기 (옵션이 prefab 없을 때 생성될 sphere 반지름)")]
    public float defaultSphereRadius = 0.12f;

    [Tooltip("현재 활성화된 카테고리의 옵션 인스턴스들")]
    [HideInInspector] public List<Hanok.Interaction.MaterialOptionSphere> spawnedOptions = new List<Hanok.Interaction.MaterialOptionSphere>();

    [Header("이벤트")]
    public UnityEvent onAllSelectionsComplete;

    private Text selectedEnglishLabel;

    // ?ㅻⅨ ?ㅽ겕由쏀듃?먯꽌 李몄“ 媛?ν븳 ?좏깮 寃곌낵
    public Dictionary<string, MaterialOption> Selections { get; private set; }
        = new Dictionary<string, MaterialOption>();

    private int currentCategoryIndex = 0;
    private GameObject defaultShowcaseObject;
    private Renderer[] defaultTarget3DRenderers;
    private MeshFilter[] defaultMeshFilters;
    private Mesh[] defaultSharedMeshes;
    private Material[][] defaultSharedMaterials;
    private GameObject spawnedShowcaseObject;
    private Image figmaBackgroundImage;

    void OnEnable()
    {
        CacheDefaultShowcase();
        ResetState();
        WireButtons();
        CacheTagPills();
        LoadCategory(0);
        ApplyCategoryIconSprites();
        ApplyWoodOptionLineSprites();
    }

    void Update()
    {
        // 가운데 3D 모델 자동 회전 (showcase) — Visual center 기준이라 피벗 어긋난 모델도 제자리에서 돔
        if (showcaseTransform != null && Mathf.Abs(showcaseRotationSpeed) > 0.001f)
        {
            Vector3 pivot = GetVisualCenter(showcaseTransform);
            showcaseTransform.RotateAround(pivot, Vector3.up, showcaseRotationSpeed * Time.deltaTime);
        }
    }

    /// <summary>
    /// Transform의 자식 Renderer들의 Bounds 중심을 반환.
    /// Renderer 없으면 Transform.position fallback.
    /// </summary>
    private static Vector3 GetVisualCenter(Transform t)
    {
        if (t == null) return Vector3.zero;
        var renderers = t.GetComponentsInChildren<Renderer>(false);
        if (renderers == null || renderers.Length == 0) return t.position;

        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            b.Encapsulate(renderers[i].bounds);
        return b.center;
    }

    /// <summary>선택된 옵션의 머티리얼을 3D 모델에 적용.</summary>
    void ApplyMaterialToShowcase(MaterialOption option)
    {
        ShowOptionOnShowcase(option);
    }

    void ShowOptionOnShowcase(MaterialOption option)
    {
        if (option == null) return;

        if (replaceShowcaseWithOptionPrefab && option.optionPrefab != null)
        {
            if (copyOptionPrefabMeshToShowcase && TryCopyOptionPrefabToShowcase(option))
                return;

            SpawnShowcasePrefab(option);
            return;
        }

        RestoreDefaultShowcase();
        ApplyShowcaseVisibilityForCurrentCategory();
        if (option == null || option.material3D == null) return;
        if (target3DRenderers == null) return;

        foreach (var r in target3DRenderers)
        {
            if (r != null) r.material = option.material3D;
        }
    }

    void ApplyMaterialToActualTargets(MaterialCategory category, MaterialOption option)
    {
        if (category == null || option == null || option.material3D == null) return;

        bool appliedAny = false;

        // 1) 명시적 categoryApplyTargets 처리
        if (categoryApplyTargets != null)
        {
            foreach (var targetGroup in categoryApplyTargets)
            {
                if (targetGroup == null) continue;
                if (!string.Equals(targetGroup.categoryName, category.categoryName, System.StringComparison.Ordinal)) continue;

                foreach (Renderer renderer in EnumerateTargetRenderers(targetGroup))
                {
                    ApplyMaterialToRenderer(renderer, option.material3D, targetGroup.materialSlot);
                    appliedAny = true;
                }
            }
        }

        // 2) MaterialReceiver 컴포넌트로 태그된 모든 GameObject 자동 적용 (수막새처럼 흩어진 부재용)
        int receiverCount = ApplyToReceivers(category.categoryName, option.material3D, option.mesh3D);
        if (receiverCount > 0) appliedAny = true;

        if (appliedAny)
            Debug.Log($"[MaterialSelect] Applied {option.material3D?.name} to {category.categoryName} " +
                      $"({receiverCount} receivers + explicit targets)" +
                      (option.mesh3D != null ? $" [mesh: {option.mesh3D.name}]" : ""));
    }

    /// <summary>
    /// 씬 전체에서 categoryKey가 일치하는 MaterialReceiver를 찾아 메시+머티리얼 적용.
    /// mesh가 null이면 머티리얼만 교체 (목재/창호지).
    /// mesh가 있으면 메시+머티리얼 동시 교체 (수막새처럼 옵션마다 형태가 다른 경우).
    /// </summary>
    int ApplyToReceivers(string categoryKey, Material mat, Mesh mesh = null)
    {
        if (string.IsNullOrEmpty(categoryKey)) return 0;

        // FindObjectsInactive.Include: 비활성화된 오브젝트도 포함 (MaterialSelect 페이즈에서 한옥 부재가 아직 꺼져있는 경우 대응)
        var receivers = FindObjectsByType<Hanok.Interaction.MaterialReceiver>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        Debug.Log($"[MaterialSelect] ApplyToReceivers: key='{categoryKey}' mat={mat?.name ?? "NULL"} totalReceivers={receivers.Length}");

        int count = 0;
        foreach (var rec in receivers)
        {
            if (rec == null) continue;
            if (!string.Equals(rec.categoryKey, categoryKey, System.StringComparison.Ordinal))
            {
                // 첫 불일치만 로그 (너무 많으면 스팸)
                if (count == 0) Debug.Log($"[MaterialSelect] skip: rec.categoryKey='{rec.categoryKey}' != '{categoryKey}'");
                continue;
            }

            if (mesh != null)
                rec.ApplyMeshAndMaterial(mesh, mat);
            else
                rec.ApplyMaterial(mat);

            count++;
        }

        Debug.Log($"[MaterialSelect] ApplyToReceivers 완료: {count}개 적용됨");
        return count;
    }

    void ApplyMaterialToActualTargetsOnPreview(MaterialCategory category, MaterialOption option)
    {
        if (category == null) return;

        // categoryApplyTargets가 있으면 applyOnPreview 체크 후 적용
        if (categoryApplyTargets != null)
        {
            foreach (var targetGroup in categoryApplyTargets)
            {
                if (targetGroup == null || !targetGroup.applyOnPreview) continue;
                if (!string.Equals(targetGroup.categoryName, category.categoryName, System.StringComparison.Ordinal)) continue;
                ApplyMaterialToActualTargets(category, option);
                return;
            }
        }

        // categoryApplyTargets 없어도 MaterialReceiver 스캔은 항상 실행
        // → 선택 즉시 한옥 모델에 반영
        ApplyToReceivers(category.categoryName, option.material3D, option.mesh3D);
    }

    IEnumerable<Renderer> EnumerateTargetRenderers(MaterialApplyTargetGroup targetGroup)
    {
        if (targetGroup.targetRoots != null)
        {
            foreach (Transform root in targetGroup.targetRoots)
            {
                if (root == null) continue;
                Renderer[] renderers = root.GetComponentsInChildren<Renderer>(targetGroup.includeInactive);
                foreach (Renderer renderer in renderers)
                {
                    if (renderer != null) yield return renderer;
                }
            }
        }

        if (targetGroup.targetRenderers != null)
        {
            foreach (Renderer renderer in targetGroup.targetRenderers)
            {
                if (renderer != null) yield return renderer;
            }
        }
    }

    static void ApplyMaterialToRenderer(Renderer renderer, Material material, int materialSlot)
    {
        if (renderer == null || material == null) return;

        if (materialSlot < 0)
        {
            Material[] materials = renderer.materials;
            for (int i = 0; i < materials.Length; i++)
                materials[i] = material;
            renderer.materials = materials;
            return;
        }

        Material[] slotMaterials = renderer.materials;
        if (materialSlot >= slotMaterials.Length) return;
        slotMaterials[materialSlot] = material;
        renderer.materials = slotMaterials;
    }

    void CacheDefaultShowcase()
    {
        if (defaultShowcaseObject != null) return;
        if (showcaseTransform != null) defaultShowcaseObject = showcaseTransform.gameObject;
        if (target3DRenderers != null) defaultTarget3DRenderers = target3DRenderers;

        if (defaultShowcaseObject != null)
        {
            defaultMeshFilters = defaultShowcaseObject.GetComponentsInChildren<MeshFilter>(true);
            defaultSharedMeshes = new Mesh[defaultMeshFilters.Length];
            for (int i = 0; i < defaultMeshFilters.Length; i++)
                defaultSharedMeshes[i] = defaultMeshFilters[i] != null ? defaultMeshFilters[i].sharedMesh : null;

            Renderer[] renderers = defaultShowcaseObject.GetComponentsInChildren<Renderer>(true);
            defaultSharedMaterials = new Material[renderers.Length][];
            for (int i = 0; i < renderers.Length; i++)
                defaultSharedMaterials[i] = renderers[i] != null ? renderers[i].sharedMaterials : null;
        }
    }

    void RestoreDefaultShowcase()
    {
        if (spawnedShowcaseObject != null)
        {
            if (Application.isPlaying) Destroy(spawnedShowcaseObject);
            else DestroyImmediate(spawnedShowcaseObject);
            spawnedShowcaseObject = null;
        }

        if (defaultShowcaseObject != null)
        {
            defaultShowcaseObject.SetActive(true);
            showcaseTransform = defaultShowcaseObject.transform;
        }

        if (defaultTarget3DRenderers != null)
            target3DRenderers = defaultTarget3DRenderers;

        RestoreDefaultShowcaseMeshAndMaterials();
    }

    void RestoreDefaultShowcaseMeshAndMaterials()
    {
        if (defaultShowcaseObject == null) return;

        if (defaultMeshFilters != null && defaultSharedMeshes != null)
        {
            for (int i = 0; i < defaultMeshFilters.Length && i < defaultSharedMeshes.Length; i++)
            {
                if (defaultMeshFilters[i] != null)
                    defaultMeshFilters[i].sharedMesh = defaultSharedMeshes[i];
            }
        }

        if (defaultSharedMaterials == null) return;

        Renderer[] renderers = defaultShowcaseObject.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length && i < defaultSharedMaterials.Length; i++)
        {
            if (renderers[i] != null && defaultSharedMaterials[i] != null)
                renderers[i].sharedMaterials = defaultSharedMaterials[i];
        }
    }

    bool TryCopyOptionPrefabToShowcase(MaterialOption option)
    {
        CacheDefaultShowcase();
        RestoreDefaultShowcase();
        ApplyShowcaseVisibilityForCurrentCategory();

        if (option == null || option.optionPrefab == null || defaultShowcaseObject == null)
            return false;

        MeshFilter sourceMeshFilter = option.optionPrefab.GetComponentInChildren<MeshFilter>(true);
        Renderer sourceRenderer = option.optionPrefab.GetComponentInChildren<Renderer>(true);
        GameObject targetShowcaseObject = GetCurrentCategoryShowcaseObject();
        if (targetShowcaseObject == null) targetShowcaseObject = defaultShowcaseObject;

        MeshFilter targetMeshFilter = targetShowcaseObject.GetComponentInChildren<MeshFilter>(false);
        Renderer targetRenderer = targetShowcaseObject.GetComponentInChildren<Renderer>(false);

        if (sourceMeshFilter == null || sourceMeshFilter.sharedMesh == null || targetMeshFilter == null)
        {
            Debug.LogWarning($"[MaterialSelect] optionPrefab has no copyable MeshFilter: {option.optionPrefab.name}");
            return false;
        }

        targetMeshFilter.sharedMesh = sourceMeshFilter.sharedMesh;

        if (targetRenderer != null)
        {
            if (option.material3D != null)
            {
                targetRenderer.material = option.material3D;
            }
            else if (sourceRenderer != null)
            {
                targetRenderer.sharedMaterials = sourceRenderer.sharedMaterials;
            }
        }

        showcaseTransform = defaultShowcaseObject.transform;
        target3DRenderers = targetShowcaseObject.GetComponentsInChildren<Renderer>(false);
        return true;
    }

    void ApplyShowcaseVisibilityForCurrentCategory()
    {
        if (categories == null || currentCategoryIndex < 0 || currentCategoryIndex >= categories.Length) return;
        MaterialCategory category = categories[currentCategoryIndex];
        if (category == null) return;
        ApplyShowcaseVisibility(category.categoryName);
    }

    void ApplyShowcaseVisibility(string categoryName)
    {
        if (string.IsNullOrEmpty(categoryName)) return;

        bool hasMatchingGroup = false;
        if (categoryShowcaseGroups != null)
        {
            foreach (ShowcaseCategoryGroup group in categoryShowcaseGroups)
            {
                if (group == null) continue;
                if (string.Equals(group.categoryName, categoryName, System.StringComparison.Ordinal))
                {
                    hasMatchingGroup = true;
                    break;
                }
            }
        }

        if (hasMatchingGroup)
        {
            foreach (ShowcaseCategoryGroup group in categoryShowcaseGroups)
            {
                if (group == null || group.showcaseObjects == null) continue;
                bool active = string.Equals(group.categoryName, categoryName, System.StringComparison.Ordinal);
                foreach (GameObject go in group.showcaseObjects)
                {
                    if (go != null) go.SetActive(active);
                }
            }
        }
        else
        {
            ApplyFallbackShowcaseVisibility(categoryName);
        }

        GameObject current = GetCurrentCategoryShowcaseObject();
        if (current != null)
        {
            showcaseTransform = current.transform;
            target3DRenderers = current.GetComponentsInChildren<Renderer>(false);
        }
    }

    GameObject GetCurrentCategoryShowcaseObject()
    {
        if (categories == null || currentCategoryIndex < 0 || currentCategoryIndex >= categories.Length) return null;
        MaterialCategory category = categories[currentCategoryIndex];
        if (category == null) return null;

        if (categoryShowcaseGroups != null)
        {
            foreach (ShowcaseCategoryGroup group in categoryShowcaseGroups)
            {
                if (group == null || group.showcaseObjects == null) continue;
                if (!string.Equals(group.categoryName, category.categoryName, System.StringComparison.Ordinal)) continue;
                foreach (GameObject go in group.showcaseObjects)
                {
                    if (go != null) return go;
                }
            }
        }

        return FindFallbackShowcaseObject(category.categoryName);
    }

    void ApplyFallbackShowcaseVisibility(string categoryName)
    {
        if (defaultShowcaseObject == null) return;

        GameObject current = FindFallbackShowcaseObject(categoryName);
        if (current == null) return;

        Renderer[] childRenderers = defaultShowcaseObject.GetComponentsInChildren<Renderer>(true);
        foreach (Renderer renderer in childRenderers)
        {
            if (renderer == null) continue;
            Transform root = renderer.transform;
            while (root.parent != null && root.parent != defaultShowcaseObject.transform)
                root = root.parent;

            if (root.parent == defaultShowcaseObject.transform)
                root.gameObject.SetActive(root.gameObject == current);
        }
    }

    GameObject FindFallbackShowcaseObject(string categoryName)
    {
        if (defaultShowcaseObject == null || string.IsNullOrEmpty(categoryName)) return null;

        bool wantsSumaksae = categoryName.Contains("\uC218\uB9C9\uC0C8");
        bool wantsWood = categoryName.Contains("\uBAA9\uC7AC");
        Transform[] children = defaultShowcaseObject.GetComponentsInChildren<Transform>(true);

        foreach (Transform child in children)
        {
            if (child == null || child == defaultShowcaseObject.transform) continue;
            string objectName = child.name;
            if (wantsSumaksae && objectName.Contains("\uC218\uB9C9\uC0C8"))
                return child.gameObject;
            if (wantsWood && (objectName.Contains("\uAE30\uB465") || objectName.Contains("\uBD80\uC790\uC7AC")))
                return child.gameObject;
        }

        return null;
    }

    void SpawnShowcasePrefab(MaterialOption option)
    {
        CacheDefaultShowcase();

        if (spawnedShowcaseObject != null)
        {
            if (Application.isPlaying) Destroy(spawnedShowcaseObject);
            else DestroyImmediate(spawnedShowcaseObject);
        }

        Vector3 position = showcaseTransform != null ? showcaseTransform.position : transform.position;
        Quaternion rotation = showcaseTransform != null ? showcaseTransform.rotation : Quaternion.identity;
        Transform parent = showcasePrefabParent != null
            ? showcasePrefabParent
            : showcaseTransform != null ? showcaseTransform.parent : transform;

        if (defaultShowcaseObject != null)
            defaultShowcaseObject.SetActive(false);

        spawnedShowcaseObject = Instantiate(option.optionPrefab, position, rotation, parent);
        spawnedShowcaseObject.name = $"Showcase_{(string.IsNullOrEmpty(option.optionName) ? option.optionPrefab.name : option.optionName)}";
        spawnedShowcaseObject.transform.localScale = showcasePrefabScale;
        showcaseTransform = spawnedShowcaseObject.transform;
        target3DRenderers = spawnedShowcaseObject.GetComponentsInChildren<Renderer>(true);

        if (option.material3D != null)
        {
            foreach (Renderer renderer in target3DRenderers)
            {
                if (renderer != null) renderer.material = option.material3D;
            }
        }
    }

}
