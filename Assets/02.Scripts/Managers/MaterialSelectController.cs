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

        [Tooltip("수막새처럼 옵션마다 메시 형태가 다를 때 설정. 비우면 메시는 그대로 두고 머티리얼만 교체.")]
        public Mesh mesh3D;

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

    private struct LinkedSumaksaeMaterialSet
    {
        public string roofMaterialPath;
        public string sumaksaeMaterialPath;
        public string ammaksaeMaterialPath;
        public string baseSumaksaeMaterialName;

        public LinkedSumaksaeMaterialSet(string roofMaterialPath, string sumaksaeMaterialPath, string ammaksaeMaterialPath, string baseSumaksaeMaterialName)
        {
            this.roofMaterialPath = roofMaterialPath;
            this.sumaksaeMaterialPath = sumaksaeMaterialPath;
            this.ammaksaeMaterialPath = ammaksaeMaterialPath;
            this.baseSumaksaeMaterialName = baseSumaksaeMaterialName;
        }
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

    [Tooltip("목재 옵션 라벨 PNG 스케일 (수막새는 1.0 고정). 라벨이 커 보일 때 줄이는 용도.")]
    [Range(0.3f, 1.5f)]
    public float woodOptionLabelScale = 0.8f;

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

    [Header("선택 효과음")]
    [Tooltip("옵션 선택 및 '이 재료 선택하기' 확정 시 재생할 핀치 선택음 AudioSource.")]
    public AudioSource selectAudioSource;
    [Tooltip("재료 선택 효과음 클립(건축재선택).")]
    public AudioClip selectClip;
    [Range(0f, 3f)]
    [Tooltip("재료 선택 효과음 볼륨(1 초과면 증폭).")]
    public float selectVolume = 1.5f;

    [Header("이벤트")]
    public UnityEvent onAllSelectionsComplete;

    private Text selectedEnglishLabel;
    private readonly Text[] tagPillLabels = new Text[4];
    private readonly RectTransform[] tagPillRects = new RectTransform[4];
    private Image tagGroupImage;

    // ?ㅻⅨ ?ㅽ겕由쏀듃?먯꽌 李몄“ 媛?ν븳 ?좏깮 寃곌낵
    public Dictionary<string, MaterialOption> Selections { get; private set; }
        = new Dictionary<string, MaterialOption>();

    private int currentCategoryIndex = 0;

    [Header("Phase Filter (한 페이즈에서 한 카테고리만 진행)")]
    [Tooltip("이 카테고리만 처리하고 즉시 다음 페이즈로. 빈 값이면 모든 카테고리 순차 처리.")]
    public string singleCategoryFilter = "";

    /// <summary>런타임에 필터 설정. 페이즈 진입 시 onEnter UnityEvent에서 호출.</summary>
    public void SetSingleCategoryFilter(string categoryName) { singleCategoryFilter = categoryName; }

    [Tooltip("하단 태그 핍/이미지(#민족의나무 등)를 숨김. 임시로 화면에서 안 보이게 하려면 ON.")]
    public bool hideTagPills = true;

    /// <summary>
    /// 필터 설정 + 즉시 해당 카테고리로 재초기화. 페이즈 onEnter에서 한 번 호출하면 OnEnable 이후라도 올바른 카테고리로 전환됨.
    /// </summary>
    public void InitWithCategoryFilter(string categoryName)
    {
        singleCategoryFilter = categoryName;
        if (categories == null) return;
        int idx = 0;
        for (int i = 0; i < categories.Length; i++)
        {
            if (categories[i] != null && string.Equals(categories[i].categoryName, categoryName, System.StringComparison.Ordinal))
            {
                idx = i; break;
            }
        }
        ResetState();
        LoadCategory(idx);
        Debug.Log($"[MaterialSelect] InitWithCategoryFilter('{categoryName}') → 카테고리[{idx}] 로드");
    }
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

        int startIdx = 0;
        if (!string.IsNullOrEmpty(singleCategoryFilter) && categories != null)
        {
            for (int i = 0; i < categories.Length; i++)
            {
                if (categories[i] != null && string.Equals(categories[i].categoryName, singleCategoryFilter, System.StringComparison.Ordinal))
                {
                    startIdx = i;
                    Debug.Log($"[MaterialSelect] singleCategoryFilter='{singleCategoryFilter}' → 카테고리[{i}]만 처리");
                    break;
                }
            }
        }
        LoadCategory(startIdx);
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

        int linkedCount = ApplyLinkedSumaksaeMaterials(category, option);
        if (linkedCount > 0) appliedAny = true;

        if (appliedAny)
            Debug.Log($"[MaterialSelect] Applied {option.material3D?.name} to {category.categoryName} " +
                      $"({receiverCount} receivers + explicit targets + {linkedCount} linked targets)" +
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

    int ApplyLinkedSumaksaeMaterials(MaterialCategory category, MaterialOption option)
    {
        if (category == null || option == null)
            return 0;

        if (!ContainsText(category.categoryName, "\uC218\uB9C9\uC0C8"))
            return 0;

        if (!TryGetLinkedSumaksaeMaterialSet(option.optionName, out LinkedSumaksaeMaterialSet set))
            return 0;

        Material roofMaterial = LoadLinkedMaterial(set.roofMaterialPath);
        Material sumaksaeMaterial = LoadLinkedMaterial(set.sumaksaeMaterialPath);
        Material ammaksaeMaterial = LoadLinkedMaterial(set.ammaksaeMaterialPath);

        int roofCount = ApplyMaterialByHints(
            roofMaterial,
            new[] { "\uAE30\uC640_\uC9C0\uBD95", "\uB9C8\uB8E8\uAE30\uC640", "\uC6A9\uB9C8\uB8E8\uC55E", "\uC6A9\uB9C8\uB8E8\uB4A4", "Mesh2196", "Mesh4407", "Mesh4409", "kiwa", "RoofTile", "Roof_Tile", "TileRoof", "SM_JWD_Roof", "SM_Roof", "SM_Castle_Roof", "MaruTile" },
            new[] { "kiwa", "RoofTile" },
            new[] { "Sumaksae", "Ammaksae", "Tile_Sumaksae", "Tile_Ammaksae", "\uC218\uB9C9\uC0C8", "\uC554\uB9C9\uC0C8" },
            true);

        int sumaksaeCount = ApplyMaterialByHints(
            sumaksaeMaterial,
            new[] { "Sumaksae", "Tile_Sumaksae", "\uC218\uB9C9\uC0C8" },
            new[] { set.baseSumaksaeMaterialName, "Tile_Sumaksae" },
            new[] { "Ammaksae", "Tile_Ammaksae", "\uC554\uB9C9\uC0C8" },
            true);

        int ammaksaeCount = ApplyMaterialByHints(
            ammaksaeMaterial,
            new[] { "Ammaksae", "Tile_Ammaksae", "\uC554\uB9C9\uC0C8" },
            new[] { "Tile_Ammaksae_m", "Tile_Ammaksae" },
            null,
            true);

        int total = roofCount + sumaksaeCount + ammaksaeCount;
        Debug.Log($"[MaterialSelect] Linked Sumaksae option '{option.optionName}' roof={roofCount}, sumaksae={sumaksaeCount}, ammaksae={ammaksaeCount}.");
        return total;
    }

    bool TryGetLinkedSumaksaeMaterialSet(string optionName, out LinkedSumaksaeMaterialSet set)
    {
        if (ContainsText(optionName, "\uC5F0\uD654"))
        {
            set = new LinkedSumaksaeMaterialSet(
                "Assets/03.Models/kiwa/kiwa_black.mat",
                "Assets/04.Materials/Materials/Roof Tiles/Tile_Sumaksae_Y 1.mat",
                "Assets/03.Models/Roof_Tiles/Ammaksae/Tile_Ammaksae_B.mat",
                "Tile_Sumaksae_Y");
            return true;
        }

        if (ContainsText(optionName, "\uB300\uC6D0\uC0AC"))
        {
            set = new LinkedSumaksaeMaterialSet(
                "Assets/03.Models/kiwa/kiwa_blue.mat",
                "Assets/04.Materials/Materials/Roof Tiles/Tile_Sumaksae_D 1.mat",
                "Assets/03.Models/Roof_Tiles/Ammaksae/Tile_Ammaksae_Blue.mat",
                "Tile_Sumaksae_D");
            return true;
        }

        if (ContainsText(optionName, "\uBCF4\uC0C1"))
        {
            set = new LinkedSumaksaeMaterialSet(
                "Assets/03.Models/kiwa/kiwa_grayish brown.mat",
                "Assets/04.Materials/Materials/Roof Tiles/Tile_Sumaksae_B 1.mat",
                "Assets/03.Models/Roof_Tiles/Ammaksae/Tile_Ammaksae_H.mat",
                "Tile_Sumaksae_B");
            return true;
        }

        set = new LinkedSumaksaeMaterialSet();
        return false;
    }

    Material LoadLinkedMaterial(string assetPath)
    {
        if (string.IsNullOrEmpty(assetPath))
            return null;

        string materialName = System.IO.Path.GetFileNameWithoutExtension(assetPath);

#if UNITY_EDITOR
        Material editorMaterial = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(assetPath);
        if (editorMaterial != null)
            return editorMaterial;
#endif

        Material resourceMaterial = Resources.Load<Material>($"LinkedSumaksaeMaterials/{materialName}");
        if (resourceMaterial != null)
            return resourceMaterial;

        Material[] loadedMaterials = Resources.FindObjectsOfTypeAll<Material>();
        foreach (Material material in loadedMaterials)
        {
            if (material == null)
                continue;

            if (string.Equals(NormalizeMaterialName(material.name), materialName, System.StringComparison.OrdinalIgnoreCase))
                return material;
        }

        Debug.LogWarning($"[MaterialSelect] Could not find linked material: {assetPath}");
        return null;
    }

    int ApplyMaterialByHints(Material material, string[] includeNameHints, string[] includeMaterialHints, string[] excludeNameHints, bool replaceAllSlotsWhenNameMatches)
    {
        if (material == null)
            return 0;

        Renderer[] renderers = FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        int changedRenderers = 0;

        foreach (Renderer renderer in renderers)
        {
            if (renderer == null)
                continue;

            string hierarchyName = BuildHierarchyName(renderer.transform);
            if (ContainsAny(hierarchyName, excludeNameHints))
                continue;

            bool nameMatched = ContainsAny(hierarchyName, includeNameHints);
            Material[] materials = renderer.sharedMaterials;
            if (materials == null || materials.Length == 0)
                continue;

            bool changed = false;
            for (int i = 0; i < materials.Length; i++)
            {
                string currentName = materials[i] != null ? NormalizeMaterialName(materials[i].name) : string.Empty;
                bool materialMatched = ContainsAny(currentName, includeMaterialHints);

                if (materialMatched || (replaceAllSlotsWhenNameMatches && nameMatched))
                {
                    if (materials[i] != material)
                    {
                        materials[i] = material;
                        changed = true;
                    }
                }
            }

            if (!changed)
                continue;

            renderer.sharedMaterials = materials;
            changedRenderers++;
        }

        return changedRenderers;
    }

    static string BuildHierarchyName(Transform transform)
    {
        if (transform == null)
            return string.Empty;

        List<string> names = new List<string>();
        Transform current = transform;
        while (current != null)
        {
            names.Add(current.name);
            current = current.parent;
        }

        return string.Join("/", names);
    }

    static string NormalizeMaterialName(string materialName)
    {
        if (string.IsNullOrEmpty(materialName))
            return string.Empty;

        return materialName
            .Replace(" (Instance)", string.Empty)
            .Replace("(Instance)", string.Empty)
            .Replace(" (Clone)", string.Empty)
            .Replace("(Clone)", string.Empty)
            .Trim();
    }

    static bool ContainsText(string source, string text)
    {
        if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(text))
            return false;

        return source.IndexOf(text, System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    static bool ContainsAny(string source, string[] texts)
    {
        if (string.IsNullOrEmpty(source) || texts == null)
            return false;

        foreach (string text in texts)
        {
            if (ContainsText(source, text))
                return true;
        }

        return false;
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
        ApplyLinkedSumaksaeMaterials(category, option);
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

    void ResetState()
    {
        currentCategoryIndex = 0;
        foreach (var c in categories) c.selectedIndex = -1;
        Selections.Clear();
    }

    void WireButtons()
    {
        if (nextButton != null)
        {
            nextButton.onClick.RemoveAllListeners();
            nextButton.onClick.AddListener(OnNextPressed);
        }

        for (int i = 0; i < thumbnailButtons.Length; i++)
        {
            int idx = i; // ?대줈? 罹≪쿂
            var btn = thumbnailButtons[i];
            if (btn == null) continue;
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(() => OnThumbnailClicked(idx));
        }
    }

    void LoadCategory(int index)
    {
        if (index < 0 || index >= categories.Length)
        {
            Debug.LogWarning($"[MaterialSelect] ?섎せ??移댄뀒怨좊━ ?몃뜳?? {index}");
            return;
        }

        currentCategoryIndex = index;
        var cat = categories[index];
        RestoreDefaultShowcase();
        ApplyShowcaseVisibilityForCurrentCategory();
        if (figmaBackgroundImage == null)
        {
            Canvas canvas = GetComponentInParent<Canvas>();
            if (canvas == null) canvas = FindAnyObjectByType<Canvas>();
            Transform bg = canvas != null ? FindChildRecursive(canvas.transform, "FigmaBackgroundImage") : null;
            if (bg != null) figmaBackgroundImage = bg.GetComponent<Image>();
        }
        if (figmaBackgroundImage != null)
        {
            Sprite bgSprite = GetFigmaBackgroundSprite(cat.categoryName);
            if (bgSprite != null) figmaBackgroundImage.sprite = bgSprite;
        }

        if (categoryRailLabels != null)
        {
            for (int i = 0; i < categoryRailLabels.Length; i++)
            {
                if (categoryRailLabels[i] == null) continue;
                if (i < categories.Length && categories[i] != null && !string.IsNullOrEmpty(categories[i].categoryName))
                    categoryRailLabels[i].text = categories[i].categoryName;
            }
        }

        // ?몃꽕??媛깆떊
        for (int i = 0; i < thumbnailImages.Length; i++)
        {
            if (thumbnailImages[i] == null || thumbnailButtons[i] == null) continue;

            bool hasOption = i < cat.options.Length
                          && cat.options[i] != null
                          && (cat.options[i].sprite != null
                              || cat.options[i].material3D != null
                              || cat.options[i].optionPrefab != null);

            if (hasOption)
            {
                bool isSumaksae = IsSumaksaeCategory(cat.categoryName);
                Sprite figmaOptionSprite = isSumaksae ? null : GetFigmaOptionSprite(cat.categoryName, cat.options[i].optionName);
                Sprite stateSprite = isSumaksae ? null : GetMaterialOptionStateSprite(cat.categoryName, cat.options[i].optionName, false);
                thumbnailImages[i].sprite = isSumaksae
                    ? GetOptionPreviewSprite(cat.options[i])
                    : stateSprite ?? figmaOptionSprite ?? GetOptionPreviewSprite(cat.options[i]);
                thumbnailImages[i].color = (isSumaksae || stateSprite != null || figmaOptionSprite != null) ? Color.white : GetOptionPreviewColor(cat.options[i]);
                thumbnailImages[i].preserveAspect = isSumaksae || stateSprite != null;
                ApplyMaterialOptionImageSize(i, false, isSumaksae || stateSprite != null);
                thumbnailButtons[i].gameObject.SetActive(true);
            }
            else
            {
                thumbnailButtons[i].gameObject.SetActive(false);
            }

            if (selectionMarkers != null && i < selectionMarkers.Length && selectionMarkers[i] != null)
                selectionMarkers[i].SetActive(false);

            if (optionNameLabels != null && i < optionNameLabels.Length && optionNameLabels[i] != null)
            {
                bool hasOptionName = i < cat.options.Length
                                  && cat.options[i] != null
                                  && !string.IsNullOrEmpty(cat.options[i].optionName);
                optionNameLabels[i].text = hasOptionName ? cat.options[i].optionName : "";
                if (hasOptionName) ApplyOptionLabelSprite(i, cat.categoryName, cat.options[i].optionName, false);
            }
        }

        // ?꾨━酉? 泥??듭뀡?쇰줈 珥덇린??
        if (cat.options.Length > 0 && cat.options[0] != null && cat.options[0].sprite != null)
        {
            if (previewImage != null) previewImage.sprite = cat.options[0].sprite;
        }

        // ?쇰꺼
        if (categoryTitleLabel != null) categoryTitleLabel.text = $"원하는 {cat.categoryName}를 선택하세요.";
        if (selectedNameLabel != null) selectedNameLabel.text = "";
        if (selectedEnglishLabel != null) selectedEnglishLabel.text = "";
        UpdateTagPills(cat, GetFirstValidOption(cat));

        // ?ㅼ쓬 踰꾪듉? ?좏깮 ?꾧퉴吏?鍮꾪솢??
        if (nextButton != null) nextButton.interactable = false;

        UpdateDots();

        if (previewFirstOptionOnCategoryLoad)
            PreviewFirstValidOption(cat);
    }

    void OnThumbnailClicked(int thumbnailIndex)
    {
        var cat = categories[currentCategoryIndex];
        if (thumbnailIndex < 0 || thumbnailIndex >= cat.options.Length) return;
        if (cat.options[thumbnailIndex] == null) return;
        if (cat.options[thumbnailIndex].sprite == null
            && cat.options[thumbnailIndex].material3D == null
            && cat.options[thumbnailIndex].optionPrefab == null) return;

        cat.selectedIndex = thumbnailIndex;
        if (previewImage != null) previewImage.sprite = cat.options[thumbnailIndex].sprite;

        // 3D 모델 머티리얼 swap
        ApplyMaterialToShowcase(cat.options[thumbnailIndex]);
        ApplyMaterialToActualTargetsOnPreview(cat, cat.options[thumbnailIndex]);

        bool showSelectionMarker = !IsSumaksaeCategory(cat.categoryName);
        for (int i = 0; i < selectionMarkers.Length; i++)
        {
            if (selectionMarkers[i] != null)
                selectionMarkers[i].SetActive(showSelectionMarker && i == thumbnailIndex);
        }
        ApplyMaterialOptionSelectionSprites(cat, thumbnailIndex);

        if (selectedNameLabel != null)
            selectedNameLabel.text = cat.options[thumbnailIndex].optionName;
        if (selectedEnglishLabel != null)
            selectedEnglishLabel.text = GetEnglishSubtitle(cat.options[thumbnailIndex].optionName);
        UpdateTagPills(cat, cat.options[thumbnailIndex]);

        if (nextButton != null) nextButton.interactable = true;

        PlaySelectSound(); // 옵션을 핀치로 선택한 순간
    }

    void PreviewFirstValidOption(MaterialCategory category)
    {
        if (category == null || category.options == null) return;

        MaterialOption firstValid = GetFirstValidOption(category);
        if (firstValid != null)
        {
            ShowOptionOnShowcase(firstValid);
            if (selectedNameLabel != null)
                selectedNameLabel.text = firstValid.optionName;
            if (selectedEnglishLabel != null)
                selectedEnglishLabel.text = GetEnglishSubtitle(firstValid.optionName);
            UpdateTagPills(category, firstValid);
            return;
        }

        RestoreDefaultShowcase();
        UpdateTagPills(category, null);
    }

    MaterialOption GetFirstValidOption(MaterialCategory category)
    {
        if (category == null || category.options == null) return null;

        for (int i = 0; i < category.options.Length; i++)
        {
            MaterialOption option = category.options[i];
            if (option == null) continue;
            if (option.material3D == null && option.optionPrefab == null && option.sprite == null) continue;
            return option;
        }

        return null;
    }

    // public: 버튼 onClick(인스펙터/영속 리스너)에서 직접 연결 가능하게.
    // (목재/수막새처럼 페이즈별 '다음' 버튼이 따로일 때, 각 버튼 onClick → 이 메서드로 연결)
    public void OnNextPressed()
    {
        var cat = categories[currentCategoryIndex];
        if (cat.selectedIndex < 0)
        {
            Debug.Log("[MaterialSelect] OnNextPressed 무시 — 아직 옵션 미선택(selectedIndex<0)");
            return;
        }

        // 최종 확정음은 NextButton에 붙인 ButtonClickSound가 담당(중복 방지).
        Selections[cat.categoryName] = cat.options[cat.selectedIndex];
        ApplyMaterialToActualTargets(cat, cat.options[cat.selectedIndex]);
        Debug.Log($"[MaterialSelect] {cat.categoryName} ?좏깮: {cat.options[cat.selectedIndex].optionName}");

        // 필터 모드: 한 카테고리만 처리하고 즉시 다음 페이즈로
        if (!string.IsNullOrEmpty(singleCategoryFilter))
        {
            Debug.Log($"[MaterialSelect] 필터 모드 '{singleCategoryFilter}' 완료 → AdvancePhase");
            onAllSelectionsComplete?.Invoke();
            if (ScenarioManager.Instance != null)
                ScenarioManager.Instance.AdvancePhase();
            return;
        }

        int nextIndex = currentCategoryIndex + 1;

        if (nextIndex >= categories.Length)
        {
            // 紐⑤뱺 移댄뀒怨좊━ ?꾨즺
            Debug.Log("[MaterialSelect] 紐⑤뱺 遺?먯옱 ?좏깮 ?꾨즺");
            onAllSelectionsComplete?.Invoke();

            if (ScenarioManager.Instance != null)
                ScenarioManager.Instance.AdvancePhase();
            return;
        }

        LoadCategory(nextIndex);
    }

    void PlaySelectSound()
    {
        if (selectClip != null && selectAudioSource != null)
            selectAudioSource.PlayOneShot(selectClip, selectVolume);
    }

    void UpdateDots()
    {
        if (categoryDots == null) return;
        for (int i = 0; i < categoryDots.Length; i++)
        {
            if (categoryDots[i] == null) continue;
            string categoryName = i < categories.Length && categories[i] != null ? categories[i].categoryName : "";
            Sprite stateSprite = GetCategoryStateSprite(categoryName, i == currentCategoryIndex);
            if (stateSprite != null)
            {
                categoryDots[i].sprite = stateSprite;
                categoryDots[i].color = Color.white;
                categoryDots[i].preserveAspect = true;
                ApplyCategoryDotSize(categoryDots[i], i == currentCategoryIndex);
            }
            else
            {
                categoryDots[i].color = (i == currentCategoryIndex) ? dotActive : dotInactive;
            }
        }
    }

    void ApplyMaterialOptionSelectionSprites(MaterialCategory cat, int selectedIndex)
    {
        if (cat == null || thumbnailImages == null) return;

        for (int i = 0; i < thumbnailImages.Length; i++)
        {
            if (thumbnailImages[i] == null) continue;
            if (cat.options == null || i >= cat.options.Length || cat.options[i] == null) continue;

            bool selected = i == selectedIndex;
            bool isSumaksae = IsSumaksaeCategory(cat.categoryName);
            Sprite sprite = isSumaksae
                ? GetOptionPreviewSprite(cat.options[i])
                : GetMaterialOptionStateSprite(cat.categoryName, cat.options[i].optionName, selected);
            ApplyOptionLabelSprite(i, cat.categoryName, cat.options[i].optionName, isSumaksae ? false : selected);
            if (sprite == null) continue;

            thumbnailImages[i].sprite = sprite;
            thumbnailImages[i].color = Color.white;
            thumbnailImages[i].preserveAspect = true;
            ApplyMaterialOptionImageSize(i, selected, true);
        }
    }

    void ApplyMaterialOptionImageSize(int index, bool selected, bool usesStateSprite)
    {
        if (!usesStateSprite || thumbnailImages == null || index < 0 || index >= thumbnailImages.Length) return;
        if (thumbnailImages[index] == null) return;

        RectTransform rt = thumbnailImages[index].rectTransform;
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = selected ? new Vector2(118f, 118f) : new Vector2(78f, 78f);

        Transform swatch = thumbnailImages[index].transform.parent;
        if (swatch != null)
        {
            RectTransform swatchRT = swatch.GetComponent<RectTransform>();
            if (swatchRT != null)
                swatchRT.sizeDelta = selected ? new Vector2(118f, 118f) : new Vector2(78f, 78f);

            Mask mask = swatch.GetComponent<Mask>();
            if (mask != null) mask.enabled = false;

            Outline outline = swatch.GetComponent<Outline>();
            if (outline != null) outline.enabled = false;

            Image swatchImage = swatch.GetComponent<Image>();
            if (swatchImage != null)
                swatchImage.color = new Color(1f, 1f, 1f, 0f);
        }
    }

    void ApplyWoodOptionLineSprites()
    {
        Sprite lineSprite = LoadFigmaSprite("wood_option_line");
        if (lineSprite == null) return;

        Transform optionsRail = FindChildRecursive(transform, "OptionRail_Right");
        if (optionsRail == null)
        {
            Canvas canvas = GetComponentInParent<Canvas>();
            if (canvas != null)
                optionsRail = FindChildRecursive(canvas.transform, "OptionRail_Right");
        }
        if (optionsRail == null) return;

        for (int i = 1; i <= 2; i++)
        {
            Transform stem = FindChildRecursive(optionsRail, $"OptionStem_{i}");
            if (stem == null) continue;

            Image image = stem.GetComponent<Image>();
            if (image == null) continue;

            image.sprite = lineSprite;
            image.color = Color.white;
            image.preserveAspect = false;

            RectTransform rt = stem.GetComponent<RectTransform>();
            if (rt != null)
                rt.sizeDelta = new Vector2(2f, 104f);
        }
    }

    void ApplyCategoryIconSprites()
    {
        Transform categoryRail = FindChildRecursive(transform, "CategoryRail_Left");
        if (categoryRail == null)
        {
            Canvas canvas = GetComponentInParent<Canvas>();
            if (canvas != null)
                categoryRail = FindChildRecursive(canvas.transform, "CategoryRail_Left");
        }
        if (categoryRail == null) return;

        Transform oldBadge = FindChildRecursive(categoryRail, "CategoryBadge_Wood");
        if (oldBadge != null) oldBadge.gameObject.SetActive(false);

        ApplyCategoryLineSprites(categoryRail);

        for (int i = 0; i < categoryDots.Length; i++)
        {
            if (categoryDots[i] == null) continue;

            Transform label = FindChildRecursive(categoryRail, $"CategoryLabel_{i + 1}");
            if (label != null) label.gameObject.SetActive(true);

            categoryDots[i].gameObject.SetActive(true);
            ApplyCategoryDotSize(categoryDots[i], i == currentCategoryIndex);
        }

        UpdateDots();
    }

    void ApplyCategoryDotSize(Image dot, bool active)
    {
        if (dot == null) return;

        RectTransform rt = dot.rectTransform;
        rt.sizeDelta = active ? new Vector2(79f, 79f) : new Vector2(66f, 66f);
    }

    void ApplyCategoryLineSprites(Transform categoryRail)
    {
        if (categoryRail == null) return;

        Sprite lineSprite = LoadFigmaSprite("category_line");
        if (lineSprite == null) return;

        for (int i = 1; i <= 2; i++)
        {
            Transform line = FindChildRecursive(categoryRail, $"CategoryLine_{i}");
            if (line == null) continue;

            Image image = line.GetComponent<Image>();
            if (image == null) continue;

            image.sprite = lineSprite;
            image.color = Color.white;
            image.preserveAspect = false;
        }
    }

    private static Color GetOptionPreviewColor(MaterialOption option)
    {
        if (option == null || option.material3D == null) return Color.white;

        Material material = option.material3D;
        if (GetMaterialTexture(material) != null) return Color.white;
        if (material.HasProperty("_BaseColor")) return material.GetColor("_BaseColor");
        if (material.HasProperty("_Color")) return material.GetColor("_Color");
        return Color.white;
    }

    private static Sprite GetOptionPreviewSprite(MaterialOption option)
    {
        if (option == null) return CreateCircleSprite(96, Color.white);
        if (option.sprite != null) return option.sprite;

        Texture2D texture = GetMaterialTexture(option.material3D);
        if (texture == null) return CreateCircleSprite(96, Color.white);

        if (TexturePreviewSprites.TryGetValue(texture, out Sprite cached) && cached != null)
            return cached;

        Sprite sprite = Sprite.Create(
            texture,
            new Rect(0, 0, texture.width, texture.height),
            new Vector2(0.5f, 0.5f),
            100f
        );
        TexturePreviewSprites[texture] = sprite;
        return sprite;
    }

    private static bool IsSumaksaeCategory(string categoryName)
    {
        return !string.IsNullOrEmpty(categoryName) && categoryName.Contains("수막새");
    }

    private static Sprite GetFigmaBackgroundSprite(string categoryName)
    {
        if (string.IsNullOrEmpty(categoryName)) return LoadFigmaSprite("bg_wood");
        if (categoryName.Contains("수막새")) return LoadFigmaSprite("bg_sumaksae");
        return LoadFigmaSprite("bg_wood");
    }

    private static Sprite GetFigmaOptionSprite(string categoryName, string optionName)
    {
        if (string.IsNullOrEmpty(optionName)) return null;

        if (!string.IsNullOrEmpty(categoryName) && categoryName.Contains("수막새"))
        {
            if (optionName.Contains("연화")) return LoadFigmaSprite("sumaksae_yeonhwa");
            if (optionName.Contains("보상")) return LoadFigmaSprite("sumaksae_bosanghwa");
            if (optionName.Contains("대원사")) return LoadFigmaSprite("sumaksae_daewonsa");
        }

        if (optionName.Contains("밤")) return LoadFigmaSprite("wood_chestnut");
        if (optionName.Contains("느티")) return LoadFigmaSprite("wood_zelkova");
        if (optionName.Contains("소나")) return LoadFigmaSprite("wood_pine");

        return null;
    }

    private static Sprite GetCategoryStateSprite(string categoryName, bool active)
    {
        if (string.IsNullOrEmpty(categoryName)) return null;

        string suffix = active ? "active" : "inactive";
        if (categoryName.Contains("목재")) return LoadFigmaSprite($"category_wood_{suffix}");
        if (categoryName.Contains("수막새") || categoryName.Contains("문양")) return LoadFigmaSprite($"category_sumaksae_{suffix}");

        return null;
    }

    private static Sprite GetMaterialOptionStateSprite(string categoryName, string optionName, bool selected)
    {
        if (string.IsNullOrEmpty(optionName)) return null;

        string suffix = selected ? "selected" : "idle";

        if (optionName.Contains("느티")) return LoadFigmaSprite($"wood_zelkova_{suffix}");
        if (optionName.Contains("밤")) return LoadFigmaSprite($"wood_chestnut_{suffix}");
        if (optionName.Contains("소나")) return LoadFigmaSprite($"wood_pine_{suffix}");

        if (optionName.Contains("연화")) return LoadFigmaSprite($"sumaksae_yeonhwa_{suffix}");
        if (optionName.Contains("보상")) return LoadFigmaSprite($"sumaksae_bosanghwa_{suffix}");
        if (optionName.Contains("대원사")) return LoadFigmaSprite($"sumaksae_daewonsa_{suffix}");

        return null;
    }

    /// <summary>옵션 라벨(텍스트 대신 표시할 PNG) sprite. 수막새 카테고리만 PNG 사용, 나머지는 null(= Text 그대로).</summary>
    private static Sprite GetMaterialOptionLabelSprite(string categoryName, string optionName, bool selected)
    {
        if (string.IsNullOrEmpty(optionName)) return null;
        string suffix = selected ? "selected" : "idle";
        if (optionName.Contains("느티")) return LoadFigmaSprite($"wood_zelkova_label_{suffix}");
        if (optionName.Contains("밤")) return LoadFigmaSprite($"wood_chestnut_label_{suffix}");
        if (optionName.Contains("소나")) return LoadFigmaSprite($"wood_pine_label_{suffix}");
        if (optionName.Contains("연화")) return LoadFigmaSprite($"sumaksae_yeonhwa_label_{suffix}");
        if (optionName.Contains("보상")) return LoadFigmaSprite($"sumaksae_bosanghwa_label_{suffix}");
        if (optionName.Contains("대원사")) return LoadFigmaSprite($"sumaksae_daewonsa_label_{suffix}");
        return null;
    }

    /// <summary>OptionLabel_X 의 자식 'LabelImage'를 통해 PNG로 라벨 표시. sprite가 null이면 Text 활성 유지.</summary>
    void ApplyOptionLabelSprite(int index, string categoryName, string optionName, bool selected)
    {
        if (optionNameLabels == null || index >= optionNameLabels.Length || optionNameLabels[index] == null) return;
        var labelText = optionNameLabels[index];
        var t = labelText.transform;
        var imgT = t.Find("LabelImage");
        if (imgT == null) return; // 자식 없으면 Text만
        var labelImage = imgT.GetComponent<UnityEngine.UI.Image>();
        if (labelImage == null) return;

        Sprite s = GetMaterialOptionLabelSprite(categoryName, optionName, selected);
        if (s != null)
        {
            labelImage.sprite = s;
            labelImage.enabled = true;
            labelImage.preserveAspect = true;
            // 부모 OptionLabel 영역에 stretch + preserveAspect로 비율 유지하며 fit
            var rt = labelImage.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            // 목재 라벨만 축소(수막새는 1.0). 박스에 fit된 결과를 중심 기준 스케일.
            bool isWood = !string.IsNullOrEmpty(categoryName) && categoryName.Contains("목재");
            float scale = isWood ? woodOptionLabelScale : 1f;
            rt.localScale = new Vector3(scale, scale, 1f);
            labelText.enabled = false;
        }
        else
        {
            labelImage.enabled = false;
            labelText.enabled = true;
        }
    }

    private static Sprite LoadFigmaSprite(string resourceName)
    {
        if (string.IsNullOrEmpty(resourceName)) return null;

        string path = $"MaterialSelectFigma/{resourceName}";
        Texture2D texture = Resources.Load<Texture2D>(path);
        if (texture == null) return null;

        if (TexturePreviewSprites.TryGetValue(texture, out Sprite cached) && cached != null)
            return cached;

        Sprite sprite = Sprite.Create(
            texture,
            new Rect(0, 0, texture.width, texture.height),
            new Vector2(0.5f, 0.5f),
            100f
        );
        TexturePreviewSprites[texture] = sprite;
        return sprite;
    }


    private static Texture2D GetMaterialTexture(Material material)
    {
        if (material == null) return null;

        Texture texture = null;
        if (material.HasProperty("_BaseMap")) texture = material.GetTexture("_BaseMap");
        if (texture == null && material.HasProperty("_MainTex")) texture = material.GetTexture("_MainTex");
        if (texture == null && material.mainTexture != null) texture = material.mainTexture;

        return texture as Texture2D;
    }

    // ─────────────────────────────────────────────────
    // Editor — UI 자동 생성기
    // ─────────────────────────────────────────────────

    /// <summary>
    /// 우클릭 → "Build Default UI"로 호출. 이 컨트롤러가 부착된 GameObject 부모에
    /// Screen-Space Canvas와 미니멀 UI 전체를 생성하고, 컨트롤러 필드들을 자동 연결.
    /// </summary>
    [ContextMenu("Build Default UI")]
    public void BuildDefaultUI()
    {
        // 1. Canvas 확보
        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null) canvas = FindAnyObjectByType<Canvas>();
        if (canvas == null)
        {
            var canvasGO = new GameObject("Canvas",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster));
            canvas = canvasGO.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGO.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
        }

        // 2. 루트 패널
        var root = CreateUI("MaterialSelect_UI", canvas.transform, new Color(0.96f, 0.94f, 0.88f, 0f), stretchToParent: true);

        // 3. 타이틀
        var titleGO = CreateText(root.transform, "Title", "재료를 골라주세요", 56, FontStyle.Bold);
        AnchorTop(titleGO.GetComponent<RectTransform>(), 80, 600, 100);

        // 4. 카테고리 dot (좌측)
        var dotsParent = CreateUI("CategoryDots", root.transform, Color.clear);
        var dotsRT = dotsParent.GetComponent<RectTransform>();
        dotsRT.anchorMin = new Vector2(0f, 1f);
        dotsRT.anchorMax = new Vector2(0f, 1f);
        dotsRT.pivot = new Vector2(0f, 1f);
        dotsRT.anchoredPosition = new Vector2(80, -100);
        dotsRT.sizeDelta = new Vector2(40, 200);

        var hLayout = dotsParent.AddComponent<VerticalLayoutGroup>();
        hLayout.spacing = 20;
        hLayout.childForceExpandHeight = false;
        hLayout.childForceExpandWidth = false;

        Image[] dots = new Image[3];
        for (int i = 0; i < 3; i++)
        {
            var dot = CreateUI($"Dot{i + 1}", dotsParent.transform, dotInactive);
            var dotRT = dot.GetComponent<RectTransform>();
            dotRT.sizeDelta = new Vector2(20, 20);
            dots[i] = dot.GetComponent<Image>();
        }
        categoryDots = dots;

        // 5. 좌측 카테고리 라벨
        var catLabelGO = CreateText(root.transform, "CategoryTitleLabel", "수막새 문양", 32, FontStyle.Normal);
        var catLabelRT = catLabelGO.GetComponent<RectTransform>();
        catLabelRT.anchorMin = new Vector2(0f, 1f);
        catLabelRT.anchorMax = new Vector2(0f, 1f);
        catLabelRT.pivot = new Vector2(0f, 1f);
        catLabelRT.anchoredPosition = new Vector2(140, -100);
        catLabelRT.sizeDelta = new Vector2(300, 60);
        categoryTitleLabel = catLabelGO.GetComponent<Text>();

        // 6. 우측 썸네일 패널
        var thumbsParent = CreateUI("ThumbnailPanel", root.transform, new Color(1f, 1f, 1f, 0.05f));
        var thumbsRT = thumbsParent.GetComponent<RectTransform>();
        thumbsRT.anchorMin = new Vector2(1f, 0.5f);
        thumbsRT.anchorMax = new Vector2(1f, 0.5f);
        thumbsRT.pivot = new Vector2(1f, 0.5f);
        thumbsRT.anchoredPosition = new Vector2(-80, 0);
        thumbsRT.sizeDelta = new Vector2(180, 600);

        var thumbsLayout = thumbsParent.AddComponent<VerticalLayoutGroup>();
        thumbsLayout.spacing = 30;
        thumbsLayout.padding = new RectOffset(20, 20, 20, 20);
        thumbsLayout.childForceExpandHeight = false;
        thumbsLayout.childForceExpandWidth = false;
        thumbsLayout.childAlignment = TextAnchor.MiddleCenter;

        Button[] btns = new Button[3];
        Image[] imgs = new Image[3];
        GameObject[] markers = new GameObject[3];

        for (int i = 0; i < 3; i++)
        {
            // 버튼 = Image + Button + 자식 SelectionMarker
            var btnGO = CreateUI($"Thumb{i + 1}", thumbsParent.transform, Color.white);
            var btnRT = btnGO.GetComponent<RectTransform>();
            btnRT.sizeDelta = new Vector2(140, 140);

            var btnImg = btnGO.GetComponent<Image>();
            btnImg.color = new Color(0.85f, 0.82f, 0.75f, 1f);
            var btn = btnGO.AddComponent<Button>();
            btn.targetGraphic = btnImg;

            // SelectionMarker (테두리 표시)
            var marker = CreateUI($"SelectionMarker{i + 1}", btnGO.transform, Color.clear);
            var markerRT = marker.GetComponent<RectTransform>();
            markerRT.anchorMin = Vector2.zero;
            markerRT.anchorMax = Vector2.one;
            markerRT.offsetMin = new Vector2(-6, -6);
            markerRT.offsetMax = new Vector2(6, 6);
            var markerImg = marker.GetComponent<Image>();
            markerImg.color = new Color(1f, 0.85f, 0.2f, 1f);   // 골드 외곽
            // 단색 사각형이면 충분; 더 디테일하면 나중에 outline 시킴
            marker.SetActive(false);

            btns[i] = btn;
            imgs[i] = btnImg;
            markers[i] = marker;
        }
        thumbnailButtons = btns;
        thumbnailImages = imgs;
        selectionMarkers = markers;

        // 7. 좌측 큰 PreviewImage (선택 시 미리보기)
        var prevGO = CreateUI("PreviewImage", root.transform, new Color(1f, 1f, 1f, 0.1f));
        var prevRT = prevGO.GetComponent<RectTransform>();
        prevRT.anchorMin = new Vector2(0f, 0.5f);
        prevRT.anchorMax = new Vector2(0f, 0.5f);
        prevRT.pivot = new Vector2(0f, 0.5f);
        prevRT.anchoredPosition = new Vector2(80, -50);
        prevRT.sizeDelta = new Vector2(280, 280);
        previewImage = prevGO.GetComponent<Image>();

        // 8. 선택된 옵션 이름 라벨
        var nameGO = CreateText(root.transform, "SelectedNameLabel", "", 28, FontStyle.Italic);
        var nameRT = nameGO.GetComponent<RectTransform>();
        nameRT.anchorMin = new Vector2(0.5f, 0f);
        nameRT.anchorMax = new Vector2(0.5f, 0f);
        nameRT.pivot = new Vector2(0.5f, 0f);
        nameRT.anchoredPosition = new Vector2(0, 180);
        nameRT.sizeDelta = new Vector2(600, 50);
        selectedNameLabel = nameGO.GetComponent<Text>();

        // 9. 다음 버튼
        var nextGO = CreateUI("NextButton", root.transform, new Color(0.1f, 0.1f, 0.12f, 1f));
        var nextRT = nextGO.GetComponent<RectTransform>();
        nextRT.anchorMin = new Vector2(0.5f, 0f);
        nextRT.anchorMax = new Vector2(0.5f, 0f);
        nextRT.pivot = new Vector2(0.5f, 0f);
        nextRT.anchoredPosition = new Vector2(0, 100);
        nextRT.sizeDelta = new Vector2(220, 64);

        var nextImg = nextGO.GetComponent<Image>();
        var nextBtn = nextGO.AddComponent<Button>();
        nextBtn.targetGraphic = nextImg;
        var nextTextGO = CreateText(nextGO.transform, "Text", "다음", 26, FontStyle.Bold);
        var nextTextRT = nextTextGO.GetComponent<RectTransform>();
        nextTextRT.anchorMin = Vector2.zero;
        nextTextRT.anchorMax = Vector2.one;
        nextTextRT.offsetMin = Vector2.zero;
        nextTextRT.offsetMax = Vector2.zero;
        nextTextGO.GetComponent<Text>().color = Color.white;
        nextTextGO.GetComponent<Text>().alignment = TextAnchor.MiddleCenter;
        nextButton = nextBtn;

        Debug.Log("[MaterialSelect] Build Default UI 완료. Inspector에서 옵션·머티리얼·3D 모델 연결하세요.");

#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
#endif
    }

    /// <summary>
    /// Builds a reference-style material picker:
    /// center is left open for the 3D showcase camera, with category nodes on
    /// the left and selectable option nodes on the right. A LeapUIPinchSelector
    /// is added to the Canvas so pinch gestures can click the UI buttons.
    /// </summary>
    [ContextMenu("Build Reference UI (Camera + Leap Pinch)")]
    public void BuildReferenceUI()
    {
        referenceTextColor = Color.black;
        referenceMutedTextColor = new Color(0f, 0f, 0f, 0.5f);
        referencePanelColor = new Color(1f, 1f, 1f, 0f);
        referenceLineColor = new Color(0f, 0f, 0f, 0.35f);
        referenceGoldColor = Color.black;
        dimBackdropColor = new Color(1f, 1f, 1f, 0.62f);

        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null) canvas = FindAnyObjectByType<Canvas>();
        if (canvas == null)
        {
            var canvasGO = new GameObject("MaterialSelect_Canvas",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster));
            canvas = canvasGO.GetComponent<Canvas>();
        }

        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = Camera.main;
        canvas.planeDistance = 1f;
        ConfigureReferenceCameraBackground(canvas.worldCamera);

        var scaler = canvas.GetComponent<CanvasScaler>();
        if (scaler == null) scaler = canvas.gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        if (canvas.GetComponent<GraphicRaycaster>() == null)
            canvas.gameObject.AddComponent<GraphicRaycaster>();

        Transform oldRoot = canvas.transform.Find("MaterialSelect_ReferenceUI");
        if (oldRoot != null)
        {
            if (Application.isPlaying) Destroy(oldRoot.gameObject);
            else DestroyImmediate(oldRoot.gameObject);
        }

        var root = CreateUI("MaterialSelect_ReferenceUI", canvas.transform, new Color(1f, 1f, 1f, 0f), stretchToParent: true);
        root.GetComponent<Image>().raycastTarget = false;

        var figmaBg = CreateUI("FigmaBackgroundImage", root.transform, Color.white, stretchToParent: true);
        figmaBg.transform.SetAsFirstSibling();
        figmaBackgroundImage = figmaBg.GetComponent<Image>();
        figmaBackgroundImage.sprite = LoadFigmaSprite("bg_wood");
        figmaBackgroundImage.type = Image.Type.Simple;
        figmaBackgroundImage.preserveAspect = false;
        figmaBackgroundImage.color = new Color(1f, 1f, 1f, 0.3f);
        figmaBackgroundImage.raycastTarget = false;

        GameObject backdrop = null;
        if (buildDimBackdrop)
        {
            backdrop = CreateUI("ReferenceDimBackdrop", root.transform, dimBackdropColor, stretchToParent: true);
            backdrop.transform.SetSiblingIndex(1);
            backdrop.GetComponent<Image>().raycastTarget = false;
        }

        var frame = CreateUI("ReferenceFrame", root.transform, new Color(1f, 1f, 1f, 0.18f), stretchToParent: true);
        if (backdrop != null) backdrop.transform.SetSiblingIndex(1);
        frame.GetComponent<Image>().raycastTarget = false;
        var frameOutline = frame.AddComponent<Outline>();
        frameOutline.effectColor = new Color(1f, 1f, 1f, 0.08f);
        frameOutline.effectDistance = new Vector2(1f, -1f);

        var titleGO = CreateText(root.transform, "Title", "원하는 목재를 선택하세요.", 42, FontStyle.Normal);
        var title = titleGO.GetComponent<Text>();
        title.color = referenceTextColor;
        AnchorTop(titleGO.GetComponent<RectTransform>(), 72, 720, 64);
        categoryTitleLabel = title;

        var hintGO = CreateText(root.transform, "SelectedEnglishLabel", "", 20, FontStyle.Normal);
        var hintRT = hintGO.GetComponent<RectTransform>();
        hintRT.anchorMin = new Vector2(0.5f, 1f);
        hintRT.anchorMax = new Vector2(0.5f, 1f);
        hintRT.pivot = new Vector2(0.5f, 1f);
        hintRT.anchoredPosition = new Vector2(0, -220);
        hintRT.sizeDelta = new Vector2(520, 40);
        hintGO.GetComponent<Text>().color = referenceMutedTextColor;
        selectedEnglishLabel = hintGO.GetComponent<Text>();

        var categoryRail = CreateUI("CategoryRail_Left", root.transform, Color.clear);
        var categoryRT = categoryRail.GetComponent<RectTransform>();
        categoryRT.anchorMin = new Vector2(0f, 0.5f);
        categoryRT.anchorMax = new Vector2(0f, 0.5f);
        categoryRT.pivot = new Vector2(0f, 0.5f);
        categoryRT.anchoredPosition = new Vector2(180, 8);
        categoryRT.sizeDelta = new Vector2(270, 440);

        Image[] dots = new Image[3];
        Text[] categoryLabels = new Text[3];
        string[] categoryFallbacks = { "목재", "문양", "창호" };
        for (int i = 0; i < 3; i++)
        {
            float y = 146f - i * 146f;
            var labelGO = CreateText(categoryRail.transform, $"CategoryLabel_{i + 1}", categoryFallbacks[i], 22, FontStyle.Bold);
            var labelRT = labelGO.GetComponent<RectTransform>();
            labelRT.anchorMin = new Vector2(0f, 0.5f);
            labelRT.anchorMax = new Vector2(0f, 0.5f);
            labelRT.pivot = new Vector2(0f, 0.5f);
            labelRT.anchoredPosition = new Vector2(-12, y);
            labelRT.sizeDelta = new Vector2(92, 48);
            labelGO.GetComponent<Text>().alignment = TextAnchor.MiddleRight;
            labelGO.GetComponent<Text>().color = referenceTextColor;
            categoryLabels[i] = labelGO.GetComponent<Text>();

            var dotGO = CreateUI($"CategoryDot_{i + 1}", categoryRail.transform, new Color(0.04f, 0.06f, 0.065f, 0.88f));
            var dotRT = dotGO.GetComponent<RectTransform>();
            dotRT.anchorMin = new Vector2(0f, 0.5f);
            dotRT.anchorMax = new Vector2(0f, 0.5f);
            dotRT.pivot = new Vector2(0.5f, 0.5f);
            dotRT.anchoredPosition = new Vector2(120, y);
            dotRT.sizeDelta = new Vector2(i == 1 ? 70 : 58, i == 1 ? 70 : 58);
            dots[i] = dotGO.GetComponent<Image>();
            dots[i].sprite = CreateCircleSprite(64, Color.white);
            var dotOutline = dotGO.AddComponent<Outline>();
            dotOutline.effectColor = new Color(0f, 0f, 0f, 0.22f);
            dotOutline.effectDistance = new Vector2(1f, -1f);

            var lineGO = CreateUI($"CategoryLine_{i + 1}", categoryRail.transform, referenceLineColor);
            var lineRT = lineGO.GetComponent<RectTransform>();
            lineRT.anchorMin = new Vector2(0f, 0.5f);
            lineRT.anchorMax = new Vector2(0f, 0.5f);
            lineRT.pivot = new Vector2(0.5f, 0.5f);
            lineRT.anchoredPosition = new Vector2(120, y - 62f);
            lineRT.sizeDelta = new Vector2(2, 86);
            if (i == 2) lineGO.SetActive(false);
        }
        categoryDots = dots;
        categoryRailLabels = categoryLabels;

        var optionsRail = CreateUI("OptionRail_Right", root.transform, Color.clear);
        var optionsRT = optionsRail.GetComponent<RectTransform>();
        optionsRT.anchorMin = new Vector2(1f, 0.5f);
        optionsRT.anchorMax = new Vector2(1f, 0.5f);
        optionsRT.pivot = new Vector2(1f, 0.5f);
        optionsRT.anchoredPosition = new Vector2(-170, 0);
        optionsRT.sizeDelta = new Vector2(360, 520);

        var optionsPanel = CreateUI("OptionPanel_Backdrop", optionsRail.transform, referencePanelColor);
        var optionsPanelRT = optionsPanel.GetComponent<RectTransform>();
        optionsPanelRT.anchorMin = new Vector2(0f, 0f);
        optionsPanelRT.anchorMax = new Vector2(1f, 1f);
        optionsPanelRT.offsetMin = new Vector2(0f, -16f);
        optionsPanelRT.offsetMax = new Vector2(0f, 16f);
        optionsPanel.transform.SetAsFirstSibling();
        optionsPanel.GetComponent<Image>().raycastTarget = false;
        optionsPanel.SetActive(false);

        var panelTitle = CreateText(optionsRail.transform, "OptionPanelTitle", "재료 선택", 21, FontStyle.Bold);
        var panelTitleRT = panelTitle.GetComponent<RectTransform>();
        panelTitleRT.anchorMin = new Vector2(0f, 1f);
        panelTitleRT.anchorMax = new Vector2(0f, 1f);
        panelTitleRT.pivot = new Vector2(0f, 1f);
        panelTitleRT.anchoredPosition = new Vector2(34, -24);
        panelTitleRT.sizeDelta = new Vector2(220, 44);
        panelTitle.GetComponent<Text>().alignment = TextAnchor.MiddleLeft;
        panelTitle.GetComponent<Text>().color = Color.clear;

        Button[] btns = new Button[3];
        Image[] imgs = new Image[3];
        GameObject[] markers = new GameObject[3];
        Text[] optionLabels = new Text[3];

        for (int i = 0; i < 3; i++)
        {
            float y = 160f - i * 160f;

            var lineGO = CreateUI($"OptionStem_{i + 1}", optionsRail.transform, new Color(0f, 0f, 0f, 0.28f));
            var lineRT = lineGO.GetComponent<RectTransform>();
            lineRT.anchorMin = new Vector2(1f, 0.5f);
            lineRT.anchorMax = new Vector2(1f, 0.5f);
            lineRT.pivot = new Vector2(0.5f, 0.5f);
            lineRT.anchoredPosition = new Vector2(-168, y - 78f);
            lineRT.sizeDelta = new Vector2(2, 104);
            if (i == 2) lineGO.SetActive(false);
            else
            {
                Sprite lineSprite = LoadFigmaSprite("wood_option_line");
                if (lineSprite != null)
                {
                    Image lineImage = lineGO.GetComponent<Image>();
                    lineImage.sprite = lineSprite;
                    lineImage.color = Color.white;
                    lineImage.preserveAspect = false;
                }
            }

            var btnGO = CreateUI($"OptionNode_{i + 1}", optionsRail.transform, new Color(1f, 1f, 1f, 0f));
            var btnRT = btnGO.GetComponent<RectTransform>();
            btnRT.anchorMin = new Vector2(1f, 0.5f);
            btnRT.anchorMax = new Vector2(1f, 0.5f);
            btnRT.pivot = new Vector2(0.5f, 0.5f);
            btnRT.anchoredPosition = new Vector2(-150, y);
            btnRT.sizeDelta = new Vector2(300, 118);

            var cardImg = btnGO.GetComponent<Image>();
            cardImg.color = new Color(1f, 1f, 1f, 0f);
            cardImg.sprite = CreateRoundedRectSprite(48, 16, Color.white);
            cardImg.type = Image.Type.Sliced;
            var cardOutline = btnGO.AddComponent<Outline>();
            cardOutline.effectColor = new Color(1f, 1f, 1f, 0f);
            cardOutline.effectDistance = new Vector2(1f, -1f);

            var btn = btnGO.AddComponent<Button>();
            btn.targetGraphic = null;
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1f, 0.88f, 0.55f, 1f);
            colors.pressedColor = new Color(1f, 0.9f, 0.42f, 1f);
            colors.selectedColor = new Color(1f, 0.82f, 0.42f, 1f);
            btn.colors = colors;

            var marker = CreateUI($"SelectionRing_{i + 1}", btnGO.transform, Color.black);
            var markerRT = marker.GetComponent<RectTransform>();
            markerRT.anchorMin = new Vector2(0f, 0.5f);
            markerRT.anchorMax = new Vector2(0f, 0.5f);
            markerRT.pivot = new Vector2(0.5f, 0.5f);
            markerRT.anchoredPosition = new Vector2(54, 0);
            markerRT.sizeDelta = new Vector2(120, 120);
            Image markerImage = marker.GetComponent<Image>();
            markerImage.sprite = CreateCircleSprite(256, Color.white);
            marker.GetComponent<Image>().raycastTarget = false;
            marker.SetActive(false);

            var swatchGO = CreateUI($"OptionSwatch_{i + 1}", btnGO.transform, Color.white);
            var swatchRT = swatchGO.GetComponent<RectTransform>();
            swatchRT.anchorMin = new Vector2(0f, 0.5f);
            swatchRT.anchorMax = new Vector2(0f, 0.5f);
            swatchRT.pivot = new Vector2(0.5f, 0.5f);
            swatchRT.anchoredPosition = new Vector2(54, 0);
            swatchRT.sizeDelta = new Vector2(i == 0 ? 104 : 80, i == 0 ? 104 : 80);
            var mask = swatchGO.AddComponent<Mask>();
            mask.showMaskGraphic = true;
            var swatchMaskImage = swatchGO.GetComponent<Image>();
            swatchMaskImage.sprite = CreateCircleSprite(256, Color.white);
            swatchMaskImage.color = Color.white;
            swatchMaskImage.raycastTarget = false;
            var swatchOutline = swatchGO.AddComponent<Outline>();
            swatchOutline.effectColor = new Color(0f, 0f, 0f, 0.16f);
            swatchOutline.effectDistance = new Vector2(1f, -1f);

            var textureGO = CreateUI($"OptionSwatchTexture_{i + 1}", swatchGO.transform, Color.white, stretchToParent: true);
            var img = textureGO.GetComponent<Image>();
            img.sprite = CreateCircleSprite(256, Color.white);
            img.preserveAspect = false;
            img.raycastTarget = false;
            swatchGO.transform.SetAsLastSibling();

            var labelGO = CreateText(btnGO.transform, $"OptionLabel_{i + 1}", $"Option {i + 1}", 19, FontStyle.Bold);
            var labelRT = labelGO.GetComponent<RectTransform>();
            labelRT.anchorMin = new Vector2(0f, 0.5f);
            labelRT.anchorMax = new Vector2(0f, 0.5f);
            labelRT.pivot = new Vector2(0f, 0.5f);
            labelRT.anchoredPosition = new Vector2(142, 0);
            labelRT.sizeDelta = new Vector2(160, 42);
            labelGO.GetComponent<Text>().alignment = TextAnchor.MiddleLeft;
            labelGO.GetComponent<Text>().color = referenceTextColor;
            optionLabels[i] = labelGO.GetComponent<Text>();

            btns[i] = btn;
            imgs[i] = img;
            markers[i] = marker;
        }

        thumbnailButtons = btns;
        thumbnailImages = imgs;
        selectionMarkers = markers;
        optionNameLabels = optionLabels;

        var selectedGO = CreateText(root.transform, "SelectedNameLabel", "", 36, FontStyle.Bold);
        var selectedRT = selectedGO.GetComponent<RectTransform>();
        selectedRT.anchorMin = new Vector2(0.5f, 1f);
        selectedRT.anchorMax = new Vector2(0.5f, 1f);
        selectedRT.pivot = new Vector2(0.5f, 1f);
        selectedRT.anchoredPosition = new Vector2(0, -170);
        selectedRT.sizeDelta = new Vector2(520, 56);
        selectedNameLabel = selectedGO.GetComponent<Text>();
        selectedNameLabel.color = referenceTextColor;

        BuildFigmaTagPills(root.transform);

        var nextGO = CreateUI("NextButton", root.transform, new Color(0.03f, 0.035f, 0.035f, 0.92f));
        var nextRT = nextGO.GetComponent<RectTransform>();
        nextRT.anchorMin = new Vector2(0.5f, 0f);
        nextRT.anchorMax = new Vector2(0.5f, 0f);
        nextRT.pivot = new Vector2(0.5f, 0f);
        nextRT.anchoredPosition = new Vector2(0, 44);
        nextRT.sizeDelta = new Vector2(360, 58);
        var nextBtn = nextGO.AddComponent<Button>();
        nextBtn.targetGraphic = nextGO.GetComponent<Image>();
        var nextOutline = nextGO.AddComponent<Outline>();
        nextOutline.effectColor = new Color(1f, 1f, 1f, 0.35f);
        nextOutline.effectDistance = new Vector2(1f, -1f);
        var nextText = CreateText(nextGO.transform, "Text", "이 재료로 선택하기", 32, FontStyle.Normal);
        var nextTextRT = nextText.GetComponent<RectTransform>();
        nextTextRT.anchorMin = Vector2.zero;
        nextTextRT.anchorMax = Vector2.one;
        nextTextRT.offsetMin = Vector2.zero;
        nextTextRT.offsetMax = Vector2.zero;
        nextText.GetComponent<Text>().alignment = TextAnchor.MiddleCenter;
        nextText.GetComponent<Text>().color = Color.white;
        nextButton = nextBtn;

        var cursorGO = CreateUI("LeapPinchCursor", root.transform, new Color(0.05f, 0.85f, 0.78f, 0.85f));
        var cursorRT = cursorGO.GetComponent<RectTransform>();
        cursorRT.anchorMin = new Vector2(0.5f, 0.5f);
        cursorRT.anchorMax = new Vector2(0.5f, 0.5f);
        cursorRT.pivot = new Vector2(0.5f, 0.5f);
        cursorRT.sizeDelta = new Vector2(34, 34);
        var cursorImg = cursorGO.GetComponent<Image>();
        cursorImg.sprite = CreateCircleSprite(64, Color.white);
        cursorGO.SetActive(false);

        var selector = canvas.GetComponent<LeapUIPinchSelector>();
        if (selector == null) selector = canvas.gameObject.AddComponent<LeapUIPinchSelector>();
        selector.targetCanvas = canvas;
        selector.raycaster = canvas.GetComponent<GraphicRaycaster>();
        selector.projectionCamera = Camera.main;
        selector.cursor = cursorRT;
        selector.cursorImage = cursorImg;

        previewImage = null;

        ApplyGeneratedTextStyle(root.transform);
        WireButtons();
        LoadCategory(0);

        Debug.Log("[MaterialSelect] Reference UI built. Put the 3D showcase object in the center view and assign target3DRenderers/showcaseTransform.");

