using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Hanok.Interaction;

#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Figma "부자재 선택 화면" Unity Canvas 구현체.
///
/// Figma URL: https://www.figma.com/design/0vaVtX3OAivQnRRPqYjSOk/부자재-선택-화면
///
/// 레이아웃 (1920 × 1080 기준):
///   ┌─────────────────────────────────────────────────────────────────┐
///   │  [원하는 수막새를 선택하세요.]    재료명(한) + 재료명(영)        │
///   │                          ╭──────────╮                          │
///   │  [수막새] ◀   showcase  image  ▶  [● 연화문  ]               │
///   │  [목재 ]       (타원 프레임)       [  보상화문 ]               │
///   │  [창호지]                          [  대원사   ]               │
///   │                                                                 │
///   │        #태그1  #태그2  #태그3  #태그4                           │
///   │                 [ 이 재료로 선택하기 ]                          │
///   └─────────────────────────────────────────────────────────────────┘
///
/// 사용법:
///   1) 빈 GameObject에 Canvas + CanvasScaler + GraphicRaycaster + 이 스크립트 추가
///   2) Inspector ▶ ContextMenu "▶ Build Figma UI (1920×1080)" 실행
///   3) bgSprite, korFont 슬롯에 에셋 드래그
///   4) categories[].options[].material3D 에 수막새/목재 머티리얼 드래그
/// </summary>
[RequireComponent(typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster))]
public class HanokMaterialUI : MonoBehaviour
{
    // ═══════════════════════════════════════════════════════════════════
    //  데이터 구조
    // ═══════════════════════════════════════════════════════════════════

    [System.Serializable]
    public class OptionData
    {
        [Tooltip("한국어 이름 (예: 연화문, 밤나무)")]
        public string korName;
        [Tooltip("영문 이름 (예: Yeonhwamun (Lotus-patterned))")]
        public string engName;
        [Tooltip("해시태그 4개 — Figma에서 추출")]
        public string[] tags = new string[4];
        [Tooltip("중앙 쇼케이스에 표시할 스프라이트")]
        public Sprite showcaseSprite;
        [Tooltip("우측 썸네일 스프라이트 (비우면 showcaseSprite 사용)")]
        public Sprite thumbnailSprite;
        [Tooltip("확정 시 실제 오브젝트에 적용할 URP 머티리얼")]
        public Material material3D;
    }

    [System.Serializable]
    public class CategoryData
    {
        [Tooltip("카테고리명 — MaterialReceiver.categoryKey 와 반드시 일치")]
        public string name;       // 수막새 / 목재 / 창호지
        [Tooltip("상단 안내 문구")]
        public string question;   // 원하는 수막새를 선택하세요.
        public OptionData[] options = new OptionData[3];
    }

    // ═══════════════════════════════════════════════════════════════════
    //  인스펙터 필드
    // ═══════════════════════════════════════════════════════════════════

    [Header("── 카테고리 데이터 ──")]
    public CategoryData[] categories = new CategoryData[3];

    [Header("── 에셋 ──")]
    [Tooltip("전체화면 배경 이미지 스프라이트")]
    public Sprite bgSprite;
    [Tooltip("TMP 한국어 폰트 (NanumGothic 등). 비우면 기본 폰트 사용.")]
    public TMP_FontAsset korFont;
    [Tooltip("원형 스프라이트 (Sprites/circle). Unity 기본 'Knob' 사용 가능.)")]
    public Sprite circleSprite;

    [Header("── 런타임 UI 참조 (BuildUI 후 자동 채워짐) ──")]
    public Image        bgImage;
    public TMP_Text     questionText;
    public TMP_Text     korNameText;
    public TMP_Text     engNameText;
    public Image        showcaseImage;
    public Button       arrowLeft;
    public Button       arrowRight;
    public TMP_Text[]   tagTexts      = new TMP_Text[4];
    public Button       confirmBtn;
    public TMP_Text     confirmLabel;

