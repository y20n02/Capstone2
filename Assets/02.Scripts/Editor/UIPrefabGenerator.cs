#if UNITY_EDITOR
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Hanok.UI;

namespace Hanok.EditorTools
{
    /// <summary>
    /// 메뉴 "Tools > Hanok > UI > Generate Intro & Guide Prefabs" 한 번으로
    /// PhaseIntroPanel + InteractionGuidePanel prefab을 Figma 디자인 그대로 생성한다.
    ///
    /// 생성 위치:
    ///   Assets/09.Assets/UI/PhaseIntroPanel/PhaseIntroPanel.prefab
    ///   Assets/09.Assets/UI/InteractionGuide/InteractionGuidePanel.prefab
    ///
    /// 한글 폰트 안내: TMP_FontAsset(한글 SDF)이 프로젝트에 없으면 LiberationSans로 생성됨.
    /// 한글이 □□□로 보이면 Window > TextMeshPro > Font Asset Creator 로 한글 폰트 SDF를 만들어
    /// prefab의 TMP_Text의 Font Asset 필드에 교체하세요.
    /// </summary>
    public static class UIPrefabGenerator
    {
        const string IntroAssetDir = "Assets/09.Assets/UI/PhaseIntroPanel";
        const string GuideAssetDir = "Assets/09.Assets/UI/InteractionGuide";
        const string IntroPrefabPath = IntroAssetDir + "/PhaseIntroPanel.prefab";
        const string GuidePrefabPath = GuideAssetDir + "/InteractionGuidePanel.prefab";

        [MenuItem("Tools/Hanok/UI/Generate Intro && Guide Prefabs")]
        public static void Generate()
        {
            EnsureSpriteImport(IntroAssetDir + "/oriental_frame.png");
            EnsureSpriteImport(GuideAssetDir + "/arrow.png");
            EnsureSpriteImport(GuideAssetDir + "/bubble.png");
            EnsureSpriteImport(GuideAssetDir + "/corner_TL.png");
            EnsureSpriteImport(GuideAssetDir + "/corner_TR.png");

            var intro = BuildIntroPanel();
            SavePrefab(intro, IntroPrefabPath);
            Object.DestroyImmediate(intro);

            var guide = BuildGuidePanel();
            SavePrefab(guide, GuidePrefabPath);
            Object.DestroyImmediate(guide);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[UIPrefabGenerator] 생성 완료\n  • {IntroPrefabPath}\n  • {GuidePrefabPath}\n한글이 □□□로 보이면 TMP > Font Asset Creator로 Pretendard/ZEN SERIF SDF 만든 후 prefab의 Font Asset 필드에 교체하세요.");
        }

        // ── PhaseIntroPanel ─────────────────────────────────────────
        static GameObject BuildIntroPanel()
        {
            // Root 1253x362
            var root = new GameObject("PhaseIntroPanel", typeof(RectTransform), typeof(CanvasGroup), typeof(PhaseIntroPanel));
            SetRect(root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1253, 362));

            // Background — 베이지 반투명 + 둥근 25 (Unity 기본 UISprite 사용)
            var bg = AddImage(root.transform, "Background", new Color32(242, 235, 223, 51), GetDefaultUISprite());
            SetRectStretch(bg, Vector2.zero, Vector2.zero);
            bg.GetComponent<Image>().type = Image.Type.Sliced;

            // OrientalFrame — 1197.85 × 305.77 중앙
            var orientalSprite = AssetDatabase.LoadAssetAtPath<Sprite>(IntroAssetDir + "/oriental_frame.png");
            var oriental = AddImage(root.transform, "OrientalFrame", Color.white, orientalSprite);
            SetRect(oriental, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1197.85f, 305.77f));

