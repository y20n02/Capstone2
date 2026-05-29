#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Hanok.Interaction;

/// <summary>
/// ChangbangController 자동 셋업:
///  1) Countdown UI Canvas (Screen Space Overlay) + Text
///  2) GhostHands 자동 탐색 후 handVisualsToHide에 등록
///  3) Split-view 좌/우 Camera (viewport 0~0.5 / 0.5~1) — leftEnd/rightEnd 클로즈업
///  4) Split-view 오버레이 Canvas — 좌측 "YOU", 우측 "컴퓨터" 라벨 + ChangbangController에 자동 연결
/// 이미 셋업된 항목은 skip. 메뉴에서 수동 재실행 가능.
/// </summary>
[InitializeOnLoad]
public static class ChangbangCountdownCanvasAutoSetup
{
    static ChangbangCountdownCanvasAutoSetup()
    {
        EditorApplication.delayCall += TrySetup;
    }

    [MenuItem("Tools/Hanok/Setup Changbang Phase (Canvas + Split View)")]
    public static void TrySetup()
    {
        if (Application.isPlaying) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) { EditorApplication.delayCall += TrySetup; return; }

        var ctrls = Object.FindObjectsByType<ChangbangController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (ctrls == null || ctrls.Length == 0) return;

        int touched = 0;
        foreach (var ctrl in ctrls)
        {
            if (ctrl == null) continue;
            bool changed = false;

            changed |= EnsureCountdownCanvas(ctrl);
            changed |= EnsureGhostHandsHide(ctrl);
            changed |= EnsureSplitView(ctrl);
            changed |= EnsureFadePanel(ctrl);
            changed |= EnsureAudioSources(ctrl);
            changed |= ResetHammerRotationIfBad(ctrl);

            if (changed)
            {
                EditorUtility.SetDirty(ctrl);
                EditorSceneManager.MarkSceneDirty(ctrl.gameObject.scene);
                touched++;
            }
        }