    public Button[]     catTabBtns        = new Button[3];
    public Image[]      catTabActiveBars  = new Image[3];
    public TMP_Text[]   catTabLabels      = new TMP_Text[3];

    public Button[]     thumbBtns   = new Button[3];
    public Image[]      thumbImgs   = new Image[3];
    public Image[]      thumbRings  = new Image[3];
    public TMP_Text[]   thumbLabels = new TMP_Text[3];

    // ═══════════════════════════════════════════════════════════════════
    //  색상 팔레트 (Figma 한옥 어두운 테마)
    // ═══════════════════════════════════════════════════════════════════

    static readonly Color C_OVERLAY    = new Color(0.04f, 0.05f, 0.06f, 0.72f);
    static readonly Color C_SIDEBAR    = new Color(0.06f, 0.05f, 0.04f, 0.88f);
    static readonly Color C_GOLD       = new Color(1.00f, 0.78f, 0.38f, 1.00f);
    static readonly Color C_WHITE      = new Color(1.00f, 1.00f, 1.00f, 1.00f);
    static readonly Color C_MUTED      = new Color(1.00f, 1.00f, 1.00f, 0.55f);
    static readonly Color C_TAG_BG     = new Color(1.00f, 1.00f, 1.00f, 0.10f);
    static readonly Color C_CONFIRM_BG = new Color(0.08f, 0.07f, 0.05f, 0.94f);
    static readonly Color C_TRANSPARENT= new Color(0, 0, 0, 0);

    // ═══════════════════════════════════════════════════════════════════
    //  런타임 상태
    // ═══════════════════════════════════════════════════════════════════

    private int _catIdx = 0;
    private int _optIdx = 0;

    // ═══════════════════════════════════════════════════════════════════
    //  Unity 생명주기
    // ═══════════════════════════════════════════════════════════════════

    void Awake()
    {
        PopulateDefaultData();
    }

    void Start()
    {
        WireButtons();
        SelectCategory(0, silent: true);
    }

    void OnEnable()
    {
        SelectCategory(0, silent: true);
    }

    // ═══════════════════════════════════════════════════════════════════
    //  버튼 와이어링
    // ═══════════════════════════════════════════════════════════════════

    void WireButtons()
    {
        for (int i = 0; i < 3; i++)
        {
            int ci = i;
            if (catTabBtns[i] != null)
                catTabBtns[i].onClick.AddListener(() => SelectCategory(ci));
            if (thumbBtns[i] != null)
                thumbBtns[i].onClick.AddListener(() => SelectOption(ci));
        }
        if (arrowLeft  != null) arrowLeft .onClick.AddListener(PrevOption);
        if (arrowRight != null) arrowRight.onClick.AddListener(NextOption);
        if (confirmBtn != null) confirmBtn.onClick.AddListener(OnConfirm);
    }

    // ═══════════════════════════════════════════════════════════════════
    //  카테고리 / 옵션 선택 로직
    // ═══════════════════════════════════════════════════════════════════

    public void SelectCategory(int idx, bool silent = false)
    {
        _catIdx = Mathf.Clamp(idx, 0, categories.Length - 1);
        _optIdx = 0;

        // 탭 하이라이트 (활성 탭 = 금색, 나머지 = 반투명 흰색)
        for (int i = 0; i < 3; i++)
        {
            Color c = (i == _catIdx) ? C_GOLD : C_MUTED;
            if (catTabActiveBars[i] != null) catTabActiveBars[i].color = c;
            if (catTabLabels[i]    != null) catTabLabels[i].color     = c;
        }

        // 상단 질문 텍스트
        var cat = GetCat();
        if (questionText && cat != null)
            questionText.text = cat.question;

        // 썸네일 스프라이트 + 이름
        for (int i = 0; i < 3; i++)
        {
            var opt = GetOpt(i);
            if (thumbImgs[i]   != null) thumbImgs[i].sprite = opt?.thumbnailSprite ?? opt?.showcaseSprite;
            if (thumbLabels[i] != null) thumbLabels[i].text  = opt?.korName ?? "";
        }

        SelectOption(0, silent);
    }