#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
#endif
    }

    // ─────────────────────────────────────────────────
    // UI 생성 유틸 (Build Default UI 전용)
    // ─────────────────────────────────────────────────

    private static GameObject CreateUI(string name, Transform parent, Color bg, bool stretchToParent = false)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        go.GetComponent<Image>().color = bg;
        if (stretchToParent)
        {
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }
        return go;
    }

    private static GameObject CreateText(Transform parent, string name, string text, int size, FontStyle style)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<Text>();
        t.text = text;
        t.fontSize = size;
        t.fontStyle = style;
        t.alignment = TextAnchor.MiddleCenter;
        t.color = new Color(0.15f, 0.15f, 0.15f, 1f);
        // 기본 폰트
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (t.font == null) t.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        return go;
    }

    private static string GetEnglishSubtitle(string optionName)
    {
        if (string.IsNullOrEmpty(optionName)) return "";

        if (optionName.Contains("밤")) return "Chestnut Tree";
        if (optionName.Contains("느티")) return "Zelkova Tree";
        if (optionName.Contains("소나")) return "Pine Tree";
        if (optionName.Contains("연화")) return "Yeonhwamun\n(Lotus-patterned)";
        if (optionName.Contains("보상")) return "Bosanghwamun";
        if (optionName.Contains("대원사")) return "Daewonsa Geungnakjeon";

        return "";
    }

    void UpdateTagPills(MaterialCategory category, MaterialOption option)
    {
        CacheTagPills();

        // 임시 숨김 옵션: 모든 핍/태그 그룹 이미지 비활성화 후 종료
        if (hideTagPills)
        {
            HideTagGroupImage();
            for (int i = 0; i < tagPillRects.Length; i++)
            {
                if (tagPillRects[i] != null) tagPillRects[i].gameObject.SetActive(false);
            }
            return;
        }

        Sprite tagSprite = GetOptionTagSprite(option?.optionName);
        if (tagSprite != null)
        {
            ShowTagGroupImage(tagSprite);
            return;
        }

        HideTagGroupImage();
        string[] tags = GetOptionTags(category?.categoryName, option?.optionName);

        float totalWidth = 0f;
        float gap = 44f;
        float[] widths = new float[4];

        for (int i = 0; i < tagPillLabels.Length; i++)
        {
            if (tagPillLabels[i] == null || tagPillRects[i] == null) continue;

            bool visible = tags != null && i < tags.Length && !string.IsNullOrEmpty(tags[i]);
            tagPillRects[i].gameObject.SetActive(visible);
            if (!visible) continue;

            tagPillLabels[i].text = tags[i];
            widths[i] = Mathf.Clamp(tagPillLabels[i].preferredWidth + 58f, 142f, 260f);
            totalWidth += widths[i];
        }

        if (tags == null) return;
        totalWidth += gap * (tags.Length - 1);

        float x = -totalWidth * 0.5f;
        for (int i = 0; i < tagPillLabels.Length; i++)
        {
            if (tagPillRects[i] == null || !tagPillRects[i].gameObject.activeSelf) continue;

            x += widths[i] * 0.5f;
            tagPillRects[i].anchoredPosition = new Vector2(x, 196f);
            tagPillRects[i].sizeDelta = new Vector2(widths[i], 42f);
            x += widths[i] * 0.5f + gap;
        }
    }

    void ShowTagGroupImage(Sprite sprite)
    {
        if (sprite == null) return;

        CacheTagPills();
        for (int i = 0; i < tagPillRects.Length; i++)
        {
            if (tagPillRects[i] != null)
                tagPillRects[i].gameObject.SetActive(false);
        }

        Image image = GetOrCreateTagGroupImage();
        if (image == null) return;

        image.gameObject.SetActive(true);
        image.sprite = sprite;
        image.color = Color.white;
        image.preserveAspect = true;
        image.raycastTarget = false;

        RectTransform rt = image.rectTransform;
        rt.anchorMin = new Vector2(0.5f, 0f);
        rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, 196f);
        rt.sizeDelta = new Vector2(sprite.rect.width * 1.5f, sprite.rect.height * 1.5f);
    }

    void HideTagGroupImage()
    {
        if (tagGroupImage != null)
            tagGroupImage.gameObject.SetActive(false);
    }

    Image GetOrCreateTagGroupImage()
    {
        if (tagGroupImage != null) return tagGroupImage;

        Transform parent = null;
        for (int i = 0; i < tagPillRects.Length; i++)
        {
            if (tagPillRects[i] != null)
            {
                parent = tagPillRects[i].parent;
                break;
            }
        }

        if (parent == null)
        {
            GameObject referenceRoot = GameObject.Find("MaterialSelect_ReferenceUI");
            if (referenceRoot != null) parent = referenceRoot.transform;
            else parent = transform;
        }

        Transform existing = FindChildRecursive(parent, "TagPill_GroupImage");
        GameObject go = existing != null
            ? existing.gameObject
            : CreateUI("TagPill_GroupImage", parent, Color.white);

        tagGroupImage = go.GetComponent<Image>();
        go.transform.SetAsLastSibling();
        return tagGroupImage;
    }

    private static Sprite GetOptionTagSprite(string optionName)
    {
        if (string.IsNullOrEmpty(optionName)) return null;

        if (optionName.Contains("연화")) return LoadFigmaSprite("tag_yeonhwa");
        if (optionName.Contains("보상")) return LoadFigmaSprite("tag_bosanghwa");
        if (optionName.Contains("대원사")) return LoadFigmaSprite("tag_daewonsa");
        if (optionName.Contains("밤")) return LoadFigmaSprite("tag_chestnut");
        if (optionName.Contains("느티")) return LoadFigmaSprite("tag_zelkova");
        if (optionName.Contains("소나")) return LoadFigmaSprite("tag_pine");

        return null;
    }

    private static string[] GetOptionTags(string categoryName, string optionName)
    {
        if (string.IsNullOrEmpty(optionName)) return null;

        if (optionName.Contains("연화"))
            return new[] { "#선비의지조", "#자비와지혜", "#다산의징표", "#강인한생명력" };
        if (optionName.Contains("보상"))
            return new[] { "#가상의꽃", "#풍만과부귀", "#중첩의미학", "#신비와진귀" };
        if (optionName.Contains("대원사"))
            return new[] { "#만개한연꽃", "#선비의절개", "#다산과풍요", "#자비와지혜" };

        if (optionName.Contains("밤"))
            return new[] { "#민초의나무", "#반영구적보존", "#실용주의", "#병충해방지" };
        if (optionName.Contains("느티"))
            return new[] { "#귀한목재", "#천년의강인함", "#은은한광택", "#마을의수호신" };
        if (optionName.Contains("소나"))
            return new[] { "#민족의나무", "#유연한강도", "#가공성", "#사철푸른절개" };

        return null;
    }

    void CacheTagPills()
    {
        for (int i = 0; i < tagPillLabels.Length; i++)
        {
            if (tagPillLabels[i] != null && tagPillRects[i] != null) continue;

            Transform pill = FindChildRecursive(transform, $"TagPill_{i + 1}");
            if (pill == null)
            {
                Canvas canvas = GetComponentInParent<Canvas>();
                if (canvas != null)
                    pill = FindChildRecursive(canvas.transform, $"TagPill_{i + 1}");
            }
            if (pill == null) continue;

            tagPillRects[i] = pill.GetComponent<RectTransform>();
            tagPillLabels[i] = pill.GetComponentInChildren<Text>(true);
        }
    }

    private void BuildFigmaTagPills(Transform root)
    {
        string[] tags = { "#민초의나무", "#반영구적보존", "#실용주의", "#병충해방지" };
        float[] widths = { 154f, 190f, 142f, 154f };
        float total = 0f;
        for (int i = 0; i < widths.Length; i++) total += widths[i];
        total += 44f * (widths.Length - 1);

        float x = -total * 0.5f;
        for (int i = 0; i < tags.Length; i++)
        {
            x += widths[i] * 0.5f;

            GameObject pill = CreateUI($"TagPill_{i + 1}", root, Color.white);
            RectTransform pillRT = pill.GetComponent<RectTransform>();
            pillRT.anchorMin = new Vector2(0.5f, 0f);
            pillRT.anchorMax = new Vector2(0.5f, 0f);
            pillRT.pivot = new Vector2(0.5f, 0f);
            pillRT.anchoredPosition = new Vector2(x, 196f);
            pillRT.sizeDelta = new Vector2(widths[i], 42f);

            Image pillImage = pill.GetComponent<Image>();
            pillImage.sprite = CreateRoundedRectSprite(64, 28, Color.white);
            pillImage.type = Image.Type.Sliced;
            pillImage.raycastTarget = false;

            Text label = CreateText(pill.transform, "Text", tags[i], 24, FontStyle.Normal).GetComponent<Text>();
            RectTransform labelRT = label.GetComponent<RectTransform>();
            labelRT.anchorMin = Vector2.zero;
            labelRT.anchorMax = Vector2.one;
            labelRT.offsetMin = Vector2.zero;
            labelRT.offsetMax = Vector2.zero;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = new Color(0.07f, 0.07f, 0.07f, 1f);

            tagPillLabels[i] = label;
            tagPillRects[i] = pillRT;

            x += widths[i] * 0.5f + 44f;
        }
    }

    private void ApplyGeneratedTextStyle(Transform root)
    {
        if (root == null || uiFont == null) return;

        Text[] texts = root.GetComponentsInChildren<Text>(true);
        for (int i = 0; i < texts.Length; i++)
        {
            if (texts[i] != null) texts[i].font = uiFont;
        }
    }

    [ContextMenu("Add/Update Dim Backdrop")]
    public void AddOrUpdateDimBackdrop()
    {
        GameObject referenceRoot = GameObject.Find("MaterialSelect_ReferenceUI");
        if (referenceRoot == null)
        {
            Debug.LogWarning("[MaterialSelect] MaterialSelect_ReferenceUI not found. Build Reference UI first.");
            return;
        }

        Transform root = referenceRoot.transform;
        Transform existing = root.Find("ReferenceDimBackdrop");
        GameObject backdrop = existing != null
            ? existing.gameObject
            : CreateUI("ReferenceDimBackdrop", root, dimBackdropColor, stretchToParent: true);

        Image image = backdrop.GetComponent<Image>();
        if (image != null)
        {
            image.color = dimBackdropColor;
            image.raycastTarget = false;
        }

        backdrop.transform.SetAsFirstSibling();
        Debug.Log("[MaterialSelect] Dim backdrop updated.");

#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
#endif
    }

    [ContextMenu("Apply Reference Visual Fixes")]
    public void ApplyReferenceVisualFixes()
    {
        GameObject referenceRoot = GameObject.Find("MaterialSelect_ReferenceUI");
        if (referenceRoot == null)
        {
            Debug.LogWarning("[MaterialSelect] MaterialSelect_ReferenceUI not found. Build Reference UI first.");
            return;
        }

        Text[] texts = referenceRoot.GetComponentsInChildren<Text>(true);
        for (int i = 0; i < texts.Length; i++)
        {
            if (texts[i] == null) continue;
            texts[i].color = texts[i].name == "Hint" ? referenceMutedTextColor : referenceTextColor;
            if (uiFont != null) texts[i].font = uiFont;
        }

        for (int i = 1; i <= 3; i++)
        {
            Transform node = FindChildRecursive(referenceRoot.transform, $"OptionNode_{i}");
            if (node != null)
            {
                Image card = node.GetComponent<Image>();
                if (card != null)
                {
                    card.color = new Color(0.03f, 0.05f, 0.055f, 0.72f);
                    card.sprite = CreateRoundedRectSprite(48, 16, Color.white);
                    card.type = Image.Type.Sliced;
                }

                Button button = node.GetComponent<Button>();
                if (button != null) button.targetGraphic = null;

                Outline outline = node.GetComponent<Outline>();
                if (outline == null) outline = node.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(1f, 1f, 1f, 0.08f);
                outline.effectDistance = new Vector2(1f, -1f);
            }

            Transform swatch = FindChildRecursive(referenceRoot.transform, $"OptionSwatch_{i}");
            if (swatch != null)
            {
                RectTransform swatchRT = swatch.GetComponent<RectTransform>();
                swatchRT.anchorMin = new Vector2(0f, 0.5f);
                swatchRT.anchorMax = new Vector2(0f, 0.5f);
                swatchRT.pivot = new Vector2(0.5f, 0.5f);
                swatchRT.anchoredPosition = new Vector2(52, 0);
                swatchRT.sizeDelta = new Vector2(68, 68);

                Image swatchImage = swatch.GetComponent<Image>();
                if (swatchImage != null)
                {
                    swatchImage.sprite = CreateCircleSprite(256, Color.white);
                    swatchImage.preserveAspect = false;
                    swatchImage.raycastTarget = false;
                    swatchImage.color = Color.white;
                }

                Mask mask = swatch.GetComponent<Mask>();
                if (mask == null) mask = swatch.gameObject.AddComponent<Mask>();
                mask.showMaskGraphic = true;

                Outline swatchOutline = swatch.GetComponent<Outline>();
                if (swatchOutline == null) swatchOutline = swatch.gameObject.AddComponent<Outline>();
                swatchOutline.effectColor = new Color(1f, 0.88f, 0.62f, 0.7f);
                swatchOutline.effectDistance = new Vector2(1f, -1f);

                Transform texture = swatch.Find($"OptionSwatchTexture_{i}");
                if (texture == null)
                {
                    GameObject textureGO = CreateUI($"OptionSwatchTexture_{i}", swatch, Color.white, stretchToParent: true);
                    texture = textureGO.transform;
                }

                Image textureImage = texture.GetComponent<Image>();
                if (textureImage != null)
                {
                    textureImage.raycastTarget = false;
                    textureImage.preserveAspect = false;
                    int optionIndex = i - 1;
                    if (currentCategoryIndex >= 0
                        && categories != null
                        && currentCategoryIndex < categories.Length
                        && categories[currentCategoryIndex] != null
                        && optionIndex < categories[currentCategoryIndex].options.Length)
                    {
                        MaterialOption option = categories[currentCategoryIndex].options[optionIndex];
                        textureImage.sprite = GetOptionPreviewSprite(option);
                        textureImage.color = GetOptionPreviewColor(option);
                    }
                }
            }

            Transform ring = FindChildRecursive(referenceRoot.transform, $"SelectionRing_{i}");
            if (ring != null)
            {
                RectTransform ringRT = ring.GetComponent<RectTransform>();
                ringRT.anchorMin = Vector2.zero;
                ringRT.anchorMax = Vector2.one;
                ringRT.offsetMin = new Vector2(-3, -3);
                ringRT.offsetMax = new Vector2(3, 3);

                Image ringImage = ring.GetComponent<Image>();
                if (ringImage != null)
                {
                    ringImage.sprite = CreateRoundedRectSprite(48, 16, Color.white);
                    ringImage.type = Image.Type.Sliced;
                    ringImage.color = new Color(1f, 0.78f, 0.38f, 0.08f);
                    ringImage.raycastTarget = false;
                }

                Outline ringOutline = ring.GetComponent<Outline>();
                if (ringOutline == null) ringOutline = ring.gameObject.AddComponent<Outline>();
                ringOutline.effectColor = referenceGoldColor;
                ringOutline.effectDistance = new Vector2(2f, -2f);
            }

            if (ring != null && swatch != null)
            {
                ring.SetSiblingIndex(Mathf.Max(0, swatch.GetSiblingIndex()));
                swatch.SetAsLastSibling();
            }
        }

        Debug.Log("[MaterialSelect] Reference visual fixes applied.");

#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
#endif
    }

    private static Transform FindChildRecursive(Transform root, string childName)
    {
        if (root == null) return null;
        if (root.name == childName) return root;

        for (int i = 0; i < root.childCount; i++)
        {
            Transform found = FindChildRecursive(root.GetChild(i), childName);
            if (found != null) return found;
        }

        return null;
    }

    private void ConfigureReferenceCameraBackground(Camera camera)
    {
        if (!buildWhiteBackground || camera == null) return;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = referenceBackgroundColor;
    }

    [ContextMenu("Apply Font To Existing Reference UI")]
    public void ApplyFontToExistingReferenceUI()
    {
        Transform root = null;
        GameObject referenceRoot = GameObject.Find("MaterialSelect_ReferenceUI");
        if (referenceRoot != null) root = referenceRoot.transform;
        else if (transform != null) root = transform;

        ApplyGeneratedTextStyle(root);

        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null) canvas = FindAnyObjectByType<Canvas>();
        ConfigureReferenceCameraBackground(canvas != null ? canvas.worldCamera : Camera.main);

        Debug.Log("[MaterialSelect] Applied font/background settings to existing reference UI.");