        if (touched > 0)
        {
            EditorSceneManager.SaveOpenScenes();
            Debug.Log($"[ChangbangCountdownCanvasAutoSetup] {touched}개 ChangbangController 셋업 완료.");
        }
    }

    // ─────────────────────────────────────────────────────────────
    // 1) Countdown Canvas
    // ─────────────────────────────────────────────────────────────
    private static bool EnsureCountdownCanvas(ChangbangController ctrl)
    {
        if (ctrl.countdownLabelUI != null && ctrl.countdownLabelUI.gameObject != null) return false;

        var existing = ctrl.transform.Find("CountdownCanvas");
        if (existing != null)
        {
            var txt = existing.GetComponentInChildren<Text>(true);
            if (txt != null) { ctrl.countdownLabelUI = txt; return true; }
            Object.DestroyImmediate(existing.gameObject);
        }

        var canvasGO = new GameObject("CountdownCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGO.transform.SetParent(ctrl.transform, false);
        ConfigureOverlayCanvas(canvasGO.GetComponent<Canvas>(), canvasGO.GetComponent<CanvasScaler>(), 100);

        var textGO = new GameObject("CountdownText", typeof(RectTransform));
        textGO.transform.SetParent(canvasGO.transform, false);
        var rt = textGO.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(0f, 80f);
        rt.sizeDelta = new Vector2(1400f, 400f);

        var txt2 = ConfigureText(textGO, "", 96, TextAnchor.MiddleCenter, Color.white);
        AddOutlineShadow(textGO);
        ctrl.countdownLabelUI = txt2;
        canvasGO.SetActive(false);

        if (ctrl.countdownLabel != null) ctrl.countdownLabel.gameObject.SetActive(false);
        return true;
    }

    // ─────────────────────────────────────────────────────────────
    // 2) GhostHands hide
    // ─────────────────────────────────────────────────────────────
    private static bool EnsureGhostHandsHide(ChangbangController ctrl)
    {
        var list = new List<GameObject>(ctrl.handVisualsToHide ?? new GameObject[0]);
        bool changed = false;

        string[] targetNames = { "GhostHands", "HardContact" };
        foreach (var name in targetNames)
        {
            var go = FindInActiveScene(name);
            if (go != null && !list.Contains(go)) { list.Add(go); changed = true; }
        }
        if (changed) ctrl.handVisualsToHide = list.ToArray();
        return changed;
    }

    // ─────────────────────────────────────────────────────────────
    // 3) + 4) Split-view cameras + overlay labels
    // ─────────────────────────────────────────────────────────────
    private static bool EnsureSplitView(ChangbangController ctrl)
    {
        if (ctrl.leftEnd == null || ctrl.rightEnd == null) return false;

        bool changed = false;
        var root = ctrl.transform;

        // 메인 카메라 자동 연결
        if (ctrl.mainCameraToDisable == null)
        {
            ctrl.mainCameraToDisable = UnityEngine.Camera.main;
            changed = true;
        }

        // 좌/우 카메라 — 메인 카메라의 시점/각도를 유지하면서 각 끝으로 평행이동
        Vector3 beamCenter = (ctrl.leftEnd.position + ctrl.rightEnd.position) * 0.5f;
        var leftCam  = EnsureSplitCamera(root, "SplitCam_Left",  ctrl.leftEnd,  beamCenter, new Rect(0f,   0f, 0.5f, 1f));
        var rightCam = EnsureSplitCamera(root, "SplitCam_Right", ctrl.rightEnd, beamCenter, new Rect(0.5f, 0f, 0.5f, 1f));

        var cams = ctrl.splitCamerasToEnable ?? new UnityEngine.Camera[0];
        var camList = new List<UnityEngine.Camera>(cams);
        if (!camList.Contains(leftCam))  { camList.Add(leftCam);  changed = true; }
        if (!camList.Contains(rightCam)) { camList.Add(rightCam); changed = true; }
        ctrl.splitCamerasToEnable = camList.ToArray();

        // 오버레이 라벨 Canvas
        var overlayName = "SplitOverlayCanvas";
        var overlayExisting = root.Find(overlayName);
        GameObject overlayGO;
        if (overlayExisting == null)
        {
            overlayGO = new GameObject(overlayName, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            overlayGO.transform.SetParent(root, false);
            ConfigureOverlayCanvas(overlayGO.GetComponent<Canvas>(), overlayGO.GetComponent<CanvasScaler>(), 90);

            // 좌측 "YOU"
            var leftLabel = new GameObject("Label_You", typeof(RectTransform));
            leftLabel.transform.SetParent(overlayGO.transform, false);
            var lrt = leftLabel.GetComponent<RectTransform>();
            lrt.anchorMin = new Vector2(0f, 0f);
            lrt.anchorMax = new Vector2(0.5f, 0f);
            lrt.pivot = new Vector2(0.5f, 0f);
            lrt.anchoredPosition = new Vector2(0f, 60f);
            lrt.sizeDelta = new Vector2(0f, 160f);
            ConfigureText(leftLabel, "YOU", 80, TextAnchor.MiddleCenter, new Color(0.4f, 0.85f, 1f, 1f));
            AddOutlineShadow(leftLabel);

            // 우측 "컴퓨터"
            var rightLabel = new GameObject("Label_Computer", typeof(RectTransform));
            rightLabel.transform.SetParent(overlayGO.transform, false);
            var rrt = rightLabel.GetComponent<RectTransform>();
            rrt.anchorMin = new Vector2(0.5f, 0f);
            rrt.anchorMax = new Vector2(1f, 0f);
            rrt.pivot = new Vector2(0.5f, 0f);
            rrt.anchoredPosition = new Vector2(0f, 60f);
            rrt.sizeDelta = new Vector2(0f, 160f);
            ConfigureText(rightLabel, "컴퓨터", 80, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.3f, 1f));
            AddOutlineShadow(rightLabel);

            // 가운데 세로 분할선
            var divider = new GameObject("Divider", typeof(RectTransform), typeof(Image));
            divider.transform.SetParent(overlayGO.transform, false);
            var drt = divider.GetComponent<RectTransform>();
            drt.anchorMin = new Vector2(0.5f, 0f);
            drt.anchorMax = new Vector2(0.5f, 1f);
            drt.pivot = new Vector2(0.5f, 0.5f);
            drt.anchoredPosition = Vector2.zero;
            drt.sizeDelta = new Vector2(6f, 0f);
            divider.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.7f);

            overlayGO.SetActive(false);
            changed = true;
        }
        else
        {
            overlayGO = overlayExisting.gameObject;
        }

        var overlays = ctrl.overlayToActivate ?? new GameObject[0];
        var overlayList = new List<GameObject>(overlays);
        if (!overlayList.Contains(overlayGO)) { overlayList.Add(overlayGO); changed = true; }
        ctrl.overlayToActivate = overlayList.ToArray();

        return changed;
    }

    private static UnityEngine.Camera EnsureSplitCamera(Transform parent, string name, Transform lookTarget, Vector3 beamCenter, Rect viewport)
    {
        var mainCam = UnityEngine.Camera.main;
        var existing = parent.Find(name);
        if (existing != null)
        {
            var cam = existing.GetComponent<UnityEngine.Camera>();
            if (cam != null) { ApplyCameraSettings(cam, mainCam, lookTarget, beamCenter, viewport); return cam; }
            Object.DestroyImmediate(existing.gameObject);
        }

        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var newCam = go.AddComponent<UnityEngine.Camera>();
        ApplyCameraSettings(newCam, mainCam, lookTarget, beamCenter, viewport);
        go.SetActive(false);
        return newCam;
    }

    private static void ApplyCameraSettings(UnityEngine.Camera cam, UnityEngine.Camera reference, Transform lookTarget, Vector3 beamCenter, Rect viewport)
    {
        // 메인 카메라의 렌더 설정 그대로 복제 (까만 배경/스카이박스 문제 해결)
        if (reference != null)
        {
            cam.clearFlags = reference.clearFlags;
            cam.backgroundColor = reference.backgroundColor;
            cam.cullingMask = reference.cullingMask;
            cam.allowHDR = reference.allowHDR;
            cam.allowMSAA = reference.allowMSAA;
            cam.fieldOfView = reference.fieldOfView;
            cam.nearClipPlane = reference.nearClipPlane;
            cam.farClipPlane = reference.farClipPlane;

            // 메인 카메라의 시점/각도를 유지하면서 각 끝쪽으로 평행이동.
            // 약간만 가까이 (0.7배 거리) 당겨서 망치 모션이 보이게.
            Vector3 mainOffsetFromCenter = reference.transform.position - beamCenter;
            cam.transform.position = lookTarget.position + mainOffsetFromCenter * 0.7f;
            cam.transform.rotation = reference.transform.rotation;
            // 끝쪽으로 살짝 회전 보정
            Vector3 lookDir = (lookTarget.position - cam.transform.position).normalized;
            Vector3 mainDir = (lookTarget.position - reference.transform.position).normalized;
            // 두 방향의 평균에 가깝게 (자연스러운 절충)
            Vector3 blended = Vector3.Slerp(reference.transform.forward, lookDir, 0.5f).normalized;
            cam.transform.rotation = Quaternion.LookRotation(blended, Vector3.up);
        }
        else
        {
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.cullingMask = ~0;
            cam.fieldOfView = 50f;
            cam.transform.position = lookTarget.position + new Vector3(0f, 3f, 12f);
            cam.transform.LookAt(lookTarget.position);
        }
        cam.rect = viewport;
    }

    private static void ConfigureOverlayCanvas(Canvas canvas, CanvasScaler scaler, int sortOrder)
    {
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortOrder;
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
    }

    private static Text ConfigureText(GameObject go, string content, int size, TextAnchor anchor, Color color)
    {
        var txt = go.AddComponent<Text>();
        txt.text = content;
        txt.alignment = anchor;
        txt.fontSize = size;
        txt.color = color;
        txt.horizontalOverflow = HorizontalWrapMode.Overflow;
        txt.verticalOverflow = VerticalWrapMode.Overflow;
        txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        return txt;
    }

    private static void AddOutlineShadow(GameObject go)
    {
        var outline = go.AddComponent<Outline>();
        outline.effectColor = Color.black;
        outline.effectDistance = new Vector2(2f, -2f);
        var shadow = go.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.6f);
        shadow.effectDistance = new Vector2(3f, -3f);
    }

    // ─────────────────────────────────────────────────────────────
    // 7) Hammer rotation 안 좋은 기본값(0,90,0) 자동 리셋 → (0,0,0)
    //    + timingTolerance 0.25 → 0.15 자동 조정
    // ─────────────────────────────────────────────────────────────
    private static bool ResetHammerRotationIfBad(ChangbangController ctrl)
    {
        bool changed = false;
        var v = ctrl.hammerMeshExtraRotation;
        if (Mathf.Approximately(v.x, 0f) && Mathf.Approximately(v.y, 90f) && Mathf.Approximately(v.z, 0f))
        {
            ctrl.hammerMeshExtraRotation = Vector3.zero;
            changed = true;
        }
        // timingTolerance 0.25 → 0.15 (너무 넓어서 미스가 성공으로 카운트되는 문제)
        if (Mathf.Approximately(ctrl.timingTolerance, 0.25f))
        {
            ctrl.timingTolerance = 0.15f;
            changed = true;
        }
        // strikeVelocity 0.3 → 1.2 (한 swing이 여러 edge로 인식되는 문제)
        if (Mathf.Approximately(ctrl.strikeVelocity, 0.3f))
        {
            ctrl.strikeVelocity = 1.2f;
            changed = true;
        }
        return changed;
    }

    // ─────────────────────────────────────────────────────────────
    // 6) Audio sources (AudioClip 자동 와이어링)
    // ─────────────────────────────────────────────────────────────
    private static bool EnsureAudioSources(ChangbangController ctrl)
    {
        bool changed = false;
        // 슬롯 ↔ Asset path 매핑 (사용자 지정)
        var mapping = new (System.Func<AudioSource> getter, System.Action<AudioSource> setter, string clipPath, string sourceName)[]
        {
            ( () => ctrl.beatTickSound,   s => ctrl.beatTickSound   = s, "Assets/09.Assets/Sound/changbang_timing_sound.MP3", "BeatTickSource" ),
            ( () => ctrl.missSound,       s => ctrl.missSound       = s, "Assets/09.Assets/Sound/hitsound_fail.MP3",          "MissSource" ),
            ( () => ctrl.hitSound,        s => ctrl.hitSound        = s, "Assets/09.Assets/Sound/Hammer.MP3",                  "HitSource" ),
            ( () => ctrl.autoStrikeSound, s => ctrl.autoStrikeSound = s, "Assets/09.Assets/Sound/Hammer.MP3",                  "AutoStrikeSource" ),
            ( () => ctrl.completeSound,   s => ctrl.completeSound   = s, "Assets/09.Assets/Sound/창방 결구 완료 사운드.mp3",   "CompleteSource" ),
        };

        // AudioSources 컨테이너
        Transform audioRoot = ctrl.transform.Find("AudioSources");
        if (audioRoot == null)
        {
            var go = new GameObject("AudioSources");
            go.transform.SetParent(ctrl.transform, false);
            audioRoot = go.transform;
            changed = true;
        }

        foreach (var entry in mapping)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(entry.clipPath);
            if (clip == null)
            {
                Debug.LogWarning($"[ChangbangAutoSetup] AudioClip not found: {entry.clipPath}");
                continue;
            }

            var current = entry.getter();
            // 이미 동일 clip이 연결되어 있으면 skip
            if (current != null && current.clip == clip) continue;

            // 자식 AudioSource 생성 또는 재사용
            var existingChild = audioRoot.Find(entry.sourceName);
            AudioSource src;
            if (existingChild != null)
            {
                src = existingChild.GetComponent<AudioSource>();
                if (src == null) src = existingChild.gameObject.AddComponent<AudioSource>();
            }
            else
            {
                var go = new GameObject(entry.sourceName);
                go.transform.SetParent(audioRoot, false);
                src = go.AddComponent<AudioSource>();
            }
            src.clip = clip;
            src.playOnAwake = false;
            src.loop = false;
            src.spatialBlend = 0f;
            src.volume = 1f;
            entry.setter(src);
            changed = true;
        }

        return changed;
    }

    // ─────────────────────────────────────────────────────────────
    // 5) Fade panel (split 트랜지션용 검정 풀스크린)
    // ─────────────────────────────────────────────────────────────
    private static bool EnsureFadePanel(ChangbangController ctrl)
    {
        if (ctrl.splitFadePanel != null && ctrl.splitFadePanel.gameObject != null) return false;

        var root = ctrl.transform;
        var existing = root.Find("SplitFadeCanvas");
        if (existing != null)
        {
            var img = existing.GetComponentInChildren<Image>(true);
            if (img != null) { ctrl.splitFadePanel = img; return true; }
            Object.DestroyImmediate(existing.gameObject);
        }

        var canvasGO = new GameObject("SplitFadeCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGO.transform.SetParent(root, false);
        ConfigureOverlayCanvas(canvasGO.GetComponent<Canvas>(), canvasGO.GetComponent<CanvasScaler>(), 200); // 최상위

        var panelGO = new GameObject("FadePanel", typeof(RectTransform), typeof(Image));
        panelGO.transform.SetParent(canvasGO.transform, false);
        var rt = panelGO.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        var img2 = panelGO.GetComponent<Image>();
        img2.color = new Color(0f, 0f, 0f, 0f); // 처음엔 투명
        img2.raycastTarget = false;
        ctrl.splitFadePanel = img2;
        canvasGO.SetActive(false);
        return true;
    }

    private static GameObject FindInActiveScene(string name)
    {
        var all = Resources.FindObjectsOfTypeAll<GameObject>();
        return all.FirstOrDefault(g => g.name == name && g.scene.IsValid() && !EditorUtility.IsPersistent(g));
    }
}
#endif