    public void SelectOption(int idx, bool silent = false)
    {
        var cat = GetCat();
        if (cat?.options == null) return;
        _optIdx = Mathf.Clamp(idx, 0, cat.options.Length - 1);
        var opt = GetOpt(_optIdx);
        if (opt == null) return;

        // 쇼케이스 이미지 교체
        if (showcaseImage != null)
        {
            showcaseImage.sprite = opt.showcaseSprite;
            showcaseImage.color  = opt.showcaseSprite != null ? C_WHITE : new Color(0.15f, 0.13f, 0.10f, 1f);
        }

        // 재료명 텍스트
        if (korNameText != null) korNameText.text = opt.korName ?? "";
        if (engNameText != null) engNameText.text = opt.engName ?? "";

        // 해시태그 필
        for (int i = 0; i < 4; i++)
        {
            string tag = (opt.tags != null && i < opt.tags.Length) ? opt.tags[i] : "";
            if (tagTexts[i] != null)
            {
                tagTexts[i].text = tag;
                // 태그 필 자체를 show/hide (부모 pill GameObject)
                var pill = tagTexts[i].transform.parent?.gameObject;
                if (pill != null) pill.SetActive(!string.IsNullOrEmpty(tag));
            }
        }

        // 썸네일 선택 링 + 밝기
        for (int i = 0; i < 3; i++)
        {
            bool sel = (i == _optIdx);
            if (thumbRings[i] != null) thumbRings[i].enabled = sel;
            if (thumbImgs[i]  != null) thumbImgs[i].color    = sel ? C_WHITE : C_MUTED;
        }
    }

    void PrevOption()
    {
        var cat = GetCat();
        if (cat?.options == null) return;
        SelectOption((_optIdx - 1 + cat.options.Length) % cat.options.Length);
    }

    void NextOption()
    {
        var cat = GetCat();
        if (cat?.options == null) return;
        SelectOption((_optIdx + 1) % cat.options.Length);
    }

    void OnConfirm()
    {
        var cat = GetCat();
        var opt = GetOpt(_optIdx);

        // 머티리얼 일괄 적용 (MaterialReceiver 태그 기반)
        if (cat != null && opt?.material3D != null)
            ApplyToAllReceivers(cat.name, opt.material3D);

        // 다음 카테고리 or 전체 완료
        if (_catIdx < categories.Length - 1)
        {
            SelectCategory(_catIdx + 1);
        }
        else
        {
            gameObject.SetActive(false);
            // Phase 3으로 진행
            var sm = ScenarioManager.Instance;
            if (sm != null) sm.AdvancePhase();
        }
    }

    // ═══════════════════════════════════════════════════════════════════
    //  MaterialReceiver 일괄 적용 (수막새 180개 등)
    // ═══════════════════════════════════════════════════════════════════

    static void ApplyToAllReceivers(string catKey, Material mat)
    {
        var all = FindObjectsByType<MaterialReceiver>(FindObjectsSortMode.None);
        int n = 0;
        foreach (var r in all)
        {
            if (r == null) continue;
            if (!string.Equals(r.categoryKey, catKey, System.StringComparison.Ordinal)) continue;
            r.ApplyMaterial(mat);
            n++;
        }
        Debug.Log($"[HanokMaterialUI] {catKey} → {mat.name} ({n}개 receiver 적용)");
    }

    // ═══════════════════════════════════════════════════════════════════
    //  Figma 기반 기본 데이터 (Start 시 빈 필드에만 채움)
    // ═══════════════════════════════════════════════════════════════════