            // Title — "제1장: 기단 쌓기" 60pt
            var title = AddTMP(root.transform, "TitleText", "제1장: 기단 쌓기", 60f, Color.white, TextAlignmentOptions.Center);
            SetRect(title, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -85), new Vector2(1100, 90));

            // Body — 32pt, line-height 1.4
            var body = AddTMP(root.transform, "BodyText",
                "기단은 집을 땅에서 띄워 습기를 막아주는 구조입니다.\n기단을 적절한 높이로 올려보세요.",
                32f, Color.white, TextAlignmentOptions.Center);
            body.GetComponent<TextMeshProUGUI>().lineSpacing = 30f; // ≈ 1.4 비율
            SetRect(body, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -50), new Vector2(1100, 150));

            // Refs
            var p = root.GetComponent<PhaseIntroPanel>();
            p.canvasGroup = root.GetComponent<CanvasGroup>();
            p.canvasGroup.alpha = 0f;
            p.titleText = title.GetComponent<TMP_Text>();
            p.bodyText = body.GetComponent<TMP_Text>();

            return root;
        }

        // ── InteractionGuidePanel ───────────────────────────────────
        static GameObject BuildGuidePanel()
        {
            // Root — 풀스크린 (1920x1080 reference)
            var root = new GameObject("InteractionGuidePanel", typeof(RectTransform), typeof(CanvasGroup), typeof(InteractionGuidePanel));
            SetRectStretch(root, Vector2.zero, Vector2.zero);

            // TitleText — 상단 중앙 "제1장: 기단 쌓기" 36pt
            var title = AddTMP(root.transform, "TitleText", "제1장: 기단 쌓기", 36f, new Color32(0xF2, 0xEB, 0xDF, 0xFF), TextAlignmentOptions.Center);
            SetRect(title, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -65), new Vector2(800, 60));
            AddShadow(title, new Color(0.26f, 0.21f, 0.18f, 0.5f), new Vector2(0, -2));

            // 4 Corner decorations (611×119)
            var spriteTR = AssetDatabase.LoadAssetAtPath<Sprite>(GuideAssetDir + "/corner_TR.png");
            var spriteTL = AssetDatabase.LoadAssetAtPath<Sprite>(GuideAssetDir + "/corner_TL.png");
            AddCorner(root.transform, "Corner_TL", spriteTL, new Vector2(0, 1), new Vector2(27, -29), new Vector2(611, 119), Vector3.zero);
            AddCorner(root.transform, "Corner_TR", spriteTR, new Vector2(1, 1), new Vector2(-26, -29), new Vector2(611, 119), Vector3.zero);
            AddCorner(root.transform, "Corner_BL", spriteTR, new Vector2(0, 0), new Vector2(27, 26), new Vector2(611, 119), new Vector3(0, 0, 180));
            AddCorner(root.transform, "Corner_BR", spriteTL, new Vector2(1, 0), new Vector2(-26, 26), new Vector2(611, 119), new Vector3(0, 0, 180));

            // GuideBox 좌상 — 458x140 @ (208, 349)
            var guideBox = new GameObject("GuideBox", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            guideBox.transform.SetParent(root.transform, false);
            SetRect(guideBox, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(208 + 458 / 2f, -349 - 140 / 2f), new Vector2(458, 140));
            var gbImg = guideBox.GetComponent<Image>();
            gbImg.color = new Color32(242, 235, 223, 76); // alpha 0.3
            gbImg.sprite = GetDefaultUISprite();
            gbImg.type = Image.Type.Sliced;

            // HeaderChip — 59x32 @ box-local (21, -16) (디자인에선 left 229, top 366 ≒ box 209,349 기준 21,17)
            var chip = new GameObject("HeaderChip", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            chip.transform.SetParent(guideBox.transform, false);
            SetRect(chip, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(21 + 59 / 2f, -17 - 32 / 2f), new Vector2(59, 32));
            var chipImg = chip.GetComponent<Image>();
            chipImg.color = new Color32(0x42, 0x36, 0x2E, 0xFF);
            chipImg.sprite = GetDefaultUISprite();
            chipImg.type = Image.Type.Sliced;

            var chipText = AddTMP(chip.transform, "HeaderChipText", "기단", 24f, new Color32(0xF2, 0xEB, 0xDF, 0xFF), TextAlignmentOptions.Center);
            SetRectStretch(chipText, Vector2.zero, Vector2.zero);

            // BodyText — Pretendard 24, color #42362E, line spacing ~35% (1.35)
            var guideBody = AddTMP(guideBox.transform, "BodyText",
                "지면의 습기 차단과 건물의 하중 지탱을 위해\n땅 위에 돌을 쌓아 올린 한옥의 기초 구조",
                24f, new Color32(0x42, 0x36, 0x2E, 0xFF), TextAlignmentOptions.TopLeft);
            guideBody.GetComponent<TextMeshProUGUI>().lineSpacing = 8f;
            SetRect(guideBody, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(30 + 410 / 2f, -57 - 75 / 2f), new Vector2(410, 75));

            // Arrow → 153x57 @ (666, 382) (디자인 박스 끝 ~ 모델 방향). 좌상 박스의 우상 코너 바깥
            var arrowSprite = AssetDatabase.LoadAssetAtPath<Sprite>(GuideAssetDir + "/arrow.png");
            var arrow = AddImage(root.transform, "GuideArrow", Color.white, arrowSprite);
            SetRect(arrow, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(666 + 153 / 2f, -382 - 57 / 2f), new Vector2(153, 57));

            // ActionButton 우상 — "기단 모션 설명"
            var btnGO = new GameObject("ActionButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            btnGO.transform.SetParent(root.transform, false);
            // 디자인 inset: ~ x=1257-1834, y=212-294 → 약 577x82, 중심 (1545, 253)
            SetRect(btnGO, new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-(1920 - 1545), -253), new Vector2(577, 82));
            var bubbleSprite = AssetDatabase.LoadAssetAtPath<Sprite>(GuideAssetDir + "/bubble.png");
            var btnImg = btnGO.GetComponent<Image>();
            btnImg.sprite = bubbleSprite;
            btnImg.color = Color.white;
            btnImg.type = Image.Type.Sliced;
            btnGO.GetComponent<Button>().targetGraphic = btnImg;

            var btnText = AddTMP(btnGO.transform, "ActionButtonText", "기단 모션 설명", 28f, new Color32(0xF2, 0xEB, 0xDF, 0xFF), TextAlignmentOptions.Center);
            SetRectStretch(btnText, new Vector2(40, 10), new Vector2(40, 10));

            // Refs
            var p = root.GetComponent<InteractionGuidePanel>();
            p.canvasGroup = root.GetComponent<CanvasGroup>();
            p.canvasGroup.alpha = 0f;
            p.titleText = title.GetComponent<TMP_Text>();
            p.headerChipText = chipText.GetComponent<TMP_Text>();
            p.bodyText = guideBody.GetComponent<TMP_Text>();
            p.actionButtonText = btnText.GetComponent<TMP_Text>();
            p.actionButton = btnGO.GetComponent<Button>();

            return root;
        }

        // ── helpers ─────────────────────────────────────────────────
        static void EnsureSpriteImport(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) { Debug.LogWarning($"[UIPrefabGenerator] not found: {path}"); return; }
            bool dirty = false;
            if (importer.textureType != TextureImporterType.Sprite) { importer.textureType = TextureImporterType.Sprite; dirty = true; }
            if (importer.spriteImportMode != SpriteImportMode.Single) { importer.spriteImportMode = SpriteImportMode.Single; dirty = true; }
            if (dirty) importer.SaveAndReimport();
        }

        static Sprite GetDefaultUISprite()
        {
            // Unity 기본 둥근 사각형 UI sprite (Background)
            return AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
        }

        static GameObject AddImage(Transform parent, string name, Color color, Sprite sprite)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = color;
            img.sprite = sprite;
            img.raycastTarget = false;
            return go;
        }

        static GameObject AddTMP(Transform parent, string name, string text, float size, Color color, TextAlignmentOptions align)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer));
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            tmp.enableWordWrapping = true;
            return go;
        }

        static void AddCorner(Transform parent, string name, Sprite s, Vector2 anchor, Vector2 anchoredPos, Vector2 size, Vector3 euler)
        {
            var go = AddImage(parent, name, Color.white, s);
            SetRect(go, anchor, anchor, anchor, anchoredPos, size);
            go.transform.localEulerAngles = euler;
        }

        static void AddShadow(GameObject go, Color color, Vector2 distance)
        {
            var sh = go.GetComponent<UnityEngine.UI.Shadow>();
            if (sh == null) sh = go.AddComponent<UnityEngine.UI.Shadow>();
            sh.effectColor = color;
            sh.effectDistance = distance;
        }

        static void SetRect(GameObject go, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 anchoredPos, Vector2 size)
        {
            var r = (RectTransform)go.transform;
            r.anchorMin = anchorMin;
            r.anchorMax = anchorMax;
            r.pivot = pivot;
            r.anchoredPosition = anchoredPos;
            r.sizeDelta = size;
            r.localScale = Vector3.one;
        }

        static void SetRectStretch(GameObject go, Vector2 offsetMin, Vector2 offsetMax)
        {
            var r = (RectTransform)go.transform;
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.pivot = new Vector2(0.5f, 0.5f);
            r.offsetMin = offsetMin;
            r.offsetMax = -offsetMax;
            r.localScale = Vector3.one;
        }

        static void SavePrefab(GameObject src, string path)
        {
            var dir = System.IO.Path.GetDirectoryName(path);
            if (!AssetDatabase.IsValidFolder(dir))
            {
                // 폴더가 없으면 생성
                var parts = dir.Split('/');
                string cur = parts[0];
                for (int i = 1; i < parts.Length; i++)
                {
                    var next = cur + "/" + parts[i];
                    if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]);
                    cur = next;
                }
            }
            PrefabUtility.SaveAsPrefabAsset(src, path);
        }
    }
}
#endif