#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
#endif
    }

    private static void AnchorTop(RectTransform rt, int topMargin, int width, int height)
    {
        rt.anchorMin = new Vector2(0.5f, 1f);
        rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0, -topMargin);
        rt.sizeDelta = new Vector2(width, height);
    }

    private static Sprite CreateCircleSprite(int size, Color color)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.name = "RuntimeCircle";
        tex.filterMode = FilterMode.Bilinear;
        tex.wrapMode = TextureWrapMode.Clamp;

        float radius = size * 0.5f - 1f;
        Vector2 center = new Vector2(size * 0.5f, size * 0.5f);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dist = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), center);
                float alpha = Mathf.Clamp01(radius + 1f - dist);
                Color pixel = color;
                pixel.a *= alpha;
                tex.SetPixel(x, y, pixel);
            }
        }

        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    private static Sprite CreateRoundedRectSprite(int size, int radius, Color color)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.name = "RuntimeRoundedRect";
        tex.filterMode = FilterMode.Bilinear;
        tex.wrapMode = TextureWrapMode.Clamp;

        float r = Mathf.Max(0f, radius);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Max(r - x, 0f, x - (size - 1 - r));
                float dy = Mathf.Max(r - y, 0f, y - (size - 1 - r));
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                float alpha = Mathf.Clamp01(r + 1f - dist);
                Color pixel = color;
                pixel.a *= alpha;
                tex.SetPixel(x, y, pixel);
            }
        }

        tex.Apply();
        Rect rect = new Rect(0, 0, size, size);
        Vector4 border = new Vector4(radius, radius, radius, radius);
        return Sprite.Create(tex, rect, new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
    }

    // ─────────────────────────────────────────────────
    // 3D Sphere/Mesh Option Picker
    // ─────────────────────────────────────────────────

    /// <summary>
    /// 우클릭 → "Build Sphere Selector"로 호출.
    /// 현재 카테고리의 옵션들을 3D 구체(또는 prefab)로 씬에 배치.
    /// 각 옵션은 MaterialOptionSphere 컴포넌트로 핀치/클릭 선택 가능.
    /// </summary>
    [ContextMenu("Build Sphere Selector (Current Category)")]
    public void BuildSphereSelectorForCurrentCategory()
    {
        BuildSphereSelector(currentCategoryIndex);
    }

    [ContextMenu("Build Sphere Selector (Category 0)")]
    public void BuildSphereSelectorCategoryZero() => BuildSphereSelector(0);

    /// <summary>지정된 카테고리의 3D 옵션 픽커를 생성.</summary>
    public void BuildSphereSelector(int categoryIndex)
    {
        // 기존 인스턴스 제거
        ClearSpawnedOptions();

        if (categories == null || categoryIndex < 0 || categoryIndex >= categories.Length)
        {
            Debug.LogWarning($"[MaterialSelect] 잘못된 카테고리 인덱스: {categoryIndex}");
            return;
        }

        Transform parent = optionSpawnParent != null ? optionSpawnParent : transform;
        var cat = categories[categoryIndex];
        if (cat == null || cat.options == null) return;

        int validCount = 0;
        for (int i = 0; i < cat.options.Length; i++)
        {
            var opt = cat.options[i];
            if (opt == null) continue;
            if (opt.material3D == null && opt.optionPrefab == null) continue;
            validCount++;
        }
        if (validCount == 0)
        {
            Debug.LogWarning($"[MaterialSelect] 카테고리 '{cat.categoryName}'에 유효 옵션 없음");
            return;
        }

        // 가운데 정렬: -((n-1)/2) ~ +((n-1)/2)
        Vector3 dir = optionLayoutDirection.sqrMagnitude > 0.0001f
            ? optionLayoutDirection.normalized
            : Vector3.right;

        int spawnedIndex = 0;
        for (int i = 0; i < cat.options.Length; i++)
        {
            var opt = cat.options[i];
            if (opt == null) continue;
            if (opt.material3D == null && opt.optionPrefab == null) continue;

            GameObject go = SpawnOptionGameObject(opt, parent);
            if (go == null) continue;

            // 위치
            float offset = (spawnedIndex - (validCount - 1) * 0.5f) * optionSpacing;
            go.transform.localPosition = dir * offset;

            // 컴포넌트 부착 + 데이터 채우기
            var sphere = go.GetComponent<Hanok.Interaction.MaterialOptionSphere>();
            if (sphere == null) sphere = go.AddComponent<Hanok.Interaction.MaterialOptionSphere>();
            sphere.optionName = opt.optionName;
            sphere.material3D = opt.material3D;
            sphere.applyMaterialToSelf = opt.material3D != null;

            // Collider 자동 보장
            if (go.GetComponent<Collider>() == null)
                go.AddComponent<SphereCollider>();

            // 선택 이벤트 wiring
            int idx = i;
            sphere.onSelected.RemoveAllListeners();
            sphere.onSelected.AddListener(() => OnSphereSelected(categoryIndex, idx));
            sphere.onHoverEnter.RemoveAllListeners();
            sphere.onHoverEnter.AddListener(() => PreviewSphereOption(categoryIndex, idx));

            spawnedOptions.Add(sphere);
            spawnedIndex++;
        }

        Debug.Log($"[MaterialSelect] '{cat.categoryName}' 카테고리에 {spawnedIndex}개 옵션 생성 완료");

#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
#endif
    }

    private GameObject SpawnOptionGameObject(MaterialOption opt, Transform parent)
    {
        GameObject go;
        if (opt.optionPrefab != null)
        {
            // prefab 인스턴스화 (수막새 등 커스텀 메시)
            go = Instantiate(opt.optionPrefab, parent);
        }
        else
        {
            // 기본 구체 생성 (목재 등 머티리얼만 있는 옵션)
            go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one * (defaultSphereRadius * 2f);
        }
        go.name = $"Option_{(string.IsNullOrEmpty(opt.optionName) ? "unnamed" : opt.optionName)}";
        return go;
    }

    [ContextMenu("Clear Spawned Options")]
    public void ClearSpawnedOptions()
    {
        if (spawnedOptions == null) return;
        for (int i = 0; i < spawnedOptions.Count; i++)
        {
            if (spawnedOptions[i] == null) continue;
            if (Application.isPlaying) Destroy(spawnedOptions[i].gameObject);
            else                       DestroyImmediate(spawnedOptions[i].gameObject);
        }
        spawnedOptions.Clear();
    }

    /// <summary>구체 옵션이 선택됐을 때 호출됨 → 카테고리 활성화 + 인덱스 적용.</summary>
    private void OnSphereSelected(int categoryIndex, int optionIndex)
    {
        if (categoryIndex != currentCategoryIndex)
        {
            // 다른 카테고리 옵션이 선택됐으면 카테고리 먼저 로드
            LoadCategory(categoryIndex);
        }
        OnThumbnailClicked(optionIndex);

        // 선택된 구체만 강조, 나머지는 끔
        for (int i = 0; i < spawnedOptions.Count; i++)
        {
            var s = spawnedOptions[i];
            if (s == null) continue;
            s.SetSelected(s.optionName == categories[categoryIndex].options[optionIndex].optionName);
        }
    }

    private void PreviewSphereOption(int categoryIndex, int optionIndex)
    {
        if (categories == null || categoryIndex < 0 || categoryIndex >= categories.Length) return;
        MaterialCategory cat = categories[categoryIndex];
        if (cat == null || cat.options == null || optionIndex < 0 || optionIndex >= cat.options.Length) return;
        MaterialOption option = cat.options[optionIndex];
        if (option == null) return;

        if (categoryIndex != currentCategoryIndex)
            LoadCategory(categoryIndex);

        ShowOptionOnShowcase(option);
        ApplyMaterialToActualTargetsOnPreview(cat, option);

        if (selectedNameLabel != null)
            selectedNameLabel.text = option.optionName;
        if (selectedEnglishLabel != null)
            selectedEnglishLabel.text = GetEnglishSubtitle(option.optionName);
        UpdateTagPills(cat, option);

        ApplyMaterialOptionSelectionSprites(cat, optionIndex);
    }
}