    void PopulateDefaultData()
    {
        if (categories == null) categories = new CategoryData[3];
        if (categories.Length < 3) System.Array.Resize(ref categories, 3);

        FillCat(ref categories[0], "수막새", "원하는 수막새를 선택하세요.", new[]
        {
            MkOpt("연화문",      "Yeonhwamun (Lotus-patterned)",
                  "#다산의징표","#선비의지조","#자비와지혜","#강인한생명력"),
            MkOpt("보상화문",    "Bosanghwamun (Idealized-flower-patterned)",
                  "#중첩의미학","#가상의꽃","#풍만과부귀","#신비와진귀"),
            MkOpt("대원사 극락전","Daewonsa Geungnakjeon",
                  "#만개한연꽃","#선비의절개","#자비와지혜","#다산과풍요"),
        });

        FillCat(ref categories[1], "목재", "원하는 목재를 선택하세요.", new[]
        {
            MkOpt("밤나무", "Chestnut Tree",
                  "#민초의나무","#반영구적보존","#실용주의","#병충해방지"),
            MkOpt("느티나무","Zelkova",
                  "#귀한목재","#천년의강인함","#은은한광택","#마을의수호신"),
            MkOpt("소나무", "Pine Tree",
                  "#민족의나무","#유연한강도","#가공성","#사철푸른절개"),
        });

        FillCat(ref categories[2], "창호지", "원하는 창호지를 선택하세요.", new[]
        {
            MkOpt("일반 창호지","Standard Hanji",
                  "#전통한지","#빛의투과","#자연의결","#온기의창"),
            MkOpt("순지",       "Sunji Paper",
                  "#세련된순백","#고급소재","#빛의확산","#깨끗한여백"),
            MkOpt("색한지",     "Colored Hanji",
                  "#선명한색채","#예술적표현","#전통미","#활기찬공간"),
        });
    }

    static void FillCat(ref CategoryData cat, string name, string question, OptionData[] opts)
    {
        if (cat == null)  cat = new CategoryData();
        if (string.IsNullOrEmpty(cat.name))     cat.name     = name;
        if (string.IsNullOrEmpty(cat.question)) cat.question = question;
        if (cat.options == null || cat.options.Length == 0) cat.options = opts;
    }

    static OptionData MkOpt(string kor, string eng, string t0, string t1, string t2, string t3) =>
        new OptionData { korName = kor, engName = eng, tags = new[] { t0, t1, t2, t3 } };

    // ═══════════════════════════════════════════════════════════════════
    //  헬퍼
    // ═══════════════════════════════════════════════════════════════════

    CategoryData GetCat() =>
        (categories != null && _catIdx < categories.Length) ? categories[_catIdx] : null;

    OptionData GetOpt(int i)
    {
        var cat = GetCat();
        return (cat?.options != null && i < cat.options.Length) ? cat.options[i] : null;
    }

    // ═══════════════════════════════════════════════════════════════════
    //  ContextMenu: BuildUI ── Figma 1920×1080 레이아웃 재현
    // ═══════════════════════════════════════════════════════════════════

#if UNITY_EDITOR
    [ContextMenu("▶ Build Figma UI (1920×1080)")]
    void BuildFigmaUI()
    {
        // 캔버스 설정
        var canvas = GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;

        var scaler = GetComponent<CanvasScaler>();
        scaler.uiScaleMode         = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight  = 0.5f;

        // 기존 자식 전부 제거
        for (int i = transform.childCount - 1; i >= 0; i--)
            DestroyImmediate(transform.GetChild(i).gameObject);

        // ── 1. Root 풀스크린 패널 ──────────────────────────────────────
        var root = MakeRect("Root", transform,
            Vector2.zero, Vector2.one, new Vector2(0.5f,0.5f), Vector2.zero, Vector2.zero);
        bgImage = root.gameObject.AddComponent<Image>();
        bgImage.sprite        = bgSprite;
        bgImage.color         = bgSprite != null ? Color.white : new Color(0.10f, 0.09f, 0.08f, 1f);
        bgImage.type          = Image.Type.Sliced;
        bgImage.raycastTarget = false;

        // ── 2. 다크 오버레이 ──────────────────────────────────────────
        var overlay = MakeRect("DarkOverlay", root,
            Vector2.zero, Vector2.one, new Vector2(0.5f,0.5f), Vector2.zero, Vector2.zero);
        var ovImg   = overlay.gameObject.AddComponent<Image>();
        ovImg.color         = C_OVERLAY;
        ovImg.raycastTarget = false;

        // ── 3. 왼쪽 사이드바 ─────────────────────────────────────────
        // x=0~300, full height
        var sidebar = MakeRect("Sidebar",
            root, new Vector2(0,0), new Vector2(0,1),
            new Vector2(0,0.5f), new Vector2(150,0), new Vector2(300,0));
        var sideImg = sidebar.gameObject.AddComponent<Image>();
        sideImg.color         = C_SIDEBAR;
        sideImg.raycastTarget = false;

        string[] catNames  = { "수막새", "목재", "창호지" };
        // Figma y 위치 (331, 538, 743) → Unity offset from top
        float[] tabY       = { -366f, -566f, -772f };

        for (int i = 0; i < 3; i++)
        {
            // 탭 컨테이너
            var tab = MakeRect($"Tab_{catNames[i]}",
                sidebar, new Vector2(0,1), new Vector2(1,1),
                new Vector2(0.5f,0.5f), new Vector2(0, tabY[i]), new Vector2(0, 70));

            var tabBtn = tab.gameObject.AddComponent<Button>();
            tab.gameObject.AddComponent<Image>().color = C_TRANSPARENT; // 투명 히트 영역

            // 활성 표시 바 (왼쪽 세로 선)
            var bar = MakeRect("ActiveBar",
                tab, new Vector2(0,0), new Vector2(0,1),
                new Vector2(0,0.5f), new Vector2(3,0), new Vector2(6,0));
            var barImg       = bar.gameObject.AddComponent<Image>();
            barImg.color     = C_MUTED;

            // 라벨
            var lbl = MakeRect("Label",
                tab, new Vector2(0.05f,0), new Vector2(1,1),
                new Vector2(0,0.5f), Vector2.zero, Vector2.zero);
            var txt = lbl.gameObject.AddComponent<TextMeshProUGUI>();
            txt.text      = catNames[i];
            txt.fontSize  = 28;
            txt.color     = C_MUTED;
            txt.alignment = TextAlignmentOptions.MidlineLeft;
            if (korFont != null) txt.font = korFont;

            catTabBtns[i]       = tabBtn;
            catTabActiveBars[i] = barImg;
            catTabLabels[i]     = txt;
        }

        // ── 4. 중앙 영역 ─────────────────────────────────────────────
        // 질문 텍스트 — y=77, h=42, 중앙
        var qRT = MakeRect("QuestionText",
            root, new Vector2(0.15f,1), new Vector2(0.85f,1),
            new Vector2(0.5f,1), new Vector2(0,-98f), new Vector2(0,50));
        questionText         = qRT.gameObject.AddComponent<TextMeshProUGUI>();
        questionText.text    = "원하는 수막새를 선택하세요.";
        questionText.fontSize= 32;
        questionText.color   = C_WHITE;
        questionText.alignment = TextAlignmentOptions.Center;
        if (korFont != null) questionText.font = korFont;

        // 재료명 (한국어) — y=182, h=44
        var knRT = MakeRect("KorName",
            root, new Vector2(0.15f,1), new Vector2(0.85f,1),
            new Vector2(0.5f,1), new Vector2(0,-204f), new Vector2(0,52));
        korNameText          = knRT.gameObject.AddComponent<TextMeshProUGUI>();
        korNameText.text     = "연화문";
        korNameText.fontSize = 40;
        korNameText.color    = C_WHITE;
        korNameText.fontStyle = FontStyles.Bold;
        korNameText.alignment = TextAlignmentOptions.Center;
        if (korFont != null) korNameText.font = korFont;

        // 재료명 (영문) — y=226, h=32
        var enRT = MakeRect("EngName",
            root, new Vector2(0.15f,1), new Vector2(0.85f,1),
            new Vector2(0.5f,1), new Vector2(0,-260f), new Vector2(0,36));
        engNameText          = enRT.gameObject.AddComponent<TextMeshProUGUI>();
        engNameText.text     = "Yeonhwamun (Lotus-patterned)";
        engNameText.fontSize = 22;
        engNameText.color    = C_MUTED;
        engNameText.alignment = TextAlignmentOptions.Center;
        if (korFont != null) engNameText.font = korFont;

        // ── 5. 쇼케이스 이미지 (중앙 타원) ──────────────────────────
        // Figma: x=723-1196, y=304-777  →  중앙 정렬, size 473×473
        var showRT = MakeRect("ShowcaseImage",
            root, new Vector2(0.5f,0.5f), new Vector2(0.5f,0.5f),
            new Vector2(0.5f,0.5f), new Vector2(-30, 20), new Vector2(480, 480));
        showcaseImage        = showRT.gameObject.AddComponent<Image>();
        showcaseImage.color  = new Color(0.15f, 0.13f, 0.10f, 1f);
        showcaseImage.preserveAspect = true;
        // 원형 Mask
        var mask = showRT.gameObject.AddComponent<Mask>();
        mask.showMaskGraphic = true;
        if (circleSprite != null) showcaseImage.sprite = circleSprite;

        // ── 6. 좌우 화살표 ───────────────────────────────────────────
        // Figma: 좌 x=739-868 y=643-753, 우 x=1181-1310 y=643-753
        // 중앙 기준 오프셋
        arrowLeft  = BuildArrow("ArrowLeft",  root, new Vector2(-285, -40), "◀");
        arrowRight = BuildArrow("ArrowRight", root, new Vector2( 225, -40), "▶");

        // ── 7. 오른쪽 썸네일 3개 ────────────────────────────────────
        // Figma 우측 x≈1547-1793 (offset from right: 127~373)
        // Unity anchor right, offsets from right edge
        float[] thumbOffY = { 192f, -27f, -232f }; // top/mid/bottom
        string[] initLabels = { "연화문", "보상화문", "대원사 극락전" };

        for (int i = 0; i < 3; i++)
        {
            // 썸네일 컨테이너
            var tc = MakeRect($"ThumbGroup_{i}",
                root, new Vector2(1,0.5f), new Vector2(1,0.5f),
                new Vector2(1,0.5f), new Vector2(-130, thumbOffY[i]), new Vector2(200, 130));

            var tcBtn = tc.gameObject.AddComponent<Button>();
            tc.gameObject.AddComponent<Image>().color = C_TRANSPARENT;

            // 원형 이미지
            var imgRT = MakeRect("Img",
                tc, new Vector2(0,0.5f), new Vector2(0,0.5f),
                new Vector2(0.5f,0.5f), new Vector2(45,0), new Vector2(90,90));
            var img  = imgRT.gameObject.AddComponent<Image>();
            img.color = C_MUTED;
            if (circleSprite != null) img.sprite = circleSprite;

            // 선택 링 (테두리)
            var ringRT = MakeRect("Ring",
                imgRT, new Vector2(-0.08f,-0.08f), new Vector2(1.08f,1.08f),
                new Vector2(0.5f,0.5f), Vector2.zero, Vector2.zero);
            var ring      = ringRT.gameObject.AddComponent<Image>();
            ring.color    = C_GOLD;
            ring.enabled  = (i == 0);
            if (circleSprite != null) ring.sprite = circleSprite;

            // 라벨 (썸네일 오른쪽)
            var lblRT = MakeRect("Lbl",
                tc, new Vector2(0.5f,0), new Vector2(1,1),
                new Vector2(0,0.5f), new Vector2(5,0), Vector2.zero);
            var lbl = lblRT.gameObject.AddComponent<TextMeshProUGUI>();
            lbl.text      = initLabels[i];
            lbl.fontSize  = 22;
            lbl.color     = C_MUTED;
            lbl.alignment = TextAlignmentOptions.MidlineLeft;
            if (korFont != null) lbl.font = korFont;

            thumbBtns[i]   = tcBtn;
            thumbImgs[i]   = img;
            thumbRings[i]  = ring;
            thumbLabels[i] = lbl;
        }

        // ── 8. 해시태그 행 ───────────────────────────────────────────
        // Figma: y≈827-868, x=576-1384, 4개 필
        var tagsRow = MakeRect("TagsRow",
            root, new Vector2(0.3f,0), new Vector2(0.7f,0),
            new Vector2(0.5f,0), new Vector2(0, 215), new Vector2(0, 45));
        var hLayout = tagsRow.gameObject.AddComponent<HorizontalLayoutGroup>();
        hLayout.spacing            = 12;
        hLayout.childAlignment     = TextAnchor.MiddleCenter;
        hLayout.childForceExpandWidth  = false;
        hLayout.childForceExpandHeight = false;

        string[] initTags = { "#다산의징표", "#선비의지조", "#자비와지혜", "#강인한생명력" };
        for (int i = 0; i < 4; i++)
        {
            var pill = MakeRect($"Tag_{i}",
                tagsRow, new Vector2(0.5f,0.5f), new Vector2(0.5f,0.5f),
                new Vector2(0.5f,0.5f), Vector2.zero, new Vector2(160, 41));
            var pillImg   = pill.gameObject.AddComponent<Image>();
            pillImg.color = C_TAG_BG;

            // HorizontalLayoutGroup 이 크기를 존중하도록 LayoutElement 추가
            var pillLE            = pill.gameObject.AddComponent<LayoutElement>();
            pillLE.preferredWidth  = 160;
            pillLE.preferredHeight = 41;
            pillLE.minWidth        = 120;

            var txtRT = MakeRect("Text",
                pill, Vector2.zero, Vector2.one,
                new Vector2(0.5f,0.5f), Vector2.zero, new Vector2(-20, -4));
            var txt       = txtRT.gameObject.AddComponent<TextMeshProUGUI>();
            txt.text      = initTags[i];
            txt.fontSize  = 22;
            txt.color     = C_WHITE;
            txt.alignment = TextAlignmentOptions.Center;
            if (korFont != null) txt.font = korFont;

            tagTexts[i] = txt;
        }

        // ── 9. 확정 버튼 ─────────────────────────────────────────────
        // Figma: x=780-1139 (w≈360), y=942-1001 (h=59), 하단 중앙
        var btnRT = MakeRect("ConfirmButton",
            root, new Vector2(0.5f,0), new Vector2(0.5f,0),
            new Vector2(0.5f,0), new Vector2(0, 80), new Vector2(365, 62));
        var btnImg   = btnRT.gameObject.AddComponent<Image>();
        btnImg.color = C_CONFIRM_BG;
        // 모서리 둥글게 (Sliced 필요, 기본은 단색)

        confirmBtn         = btnRT.gameObject.AddComponent<Button>();
        var btnColors      = confirmBtn.colors;
        btnColors.normalColor      = C_CONFIRM_BG;
        btnColors.highlightedColor = new Color(0.2f, 0.17f, 0.10f, 0.97f);
        btnColors.pressedColor     = new Color(C_GOLD.r, C_GOLD.g, C_GOLD.b, 0.3f);
        confirmBtn.colors  = btnColors;

        var btnLblRT = MakeRect("Label",
            btnRT, Vector2.zero, Vector2.one,
            new Vector2(0.5f,0.5f), Vector2.zero, Vector2.zero);
        confirmLabel         = btnLblRT.gameObject.AddComponent<TextMeshProUGUI>();
        confirmLabel.text    = "이 재료로 선택하기";
        confirmLabel.fontSize= 28;
        confirmLabel.color   = C_GOLD;
        confirmLabel.fontStyle = FontStyles.Bold;
        confirmLabel.alignment = TextAlignmentOptions.Center;
        if (korFont != null) confirmLabel.font = korFont;

        Debug.Log("[HanokMaterialUI] ▶ BuildFigmaUI 완료");
        EditorUtility.SetDirty(gameObject);
    }

    // ── BuildUI 헬퍼 ────────────────────────────────────────────────

    Button BuildArrow(string goName, RectTransform parent, Vector2 anchoredPos, string symbol)
    {
        var rt = MakeRect(goName,
            parent, new Vector2(0.5f,0.5f), new Vector2(0.5f,0.5f),
            new Vector2(0.5f,0.5f), anchoredPos, new Vector2(80,80));

        var img     = rt.gameObject.AddComponent<Image>();
        img.color   = new Color(1,1,1,0.08f);

        var btn = rt.gameObject.AddComponent<Button>();

        var lblRT = MakeRect("Txt",
            rt, Vector2.zero, Vector2.one,
            new Vector2(0.5f,0.5f), Vector2.zero, Vector2.zero);
        var txt       = lblRT.gameObject.AddComponent<TextMeshProUGUI>();
        txt.text      = symbol;
        txt.fontSize  = 40;
        txt.color     = C_WHITE;
        txt.alignment = TextAlignmentOptions.Center;
        if (korFont != null) txt.font = korFont;

        return btn;
    }

    /// <summary>RectTransform 전용 GameObject 생성 헬퍼.</summary>
    static RectTransform MakeRect(string name, Transform parent,
        Vector2 anchorMin, Vector2 anchorMax,
        Vector2 pivot, Vector2 anchoredPos, Vector2 sizeDelta)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var rt            = go.AddComponent<RectTransform>();
        rt.anchorMin      = anchorMin;
        rt.anchorMax      = anchorMax;
        rt.pivot          = pivot;
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta      = sizeDelta;
        return rt;
    }

    // ── 폰트 일괄 적용 ──────────────────────────────────────────────

    /// <summary>
    /// korFont 슬롯에 폰트 드래그 후 이 메뉴 실행 →
    /// 하위 모든 TMP 텍스트에 한국어 폰트 즉시 적용.
    /// UI 재빌드 없이 폰트만 바꿀 때 사용.
    /// </summary>
    [ContextMenu("▶ Apply Korean Font to All Texts")]
    void ApplyKorFontToAll()
    {
        if (korFont == null)
        {
            Debug.LogWarning("[HanokMaterialUI] korFont 슬롯이 비어 있습니다. 폰트를 먼저 드래그하세요.");
            return;
        }

        var allTexts = GetComponentsInChildren<TextMeshProUGUI>(true);
        int count = 0;
        foreach (var t in allTexts)
        {
            t.font = korFont;
            EditorUtility.SetDirty(t);
            count++;
        }
        Debug.Log($"[HanokMaterialUI] {count}개 TMP 텍스트에 '{korFont.name}' 적용 완료.");
        EditorUtility.SetDirty(gameObject);
    }

    /// <summary>RectTransform 전용 GameObject 생성 헬퍼.</summary>
    static RectTransform MakeRect(string name, Transform parent,
        Vector2 anchorMin, Vector2 anchorMax,
        Vector2 pivot, Vector2 anchoredPos, Vector2 sizeDelta)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var rt            = go.AddComponent<RectTransform>();
        rt.anchorMin      = anchorMin;
        rt.anchorMax      = anchorMax;
        rt.pivot          = pivot;
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta      = sizeDelta;
        return rt;
    }
#endif  // UNITY_EDITOR
}
